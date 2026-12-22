// MagicBridge - remapping logic. No Windows calls in here, so it can be tested anywhere.
using System;
using System.Collections.Generic;

namespace MagicBridge
{
    public static class VK
    {
        public const int Back = 0x08, Tab = 0x09, Enter = 0x0D, Caps = 0x14, Space = 0x20,
            PgUp = 0x21, PgDn = 0x22, End = 0x23, Home = 0x24,
            Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
            PrtSc = 0x2C, Ins = 0x2D, Del = 0x2E, LWin = 0x5B, RWin = 0x5C,
            F1 = 0x70, F3 = 0x72, F4 = 0x73, F11 = 0x7A, F12 = 0x7B,
            LShift = 0xA0, RShift = 0xA1, LCtrl = 0xA2, RCtrl = 0xA3, LAlt = 0xA4, RAlt = 0xA5,
            Mute = 0xAD, VolDown = 0xAE, VolUp = 0xAF, Next = 0xB0, Prev = 0xB1, Play = 0xB3,
            Minus = 0xBD, Period = 0xBE, Oem1 = 0xBA, OemPlus = 0xBB, Comma = 0xBC,
            Oem2 = 0xBF, Oem3 = 0xC0, Oem7 = 0xDE, Oem5 = 0xDC, Oem102 = 0xE2,
            // Oem4/Oem6: [ and ] on a US layout
            Oem4 = 0xDB, Oem6 = 0xDD,
            // unassigned key: stops a lone Alt/Win from opening a menu
            Mask = 0xE8, NumLock = 0x90, Esc = 0x1B, Clear = 0x0C, NecEqual = 0x92;
    }

    public enum CmdMode { Ctrl, Windows }

    public enum FnKey { None, RightCommand, CapsLock }

    // the Windows keyboard layouts whose Mac Option characters MagicBridge types
    public enum Layout { Other, German, US, UK, SwissGerman, French }

    public enum OutKind { Key, Char, Action }

    public enum AppAction { None, BrightnessDown, BrightnessUp, Lock, Minimize, HideOthers }

    // the window in front: Explorer or the desktop, a web browser, anything else
    public enum Place { Other, Files, Browser }

    // The field names are the keys of settings.ini (Config): renaming one loses its value.
    public class Settings
    {
        public bool Enabled = true;
        public bool OnlyWithAppleKeyboard = true;
        public CmdMode Cmd = CmdMode.Ctrl;
        public FnKey Fn = FnKey.RightCommand;
        public bool MediaFirst = true;       // top row = media keys, Fn key gives F1-F12
        // in full-screen apps (games) F1-F12 stay normal F-keys
        public bool GameFKeys = true;
        public bool TextNavigation = true;   // Cmd/Option + arrows as on a Mac
        // Option types the Mac's characters (German Option+L = @, US Option+E then E = é ...)
        public bool MacOptionChars = true;
        public bool SwapCaretAngle = false;  // swaps the ^ and < keys
        // the control key works as the Windows key (Cmd already does Ctrl's job)
        public bool ControlIsWin = true;
        // F1/F2 always darken the picture instead of asking the monitor
        public bool DimPicture = false;
        // keypad always types numbers, "clear" = Esc, "=" types =
        public bool MacNumpad = true;
        public bool RightDragScroll = true;  // hold the right mouse button and move = scroll
        public bool ReverseScroll = false;
        // Finder and app shortcuts from Apple's list (redo, find next, hide, ...)
        public bool MacShortcuts = true;
        public string SwitchKey = "F16";     // see Hotkey
    }

    public struct Out
    {
        public OutKind Kind;
        public int Vk;
        public bool Down;
        public char Character;
        public AppAction Action;
    }

    public class Engine
    {
        const int FakeCtrlScan = 0x21D; // Windows adds this LCtrl before AltGr

        public Settings Settings;
        public Layout Layout;
        public bool Extended;
        // set by the caller: a full-screen app (usually a game) is in front
        public bool FullScreen;
        public bool CapsLock;   // set by the caller: Caps Lock is on
        // asked only when a shortcut depends on the window in front
        public Func<Place> Where = delegate { return Place.Other; };

