// MagicBridge for Mac - replaces KeyBridge, the name this app had before.
import Foundation

struct KeyBridge {
    let home: URL
    private var folder: URL { home.appendingPathComponent(".keybridge") }
    var installed: Bool { FileManager.default.fileExists(atPath: folder.path) }

    // Takes over the chosen devices and removes the old app. The PC's old SSH key loses its
    // access.
    func replace(_ bridge: Bridge, quitOld: () -> Void) {
        let devicesFile = folder.appendingPathComponent("devices")
        if bridge.devices.isEmpty,
           let devices = try? String(contentsOf: devicesFile, encoding: .utf8) {
            bridge.devices = devices.split(separator: "\n").map(String.init)
        }

        quitOld()
        dropKey(home.appendingPathComponent(".ssh/authorized_keys"))
        let old = [
            "Library/LaunchAgents/com.keybridge.helper.plist",
            "Applications/KeyBridge Helper.app",
            ".keybridge",
        ]
        for path in old {
            try? FileManager.default.removeItem(at: home.appendingPathComponent(path))
        }

        bridge.log("KeyBridge replaced")
    }

    private func dropKey(_ file: URL) {
        guard let text = try? String(contentsOf: file, encoding: .utf8),
              text.contains(".keybridge/kb.sh")
        else { return }

        let rest = text.split(separator: "\n", omittingEmptySubsequences: false)
            .filter { line in !line.contains(".keybridge/kb.sh") }
            .joined(separator: "\n")
        // written in place: keeps permissions and links
        guard let handle = try? FileHandle(forWritingTo: file) else { return }

        try? handle.truncate(atOffset: 0)
        handle.write(Data(rest.utf8))
        try? handle.close()
    }
}
