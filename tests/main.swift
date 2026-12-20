// Test stand-in for the Mac app: the real connection and switching code with pretend Bluetooth devices.
//   server <folder> <port>      files in <folder> steer it: go = press F16, cable = a cable is plugged in, refuse = click Don't allow
import Foundation

setvbuf(stdout, nil, _IOLBF, 0)
final class FakeRadio: Radio {
    let lock = NSLock(); var here: Set<String> = []; var ready: Bool { true }
    let all = [("4c-57-00-00-00-01", "Test Mouse"), ("80-4a-00-00-00-02", "Test Keyboard")]
    func on<T>(_ f: () -> T) -> T { lock.lock(); defer { lock.unlock() }; return f() }
    func paired() -> [(address: String, name: String)] { on { all.filter { here.contains($0.0) }.map { ($0.0, $0.1) } } }
    func connected(_ a: String) -> Bool { on { here.contains(a) } }
    func unpair(_ a: String) { on { _ = here.remove(a) }; print("unpair \(a)") }
    func pair(_ a: String) -> Int32 { on { _ = here.insert(a) }; print("pair \(a)"); return 0 }
    func connect(_ a: String) -> Int32 { 0 }
}
let dir = URL(fileURLWithPath: CommandLine.arguments[1]), port = UInt16(CommandLine.arguments[2])!
func flag(_ n: String) -> Bool { FileManager.default.fileExists(atPath: dir.appendingPathComponent(n).path) }
let radio = FakeRadio(); radio.here = Set(radio.all.map { $0.0 })
let bridge = Bridge(dir: dir, radio: radio, cabled: { flag("cable") ? ["Magic Keyboard"] : [] }, tell: { print("say: \($0)") })
bridge.ackWait = 5; bridge.grabWait = 5
bridge.devices = radio.all.map { "\($0.0) \($0.1)" }
let server = LinkServer(dir: dir, name: "Test Mac", allow: { pc, code in print("ask \(pc) \(code)"); return !flag("refuse") }, handle: bridge.answer)
server.pairing = !flag("closed")
guard server.start(port: port) else { print("port in use"); exit(1) }
print("ready")
while true {
    server.pairing = !flag("closed")
    if flag("go") { try? FileManager.default.removeItem(at: dir.appendingPathComponent("go")); bridge.toPC(); print("done") }
    Thread.sleep(forTimeInterval: 0.05)
}
