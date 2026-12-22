// What the main queue delivers while the main thread waits, as it does in the app. These
// run in XCTest: Swift Testing runs a main-actor test inside a main-queue block, where the
// main queue can deliver nothing else; XCTest runs it on the main thread as the app does.
import Foundation
import XCTest
@testable import MagicBridgeCore

final class MainQueueTests: XCTestCase {
    // Bluetooth work on the main thread can still receive what the main queue delivers, as a
    // finished pairing is.
    func testTheMainQueueReachesAPairingInProgress() {
        var result = "none"
        Thread.detachNewThread {
            result = onMain { () -> String in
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
        while result == "none" && Date() < end {
            RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.05))
        }

        XCTAssertEqual(result, "delivered")
    }

    func testTestingTheConnectionShowsItsResult() {
        let (bridge, _, _) = make("model")
        let model = Model(bridge, testServer(bridge.folder), FakeSystem().system)
        var sent = 0
        bridge.answer("listen") { _ in
            sent += 1
            return sent < 2
        }

        bridge.pingWait = 0.2

        model.test()
        XCTAssertEqual(model.testResult, "Testing…")

        spin(0.8)

        XCTAssertEqual(model.testResult?.contains("didn't answer"), true)
    }
}
