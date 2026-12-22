// MagicBridge for Mac - Bluetooth. All calls run on the main thread, where IOBluetooth
// delivers its callbacks.
import CoreBluetooth
import Foundation
import IOBluetooth

protocol Radio {
    var ready: Bool { get }
    // keyboards, mice and trackpads only: the PC switches on just their input service
    func paired() -> [(address: String, name: String)]
    func connected(_ a: String) -> Bool
    func unpair(_ a: String)
    func pair(_ a: String) -> Int32
    func connect(_ a: String) -> Int32
}

// Runs work on the main thread and waits for it. A run-loop block, not
// DispatchQueue.main.sync: inside a main-queue block the main queue can't deliver
// anything else. The work escapes because the run loop may still hold the block after it
// ran.
func onMain<T>(_ work: @escaping () -> T) -> T {
    if Thread.isMainThread { return work() }
    let box = MainResult<T>(), done = DispatchSemaphore(value: 0)
    CFRunLoopPerformBlock(CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue) {
        box.result = work()
        done.signal()
    }
    CFRunLoopWakeUp(CFRunLoopGetMain())
    done.wait()
    return box.result!
}

private final class MainResult<T> { var result: T? }

func isAddress(_ s: String) -> Bool {
    s.range(of: "^[0-9a-fA-F]{2}([-:][0-9a-fA-F]{2}){5}$", options: .regularExpression) != nil
}

final class Pairing: NSObject {
    var finished = false
    var result: IOReturn = -1

    @objc(devicePairingFinished:error:) func done(_ sender: Any!, error: IOReturn) {
        result = error
        finished = true
    }

    @objc(devicePairingUserConfirmationRequest:numericValue:)
    func confirm(_ sender: Any!, numericValue: BluetoothNumericValue) {
        (sender as? IOBluetoothDevicePair)?.replyUserConfirmation(true)
    }
}

struct MacRadio: Radio {
    var ready: Bool {
        onMain {
            CBManager.authorization != .denied
                && CBManager.authorization != .restricted
                && IOBluetoothHostController.default()?.powerState == kBluetoothHCIPowerStateON
        }
    }

    func paired() -> [(address: String, name: String)] {
        onMain {
            ((IOBluetoothDevice.pairedDevices() as? [IOBluetoothDevice]) ?? [])
                .filter {
                    $0.deviceClassMajor
                        == BluetoothDeviceClassMajor(kBluetoothDeviceClassMajorPeripheral)
                }
                .map { ($0.addressString ?? "", $0.name ?? "") }
        }
    }

    func connected(_ a: String) -> Bool {
        onMain { IOBluetoothDevice(addressString: a)?.isConnected() ?? false }
    }

    func connect(_ a: String) -> Int32 {
        onMain { IOBluetoothDevice(addressString: a)?.openConnection() ?? -1 }
    }

    func unpair(_ a: String) {
        onMain {
            let remove = Selector(("remove")) // private: macOS has no public call for this
            if let d = IOBluetoothDevice(addressString: a), d.responds(to: remove) {
                _ = d.perform(remove)
            }
        }
    }

    // IOBluetooth is used on the main thread, but the waiting happens on the calling
    // thread, so the menu and Settings stay usable.
    func pair(_ a: String) -> Int32 {
        guard let dp = onMain({ () -> (IOBluetoothDevice, IOBluetoothDevicePair)? in
            guard let d = IOBluetoothDevice(addressString: a),
                  let p = IOBluetoothDevicePair(device: d)
            else { return nil }
            return (d, p)
        }) else { return -1 }
        let (d, p) = dp, w = Pairing()
        // macOS removes a pairing a moment after it was asked to: until then the device still
        // counts as paired.
        wait(3) { !d.isPaired() }
        let r = onMain {
            p.delegate = w
            return p.start()
        }
        if r != 0 { return r }
        // Only the device's own pairing counts: a finished message may belong to another
        // device's pairing.
        wait(30) { d.isPaired() || (w.finished && w.result != 0) }
        return onMain {
            if d.isPaired() { return 0 }
            p.stop()
            return withExtendedLifetime(w) { w.finished ? w.result : -1 }
        }
    }

    private func wait(_ seconds: TimeInterval, until done: @escaping () -> Bool) {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end && !onMain(done) {
            if Thread.isMainThread {
                RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.1))
            } else {
                Thread.sleep(forTimeInterval: 0.1)
            }
        }
    }
}

// Apple devices plugged in by cable: they don't answer over Bluetooth.
func cabledDevices() -> [String] {
    var it: io_iterator_t = 0
    var names = Set<String>()
    guard IOServiceGetMatchingServices(
        kIOMainPortDefault, IOServiceMatching("IOUSBHostDevice"), &it) == 0
    else { return [] }
    while case let s = IOIteratorNext(it), s != 0 {
        if let n = IORegistryEntryCreateCFProperty(
            s, "USB Product Name" as CFString, kCFAllocatorDefault, 0)?
            .takeRetainedValue() as? String,
           n.range(
               of: "^Magic (Keyboard|Mouse|Trackpad)", options: .regularExpression) != nil {
            names.insert(n)
        }
        IOObjectRelease(s)
    }
    IOObjectRelease(it)
    return names.sorted()
}
