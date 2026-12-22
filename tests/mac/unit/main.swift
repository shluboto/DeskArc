// The Mac code that needs no second computer.   unit <folder>
import Carbon
import CryptoKit
import Foundation

var good = 0, bad = 0

func check(_ what: String, _ ok: Bool) {
    if ok {
        good += 1
    } else {
        bad += 1
        print("FAIL  \(what)")
    }
}

func fails(_ part: String, _ f: () throws -> Void) -> Bool {
    do {
        try f()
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

    func paired() -> [(address: String, name: String)] { here.map { ($0.0, $0.1) } }

    func connected(_ a: String) -> Bool { here.contains { $0.0 == a } }

    func unpair(_ a: String) { here.removeAll { $0.0 == a } }

    func pair(_ a: String) -> Int32 {
        onPair()
        if stuck { return 4 }
        here.append((a, "x"))
        return 0
    }

    func connect(_ a: String) -> Int32 { 0 }
}

let root = URL(fileURLWithPath: CommandLine.arguments[1])
let fm = FileManager.default

func folder(_ n: String) -> URL {
    let u = root.appendingPathComponent(n)
    try? fm.createDirectory(at: u, withIntermediateDirectories: true)
    return u
}

func make(_ n: String) -> (Bridge, FakeRadio, () -> [String]) {
    let r = FakeRadio()
    var said: [String] = []
    let b = Bridge(dir: folder(n), radio: r, cabled: { [] }, tell: { said.append($0) })
    b.grabWait = 1.5
    return (b, r, { said })
}

func answer(_ b: Bridge, _ c: String) -> [String] {
    var a: [String] = []
    b.answer(c) {
        a.append($0)
        return true
    }
    return a
}

// Many threads asking the main thread at once: the app must not stop
do {
    let lock = NSLock()
    var sum = 0, left = 8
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
    while Date() < end && {
        lock.lock()
        defer { lock.unlock() }
        return left > 0
    }() {
        RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.01))
    }
    check("main thread under load", sum == 8 * (0..<400).reduce(0, +))
}

// Bluetooth work on the main thread can still receive what the main queue delivers, as a
// finished pairing is
do {
    var answer = "none"
    Thread.detachNewThread {
        answer = onMain { () -> String in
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
    while answer == "none" && Date() < end {
        RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.05))
    }
    check("the main queue reaches a pairing in progress: \(answer)", answer == "delivered")
}

// Bridge
do {
    let (b, r, said) = make("bridge")
    check("no devices yet", b.status == "No devices chosen yet")
    b.toPC()
    check("says so", said().last == "Not ready: No devices chosen yet.")

    b.devices = ["4C-57-00-00-00-01 Magic Mouse", "rubbish"]
    check("devices are kept, rubbish is not",
          b.devices == ["4C-57-00-00-00-01 Magic Mouse"] && b.status == "READY")
    b.toPC()
    check("no PC",
          said().last == "The PC isn't reachable. Nothing was changed." && r.here.count == 2)

    r.ready = false
    check("no Bluetooth",
          answer(b, "status") == ["Bluetooth is off, or MagicBridge is not allowed to use it"])
    r.ready = true
    check("unknown command", answer(b, "rm -rf /") == [] && answer(b, "") == [])
    check("no PC in the report", b.report().contains("PC: no answer"))
    check("test without a PC", b.test().contains("isn't connected"))

    r.here = []
    r.stuck = true
    check("grab fails", answer(b, "grab") == ["FAILED 4C-57-00-00-00-01"])
    r.onPair = {
        r.onPair = {}
        b.release([])
    }
    check("a release ends a running grab", answer(b, "grab") == ["FAILED"])

    var n = 0
    b.answer("listen") { _ in
        n += 1
        return n < 3
    }
    check("listening ends with the connection", n == 3 && b.pcOnline)
    b.pingWait = 0.3
    check("test: an old PC doesn't answer", b.test().contains("didn't answer"))
}

// Fetching the devices to this Mac
do {
    let (b, r, said) = make("bring")
    b.bringHere()
    check("nothing chosen", said().last?.contains("Settings") == true)

    b.devices = ["4C-57-00-00-00-01 Magic Mouse"]
    b.bringHere()
    check("already here", said().last == "Keyboard and mouse are already on this Mac.")

    r.here = []
    b.bringHere()
    check("fetched",
          said().last == "Keyboard and mouse are on this Mac."
              && r.connected("4C-57-00-00-00-01"))

    r.here = []
    r.stuck = true
    b.bringHere()
    check("won't come", said().last?.contains("cable") == true)
    r.stuck = false

    r.ready = false
    b.bringHere()
    check("no Bluetooth", said().last?.hasPrefix("Not ready") == true)
    r.ready = true
}

