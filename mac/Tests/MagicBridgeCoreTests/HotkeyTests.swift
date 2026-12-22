// The switch key: names, saving, which keys are allowed, and recording one in Settings.
import Carbon
import Testing
@testable import MagicBridgeCore

let optionCommandK = Hotkey(code: 40, mods: UInt32(cmdKey | optionKey | 0x8000))

@MainActor
struct HotkeyTests {
    @Test func f16IsTheDefaultAndF13ToF19AreOffered() {
        let choices = Hotkey.choices.map { key in key.name() }.joined(separator: " ")

        #expect(Hotkey.f16.name() == "F16")
        #expect(choices == "F13 F14 F15 F16 F17 F18 F19")
    }

    @Test func keysAreNamedAsMacOSDoes() {
        #expect(optionCommandK.name(char: "k") == "⌥⌘K")
        #expect(optionCommandK.name() == "⌥⌘key 40")
        #expect(Hotkey(code: 49, mods: UInt32(controlKey | shiftKey)).name() == "⌃⇧Space")
        #expect(Hotkey(code: 122, mods: 0).name() == "F1")
    }

    @Test func aSavedKeyComesBack() {
        #expect(Hotkey(saved: optionCommandK.saved) == optionCommandK)
        #expect(Hotkey(saved: "x y") == nil)
        #expect(Hotkey(saved: "1") == nil)
    }

    @Test func fKeysAndCombinationsAreAllowed() {
        #expect(Hotkey.f16.problem == nil)
        #expect(optionCommandK.problem == nil)
        #expect(Hotkey(code: 8, mods: UInt32(cmdKey | shiftKey)).problem == nil)
    }

    @Test func aPlainKeyIsRefused() {
        #expect(Hotkey(code: 40, mods: 0).problem != nil)
        #expect(Hotkey(code: 96, mods: 0).problem != nil)
        #expect(Hotkey(code: 40, mods: UInt32(shiftKey)).problem != nil)
    }

    @Test func macOSKeepsItsOwnShortcuts() {
        #expect(Hotkey(code: 8, mods: UInt32(cmdKey)).problem?.contains("macOS") == true)
        #expect(Hotkey(code: 48, mods: UInt32(cmdKey)).problem != nil)
    }
}

// Choosing and recording the switch key in Settings.
@MainActor
struct SwitchKeySettingTests {
    // The names of the keys Settings registered, in order.
    final class Registered {
        var names: [String] = []
    }

    let model: Model
    let registered = Registered()

    init() {
        let (bridge, _, _) = make("keys")
        let system = Model.System(
            bluetoothDenied: { false },
            startsAtLogin: { false },
            setStartAtLogin: { _ in },
        )
        model = Model(bridge, testServer(bridge.folder), system)
        let registered = registered
        model.setKey = { newKey, name in
            if let problem = newKey.problem { return problem }
            registered.names.append(name)
            return nil
        }
    }

    @Test func aPlainKeyIsRefused() {
        model.choose(Hotkey(code: 40, mods: 0), "K")

        #expect(model.keyProblem != nil)
        #expect(model.key == .f16)
    }

    @Test func aCombinationIsTaken() {
        model.choose(optionCommandK, "⌥⌘K")

        #expect(model.keyProblem == nil)
        #expect(model.key == optionCommandK)
        #expect(model.keyName == "⌥⌘K")
        #expect(registered.names == ["⌥⌘K"])
    }

    @Test func closingSettingsStopsRecording() {
        var paused: [Bool] = []
        model.pauseKey = { pause in paused.append(pause) }

        model.record()
        #expect(model.recording)

        model.close()

        #expect(!model.recording)
        #expect(paused == [true, false])
    }

    @Test func escCancelsRecording() {
        model.choose(optionCommandK, "⌥⌘K")
        model.record()

        model.pressed(code: 53, flags: [], chars: "\u{1b}")

        #expect(!model.recording)
        #expect(model.key == optionCommandK)
    }

    @Test func aRecordedCombinationIsTaken() {
        model.record()

        model.pressed(code: 11, flags: [.control, .option, .shift], chars: "b")

        #expect(model.keyName == "⌃⌥⇧B")
        #expect(model.keyProblem == nil)
    }

    @Test func aRecordedPlainKeyIsRefused() {
        model.record()
        model.pressed(code: 11, flags: [.control, .option, .shift], chars: "b")
        model.record()

        model.pressed(code: 11, flags: [], chars: "b")

        #expect(model.keyProblem != nil)
        #expect(model.keyName == "⌃⌥⇧B")
    }

    @Test func commandWithF13IsTaken() {
        model.record()

        model.pressed(code: 105, flags: .command, chars: "")

        #expect(model.keyName == "⌘F13")
    }
}
