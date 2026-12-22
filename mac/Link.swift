// MagicBridge for Mac - the encrypted connection the PC opens. The protocol is described
// in AGENTS.md.
import CommonCrypto
import CryptoKit
import Foundation
import Security

private struct Broken: Error {}

private func random(_ count: Int) -> Data {
    var bytes = Data(count: count)
    _ = bytes.withUnsafeMutableBytes { buffer in
        SecRandomCopyBytes(kSecRandomDefault, count, buffer.baseAddress!)
    }

    return bytes
}

private func sha(_ data: Data) -> Data { Data(SHA256.hash(data: data)) }

private func hmac(_ key: Data, _ parts: Data...) -> Data {
    let code = HMAC<SHA256>.authenticationCode(
        for: parts.reduce(Data(), +),
        using: SymmetricKey(data: key),
    )

    return Data(code)
}

// Compares in constant time, so the time taken tells nothing about the bytes.
private func same(_ first: Data, _ second: Data) -> Bool {
    guard first.count == second.count else { return false }

    let difference = zip(first, second).reduce(UInt8(0)) { result, pair in
        result | (pair.0 ^ pair.1)
    }

    return difference == 0
}

private func count(_ number: UInt64) -> Data {
    withUnsafeBytes(of: number.bigEndian) { bytes in Data(bytes) }
}

private func aes(_ operation: Int, _ key: Data, _ iv: Data, _ input: Data) throws -> Data {
    var output = Data(count: input.count + 16)
    var written = 0
    let size = output.count
    let status = output.withUnsafeMutableBytes { outputBytes in
        input.withUnsafeBytes { inputBytes in
            key.withUnsafeBytes { keyBytes in
                iv.withUnsafeBytes { ivBytes in
                    CCCrypt(
                        CCOperation(operation),
                        CCAlgorithm(kCCAlgorithmAES),
                        CCOptions(kCCOptionPKCS7Padding),
                        keyBytes.baseAddress,
                        32,
                        ivBytes.baseAddress,
                        inputBytes.baseAddress,
                        input.count,
                        outputBytes.baseAddress,
                        size,
                        &written,
                    )
                }
            }
        }
    }

    guard status == kCCSuccess else { throw Broken() }

    return output.prefix(written)
}

// One TCP connection with length-prefixed messages.
private final class Wire {
    let socket: Int32

    init(_ socket: Int32) {
        self.socket = socket
        timeout(10)
        // A PC that sleeps or left the network without closing is noticed in seconds, not
        // when macOS gives up retrying (minutes).
        var dropAfter: Int32 = 10
        setsockopt(socket, IPPROTO_TCP, TCP_RXT_CONNDROPTIME, &dropAfter, 4)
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

    func timeout(_ seconds: Int) {
        for option in [SO_RCVTIMEO, SO_SNDTIMEO] {
            var time = timeval(tv_sec: seconds, tv_usec: 0)
            let size = socklen_t(MemoryLayout<timeval>.size)
            setsockopt(socket, SOL_SOCKET, option, &time, size)
        }
    }

    func write(_ message: Data) throws {
        let length = withUnsafeBytes(of: UInt32(message.count).bigEndian) { bytes in
            Data(bytes)
        }

        let all = length + message
        try all.withUnsafeBytes { buffer in
            var position = 0
            while position < all.count {
                let start = buffer.baseAddress! + position
                let sent = send(socket, start, all.count - position, 0)
                if sent <= 0 { throw Broken() }
                position += sent
            }
        }
    }

    private func exactly(_ count: Int) throws -> Data {
        var bytes = Data(count: count)
        try bytes.withUnsafeMutableBytes { buffer in
            var position = 0
            while position < count {
                let start = buffer.baseAddress! + position
                let received = recv(socket, start, count - position, 0)
                if received <= 0 { throw Broken() }
                position += received
            }
        }

        return bytes
    }

    func read(max: Int) throws -> Data {
        let length = try exactly(4).reduce(0) { result, byte in result << 8 | Int(byte) }
        guard length <= max else { throw Broken() }

        return length == 0 ? Data() : try exactly(length)
    }
}

final class LinkServer {
    static let defaultPort: UInt16 = 48216
    let keyFile: URL
    let name: String
    let handle: (String, (String) -> Bool) -> Void
    // Asks the user on this Mac whether the PC shows the same code. Only called while
    // `pairing` is on.
    let allow: (_ pc: String, _ code: String) -> Bool
    private let lock = NSLock()
    private var open = false
    private var asking = false
    private var connections = 0
    private var strangers: [in_addr_t: Int] = [:]

