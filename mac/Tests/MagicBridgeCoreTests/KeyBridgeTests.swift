// Replacing KeyBridge, the app's old name and setup.
import Foundation
import Testing
@testable import MagicBridgeCore

@MainActor
struct KeyBridgeTests {
    let home = folder("home")
    var keys: URL { home.appendingPathComponent(".ssh/authorized_keys") }

    // An old KeyBridge setup: its folders, its SSH key between two others, its devices.
    func installKeyBridge() throws {
        let folders = [
            ".keybridge", ".ssh", "Applications/KeyBridge Helper.app", "Library/LaunchAgents",
        ]
        for path in folders {
            try files.createDirectory(
                at: home.appendingPathComponent(path),
                withIntermediateDirectories: true,
            )
        }

        let authorizedKeys = "ssh-rsa A other\n"
            + "restrict,command=\"$HOME/.keybridge/kb.sh ssh\" ssh-ed25519 B\n"
            + "ssh-rsa C last\n"
        try authorizedKeys.write(to: keys, atomically: true, encoding: .utf8)
        try "4c-57-00-00-00-01 Mouse\n".write(
            to: home.appendingPathComponent(".keybridge/devices"),
            atomically: true,
            encoding: .utf8,
        )
    }

    @Test func withoutKeyBridgeThereIsNothingToReplace() {
        #expect(!KeyBridge(home: home).installed)
    }

    @Test func keyBridgeIsReplacedAndItsDevicesKept() throws {
        let (bridge, _, _) = make("after")
        let keyBridge = KeyBridge(home: home)
        try installKeyBridge()
        #expect(keyBridge.installed)
        var quit = false

        keyBridge.replace(bridge) { quit = true }

        let helper = home.appendingPathComponent("Applications/KeyBridge Helper.app").path
        #expect(quit)
        #expect(!keyBridge.installed)
        #expect(bridge.devices == ["4c-57-00-00-00-01 Mouse"])
        #expect(!files.fileExists(atPath: helper))
        let remaining = try String(contentsOf: keys, encoding: .utf8)
        #expect(remaining == "ssh-rsa A other\nssh-rsa C last\n")
    }

    @Test func replacingTwiceDoesNoHarm() throws {
        let (bridge, _, _) = make("after")
        let keyBridge = KeyBridge(home: home)
        try installKeyBridge()
        keyBridge.replace(bridge) {}

        keyBridge.replace(bridge) {}

        #expect(bridge.devices.count == 1)
    }
}