        // modifiers Windows believes are down
        readonly HashSet<int> windowsHeld = new HashSet<int>();
        readonly HashSet<int> cmdHeld = new HashSet<int>();
        readonly HashSet<int> optionHeld = new HashSet<int>();
        readonly HashSet<int> passed = new HashSet<int>();
        readonly HashSet<int> swallowed = new HashSet<int>();
        readonly Dictionary<int, int> remapped = new Dictionary<int, int>();
        bool fnHeld;
        bool altTab;
        bool physicalLCtrl;
        bool physicalLAlt;
        bool fakeCtrlSwallowed;
        bool ctrlIsWinHeld;
        bool ctrlTab; // Windows sees Ctrl instead of its own key until control is up
        List<Out> output;
        int scan; // of the key being handled
        char pendingAccent; // waits for the next key (US and UK: Option+E, I, N, U, `)

        public bool FnHeld { get { return fnHeld; } }

        public Engine(Settings settings) { Settings = settings; }

        // Returns true if the original key event must be blocked; "output" is what to
        // send instead.
        public bool Process(int vk, int scan, bool down, List<Out> output)
        {
            this.output = output;
            this.scan = scan;
            if (IsFnEvent(vk, down))
            {
                FnEvent(vk, down);

                return true;
            }

            if (Settings.MacNumpad && MacNumpadKey(vk, scan, down)) return true;

            switch (vk)
            {
                case VK.LWin:
                case VK.RWin:
                    return Cmd(vk, down);
                case VK.LCtrl:
                    return LCtrl(scan, down);
                case VK.LAlt:
                case VK.RAlt:
                    return Option(vk, down);
                case VK.LShift:
                case VK.RShift:
                case VK.RCtrl:
                    Track(vk, down);
                    return false;
            }

            return down ? KeyDown(vk) : KeyUp(vk);
        }

        // Releases everything we may be holding down.
        public void Reset(List<Out> output)
        {
            this.output = output;
            foreach (int modifier in new List<int>(windowsHeld)) Key(modifier, false);
            foreach (int target in remapped.Values) Key(target, false);
            windowsHeld.Clear();
            cmdHeld.Clear();
            optionHeld.Clear();
            passed.Clear();
            swallowed.Clear();
            remapped.Clear();
            fnHeld = false;
            altTab = false;
            physicalLCtrl = false;
            physicalLAlt = false;
            fakeCtrlSwallowed = false;
            ctrlIsWinHeld = false;
            ctrlTab = false;
            pendingAccent = '\0';
        }

        // ---- Fn and the keypad ----

        bool IsFnEvent(int vk, bool down)
        {
            return IsFn(vk)
                || (!down && fnHeld && swallowed.Contains(vk) && IsFnCandidate(vk));
        }

        void FnEvent(int vk, bool down)
        {
            fnHeld = down;
            if (down) swallowed.Add(vk);
            else swallowed.Remove(vk);
        }

        // The keypad as on a Mac. True when the key is one of its keys and was handled.
        bool MacNumpadKey(int vk, int scan, bool down)
        {
            // the "clear" key
            if (vk == VK.NumLock)
            {
                if (down) Tap(VK.Esc);
                return true;
            }

            int digit = Extended ? 0 : NumpadDigit(scan);
            if (digit != 0 && vk != digit)
            {
                NumpadDigitKey(vk, digit, down);
                return true;
            }

            bool isEqual = vk == VK.NecEqual
                || vk == VK.Clear && scan == 0x59
                || vk == 0 && scan == 0x59;
            if (!isEqual) return false;

            if (down) TypeCharacter('=');

            return true;
        }

        // A keypad key that arrived as an arrow, Home, ...: types its digit instead.
        void NumpadDigitKey(int vk, int digit, bool down)
        {
            if (down)
            {
                if (!remapped.ContainsKey(vk))
                {
                    remapped[vk] = digit;
                    swallowed.Add(vk);
                }

                Key(remapped[vk], true);
                return;
            }

            int target;
            if (remapped.TryGetValue(vk, out target))
            {
                Key(target, false);
                remapped.Remove(vk);
            }

            swallowed.Remove(vk);
        }

        // ---- modifiers ----

