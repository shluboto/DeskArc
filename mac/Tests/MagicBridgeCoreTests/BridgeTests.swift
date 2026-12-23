// The switching logic with pretend Bluetooth and no PC.
import Testing
@testable import MagicBridgeCore

@MainActor
struct BridgeTests {
    @Test func withoutDevicesNothingMoves() {
        let (bridge, _, said) = make("bridge")

        bridge.toPC()

        #expect(bridge.status == "No devices chosen yet")
        #expect(said().last == "Not ready: No devices chosen yet.")
    }

    @Test func devicesAreKeptButRubbishIsNot() {
        let (bridge, _, _) = make("bridge")

        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse", "rubbish"]

        #expect(bridge.devices == ["4C-57-00-00-00-01 Magic Mouse"])
        #expect(bridge.status == "READY")
    }

    @Test func withoutAPCNothingChanges() {
        let (bridge, radio, said) = make("bridge")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]

        bridge.toPC()

        #expect(said().last == "The PC isn't reachable. Nothing was changed.")
        #expect(radio.here.count == 2)
        #expect(bridge.report().contains("PC: no answer"))
        #expect(bridge.test().contains("isn't connected"))
    }

    @Test func withoutBluetoothTheStatusSaysWhy() {
        let (bridge, radio, _) = make("bridge")
        radio.ready = false

        let status = answer(bridge, "status")

        #expect(status == ["Bluetooth is off, or MagicBridge is not allowed to use it"])
    }

    @Test func unknownCommandsGetNoAnswer() {
        let (bridge, _, _) = make("bridge")

        #expect(answer(bridge, "rm -rf /") == [])
        #expect(answer(bridge, "") == [])
    }

    @Test func aGrabThatFailsNamesTheDevice() {
        let (bridge, radio, _) = make("bridge")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
        radio.here = []
        radio.stuck = true

        #expect(answer(bridge, "grab") == ["FAILED 4C-57-00-00-00-01"])
    }

    @Test func aSleepingMouseDoesntHoldUpTheKeyboard() {
        let (bridge, radio, _) = make("bridge")
        let keyboard = "80-4a-00-00-00-02 Magic Keyboard"
        let mouse = "4C-57-00-00-00-01 Magic Mouse"
        bridge.devices = [mouse, keyboard]
        radio.here = []

        #expect(answer(bridge, "devices") == ["\(keyboard)\n\(mouse)"])
        #expect(answer(bridge, "grab") == ["GRABBED"])
        #expect(radio.here.map(\.0) == ["80-4a-00-00-00-02", "4C-57-00-00-00-01"])
        #expect(bridge.devices == [keyboard, mouse])
    }

    @Test func aReleaseEndsARunningGrab() {
        let (bridge, radio, _) = make("bridge")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
        radio.here = []
        radio.stuck = true
        radio.onPair = {
            radio.onPair = {}
            bridge.release([])
        }

        #expect(answer(bridge, "grab") == ["FAILED"])
    }

    @Test func listeningEndsWithTheConnection() {
        let (bridge, _, _) = make("bridge")
        var sent = 0

        bridge.answer("listen") { _ in
            sent += 1
            return sent < 3
        }

        #expect(sent == 3)
        #expect(bridge.pcOnline)
    }

    @Test func anOldPCDoesntAnswerTheTest() {
        let (bridge, _, _) = make("bridge")
        var sent = 0
        bridge.answer("listen") { _ in
            sent += 1
            return sent < 3
        }

        bridge.pingWait = 0.3

        #expect(bridge.test().contains("didn't answer"))
    }
}

// Bring Here: fetching the devices to this Mac.
@MainActor
struct BringHereTests {
    @Test func withoutDevicesItPointsToSettings() {
        let (bridge, _, said) = make("bring")

        bridge.bringHere()

        #expect(said().last?.contains("Settings") == true)
    }

    @Test func devicesAlreadyHereStay() {
        let (bridge, _, said) = make("bring")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]

        bridge.bringHere()

        #expect(said().last == "Keyboard and mouse are already on this Mac.")
    }

    @Test func devicesAwayAreFetched() {
        let (bridge, radio, said) = make("bring")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
        radio.here = []

        bridge.bringHere()

        #expect(said().last == "Keyboard and mouse are on this Mac.")
        #expect(radio.connected("4C-57-00-00-00-01"))
    }

    @Test func aDeviceThatWontComeSuggestsTheCable() {
        let (bridge, radio, said) = make("bring")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
        radio.here = []
        radio.stuck = true

        bridge.bringHere()

        #expect(said().last?.contains("cable") == true)
    }

    @Test func withoutBluetoothItIsNotReady() {
        let (bridge, radio, said) = make("bring")
        bridge.devices = ["4C-57-00-00-00-01 Magic Mouse"]
        radio.ready = false

        bridge.bringHere()

        #expect(said().last?.hasPrefix("Not ready") == true)
    }
}
