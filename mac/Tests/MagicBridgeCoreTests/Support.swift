// What the tests share: pretend Bluetooth, a folder per test, and a bridge to try things on.
import Foundation
@testable import MagicBridgeCore

final class FakeRadio: Radio {
    var ready = true
    var here = [("4C-57-00-00-00-01", "Magic Mouse"), ("d1-91-00-00-00-09", "Pebble")]
    var stuck = false
    var onPair: () -> Void = {}
    // headphones: paired all the time, connected while in "worn"
    var worn: Set<String> = []
    var headphonesAnswer = true

    func paired() -> [(address: String, name: String)] {
        here.map { device in (device.0, device.1) }
    }

    func headphones() -> [(address: String, name: String)] {
        [("b4-40-00-00-00-03", "AirPods")]
    }

    func connected(_ address: String) -> Bool {
        worn.contains(address) || here.contains { device in device.0 == address }
    }

    func isKeyboard(_ address: String) -> Bool { address.hasPrefix("80") }

    func unpair(_ address: String) { here.removeAll { device in device.0 == address } }

    func pair(_ address: String) -> Int32 {
        onPair()
        if stuck { return 4 }

        here.append((address, "x"))

        return 0
    }

    func connect(_ address: String) -> Int32 {
        guard address.hasPrefix("b4") else { return 0 }
        if headphonesAnswer { worn.insert(address) }

        return headphonesAnswer ? 0 : 4
    }
}

let files = FileManager.default
let root = files.temporaryDirectory.appendingPathComponent("mb-\(UUID().uuidString)")

// A new empty folder for one test.
func folder(_ name: String) -> URL {
    let url = root.appendingPathComponent("\(name)-\(UUID().uuidString)")
    try? files.createDirectory(at: url, withIntermediateDirectories: true)

    return url
}

// A bridge with pretend Bluetooth, and what it has said so far.
func make(_ name: String) -> (Bridge, FakeRadio, () -> [String]) {
    let radio = FakeRadio()
    var said: [String] = []
    let bridge = Bridge(
        folder: folder(name),
        radio: radio,
        cabled: { [] },
        tell: { text in said.append(text) },
    )
    bridge.grabWait = 1.5

    return (bridge, radio, { said })
}

func answer(_ bridge: Bridge, _ command: String) -> [String] {
    var replies: [String] = []
    bridge.answer(command) { reply in
        replies.append(reply)
        return true
    }

    return replies
}

func testServer(_ folder: URL) -> LinkServer {
    LinkServer(folder: folder, name: "x", allow: { _, _ in false }, handle: { _, _ in })
}

// The error message the body throws, or nil when it doesn't throw.
func failure(_ body: () throws -> Void) -> String? {
    do {
        try body()
        return nil
    } catch {
        return error.localizedDescription
    }
}

// Runs the main run loop for a while, so timers and work for the main thread get done.
func spin(_ seconds: TimeInterval) {
    RunLoop.current.run(until: Date().addingTimeInterval(seconds))
}
