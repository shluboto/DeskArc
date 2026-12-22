// MagicBridge for Mac - shown once after the installation: what is left to do, and whether to
// start with the Mac.
import SwiftUI

struct WelcomeView: View {
    @ObservedObject var model: Model
    @State private var start = true
    let done: (_ startWithMac: Bool) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text("MagicBridge is installed").font(.title2.bold())
            Text("What's left to do:").foregroundStyle(.secondary)
            step(
                1,
                "Allow Bluetooth",
                "Click Allow when macOS asks. MagicBridge can't move your devices without it.",
                model.bluetooth,
            )
            step(
                2,
                "Choose your keyboard and mouse",
                "The Settings window opens when you click Continue.",
                !model.bridge.devices.isEmpty,
            )
            step(
                3,
                "Connect your PC",
                "Leave Settings open. "
                    + "Install MagicBridge on the PC and choose your Mac there. "
                    + "If both show the same code, click Allow.",
                model.server.key != nil,
            )
            step(
                4,
                "Press \(model.keyName)",
                "It moves keyboard and mouse to the other computer; "
                    + "Settings lets you choose another key. "
                    + "Unplug their cables first, and click the mouse once to wake it.",
                false,
            )
            Divider()
            HStack {
                Toggle("Start with Mac", isOn: $start).toggleStyle(.checkbox)
                Spacer()
                Button("Continue") { done(start) }.keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 480)
        .fixedSize(horizontal: false, vertical: true)
    }

    private func step(
        _ number: Int,
        _ title: String,
        _ text: String,
        _ done: Bool
    ) -> some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: done ? "checkmark.circle.fill" : "\(number).circle.fill")
                .font(.title2)
                .foregroundStyle(done ? Color.green : Color.accentColor)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).bold()
                Text(text)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}
