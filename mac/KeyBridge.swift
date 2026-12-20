// MagicBridge for Mac - replaces KeyBridge, the name this app had before.
import AppKit

enum KeyBridge {
    private static let home = FileManager.default.homeDirectoryForCurrentUser
    private static let folder = home.appendingPathComponent(".keybridge")
    static var installed: Bool { FileManager.default.fileExists(atPath: folder.path) }

    // Takes over the chosen devices and removes the old app. The PC's old SSH key loses its access.
    static func replace(_ bridge: Bridge) {
        if bridge.devices.isEmpty, let d = try? String(contentsOf: folder.appendingPathComponent("devices"), encoding: .utf8) {
            bridge.devices = d.split(separator: "\n").map(String.init)
        }
        NSRunningApplication.runningApplications(withBundleIdentifier: "com.keybridge.helper").forEach { if !$0.terminate() { $0.forceTerminate() } }
        dropKey(home.appendingPathComponent(".ssh/authorized_keys"))
        for p in ["Library/LaunchAgents/com.keybridge.helper.plist", "Applications/KeyBridge Helper.app", ".keybridge"] {
            try? FileManager.default.removeItem(at: home.appendingPathComponent(p))
        }
        bridge.log("KeyBridge replaced")
    }

    static func dropKey(_ file: URL) {
        guard let t = try? String(contentsOf: file, encoding: .utf8), t.contains(".keybridge/kb.sh") else { return }
        let rest = t.split(separator: "\n", omittingEmptySubsequences: false).filter { !$0.contains(".keybridge/kb.sh") }.joined(separator: "\n")
        guard let h = try? FileHandle(forWritingTo: file) else { return } // written in place: keeps permissions and links
        try? h.truncate(atOffset: 0); h.write(Data(rest.utf8)); try? h.close()
    }
}