        // Keypad keys arrive as arrows/Home/... when Num Lock is off; their scan codes
        // still say which digit.
        static int NumpadDigit(int scan)
        {
            switch (scan)
            {
                case 0x47: return 0x67;
                case 0x48: return 0x68;
                case 0x49: return 0x69;
                case 0x4B: return 0x64;
                case 0x4C: return 0x65;
                case 0x4D: return 0x66;
                case 0x4F: return 0x61;
                case 0x50: return 0x62;
                case 0x51: return 0x63;
                case 0x52: return 0x60;
                case 0x53: return 0x6E;
                default: return 0;
            }
        }

        static bool IsFnCandidate(int vk) { return vk == VK.RWin || vk == VK.Caps; }

        bool IsFn(int vk)
        {
            return (Settings.Fn == FnKey.RightCommand && vk == VK.RWin)
                || (Settings.Fn == FnKey.CapsLock && vk == VK.Caps);
        }

        bool Cmd(int vk, bool down)
        {
            if (down)
            {
                if (Settings.Cmd != CmdMode.Ctrl)
                {
                    Track(vk, true);
                    return false;
                }

                bool pressCtrl = cmdHeld.Add(vk) && !altTab && !windowsHeld.Contains(VK.LCtrl);
                if (pressCtrl) Mod(VK.LCtrl, true);

                return true;
            }

            if (!cmdHeld.Remove(vk))
            {
                Track(vk, false);
                return false;
            }

            if (cmdHeld.Count > 0) return true;

            if (altTab)
            {
                altTab = false;
                if (!physicalLAlt && optionHeld.Count == 0) Mod(VK.LAlt, false);
                if (physicalLCtrl) Mod(VK.LCtrl, true);
            }
            else if (!physicalLCtrl)
            {
                Mod(VK.LCtrl, false);
            }

            return true;
        }

        bool LCtrl(int scan, bool down)
        {
            if (scan == FakeCtrlScan) return FakeCtrl(down);
            bool controlIsWin = Settings.ControlIsWin && Settings.Cmd == CmdMode.Ctrl;
            if (controlIsWin) return ControlAsWin(down);

            physicalLCtrl = down;
            if (altTab) return true;

            if (down)
            {
                windowsHeld.Add(VK.LCtrl);
                return false;
            }

            if (cmdHeld.Count > 0) return true;
            windowsHeld.Remove(VK.LCtrl);

            return false;
        }

        // The LCtrl Windows sends before AltGr: swallowed while Option types Mac characters.
        bool FakeCtrl(bool down)
        {
            if (down)
            {
                fakeCtrlSwallowed = MacOption();
                return fakeCtrlSwallowed;
            }

            bool wasSwallowed = fakeCtrlSwallowed;
            fakeCtrlSwallowed = false;

            return wasSwallowed;
        }

        bool ControlAsWin(bool down)
        {
            if (down)
            {
                if (!ctrlIsWinHeld)
                {
                    ctrlIsWinHeld = true;
                    if (!windowsHeld.Contains(VK.LWin)) Mod(VK.LWin, true);
                }
            }
            else if (ctrlIsWinHeld)
            {
                ctrlIsWinHeld = false;
                if (windowsHeld.Contains(VK.LWin)) Mod(VK.LWin, false);
                EndControlTab();
            }
            else
            {
                // its key-down went past us (while switched off): let Windows release it
                return false;
            }

            return true;
        }

        // control+Tab switches tabs, as on a Mac. Ctrl stays down until control comes up, for
        // apps that list the tabs while it is held.
        void ControlTab()
        {
            if (!ctrlTab)
            {
                ctrlTab = true;
                Tap(VK.Mask); // Mask: releasing the Windows key then opens no Start
                Mod(VK.LWin, false);
            }

            if (!windowsHeld.Contains(VK.LCtrl)) Mod(VK.LCtrl, true);
            Tap(VK.Tab);
        }

        void EndControlTab()
        {
            if (!ctrlTab) return;

            ctrlTab = false;
            bool releaseCtrl = cmdHeld.Count == 0 && windowsHeld.Contains(VK.LCtrl);
            if (releaseCtrl) Mod(VK.LCtrl, false);
        }

        bool MacOption() { return Settings.MacOptionChars && Layout != Layout.Other; }

