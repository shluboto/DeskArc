// MagicBridge for Mac - Bluetooth. All calls run on the main thread, where IOBluetooth
// delivers its callbacks.
import CoreBluetooth
import Foundation
import IOBluetooth

protocol Radio {
    var ready: Bool { get }

    // keyboards, mice and trackpads only: the PC switches on just their input service
    func paired() -> [(address: String, name: String)]
    // the headphones paired with this Mac, connected or not
    func headphones() -> [(address: String, name: String)]
    func connected(_ address: String) -> Bool
    func isKeyboard(_ address: String) -> Bool
    func unpair(_ address: String)
    func pair(_ address: String) -> Int32
    func connect(_ address: String) -> Int32
}

// Runs work on the main thread and waits for it. A run-loop block, not
// DispatchQueue.main.sync: inside a main-queue block the main queue can't deliver
// anything else. The work escapes because the run loop may still hold the block after it
// ran.
func onMain<T>(_ work: @escaping () -> T) -> T {
    if Thread.isMainThread { return work() }

    let box = MainResult<T>()
    let done = DispatchSemaphore(value: 0)
    CFRunLoopPerformBlock(CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue) {
        box.result = work()
        done.signal()
    }

    CFRunLoopWakeUp(CFRunLoopGetMain())
    done.wait()

    return box.result!
}

private final class MainResult<T> { var result: T? }

func isAddress(_ text: String) -> Bool {
    let pattern = "^[0-9a-fA-F]{2}([-:][0-9a-fA-F]{2}){5}$"

    return text.range(of: pattern, options: .regularExpression) != nil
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
        paired(kBluetoothDeviceClassMajorPeripheral)
    }

    func headphones() -> [(address: String, name: String)] {
        paired(kBluetoothDeviceClassMajorAudio)
    }

    private func paired(_ kind: Int) -> [(address: String, name: String)] {
        onMain {
            let all = (IOBluetoothDevice.pairedDevices() as? [IOBluetoothDevice]) ?? []
            let wanted = BluetoothDeviceClassMajor(kind)

            return all
                .filter { device in device.deviceClassMajor == wanted }
                .map { device in (device.addressString ?? "", device.name ?? "") }
        }
    }

    func connected(_ address: String) -> Bool {
        onMain { IOBluetoothDevice(addressString: address)?.isConnected() ?? false }
    }

    // macOS remembers this for a while after the device was unpaired.
    func isKeyboard(_ address: String) -> Bool {
        onMain {
            let kind = IOBluetoothDevice(addressString: address)?.deviceClassMinor ?? 0

            return Int(kind) & kBluetoothDeviceClassMinorPeripheral1Keyboard != 0
        }
    }

    func connect(_ address: String) -> Int32 {
        onMain { IOBluetoothDevice(addressString: address)?.openConnection() ?? -1 }
    }

    func unpair(_ address: String) {
        onMain {
            let remove = Selector(("remove")) // private: macOS has no public call for this
            if let device = IOBluetoothDevice(addressString: address),
               device.responds(to: remove) {
                _ = device.perform(remove)
            }
        }
    }

    // IOBluetooth is used on the main thread, but the waiting happens on the calling
    // thread, so the menu and Settings stay usable.
    func pair(_ address: String) -> Int32 {
        let found = onMain { () -> (IOBluetoothDevice, IOBluetoothDevicePair)? in
            guard let device = IOBluetoothDevice(addressString: address),
                  let pairing = IOBluetoothDevicePair(device: device)
            else { return nil }

            return (device, pairing)
        }

        guard let found else { return -1 }

        let (device, pairing) = found
        let watcher = Pairing()
        // macOS removes a pairing a moment after it was asked to: until then the device still
        // counts as paired.
        wait(3) { !device.isPaired() }
        let started = onMain {
            pairing.delegate = watcher

            return pairing.start()
        }

        if started != 0 { return started }

        // Only the device's own pairing counts: a finished message may belong to another
        // device's pairing.
        wait(30) { device.isPaired() || (watcher.finished && watcher.result != 0) }

        return onMain {
            if device.isPaired() { return 0 }
            pairing.stop()

            return withExtendedLifetime(watcher) { watcher.finished ? watcher.result : -1 }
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
    var iterator: io_iterator_t = 0
    var names = Set<String>()
    let found = IOServiceGetMatchingServices(
        kIOMainPortDefault,
        IOServiceMatching("IOUSBHostDevice"),
        &iterator,
    )
    guard found == 0 else { return [] }

    while case let service = IOIteratorNext(iterator), service != 0 {
        let pattern = "^Magic (Keyboard|Mouse|Trackpad)"
        if let name = productName(service),
           name.range(of: pattern, options: .regularExpression) != nil {
            names.insert(name)
        }

        IOObjectRelease(service)
    }

    IOObjectRelease(iterator)

    return names.sorted()
}

private func productName(_ service: io_object_t) -> String? {
    let property = IORegistryEntryCreateCFProperty(
        service,
        "USB Product Name" as CFString,
        kCFAllocatorDefault,
        0,
    )

    return property?.takeRetainedValue() as? String
}
