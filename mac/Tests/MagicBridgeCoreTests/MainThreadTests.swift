// onMain: work for the main thread, asked from other threads.
import Foundation
import Testing
@testable import MagicBridgeCore

@MainActor
struct MainThreadTests {
    @Test func manyThreadsAskingAtOnceDontStopTheApp() {
        let lock = NSLock()
        var sum = 0
        var left = 8
        for _ in 0..<8 {
            Thread.detachNewThread {
                var mine = 0
                for i in 0..<400 { mine += onMain { i } }
                lock.lock()
                sum += mine
                left -= 1
                lock.unlock()
            }
        }

        let end = Date().addingTimeInterval(20)
        let running = {
            lock.lock()
            defer { lock.unlock() }

            return left > 0
        }

        while Date() < end && running() {
            RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.01))
        }

        #expect(sum == 8 * (0..<400).reduce(0, +))
    }
}
