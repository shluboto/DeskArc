// Writes windows/App/OptionLayers.cs: what Option types on a Mac, read from the keyboard
// layouts macOS comes with, for the Windows key in the same place.
//   swift tools/option-layers.swift > windows/App/OptionLayers.cs
import Carbon

// The keys from the top row down, each row from left to right, as macOS counts them on an ISO
// keyboard. The first is the one left of 1; the one left of Z starts the last row.
let macRows = [
    [10, 18, 19, 20, 21, 23, 22, 26, 28, 25, 29, 27, 24],
    [12, 13, 14, 15, 17, 16, 32, 34, 31, 35, 33, 30],
    [0, 1, 2, 3, 5, 4, 38, 40, 37, 41, 39, 42],
    [50, 6, 7, 8, 9, 11, 45, 46, 43, 47, 44],
]

struct Source {
    let name: String
    let mac: String
    // Windows' virtual keys in the same places (kbdlayout.info). Letters and digits stand for
    // themselves, a number is a VK_OEM key, 0 is a key to leave alone.
    let keys: [[Any]]
    // With Option, instead of the Mac's character: what a Mac has on a key that types
    // something else on Windows, and Windows on AltGr, which is Option here.
    var kept: [UInt32: Character] = [:]
}

// Only layouts whose plain keys are the same on both systems belong here (nearly all of 48).
func key(_ character: Character) -> UInt32 { character.unicodeScalars.first!.value }

