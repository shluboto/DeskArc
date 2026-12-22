// MagicBridge for Mac - the switch key: which key or combination moves keyboard and mouse.
import Carbon

struct Hotkey: Equatable {
    // Carbon's key code and modifiers
    let code: UInt32
    let mods: UInt32
    static let f16 = Hotkey(code: UInt32(kVK_F16), mods: 0)
    // what the dropdown offers; "Press a Combination…" records anything else
    static let choices = [kVK_F13, kVK_F14, kVK_F15, kVK_F16, kVK_F17, kVK_F18, kVK_F19]
        .map { code in Hotkey(code: UInt32(code), mods: 0) }

    private static let fKeys: [Int: Int] = [
        kVK_F1: 1, kVK_F2: 2, kVK_F3: 3, kVK_F4: 4, kVK_F5: 5,
        kVK_F6: 6, kVK_F7: 7, kVK_F8: 8, kVK_F9: 9, kVK_F10: 10,
        kVK_F11: 11, kVK_F12: 12, kVK_F13: 13, kVK_F14: 14, kVK_F15: 15,
        kVK_F16: 16, kVK_F17: 17, kVK_F18: 18, kVK_F19: 19, kVK_F20: 20,
    ]

    private static let named: [Int: String] = [
        kVK_Space: "Space", kVK_Return: "↩", kVK_Tab: "⇥", kVK_Delete: "⌫",
        kVK_ForwardDelete: "⌦", kVK_Escape: "⎋", kVK_LeftArrow: "←", kVK_RightArrow: "→",
        kVK_UpArrow: "↑", kVK_DownArrow: "↓", kVK_Home: "↖", kVK_End: "↘",
    ]

    private var isF13Up: Bool { (Hotkey.fKeys[Int(code)] ?? 0) >= 13 }

    // char: the character the key types, for letters and digits (the Mac's layout decides it)
    func name(char: String = "") -> String {
        var symbols = ""
        if mods & UInt32(controlKey) != 0 { symbols += "⌃" }
        if mods & UInt32(optionKey) != 0 { symbols += "⌥" }
        if mods & UInt32(shiftKey) != 0 { symbols += "⇧" }
        if mods & UInt32(cmdKey) != 0 { symbols += "⌘" }
        if let number = Hotkey.fKeys[Int(code)] { return symbols + "F\(number)" }

        let typed = char.isEmpty ? "key \(code)" : char.uppercased()

        return symbols + (Hotkey.named[Int(code)] ?? typed)
    }

    // Why this key can't be the switch key, or nil when it can.
    var problem: String? {
        if isF13Up { return nil }
        if mods & UInt32(cmdKey | controlKey | optionKey) == 0 {
            return "Use F13–F19, or hold ⌘, ⌃ or ⌥ with the key, "
                + "so it doesn't get in the way of typing."
        }

        let taken = [
            kVK_ANSI_C, kVK_ANSI_V, kVK_ANSI_X, kVK_ANSI_Z, kVK_ANSI_A,
            kVK_ANSI_S, kVK_ANSI_Q, kVK_ANSI_W, kVK_Tab, kVK_Space,
        ]
        if mods == UInt32(cmdKey), taken.contains(Int(code)) {
            return "\(name()) is already used by macOS."
        }

        return nil
    }

    // Saved as "code mods"; the name is saved on its own.
    var saved: String { "\(code) \(mods)" }

    init(code: UInt32, mods: UInt32) {
        self.code = code
        self.mods = mods & UInt32(cmdKey | shiftKey | optionKey | controlKey)
    }

    init?(saved: String) {
        let numbers = saved.split(separator: " ").compactMap { part in UInt32(part) }
        guard numbers.count == 2 else { return nil }

        self.init(code: numbers[0], mods: numbers[1])
    }
}
