// MagicBridge for Mac - moves the chosen devices and answers the PC's commands.
import Foundation

let appVersion = "2.10.0"

final class Bridge {
    let folder: URL
    let radio: Radio
    let cabled: () -> [String]
    let tell: (String) -> Void
    var ackWait = 130.0
    var grabWait = 75.0
    var giveWait = 20.0
    var headphoneWait = 15.0
    var keyName = "F16" // the switch key, as messages name it
    private let lock = NSLock()
    private var owner = 0
    private var switching = false
    private var take: (id: String, held: [String])?
    private var ack: String?
    private var lastSeen = Date.distantPast
    private var give: String?
    private var given = false
    private var reportRequest: String?
    private var pcReport: (id: String, text: String)?
    private var ping: String?
    private var pong: String?

    init(
        folder: URL,
        radio: Radio,
        cabled: @escaping () -> [String],
        tell: @escaping (String) -> Void
    ) {
        self.folder = folder
        self.radio = radio
        self.cabled = cabled
        self.tell = tell
        try? FileManager.default.createDirectory(
            at: folder,
            withIntermediateDirectories: true,
            attributes: [.posixPermissions: 0o700],
        )
    }

    private func locked<T>(_ body: () -> T) -> T {
        lock.lock()
        defer { lock.unlock() }

        return body()
    }

    // ---- files ----
    var logFile: URL { folder.appendingPathComponent("log.txt") }

    private static let stamp: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss"

