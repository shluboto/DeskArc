// MagicBridge for Mac - the Settings window, which is also the setup on first start.
import AppKit
import SwiftUI

struct SettingsView: View {
    @ObservedObject var model: Model

    var body: some View {
        Form {
            Section("Bluetooth") {
                HStack {
                    Image(systemName: model.bluetooth
                        ? "checkmark.circle.fill"
                        : "exclamationmark.circle.fill")
                        .foregroundStyle(model.bluetooth ? .green : .orange)
                    Text(model.bluetooth
                        ? "Ready"
                        : model.denied
                            ? "MagicBridge isn't allowed to use Bluetooth"
                            : "Turn on Bluetooth and allow MagicBridge to use it")
                    Spacer()
                    if !model.bluetooth {
                        Button("Open System Settings") {
                            NSWorkspace.shared.open(URL(
                                string: "x-apple.systempreferences:"
                                    + "com.apple.preference.security?Privacy_Bluetooth")!)
                        }
                    }
                }
            }
            Section("Devices that move between Mac and PC") {
                if model.devices.isEmpty {
                    Text("Connect your keyboard and mouse to this Mac first.")
                        .foregroundStyle(.secondary)
                }
                ForEach(model.devices) { d in
                    Toggle(isOn: Binding(get: { d.chosen }, set: { model.choose(d, $0) })) {
                        HStack {
                            Text(d.name.isEmpty ? d.id : d.name)
                            if !d.here {
                                Text("not on this Mac now").foregroundStyle(.secondary)
                            }
                        }
                    }
                }
            }
            Section("PC") {
                LabeledContent("Status", value: model.pc)
                Picker("Switch key", selection: Binding(
                    get: { model.recording ? "record" : model.key.saved },
                    set: { v in
                        if v == "record" {
                            model.record()
                        } else if let k = Hotkey(saved: v) {
                            model.choose(k, k.name())
                        }
                    }
                )) {
                    ForEach(Hotkey.choices, id: \.saved) { Text($0.name()).tag($0.saved) }
                    if !Hotkey.choices.contains(model.key) {
                        Text(model.keyName).tag(model.key.saved)
                    }
                    Text(model.recording
                        ? "Press the keys now…  (⎋ cancels)"
                        : "Press a Combination…")
                        .tag("record")
                }
                if let p = model.keyProblem { Text(p).font(.callout).foregroundStyle(.red) }
                HStack {
                    Button("Test Connection") { model.test() }
                    Button("Bring Here") { model.bringHere() }
                    if let r = model.testResult {
                        Text(r).font(.callout).foregroundStyle(.secondary)
                    }
                }
                if model.notSetUp {
                    Text("To connect a PC, open MagicBridge Settings there and click "
                        + "Connect to Mac…. Keep this window open.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            Section("General") {
                Toggle(
                    "Start with Mac",
                    isOn: Binding(get: { model.atLogin }, set: { model.login($0) }))
                HStack {
                    Button("Copy Diagnosis Report") { model.copyReport() }
                    Button("Show Log") { model.showLog() }
                }
            }
        }
        .formStyle(.grouped)
        .frame(width: 500, height: 600)
    }
}
