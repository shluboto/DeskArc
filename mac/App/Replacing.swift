// DeskArc for Mac - the first start after MagicBridge, the name this app had before. What
// moves where is decided in OldApp.swift.
import AppKit

extension AppDelegate {
    // False when the user would rather quit than replace MagicBridge, this app's old name.
    // Both would want the same key and the same port.
    func replaceOldApp() -> Bool {
        let support = supportFolder.deletingLastPathComponent()
        let old = OldApp(
            support: support,
            applications: URL(fileURLWithPath: "/Applications"),
        )
        guard old.hasSettings || old.app != nil else { return true }

        let replace = ask(
            "DeskArc replaces MagicBridge",
            "MagicBridge is now called DeskArc. Your devices, the switch key and the "
                + "connection to the PC are taken over, and the old app goes to the Trash."
                + "\n\nmacOS will ask you to allow Bluetooth again.",
            "Continue",
            "Quit",
        )
        guard replace else { return false }

        quitOldApp()
        do {
            try old.moveSettings(to: supportFolder)
        } catch {
            alert("The settings of MagicBridge couldn't be moved", error.localizedDescription)
            return false
        }

        OldApp.copyPreferences(from: OldApp.identifier, to: .standard)
        if let app = old.app { trash(app) }

        return true
    }

    // macOS may not let one app remove another.
    private func trash(_ app: URL) {
        do {
            try FileManager.default.trashItem(at: app, resultingItemURL: nil)
        } catch {
            alert(
                "Move MagicBridge to the Trash yourself",
                "macOS doesn't let DeskArc remove it. The Finder shows it when you click OK. "
                    + "Until it is gone, DeskArc asks again at each start.",
            )
            NSWorkspace.shared.activateFileViewerSelecting([app])
        }
    }

    // Waits until it is gone: it writes its log until the end.
    private func quitOldApp() {
        let running = NSRunningApplication
            .runningApplications(withBundleIdentifier: OldApp.identifier)
        for app in running where !app.terminate() {
            app.forceTerminate()
        }

        let end = Date().addingTimeInterval(5)
        while Date() < end && running.contains(where: { app in !app.isTerminated }) {
            RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.1))
        }

        for app in running where !app.isTerminated {
            app.forceTerminate()
        }
    }
}
