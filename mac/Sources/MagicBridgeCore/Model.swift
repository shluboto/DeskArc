// MagicBridge for Mac - what the windows show and change.
import AppKit
import Carbon

final class Model: ObservableObject {
    struct Device: Identifiable {
        let id: String
        let name: String
        var chosen: Bool
        var here: Bool
        var headphones = false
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
    let bridge: Bridge
    let server: LinkServer
    let system: System
    private var timer: Timer?

    // What macOS decides; the tests put their own in.
    struct System {
        var bluetoothDenied: () -> Bool
        var startsAtLogin: () -> Bool
        var setStartAtLogin: (Bool) throws -> Void
    }

    init(_ bridge: Bridge, _ server: LinkServer, _ system: System) {
        self.bridge = bridge
        self.server = server
        self.system = system
    }

    func open() {
        refresh()
        if bridge.devices.isEmpty { // suggest Apple's keyboards and pointing devices
            let apple = devices.filter { device in
                device.name.range(
                    of: "magic (keyboard|mouse|trackpad)",
                    options: [.regularExpression, .caseInsensitive],
                ) != nil
            }

            for device in apple {
                choose(device, true)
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
        devices = deviceList()
        notSetUp = server.key == nil
        pc = bridge.pcOnline
            ? "Connected"
            : notSetUp
                ? "Not set up yet"
                : "Not reachable: is the PC on, and is MagicBridge running there?"
        atLogin = system.startsAtLogin()
    }

    // Keyboards and mice, then headphones. A keyboard or mouse is here while it is paired
    // with this Mac; headphones stay paired and are here while they are connected.
    private func deviceList() -> [Device] {
        let radio = bridge.radio
        let paired = bluetooth ? radio.paired() : []
        let known = bluetooth ? radio.headphones() : []
        let inputs = merge(bridge.devices, paired) { id in
            paired.contains { device in device.address.lowercased() == id }
        }

        let headphones = merge(bridge.headphones, known) { id in
            self.bluetooth && radio.connected(id)
        }

        return inputs + headphones.map { device in
            var device = device
            device.headphones = true

            return device
        }
    }

    // The chosen ones first, then the other ones paired with this Mac.
    private func merge(
        _ chosen: [String],
        _ paired: [(address: String, name: String)],
        here: (String) -> Bool
    ) -> [Device] {
        var list = chosen.map { line in
            let fields = line.split(separator: " ", maxSplits: 1).map(String.init)
            let id = fields[0].lowercased()

            return Device(id: id, name: fields.last ?? id, chosen: true, here: here(id))
        }

        for device in paired {
            let id = device.address.lowercased()
            if list.contains(where: { chosen in chosen.id == id }) { continue }

            list.append(Device(id: id, name: device.name, chosen: false, here: here(id)))
        }

        return list
    }

    func choose(_ device: Device, _ chosen: Bool) {
        let before = device.headphones ? bridge.headphones : bridge.devices
        var lines = before.filter { line in !line.lowercased().hasPrefix(device.id) }
        if chosen { lines.append("\(device.id) \(device.name)") }
        if device.headphones {
            bridge.headphones = lines
        } else {
            bridge.devices = lines
        }

        refresh()
    }

    @Published var keyProblem: String?
    private var monitor: Any?

    func choose(_ key: Hotkey, _ name: String) {
        keyProblem = setKey(key, name)
        if keyProblem == nil {
            self.key = key
            keyName = name
        }
    }

    // Waits for the next key press in the Settings window.
    func record() {
        recording = true
        keyProblem = nil
        pauseKey(true)
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            self?.pressed(
                code: event.keyCode,
                flags: event.modifierFlags,
                chars: event.charactersIgnoringModifiers ?? "",
            )

            return nil
        }
    }

    // The key pressed while recording: Esc alone cancels.
    func pressed(code: UInt16, flags: NSEvent.ModifierFlags, chars: String) {
        stopRecording()
        if code == 53 && flags.isDisjoint(with: .deviceIndependentFlagsMask) { return }

        let mods = (flags.contains(.command) ? cmdKey : 0)
            | (flags.contains(.option) ? optionKey : 0)
            | (flags.contains(.control) ? controlKey : 0)
            | (flags.contains(.shift) ? shiftKey : 0)
        let key = Hotkey(code: UInt32(code), mods: UInt32(mods))

        choose(key, key.name(char: chars))
    }

    func stopRecording() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
        recording = false
        pauseKey(false)
    }

    func test() {
        testResult = "Testing…"
        DispatchQueue.global().async { [self] in
            let result = bridge.test()
            DispatchQueue.main.async { self.testResult = result }
        }
    }

    func login(_ start: Bool) {
        do {
            try system.setStartAtLogin(start)
        } catch {
            bridge.log("start at login: \(error.localizedDescription)")
        }

        refresh()
    }
}
