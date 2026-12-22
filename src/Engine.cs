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
        public char Ch;
        public AppAction Action;
    }

    public class Engine
    {
        const int FakeCtrlScan = 0x21D; // Windows adds this LCtrl before AltGr

        public Settings S;
        public Layout Layout;
        public bool Extended;
        // set by the caller: a full-screen app (usually a game) is in front
        public bool FullScreen;
        public bool CapsLock;   // set by the caller: Caps Lock is on
        // asked only when a shortcut depends on the window in front
        public Func<Place> Where = delegate { return Place.Other; };

        // modifiers Windows believes are down
        readonly HashSet<int> os = new HashSet<int>();
        readonly HashSet<int> cmdHeld = new HashSet<int>();
        readonly HashSet<int> optHeld = new HashSet<int>();
        readonly HashSet<int> passed = new HashSet<int>();
        readonly HashSet<int> swallowed = new HashSet<int>();
        readonly Dictionary<int, int> remapped = new Dictionary<int, int>();
        bool fnHeld, altTab, physLCtrl, physLAlt, fakeSwallowed, ctrlWin;
        List<Out> o;
        int scan; // of the key being handled
        char dead; // an accent waiting for the next key (US and UK: Option+E, I, N, U, `)

        public bool FnHeld { get { return fnHeld; } }

        public Engine(Settings s) { S = s; }

        // Returns true if the original key event must be blocked; "output" is what to
        // send instead.
        public bool Process(int vk, int scan, bool down, List<Out> output)
        {
            o = output;
            this.scan = scan;
            if (IsFn(vk) || (!down && fnHeld && swallowed.Contains(vk) && IsFnCandidate(vk)))
            {
                fnHeld = down;
                if (down) swallowed.Add(vk);
                else swallowed.Remove(vk);
                return true;
            }
            if (S.MacNumpad)
            {
                // the "clear" key
                if (vk == VK.NumLock)
                {
                    if (down) Tap(VK.Esc);
                    return true;
                }
                int num = Extended ? 0 : NumpadDigit(scan);
                if (num != 0 && vk != num)
                {
                    if (down)
                    {
                        if (!remapped.ContainsKey(vk))
                        {
                            remapped[vk] = num;
                            swallowed.Add(vk);
                        }
                        Key(remapped[vk], true);
                    }
                    else
                    {
                        int t;
                        if (remapped.TryGetValue(vk, out t))
                        {
                            Key(t, false);
                            remapped.Remove(vk);
                        }
                        swallowed.Remove(vk);
                    }
                    return true;
                }
                if (vk == VK.NecEqual
                    || vk == VK.Clear && scan == 0x59
                    || vk == 0 && scan == 0x59)
                {
                    if (down)
                    {
                        o.Add(new Out { Kind = OutKind.Char, Ch = '=', Down = true });
                        o.Add(new Out { Kind = OutKind.Char, Ch = '=', Down = false });
                    }
                    return true;
                }
            }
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
            o = output;
            foreach (int m in new List<int>(os)) Key(m, false);
            foreach (int v in remapped.Values) Key(v, false);
            os.Clear();
            cmdHeld.Clear();
            optHeld.Clear();
            passed.Clear();
            swallowed.Clear();
            remapped.Clear();
            fnHeld = altTab = physLCtrl = physLAlt = fakeSwallowed = ctrlWin = false;
            dead = '\0';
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
            return (S.Fn == FnKey.RightCommand && vk == VK.RWin)
                || (S.Fn == FnKey.CapsLock && vk == VK.Caps);
        }

        bool Cmd(int vk, bool down)
        {
            if (down)
            {
                if (S.Cmd != CmdMode.Ctrl)
                {
                    Track(vk, true);
                    return false;
                }
                if (cmdHeld.Add(vk) && !altTab && !os.Contains(VK.LCtrl)) Mod(VK.LCtrl, true);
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
                if (!physLAlt && optHeld.Count == 0) Mod(VK.LAlt, false);
                if (physLCtrl) Mod(VK.LCtrl, true);
            }
            else if (!physLCtrl)
            {
                Mod(VK.LCtrl, false);
            }
            return true;
        }

        bool LCtrl(int scan, bool down)
        {
            if (scan == FakeCtrlScan)
            {
                if (down)
                {
                    fakeSwallowed = MacOption();
                    return fakeSwallowed;
                }
                bool f = fakeSwallowed;
                fakeSwallowed = false;
                return f;
            }
            if (S.ControlIsWin && S.Cmd == CmdMode.Ctrl)
            {
                if (down)
                {
                    if (!ctrlWin)
                    {
                        ctrlWin = true;
                        if (!os.Contains(VK.LWin)) Mod(VK.LWin, true);
                    }
                }
                else if (ctrlWin)
                {
                    ctrlWin = false;
                    if (os.Contains(VK.LWin)) Mod(VK.LWin, false);
                }
                else
                {
                    // its key-down went past us (while switched off): let Windows release it
                    return false;
                }
                return true;
            }
            physLCtrl = down;
            if (altTab) return true;
            if (down)
            {
                os.Add(VK.LCtrl);
                return false;
            }
            if (cmdHeld.Count > 0) return true;
            os.Remove(VK.LCtrl);
            return false;
        }

        bool MacOption() { return S.MacOptionChars && Layout != Layout.Other; }

        bool Option(int vk, bool down)
        {
            if (down
                ? (optHeld.Contains(vk) || (MacOption() && !os.Contains(vk)))
                : optHeld.Contains(vk))
            {
                if (down)
                {
                    if (optHeld.Add(vk) && !os.Contains(VK.LAlt)) Mod(VK.LAlt, true);
                }
                else
                {
                    optHeld.Remove(vk);
                    if (optHeld.Count == 0 && !altTab && !physLAlt) Mod(VK.LAlt, false);
                }
                return true;
            }
            if (vk == VK.RAlt)
            {
                Track(vk, down);
                return false;
            }
            physLAlt = down;
            if (altTab) return true;
            if (down)
            {
                os.Add(vk);
                return false;
            }
            if (optHeld.Count > 0) return true;
            os.Remove(vk);
            return false;
        }

        // ---- ordinary keys ----

        bool KeyUp(int vk)
        {
            int t;
            if (remapped.TryGetValue(vk, out t))
            {
                Key(t, false);
                remapped.Remove(vk);
            }
            bool wasPassed = passed.Remove(vk), wasSwallowed = swallowed.Remove(vk);
            return !wasPassed && wasSwallowed;
        }

        bool KeyDown(int vk)
        {
            int k = vk;
            if (S.SwapCaretAngle)
                k = vk == VK.Oem5 ? VK.Oem102 : vk == VK.Oem102 ? VK.Oem5 : vk;
            if (dead != '\0' && optHeld.Count == 0 && cmdHeld.Count == 0 && k != VK.Caps)
            {
                // The accent joins the next letter; on its own (space) or before anything
                // else it is typed as it is.
                char a = dead;
                dead = '\0';
                char joined = k == VK.Space ? a : Accented(a, k, Shift() || CapsLock);
                if (joined != '\0')
                {
                    Chord(joined);
                    swallowed.Add(vk);
                    return true;
                }
                Chord(a);
            }
            if (Special(k, swallowed.Contains(vk)))
            {
                swallowed.Add(vk);
                return true;
            }
            if (k != vk)
            {
                Key(k, true);
                remapped[vk] = k;
                swallowed.Add(vk);
                return true;
            }
            passed.Add(vk);
            return false;
        }

        bool Special(int k, bool repeat)
        {
            if (altTab)
            {
                if (k != VK.Tab) return false;
                Tap(VK.Tab);
                return true;
            }

            if (fnHeld)
            {
                int t = k == VK.Left ? VK.Home
                    : k == VK.Right ? VK.End
                    : k == VK.Up ? VK.PgUp
                    : k == VK.Down ? VK.PgDn
                    : k == VK.Back ? VK.Del
                    : k == VK.Enter ? VK.Ins
                    : 0;
                if (t != 0)
                {
                    Tap(t);
                    return true;
                }
            }
            if (k >= VK.F1 && k <= VK.F12)
                return os.Count == 0
                    && (S.MediaFirst && !(S.GameFKeys && FullScreen)) != fnHeld
                    && TopRow(k - VK.F1 + 1, repeat);

            if (cmdHeld.Count > 0) return CmdCombo(k, repeat);

            bool ctrl = os.Contains(VK.LCtrl) || os.Contains(VK.RCtrl);
            if (os.Contains(VK.LAlt) && !ctrl)
            {
                if (S.TextNavigation
                    && (k == VK.Left
                        || k == VK.Right
                        || k == VK.Up
                        || k == VK.Down
                        || k == VK.Back))
                {
                    Chord(k, true, VK.LCtrl);
                    return true;
                }
                if (optHeld.Count > 0)
                {
                    bool shift = Shift();
                    char accent = Layout == Layout.US || Layout == Layout.UK
                        ? DeadKey(k, shift)
                        : '\0';
                    if (accent != '\0')
                    {
                        dead = accent;
                        Tap(VK.Mask); // Mask: releasing Option then opens no menu
                        return true;
                    }
                    char c = Layout == Layout.German ? GermanChar(k, shift)
                        : Layout == Layout.UK ? UkChar(k, shift)
                        : Layout == Layout.US ? UsChar(k, shift)
                        : Layout == Layout.SwissGerman ? SwissChar(k, shift)
                        : FrenchChar(k, shift);
                    if (c != '\0')
                    {
                        bool upper = CapsLock
                            && (c >= '\u00E0' && c <= '\u00FE' && c != '\u00F7'
                                || c == '\u0153');
                        Chord(upper ? char.ToUpperInvariant(c) : c);
                        return true;
                    }
                }
            }
            return false;
        }

        bool TopRow(int n, bool repeat)
        {
            if (n == 1)
            {
                Do(AppAction.BrightnessDown);
                return true;
            }
            if (n == 2)
            {
                Do(AppAction.BrightnessUp);
                return true;
            }
            if (n == 11)
            {
                Tap(VK.VolDown);
                return true;
            }
            if (n == 12)
            {
                Tap(VK.VolUp);
                return true;
            }
            if (repeat) return true;
            switch (n)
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

        bool CmdCombo(int k, bool repeat)
        {
            if (ctrlWin || physLCtrl) // control+Cmd
            {
                if (k == 'Q')
                {
                    if (!repeat)
                    {
                        Tap(VK.Mask); // Mask: releasing the keys then opens no Start
                        Do(AppAction.Lock);
                    }
                    return true;
                }
                // full screen
                if (S.MacShortcuts && k == 'F')
                {
                    if (!repeat) Chord(VK.F11, false);
                    return true;
                }
                // emoji
                if (S.MacShortcuts && k == VK.Space)
                {
                    if (!repeat) Chord(VK.Period, false, VK.LWin);
                    return true;
                }
                // otherwise, with the Windows key held, Cmd is plain Ctrl
                // (e.g. Ctrl+Win+arrows)
                if (ctrlWin) return false;
            }
            if (k == VK.Tab)
            {
                altTab = true;
                if (os.Contains(VK.LCtrl)) Mod(VK.LCtrl, false);
                if (!os.Contains(VK.LAlt)) Mod(VK.LAlt, true);
                Tap(VK.Tab);
                return true;
            }
            if (S.MacShortcuts && MacShortcut(k, repeat)) return true;
            if (S.TextNavigation)
            {
                if (k == VK.Left)
                {
                    Chord(VK.Home, true);
                    return true;
                }
                if (k == VK.Right)
                {
                    Chord(VK.End, true);
                    return true;
                }
                if (k == VK.Up)
                {
                    Chord(VK.Home, true, VK.LCtrl);
                    return true;
                }
                if (k == VK.Down)
                {
                    Chord(VK.End, true, VK.LCtrl);
                    return true;
                }
            }
            bool shift = Shift();
            if (k == VK.Space)
            {
                if (!repeat) Chord('S', false, VK.LWin);
                return true;
            }
            if (k == 'Q' && !shift)
            {
                if (!repeat) Chord(VK.F4, false, VK.LAlt);
                return true;
            }
            if (k == 'M' && !shift)
            {
                if (!repeat) Do(AppAction.Minimize);
                return true;
            }
            if (shift && k == '3')
            {
                if (!repeat) Chord(VK.PrtSc, false, VK.LWin);
                return true;
            }
            if (shift && k == '4')
            {
                if (!repeat) Chord('S', false, VK.LWin, VK.LShift);
                return true;
            }
            if (shift && k == '5')
            {
                if (!repeat) Chord('R', false, VK.LWin, VK.LShift);
                return true;
            }
            return false;
        }

        // From Apple's list of Mac keyboard shortcuts, as far as Windows has the same thing.
        bool MacShortcut(int k, bool repeat)
        {
            bool shift = Shift(), option = optHeld.Count > 0 || os.Contains(VK.LAlt);
            // Back and forward as a Mac with the same layout has them: Cmd+Ö / Cmd+Ä on
            // German ones, Cmd+[ / Cmd+] elsewhere. By key place, as Windows names these
            // keys differently per layout.
            bool german = Layout == Layout.German || Layout == Layout.SwissGerman;
            bool back = scan == (german ? 0x27 : 0x1A);
            bool forward = scan == (german ? 0x28 : 0x1B);
            Place where = k == VK.Back
                || k == VK.Up
                || k == VK.Down
                || k == 'I'
                || back
                || forward
                || (shift && k == 'G')
                ? Where()
                : Place.Other;
            if (k == VK.Back)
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
            if (where == Place.Files)
            {
                // Get Info: Properties
                if (k == 'I' && !shift)
                {
                    if (!repeat) Chord(VK.Enter, false, VK.LAlt);
                    return true;
                }
                // enclosing folder
                if (k == VK.Up)
                {
                    Chord(VK.Up, false, VK.LAlt);
                    return true;
                }
                // open
                if (k == VK.Down)
                {
                    if (!repeat) Chord(VK.Enter, false);
                    return true;
                }
                // Go to Folder: address bar
                if (shift && k == 'G')
                {
                    if (!repeat) Chord('L', false, VK.LCtrl);
                    return true;
                }
            }
            if (where != Place.Other && (back || forward))
            {
                // previous / next tab; back / forward
                if (shift) Chord(VK.Tab, back, VK.LCtrl);
                else Chord(back ? VK.Left : VK.Right, false, VK.LAlt);
                return true;
            }
            // redo
            if (shift && k == 'Z')
            {
                Chord('Y', false, VK.LCtrl);
                return true;
            }
            // find next / previous
            if (k == 'G')
            {
                Chord(VK.F3, true);
                return true;
            }
            if (k == 'H' && !shift)
            {
                if (!repeat) Do(option ? AppAction.HideOthers : AppAction.Minimize);
                return true;
            }
            // Force Quit: Task Manager
            if (option && k == VK.Esc)
            {
                if (!repeat) Chord(VK.Esc, false, VK.LCtrl, VK.LShift);
                return true;
            }
            return false;
        }

        // The accents of a US or UK Mac: Option+E ´, I ˆ, N ˜, U ¨, ` `.
        static char DeadKey(int k, bool shift)
        {
            if (shift) return '\0';
            return k == 'E' ? '\u00B4'
                : k == 'I' ? '\u02C6'
                : k == 'N' ? '\u02DC'
                : k == 'U' ? '\u00A8'
                : k == VK.Oem3 ? '`'
                : '\0';
        }

        static char Accented(char accent, int k, bool shift)
        {
            int i = "AEIOUYN".IndexOf((char)k);
            if (i < 0) return '\0';
            string row = accent == '\u00B4' ? "\u00E1\u00E9\u00ED\u00F3\u00FA\u00FD\0"
                : accent == '\u02C6' ? "\u00E2\u00EA\u00EE\u00F4\u00FB\0\0"
                : accent == '\u02DC' ? "\u00E3\0\0\u00F5\0\0\u00F1"
                : accent == '\u00A8' ? "\u00E4\u00EB\u00EF\u00F6\u00FC\u00FF\0"
                : "\u00E0\u00E8\u00EC\u00F2\u00F9\0\0";
            char c = row[i];
            return c == '\0' ? c : shift ? char.ToUpperInvariant(c) : c;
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

        static char UsChar(int k, bool shift)
        {
            int i = k < 0x80 ? UsKeys.IndexOf((char)k) : -1;
            if (i >= 0) return (shift ? UsShift : UsPlain)[i];
            i = Array.IndexOf(UsOem, k);
            if (i >= 0) return (shift ? UsOemShift : UsOemPlain)[i];
            if (shift && k == 'E') return '\u00B4';
            if (shift && k == 'I') return '\u02C6';
            if (shift && k == 'N') return '\u02DC';
            if (shift && k == 'U') return '\u00A8';
            return '\0';
        }

        // A UK Mac differs from the US one in Option+2 (€) and Option+3 (#).
        static char UkChar(int k, bool shift)
        {
            if (!shift && k == '2') return '\u20AC';
            if (!shift && k == '3') return '#';
            return UsChar(k, shift);
        }

        // Swiss German and French: the characters programmers need most, as on a Mac. Not
        // yet checked on those keyboards.
        static char SwissChar(int k, bool shift)
        {
            if (shift) return k == '7' ? '\\' : '\0';
            switch (k)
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
        static char FrenchChar(int k, bool shift)
        {
            if (shift)
                switch (k)
                {
                    case '5': return '[';
                    case VK.Oem4: return ']';
                    case 'L': return '|';
                    case VK.Oem2: return '\\';
                    default: return '\0';
                }
            switch (k)
            {
                case '5': return '{';
                case VK.Oem4: return '}';
                case 'N': return '~';
                default: return '\0';
            }
        }

        static char GermanChar(int k, bool shift)
        {
            if (shift)
                switch (k)
                {
                    case '7': return '\\';
                    case '2': return '\u201D';
                    case VK.Minus: return '\u2014';
                    default: return '\0';
                }
            switch (k)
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

        bool Shift() { return os.Contains(VK.LShift) || os.Contains(VK.RShift); }

        void Track(int vk, bool down)
        {
            if (down) os.Add(vk);
            else os.Remove(vk);
        }

        void Key(int vk, bool down)
        {
            o.Add(new Out { Kind = OutKind.Key, Vk = vk, Down = down });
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

        void Do(AppAction a) { o.Add(new Out { Kind = OutKind.Action, Action = a }); }

        static bool IsShift(int m) { return m == VK.LShift || m == VK.RShift; }

        static bool OpensMenu(int m)
        {
            return m == VK.LAlt || m == VK.RAlt || m == VK.LWin || m == VK.RWin;
        }

        void Chord(int vk, bool keepShift, params int[] mods)
        {
            Chord(delegate { Tap(vk); }, keepShift, mods);
        }

        void Chord(char c)
        {
            Chord(delegate
            {
                o.Add(new Out { Kind = OutKind.Char, Ch = c, Down = true });
                o.Add(new Out { Kind = OutKind.Char, Ch = c, Down = false });
            }, false);
        }

        // Sends something with exactly the given modifiers, then restores the previous state.
        void Chord(Action send, bool keepShift, params int[] mods)
        {
            List<int> release = new List<int>(), press = new List<int>();
            foreach (int m in os)
                if (Array.IndexOf(mods, m) < 0 && !(keepShift && IsShift(m))) release.Add(m);
            foreach (int m in mods)
                if (!os.Contains(m)) press.Add(m);
            bool mask = release.Exists(OpensMenu);
            if (mask) Tap(VK.Mask);
            foreach (int m in release) Key(m, false);
            foreach (int m in press) Key(m, true);
            send();
            foreach (int m in press) Key(m, false);
            foreach (int m in release) Key(m, true);
            if (mask) Tap(VK.Mask);
        }
    }
}