        bool Option(int vk, bool down)
        {
            bool isOurs = down
                ? (optionHeld.Contains(vk) || (MacOption() && !windowsHeld.Contains(vk)))
                : optionHeld.Contains(vk);
            if (isOurs)
            {
                if (down)
                {
                    bool pressAlt = optionHeld.Add(vk) && !windowsHeld.Contains(VK.LAlt);
                    if (pressAlt) Mod(VK.LAlt, true);
                }
                else
                {
                    optionHeld.Remove(vk);
                    bool releaseAlt = optionHeld.Count == 0 && !altTab && !physicalLAlt;
                    if (releaseAlt) Mod(VK.LAlt, false);
                }

                return true;
            }

            if (vk == VK.RAlt)
            {
                Track(vk, down);
                return false;
            }

            physicalLAlt = down;
            if (altTab) return true;

            if (down)
            {
                windowsHeld.Add(vk);
                return false;
            }

            if (optionHeld.Count > 0) return true;
            windowsHeld.Remove(vk);

            return false;
        }

        // ---- ordinary keys ----

        bool KeyUp(int vk)
        {
            int target;
            if (remapped.TryGetValue(vk, out target))
            {
                Key(target, false);
                remapped.Remove(vk);
            }

            bool wasPassed = passed.Remove(vk);
            bool wasSwallowed = swallowed.Remove(vk);

            return !wasPassed && wasSwallowed;
        }

        bool KeyDown(int vk)
        {
            int key = vk;
            if (Settings.SwapCaretAngle)
                key = vk == VK.Oem5 ? VK.Oem102 : vk == VK.Oem102 ? VK.Oem5 : vk;
            if (JoinPendingAccent(key))
            {
                swallowed.Add(vk);
                return true;
            }

            if (Special(key, swallowed.Contains(vk)))
            {
                swallowed.Add(vk);
                return true;
            }

            if (key != vk)
            {
                Key(key, true);
                remapped[vk] = key;
                swallowed.Add(vk);
                return true;
            }

            passed.Add(vk);

            return false;
        }

        // The accent joins the next letter; on its own (space) or before anything else it
        // is typed as it is. True when the key was used up by the accent.
        bool JoinPendingAccent(int key)
        {
            bool isWaiting = pendingAccent != '\0'
                && optionHeld.Count == 0
                && cmdHeld.Count == 0
                && key != VK.Caps;
            if (!isWaiting) return false;

            char accent = pendingAccent;
            pendingAccent = '\0';
            char joined = key == VK.Space
                ? accent
                : Accented(accent, key, Shift() || CapsLock);
            if (joined != '\0')
            {
                Chord(joined);
                return true;
            }

            Chord(accent);

            return false;
        }

        bool Special(int key, bool repeat)
        {
            if (altTab)
            {
                if (key != VK.Tab) return false;
                Tap(VK.Tab);
                return true;
            }

            if (fnHeld && FnNavigation(key)) return true;

            if (key >= VK.F1 && key <= VK.F12)
            {
                bool mediaFirst = Settings.MediaFirst && !(Settings.GameFKeys && FullScreen);

                return windowsHeld.Count == 0
                    && mediaFirst != fnHeld
                    && TopRow(key - VK.F1 + 1, repeat);
            }

            if (cmdHeld.Count > 0) return CmdCombo(key, repeat);

            bool isControlTab = key == VK.Tab
                && ctrlIsWinHeld
                && Settings.MacShortcuts
                && !windowsHeld.Contains(VK.LAlt);
            if (isControlTab)
            {
                ControlTab();
                return true;
            }

            bool ctrl = windowsHeld.Contains(VK.LCtrl) || windowsHeld.Contains(VK.RCtrl);
            if (windowsHeld.Contains(VK.LAlt) && !ctrl) return OptionCombo(key);

            return false;
        }

        // Fn + arrows, delete and return, as on a Mac.
        bool FnNavigation(int key)
        {
            int target = key == VK.Left ? VK.Home
                : key == VK.Right ? VK.End
                : key == VK.Up ? VK.PgUp
                : key == VK.Down ? VK.PgDn
                : key == VK.Back ? VK.Del
                : key == VK.Enter ? VK.Ins
                : 0;
            if (target == 0) return false;

            Tap(target);

            return true;
        }

        bool OptionCombo(int key)
        {
            bool isNavigation = key == VK.Left
                || key == VK.Right
                || key == VK.Up
                || key == VK.Down
                || key == VK.Back;
            if (Settings.TextNavigation && isNavigation)
            {
                Chord(key, true, VK.LCtrl);
                return true;
            }

            return optionHeld.Count > 0 && OptionCharacter(key);
        }

