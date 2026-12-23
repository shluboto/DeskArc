// DeskArc for Mac - replaces MagicBridge, the name this app had before.
import Foundation

struct OldApp {
    static let identifier = "com.magicbridge.app"
    // Another app is called MagicBridge too: only what belongs to ours is touched.
    private static let files = ["devices", "headphones", "pc.key", "log.txt"]
    private static let preferences = ["switchKey", "switchKeyName"]
    let support: URL // Application Support
    let applications: URL

    private var folder: URL { support.appendingPathComponent("MagicBridge") }

    var hasSettings: Bool {
        OldApp.files.contains { name in
            FileManager.default.fileExists(atPath: folder.appendingPathComponent(name).path)
        }
    }

    // The old app, unless the one with that name is somebody else's.
    var app: URL? {
        let app = applications.appendingPathComponent("MagicBridge.app")

        return Bundle(url: app)?.bundleIdentifier == OldApp.identifier ? app : nil
    }

    // Moves the chosen devices, the key shared with the PC and the log to the new folder.
    // What is there already stays.
    func moveSettings(to new: URL) throws {
        guard hasSettings else { return }

        let manager = FileManager.default
        try manager.createDirectory(
            at: new,
            withIntermediateDirectories: true,
            attributes: [.posixPermissions: 0o700],
        )
        for name in OldApp.files {
            let from = folder.appendingPathComponent(name)
            let to = new.appendingPathComponent(name)
            if !manager.fileExists(atPath: from.path) { continue }

            if manager.fileExists(atPath: to.path) {
                try manager.removeItem(at: from)
            } else {
                try manager.moveItem(at: from, to: to)
            }
        }

        let rest = try manager.contentsOfDirectory(atPath: folder.path)
        if rest.isEmpty { try manager.removeItem(at: folder) }
    }

    // The switch key. The welcome window opens again, because macOS asks for Bluetooth again.
    static func copyPreferences(from old: String, to new: UserDefaults) {
        let saved = new.persistentDomain(forName: old) ?? [:]
        for name in preferences where new.object(forKey: name) == nil {
            if let value = saved[name] { new.set(value, forKey: name) }
        }
    }
}
