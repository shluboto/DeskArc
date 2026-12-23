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
                            let settings = "x-apple.systempreferences:"
                                + "com.apple.preference.security?Privacy_Bluetooth"
                            NSWorkspace.shared.open(URL(string: settings)!)
                        }
                    }
                }
            }

            Section("Devices that move between Mac and PC") {
                if model.devices.isEmpty {
                    Text("Connect your keyboard and mouse to this Mac first.")
                        .foregroundStyle(.secondary)
                }

                ForEach(model.devices) { device in
                    let chosen = Binding(
                        get: { device.chosen },
                        set: { isOn in model.choose(device, isOn) },
                    )
                    Toggle(isOn: chosen) {
                        HStack {
                            Text(device.name.isEmpty ? device.id : device.name)
                            if !device.here {
                                Text("not on this Mac now").foregroundStyle(.secondary)
                            }
                        }
                    }
                }

                if model.devices.contains(where: { device in
                    device.headphones && device.chosen
                }) {
                    Text("Headphones move along when they are connected to the computer you "
                        + "leave. Pair them with the PC once, in its Bluetooth settings.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }

            Section("PC") {
                LabeledContent("Status", value: model.pc)
                Picker("Switch key", selection: switchKey) {
                    ForEach(Hotkey.choices, id: \.saved) { key in
                        Text(key.name()).tag(key.saved)
                    }

                    if !Hotkey.choices.contains(model.key) {
                        Text(model.keyName).tag(model.key.saved)
                    }

                    Text(model.recording
                        ? "Press the keys now…  (⎋ cancels)"
                        : "Press a Combination…")
                        .tag("record")
                }

                if let problem = model.keyProblem {
                    Text(problem).font(.callout).foregroundStyle(.red)
                }

                HStack {
                    Button("Test Connection") { model.test() }
                    Button("Bring Here") { model.bringHere() }
                    if let result = model.testResult {
                        Text(result).font(.callout).foregroundStyle(.secondary)
                    }
                }

                if model.notSetUp {
                    Text("To connect a PC, open MagicBridge Settings there and click "
                        + "“Connect to Mac…”. Keep this window open.")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }

            Section("General") {
                Toggle(
                    "Open at Login",
                    isOn: Binding(
                        get: { model.atLogin },
                        set: { start in model.login(start) },
                    ),
                )

                HStack {
                    Button("Copy Diagnosis Report") { model.copyReport() }
                    Button("Show Log") { model.showLog() }
                }
            }

            Section("About") {
                LabeledContent("Version", value: appVersion)
                LabeledContent("News, downloads and questions") {
                    Link("Project Page", destination: projectPage)
                }
            }
        }
        .formStyle(.grouped)
        .frame(width: 500, height: 730)
    }

    private let projectPage = URL(string: "https://github.com/shluboto/MagicBridge")!

    // The dropdown's choice: a saved key, or "record" while a combination is pressed.
    private var switchKey: Binding<String> {
        Binding(
            get: { model.recording ? "record" : model.key.saved },
            set: { choice in
                if choice == "record" {
                    model.record()
                } else if let key = Hotkey(saved: choice) {
                    model.choose(key, key.name())
                }
            },
        )
    }
}