        // Types the Mac's Option character of the key, or starts an accent.
        bool OptionCharacter(int key)
        {
            bool shift = Shift();
            char accent = Layout == Layout.US || Layout == Layout.UK
                ? DeadKey(key, shift)
                : '\0';
            if (accent != '\0')
            {
                pendingAccent = accent;
                Tap(VK.Mask); // Mask: releasing Option then opens no menu
                return true;
            }

            char character = Layout == Layout.German ? GermanChar(key, shift)
                : Layout == Layout.UK ? UkChar(key, shift)
                : Layout == Layout.US ? UsChar(key, shift)
                : Layout == Layout.SwissGerman ? SwissChar(key, shift)
                : FrenchChar(key, shift);
            if (character == '\0') return false;

            bool isLowerLetter = character >= '\u00E0'
                && character <= '\u00FE'
                && character != '\u00F7';
            bool upper = CapsLock && (isLowerLetter || character == '\u0153');
            Chord(upper ? char.ToUpperInvariant(character) : character);

            return true;
        }

        // The top row by its F number: brightness, Task View, Search, media and volume.
        bool TopRow(int number, bool repeat)
        {
            if (RepeatingTopRow(number)) return true;
            if (repeat) return true;

            switch (number)
            {
                case 3: // Task View
                    Chord(VK.Tab, false, VK.LWin);
                    break;
                case 4: // Search
                    Chord('S', false, VK.LWin);
                    break;
                case 5: // Dictation
                    Chord('H', false, VK.LWin);
                    break;
                case 6: // Notifications / focus
                    Chord('N', false, VK.LWin);
                    break;
                case 7:
                    Tap(VK.Prev);
                    break;
                case 8:
                    Tap(VK.Play);
                    break;
                case 9:
                    Tap(VK.Next);
                    break;
                case 10:
                    Tap(VK.Mute);
                    break;
            }

            return true;
        }

        // Brightness and volume, which repeat while the key is held.
        bool RepeatingTopRow(int number)
        {
            switch (number)
            {
                case 1:
                    Do(AppAction.BrightnessDown);
                    return true;
                case 2:
                    Do(AppAction.BrightnessUp);
                    return true;
                case 11:
                    Tap(VK.VolDown);
                    return true;
                case 12:
                    Tap(VK.VolUp);
                    return true;
                default:
                    return false;
            }
        }

        bool CmdCombo(int key, bool repeat)
        {
            if (ctrlIsWinHeld || physicalLCtrl)
            {
                bool? handled = ControlCmdCombo(key, repeat);
                if (handled.HasValue) return handled.Value;
            }

            if (key == VK.Tab)
            {
                CmdTab();
                return true;
            }

            if (Settings.MacShortcuts && MacShortcut(key, repeat)) return true;
            if (Settings.TextNavigation && CmdArrow(key)) return true;

            return CmdSystemShortcut(key, repeat);
        }

        // control+Cmd: lock, full screen, emoji. Null when the key means nothing here.
        bool? ControlCmdCombo(int key, bool repeat)
        {
            if (key == 'Q')
            {
                if (!repeat)
                {
                    Tap(VK.Mask); // Mask: releasing the keys then opens no Start
                    Do(AppAction.Lock);
                }

                return true;
            }

            // full screen
            if (Settings.MacShortcuts && key == 'F')
            {
                if (!repeat) Chord(VK.F11, false);
                return true;
            }

            // emoji
            if (Settings.MacShortcuts && key == VK.Space)
            {
                if (!repeat) Chord(VK.Period, false, VK.LWin);
                return true;
            }

            // otherwise, with the Windows key held, Cmd is plain Ctrl
            // (e.g. Ctrl+Win+arrows)
            if (ctrlIsWinHeld) return false;

            return null;
        }

        // Cmd+Tab becomes Alt+Tab until Cmd comes up.
        void CmdTab()
        {
            altTab = true;
            if (windowsHeld.Contains(VK.LCtrl)) Mod(VK.LCtrl, false);
            if (!windowsHeld.Contains(VK.LAlt)) Mod(VK.LAlt, true);
            Tap(VK.Tab);
        }

