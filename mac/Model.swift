// MagicBridge for Mac - what the windows show and change.
import AppKit
import Carbon

final class Model: ObservableObject {
    struct Device: Identifiable {
        let id: String, name: String
        var chosen: Bool, here: Bool
    }

    @Published var bluetooth = false
    @Published var denied = false
    @Published var devices: [Device] = []
    @Published var pc = ""
    @Published var atLogin = false
    @Published var recording = false
    @Published var notSetUp = true
    @Published var testResult: String?
    // Menu actions that the Settings window offers too; the app fills them in.
    var bringHere: () -> Void = {}
    var copyReport: () -> Void = {}
    var showLog: () -> Void = {}
    // The switch key; setKey answers why a key can't be used, or nil. pauseKey stops it
    // while a new one is pressed.
    @Published var key = Hotkey.f16
    @Published var keyName = "F16"
    var setKey: (Hotkey, String) -> String? = { _, _ in nil }
    var pauseKey: (Bool) -> Void = { _ in }
    let bridge: Bridge, server: LinkServer, system: System
    private var timer: Timer?

    // What macOS decides; the tests put their own in.
    struct System {
        var bluetoothDenied: () -> Bool
        var startsAtLogin: () -> Bool
        var setStartAtLogin: (Bool) throws -> Void
    }

    init(_ b: Bridge, _ s: LinkServer, _ y: System) {
        bridge = b
        server = s
        system = y
    }

    func open() {
        refresh()
        if bridge.devices.isEmpty { // suggest Apple's keyboards and pointing devices
            for d in devices
            where d.name.range(
                of: "magic (keyboard|mouse|trackpad)",
                options: [.regularExpression, .caseInsensitive]) != nil {
                choose(d, true)
            }
        }
        timer = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in
            self?.refresh()
        }
    }

    func close() {
        timer?.invalidate()
        timer = nil
        if recording { stopRecording() }
    }

    func refresh() {
        denied = system.bluetoothDenied()
        bluetooth = bridge.radio.ready
        let paired = bluetooth ? bridge.radio.paired() : []
        let lines = bridge.devices.map {
            $0.split(separator: " ", maxSplits: 1).map(String.init)
        }
        var list = lines.map { l in
            Device(
                id: l[0].lowercased(),
                name: l.count > 1 ? l[1] : l[0],
                chosen: true,
                here: paired.contains { $0.address.lowercased() == l[0].lowercased() })
        }
        for p in paired where !list.contains(where: { $0.id == p.address.lowercased() }) {
            list.append(
                Device(id: p.address.lowercased(), name: p.name, chosen: false, here: true))
        }
        devices = list
        notSetUp = server.key == nil
        pc = bridge.pcOnline
            ? "Connected"
            : notSetUp
                ? "Not set up yet"
                : "Not reachable: is the PC on, and is MagicBridge running there?"
        atLogin = system.startsAtLogin()
    }

    func choose(_ d: Device, _ on: Bool) {
        var lines = bridge.devices.filter { !$0.lowercased().hasPrefix(d.id) }
        if on { lines.append("\(d.id) \(d.name)") }
        bridge.devices = lines
        refresh()
    }

    @Published var keyProblem: String?
    private var monitor: Any?

    func choose(_ k: Hotkey, _ name: String) {
        keyProblem = setKey(k, name)
        if keyProblem == nil {
            key = k
            keyName = name
        }
    }

    // Waits for the next key press in the Settings window.
    func record() {
        recording = true
        keyProblem = nil
        pauseKey(true)
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            self?.pressed(
                code: e.keyCode,
                flags: e.modifierFlags,
                chars: e.charactersIgnoringModifiers ?? "")
            return nil
        }
    }

    // The key pressed while recording: Esc alone cancels.
    func pressed(code: UInt16, flags: NSEvent.ModifierFlags, chars: String) {
        stopRecording()
        if code == 53 && flags.intersection(.deviceIndependentFlagsMask).isEmpty { return }
        let mods = (flags.contains(.command) ? cmdKey : 0)
            | (flags.contains(.option) ? optionKey : 0)
            | (flags.contains(.control) ? controlKey : 0)
            | (flags.contains(.shift) ? shiftKey : 0)
        let k = Hotkey(code: UInt32(code), mods: UInt32(mods))
        choose(k, k.name(char: chars))
    }

    func stopRecording() {
        if let m = monitor { NSEvent.removeMonitor(m) }
        monitor = nil
        recording = false
        pauseKey(false)
    }

    func test() {
        testResult = "Testing…"
        DispatchQueue.global().async { [self] in
            let r = bridge.test()
            DispatchQueue.main.async { self.testResult = r }
        }
    }

    func login(_ on: Bool) {
        do {
            try system.setStartAtLogin(on)
        } catch {
            bridge.log("start at login: \(error.localizedDescription)")
        }
        refresh()
    }
}
