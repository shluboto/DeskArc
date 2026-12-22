// MagicBridge for Mac - the keys that work in its windows. A menu bar app shows no menus of
// its own, but macOS takes a window's shortcuts from them.
import AppKit

func windowKeys() -> NSMenu {
    let window = NSMenu(title: "Window")
    window.addItem(
        withTitle: "Close",
        action: #selector(NSWindow.performClose(_:)),
        keyEquivalent: "w",
    )
    let entry = NSMenuItem()
    entry.submenu = window
    let menu = NSMenu()
    menu.addItem(entry)

    return menu
}