    init(
        folder: URL,
        name: String,
        allow: @escaping (String, String) -> Bool,
        handle: @escaping (String, (String) -> Bool) -> Void
    ) {
        keyFile = folder.appendingPathComponent("pc.key")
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

    var key: Data? {
        let saved = try? Data(contentsOf: keyFile)

        return saved.flatMap { key in key.count == 32 ? key : nil }
    }

    private func save(_ key: Data) throws {
        try? FileManager.default.removeItem(at: keyFile)
        let created = FileManager.default.createFile(
            atPath: keyFile.path,
            contents: key,
            attributes: [.posixPermissions: 0o600],
        )
        guard created else { throw Broken() }
    }

    func start(port: UInt16 = LinkServer.defaultPort) -> Bool {
        signal(SIGPIPE, SIG_IGN)
        let listener = socket(AF_INET, SOCK_STREAM, 0)
        var yes: Int32 = 1
        setsockopt(listener, SOL_SOCKET, SO_REUSEADDR, &yes, 4)
        var address = sockaddr_in()
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = port.bigEndian
        address.sin_addr.s_addr = INADDR_ANY
        let bound = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketAddress in
                bind(listener, socketAddress, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }

        guard bound == 0, listen(listener, 16) == 0 else {
            close(listener)
            return false
        }

        Thread.detachNewThread { [self] in
            while true { acceptNext(listener) }
        }

        return true
    }

    private func acceptNext(_ listener: Int32) {
        var peer = sockaddr_in()
        var size = socklen_t(MemoryLayout<sockaddr_in>.size)
        let connection = withUnsafeMutablePointer(to: &peer) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketAddress in
                accept(listener, socketAddress, &size)
            }
        }

        if connection < 0 {
            Thread.sleep(forTimeInterval: 0.2)
            return
        }

        let from = peer.sin_addr.s_addr
        guard admit(from) else {
            close(connection)
            return
        }

        let wire = Wire(connection)
        DispatchQueue.global().asyncAfter(deadline: .now() + 15) { [self] in
            if wire.settle() {
                known(from)
                shutdown(connection, SHUT_RDWR)
            }
        }

        Thread.detachNewThread { [self] in
            try? serve(wire, from)
            if wire.settle() { known(from) }
            close(connection)
            lock.lock()
            connections -= 1
            lock.unlock()
        }
    }

    // Until a connection proves the key it is a stranger: 4 at a time from one computer, 16
    // in all, 15 s each. So another device in the network can't take the places the PC needs.
    private func admit(_ from: in_addr_t) -> Bool {
        lock.lock()
        defer { lock.unlock() }

        let full = connections >= 32
            || strangers.values.reduce(0, +) >= 16
            || strangers[from, default: 0] >= 4
        if !full {
            connections += 1
            strangers[from, default: 0] += 1
        }

        return !full
    }

    private func known(_ from: in_addr_t) {
        lock.lock()
        strangers[from, default: 1] -= 1
        if strangers[from] == 0 { strangers[from] = nil }
        lock.unlock()
    }

    private func serve(_ wire: Wire, _ from: in_addr_t) throws {
        let first = try wire.read(max: 4096)
        let fields = (String(data: first, encoding: .utf8) ?? "")
            .split(separator: "\n", omittingEmptySubsequences: false)
            .map(String.init)
        switch fields.first {
        case "MB1 hello":
            try wire.write(Data("MB1 \(name)".utf8))
        case "MB1 pair" where fields.count == 5:
            try pair(wire, first, fields, from)
        case "MB1 open" where fields.count == 3:
            try session(wire, fields, from)
        default:
            throw Broken()
        }
    }

    private func pair(
        _ wire: Wire,
        _ first: Data,
        _ fields: [String],
        _ from: in_addr_t
    ) throws {
        lock.lock()
        let free = open && !asking
        if free { asking = true }
        lock.unlock()
        guard free else {
            let refusal = "no\nopen Settings in the MagicBridge menu on the Mac first"
            return try wire.write(Data(refusal.utf8))
        }

        defer {
            lock.lock()
            asking = false
            lock.unlock()
        }

        if wire.settle() { known(from) } // the Mac's user answers it, which may take a while
        guard let modulus = Data(base64Encoded: fields[2]),
              modulus.count == 256,
              let exponent = Data(base64Encoded: fields[3]),
              let promise = Data(base64Encoded: fields[4])
        else { throw Broken() }

        let key = random(32)
        let encryptedKey = try encrypt(key, modulus, exponent)
        let secondText = random(32).base64EncodedString()
            + "\n"
            + encryptedKey.base64EncodedString()
        let second = Data(secondText.utf8)
        try wire.write(second)
        let pcNumber = try wire.read(max: 64)
        // the PC may not choose its number after seeing this Mac's
        guard same(sha(pcNumber), promise) else { throw Broken() }

        let transcript = sha(sha(first) + sha(second) + pcNumber)
        let shownCode = code(transcript)
        let asked = Date()
        let pcName = String(fields[1].prefix(60))
        guard allow(pcName, shownCode) else { return try wire.write(Data("no".utf8)) }

        // The PC waits 180 s for the answer, and the key counts only once it has it:
        // otherwise the old pairing would be lost.
        guard Date().timeIntervalSince(asked) < 170 else { throw Broken() }

        let proof = hmac(key, Data("paired".utf8), transcript).base64EncodedString()
        try wire.write(Data(("ok\n" + proof).utf8))
        try save(key)
    }