// Model
do {
    let (b, r, _) = make("model")
    var login = false, denied = false
    let s = LinkServer(dir: b.dir, name: "x", allow: { _, _ in false }, handle: { _, _ in })
    let system = Model.System(
        bluetoothDenied: { denied },
        startsAtLogin: { login },
        setStartAtLogin: {
            if denied { throw Problem("no") }
            login = $0
        })
    let m = Model(b, s, system)
    m.open()
    RunLoop.current.run(until: Date().addingTimeInterval(1.7))
    m.close()
    check("Apple devices are suggested",
          b.devices == ["4c-57-00-00-00-01 Magic Mouse"]
              && m.devices.map(\.chosen) == [true, false]
              && m.pc == "Not set up yet"
              && m.bluetooth)

    m.choose(m.devices[1], true)
    check("choose", b.devices.count == 2)
    m.choose(m.devices[0], false)
    check("unchoose", b.devices == ["d1-91-00-00-00-09 Pebble"])

    r.here = []
    m.refresh()
    check("not here now", m.devices.count == 1 && !m.devices[0].here)
    r.ready = false
    m.refresh()
    check("without Bluetooth", !m.bluetooth)

    m.login(true)
    check("start with Mac", m.atLogin)
    denied = true
    m.login(false)
    check("macOS refuses", m.atLogin && m.denied)

    try! Data(count: 32).write(to: s.keyFile)
    m.refresh()
    check("known PC is off", m.pc.hasPrefix("Not reachable"))
    var n = 0
    b.answer("listen") { _ in
        n += 1
        return n < 2
    }
    m.refresh()
    check("PC connected", m.pc == "Connected" && !m.notSetUp)

    b.pingWait = 0.2
    m.test()
    check("testing", m.testResult == "Testing…")
    RunLoop.current.run(until: Date().addingTimeInterval(0.8))
    check("test result shown", m.testResult?.contains("didn't answer") == true)
}

// KeyBridge
do {
    let home = folder("home")
    let (b, _, _) = make("after")
    let k = KeyBridge(home: home)
    check("no KeyBridge", !k.installed)

    let dirs = [
        ".keybridge", ".ssh", "Applications/KeyBridge Helper.app", "Library/LaunchAgents",
    ]
    for d in dirs {
        try! fm.createDirectory(
            at: home.appendingPathComponent(d),
            withIntermediateDirectories: true)
    }
    let keys = home.appendingPathComponent(".ssh/authorized_keys")
    try! ("ssh-rsa A other\n"
        + "restrict,command=\"$HOME/.keybridge/kb.sh ssh\" ssh-ed25519 B\n"
        + "ssh-rsa C last\n").write(to: keys, atomically: true, encoding: .utf8)
    try! "4c-57-00-00-00-01 Mouse\n".write(
        to: home.appendingPathComponent(".keybridge/devices"),
        atomically: true,
        encoding: .utf8)
    var quit = false
    check("KeyBridge is there", k.installed)

    k.replace(b) { quit = true }
    let helper = home.appendingPathComponent("Applications/KeyBridge Helper.app").path
    check("replaced",
          quit
              && !k.installed
              && b.devices == ["4c-57-00-00-00-01 Mouse"]
              && !fm.fileExists(atPath: helper))
    check("only its own SSH key goes",
          (try! String(contentsOf: keys, encoding: .utf8))
              == "ssh-rsa A other\nssh-rsa C last\n")
    k.replace(b) {}
    check("twice does no harm", b.devices.count == 1)
}

