// MagicBridge for Mac - headphones that move along with keyboard and mouse. They stay paired
// with both computers, so moving them only means connecting them. The PC does it, once
// keyboard and mouse have arrived.
import Foundation

extension Bridge {
    // The chosen headphones, as "address name" lines. They aren't in the list of devices,
    // because the PC pairs everything in there as a keyboard or mouse.
    var headphones: [String] {
        get { list("headphones") }
        set { save(newValue, "headphones") }
    }

    var headphonesHere: [String] {
        headphones.filter { line in radio.connected(address(line)) }
    }

    // The PC has let go of these. Answers "CONNECTED", or "FAILED" and the ones that didn't
    // come.
    func connectHeadphones(_ addresses: [String]) -> String {
        let wanted = headphones.filter { line in
            addresses.contains { name in name.lowercased() == address(line).lowercased() }
        }

        // keyboard and mouse first: Bring Here may still be fetching them
        wait(grabWait) { !self.isSwitching }
        wait(headphoneWait) {
            for line in wanted where !self.radio.connected(self.address(line)) {
                let result = self.radio.connect(self.address(line))
                self.log("connect \(self.address(line)): \(result)")
            }

            return wanted.allSatisfy { line in self.radio.connected(self.address(line)) }
        }

        let missing = wanted.filter { line in !radio.connected(address(line)) }
        for line in missing {
            let name = line.dropFirst(address(line).count + 1)
            say("\(name) didn't connect. Choose them in Control Center, under Sound.")
        }

        return missing.isEmpty
            ? "CONNECTED"
            : (["FAILED"] + missing.map(address)).joined(separator: " ")
    }

    // Tries at once and then every second.
    private func wait(_ seconds: TimeInterval, until done: () -> Bool) {
        let end = Date().addingTimeInterval(seconds)
        while !done() && Date() < end { Thread.sleep(forTimeInterval: 1) }
    }
}