        // Cmd + arrows: start and end of the line or the text.
        bool CmdArrow(int key)
        {
            switch (key)
            {
                case VK.Left:
                    Chord(VK.Home, true);
                    return true;
                case VK.Right:
                    Chord(VK.End, true);
                    return true;
                case VK.Up:
                    Chord(VK.Home, true, VK.LCtrl);
                    return true;
                case VK.Down:
                    Chord(VK.End, true, VK.LCtrl);
                    return true;
                default:
                    return false;
            }
        }

        // Search, quit, minimise and the screenshots.
        bool CmdSystemShortcut(int key, bool repeat)
        {
            bool shift = Shift();
            if (key == VK.Space)
            {
                if (!repeat) Chord('S', false, VK.LWin);
                return true;
            }

            if (key == 'Q' && !shift)
            {
                if (!repeat) Chord(VK.F4, false, VK.LAlt);
                return true;
            }

            if (key == 'M' && !shift)
            {
                if (!repeat) Do(AppAction.Minimize);
                return true;
            }

            if (shift && key == '3')
            {
                if (!repeat) Chord(VK.PrtSc, false, VK.LWin);
                return true;
            }

            if (shift && key == '4')
            {
                if (!repeat) Chord('S', false, VK.LWin, VK.LShift);
                return true;
            }

            if (shift && key == '5')
            {
                if (!repeat) Chord('R', false, VK.LWin, VK.LShift);
                return true;
            }

            return false;
        }

        // From Apple's list of Mac keyboard shortcuts, as far as Windows has the same thing.
        bool MacShortcut(int key, bool repeat)
        {
            bool shift = Shift();
            bool option = optionHeld.Count > 0 || windowsHeld.Contains(VK.LAlt);
            // Back and forward as a Mac with the same layout has them: Cmd+Ö / Cmd+Ä on
            // German ones, Cmd+[ / Cmd+] elsewhere. By key place, as Windows names these
            // keys differently per layout.
            bool german = Layout == Layout.German || Layout == Layout.SwissGerman;
            bool back = scan == (german ? 0x27 : 0x1A);
            bool forward = scan == (german ? 0x28 : 0x1B);
            bool dependsOnWindow = key == VK.Back
                || key == VK.Up
                || key == VK.Down
                || key == 'I'
                || back
                || forward
                || (shift && key == 'G');
            Place where = dependsOnWindow ? Where() : Place.Other;
            if (key == VK.Back) return CmdBackspace(where, option, repeat);
            if (where == Place.Files && FinderShortcut(key, shift, repeat)) return true;

            if (where != Place.Other && (back || forward))
            {
                // previous / next tab; back / forward
                if (shift) Chord(VK.Tab, back, VK.LCtrl);
                else Chord(back ? VK.Left : VK.Right, false, VK.LAlt);
                return true;
            }

            return AppShortcut(key, shift, option, repeat);
        }

        bool CmdBackspace(Place where, bool option, bool repeat)
        {
            // Trash, or delete at once
            if (where == Place.Files)
            {
                if (!repeat)
                {
                    if (option) Chord(VK.Del, false, VK.LShift);
                    else Chord(VK.Del, false);
                }

                return true;
            }

            if (option) return false;

            // delete to the start of the line; at its start, join it to the line above
            Chord(VK.Home, false, VK.LShift);
            Chord(VK.Back, false);

            return true;
        }

        // Explorer and the desktop: Get Info, enclosing folder, open, Go to Folder.
        bool FinderShortcut(int key, bool shift, bool repeat)
        {
            // Get Info: Properties
            if (key == 'I' && !shift)
            {
                if (!repeat) Chord(VK.Enter, false, VK.LAlt);
                return true;
            }

            // enclosing folder
            if (key == VK.Up)
            {
                Chord(VK.Up, false, VK.LAlt);
                return true;
            }

            // open
            if (key == VK.Down)
            {
                if (!repeat) Chord(VK.Enter, false);
                return true;
            }

            // Go to Folder: address bar
            if (shift && key == 'G')
            {
                if (!repeat) Chord('L', false, VK.LCtrl);
                return true;
            }

            return false;
        }

