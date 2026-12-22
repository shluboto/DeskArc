// The Mac code that needs no second computer.   unit <folder>
import Carbon
import CryptoKit
import Foundation

var good = 0
var bad = 0

func check(_ what: String, _ passed: Bool) {
    if passed {
        good += 1
    } else {
        bad += 1
        print("FAIL  \(what)")
    }
}

func fails(_ part: String, _ body: () throws -> Void) -> Bool {
    do {
        try body()
        return false
    } catch {
        return part.isEmpty || error.localizedDescription.contains(part)
    }
}

final class FakeRadio: Radio {
    var ready = true
    var here = [("4C-57-00-00-00-01", "Magic Mouse"), ("d1-91-00-00-00-09", "Pebble")]
    var stuck = false
    var onPair: () -> Void = {}

    func paired() -> [(address: String, name: String)] {
        here.map { device in (device.0, device.1) }
    }

    func connected(_ address: String) -> Bool {
        here.contains { device in device.0 == address }
    }

    func unpair(_ address: String) { here.removeAll { device in device.0 == address } }

    func pair(_ address: String) -> Int32 {
        onPair()
        if stuck { return 4 }

        here.append((address, "x"))

        return 0
    }

    func connect(_ address: String) -> Int32 { 0 }
}

let root = URL(fileURLWithPath: CommandLine.arguments[1])
let files = FileManager.default

func folder(_ name: String) -> URL {
    let url = root.appendingPathComponent(name)
    try? files.createDirectory(at: url, withIntermediateDirectories: true)

    return url
}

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

// Many threads asking the main thread at once: the app must not stop
do {
    let lock = NSLock()
    var sum = 0
    var left = 8
    for _ in 0..<8 {
        Thread.detachNewThread {
            var mine = 0
            for i in 0..<400 { mine += onMain { i } }
            lock.lock()
            sum += mine
            left -= 1
            lock.unlock()
        }
    }

    let end = Date().addingTimeInterval(20)
    let running = {
        lock.lock()
        defer { lock.unlock() }

        return left > 0
    }

    while Date() < end && running() {
        RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.01))
    }

    check("main thread under load", sum == 8 * (0..<400).reduce(0, +))
}

// Bluetooth work on the main thread can still receive what the main queue delivers, as a
// finished pairing is
do {
    var result = "none"
    Thread.detachNewThread {
        result = onMain { () -> String in
            var got = false
            DispatchQueue.main.async { got = true }
            let end = Date().addingTimeInterval(3)
            while !got && Date() < end {
                RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.1))
            }

            return got ? "delivered" : "lost"
        }
    }

    let end = Date().addingTimeInterval(6)
    while result == "none" && Date() < end {
        RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.05))
    }

    check("the main queue reaches a pairing in progress: \(result)", result == "delivered")
}

// Bridge
do {
    let (bridge, radio, said) = make("bridge")
    check("no devices yet", bridge.status == "No devices chosen yet")
    bridge.toPC()
    check("says so", said().last == "Not ready: No devices chosen yet.")

    bridge.devices = ["4C-57-00-00-00-01 Magic Mouse", "rubbish"]
    check("devices are kept, rubbish is not",
          bridge.devices == ["4C-57-00-00-00-01 Magic Mouse"] && bridge.status == "READY")
    bridge.toPC()
    check("no PC",
          said().last == "The PC isn't reachable. Nothing was changed."
              && radio.here.count == 2)

    radio.ready = false
    check("no Bluetooth",
          answer(bridge, "status")
              == ["Bluetooth is off, or MagicBridge is not allowed to use it"])
    radio.ready = true
    check("unknown command", answer(bridge, "rm -rf /") == [] && answer(bridge, "") == [])
    check("no PC in the report", bridge.report().contains("PC: no answer"))
    check("test without a PC", bridge.test().contains("isn't connected"))

    radio.here = []
    radio.stuck = true
    check("grab fails", answer(bridge, "grab") == ["FAILED 4C-57-00-00-00-01"])
    radio.onPair = {
        radio.onPair = {}
        bridge.release([])
    }

    check("a release ends a running grab", answer(bridge, "grab") == ["FAILED"])

    var sent = 0
    bridge.answer("listen") { _ in
        sent += 1
        return sent < 3
    }

    check("listening ends with the connection", sent == 3 && bridge.pcOnline)
    bridge.pingWait = 0.3
    check("test: an old PC doesn't answer", bridge.test().contains("didn't answer"))
}