let digits: [Any] = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"]
let sources = [
    Source(name: "German", mac: "German", keys: [
        [0xDC] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Z", "U", "I", "O", "P", 0xBA, 0xBB],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Y", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    // On an ANSI keyboard ` is left of 1; macOS counts it as the key left of Z.
    Source(name: "US", mac: "US", keys: [
        [0] + digits + [0xBD, 0xBB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDB, 0xDD],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xBA, 0xDE, 0xDC],
        [0xC0, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBF],
    ]),
    // Windows types ` left of 1, a Mac left of Z: there it is 0xDF, not 0xDC.
    Source(name: "UK", mac: "British", keys: [
        [0] + digits + [0xBD, 0xBB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDB, 0xDD],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xBA, 0xC0, 0xDE],
        [0xDF, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBF],
    ]),
    Source(name: "SwissGerman", mac: "SwissGerman", keys: [
        [0xBF] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Z", "U", "I", "O", "P", 0xBA, 0xC0],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xDE, 0xDC, 0xDF],
        [0xE2, "Y", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "French", mac: "French", keys: [
        [0xDE] + digits + [0xDB, 0xBB],
        ["A", "Z", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["Q", "S", "D", "F", "G", "H", "J", "K", "L", "M", 0xC0, 0xDC],
        [0xE2, "W", "X", "C", "V", "B", "N", 0xBC, 0xBE, 0xBF, 0xDF],
    ], kept: [0xDE: "`"]),
    Source(name: "Spanish", mac: "Spanish-ISO", keys: [
        [0xDC] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xBA, 0xBB],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "LatinAmerican", mac: "LatinAmerican", keys: [
        [0xDC] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xBA, 0xBB],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "Italian", mac: "Italian-Pro", keys: [
        [0xDC] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xBA, 0xBB],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "SwissFrench", mac: "SwissFrench", keys: [
        [0xBF] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Z", "U", "I", "O", "P", 0xBA, 0xC0],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xDE, 0xDC, 0xDF],
        [0xE2, "Y", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "Belgian", mac: "Belgian", keys: [
        [0xDE] + digits + [0xDB, 0xBD],
        ["A", "Z", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["Q", "S", "D", "F", "G", "H", "J", "K", "L", "M", 0xC0, 0xDC],
        [0xE2, "W", "X", "C", "V", "B", "N", 0xBC, 0xBE, 0xBF, 0xBB],
    ], kept: [0xDE: "`"]),
    Source(name: "Portuguese", mac: "Portuguese", keys: [
        [0xDC] + digits + [0xDB, 0xDD],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xBB, 0xBA],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ]),
    Source(name: "Brazilian", mac: "Brazilian-ABNT2", keys: [
        [0xC0] + digits + [0xBD, 0xBB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDB, 0xDD],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xBA, 0xDE, 0xDC],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBF],
    ]),
    Source(name: "Danish", mac: "Danish", keys: [
        [0xDC] + digits + [0xBB, 0xDB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ], kept: [key("E"): "€"]),
    Source(name: "Norwegian", mac: "Norwegian", keys: [
        [0xDC] + digits + [0xBB, 0xDB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ], kept: [key("2"): "@", key("4"): "$", 0xDB: "´"]),
    Source(name: "Swedish", mac: "Swedish-Pro", keys: [
        [0xDC] + digits + [0xBB, 0xDB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ], kept: [key("E"): "€"]),
    Source(name: "Finnish", mac: "Finnish", keys: [
        [0xDC] + digits + [0xBB, 0xDB],
        ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", 0xDD, 0xBA],
        ["A", "S", "D", "F", "G", "H", "J", "K", "L", 0xC0, 0xDE, 0xBF],
        [0xE2, "Z", "X", "C", "V", "B", "N", "M", 0xBC, 0xBE, 0xBD],
    ], kept: [key("E"): "€"]),
]

// An accent that waits for the next letter is written as Unicode's combining accent.
let combining: [Character: UInt32] = [
    "`": 0x300, "´": 0x301, "^": 0x302, "ˆ": 0x302, "~": 0x303, "˜": 0x303, "¨": 0x308,
]

func layoutData(_ name: String) -> Data {
    let filter = [kTISPropertyInputSourceID: "com.apple.keylayout.\(name)"] as CFDictionary
    let found = TISCreateInputSourceList(filter, true).takeRetainedValue() as! [TISInputSource]
    let data = TISGetInputSourceProperty(found[0], kTISPropertyUnicodeKeyLayoutData)!

    return Unmanaged<CFData>.fromOpaque(data).takeUnretainedValue() as Data
}

// The accent a key starts, on its own; nil when it starts none.
func aloneAccent(_ layout: Data, _ code: Int, _ modifiers: UInt32) -> String? {
    var dead: UInt32 = 0
    _ = press(layout, code, modifiers, &dead)

    return dead == 0 ? nil : press(layout, 49, 0, &dead) // space
}

func press(_ layout: Data, _ code: Int, _ modifiers: UInt32, _ dead: inout UInt32) -> String {
    layout.withUnsafeBytes { bytes in
        let table = bytes.bindMemory(to: UCKeyboardLayout.self).baseAddress!
        let isoKeyboard: UInt32 = 41
        var length = 0
        var text = [UniChar](repeating: 0, count: 4)
        UCKeyTranslate(
            table, UInt16(code), UInt16(kUCKeyActionDown), modifiers, isoKeyboard, 0,
            &dead, text.count, &length, &text,
        )

        return String(utf16CodeUnits: text, count: length)
    }
}

// What the key types with Option, or Shift and Option; 0 when it is nothing Windows can show.
func typed(_ layout: Data, _ code: Int, shift: Bool) -> UInt32 {
    let modifiers: UInt32 = shift ? 10 : 8
    if let accent = aloneAccent(layout, code, modifiers) {
        return combining[Character(accent)]!
    }

    var dead: UInt32 = 0
    let characters = Array(press(layout, code, modifiers, &dead).utf16)
    guard characters.count == 1, let character = characters.first else { return 0 }

    let isApplesOwn = (0xE000...0xF8FF).contains(character)

    return character > 32 && !isApplesOwn ? UInt32(character) : 0
}

func keptCharacter(_ character: Character) -> UInt32 {
    combining[character] ?? key(character)
}

func quoted(_ values: [UInt32]) -> String {
    let escaped = values.map { value in
        value > 32 && value < 127 && value != 34 && value != 92
            ? String(UnicodeScalar(value)!)
            : String(format: "\\u%04X", value)
    }

    return "\"" + escaped.joined() + "\""
}

func windowsKey(_ key: Any) -> UInt32 {
    (key as? String).map { $0.unicodeScalars.first!.value } ?? UInt32(key as! Int)
}

// Some Macs show a raised ˆ and ˜ for an accent on its own, others the usual ^ and ~.
func hasRaisedSigns(_ layout: Data) -> Bool {
    macRows.joined().contains { code in
        [UInt32(8), 10].contains { modifiers in
            ["ˆ", "˜"].contains(aloneAccent(layout, code, modifiers))
        }
    }
}

print("""
// What Option types on a Mac, for the Windows key in the same place. Written by
// tools/option-layers.swift from macOS' own keyboard layouts: don't edit it by hand. Each line
// is a row of keys. 0 is a key that types nothing here, such as the Apple logo; a combining
// accent (\\u03xx) waits for the next letter.
using System.Collections.Generic;

namespace MagicBridge
{
    static class OptionLayers
    {
        public static readonly Dictionary<Layout, OptionLayer> All =
            new Dictionary<Layout, OptionLayer>
        {
""")

for source in sources {
    let layout = layoutData(source.mac)
    let tables = [
        source.keys.map { row in row.map(windowsKey) },
        zip(source.keys, macRows).map { keys, codes in
            zip(keys, codes).map { key, code in
                source.kept[windowsKey(key)].map(keptCharacter)
                    ?? typed(layout, code, shift: false)
            }
        },
        macRows.map { row in row.map { typed(layout, $0, shift: true) } },
    ]
    let texts = tables.map { rows in
        "            " + rows.map(quoted).joined(separator: "\n            + ")
    }

    print("            { Layout.\(source.name), new OptionLayer(")
    print(texts.joined(separator: ",\n") + ",")
    print("                \(hasRaisedSigns(layout))) },")
}

print("        };\n    }\n}")
