// Reading a release's version file, checking what it fetches, and installing an update.
import CryptoKit
import Foundation
import Testing
@testable import MagicBridgeCore

let abc = Data("abc".utf8)
let abcHash = SHA256.hash(data: abc).map { byte in String(format: "%02x", byte) }.joined()

@MainActor
struct ReleaseTests {
    let release: Release

    init() throws {
        release = try Release(
            "2.10.0\r\n\(abcHash.uppercased())  a.aar\n\(String(abcHash.reversed())) b.aar\n")
    }

    @Test func onlyANewerVersionIsOffered() {
        #expect(release.newer(than: "2.9.1"))
        #expect(!release.newer(than: "2.10.0"))
        #expect(!release.newer(than: "3.0.0"))
    }

    @Test func aFileIsFetchedFromTheRelease() throws {
        var asked = ""

        let fetched = try release.fetch("a.aar") { url in
            asked = url
            return abc
        }

        #expect(fetched == abc)
        let releases = "https://github.com/shluboto/MagicBridge/releases/download"
        #expect(asked == "\(releases)/v2.10.0/a.aar")
    }

    @Test func aDamagedOrMissingFileIsRefused() {
        let damaged = failure { _ = try release.fetch("b.aar") { _ in abc } }
        let missing = failure { _ = try release.fetch("c.aar") { _ in Data() } }

        #expect(damaged?.contains("damaged") == true)
        #expect(missing?.contains("missing") == true)
    }

    @Test func aPageThatIsNoVersionFileIsRefused() {
        #expect(failure { _ = try Release("<html>") }?.contains("can't be read") == true)
    }

    @Test func aDownloadReadsTheFile() throws {
        let file = folder("files").appendingPathComponent("x")
        try abc.write(to: file)

        #expect(try Release.download(file.absoluteString) == abc)
        #expect(failure { _ = try Release.download(file.absoluteString + "y") } != nil)
    }
}

// Installing over a small signed stand-in app, version 1.0.0.
@MainActor
struct InstallTests {
    let folder = MagicBridgeCoreTests.folder("install")
    let app: URL

    init() throws {
        app = folder.appendingPathComponent("old/MagicBridge.app")
        try Fixture.app(in: folder.appendingPathComponent("old"), "1.0.0", Fixture.identifier)
    }

    var version: String {
        let plist = app.appendingPathComponent("Contents/Info.plist")

        let info = NSDictionary(contentsOf: plist)

        return (info?["CFBundleShortVersionString"] as? String) ?? ""
    }

    func install(_ archive: Data, _ version: String) -> String? {
        failure { try Update.install(archive, version: version, over: app) }
    }

    @Test func anArchiveChangedAfterSigningIsRefused() throws {
        let evil = try Fixture.archive(in: folder, "9.9.9", Fixture.identifier, tamper: true)

        #expect(install(evil, "9.9.9")?.contains("not a valid") == true)
        #expect(version == "1.0.0")
    }

    @Test func anotherAppIsRefused() throws {
        let other = try Fixture.archive(in: folder, "9.9.9", "com.example.other")

        #expect(install(other, "9.9.9")?.contains("not a valid") == true)
        #expect(version == "1.0.0")
    }

    @Test func theWrongVersionIsRefused() throws {
        let good = try Fixture.archive(in: folder, "9.9.9", Fixture.identifier)

        #expect(install(good, "9.9.8")?.contains("not a valid") == true)
        #expect(version == "1.0.0")
    }

    @Test func rubbishIsRefused() {
        #expect(install(abc, "9.9.9") != nil)
        #expect(version == "1.0.0")
    }

    @Test func aGoodArchiveIsInstalled() throws {
        let good = try Fixture.archive(in: folder, "9.9.9", Fixture.identifier)

        #expect(install(good, "9.9.9") == nil)
        #expect(version == "9.9.9")
    }
}

// Small signed apps and update archives, made with the system's codesign and aa.
enum Fixture {
    static let identifier = "com.magicbridge.app"
    static let infoPlist = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent()
        .appendingPathComponent("../../App/Info.plist")

    // folder/MagicBridge.app: /usr/bin/true as the app, the real Info.plist with the given
    // version and identifier, signed as the real app is.
    static func app(in folder: URL, _ version: String, _ identifier: String) throws {
        let contents = folder.appendingPathComponent("MagicBridge.app/Contents")
        let macOS = contents.appendingPathComponent("MacOS")
        try files.createDirectory(at: macOS, withIntermediateDirectories: true)
        try files.copyItem(
            at: URL(fileURLWithPath: "/usr/bin/true"),
            to: macOS.appendingPathComponent("MagicBridge"),
        )

        let plist = try String(contentsOf: infoPlist, encoding: .utf8)
            .replacingOccurrences(
                of: "<string>[0-9.]*</string>",
                with: "<string>\(version)</string>",
                options: .regularExpression,
            )
            .replacingOccurrences(of: "com.magicbridge.app", with: identifier)
        try plist.write(
            to: contents.appendingPathComponent("Info.plist"),
            atomically: true,
            encoding: .utf8,
        )
        try run("/usr/bin/codesign", [
            "--force", "-s", "-", "--identifier", identifier,
            "-r=designated => identifier \"\(identifier)\"",
            folder.appendingPathComponent("MagicBridge.app").path,
        ])
    }

    // An update archive as a release has it. tamper changes the app after signing.
    static func archive(
        in folder: URL,
        _ version: String,
        _ identifier: String,
        tamper: Bool = false,
    ) throws -> Data {
        let source = folder.appendingPathComponent(UUID().uuidString)
        try app(in: source, version, identifier)
        if tamper {
            let plist = source.appendingPathComponent("MagicBridge.app/Contents/Info.plist")
            let handle = try FileHandle(forWritingTo: plist)
            handle.seekToEndOfFile()
            handle.write(Data("\n".utf8))
            handle.closeFile()
        }

        let archive = folder.appendingPathComponent(UUID().uuidString + ".aar")
        try run("/usr/bin/aa", ["archive", "-d", source.path, "-o", archive.path])

        return try Data(contentsOf: archive)
    }

    static func run(_ tool: String, _ arguments: [String]) throws {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: tool)
        process.arguments = arguments
        process.standardError = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        if process.terminationStatus != 0 { throw Problem("\(tool) failed") }
    }
}
