// Test stand-in for the Mac app: the real connection and switching code with pretend Bluetooth
// devices.
//   server <folder> <port>      files in <folder> steer it:
//     go = press F16, report = copy the report, cable = a cable is plugged in,
//     give = Bring Here, ping = Test Connection (answer in ping.txt),
//     refuse = click Don't allow,
//     closed = Settings is closed, off = no Bluetooth,
//     stuck1 / stuck2 = that device doesn't answer, quit,
//     worn = the headphones are connected to the Mac (it also writes and removes this one)
@testable import MagicBridgeCore
import Foundation

setvbuf(stdout, nil, _IOLBF, 0)
let folder = URL(fileURLWithPath: CommandLine.arguments[1])
let port = UInt16(CommandLine.arguments[2])!

func flag(_ name: String) -> Bool {
    FileManager.default.fileExists(atPath: folder.appendingPathComponent(name).path)
}

func take(_ name: String) {
    try? FileManager.default.removeItem(at: folder.appendingPathComponent(name))
}

let airPods = "b4-40-00-00-00-03"

final class FakeRadio: Radio {
    let lock = NSLock()
    var here: Set<String> = []
    var ready: Bool { !flag("off") }
    let all = [("4c-57-00-00-00-01", "Test Mouse"), ("80-4a-00-00-00-02", "Test Keyboard")]

    func locked<T>(_ body: () -> T) -> T {
        lock.lock()
        defer { lock.unlock() }

        return body()
    }

    func paired() -> [(address: String, name: String)] {
        locked {
            all
                .filter { device in here.contains(device.0) }
                .map { device in (device.0, device.1) }
        }
    }

    func headphones() -> [(address: String, name: String)] { [(airPods, "Test AirPods")] }

    func connected(_ address: String) -> Bool {
        address == airPods ? flag("worn") : locked { here.contains(address) }
    }

    func isKeyboard(_ address: String) -> Bool { address.hasPrefix("80") }

    func unpair(_ address: String) {
        locked { _ = here.remove(address) }
        print("unpair \(address)")
    }

    func pair(_ address: String) -> Int32 {
        if flag("stuck\(address.suffix(1))") { return 4 }

        locked { _ = here.insert(address) }
        print("pair \(address)")

        return 0
    }

    func connect(_ address: String) -> Int32 {
        if address == airPods { answer("worn", "") }

        return 0
    }
}

let radio = FakeRadio()
radio.here = Set(radio.all.map { device in device.0 })
let bridge = Bridge(
    folder: folder,
    radio: radio,
    cabled: { flag("cable") ? ["Magic Keyboard"] : [] },
    tell: { text in print("say: \(text)") },
)
bridge.ackWait = 5
bridge.grabWait = 2.5
bridge.giveWait = 5
bridge.devices = radio.all.map { device in "\(device.0) \(device.1)" }
bridge.headphones = ["\(airPods) Test AirPods"]
let server = LinkServer(
    folder: folder,
    name: "Test Mac",
    allow: { pc, code in
        print("ask \(pc) \(code)")
        return !flag("refuse")
    },
    handle: bridge.answer,
)
server.pairing = !flag("closed")
guard server.start(port: port) else {
    print("port in use")
    exit(1)
}

print("ready")

// Writes what an action returns into a file of the folder, for the test to read.
func answer(_ file: String, _ text: String) {
    try? text.write(
        to: folder.appendingPathComponent(file),
        atomically: true,
        encoding: .utf8,
    )
}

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
        answer("report.txt", bridge.report())
    }

    if flag("ping") {
        take("ping")
        answer("ping.txt", bridge.test())
    }

    if flag("quit") { exit(0) }
    Thread.sleep(forTimeInterval: 0.05)
}
