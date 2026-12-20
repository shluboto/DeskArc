// MagicBridge Helper: does the Bluetooth part for MagicBridge on the Mac.
// It runs in your login session (where macOS allows Bluetooth) and answers requests that
// mb.sh leaves in ~/.magicbridge. Only these actions exist: power state, paired list,
// is-connected / connect / pair / unpair for one device address.
// It also catches the F16 key anywhere, and shows the MB menu in the menu bar.
import AppKit
import Carbon
import IOBluetooth

let fm = FileManager.default
let dir = fm.homeDirectoryForCurrentUser.appendingPathComponent(".magicbridge")

func isAddress(_ s: String) -> Bool {
    return s.range(of: "^[0-9a-fA-F]{2}([-:][0-9a-fA-F]{2}){5}$", options: .regularExpression) != nil
}

final class Pairing: NSObject {
    var finished = false
    var result: IOReturn = -1
    @objc(devicePairingFinished:error:) func pairingFinished(_ sender: Any!, error: IOReturn) {
        result = error; finished = true
    }
    @objc(devicePairingUserConfirmationRequest:numericValue:) func confirm(_ sender: Any!, numericValue: BluetoothNumericValue) {
        (sender as? IOBluetoothDevicePair)?.replyUserConfirmation(true)
    }
}

func spin(_ seconds: Double, until done: () -> Bool) {
    let end = Date().addingTimeInterval(seconds)
    while !done() && Date() < end { RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.1)) }
}

func handle(_ a: [String]) -> (Int32, String) {
    guard let cmd = a.first else { return (2, "empty request") }
    if a.count == 1 && cmd == "--power" {
        let on = IOBluetoothHostController.default()?.powerState == kBluetoothHCIPowerStateON
        return (0, on ? "1" : "0")
    }
    if a.count == 1 && cmd == "--paired" {
        let list = (IOBluetoothDevice.pairedDevices() as? [IOBluetoothDevice]) ?? []
        return (0, list.map { "address: \($0.addressString ?? ""), paired, name: \"\($0.name ?? "")\"" }.joined(separator: "\n"))
    }
    guard a.count == 2, isAddress(a[1]), ["--is-connected", "--connect", "--unpair", "--pair"].contains(cmd) else { return (2, "not allowed") }
    guard let dev = IOBluetoothDevice(addressString: a[1]) else { return (1, "unknown device") }
    switch cmd {
    case "--is-connected":
        return (0, dev.isConnected() ? "1" : "0")
    case "--connect":
        let r = dev.openConnection()
        return (r == 0 ? 0 : 1, "\(r)")
    case "--unpair":
        let sel = Selector(("remove"))
        guard dev.responds(to: sel) else { return (1, "unpairing not available") }
        _ = dev.perform(sel)
        return (0, "")
    default: // --pair
        guard let pair = IOBluetoothDevicePair(device: dev) else { return (1, "pairing not available") }
        let p = Pairing()
        pair.delegate = p
        let r = pair.start()
        if r != 0 { return (1, "pairing could not start: \(r)") }
        spin(30) { p.finished }
        if !p.finished { pair.stop(); return (1, "pairing timed out") }
        withExtendedLifetime(p) {}
        return (p.result == 0 ? 0 : 1, "\(p.result)")
    }
}

var busy = false
func serve() {
    if busy { return }
    busy = true; defer { busy = false }
    guard let files = try? fm.contentsOfDirectory(atPath: dir.path) else { return }
    for f in files where f.hasPrefix("req.") && !f.hasSuffix(".tmp") {
        let url = dir.appendingPathComponent(f)
        let text = (try? String(contentsOf: url, encoding: .utf8)) ?? ""
        try? fm.removeItem(at: url)
        let (rc, out) = handle(text.split(separator: "\n").map(String.init))
        let id = String(f.dropFirst(4))
        let tmp = dir.appendingPathComponent("resp.\(id).tmp")
        try? "\(rc)\n\(out)\n".write(to: tmp, atomically: false, encoding: .utf8)
        try? fm.moveItem(at: tmp, to: dir.appendingPathComponent("resp.\(id)"))
    }
}

