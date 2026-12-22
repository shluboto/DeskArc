// MagicBridge for Mac - finds a newer version in the project's GitHub releases and puts it in
// place of this one.
import AppleArchive
import CryptoKit
import Foundation
import Security
import System

struct Problem: LocalizedError {
    let errorDescription: String?
    init(_ s: String) { errorDescription = s }
}

// The release file "version.txt": the version in the first line, then one
// "<sha256> <file name>" line per file.
struct Release {
    static let url = "https://github.com/shluboto/MagicBridge/releases/latest/download/"
    let version: String, hashes: [String: String]

    init(_ text: String) throws {
        let lines = text.split(whereSeparator: \.isNewline).map(String.init)
        guard let v = lines.first,
              v.range(of: "^[0-9]+(\\.[0-9]+)+$", options: .regularExpression) != nil
        else { throw Problem("the version file can't be read") }
        version = v
        hashes = Dictionary(
            lines.dropFirst()
                .map { $0.split(separator: " ").map(String.init) }
                .filter { $0.count == 2 }
                .map { ($0[1], $0[0].lowercased()) },
            uniquingKeysWith: { a, _ in a })
    }

    func newer(than other: String) -> Bool {
        version.compare(other, options: .numeric) == .orderedDescending
    }

    // get returns the content of a file on the web. Throws when the file isn't the one the
    // release names.
    func fetch(_ file: String, _ get: (String) throws -> Data) throws -> Data {
        guard let want = hashes[file] else {
            throw Problem("\(file) is missing in this release")
        }
        let d = try get(
            Release.url.replacingOccurrences(
                of: "latest/download", with: "download/v\(version)") + file)
        guard SHA256.hash(data: d).map({ String(format: "%02x", $0) }).joined() == want
        else { throw Problem("the download is damaged") }
        return d
    }

    static func download(_ address: String) throws -> Data {
        let done = DispatchSemaphore(value: 0)
        var result: Result<Data, Error> = .failure(Problem("no answer"))
        let task = URLSession.shared.dataTask(with: URL(string: address)!) { d, r, e in
            if let e {
                result = .failure(e)
            } else if let d, (r as? HTTPURLResponse).map({ $0.statusCode == 200 }) ?? true {
                result = .success(d)
            } else {
                result = .failure(Problem("the file isn't there"))
            }
            done.signal()
        }
        task.resume()
        done.wait()
        return try result.get()
    }
}

enum Update {
    // Unpacks the archive next to the app and swaps the two. The old app stays until the new
    // one is complete.
    static func install(_ archive: Data, version: String, over app: URL) throws {
        let fm = FileManager.default
        let work = try fm.url(
            for: .itemReplacementDirectory,
            in: .userDomainMask,
            appropriateFor: app,
            create: true)
        defer { try? fm.removeItem(at: work) }
        let file = work.appendingPathComponent("update.aar")
        let out = work.appendingPathComponent("new")
        try archive.write(to: file)
        try fm.createDirectory(at: out, withIntermediateDirectories: true)
        try unpack(file, out)
        let new = out.appendingPathComponent("MagicBridge.app")
        try check(new, version)
        _ = try fm.replaceItemAt(app, withItemAt: new)
    }

    private static func unpack(_ file: URL, _ folder: URL) throws {
        guard let read = ArchiveByteStream.fileStream(
                path: FilePath(file.path), mode: .readOnly, options: [], permissions: []),
              let plain = ArchiveByteStream.decompressionStream(readingFrom: read),
              let entries = ArchiveStream.decodeStream(readingFrom: plain),
              let write = ArchiveStream.extractStream(
                extractingTo: FilePath(folder.path), flags: [.ignoreOperationNotPermitted])
        else { throw Problem("the update can't be unpacked") }
        defer {
            try? write.close()
            try? entries.close()
            try? plain.close()
            try? read.close()
        }
        _ = try ArchiveStream.process(readingFrom: entries, writingTo: write)
    }

    // The unpacked app must be intact, be MagicBridge, and have the promised version.
    private static func check(_ app: URL, _ version: String) throws {
        var code: SecStaticCode?, rule: SecRequirement?
        SecRequirementCreateWithString(
            "identifier \"com.magicbridge.app\"" as CFString, [], &rule)
        let flags = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSStrictValidate)
        guard SecStaticCodeCreateWithPath(app as CFURL, [], &code) == 0,
              let code,
              let rule,
              SecStaticCodeCheckValidity(code, flags, rule) == 0,
              let info = NSDictionary(
                contentsOf: app.appendingPathComponent("Contents/Info.plist")),
              info["CFBundleShortVersionString"] as? String == version
        else { throw Problem("the update is not a valid MagicBridge \(version)") }
    }
}