// Connection: broken and unexpected messages
do {
    let s = LinkServer(
        dir: folder("link"),
        name: "x",
        allow: { _, _ in true },
        handle: { _, r in _ = r("a") })
    let port = UInt16.random(in: 20000...48000)
    check("start", s.start(port: port))
    check("port in use", !s.start(port: port))
    s.pairing = true
    check("pairing", s.pairing)

    func talk(_ parts: [Data]) -> Data {
        let f = socket(AF_INET, SOCK_STREAM, 0)
        defer { close(f) }
        var a = sockaddr_in()
        a.sin_family = sa_family_t(AF_INET)
        a.sin_port = port.bigEndian
        a.sin_addr.s_addr = inet_addr("127.0.0.1")
        _ = withUnsafePointer(to: &a) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                Darwin.connect(f, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }
        for p in parts { _ = p.withUnsafeBytes { send(f, $0.baseAddress, p.count, 0) } }
        shutdown(f, SHUT_WR)
        var all = Data(), buf = [UInt8](repeating: 0, count: 65536)
        while true {
            let n = recv(f, &buf, buf.count, 0)
            if n <= 0 { return all }
            all += buf.prefix(n)
        }
    }

    func frame(_ d: Data) -> Data {
        withUnsafeBytes(of: UInt32(d.count).bigEndian) { Data($0) } + d
    }

    func text(_ s: String) -> Data { frame(Data(s.utf8)) }

    check("hello", talk([text("MB1 hello")]) == text("MB1 x"))
    check("nonsense", talk([text("GET / HTTP/1.1")]).isEmpty)
    check("empty message", talk([frame(Data())]).isEmpty)
    check("too long", talk([Data([0xFF, 0xFF, 0xFF, 0xFF])]).isEmpty)
    check("cut off", talk([Data([0, 0])]).isEmpty)

    let b64 = { (n: Int) in Data(count: n).base64EncodedString() }
    check("pairing with a bad key",
          talk([text("MB1 pair\npc\n\(b64(10))\nAQAB\n\(b64(32))")]).isEmpty)
    check("pairing with an impossible key",
          talk([text("MB1 pair\npc\n\(b64(256))\n\(b64(0))\n\(b64(32))")]).isEmpty)
    let n = Data((0..<256).map { _ in UInt8.random(in: 0...255) })
    var odd = n
    odd[0] |= 0x80
    odd[255] |= 1
    let r = talk([
        text("MB1 pair\npc\n\(odd.base64EncodedString())\nAQAB\n\(b64(32))"),
        frame(Data(count: 32)),
    ])
    check("a number that breaks its promise", r.count > 300 && s.key == nil)

    check("a PC we don't know", talk([text("MB1 open\nabc\n\(b64(32))")]) == text("unknown"))
    let k = Data(count: 32)
    try! k.write(to: s.keyFile)
    let id = SHA256.hash(data: k).prefix(8).map { String(format: "%02x", $0) }.joined()
    check("known name, wrong proof",
          talk([text("MB1 open\n\(id)\n\(b64(32))"), frame(Data(count: 32))]).count > 80)

    func dial() -> Int32 {
        let f = socket(AF_INET, SOCK_STREAM, 0)
        var a = sockaddr_in()
        a.sin_family = sa_family_t(AF_INET)
        a.sin_port = port.bigEndian
        a.sin_addr.s_addr = inet_addr("127.0.0.1")
        _ = withUnsafePointer(to: &a) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                Darwin.connect(f, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }
        return f
    }

    let idle = (0..<4).map { _ in dial() }
    Thread.sleep(forTimeInterval: 0.3)
    check("a fifth stranger from one computer is turned away",
          talk([text("MB1 hello")]).isEmpty)
    idle.forEach { close($0) }
    Thread.sleep(forTimeInterval: 0.5)
    check("once they leave, it gets in", talk([text("MB1 hello")]) == text("MB1 x"))
}