// F16 anywhere: move keyboard and mouse to the PC (runs mb.sh to-pc; one switch at a time).
var job: Process?
func startToPC() {
    if let j = job, j.isRunning { return }
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/bin/bash")
    p.arguments = [dir.appendingPathComponent("mb.sh").path, "to-pc"]
    var env = ProcessInfo.processInfo.environment
    env["MB_FROM"] = "F16"
    env.removeValue(forKey: "MB_HELPER")
    p.environment = env
    do { try p.run(); job = p } catch { job = nil }
}

var hotKey: EventHotKeyRef?
func registerF16() {
    var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
    InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in
        startToPC()
        return noErr
    }, 1, &spec, nil, nil)
    let id = EventHotKeyID(signature: OSType(0x4D425247), id: 1)
    RegisterEventHotKey(UInt32(kVK_F16), 0, id, GetApplicationEventTarget(), 0, &hotKey)
}

// Runs mb.sh with the given arguments in the background and hands its output to `done` on the main thread.
func runScript(_ args: [String], done: @escaping (String) -> Void) {
    DispatchQueue.global().async {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/bash")
        p.arguments = [dir.appendingPathComponent("mb.sh").path] + args
        var env = ProcessInfo.processInfo.environment
        env.removeValue(forKey: "MB_HELPER")
        p.environment = env
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = pipe
        var text = ""
        do {
            try p.run()
            let data = pipe.fileHandleForReading.readDataToEndOfFile()
            p.waitUntilExit()
            text = String(decoding: data, as: UTF8.self)
        } catch {
            text = "Couldn't run mb.sh: \(error)"
        }
        DispatchQueue.main.async { done(text.trimmingCharacters(in: .whitespacesAndNewlines)) }
    }
}

func show(_ title: String, _ text: String) {
    NSApp.activate(ignoringOtherApps: true)
    let a = NSAlert()
    a.messageText = title
    a.informativeText = text
    a.runModal()
}

// The "MB" icon in the menu bar.
final class MenuBar: NSObject {
    let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)

    override init() {
        super.init()
        item.button?.title = "MB"
        let m = NSMenu()
        add(m, "Move keyboard and mouse to the PC  (F16)", #selector(toPC))
        m.addItem(NSMenuItem.separator())
        add(m, "Test connection", #selector(test))
        add(m, "Copy diagnosis report (Mac + PC)", #selector(report))
        add(m, "Open log", #selector(openLog))
        m.addItem(NSMenuItem.separator())
        add(m, "Install update from Downloads", #selector(update))
        add(m, "Quit MagicBridge Helper", #selector(quit))
        item.menu = m
    }

    func add(_ m: NSMenu, _ title: String, _ action: Selector) {
        let i = NSMenuItem(title: title, action: action, keyEquivalent: "")
        i.target = self
        m.addItem(i)
    }

    @objc func toPC() { startToPC() }

    @objc func test() {
        runScript(["check"]) { out in show("MagicBridge", out) }
    }

    @objc func report() {
        item.button?.title = "MB…"
        runScript(["report"]) { out in
            self.item.button?.title = "MB"
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(out, forType: .string)
            try? out.write(to: dir.appendingPathComponent("report.txt"), atomically: true, encoding: .utf8)
            show("Diagnosis report copied", "Paste it into the chat with cmd+V.")
        }
    }

    @objc func openLog() {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/open")
        p.arguments = ["-e", dir.appendingPathComponent("log").path]
        try? p.run()
    }

    @objc func update() {
        runScript(["update"]) { out in show("MagicBridge update", out) }
    }

    @objc func quit() { NSApp.terminate(nil) }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)                    // no Dock icon
_ = IOBluetoothHostController.default()?.powerState   // asks for Bluetooth access on first start
let menuBar = MenuBar()
registerF16()
// .common: keeps answering while a menu or message window is open
RunLoop.main.add(Timer(timeInterval: 0.2, repeats: true) { _ in serve() }, forMode: .common)
app.run()
