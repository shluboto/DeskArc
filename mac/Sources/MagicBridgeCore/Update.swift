// MagicBridge for Mac - finds a newer version in the project's GitHub releases and puts it in
// place of this one.
import AppleArchive
import CryptoKit
import Foundation
import Security
import System

struct Problem: LocalizedError {
    let errorDescription: String?
    init(_ description: String) { errorDescription = description }
}

// The release file "version.txt": the version in the first line, then one
// "<sha256> <file name>" line per file.
struct Release {
    static let url = "https://github.com/shluboto/MagicBridge/releases/latest/download/"
    let version: String
    let hashes: [String: String]

    init(_ text: String) throws {
        let lines = text.split(whereSeparator: \.isNewline).map(String.init)
        guard let first = lines.first,
              first.range(of: "^[0-9]+(\\.[0-9]+)+$", options: .regularExpression) != nil
        else { throw Problem("the version file can't be read") }

        version = first
        let pairs = lines.dropFirst()
            .map { line in line.split(separator: " ").map(String.init) }
            .filter { fields in fields.count == 2 }
            .map { fields in (fields[1], fields[0].lowercased()) }
        hashes = Dictionary(pairs, uniquingKeysWith: { earlier, _ in earlier })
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

        let folder = Release.url.replacingOccurrences(
            of: "latest/download",
            with: "download/v\(version)",
        )
        let content = try get(folder + file)
        let hash = SHA256.hash(data: content).map { byte in String(format: "%02x", byte) }
        guard hash.joined() == want else { throw Problem("the download is damaged") }

        return content
    }

    static func download(_ address: String) throws -> Data {
        let done = DispatchSemaphore(value: 0)
        var result: Result<Data, Error> = .failure(Problem("no answer"))
        let url = URL(string: address)!
        let task = URLSession.shared.dataTask(with: url) { data, response, error in
            let found = (response as? HTTPURLResponse).map { http in http.statusCode == 200 }
            if let error {
                result = .failure(error)
            } else if let data, found ?? true {
                result = .success(data)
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
        let files = FileManager.default
        let work = try files.url(
            for: .itemReplacementDirectory,
            in: .userDomainMask,
            appropriateFor: app,
            create: true,
        )
        defer { try? files.removeItem(at: work) }

        let file = work.appendingPathComponent("update.aar")
        let output = work.appendingPathComponent("new")
        try archive.write(to: file)
        try files.createDirectory(at: output, withIntermediateDirectories: true)
        try unpack(file, output)
        let newApp = output.appendingPathComponent("MagicBridge.app")
        try check(newApp, version)

        _ = try files.replaceItemAt(app, withItemAt: newApp)
    }

    private static func unpack(_ file: URL, _ folder: URL) throws {
        guard let read = ArchiveByteStream.fileStream(
                path: FilePath(file.path),
                mode: .readOnly,
                options: [],
                permissions: [],
              ),
              let plain = ArchiveByteStream.decompressionStream(readingFrom: read),
              let entries = ArchiveStream.decodeStream(readingFrom: plain),
              let write = ArchiveStream.extractStream(
                extractingTo: FilePath(folder.path),
                flags: [.ignoreOperationNotPermitted],
              )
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
        var code: SecStaticCode?
        var rule: SecRequirement?
        SecRequirementCreateWithString(
            "identifier \"com.magicbridge.app\"" as CFString,
            [],
            &rule,
        )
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