        // Redo, find next, hide and Force Quit, in any window.
        bool AppShortcut(int key, bool shift, bool option, bool repeat)
        {
            // redo
            if (shift && key == 'Z')
            {
                Chord('Y', false, VK.LCtrl);
                return true;
            }

            // find next / previous
            if (key == 'G')
            {
                Chord(VK.F3, true);
                return true;
            }

            if (key == 'H' && !shift)
            {
                if (!repeat) Do(option ? AppAction.HideOthers : AppAction.Minimize);
                return true;
            }

            // Force Quit: Task Manager
            if (option && key == VK.Esc)
            {
                if (!repeat) Chord(VK.Esc, false, VK.LCtrl, VK.LShift);
                return true;
            }

            return false;
        }

        // The accents of a US or UK Mac: Option+E ´, I ˆ, N ˜, U ¨, ` `.
        static char DeadKey(int key, bool shift)
        {
            if (shift) return '\0';

            return key == 'E' ? '\u00B4'
                : key == 'I' ? '\u02C6'
                : key == 'N' ? '\u02DC'
                : key == 'U' ? '\u00A8'
                : key == VK.Oem3 ? '`'
                : '\0';
        }

        static char Accented(char accent, int key, bool shift)
        {
            int index = "AEIOUYN".IndexOf((char)key);
            if (index < 0) return '\0';

            string row = accent == '\u00B4' ? "\u00E1\u00E9\u00ED\u00F3\u00FA\u00FD\0"
                : accent == '\u02C6' ? "\u00E2\u00EA\u00EE\u00F4\u00FB\0\0"
                : accent == '\u02DC' ? "\u00E3\0\0\u00F5\0\0\u00F1"
                : accent == '\u00A8' ? "\u00E4\u00EB\u00EF\u00F6\u00FC\u00FF\0"
                : "\u00E0\u00E8\u00EC\u00F2\u00F9\0\0";
            char character = row[index];

            return character == '\0' ? character
                : shift ? char.ToUpperInvariant(character)
                : character;
        }

        // A US Mac's Option layer; Shift+Option where it differs. The Apple logo
        // (Shift+Option+K) has no character outside Apple's fonts.
        const string UsKeys = "ABCDFGHJKLMOPQRSTVWXYZ1234567890",
            UsPlain = "\u00E5\u222B\u00E7\u2202\u0192\u00A9\u02D9\u2206\u02DA\u00AC\u00B5"
                + "\u00F8\u03C0\u0153\u00AE\u00DF\u2020\u221A\u2211\u2248\u00A5\u03A9"
                + "\u00A1\u2122\u00A3\u00A2\u221E\u00A7\u00B6\u2022\u00AA\u00BA",
            UsShift = "\u00C5\u0131\u00C7\u00CE\u00CF\u02DD\u00D3\u00D4\0\u00D2\u00C2"
                + "\u00D8\u220F\u0152\u2030\u00CD\u02C7\u25CA\u201E\u02DB\u00C1\u00B8"
                + "\u2044\u20AC\u2039\u203A\uFB01\uFB02\u2021\u00B0\u00B7\u201A";

        static readonly int[] UsOem =
        {
            VK.Minus, VK.OemPlus, VK.Oem4, VK.Oem6, VK.Oem5,
            VK.Oem1, VK.Oem7, VK.Comma, VK.Period, VK.Oem2
        };

        const string UsOemPlain =
                "\u2013\u2260\u201C\u2018\u00AB\u2026\u00E6\u2264\u2265\u00F7",
            UsOemShift = "\u2014\u00B1\u201D\u2019\u00BB\u00DA\u00C6\u00AF\u02D8\u00BF";

        static char UsChar(int key, bool shift)
        {
            int index = key < 0x80 ? UsKeys.IndexOf((char)key) : -1;
            if (index >= 0) return (shift ? UsShift : UsPlain)[index];

            index = Array.IndexOf(UsOem, key);
            if (index >= 0) return (shift ? UsOemShift : UsOemPlain)[index];

            if (shift && key == 'E') return '\u00B4';
            if (shift && key == 'I') return '\u02C6';
            if (shift && key == 'N') return '\u02DC';
            if (shift && key == 'U') return '\u00A8';

            return '\0';
        }

        // A UK Mac differs from the US one in Option+2 (€) and Option+3 (#).
        static char UkChar(int key, bool shift)
        {
            if (!shift && key == '2') return '\u20AC';
            if (!shift && key == '3') return '#';

            return UsChar(key, shift);
        }

