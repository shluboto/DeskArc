// MagicBridge for Mac - the Settings window, which is also the setup on first start.
import AppKit
import SwiftUI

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
            Section("Switch key") {
                Picker("Moves keyboard and mouse", selection: Binding(get: { model.recording ? "record" : model.key.saved }, set: { v in
                    if v == "record" { model.record() } else if let k = Hotkey(saved: v) { model.choose(k, k.name()) }
                })) {
                    ForEach(Hotkey.choices, id: \.saved) { Text($0.name()).tag($0.saved) }
                    if !Hotkey.choices.contains(model.key) { Text(model.keyName).tag(model.key.saved) }
                    Text(model.recording ? "Press the keys now…  (⎋ cancels)" : "Press a Combination…").tag("record")
                }
                if let p = model.keyProblem { Text(p).font(.callout).foregroundStyle(.red) }
            }
            Section { Toggle("Start with Mac", isOn: Binding(get: { model.atLogin }, set: { model.login($0) })) }
        }
        .formStyle(.grouped).frame(width: 480, height: 470)
    }
}
