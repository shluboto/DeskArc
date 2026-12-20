// MagicBridge for Mac - what the windows show and change.
import Foundation

final class Model: ObservableObject {
    struct Device: Identifiable { let id: String, name: String; var chosen: Bool, here: Bool }
    @Published var bluetooth = false
    @Published var denied = false
    @Published var devices: [Device] = []
    @Published var pc = ""
    @Published var atLogin = false
    let bridge: Bridge, server: LinkServer, system: System
    private var timer: Timer?

    // What macOS decides; the tests put their own in.
    struct System {
        var bluetoothDenied: () -> Bool
        var startsAtLogin: () -> Bool
        var setStartAtLogin: (Bool) throws -> Void
    }

    init(_ b: Bridge, _ s: LinkServer, _ y: System) { bridge = b; server = s; system = y }

    func open() {
        refresh()
        if bridge.devices.isEmpty { // suggest Apple's keyboards and pointing devices
            for d in devices where d.name.range(of: "magic (keyboard|mouse|trackpad)", options: [.regularExpression, .caseInsensitive]) != nil { choose(d, true) }
        }
        timer = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in self?.refresh() }
    }
    func close() { timer?.invalidate(); timer = nil }

    func refresh() {
        denied = system.bluetoothDenied()
        bluetooth = bridge.radio.ready
        let paired = bluetooth ? bridge.radio.paired() : [], lines = bridge.devices.map { $0.split(separator: " ", maxSplits: 1).map(String.init) }
        var list = lines.map { l in Device(id: l[0].lowercased(), name: l.count > 1 ? l[1] : l[0], chosen: true, here: paired.contains { $0.address.lowercased() == l[0].lowercased() }) }
        for p in paired where !list.contains(where: { $0.id == p.address.lowercased() }) { list.append(Device(id: p.address.lowercased(), name: p.name, chosen: false, here: true)) }
        devices = list
        pc = bridge.pcOnline ? "Connected" : server.key == nil ? "Not set up yet" : "Not reachable: is the PC on, and is MagicBridge running there?"
        atLogin = system.startsAtLogin()
    }

    func choose(_ d: Device, _ on: Bool) {
        var lines = bridge.devices.filter { !$0.lowercased().hasPrefix(d.id) }
        if on { lines.append("\(d.id) \(d.name)") }
        bridge.devices = lines; refresh()
    }

    func login(_ on: Bool) {
        do { try system.setStartAtLogin(on) } catch { bridge.log("start at login: \(error.localizedDescription)") }
        refresh()
    }
}
