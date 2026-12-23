// What the Settings window shows and changes.
import Foundation
import Testing
@testable import MagicBridgeCore

// macOS's answers about Bluetooth and starting at login, as a test sets them.
final class FakeSystem {
    var login = false
    var denied = false

    var system: Model.System {
        Model.System(
            bluetoothDenied: { self.denied },
            startsAtLogin: { self.login },
            setStartAtLogin: { start in
                if self.denied { throw Problem("no") }
                self.login = start
            },
        )
    }
}

@MainActor
struct ModelTests {
    let bridge: Bridge
    let radio: FakeRadio
    let server: LinkServer
    let macOS = FakeSystem()
    let model: Model

    init() {
        (bridge, radio, _) = make("model")
        server = testServer(bridge.folder)
        model = Model(bridge, server, macOS.system)
    }

    // Opens Settings long enough for its first look at the devices.
    func openOnce() {
        model.open()
        spin(1.7)
        model.close()
    }

    @Test func appleDevicesAreSuggested() {
        openOnce()

        #expect(bridge.devices == ["4c-57-00-00-00-01 Magic Mouse"])
        #expect(model.devices.map(\.chosen) == [true, false, false])
        #expect(model.pc == "Not set up yet")
        #expect(model.bluetooth)
    }

    @Test func devicesAreChosenAndUnchosen() {
        openOnce()

        model.choose(model.devices[1], true)
        #expect(bridge.devices.count == 2)

        model.choose(model.devices[0], false)
        #expect(bridge.devices == ["d1-91-00-00-00-09 Pebble"])
    }

    @Test func aDeviceThatLeftIsShownAsAway() {
        openOnce()
        radio.here = []

        model.refresh()

        #expect(model.devices.map(\.name) == ["Magic Mouse", "AirPods"])
        #expect(!model.devices[0].here)
    }

    @Test func headphonesHaveAListOfTheirOwn() {
        openOnce()

        model.choose(model.devices[2], true)
        #expect(bridge.headphones == ["b4-40-00-00-00-03 AirPods"])
        #expect(bridge.devices == ["4c-57-00-00-00-01 Magic Mouse"])
        #expect(!model.devices[2].here)

        radio.worn = ["b4-40-00-00-00-03"]
        model.refresh()
        #expect(model.devices[2].here)

        model.choose(model.devices[2], false)
        #expect(bridge.headphones == [])
    }

    @Test func withoutBluetoothItSaysSo() {
        radio.ready = false

        model.refresh()

        #expect(!model.bluetooth)
    }

    @Test func startWithMacFollowsMacOS() {
        model.login(true)
        #expect(model.atLogin)

        macOS.denied = true
        model.login(false)

        #expect(model.atLogin)
        #expect(model.denied)
    }

    @Test func theConnectionToThePCIsShown() throws {
        try Data(count: 32).write(to: server.keyFile)
        model.refresh()
        #expect(model.pc.hasPrefix("Not reachable"))

        var sent = 0
        bridge.answer("listen") { _ in
            sent += 1
            return sent < 2
        }

        model.refresh()

        #expect(model.pc == "Connected")
        #expect(!model.notSetUp)
    }
}
