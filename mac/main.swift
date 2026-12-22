// MagicBridge for Mac - the menu in the menu bar, the F16 key and the windows.
import AppKit
import Carbon
import CoreBluetooth
import ServiceManagement
import SwiftUI
import UserNotifications

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate, NSWindowDelegate,
    UNUserNotificationCenterDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    private let state = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private var bridge: Bridge!
    private var server: LinkServer!
    private var model: Model!
    private var window: NSWindow?
    private var welcome: NSWindow?
    private var hotKey: EventHotKeyRef?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let path = Bundle.main.bundlePath
        if path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/") {
            alert(
                "Move MagicBridge to Applications first",
                "Drag MagicBridge onto the Applications folder in this window, "
                    + "then open it from there.",
            )
            return NSApp.terminate(nil)
        }

        makeParts()
        guard replaceKeyBridge() else { return NSApp.terminate(nil) }

        _ = bridge.radio.ready // macOS asks for Bluetooth access here
        UNUserNotificationCenter.current().delegate = self
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { _, _ in }
        loadSwitchKey()
        connectModel()
        buildMenu()
        installKeyHandler()
        takeKey(tries: 20)
        startServer(tries: 20)

        if !UserDefaults.standard.bool(forKey: "started") {
            openWelcome()
        } else if bridge.devices.isEmpty || server.key == nil {
            openSettings()
        }
    }

    private func makeParts() {
        let folder = FileManager.default
            .urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("MagicBridge")
        bridge = Bridge(
            folder: folder,
            radio: MacRadio(),
            cabled: cabledDevices,
            tell: { [weak self] text in self?.notify(text) },
        )
        server = LinkServer(
            folder: folder,
            name: Host.current().localizedName ?? "Mac",
            allow: { [weak self] pc, code in self?.allow(pc, code) ?? false },
            handle: bridge.answer,
        )
        let system = Model.System(
            bluetoothDenied: { [.denied, .restricted].contains(CBManager.authorization) },
            startsAtLogin: { SMAppService.mainApp.status == .enabled },
            setStartAtLogin: { start in
                if start {
                    try SMAppService.mainApp.register()
                } else {
                    try SMAppService.mainApp.unregister()
                }
            },
        )

        model = Model(bridge, server, system)
    }

    // False when the user would rather quit than replace the old KeyBridge.
    private func replaceKeyBridge() -> Bool {
        let old = KeyBridge(home: FileManager.default.homeDirectoryForCurrentUser)
        if !old.installed { return true }

        let replace = ask(
            "MagicBridge replaces KeyBridge",
            "Your chosen devices are taken over and the old KeyBridge Helper is removed."
                + "\n\nMagicBridge doesn't need Remote Login. "
                + "If you only used it for KeyBridge, "
                + "you can switch it off in System Settings > General > Sharing.",
            "Continue",
            "Quit",
        )
        guard replace else { return false }

        old.replace(bridge) {
            let helpers = NSRunningApplication
                .runningApplications(withBundleIdentifier: "com.keybridge.helper")
            for helper in helpers where !helper.terminate() {
                helper.forceTerminate()
            }
        }

        return true
    }

    private func loadSwitchKey() {
        if let saved = UserDefaults.standard.string(forKey: "switchKey"),
           let key = Hotkey(saved: saved) {
            model.key = key
            model.keyName = UserDefaults.standard.string(forKey: "switchKeyName") ?? key.name()
        }

        bridge.keyName = model.keyName
    }

    private func connectModel() {
        model.setKey = { [weak self] key, name in self?.setKey(key, name) }
        model.bringHere = { [weak self] in self?.bringHere() }
        model.copyReport = { [weak self] in self?.report() }
        model.showLog = { [weak self] in self?.showLog() }
        model.pauseKey = { [weak self] pause in
            guard let self else { return }

            if pause {
                self.unregisterKey()
            } else {
                _ = self.registerKey(self.model.key)
            }
        }
    }

    func applicationShouldHandleReopen(
        _ application: NSApplication,
        hasVisibleWindows: Bool
    ) -> Bool {
        if welcome == nil {
            openSettings()
        } else {
            welcome?.makeKeyAndOrderFront(nil)
        }

        return false
    }

    // ---- menu ----
    private func buildMenu() {
        item.button?.image = Glyph.menuBar
        item.button?.imagePosition = .imageLeading
        let menu = NSMenu()
        menu.delegate = self
        menu.autoenablesItems = false
        state.isEnabled = false
        menu.addItem(state)
        menu.addItem(.separator())
        let entries: [(String, Selector?)] = [
            ("Move to PC  (\(model.keyName))", #selector(move)),
            ("Bring Here", #selector(bringHere)),
            ("", nil),
            ("Settings…", #selector(openSettings)),
            ("Check for Updates…", #selector(update)),
            ("Quit MagicBridge", #selector(quit)),
        ]
        for (title, action) in entries {
            if let action {
                let entry = NSMenuItem(title: title, action: action, keyEquivalent: "")
                entry.target = self
                menu.addItem(entry)
            } else {
                menu.addItem(.separator())
            }
        }

        item.menu = menu
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        let status = bridge.status
        state.title = status != "READY"
            ? status
            : bridge.pcOnline ? "Ready, PC connected" : "PC not connected"
    }

    @objc func move() { DispatchQueue.global().async { self.bridge.toPC() } }

    @objc func bringHere() { DispatchQueue.global().async { self.bridge.bringHere() } }

    @objc func showLog() {
        bridge.log("log opened")
        NSWorkspace.shared.open(bridge.logFile)
    }

    @objc func quit() { NSApp.terminate(nil) }

    @objc func report() {
        item.button?.title = "…"
        DispatchQueue.global().async {
            let text = self.bridge.report()
            DispatchQueue.main.async {
                self.item.button?.title = ""
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(text, forType: .string)
                self.notify(
                    "The diagnosis report of both computers is copied. Paste it with cmd+V.")
            }
        }
    }

    // Right after an update the old instance may still hold the key for a moment.
    private func takeKey(tries: Int) {
        // Settings is recording a new key, and takes the key itself when it is done
        if model.recording { return }
        if registerKey(model.key) { return }
        if tries > 0 {
            return DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                self.takeKey(tries: tries - 1)
            }
        }

        notify("\(model.keyName) is used by another app. "
            + "Choose another switch key in Settings.")
    }

    // After an update the old program may need a moment to let go of the port.
    private func startServer(tries: Int) {
        if server.start() { return }
        if tries > 0 {
            return DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                self.startServer(tries: tries - 1)
            }
        }

        alert(
            "MagicBridge can't reach the PC",
            "Another program uses network port \(LinkServer.defaultPort). "
                + "Quit it, then open MagicBridge again.",
        )
    }

    // ---- updates ----
    private var updating = false

    @objc func update() {
        if updating { return }
        updating = true
        DispatchQueue.global().async { [self] in
            defer { onMain { [self] in updating = false } }

            do {
                try installNewerVersion()
            } catch {
                onMain { [self] in
                    alert(
                        "The update didn't work",
                        "\(error.localizedDescription)\n\nYou can also download it from "
                            + "github.com/shluboto/MagicBridge/releases.",
                    )
                }
            }
        }
    }

    // Runs in the background: asks on the main thread, downloads and installs here.
    private func installNewerVersion() throws {
        let versionFile = try Release.download(Release.url + "version.txt")
        guard let text = String(data: versionFile, encoding: .utf8) else {
            throw Problem("the version file can't be read")
        }

        let release = try Release(text)
        guard release.newer(than: appVersion) else {
            return onMain { [self] in
                alert("You have the newest version", "MagicBridge \(appVersion)")
            }
        }

        let install = onMain { [self] in
            ask(
                "MagicBridge \(release.version) is available",
                "You have \(appVersion). "
                    + "MagicBridge restarts, and your settings stay. "
                    + "Update the PC as well.",
                "Install",
                "Not Now",
            )
        }

        guard install else { return }

        notify("Downloading version \(release.version)…")
        let app = Bundle.main.bundleURL
        let archive = try release.fetch("MagicBridge.aar", Release.download)
        try Update.install(archive, version: release.version, over: app)

        onMain { [self] in restart(app) }
    }

    private func restart(_ app: URL) {
        unregisterKey() // the new instance takes the key
        let configuration = NSWorkspace.OpenConfiguration()
        configuration.createsNewApplicationInstance = true

        NSWorkspace.shared.openApplication(at: app, configuration: configuration) { _, error in
            DispatchQueue.main.async { [self] in
                if error == nil {
                    NSApp.terminate(nil) // the new version runs: this old one goes
                } else {
                    _ = registerKey(model.key)
                    alert(
                        "The new version didn't start",
                        "Open MagicBridge from Applications. "
                            + "Until then this version keeps running.",
                    )
                }
            }
        }
    }

    // macOS asks a menu bar app whether to show its own messages, and shows nothing
    // without an answer.
    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler done: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        done([.banner, .list])
    }

    // ---- windows ----
    private func openWelcome() {
        let view = WelcomeView(model: model) { [weak self] start in
            UserDefaults.standard.set(true, forKey: "started")
            self?.model.login(start)
            self?.welcome?.close()
            self?.welcome = nil
            self?.openSettings()
        }

        let newWindow = NSWindow(contentViewController: NSHostingController(rootView: view))
        newWindow.title = "Welcome to MagicBridge"
        newWindow.styleMask = [.titled]
        newWindow.isReleasedWhenClosed = false
        newWindow.center()
        welcome = newWindow
        model.open()
        NSApp.activate(ignoringOtherApps: true)

        newWindow.makeKeyAndOrderFront(nil)
    }

    @objc func openSettings() {
        if window == nil {
            let settings = NSHostingController(rootView: SettingsView(model: model))
            let newWindow = NSWindow(contentViewController: settings)
            newWindow.title = "MagicBridge"
            newWindow.styleMask = [.titled, .closable]
            newWindow.isReleasedWhenClosed = false
            newWindow.delegate = self
            newWindow.center()
            window = newWindow
        }

        model.close()
        model.open()
        server.pairing = true
        NSApp.activate(ignoringOtherApps: true)

        window?.makeKeyAndOrderFront(nil)
    }

    func windowWillClose(_ notification: Notification) {
        server.pairing = false
        model.close()
    }

    private func allow(_ pc: String, _ code: String) -> Bool {
        onMain { [self] in
            ask(
                "Connect to “\(pc)”?",
                "The PC must show this code:\n\n\(code.prefix(3)) \(code.suffix(3))"
                    + "\n\nOnly click Allow if it is the same.",
                "Allow",
                "Don't Allow",
            )
        }
    }

    private func ask(_ title: String, _ text: String, _ yes: String, _ no: String) -> Bool {
        NSApp.activate(ignoringOtherApps: true)
        let question = NSAlert()
        question.messageText = title
        question.informativeText = text
        question.addButton(withTitle: yes)
        question.addButton(withTitle: no)

        return question.runModal() == .alertFirstButtonReturn
    }

    private func alert(_ title: String, _ text: String) {
        NSApp.activate(ignoringOtherApps: true)
        let message = NSAlert()
        message.messageText = title
        message.informativeText = text

        message.runModal()
    }

    private func notify(_ text: String) {
        let content = UNMutableNotificationContent()
        content.title = "MagicBridge"
        content.body = text
        let request = UNNotificationRequest(
            identifier: UUID().uuidString,
            content: content,
            trigger: nil,
        )

        UNUserNotificationCenter.current().add(request)
    }

    // ---- F16 anywhere ----
    private func installKeyHandler() {
        var spec = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard),
            eventKind: UInt32(kEventHotKeyPressed),
        )

        InstallEventHandler(
            GetApplicationEventTarget(),
            { _, _, _ in
                (NSApp.delegate as? AppDelegate)?.move()
                return noErr
            },
            1,
            &spec,
            nil,
            nil,
        )
    }

    private func registerKey(_ key: Hotkey) -> Bool {
        unregisterKey()
        // exclusive: a key another app holds is reported
        let status = RegisterEventHotKey(
            key.code,
            key.mods,
            EventHotKeyID(signature: OSType(0x4D425247), id: 1),
            GetApplicationEventTarget(),
            OptionBits(kEventHotKeyExclusive),
            &hotKey,
        )

        return status == noErr
    }

    private func unregisterKey() {
        if let registered = hotKey {
            UnregisterEventHotKey(registered)
            hotKey = nil
        }
    }

    // Returns why the key can't be used, or nil. The old key stays when the new one fails.
    private func setKey(_ key: Hotkey, _ name: String) -> String? {
        if let problem = key.problem { return problem }
        guard registerKey(key) else {
            _ = registerKey(model.key)
            return "\(name) is already used by another app."
        }

        UserDefaults.standard.set(key.saved, forKey: "switchKey")
        UserDefaults.standard.set(name, forKey: "switchKeyName")
        bridge.keyName = name
        buildMenu()

        return nil
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