        return formatter
    }()

    func log(_ text: String) {
        locked {
            let line = Data("\(Bridge.stamp.string(from: Date())) \(text)\n".utf8)
            if let handle = try? FileHandle(forWritingTo: logFile) {
                handle.seekToEndOfFile()
                handle.write(line)
                try? handle.close()
            } else {
                try? line.write(to: logFile)
            }
        }
    }

    func say(_ text: String) {
        log(text)
        tell(text)
    }

    private func logTail() -> String {
        let text = (try? String(contentsOf: logFile, encoding: .utf8)) ?? ""

        return text
            .split(separator: "\n")
            .suffix(40)
            .joined(separator: "\n")
    }

    // The chosen devices, as "address name" lines.
    var devices: [String] {
        get { list("devices") }
        set { save(newValue, "devices") }
    }

    // Keyboards first: devices are paired one after the other, and a resting mouse that
    // doesn't answer would hold up the keyboard whose key was just pressed. Saved, because
    // macOS may forget what a device is while the PC has it.
    func orderedDevices() -> [String] {
        let saved = devices
        let keyboards = saved.filter { line in radio.isKeyboard(address(line)) }
        let ordered = keyboards + saved.filter { line in !keyboards.contains(line) }
        if ordered != saved { devices = ordered }

        return ordered
    }

    func list(_ name: String) -> [String] {
        let file = folder.appendingPathComponent(name)
        let text = (try? String(contentsOf: file, encoding: .utf8)) ?? ""

        return text
            .split(separator: "\n")
            .map(String.init)
            .filter { line in isAddress(address(line)) }
    }

    func save(_ list: [String], _ name: String) {
        let text = list.joined(separator: "\n") + "\n"
        try? text.write(
            to: folder.appendingPathComponent(name),
            atomically: true,
            encoding: .utf8,
        )
    }

    func address(_ line: String) -> String {
        String(line.prefix { character in character != " " })
    }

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
        for address in list {
            log("release \(address)")
            radio.unpair(address)
        }
    }

    func grab(_ list: [String]) -> String {
        let attempt = newOwner()
        let end = Date().addingTimeInterval(grabWait)
        while Date() < end {
            var allConnected = true
            for address in list {
                if locked({ owner != attempt }) { return "FAILED" }
                if radio.connected(address) { continue }

                // drop this Mac's old pairing; the device only keeps its newest one
                radio.unpair(address)
                let paired = radio.pair(address)
                let connected = radio.connect(address)
                log("grab \(address): pair \(paired), connect \(connected)")
                if !radio.connected(address) { allConnected = false }
            }

            if allConnected { return "GRABBED" }
            Thread.sleep(forTimeInterval: 1)
        }

        let missing = list.filter { address in !radio.connected(address) }

        return (["FAILED"] + missing).joined(separator: " ")
    }

    var isSwitching: Bool { locked { switching } }

    // Only one switch at a time: false when one is already running.
    private func beginSwitch() -> Bool {
        locked { () -> Bool in
            if switching { return false }
            switching = true

            return true
        }
    }

    // Hands the devices to the PC. Runs in the background.
    func toPC() {
        guard beginSwitch() else { return }
        defer { locked { switching = false } }

        log("to the PC")
        guard let held = devicesToHandOver() else { return }

        let addresses = held.map(address)
        say("Moving to the PC. Click the mouse once to wake it.")
        Thread.sleep(forTimeInterval: 0.7) // let F16 come up first
        release(addresses)
        let answer = waitForAck(held)
        if answer == "ok" { return say("Keyboard and mouse are on the PC.") }

        takeBack(answer, addresses)
    }

    // The chosen devices this Mac holds, or nil after saying why nothing can move.
    private func devicesToHandOver() -> [String]? {
        let currentStatus = status
        guard currentStatus == "READY" else {
            say("Not ready: \(currentStatus).")
            return nil
        }

        guard pcOnline else {
            say("The PC isn't reachable. Nothing was changed.")
            return nil
        }

        let cable = cabled()
        guard cable.isEmpty else {
            say("Unplug the cable first (\(cable.joined(separator: " and "))), "
                + "then press \(keyName) again. Nothing was changed.")
            return nil
        }

        let pairedAddresses = Set(radio.paired().map { device in device.address.lowercased() })
        let held = orderedDevices().filter { line in
            pairedAddresses.contains(address(line).lowercased())
        }

        guard !held.isEmpty else {
            say("Keyboard and mouse aren't on this Mac. Nothing was changed.")
            return nil
        }

        return held
    }

    // Offers the devices to a listening PC and waits for its "ok" or "fail <addresses>".
    private func waitForAck(_ held: [String]) -> String? {
        locked {
            ack = nil
            take = (UUID().uuidString, held)
        }

        let end = Date().addingTimeInterval(ackWait)
        while Date() < end && locked({ ack == nil }) { Thread.sleep(forTimeInterval: 0.2) }

        return locked { () -> String? in
            take = nil

            return ack
        }
    }

    // Takes back what didn't arrive on the PC, or everything when it didn't answer.
    private func takeBack(_ answer: String?, _ addresses: [String]) {
        let failed = (answer ?? "")
            .split(separator: " ")
            .dropFirst()
            .map(String.init)
            .filter(isAddress)
        say(failed.isEmpty
            ? "The PC couldn't connect. Taking them back: click the mouse once to wake it."
            : "Only part arrived on the PC. "
                + "Taking the rest back: click the mouse once to wake it.")
        let result = grab(failed.isEmpty ? addresses : failed)

        log("taking back: \(result)")
    }

    // Fetches the chosen devices to this Mac, also when the PC is off. A PC that is on lets go
    // of them first.
    func bringHere() {
        guard beginSwitch() else { return }
        defer { locked { switching = false } }

        log("to this Mac")
        guard radio.ready else { return say("Not ready: \(status).") }

        let missing = orderedDevices()
            .map(address)
            .filter { address in !radio.connected(address) }
        guard !missing.isEmpty else {
            return say(devices.isEmpty
                ? "Choose your keyboard and mouse in Settings first."
                : "Keyboard and mouse are already on this Mac.")
        }

        if pcOnline { askPCToLetGo() }
        say("Bringing keyboard and mouse to this Mac. Click the mouse once to wake it.")
        let result = grab(missing)
        log("bring here: \(result)")

        say(result == "GRABBED"
            ? "Keyboard and mouse are on this Mac."
            : "Not everything arrived. Switch the device off and on, "
                + "or plug it into this Mac with its cable.")
    }

    private func askPCToLetGo() {
        locked {
            given = false
            give = UUID().uuidString
        }

        let end = Date().addingTimeInterval(giveWait)
        while Date() < end && !locked({ given }) { Thread.sleep(forTimeInterval: 0.2) }
        locked { give = nil }

        log(locked { given } ? "the PC let go of them" : "no answer from the PC")
    }

    // ---- commands from the PC ----
    // send returns false once the connection is gone.
    func answer(_ request: String, send: (String) -> Bool) {
        let cut = request.firstIndex(of: "\n") ?? request.endIndex
        let words = request[..<cut].split(separator: " ").map(String.init)
        let named = words.dropFirst().filter(isAddress)
        let list = named.isEmpty ? orderedDevices().map(address) : Array(named)
        switch words.first ?? "" {
        case "status":
            _ = send(status)
        case "devices": // during a switch: only what this Mac had
            let offered = locked { take?.held } ?? orderedDevices()
            _ = send(offered.joined(separator: "\n"))
        case "headphones": // "headphones here": only the ones connected to this Mac
            let chosen = words.contains("here") ? headphonesHere : headphones
            _ = send(chosen.joined(separator: "\n"))
        case "connect":
            _ = send(connectHeadphones(Array(named)))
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
                let text = String(request[request.index(after: cut)...])
                locked { pcReport = (words[1], text) }
            }
        case "listen":
            listen(send)
        default:
            log("unknown command")
        }
    }

    // The PC keeps this open. Every listening connection passes on each request once.
    private func listen(_ send: (String) -> Bool) {
        var seenTake = ""
        var seenReport = ""
        var seenGive = ""
        var seenPing = ""
        var tick = 0
        while true {
            let (takeId, reportId, giveId, pingId) = locked {
                (take?.id, reportRequest, give, ping)
            }

            if fresh(takeId, &seenTake) != nil, !send("TAKE") { return }
            if fresh(giveId, &seenGive) != nil, !send("GIVE") { return }
            if let id = fresh(reportId, &seenReport), !send("REPORT \(id)") { return }
            if let id = fresh(pingId, &seenPing), !send("PING \(id)") { return }

            if tick % 10 == 0 {
                if !send(".") { return }
                locked { lastSeen = Date() }
            }

            tick += 1
            Thread.sleep(forTimeInterval: 0.3)
        }
    }

    // A request this connection hasn't passed on yet, which it then counts as passed on.
    private func fresh(_ id: String?, _ seen: inout String) -> String? {
        guard let id, id != seen else { return nil }

        seen = id

        return id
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

        let text = macReport()
        let end = Date().addingTimeInterval(pcOnline ? 20 : 0)
        while Date() < end && locked({ pcReport?.id != id }) {
            Thread.sleep(forTimeInterval: 0.1)
        }

        let answer = locked { pcReport }

        return text + (answer?.id == id
            ? answer!.text
            : "===== PC: no answer (is it on, and is MagicBridge running there?)")
    }

    private func macReport() -> String {
        let system = ProcessInfo.processInfo.operatingSystemVersionString
        let now = Bridge.stamp.string(from: Date())
        var text = "===== MagicBridge Mac \(appVersion), \(now)\n"
            + "macOS: \(system)\n"
        text += "status: \(status), PC: \(pcOnline ? "connected" : "NOT connected"), "
            + "cables: \(cabled().joined(separator: ", "))\ndevices:\n"
        for device in devices {
            text += "  \(device): connected=\(radio.connected(address(device)))\n"
        }

        for line in headphones {
            text += "  headphones \(line): connected=\(radio.connected(address(line)))\n"
        }

        return text + "--- Mac log\n\(logTail())\n\n"
    }
}