// Switch key
do {
    check("default",
          Hotkey.f16.name() == "F16"
              && Hotkey.choices.map { $0.name() }.joined(separator: " ")
                  == "F13 F14 F15 F16 F17 F18 F19")
    let k = Hotkey(code: 40, mods: UInt32(cmdKey | optionKey | 0x8000))
    check("names",
          k.name(char: "k") == "⌥⌘K"
              && k.name() == "⌥⌘key 40"
              && Hotkey(code: 49, mods: UInt32(controlKey | shiftKey)).name() == "⌃⇧Space"
              && Hotkey(code: 122, mods: 0).name() == "F1")
    check("saved",
          Hotkey(saved: k.saved) == k
              && Hotkey(saved: "x y") == nil
              && Hotkey(saved: "1") == nil)
    check("allowed",
          Hotkey.f16.problem == nil
              && k.problem == nil
              && Hotkey(code: 8, mods: UInt32(cmdKey | shiftKey)).problem == nil)
    check("a plain key",
          Hotkey(code: 40, mods: 0).problem != nil
              && Hotkey(code: 96, mods: 0).problem != nil
              && Hotkey(code: 40, mods: UInt32(shiftKey)).problem != nil)
    check("macOS keeps its own",
          Hotkey(code: 8, mods: UInt32(cmdKey)).problem?.contains("macOS") == true
              && Hotkey(code: 48, mods: UInt32(cmdKey)).problem != nil)

    let (b, _, _) = make("keys")
    let m = Model(
        b,
        LinkServer(dir: b.dir, name: "x", allow: { _, _ in false }, handle: { _, _ in }),
        Model.System(
            bluetoothDenied: { false },
            startsAtLogin: { false },
            setStartAtLogin: { _ in }))
    var taken: [String] = []
    m.setKey = { k, n in
        if let p = k.problem { return p }
        taken.append(n)
        return nil
    }
    m.choose(Hotkey(code: 40, mods: 0), "K")
    check("a plain key is refused", m.keyProblem != nil && m.key == .f16)
    m.choose(k, "⌥⌘K")
    check("a combination is taken",
          m.keyProblem == nil && m.key == k && m.keyName == "⌥⌘K" && taken == ["⌥⌘K"])

    var paused: [Bool] = []
    m.pauseKey = { paused.append($0) }
    m.record()
    check("recording", m.recording)
    m.close()
    check("closing stops recording", !m.recording && paused == [true, false])

    m.record()
    m.pressed(code: 53, flags: [], chars: "\u{1b}")
    check("Esc cancels", !m.recording && m.key == k)
    m.record()
    m.pressed(code: 11, flags: [.control, .option, .shift], chars: "b")
    check("a recorded combination", m.keyName == "⌃⌥⇧B" && m.keyProblem == nil)
    m.record()
    m.pressed(code: 11, flags: [], chars: "b")
    check("a recorded plain key is refused", m.keyProblem != nil && m.keyName == "⌃⌥⇧B")
    m.record()
    m.pressed(code: 105, flags: .command, chars: "")
    check("cmd with F13", m.keyName == "⌘F13")
}

// Updates
do {
    let hash = SHA256.hash(data: Data("abc".utf8)).map { String(format: "%02x", $0) }.joined()
    var asked = ""
    let r = try! Release(
        "2.10.0\r\n\(hash.uppercased())  a.aar\n\(String(hash.reversed())) b.aar\n")
    check("newer",
          r.newer(than: "2.9.1") && !r.newer(than: "2.10.0") && !r.newer(than: "3.0.0"))
    let fetched = try? r.fetch("a.aar") {
        asked = $0
        return Data("abc".utf8)
    }
    check("fetch",
          fetched == Data("abc".utf8)
              && asked
                  == "https://github.com/shluboto/MagicBridge/releases/download/v2.10.0/a.aar")
    check("damaged", fails("damaged") { _ = try r.fetch("b.aar") { _ in Data("abc".utf8) } })
    check("missing", fails("missing") { _ = try r.fetch("c.aar") { _ in Data() } })
    check("no version file", fails("can't be read") { _ = try Release("<html>") })

    let f = folder("files").appendingPathComponent("x")
    try! Data("abc".utf8).write(to: f)
    check("download", (try? Release.download(f.absoluteString)) == Data("abc".utf8))
    check("no file", fails("") { _ = try Release.download(f.absoluteString + "y") })

    // run.sh puts these here: old/ = version 1.0.0, good.aar = version 9.9.9,
    // evil.aar = changed after signing, other.aar = another app
    let app = root.appendingPathComponent("old/MagicBridge.app")
    let aar = { (n: String) in try! Data(contentsOf: root.appendingPathComponent(n)) }
    let plist = app.appendingPathComponent("Contents/Info.plist")
    let version = {
        (NSDictionary(contentsOf: plist)?["CFBundleShortVersionString"] as? String) ?? ""
    }
    for (n, why) in [("evil.aar", "not a valid"), ("other.aar", "not a valid")] {
        check("\(n) is refused",
              fails(why) { try Update.install(aar(n), version: "9.9.9", over: app) }
                  && version() == "1.0.0")
    }
    check("wrong version is refused",
          fails("not a valid") {
              try Update.install(aar("good.aar"), version: "9.9.8", over: app)
          } && version() == "1.0.0")
    check("rubbish is refused",
          fails("") { try Update.install(Data("abc".utf8), version: "9.9.9", over: app) }
              && version() == "1.0.0")
    do {
        try Update.install(aar("good.aar"), version: "9.9.9", over: app)
        check("updated", version() == "9.9.9")
    } catch {
        check("update: \(error)", false)
    }
}

print("Mac code: \(good) checks passed, \(bad) failed")
exit(bad == 0 ? 0 : 1)
