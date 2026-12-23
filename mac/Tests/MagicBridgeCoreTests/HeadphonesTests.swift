// Headphones that move along with keyboard and mouse.
import Foundation
import Testing
@testable import MagicBridgeCore

@MainActor
struct HeadphonesTests {
    let bridge: Bridge
    let radio: FakeRadio
    let said: () -> [String]

    init() {
        (bridge, radio, said) = make("headphones")
        bridge.headphoneWait = 0.5
        bridge.headphones = ["b4-40-00-00-00-03 AirPods"]
    }

    @Test func thePCHearsWhichOnesAreChosenAndWhichAreHere() {
        #expect(answer(bridge, "headphones") == ["b4-40-00-00-00-03 AirPods"])
        #expect(answer(bridge, "headphones here") == [""])

        radio.worn = ["b4-40-00-00-00-03"]

        #expect(answer(bridge, "headphones here") == ["b4-40-00-00-00-03 AirPods"])
    }

    @Test func theChoiceIsKeptAfterARestart() {
        let restarted = Bridge(
            folder: bridge.folder,
            radio: radio,
            cabled: { [] },
            tell: { _ in },
        )

        #expect(restarted.headphones == ["b4-40-00-00-00-03 AirPods"])
    }

    @Test func theyAreNoKeyboardOrMouse() {
        #expect(answer(bridge, "devices") == [""])
        #expect(bridge.status == "No devices chosen yet")
    }

    @Test func thisMacConnectsWhatThePCLetGo() {
        #expect(answer(bridge, "connect b4-40-00-00-00-03") == ["CONNECTED"])
        #expect(radio.worn == ["b4-40-00-00-00-03"])
        #expect(said().isEmpty)
    }

    @Test func onlyChosenOnesAreConnected() {
        #expect(answer(bridge, "connect b4-40-00-00-00-04") == ["CONNECTED"])
        #expect(radio.worn.isEmpty)
    }

    @Test func headphonesThatDontComeAreNamed() {
        radio.headphonesAnswer = false

        #expect(answer(bridge, "connect b4-40-00-00-00-03") == ["FAILED b4-40-00-00-00-03"])
        #expect(said().last?.hasPrefix("AirPods didn't connect") == true)
    }

    @Test func theReportNamesThem() {
        #expect(bridge.report()
            .contains("  headphones b4-40-00-00-00-03 AirPods: connected=false"))
    }
}
