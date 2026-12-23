// Replacing MagicBridge, the app's old name.
import Foundation
import Testing
@testable import DeskArcCore

@MainActor
struct OldAppTests {
    let home = folder("home")
    let old: OldApp
    var before: URL { home.appendingPathComponent("MagicBridge") }
    var now: URL { home.appendingPathComponent("DeskArc") }

    init() {
        old = OldApp(support: home, applications: home)
    }

    func write(_ text: String, _ folder: URL, _ name: String) throws {
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        try text.write(
            to: folder.appendingPathComponent(name),
            atomically: true,
            encoding: .utf8,
        )
    }

    func read(_ name: String) throws -> String {
        try String(contentsOf: now.appendingPathComponent(name), encoding: .utf8)
    }

    // An app bundle with this identifier.
    func install(_ identifier: String) throws {
        let info = "<plist><dict><key>CFBundleIdentifier</key>"
            + "<string>\(identifier)</string></dict></plist>"
        try write(info, home.appendingPathComponent("MagicBridge.app/Contents"), "Info.plist")
    }

    @Test func withoutTheOldAppThereIsNothingToReplace() throws {
        try old.moveSettings(to: now)

        #expect(!old.hasSettings)
        #expect(old.app == nil)
        #expect(!files.fileExists(atPath: now.path))
    }

    @Test func devicesAndTheKeyMoveAlong() throws {
        try write("4c-57-00-00-00-01 Mouse\n", before, "devices")
        try write("secret", before, "pc.key")
        #expect(old.hasSettings)

        try old.moveSettings(to: now)

        #expect(try read("devices") == "4c-57-00-00-00-01 Mouse\n")
        #expect(try read("pc.key") == "secret")
        #expect(!files.fileExists(atPath: before.path))
        #expect(!old.hasSettings)
    }

    @Test func whatIsThereAlreadyStays() throws {
        try write("old", before, "devices")
        try write("new", now, "devices")

        try old.moveSettings(to: now)

        #expect(try read("devices") == "new")
        #expect(!old.hasSettings)
    }

    @Test func filesOfAnotherAppWithThatNameStay() throws {
        try write("old", before, "devices")
        try write("theirs", before, "peers.json")

        try old.moveSettings(to: now)

        let theirs = before.appendingPathComponent("peers.json").path
        #expect(files.fileExists(atPath: theirs))
    }

    @Test func onlyOurOwnOldAppIsFound() throws {
        try install("com.magicbridge.app")
        #expect(old.app != nil)
    }

    @Test func anotherAppWithThatNameIsLeftAlone() throws {
        try install("org.example.magicbridge.app")
        #expect(old.app == nil)
    }

    @Test func theSwitchKeyIsTakenOverOnce() throws {
        let from = "test.old.\(UUID().uuidString)"
        let to = "test.new.\(UUID().uuidString)"
        let new = try #require(UserDefaults(suiteName: to))
        defer {
            new.removePersistentDomain(forName: from)
            new.removePersistentDomain(forName: to)
        }

        let saved: [String: Any] = [
            "switchKey": "64:0", "switchKeyName": "F17", "started": true,
        ]
        new.setPersistentDomain(saved, forName: from)
        new.set("F18", forKey: "switchKeyName")

        OldApp.copyPreferences(from: from, to: new)

        #expect(new.string(forKey: "switchKey") == "64:0")
        #expect(new.string(forKey: "switchKeyName") == "F18")
        #expect(new.object(forKey: "started") == nil)
    }
}
