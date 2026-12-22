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
    private var bridge: Bridge!, server: LinkServer!, model: Model!
    private var window: NSWindow?, welcome: NSWindow?, hotKey: EventHotKeyRef?

    func applicationDidFinishLaunching(_ n: Notification) {
        let path = Bundle.main.bundlePath
        if path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/") {
            alert(
                "Move MagicBridge to Applications first",
                "Drag MagicBridge onto the Applications folder in this window, "
                    + "then open it from there.")
            return NSApp.terminate(nil)
        }
        let dir = FileManager.default
            .urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("MagicBridge")
        bridge = Bridge(
            dir: dir,
            radio: MacRadio(),
            cabled: cabledDevices,
            tell: { [weak self] t in self?.notify(t) })
        server = LinkServer(
            dir: dir,
            name: Host.current().localizedName ?? "Mac",
            allow: { [weak self] pc, code in self?.allow(pc, code) ?? false },
            handle: bridge.answer)
        model = Model(bridge, server, Model.System(
            bluetoothDenied: { [.denied, .restricted].contains(CBManager.authorization) },
            startsAtLogin: { SMAppService.mainApp.status == .enabled },
            setStartAtLogin: { on in
                if on {
                    try SMAppService.mainApp.register()
                } else {
                    try SMAppService.mainApp.unregister()
                }
            }))
        let old = KeyBridge(home: FileManager.default.homeDirectoryForCurrentUser)
        if old.installed {
            guard ask(
                "MagicBridge replaces KeyBridge",
                "Your chosen devices are taken over and the old KeyBridge Helper is removed."
                    + "\n\nMagicBridge doesn't need Remote Login. "
                    + "If you only used it for KeyBridge, "
                    + "you can switch it off in System Settings > General > Sharing.",
                "Continue",
                "Quit")
            else { return NSApp.terminate(nil) }
            old.replace(bridge) {
                NSRunningApplication
                    .runningApplications(withBundleIdentifier: "com.keybridge.helper")
                    .forEach { if !$0.terminate() { $0.forceTerminate() } }
            }
        }
        _ = bridge.radio.ready // macOS asks for Bluetooth access here
        UNUserNotificationCenter.current().delegate = self
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { _, _ in }
        if let saved = UserDefaults.standard.string(forKey: "switchKey"),
           let k = Hotkey(saved: saved) {
            model.key = k
            model.keyName = UserDefaults.standard.string(forKey: "switchKeyName") ?? k.name()
        }
        bridge.keyName = model.keyName
        model.setKey = { [weak self] k, name in self?.setKey(k, name) }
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

    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool {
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
        let m = NSMenu()
        m.delegate = self
        m.autoenablesItems = false
        state.isEnabled = false
        m.addItem(state)
        m.addItem(.separator())
        let entries: [(String, Selector?)] = [
            ("Move to PC  (\(model.keyName))", #selector(move)),
            ("Bring Here", #selector(bringHere)),
            ("", nil),
            ("Settings…", #selector(openSettings)),
            ("Check for Updates…", #selector(update)),
            ("Quit MagicBridge", #selector(quit)),
        ]
        for (t, a) in entries {
            if let a {
                let i = NSMenuItem(title: t, action: a, keyEquivalent: "")
                i.target = self
                m.addItem(i)
            } else {
                m.addItem(.separator())
            }
        }
        item.menu = m
    }

    func menuNeedsUpdate(_ m: NSMenu) {
        let s = bridge.status
        state.title = s != "READY"
            ? s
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
            let t = self.bridge.report()
            DispatchQueue.main.async {
                self.item.button?.title = ""
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(t, forType: .string)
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
                + "Quit it, then open MagicBridge again.")
    }

    // ---- updates ----
    private var updating = false

    @objc func update() {
        if updating { return }
        updating = true
        DispatchQueue.global().async { [self] in
            defer { onMain { [self] in updating = false } }
            do {
                guard let text = String(
                    data: try Release.download(Release.url + "version.txt"), encoding: .utf8)
                else { throw Problem("the version file can't be read") }
                let r = try Release(text)
                guard r.newer(than: appVersion) else {
                    return onMain { [self] in
                        alert("You have the newest version", "MagicBridge \(appVersion)")
                    }
                }
                guard onMain({ [self] in
                    ask(
                        "MagicBridge \(r.version) is available",
                        "You have \(appVersion). "
                            + "MagicBridge restarts, and your settings stay. "
                            + "Update the PC as well.",
                        "Install",
                        "Not Now")
                }) else { return }
                notify("Downloading version \(r.version)…")
                let app = Bundle.main.bundleURL
                try Update.install(
                    try r.fetch("MagicBridge.aar", Release.download),
                    version: r.version,
                    over: app)
                onMain { [self] in
                    unregisterKey() // the new instance takes the key
                    let c = NSWorkspace.OpenConfiguration()
                    c.createsNewApplicationInstance = true
                    NSWorkspace.shared.openApplication(at: app, configuration: c) { _, error in
                        DispatchQueue.main.async { [self] in
                            if error == nil {
                                NSApp.terminate(nil) // the new version runs: this old one goes
                            } else {
                                _ = registerKey(model.key)
                                alert(
                                    "The new version didn't start",
                                    "Open MagicBridge from Applications. "
                                        + "Until then this version keeps running.")
                            }
                        }
                    }
                }
            } catch {
                onMain { [self] in
                    alert(
                        "The update didn't work",
                        "\(error.localizedDescription)\n\nYou can also download it from "
                            + "github.com/shluboto/MagicBridge/releases.")
                }
            }
        }
    }

    // macOS asks a menu bar app whether to show its own messages, and shows nothing
    // without an answer.
    func userNotificationCenter(
        _ c: UNUserNotificationCenter,
        willPresent n: UNNotification,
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
        let w = NSWindow(contentViewController: NSHostingController(rootView: view))
        w.title = "Welcome to MagicBridge"
        w.styleMask = [.titled]
        w.isReleasedWhenClosed = false
        w.center()
        welcome = w
        model.open()
        NSApp.activate(ignoringOtherApps: true)
        w.makeKeyAndOrderFront(nil)
    }

    @objc func openSettings() {
        if window == nil {
            let settings = NSHostingController(rootView: SettingsView(model: model))
            let w = NSWindow(contentViewController: settings)
            w.title = "MagicBridge"
            w.styleMask = [.titled, .closable]
            w.isReleasedWhenClosed = false
            w.delegate = self
            w.center()
            window = w
        }
        model.close()
        model.open()
        server.pairing = true
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func windowWillClose(_ n: Notification) {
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
                "Don't Allow")
        }
    }

    private func ask(_ title: String, _ text: String, _ yes: String, _ no: String) -> Bool {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        a.addButton(withTitle: yes)
        a.addButton(withTitle: no)
        return a.runModal() == .alertFirstButtonReturn
    }

    private func alert(_ title: String, _ text: String) {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        a.runModal()
    }

    private func notify(_ t: String) {
        let c = UNMutableNotificationContent()
        c.title = "MagicBridge"
        c.body = t
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: UUID().uuidString, content: c, trigger: nil))
    }

    // ---- F16 anywhere ----
    private func installKeyHandler() {
        var spec = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(
            GetApplicationEventTarget(),
            { _, _, _ in
                (NSApp.delegate as? AppDelegate)?.move()
                return noErr
            },
            1,
            &spec,
            nil,
            nil)
    }

    private func registerKey(_ k: Hotkey) -> Bool {
        unregisterKey()
        // exclusive: a key another app holds is reported
        return RegisterEventHotKey(
            k.code,
            k.mods,
            EventHotKeyID(signature: OSType(0x4D425247), id: 1),
            GetApplicationEventTarget(),
            OptionBits(kEventHotKeyExclusive),
            &hotKey) == noErr
    }

    private func unregisterKey() {
        if let h = hotKey {
            UnregisterEventHotKey(h)
            hotKey = nil
        }
    }

    // Returns why the key can't be used, or nil. The old key stays when the new one fails.
    private func setKey(_ k: Hotkey, _ name: String) -> String? {
        if let p = k.problem { return p }
        guard registerKey(k) else {
            _ = registerKey(model.key)
            return "\(name) is already used by another app."
        }
        UserDefaults.standard.set(k.saved, forKey: "switchKey")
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
