// Test stand-in for the Mac app: the real connection and switching code with pretend Bluetooth
// devices.
//   server <folder> <port>      files in <folder> steer it:
//     go = press F16, report = copy the report, cable = a cable is plugged in,
//     give = Bring Here, ping = Test Connection (answer in ping.txt),
//     refuse = click Don't allow,
//     closed = Settings is closed, off = no Bluetooth,
//     stuck1 / stuck2 = that device doesn't answer, quit
import Foundation

setvbuf(stdout, nil, _IOLBF, 0)
let dir = URL(fileURLWithPath: CommandLine.arguments[1])
let port = UInt16(CommandLine.arguments[2])!

func flag(_ n: String) -> Bool {
    FileManager.default.fileExists(atPath: dir.appendingPathComponent(n).path)
}

func take(_ n: String) {
    try? FileManager.default.removeItem(at: dir.appendingPathComponent(n))
}

final class FakeRadio: Radio {
    let lock = NSLock()
    var here: Set<String> = []
    var ready: Bool { !flag("off") }
    let all = [("4c-57-00-00-00-01", "Test Mouse"), ("80-4a-00-00-00-02", "Test Keyboard")]

    func on<T>(_ f: () -> T) -> T {
        lock.lock()
        defer { lock.unlock() }
        return f()
    }

    func paired() -> [(address: String, name: String)] {
        on { all.filter { here.contains($0.0) }.map { ($0.0, $0.1) } }
    }

    func connected(_ a: String) -> Bool { on { here.contains(a) } }

    func unpair(_ a: String) {
        on { _ = here.remove(a) }
        print("unpair \(a)")
    }

    func pair(_ a: String) -> Int32 {
        if flag("stuck\(a.suffix(1))") { return 4 }
        on { _ = here.insert(a) }
        print("pair \(a)")
        return 0
    }

    func connect(_ a: String) -> Int32 { 0 }
}

let radio = FakeRadio()
radio.here = Set(radio.all.map { $0.0 })
let bridge = Bridge(
    dir: dir,
    radio: radio,
    cabled: { flag("cable") ? ["Magic Keyboard"] : [] },
    tell: { print("say: \($0)") })
bridge.ackWait = 5
bridge.grabWait = 2.5
bridge.giveWait = 5
bridge.devices = radio.all.map { "\($0.0) \($0.1)" }
let server = LinkServer(
    dir: dir,
    name: "Test Mac",
    allow: { pc, code in
        print("ask \(pc) \(code)")
        return !flag("refuse")
    },
    handle: bridge.answer)
server.pairing = !flag("closed")
guard server.start(port: port) else {
    print("port in use")
    exit(1)
}
print("ready")

while true {
    server.pairing = !flag("closed")
    if flag("go") {
        take("go")
        bridge.toPC()
        print("done")
    }
    if flag("give") {
        take("give")
        bridge.bringHere()
        print("done")
    }
    if flag("report") {
        take("report")
        try? bridge.report().write(
            to: dir.appendingPathComponent("report.txt"),
            atomically: true,
            encoding: .utf8)
    }
    if flag("ping") {
        take("ping")
        try? bridge.test().write(
            to: dir.appendingPathComponent("ping.txt"),
            atomically: true,
            encoding: .utf8)
    }
    if flag("quit") { exit(0) }
    Thread.sleep(forTimeInterval: 0.05)
}
