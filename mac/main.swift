// MagicBridge for Mac - the MB menu in the menu bar, the F16 key and the windows.
import AppKit
import Carbon
import SwiftUI
import UserNotifications

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate, NSWindowDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    private let state = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private var bridge: Bridge!, server: LinkServer!, model: Model!, window: NSWindow?, welcome: NSWindow?, hotKey: EventHotKeyRef?

    func applicationDidFinishLaunching(_ n: Notification) {
        let path = Bundle.main.bundlePath
        if path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/") {
            alert("Move MagicBridge to Applications first", "Drag MagicBridge onto the Applications folder in this window, then open it from there.")
            return NSApp.terminate(nil)
        }
        let dir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("MagicBridge")
        bridge = Bridge(dir: dir, radio: MacRadio(), cabled: cabledDevices, tell: { [weak self] t in self?.notify(t) })
        server = LinkServer(dir: dir, name: Host.current().localizedName ?? "Mac", allow: { [weak self] pc, code in self?.allow(pc, code) ?? false }, handle: bridge.answer)
        model = Model(bridge, server)
        if KeyBridge.installed {
            guard ask("MagicBridge replaces KeyBridge", "Your chosen devices are taken over and the old KeyBridge Helper is removed.\n\nMagicBridge doesn't need Remote Login. If you only used it for KeyBridge, you can switch it off in System Settings > General > Sharing.", "Continue", "Quit") else { return NSApp.terminate(nil) }
            KeyBridge.replace(bridge)
        }
        _ = bridge.radio.ready // macOS asks for Bluetooth access here
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert]) { _, _ in }
        buildMenu(); registerF16()
        if !server.start() { alert("MagicBridge can't reach the PC", "Another program uses network port \(LinkServer.defaultPort). Quit it, then open MagicBridge again.") }
        if !UserDefaults.standard.bool(forKey: "started") { openWelcome() }
        else if bridge.devices.isEmpty || server.key == nil { openSettings() }
    }

    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool { if welcome == nil { openSettings() } else { welcome?.makeKeyAndOrderFront(nil) }; return false }

    // ---- menu ----
    private func buildMenu() {
        item.button?.title = "MB"
        let m = NSMenu(); m.delegate = self; m.autoenablesItems = false; state.isEnabled = false
        m.addItem(state); m.addItem(.separator())
        for (t, a) in [("Move Keyboard and Mouse to the PC  (F16)", #selector(move)), ("", nil), ("Settings…", #selector(openSettings)), ("Copy Diagnosis Report", #selector(report)),
                       ("Show Log", #selector(showLog)), ("", nil), ("Quit MagicBridge", #selector(quit))] as [(String, Selector?)] {
            if let a { let i = NSMenuItem(title: t, action: a, keyEquivalent: ""); i.target = self; m.addItem(i) } else { m.addItem(.separator()) }
        }
        item.menu = m
    }
    func menuNeedsUpdate(_ m: NSMenu) {
        let s = bridge.status
        state.title = s != "READY" ? s : bridge.pcOnline ? "Ready, PC connected" : "PC not connected"
    }

    @objc func move() { DispatchQueue.global().async { self.bridge.toPC() } }
    @objc func showLog() { bridge.log("log opened"); NSWorkspace.shared.open(bridge.logFile) }
    @objc func quit() { NSApp.terminate(nil) }
    @objc func report() {
        item.button?.title = "MB…"
        DispatchQueue.global().async {
            let t = self.bridge.report()
            DispatchQueue.main.async {
                self.item.button?.title = "MB"
                NSPasteboard.general.clearContents(); NSPasteboard.general.setString(t, forType: .string)
                self.notify("The diagnosis report of both computers is copied. Paste it with cmd+V.")
            }
        }
    }

    // ---- windows ----
    private func openWelcome() {
        let view = WelcomeView(model: model) { [weak self] start in
            UserDefaults.standard.set(true, forKey: "started")
            self?.model.login(start)
            self?.welcome?.close(); self?.welcome = nil
            self?.openSettings()
        }
        let w = NSWindow(contentViewController: NSHostingController(rootView: view))
        w.title = "Welcome to MagicBridge"; w.styleMask = [.titled]; w.isReleasedWhenClosed = false; w.center(); welcome = w
        model.open()
        NSApp.activate(ignoringOtherApps: true); w.makeKeyAndOrderFront(nil)
    }

    @objc func openSettings() {
        if window == nil {
            let w = NSWindow(contentViewController: NSHostingController(rootView: SettingsView(model: model)))
            w.title = "MagicBridge"; w.styleMask = [.titled, .closable]; w.isReleasedWhenClosed = false; w.delegate = self; w.center(); window = w
        }
        model.close(); model.open(); server.pairing = true
        NSApp.activate(ignoringOtherApps: true); window?.makeKeyAndOrderFront(nil)
    }
    func windowWillClose(_ n: Notification) { server.pairing = false; model.close() }

    private func allow(_ pc: String, _ code: String) -> Bool {
        onMain { ask("Connect to “\(pc)”?", "The PC must show this code:\n\n\(code.prefix(3)) \(code.suffix(3))\n\nOnly click Allow if it is the same.", "Allow", "Don't Allow") }
    }
    private func ask(_ title: String, _ text: String, _ yes: String, _ no: String) -> Bool {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert(); a.messageText = title; a.informativeText = text; a.addButton(withTitle: yes); a.addButton(withTitle: no)
        return a.runModal() == .alertFirstButtonReturn
    }
    private func alert(_ title: String, _ text: String) {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert(); a.messageText = title; a.informativeText = text; a.runModal()
    }
    private func notify(_ t: String) {
        let c = UNMutableNotificationContent(); c.title = "MagicBridge"; c.body = t
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: UUID().uuidString, content: c, trigger: nil))
    }

    // ---- F16 anywhere ----
    private func registerF16() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in (NSApp.delegate as? AppDelegate)?.move(); return noErr }, 1, &spec, nil, nil)
        RegisterEventHotKey(UInt32(kVK_F16), 0, EventHotKeyID(signature: OSType(0x4D425247), id: 1), GetApplicationEventTarget(), 0, &hotKey)
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
