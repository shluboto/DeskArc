// MagicBridge for Mac - replaces KeyBridge, the name this app had before.
import Foundation

struct KeyBridge {
    let home: URL
    private var folder: URL { home.appendingPathComponent(".keybridge") }
    var installed: Bool { FileManager.default.fileExists(atPath: folder.path) }

    // Takes over the chosen devices and removes the old app. The PC's old SSH key loses its
    // access.
    func replace(_ bridge: Bridge, quitOld: () -> Void) {
        if bridge.devices.isEmpty,
           let d = try? String(
               contentsOf: folder.appendingPathComponent("devices"), encoding: .utf8) {
            bridge.devices = d.split(separator: "\n").map(String.init)
        }
        quitOld()
        dropKey(home.appendingPathComponent(".ssh/authorized_keys"))
        let old = [
            "Library/LaunchAgents/com.keybridge.helper.plist",
            "Applications/KeyBridge Helper.app",
            ".keybridge",
        ]
        for p in old {
            try? FileManager.default.removeItem(at: home.appendingPathComponent(p))
        }
        bridge.log("KeyBridge replaced")
    }

    private func dropKey(_ file: URL) {
        guard let t = try? String(contentsOf: file, encoding: .utf8),
              t.contains(".keybridge/kb.sh")
        else { return }
        let rest = t.split(separator: "\n", omittingEmptySubsequences: false)
            .filter { !$0.contains(".keybridge/kb.sh") }
            .joined(separator: "\n")
        // written in place: keeps permissions and links
        guard let h = try? FileHandle(forWritingTo: file) else { return }
        try? h.truncate(atOffset: 0)
        h.write(Data(rest.utf8))
        try? h.close()
    }
}
