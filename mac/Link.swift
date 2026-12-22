// MagicBridge for Mac - the encrypted connection the PC opens. The protocol is described
// in AGENTS.md.
import CommonCrypto
import CryptoKit
import Foundation
import Security

private struct Broken: Error {}

private func random(_ n: Int) -> Data {
    var d = Data(count: n)
    _ = d.withUnsafeMutableBytes { SecRandomCopyBytes(kSecRandomDefault, n, $0.baseAddress!) }
    return d
}

private func sha(_ d: Data) -> Data { Data(SHA256.hash(data: d)) }

private func hmac(_ key: Data, _ parts: Data...) -> Data {
    Data(HMAC<SHA256>.authenticationCode(
        for: parts.reduce(Data(), +), using: SymmetricKey(data: key)))
}

private func same(_ a: Data, _ b: Data) -> Bool {
    a.count == b.count && zip(a, b).reduce(UInt8(0)) { $0 | ($1.0 ^ $1.1) } == 0
}

private func count(_ n: UInt64) -> Data { withUnsafeBytes(of: n.bigEndian) { Data($0) } }

private func aes(_ op: Int, _ key: Data, _ iv: Data, _ input: Data) throws -> Data {
    var out = Data(count: input.count + 16), n = 0
    let size = out.count
    let r = out.withUnsafeMutableBytes { o in
        input.withUnsafeBytes { i in
            key.withUnsafeBytes { k in
                iv.withUnsafeBytes { v in
                    CCCrypt(
                        CCOperation(op),
                        CCAlgorithm(kCCAlgorithmAES),
                        CCOptions(kCCOptionPKCS7Padding),
                        k.baseAddress,
                        32,
                        v.baseAddress,
                        i.baseAddress,
                        input.count,
                        o.baseAddress,
                        size,
                        &n)
                }
            }
        }
    }
    guard r == kCCSuccess else { throw Broken() }
    return out.prefix(n)
}

// One TCP connection with length-prefixed messages.
private final class Wire {
    let fd: Int32

    init(_ fd: Int32) {
        self.fd = fd
        timeout(10)
        // A PC that sleeps or left the network without closing is noticed in seconds, not
        // when macOS gives up retrying (minutes).
        var drop: Int32 = 10
        setsockopt(fd, IPPROTO_TCP, TCP_RXT_CONNDROPTIME, &drop, 4)
    }

    // A connection is a stranger until it proved the key (or pairs, which the Mac's user
    // answers): see LinkServer.start.
    private let gate = NSLock()
    private var settled = false

    func settle() -> Bool {
        gate.lock()
        defer { gate.unlock() }
        if settled { return false }
        settled = true
        return true
    }

    func timeout(_ s: Int) {
        for o in [SO_RCVTIMEO, SO_SNDTIMEO] {
            var t = timeval(tv_sec: s, tv_usec: 0)
            setsockopt(fd, SOL_SOCKET, o, &t, socklen_t(MemoryLayout<timeval>.size))
        }
    }

    func write(_ d: Data) throws {
        let all = withUnsafeBytes(of: UInt32(d.count).bigEndian) { Data($0) } + d
        try all.withUnsafeBytes { b in
            var p = 0
            while p < all.count {
                let n = send(fd, b.baseAddress! + p, all.count - p, 0)
                if n <= 0 { throw Broken() }
                p += n
            }
        }
    }

    private func exactly(_ n: Int) throws -> Data {
        var d = Data(count: n)
        try d.withUnsafeMutableBytes { b in
            var p = 0
            while p < n {
                let r = recv(fd, b.baseAddress! + p, n - p, 0)
                if r <= 0 { throw Broken() }
                p += r
            }
        }
        return d
    }

    func read(max: Int) throws -> Data {
        let n = try exactly(4).reduce(0) { $0 << 8 | Int($1) }
        guard n <= max else { throw Broken() }
        return n == 0 ? Data() : try exactly(n)
    }
}

final class LinkServer {
    static let defaultPort: UInt16 = 48216
    let keyFile: URL, name: String
    let handle: (String, (String) -> Bool) -> Void
    // Asks the user on this Mac whether the PC shows the same code. Only called while
    // `pairing` is on.
    let allow: (_ pc: String, _ code: String) -> Bool
    private let lock = NSLock()
    private var open = false, asking = false, connections = 0
    private var strangers: [in_addr_t: Int] = [:]