        // Swiss German and French: the characters programmers need most, as on a Mac. Not
        // yet checked on those keyboards.
        static char SwissChar(int key, bool shift)
        {
            if (shift) return key == '7' ? '\\' : '\0';

            switch (key)
            {
                case 'G': return '@';
                case '3': return '#';
                case '7': return '|';
                case '5': return '[';
                case '6': return ']';
                case '8': return '{';
                case '9': return '}';
                case 'N': return '~';
                case 'E': return '\u20AC';
                case '0': return '\u2260';
                default: return '\0';
            }
        }

        // On a French layout the key with ( is VK 5 and the key with ) is Oem4.
        static char FrenchChar(int key, bool shift)
        {
            if (shift)
            {
                switch (key)
                {
                    case '5': return '[';
                    case VK.Oem4: return ']';
                    case 'L': return '|';
                    case VK.Oem2: return '\\';
                    default: return '\0';
                }
            }

            switch (key)
            {
                case '5': return '{';
                case VK.Oem4: return '}';
                case 'N': return '~';
                default: return '\0';
            }
        }

        static char GermanChar(int key, bool shift)
        {
            if (shift)
            {
                switch (key)
                {
                    case '7': return '\\';
                    case '2': return '\u201D';
                    case VK.Minus: return '\u2014';
                    default: return '\0';
                }
            }

            switch (key)
            {
                case 'L': return '@';
                case 'E': return '\u20AC';
                case 'N': return '~';
                case '5': return '[';
                case '6': return ']';
                case '7': return '|';
                case '8': return '{';
                case '9': return '}';
                case '0': return '\u2260';
                case '2': return '\u201C';
                case VK.Oem5: return '\u201E';
                case VK.Minus: return '\u2013';
                case VK.Period: return '\u2026';
                case 'G': return '\u00A9';
                case 'R': return '\u00AE';
                case 'M': return '\u00B5';
                case 'P': return '\u03C0';
                default: return '\0';
            }
        }

        // ---- output helpers ----

        bool Shift()
        {
            return windowsHeld.Contains(VK.LShift) || windowsHeld.Contains(VK.RShift);
        }

        void Track(int vk, bool down)
        {
            if (down) windowsHeld.Add(vk);
            else windowsHeld.Remove(vk);
        }

        void Key(int vk, bool down)
        {
            output.Add(new Out { Kind = OutKind.Key, Vk = vk, Down = down });
        }

        void Mod(int vk, bool down)
        {
            Key(vk, down);
            Track(vk, down);
        }

        void Tap(int vk)
        {
            Key(vk, true);
            Key(vk, false);
        }

        void Do(AppAction action)
        {
            output.Add(new Out { Kind = OutKind.Action, Action = action });
        }

        static bool IsShift(int modifier)
        {
            return modifier == VK.LShift || modifier == VK.RShift;
        }

        static bool OpensMenu(int modifier)
        {
            return modifier == VK.LAlt
                || modifier == VK.RAlt
                || modifier == VK.LWin
                || modifier == VK.RWin;
        }

        void Chord(int vk, bool keepShift, params int[] modifiers)
        {
            Chord(delegate { Tap(vk); }, keepShift, modifiers);
        }

        void Chord(char character)
        {
            Chord(delegate { TypeCharacter(character); }, false);
        }

        void TypeCharacter(char character)
        {
            output.Add(new Out { Kind = OutKind.Char, Character = character, Down = true });
            output.Add(new Out { Kind = OutKind.Char, Character = character, Down = false });
        }

        // Sends something with exactly the given modifiers, then restores the previous state.
        void Chord(Action send, bool keepShift, params int[] modifiers)
        {
            List<int> release = new List<int>();
            List<int> press = new List<int>();
            foreach (int modifier in windowsHeld)
            {
                bool keep = Array.IndexOf(modifiers, modifier) >= 0
                    || (keepShift && IsShift(modifier));
                if (!keep) release.Add(modifier);
            }

            foreach (int modifier in modifiers)
                if (!windowsHeld.Contains(modifier)) press.Add(modifier);

            bool mask = release.Exists(OpensMenu);
            if (mask) Tap(VK.Mask);
            foreach (int modifier in release) Key(modifier, false);
            foreach (int modifier in press) Key(modifier, true);
            send();
            foreach (int modifier in press) Key(modifier, false);
            foreach (int modifier in release) Key(modifier, true);
            if (mask) Tap(VK.Mask);
        }
    }
}