    // The six digits both computers show, made from everything sent.
    private func code(_ transcript: Data) -> String {
        let number = transcript.prefix(4).reduce(UInt32(0)) { result, byte in
            result << 8 | UInt32(byte)
        }

        return String(format: "%06d", number % 1_000_000)
    }

    private func encrypt(_ key: Data, _ modulus: Data, _ exponent: Data) throws -> Data {
        func der(_ tag: UInt8, _ content: Data) -> Data {
            let length = content.count < 128
                ? [UInt8(content.count)]
                : content.count < 256
                    ? [0x81, UInt8(content.count)]
                    : [0x82, UInt8(content.count >> 8), UInt8(content.count & 255)]

            return Data([tag] + length) + content
        }

        func integer(_ bytes: Data) -> Data {
            der(2, (bytes.first ?? 0) >= 0x80 ? Data([0]) + bytes : bytes)
        }

        let attributes = [
            kSecAttrKeyType: kSecAttrKeyTypeRSA,
            kSecAttrKeyClass: kSecAttrKeyClassPublic,
        ] as CFDictionary
        let publicKeyData = der(0x30, integer(modulus) + integer(exponent))
        guard let publicKey = SecKeyCreateWithData(publicKeyData as CFData, attributes, nil),
              let encrypted = SecKeyCreateEncryptedData(
                publicKey,
                .rsaEncryptionOAEPSHA1,
                key as CFData,
                nil,
              )
        else { throw Broken() }

        return encrypted as Data
    }

    private func session(_ wire: Wire, _ fields: [String], _ from: in_addr_t) throws {
        guard let key,
              fields[1] == keyId(key),
              let pcNumber = Data(base64Encoded: fields[2]),
              pcNumber.count == 32
        else {
            return try wire.write(Data("unknown".utf8))
        }

        let macNumber = random(32)
        let both = pcNumber + macNumber
        func derive(_ purpose: String) -> Data { hmac(key, Data(purpose.utf8), both) }
        let greeting = macNumber.base64EncodedString()
            + "\n"
            + derive("server").base64EncodedString()
        try wire.write(Data(greeting.utf8))
        guard same(try wire.read(max: 64), derive("client")) else { throw Broken() }

        if wire.settle() { known(from) }

        let request = try readRequest(wire, derive)
        let encryptionKey = derive("s-enc")
        let macKey = derive("s-mac")
        var sent: UInt64 = 0
        func reply(_ text: String) -> Bool {
            do {
                let iv = random(16)
                let body = iv + (try aes(kCCEncrypt, encryptionKey, iv, Data(text.utf8)))
                try wire.write(body + hmac(macKey, count(sent), body))
                sent += 1

                return true
            } catch {
                return false
            }
        }

        handle(request) { line in reply("L" + line) }
        _ = reply("E")
    }

    // Names the key without giving it away: the first 8 bytes of its hash, in hex.
    private func keyId(_ key: Data) -> String {
        sha(key).prefix(8).map { byte in String(format: "%02x", byte) }.joined()
    }

    // The one encrypted request of a session: IV, text and an HMAC over message counter 0.
    private func readRequest(_ wire: Wire, _ derive: (String) -> Data) throws -> String {
        let frame = try wire.read(max: 1 << 20)
        let body = Data(frame.dropLast(32))
        guard frame.count >= 64,
              same(Data(frame.suffix(32)), hmac(derive("c-mac"), count(0), body))
        else { throw Broken() }

        let text = try aes(
            kCCDecrypt,
            derive("c-enc"),
            Data(body.prefix(16)),
            Data(body.dropFirst(16)),
        )

        return String(decoding: text, as: UTF8.self)
    }
}