// Fetching the devices to this Mac
do {
    let (bridge, radio, said) = make("bring")
    bridge.bringHere()
    check("nothing chosen", said().last?.contains("Settings") == true)

    bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
    bridge.bringHere()
    check("already here", said().last == "Keyboard and mouse are already on this Mac.")

    radio.here = []
    bridge.bringHere()
    check("fetched",
          said().last == "Keyboard and mouse are on this Mac."
              && radio.connected("4C-57-00-00-00-01"))

    radio.here = []
    radio.stuck = true
    bridge.bringHere()
    check("won't come", said().last?.contains("cable") == true)
    radio.stuck = false

    radio.ready = false
    bridge.bringHere()
    check("no Bluetooth", said().last?.hasPrefix("Not ready") == true)
    radio.ready = true
}

// Model
do {
    let (bridge, radio, _) = make("model")
    var login = false
    var denied = false
    let server = testServer(bridge.folder)
    let system = Model.System(
        bluetoothDenied: { denied },
        startsAtLogin: { login },
        setStartAtLogin: { start in
            if denied { throw Problem("no") }
            login = start
        },
    )
    let model = Model(bridge, server, system)
    model.open()
    RunLoop.current.run(until: Date().addingTimeInterval(1.7))
    model.close()
    check("Apple devices are suggested",
          bridge.devices == ["4c-57-00-00-00-01 Magic Mouse"]
              && model.devices.map(\.chosen) == [true, false]
              && model.pc == "Not set up yet"
              && model.bluetooth)

    model.choose(model.devices[1], true)
    check("choose", bridge.devices.count == 2)
    model.choose(model.devices[0], false)
    check("unchoose", bridge.devices == ["d1-91-00-00-00-09 Pebble"])

    radio.here = []
    model.refresh()
    check("not here now", model.devices.count == 1 && !model.devices[0].here)
    radio.ready = false
    model.refresh()
    check("without Bluetooth", !model.bluetooth)

    model.login(true)
    check("start with Mac", model.atLogin)
    denied = true
    model.login(false)
    check("macOS refuses", model.atLogin && model.denied)

    try! Data(count: 32).write(to: server.keyFile)
    model.refresh()
    check("known PC is off", model.pc.hasPrefix("Not reachable"))
    var sent = 0
    bridge.answer("listen") { _ in
        sent += 1
        return sent < 2
    }

    model.refresh()
    check("PC connected", model.pc == "Connected" && !model.notSetUp)

    bridge.pingWait = 0.2
    model.test()
    check("testing", model.testResult == "Testing…")
    RunLoop.current.run(until: Date().addingTimeInterval(0.8))
    check("test result shown", model.testResult?.contains("didn't answer") == true)
}

// KeyBridge
do {
    let home = folder("home")
    let (bridge, _, _) = make("after")
    let keyBridge = KeyBridge(home: home)
    check("no KeyBridge", !keyBridge.installed)

    let folders = [
        ".keybridge", ".ssh", "Applications/KeyBridge Helper.app", "Library/LaunchAgents",
    ]
    for path in folders {
        try! files.createDirectory(
            at: home.appendingPathComponent(path),
            withIntermediateDirectories: true,
        )
    }

    let keys = home.appendingPathComponent(".ssh/authorized_keys")
    let authorizedKeys = "ssh-rsa A other\n"
        + "restrict,command=\"$HOME/.keybridge/kb.sh ssh\" ssh-ed25519 B\n"
        + "ssh-rsa C last\n"
    try! authorizedKeys.write(to: keys, atomically: true, encoding: .utf8)
    try! "4c-57-00-00-00-01 Mouse\n".write(
        to: home.appendingPathComponent(".keybridge/devices"),
        atomically: true,
        encoding: .utf8,
    )
    var quit = false
    check("KeyBridge is there", keyBridge.installed)

    keyBridge.replace(bridge) { quit = true }

    let helper = home.appendingPathComponent("Applications/KeyBridge Helper.app").path
    check("replaced",
          quit
              && !keyBridge.installed
              && bridge.devices == ["4c-57-00-00-00-01 Mouse"]
              && !files.fileExists(atPath: helper))
    check("only its own SSH key goes",
          (try! String(contentsOf: keys, encoding: .utf8))
              == "ssh-rsa A other\nssh-rsa C last\n")
    keyBridge.replace(bridge) {}
    check("twice does no harm", bridge.devices.count == 1)
}