    init(
        dir: URL,
        name: String,
        allow: @escaping (String, String) -> Bool,
        handle: @escaping (String, (String) -> Bool) -> Void
    ) {
        keyFile = dir.appendingPathComponent("pc.key")
        self.name = name
        self.allow = allow
        self.handle = handle
    }

    // New PCs are only accepted while the Settings window is open.
    var pairing: Bool {
        get {
            lock.lock()
            defer { lock.unlock() }
            return open
        }
        set {
            lock.lock()
            open = newValue
            lock.unlock()
        }
    }

    var key: Data? { (try? Data(contentsOf: keyFile)).flatMap { $0.count == 32 ? $0 : nil } }

    private func save(_ k: Data) throws {
        try? FileManager.default.removeItem(at: keyFile)
        guard FileManager.default.createFile(
            atPath: keyFile.path, contents: k, attributes: [.posixPermissions: 0o600])
        else { throw Broken() }
    }

    func start(port: UInt16 = LinkServer.defaultPort) -> Bool {
        signal(SIGPIPE, SIG_IGN)
        let s = socket(AF_INET, SOCK_STREAM, 0)
        var yes: Int32 = 1
        setsockopt(s, SOL_SOCKET, SO_REUSEADDR, &yes, 4)
        var a = sockaddr_in()
        a.sin_family = sa_family_t(AF_INET)
        a.sin_port = port.bigEndian
        a.sin_addr.s_addr = INADDR_ANY
        let ok = withUnsafePointer(to: &a) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                bind(s, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }
        guard ok == 0, listen(s, 16) == 0 else {
            close(s)
            return false
        }
        Thread.detachNewThread { [self] in
            while true {
                var peer = sockaddr_in(), size = socklen_t(MemoryLayout<sockaddr_in>.size)
                let c = withUnsafeMutablePointer(to: &peer) {
                    $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                        accept(s, $0, &size)
                    }
                }
                if c < 0 {
                    Thread.sleep(forTimeInterval: 0.2)
                    continue
                }
                // Until a connection proves the key it is a stranger: 4 at a time from
                // one computer, 16 in all, 15 s each. So another device in the network
                // can't take the places the PC needs.
                let from = peer.sin_addr.s_addr
                lock.lock()
                let full = connections >= 32
                    || strangers.values.reduce(0, +) >= 16
                    || strangers[from, default: 0] >= 4
                if !full {
                    connections += 1
                    strangers[from, default: 0] += 1
                }
                lock.unlock()
                if full {
                    close(c)
                    continue
                }
                let w = Wire(c)
                DispatchQueue.global().asyncAfter(deadline: .now() + 15) { [self] in
                    if w.settle() {
                        known(from)
                        shutdown(c, SHUT_RDWR)
                    }
                }
                Thread.detachNewThread { [self] in
                    try? serve(w, from)
                    if w.settle() { known(from) }
                    close(c)
                    lock.lock()
                    connections -= 1
                    lock.unlock()
                }
            }
        }
        return true
    }

    private func known(_ from: in_addr_t) {
        lock.lock()
        strangers[from, default: 1] -= 1
        if strangers[from] == 0 { strangers[from] = nil }
        lock.unlock()
    }

    private func serve(_ w: Wire, _ from: in_addr_t) throws {
        let first = try w.read(max: 4096)
        let f = (String(data: first, encoding: .utf8) ?? "")
            .split(separator: "\n", omittingEmptySubsequences: false)
            .map(String.init)
        switch f.first {
        case "MB1 hello":
            try w.write(Data("MB1 \(name)".utf8))
        case "MB1 pair" where f.count == 5:
            try pair(w, first, f, from)
        case "MB1 open" where f.count == 3:
            try session(w, f, from)
        default:
            throw Broken()
        }
    }

    private func pair(_ w: Wire, _ first: Data, _ f: [String], _ from: in_addr_t) throws {
        lock.lock()
        let free = open && !asking
        if free { asking = true }
        lock.unlock()
        guard free else {
            return try w.write(
                Data("no\nopen Settings in the MagicBridge menu on the Mac first".utf8))
        }
        defer {
            lock.lock()
            asking = false
            lock.unlock()
        }
        if w.settle() { known(from) } // the Mac's user answers it, which may take a while
        guard let n = Data(base64Encoded: f[2]),
              n.count == 256,
              let e = Data(base64Encoded: f[3]),
              let promise = Data(base64Encoded: f[4])
        else { throw Broken() }
        let k = random(32)
        let second = Data((random(32).base64EncodedString()
            + "\n"
            + (try encrypt(k, n, e)).base64EncodedString()).utf8)
        try w.write(second)
        let np = try w.read(max: 64)
        // the PC may not choose its number after seeing this Mac's
        guard same(sha(np), promise) else { throw Broken() }
        let h = sha(sha(first) + sha(second) + np)
        let code = String(
            format: "%06d",
            h.prefix(4).reduce(UInt32(0)) { $0 << 8 | UInt32($1) } % 1_000_000)
        let asked = Date()
        guard allow(String(f[1].prefix(60)), code) else { return try w.write(Data("no".utf8)) }
        // The PC waits 180 s for the answer, and the key counts only once it has it:
        // otherwise the old pairing would be lost.
        guard Date().timeIntervalSince(asked) < 170 else { throw Broken() }
        try w.write(
            Data(("ok\n" + hmac(k, Data("paired".utf8), h).base64EncodedString()).utf8))
        try save(k)
    }

    private func encrypt(_ k: Data, _ n: Data, _ e: Data) throws -> Data {
        func der(_ tag: UInt8, _ d: Data) -> Data {
            let len = d.count < 128
                ? [UInt8(d.count)]
                : d.count < 256
                    ? [0x81, UInt8(d.count)]
                    : [0x82, UInt8(d.count >> 8), UInt8(d.count & 255)]
            return Data([tag] + len) + d
        }
        func int(_ d: Data) -> Data { der(2, (d.first ?? 0) >= 0x80 ? Data([0]) + d : d) }
        let attributes = [
            kSecAttrKeyType: kSecAttrKeyTypeRSA,
            kSecAttrKeyClass: kSecAttrKeyClassPublic,
        ] as CFDictionary
        guard let key = SecKeyCreateWithData(
                der(0x30, int(n) + int(e)) as CFData, attributes, nil),
              let c = SecKeyCreateEncryptedData(
                key, .rsaEncryptionOAEPSHA1, k as CFData, nil)
        else { throw Broken() }
        return c as Data
    }

    private func session(_ w: Wire, _ f: [String], _ from: in_addr_t) throws {
        guard let k = key,
              f[1] == sha(k).prefix(8).map({ String(format: "%02x", $0) }).joined(),
              let nc = Data(base64Encoded: f[2]),
              nc.count == 32
        else {
            return try w.write(Data("unknown".utf8))
        }
        let ns = random(32), both = nc + ns
        func derive(_ s: String) -> Data { hmac(k, Data(s.utf8), both) }
        try w.write(Data(
            (ns.base64EncodedString() + "\n" + derive("server").base64EncodedString()).utf8))
        guard same(try w.read(max: 64), derive("client")) else { throw Broken() }
        if w.settle() { known(from) }

        let frame = try w.read(max: 1 << 20)
        guard frame.count >= 64,
              same(
                Data(frame.suffix(32)),
                hmac(derive("c-mac"), count(0), Data(frame.dropLast(32))))
        else { throw Broken() }
        let body = Data(frame.dropLast(32))
        let request = String(
            decoding: try aes(
                kCCDecrypt, derive("c-enc"), Data(body.prefix(16)), Data(body.dropFirst(16))),
            as: UTF8.self)

        let enc = derive("s-enc"), mac = derive("s-mac")
        var sent: UInt64 = 0
        func reply(_ s: String) -> Bool {
            do {
                let iv = random(16), b = iv + (try aes(kCCEncrypt, enc, iv, Data(s.utf8)))
                try w.write(b + hmac(mac, count(sent), b))
                sent += 1
                return true
            } catch {
                return false
            }
        }
        handle(request) { reply("L" + $0) }
        _ = reply("E")
    }
}
