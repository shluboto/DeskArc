// MagicBridge for Mac - moves the chosen devices and answers the PC's commands.
import Foundation

let appVersion = "2.9.9"

final class Bridge {
    let dir: URL, radio: Radio, cabled: () -> [String], tell: (String) -> Void
    var ackWait = 130.0, grabWait = 75.0, giveWait = 20.0
    var keyName = "F16" // the switch key, as messages name it
    private let lock = NSLock()
    private var owner = 0, switching = false
    private var take: (id: String, held: [String])?, ack: String?, lastSeen = Date.distantPast
    private var give: String?, given = false
    private var reportRequest: String?, pcReport: (id: String, text: String)?
    private var ping: String?, pong: String?

    init(
        dir: URL,
        radio: Radio,
        cabled: @escaping () -> [String],
        tell: @escaping (String) -> Void
    ) {
        self.dir = dir
        self.radio = radio
        self.cabled = cabled
        self.tell = tell
        try? FileManager.default.createDirectory(
            at: dir,
            withIntermediateDirectories: true,
            attributes: [.posixPermissions: 0o700])
    }

    private func locked<T>(_ f: () -> T) -> T {
        lock.lock()
        defer { lock.unlock() }
        return f()
    }

    // ---- files ----
    var logFile: URL { dir.appendingPathComponent("log.txt") }
    private static let stamp: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        return f
    }()

    func log(_ s: String) {
        locked {
            let line = Data("\(Bridge.stamp.string(from: Date())) \(s)\n".utf8)
            if let h = try? FileHandle(forWritingTo: logFile) {
                h.seekToEndOfFile()
                h.write(line)
                try? h.close()
            } else {
                try? line.write(to: logFile)
            }
        }
    }

    private func say(_ s: String) {
        log(s)
        tell(s)
    }

    private func logTail() -> String {
        ((try? String(contentsOf: logFile, encoding: .utf8)) ?? "")
            .split(separator: "\n")
            .suffix(40)
            .joined(separator: "\n")
    }

    // The chosen devices, as "address name" lines.
    var devices: [String] {
        get {
            let file = dir.appendingPathComponent("devices")
            return ((try? String(contentsOf: file, encoding: .utf8)) ?? "")
                .split(separator: "\n")
                .map(String.init)
                .filter { isAddress(address($0)) }
        }
        set {
            try? (newValue.joined(separator: "\n") + "\n").write(
                to: dir.appendingPathComponent("devices"), atomically: true, encoding: .utf8)
        }
    }

    private func address(_ line: String) -> String { String(line.prefix { $0 != " " }) }

    // ---- state ----
    var pcOnline: Bool { locked { Date().timeIntervalSince(lastSeen) < 10 } }

    var status: String {
        if !radio.ready { return "Bluetooth is off, or MagicBridge is not allowed to use it" }
        return devices.isEmpty ? "No devices chosen yet" : "READY"
    }

    // ---- moving devices ----
    // ends an attempt that is still running
    private func newOwner() -> Int {
        locked {
            owner += 1
            return owner
        }
    }

    func release(_ list: [String]) {
        _ = newOwner()
        for a in list {
            log("release \(a)")
            radio.unpair(a)
        }
    }

    func grab(_ list: [String]) -> String {
        let me = newOwner(), end = Date().addingTimeInterval(grabWait)
        while Date() < end {
            var all = true
            for a in list {
                if locked({ owner != me }) { return "FAILED" }
                if radio.connected(a) { continue }
                // drop this Mac's old pairing; the device only keeps its newest one
                radio.unpair(a)
                let p = radio.pair(a), c = radio.connect(a)
                log("grab \(a): pair \(p), connect \(c)")
                if !radio.connected(a) { all = false }
            }
            if all { return "GRABBED" }
            Thread.sleep(forTimeInterval: 1)
        }
        return (["FAILED"] + list.filter { !radio.connected($0) }).joined(separator: " ")
    }

    // Hands the devices to the PC. Runs in the background; only one switch at a time.
    func toPC() {
        let busy = locked { () -> Bool in
            if switching { return true }
            switching = true
            return false
        }
        if busy { return }
        defer { locked { switching = false } }
        log("to the PC")
        let s = status
        guard s == "READY" else { return say("Not ready: \(s).") }
        guard pcOnline else { return say("The PC isn't reachable. Nothing was changed.") }
        let cable = cabled()
        guard cable.isEmpty else {
            return say("Unplug the cable first (\(cable.joined(separator: " and "))), "
                + "then press \(keyName) again. Nothing was changed.")
        }
        let have = Set(radio.paired().map { $0.address.lowercased() })
        let held = devices.filter { have.contains(address($0).lowercased()) }
        let mine = held.map(address)
        guard !mine.isEmpty else {
            return say("Keyboard and mouse aren't on this Mac. Nothing was changed.")
        }
        say("Moving to the PC. Click the mouse once to wake it.")
        Thread.sleep(forTimeInterval: 0.7) // let F16 come up first
        release(mine)
        locked {
            ack = nil
            take = (UUID().uuidString, held)
        }

        let end = Date().addingTimeInterval(ackWait)
        while Date() < end && locked({ ack == nil }) { Thread.sleep(forTimeInterval: 0.2) }
        let answer = locked { () -> String? in
            take = nil
            return ack
        }
        if answer == "ok" { return say("Keyboard and mouse are on the PC.") }
        let back = (answer ?? "").split(separator: " ")
            .dropFirst()
            .map(String.init)
            .filter(isAddress)
        say(back.isEmpty
            ? "The PC couldn't connect. Taking them back: click the mouse once to wake it."
            : "Only part arrived on the PC. "
                + "Taking the rest back: click the mouse once to wake it.")
        let r = grab(back.isEmpty ? mine : back)
        log("taking back: \(r)")
    }

    // Fetches the chosen devices to this Mac, also when the PC is off. A PC that is on lets go
    // of them first.
    func bringHere() {
        let busy = locked { () -> Bool in
            if switching { return true }
            switching = true
            return false
        }
        if busy { return }
        defer { locked { switching = false } }
        log("to this Mac")
        guard radio.ready else { return say("Not ready: \(status).") }
        let missing = devices.map(address).filter { !radio.connected($0) }
        guard !missing.isEmpty else {
            return say(devices.isEmpty
                ? "Choose your keyboard and mouse in Settings first."
                : "Keyboard and mouse are already on this Mac.")
        }
        if pcOnline {
            locked {
                given = false
                give = UUID().uuidString
            }
            let end = Date().addingTimeInterval(giveWait)
            while Date() < end && !locked({ given }) { Thread.sleep(forTimeInterval: 0.2) }
            locked { give = nil }
            log(locked { given } ? "the PC let go of them" : "no answer from the PC")
        }
        say("Bringing keyboard and mouse to this Mac. Click the mouse once to wake it.")
        let r = grab(missing)
        log("bring here: \(r)")
        say(r == "GRABBED"
            ? "Keyboard and mouse are on this Mac."
            : "Not everything arrived. Switch the device off and on, "
                + "or plug it into this Mac with its cable.")
    }

    // ---- commands from the PC ----
    // send returns false once the connection is gone.
    func answer(_ request: String, send: (String) -> Bool) {
        let cut = request.firstIndex(of: "\n") ?? request.endIndex
        let words = request[..<cut].split(separator: " ").map(String.init)
        let named = words.dropFirst().filter(isAddress)
        let list = named.isEmpty ? devices.map(address) : Array(named)
        switch words.first ?? "" {
        case "status":
            _ = send(status)
        case "devices": // during a switch: only what this Mac had
            _ = send((locked { take?.held } ?? devices).joined(separator: "\n"))
        case "grab":
            _ = send(grab(list))
        case "release":
            release(list)
        case "ok", "fail":
            locked { ack = words.joined(separator: " ") }
        case "released":
            locked { given = true }
        case "maclog":
            _ = send(logTail())
        case "pong":
            if words.count == 2 { locked { pong = words[1] } }
        case "pcreport":
            if words.count == 2, cut < request.endIndex {
                locked { pcReport = (words[1], String(request[request.index(after: cut)...])) }
            }
        case "listen":
            listen(send)
        default:
            log("unknown command")
        }
    }

    // The PC keeps this open. Every listening connection passes on each request once.
    private func listen(_ send: (String) -> Bool) {
        var seen = "", reported = "", gave = "", pinged = "", n = 0
        while true {
            let (t, r, g, p) = locked { (take?.id, reportRequest, give, ping) }
            if let t, t != seen {
                seen = t
                if !send("TAKE") { return }
            }
            if let g, g != gave {
                gave = g
                if !send("GIVE") { return }
            }
            if let r, r != reported {
                reported = r
                if !send("REPORT \(r)") { return }
            }
            if let p, p != pinged {
                pinged = p
                if !send("PING \(p)") { return }
            }
            if n % 10 == 0 {
                if !send(".") { return }
                locked { lastSeen = Date() }
            }
            n += 1
            Thread.sleep(forTimeInterval: 0.3)
        }
    }

    // ---- Test Connection: the PC answers over a connection of its own, which proves the key
    // and the way back ----
    var pingWait: TimeInterval = 10

    func test() -> String {
        if !pcOnline {
            return "The PC isn't connected. Is it on, and is MagicBridge running there?"
        }
        let id = "p\(getpid())-\(Int(Date().timeIntervalSince1970 * 1000))"
        locked { ping = id }
        defer { locked { ping = nil } }
        let end = Date().addingTimeInterval(pingWait)
        while Date() < end && locked({ pong != id }) { Thread.sleep(forTimeInterval: 0.1) }
        return locked { pong == id }
            ? "The PC answers. Switching works."
            : "The PC didn't answer. Update MagicBridge on the PC, or restart it there."
    }

    // ---- diagnosis report of both computers ----
    func report() -> String {
        let id = "r\(getpid())-\(Int(Date().timeIntervalSince1970))"
        locked { reportRequest = id }
        defer { locked { reportRequest = nil } }
        var t = "===== MagicBridge Mac \(appVersion), \(Bridge.stamp.string(from: Date()))\n"
            + "macOS: \(ProcessInfo.processInfo.operatingSystemVersionString)\n"
        t += "status: \(status), PC: \(pcOnline ? "connected" : "NOT connected"), "
            + "cables: \(cabled().joined(separator: ", "))\ndevices:\n"
        for d in devices { t += "  \(d): connected=\(radio.connected(address(d)))\n" }
        t += "--- Mac log\n\(logTail())\n\n"
        let end = Date().addingTimeInterval(pcOnline ? 20 : 0)
        while Date() < end && locked({ pcReport?.id != id }) {
            Thread.sleep(forTimeInterval: 0.1)
        }
        let pc = locked { pcReport }
        return t + (pc?.id == id
            ? pc!.text
            : "===== PC: no answer (is it on, and is MagicBridge running there?)")
    }
}