// Connection: broken and unexpected messages
do {
    let server = LinkServer(
        folder: folder("link"),
        name: "x",
        allow: { _, _ in true },
        handle: { _, reply in _ = reply("a") },
    )
    let port = UInt16.random(in: 20000...48000)
    check("start", server.start(port: port))
    check("port in use", !server.start(port: port))
    server.pairing = true
    check("pairing", server.pairing)

    func dial() -> Int32 {
        let connection = socket(AF_INET, SOCK_STREAM, 0)
        var address = sockaddr_in()
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = port.bigEndian
        address.sin_addr.s_addr = inet_addr("127.0.0.1")
        _ = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketAddress in
                Darwin.connect(
                    connection,
                    socketAddress,
                    socklen_t(MemoryLayout<sockaddr_in>.size),
                )
            }
        }

        return connection
    }

    func talk(_ parts: [Data]) -> Data {
        let connection = dial()
        defer { close(connection) }

        for part in parts {
            _ = part.withUnsafeBytes { bytes in
                send(connection, bytes.baseAddress, part.count, 0)
            }
        }

        shutdown(connection, SHUT_WR)
        var all = Data()
        var buffer = [UInt8](repeating: 0, count: 65536)
        while true {
            let received = recv(connection, &buffer, buffer.count, 0)
            if received <= 0 { return all }
            all += buffer.prefix(received)
        }
    }

    func frame(_ message: Data) -> Data {
        withUnsafeBytes(of: UInt32(message.count).bigEndian) { bytes in Data(bytes) } + message
    }

    func text(_ message: String) -> Data { frame(Data(message.utf8)) }

    check("hello", talk([text("MB1 hello")]) == text("MB1 x"))
    check("nonsense", talk([text("GET / HTTP/1.1")]).isEmpty)
    check("empty message", talk([frame(Data())]).isEmpty)
    check("too long", talk([Data([0xFF, 0xFF, 0xFF, 0xFF])]).isEmpty)
    check("cut off", talk([Data([0, 0])]).isEmpty)

    let base64 = { (count: Int) in Data(count: count).base64EncodedString() }
    check("pairing with a bad key",
          talk([text("MB1 pair\npc\n\(base64(10))\nAQAB\n\(base64(32))")]).isEmpty)
    check("pairing with an impossible key",
          talk([text("MB1 pair\npc\n\(base64(256))\n\(base64(0))\n\(base64(32))")]).isEmpty)

    let modulus = Data((0..<256).map { _ in UInt8.random(in: 0...255) })
    var odd = modulus
    odd[0] |= 0x80
    odd[255] |= 1
    let reply = talk([
        text("MB1 pair\npc\n\(odd.base64EncodedString())\nAQAB\n\(base64(32))"),
        frame(Data(count: 32)),
    ])
    check("a number that breaks its promise", reply.count > 300 && server.key == nil)

    check("a PC we don't know",
          talk([text("MB1 open\nabc\n\(base64(32))")]) == text("unknown"))
    let key = Data(count: 32)
    try! key.write(to: server.keyFile)
    let id = SHA256.hash(data: key).prefix(8).map { byte in String(format: "%02x", byte) }
    let open = text("MB1 open\n\(id.joined())\n\(base64(32))")
    check("known name, wrong proof", talk([open, frame(Data(count: 32))]).count > 80)

    let idle = (0..<4).map { _ in dial() }
    Thread.sleep(forTimeInterval: 0.3)
    check("a fifth stranger from one computer is turned away",
          talk([text("MB1 hello")]).isEmpty)
    for connection in idle {
        close(connection)
    }

    Thread.sleep(forTimeInterval: 0.5)
    check("once they leave, it gets in", talk([text("MB1 hello")]) == text("MB1 x"))
}

