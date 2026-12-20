// MagicBridge for Mac - the Settings window, which is also the setup on first start.
import AppKit
import CoreBluetooth
import ServiceManagement
import SwiftUI

final class Model: ObservableObject {
    struct Device: Identifiable { let id: String, name: String; var chosen: Bool, here: Bool }
    @Published var bluetooth = false
    @Published var denied = false
    @Published var devices: [Device] = []
    @Published var pc = ""
    @Published var atLogin = false
    let bridge: Bridge, server: LinkServer
    private var timer: Timer?

    init(_ b: Bridge, _ s: LinkServer) { bridge = b; server = s }

    func open() {
        refresh()
        if bridge.devices.isEmpty { // suggest Apple's keyboards and pointing devices
            for d in devices where d.name.range(of: "magic (keyboard|mouse|trackpad)", options: [.regularExpression, .caseInsensitive]) != nil { choose(d, true) }
        }
        timer = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in self?.refresh() }
    }
    func close() { timer?.invalidate(); timer = nil }

    func refresh() {
        denied = [.denied, .restricted].contains(CBManager.authorization)
        bluetooth = bridge.radio.ready
        let paired = bluetooth ? bridge.radio.paired() : [], lines = bridge.devices.map { $0.split(separator: " ", maxSplits: 1).map(String.init) }
        var list = lines.map { l in Device(id: l[0].lowercased(), name: l.count > 1 ? l[1] : l[0], chosen: true, here: paired.contains { $0.address.lowercased() == l[0].lowercased() }) }
        for p in paired where !list.contains(where: { $0.id == p.address.lowercased() }) { list.append(Device(id: p.address.lowercased(), name: p.name, chosen: false, here: true)) }
        devices = list
        pc = bridge.pcOnline ? "Connected" : server.key == nil ? "Not set up yet" : "Not reachable: is the PC on, and is MagicBridge running there?"
        atLogin = SMAppService.mainApp.status == .enabled
    }

    func choose(_ d: Device, _ on: Bool) {
        var lines = bridge.devices.filter { !$0.lowercased().hasPrefix(d.id) }
        if on { lines.append("\(d.id) \(d.name)") }
        bridge.devices = lines; refresh()
    }

    func login(_ on: Bool) {
        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { bridge.log("start at login: \(error.localizedDescription)") }
        refresh()
    }
}

struct SettingsView: View {
    @ObservedObject var model: Model

    var body: some View {
        Form {
            Section("1. Bluetooth") {
                HStack {
                    Image(systemName: model.bluetooth ? "checkmark.circle.fill" : "exclamationmark.circle.fill").foregroundStyle(model.bluetooth ? .green : .orange)
                    Text(model.bluetooth ? "Ready" : model.denied ? "MagicBridge isn't allowed to use Bluetooth" : "Turn on Bluetooth and allow MagicBridge to use it")
                    Spacer()
                    if !model.bluetooth {
                        Button("Open System Settings") { NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Bluetooth")!) }
                    }
                }
            }
            Section("2. Devices that move between Mac and PC") {
                if model.devices.isEmpty { Text("Connect your keyboard and mouse to this Mac first.").foregroundStyle(.secondary) }
                ForEach(model.devices) { d in
                    Toggle(isOn: Binding(get: { d.chosen }, set: { model.choose(d, $0) })) {
                        HStack { Text(d.name.isEmpty ? d.id : d.name); if !d.here { Text("not on this Mac now").foregroundStyle(.secondary) } }
                    }
                }
            }
            Section("3. PC") {
                LabeledContent("Status", value: model.pc)
                Text("To connect a PC, open MagicBridge there and choose Switch PC / Mac > Connect to Mac. Keep this window open.")
                    .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            }
            Section { Toggle("Start with Mac", isOn: Binding(get: { model.atLogin }, set: { model.login($0) })) }
        }
        .formStyle(.grouped).frame(width: 480, height: 470)
    }
}