// Switch key
do {
    let choices = Hotkey.choices.map { key in key.name() }.joined(separator: " ")
    check("default", Hotkey.f16.name() == "F16" && choices == "F13 F14 F15 F16 F17 F18 F19")
    let key = Hotkey(code: 40, mods: UInt32(cmdKey | optionKey | 0x8000))
    check("names",
          key.name(char: "k") == "⌥⌘K"
              && key.name() == "⌥⌘key 40"
              && Hotkey(code: 49, mods: UInt32(controlKey | shiftKey)).name() == "⌃⇧Space"
              && Hotkey(code: 122, mods: 0).name() == "F1")
    check("saved",
          Hotkey(saved: key.saved) == key
              && Hotkey(saved: "x y") == nil
              && Hotkey(saved: "1") == nil)
    check("allowed",
          Hotkey.f16.problem == nil
              && key.problem == nil
              && Hotkey(code: 8, mods: UInt32(cmdKey | shiftKey)).problem == nil)
    check("a plain key",
          Hotkey(code: 40, mods: 0).problem != nil
              && Hotkey(code: 96, mods: 0).problem != nil
              && Hotkey(code: 40, mods: UInt32(shiftKey)).problem != nil)
    check("macOS keeps its own",
          Hotkey(code: 8, mods: UInt32(cmdKey)).problem?.contains("macOS") == true
              && Hotkey(code: 48, mods: UInt32(cmdKey)).problem != nil)

    let (bridge, _, _) = make("keys")
    let system = Model.System(
        bluetoothDenied: { false },
        startsAtLogin: { false },
        setStartAtLogin: { _ in },
    )
    let model = Model(bridge, testServer(bridge.folder), system)
    var taken: [String] = []
    model.setKey = { newKey, name in
        if let problem = newKey.problem { return problem }
        taken.append(name)
        return nil
    }

    model.choose(Hotkey(code: 40, mods: 0), "K")
    check("a plain key is refused", model.keyProblem != nil && model.key == .f16)
    model.choose(key, "⌥⌘K")
    check("a combination is taken",
          model.keyProblem == nil
              && model.key == key
              && model.keyName == "⌥⌘K"
              && taken == ["⌥⌘K"])

    var paused: [Bool] = []
    model.pauseKey = { pause in paused.append(pause) }
    model.record()
    check("recording", model.recording)
    model.close()
    check("closing stops recording", !model.recording && paused == [true, false])

    model.record()
    model.pressed(code: 53, flags: [], chars: "\u{1b}")
    check("Esc cancels", !model.recording && model.key == key)
    model.record()
    model.pressed(code: 11, flags: [.control, .option, .shift], chars: "b")
    check("a recorded combination", model.keyName == "⌃⌥⇧B" && model.keyProblem == nil)
    model.record()
    model.pressed(code: 11, flags: [], chars: "b")
    check("a recorded plain key is refused",
          model.keyProblem != nil && model.keyName == "⌃⌥⇧B")
    model.record()
    model.pressed(code: 105, flags: .command, chars: "")
    check("cmd with F13", model.keyName == "⌘F13")
}

// Updates
do {
    let abc = Data("abc".utf8)
    let hash = SHA256.hash(data: abc).map { byte in String(format: "%02x", byte) }.joined()
    var asked = ""
    let release = try! Release(
        "2.10.0\r\n\(hash.uppercased())  a.aar\n\(String(hash.reversed())) b.aar\n")
    check("newer",
          release.newer(than: "2.9.1")
              && !release.newer(than: "2.10.0")
              && !release.newer(than: "3.0.0"))
    let fetched = try? release.fetch("a.aar") { url in
        asked = url
        return abc
    }

    check("fetch",
          fetched == abc
              && asked
                  == "https://github.com/shluboto/MagicBridge/releases/download/v2.10.0/a.aar")
    check("damaged", fails("damaged") { _ = try release.fetch("b.aar") { _ in abc } })
    check("missing", fails("missing") { _ = try release.fetch("c.aar") { _ in Data() } })
    check("no version file", fails("can't be read") { _ = try Release("<html>") })

    let file = folder("files").appendingPathComponent("x")
    try! abc.write(to: file)
    check("download", (try? Release.download(file.absoluteString)) == abc)
    check("no file", fails("") { _ = try Release.download(file.absoluteString + "y") })

    // run.sh puts these here: old/ = version 1.0.0, good.aar = version 9.9.9,
    // evil.aar = changed after signing, other.aar = another app
    let app = root.appendingPathComponent("old/MagicBridge.app")
    let archive = { (name: String) in
        try! Data(contentsOf: root.appendingPathComponent(name))
    }

    let plist = app.appendingPathComponent("Contents/Info.plist")
    let version = {
        (NSDictionary(contentsOf: plist)?["CFBundleShortVersionString"] as? String) ?? ""
    }

    for (name, why) in [("evil.aar", "not a valid"), ("other.aar", "not a valid")] {
        check("\(name) is refused",
              fails(why) { try Update.install(archive(name), version: "9.9.9", over: app) }
                  && version() == "1.0.0")
    }

    check("wrong version is refused",
          fails("not a valid") {
              try Update.install(archive("good.aar"), version: "9.9.8", over: app)
          } && version() == "1.0.0")
    check("rubbish is refused",
          fails("") { try Update.install(abc, version: "9.9.9", over: app) }
              && version() == "1.0.0")
    do {
        try Update.install(archive("good.aar"), version: "9.9.9", over: app)
        check("updated", version() == "9.9.9")
    } catch {
        check("update: \(error)", false)
    }
}

print("Mac code: \(good) checks passed, \(bad) failed")
exit(bad == 0 ? 0 : 1)
