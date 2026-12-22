// Key remapping. Keys are written by name; "+" is down, "-" is up. The result lists what
// Windows gets instead, or "pass".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MagicBridge;

static class EngineTests
{
    static readonly Dictionary<string, int> ids =
        typeof(VK).GetFields().ToDictionary(f => f.Name, f => (int)f.GetValue(null));

    static string Name(int v)
    {
        foreach (var p in ids) if (p.Value == v) return p.Key;
        return v >= 0x60 && v <= 0x69 ? "Num" + (v - 0x60)
            : v == 0x6E ? "Num."
            : v > VK.F1 && v < VK.F12 ? "F" + (v - VK.F1 + 1)
            : ((char)v).ToString();
    }

    static int Id(string n)
    {
        int v;
        return ids.TryGetValue(n, out v) ? v
            : n[0] == 'F' && n.Length > 1 ? VK.F1 + int.Parse(n.Substring(1)) - 1
            : n[0];
    }

    static string Text(List<Out> o)
    {
        return string.Join(" ", o
            .Select(x => x.Kind == OutKind.Action ? x.Action.ToString()
                : x.Kind == OutKind.Char ? (x.Down ? "'" + x.Ch + "'" : null)
                : (x.Down ? "+" : "-") + Name(x.Vk))
            .Where(x => x != null)
            .ToArray());
    }

    // Plays "+LWin +C" and returns the answer to the last key. "@52" gives a key's scan code,
    // "e" marks it as extended.
    static string Play(Engine e, string keys)
    {
        string last = "";
        foreach (string k in keys.Split(' '))
        {
            string[] p = k.Substring(1).Split('@');
            e.Extended = p.Length > 1 && p[1].EndsWith("e");
            int scan = p.Length > 1 ? Convert.ToInt32(p[1].TrimEnd('e'), 16) : 0;
            List<Out> o = new List<Out>();
            bool block = e.Process(Id(p[0]), scan, k[0] == '+', o);
            string t = Text(o);
            last = block ? t == "" ? "block" : t : t == "" ? "pass" : "pass " + t;
        }
        return last;
    }

    static void T(
        string keys,
        string want,
        Action<Settings> set = null,
        Layout layout = Layout.German,
        bool full = false,
        Place where = Place.Other,
        bool caps = false)
    {
        Settings s = new Settings();
        if (set != null) set(s);
        Engine e = new Engine(s)
        {
            Layout = layout,
            FullScreen = full,
            CapsLock = caps,
            Where = () => where
        };
        Check.Same(keys + " in " + where, Play(e, keys), want);
    }

    public static void Run()
    {
        // Cmd as Ctrl
        T("+C", "pass");
        T("+C -C", "pass");
        T("+LWin", "+LCtrl");
        T("+LWin +LWin", "block");
        T("+LWin +C", "pass");
        T("+LWin -LWin", "-LCtrl");
        T("+LWin +RWin -RWin", "block", s => s.Fn = FnKey.None);
        T("-LWin", "pass");
        T("+LWin", "pass", s => s.Cmd = CmdMode.Windows);
        T("+LWin -LWin", "pass", s => s.Cmd = CmdMode.Windows);

        // Cmd+Tab
        T("+LWin +Tab", "-LCtrl +LAlt +Tab -Tab");
        T("+LWin +Tab +Tab", "+Tab -Tab");
        T("+LWin +Tab +Left", "pass");
        T("+LWin +Tab -LWin", "-LAlt");
        T("+LWin +Tab +LAlt", "block");
        T("+LWin +Tab +LAlt", "block", null, Layout.Other);
        T("+LWin +Tab +LAlt -LAlt", "block", null, Layout.Other);
        T("+LWin +Tab +LAlt -LWin", "block", null, Layout.Other);
        T("+LWin +Tab +LCtrl -LWin", "-LAlt +LCtrl", s => s.ControlIsWin = false);
        T("+LWin +Tab +LCtrl", "block", s => s.ControlIsWin = false);
        T("+LAlt +LWin +Tab -LWin", "block");
        T("+LAlt +LWin +Tab", "-LCtrl +Tab -Tab");

        // Cmd shortcuts
        T("+LWin +Space", "-LCtrl +LWin +S -S -LWin +LCtrl");
        T("+LWin +Space +Space", "block");
        T("+LWin +Q", "-LCtrl +LAlt +F4 -F4 -LAlt +LCtrl");
        T("+LWin +Q +Q", "block");
        T("+LWin +M", "Minimize");
        T("+LWin +M +M", "block");
        T("+LCtrl +LWin +Q", "+Mask -Mask Lock", s => s.ControlIsWin = false);
        T("+LCtrl +LWin +Q +Q", "block", s => s.ControlIsWin = false);
        T("+LWin +LShift +3", "-LCtrl -LShift +LWin +PrtSc -PrtSc -LWin +LCtrl +LShift");
        T("+LWin +LShift +3 +3", "block");
        T("+LWin +RShift +4",
            "-LCtrl -RShift +LWin +LShift +S -S -LWin -LShift +LCtrl +RShift");
        T("+LWin +LShift +4 +4", "block");
        T("+LWin +LShift +5", "-LCtrl +LWin +R -R -LWin +LCtrl");
        T("+LWin +LShift +5 +5", "block");
        T("+LWin +LShift +6", "pass");
        T("+LWin +Left", "-LCtrl +Home -Home +LCtrl");
        T("+LWin +Right", "-LCtrl +End -End +LCtrl");
        T("+LWin +Up", "+Home -Home");
        T("+LWin +Down", "+End -End");
        T("+LWin +LShift +Left", "-LCtrl +Home -Home +LCtrl");
        T("+LWin +Left", "pass", s => s.TextNavigation = false);

        // control as the Windows key
        T("+LCtrl", "+LWin");
        T("+LCtrl +LCtrl", "block");
        T("+LCtrl -LCtrl", "-LWin");
        // -LCtrl: its down went past us
        T("-LCtrl", "pass");
        T("+LCtrl +LWin +Left", "pass");
        T("+LCtrl", "pass", s => s.ControlIsWin = false);
        T("+LCtrl -LCtrl", "pass", s => s.ControlIsWin = false);
        T("+LCtrl +LWin -LCtrl", "block", s => s.ControlIsWin = false);
        T("+LCtrl +LWin", "block", s => s.ControlIsWin = false);
        T("+LCtrl +LWin -LWin", "block", s => s.ControlIsWin = false);

        // Option
        T("+LAlt", "+LAlt");
        T("+LAlt +LAlt", "block");
        T("+LAlt -LAlt", "-LAlt");
        T("+RAlt", "+LAlt");
        T("+LAlt +RAlt -RAlt", "block");
        T("+LAlt", "pass", null, Layout.Other);
        T("+LAlt -LAlt", "pass", null, Layout.Other);
        T("+RAlt", "pass", null, Layout.Other);
        T("+RAlt -RAlt", "pass", null, Layout.Other);
        T("-LAlt", "pass", null, Layout.Other);
        T("+LCtrl@21D", "block");
        T("+LCtrl@21D -LCtrl@21D", "block");
        T("+LCtrl@21D", "pass", null, Layout.Other);
        T("+LCtrl@21D -LCtrl@21D", "pass", null, Layout.Other);
        T("+LAlt +Left", "+Mask -Mask -LAlt +LCtrl +Left -Left -LCtrl +LAlt +Mask -Mask");
        T("+LAlt +Right", "+Mask -Mask -LAlt +LCtrl +Right -Right -LCtrl +LAlt +Mask -Mask");
        T("+LAlt +Back", "+Mask -Mask -LAlt +LCtrl +Back -Back -LCtrl +LAlt +Mask -Mask");
        T("+LAlt +Left", "pass", s => s.TextNavigation = false);
        T("+RCtrl +LAlt +Left", "pass");
        string[] german =
        {
            "L@", "E\u20AC", "N~", "5[", "6]", "7|", "8{", "9}", "0\u2260", "2\u201C",
            "G\u00A9", "R\u00AE", "M\u00B5", "P\u03C0"
        };
        foreach (string p in german)
            T("+LAlt +" + p[0], "+Mask -Mask -LAlt '" + p[1] + "' +LAlt +Mask -Mask");
        T("+LAlt +Oem5", "+Mask -Mask -LAlt '\u201E' +LAlt +Mask -Mask");
        T("+LAlt +Minus", "+Mask -Mask -LAlt '\u2013' +LAlt +Mask -Mask");
        T("+LAlt +Period", "+Mask -Mask -LAlt '\u2026' +LAlt +Mask -Mask");
        T("+LShift +LAlt +7", "+Mask -Mask -LShift -LAlt '\\' +LShift +LAlt +Mask -Mask");
        T("+LShift +LAlt +2", "+Mask -Mask -LShift -LAlt '\u201D' +LShift +LAlt +Mask -Mask");
        T("+LShift +LAlt +Minus",
            "+Mask -Mask -LShift -LAlt '\u2014' +LShift +LAlt +Mask -Mask");
        T("+LAlt +E", "+Mask -Mask -LAlt '\u20AC' +LAlt +Mask -Mask");
        T("+LShift +LAlt +X", "pass");
        T("+LAlt +X", "pass");
        T("+LAlt +L", "pass", null, Layout.Other);

        // US and UK Mac Option layers and their accents
        string[] us = { "G\u00A9", "2\u2122", "3\u00A3", "O\u00F8", "S\u00DF", "5\u221E" };
        foreach (string p in us)
            T("+LAlt +" + p[0],
                "+Mask -Mask -LAlt '" + p[1] + "' +LAlt +Mask -Mask",
                null,
                Layout.US);
        T("+LAlt +Oem1", "+Mask -Mask -LAlt '\u2026' +LAlt +Mask -Mask", null, Layout.US);
        T("+LShift +LAlt +2",
            "+Mask -Mask -LShift -LAlt '\u20AC' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +E",
            "+Mask -Mask -LShift -LAlt '\u00B4' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +K", "pass", null, Layout.US);
        T("+LAlt +2", "+Mask -Mask -LAlt '\u20AC' +LAlt +Mask -Mask", null, Layout.UK);
        T("+LAlt +3", "+Mask -Mask -LAlt '#' +LAlt +Mask -Mask", null, Layout.UK);
        T("+LAlt +G", "+Mask -Mask -LAlt '\u00A9' +LAlt +Mask -Mask", null, Layout.UK);
        T("+LAlt +E", "+Mask -Mask", null, Layout.US);
        T("+LAlt +E -E -LAlt +E", "'\u00E9'", null, Layout.US);
        // Caps Lock
        T("+LAlt +E -E -LAlt +Caps +E",
            "'\u00C9'",
            null,
            Layout.US,
            false,
            Place.Other,
            true);
        T("+LAlt +A",
            "+Mask -Mask -LAlt '\u00C5' +LAlt +Mask -Mask",
            null,
            Layout.US,
            false,
            Place.Other,
            true);
        T("+LAlt +P",
            "+Mask -Mask -LAlt '\u03C0' +LAlt +Mask -Mask",
            null,
            Layout.US,
            false,
            Place.Other,
            true);
        T("+LAlt +U -U -LAlt +LShift +O", "-LShift '\u00D6' +LShift", null, Layout.US);
        T("+LAlt +N -N -LAlt +N", "'\u00F1'", null, Layout.US);
        T("+LAlt +E -E -LAlt +Space", "'\u00B4'", null, Layout.US);
        T("+LAlt +Oem3 -Oem3 -LAlt +A", "'\u00E0'", null, Layout.UK);
        T("+LAlt +E -E -LAlt +X", "pass '\u00B4'", null, Layout.US);
        foreach (string p in new string[] { "I\u00EE", "A\u00E2" })
            T("+LAlt +I -I -LAlt +" + p[0], "'" + p[1] + "'", null, Layout.US);
        T("+LAlt +U -U -LAlt +Y", "'\u00FF'", null, Layout.US);
        T("+LShift +LAlt +I",
            "+Mask -Mask -LShift -LAlt '\u02C6' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +N",
            "+Mask -Mask -LShift -LAlt '\u02DC' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +U",
            "+Mask -Mask -LShift -LAlt '\u00A8' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +Oem1",
            "+Mask -Mask -LShift -LAlt '\u00DA' +LShift +LAlt +Mask -Mask",
            null,
            Layout.US);
        T("+LShift +LAlt +Space", "pass", null, Layout.US);

        // Swiss German and French
        T("+LAlt +G", "+Mask -Mask -LAlt '@' +LAlt +Mask -Mask", null, Layout.SwissGerman);
        T("+LShift +LAlt +7",
            "+Mask -Mask -LShift -LAlt '\\' +LShift +LAlt +Mask -Mask",
            null,
            Layout.SwissGerman);
        T("+LAlt +X", "pass", null, Layout.SwissGerman);
        T("+LShift +LAlt +X", "pass", null, Layout.SwissGerman);
        string[] swiss =
        {
            "G@", "3#", "7|", "5[", "6]", "8{", "9}", "N~", "E\u20AC", "0\u2260"
        };
        foreach (string p in swiss)
            T("+LAlt +" + p[0],
                "+Mask -Mask -LAlt '" + p[1] + "' +LAlt +Mask -Mask",
                null,
                Layout.SwissGerman);
        T("+LAlt +5", "+Mask -Mask -LAlt '{' +LAlt +Mask -Mask", null, Layout.French);
        T("+LShift +LAlt +Oem4",
            "+Mask -Mask -LShift -LAlt ']' +LShift +LAlt +Mask -Mask",
            null,
            Layout.French);
        T("+LAlt +X", "pass", null, Layout.French);
        T("+LAlt +Oem4", "+Mask -Mask -LAlt '}' +LAlt +Mask -Mask", null, Layout.French);
        T("+LAlt +N", "+Mask -Mask -LAlt '~' +LAlt +Mask -Mask", null, Layout.French);
        T("+LShift +LAlt +5",
            "+Mask -Mask -LShift -LAlt '[' +LShift +LAlt +Mask -Mask",
            null,
            Layout.French);
        T("+LShift +LAlt +L",
            "+Mask -Mask -LShift -LAlt '|' +LShift +LAlt +Mask -Mask",
            null,
            Layout.French);
        T("+LShift +LAlt +Oem2",
            "+Mask -Mask -LShift -LAlt '\\' +LShift +LAlt +Mask -Mask",
            null,
            Layout.French);
        T("+LShift +LAlt +X", "pass", null, Layout.French);

        // top row
        string[] row =
        {
            "BrightnessDown", "BrightnessUp", "+LWin +Tab -Tab -LWin", "+LWin +S -S -LWin",
            "+LWin +H -H -LWin", "+LWin +N -N -LWin", "+Prev -Prev", "+Play -Play",
            "+Next -Next", "+Mute -Mute", "+VolDown -VolDown", "+VolUp -VolUp"
        };
        for (int n = 1; n <= 12; n++)
        {
            T("+F" + n, row[n - 1]);
            T("+F" + n, "pass", null, Layout.German, true);
            T("+RWin +F" + n, "pass");
            T("+F" + n, "pass", s => s.MediaFirst = false);
            T("+RWin +F" + n, row[n - 1], s => s.MediaFirst = false);
            T("+F" + n + " +F" + n, n > 2 && n < 11 ? "block" : row[n - 1]);
            T("+LShift +F" + n, "pass");
        }
        T("+F5", row[4], s => s.GameFKeys = false, Layout.German, true);

        // the Fn substitute
        T("+RWin", "block");
        T("+RWin -RWin", "block");
        T("+Caps", "block", s => s.Fn = FnKey.CapsLock);
        T("+Caps", "pass");
        T("+RWin", "+LCtrl", s => s.Fn = FnKey.CapsLock);
        string[] fnKeys =
        {
            "Left Home", "Right End", "Up PgUp", "Down PgDn", "Back Del", "Enter Ins"
        };
        foreach (string p in fnKeys)
        {
            string[] q = p.Split(' ');
            T("+RWin +" + q[0], "+" + q[1] + " -" + q[1]);
        }
        T("+RWin +X", "pass");
        T("+RWin +Left -Left", "block");
        {
            Settings s = new Settings();
            Engine e = new Engine(s);
            Play(e, "+RWin");
            Check.Is("Fn held", e.FnHeld);

            s.Fn = FnKey.None;
            Check.Same("Fn up after the setting changed", Play(e, "-RWin"), "block");
            Check.Is("Fn released", !e.FnHeld);
        }

        // number pad
        string pad = "52:Num0 4F:Num1 50:Num2 51:Num3 4B:Num4 4C:Num5 4D:Num6 "
            + "47:Num7 48:Num8 49:Num9 53:Num.";
        foreach (string p in pad.Split(' '))
        {
            string[] q = p.Split(':');
            T("+Home@" + q[0], "+" + q[1]);
            T("+Home@" + q[0] + " -Home@" + q[0], "-" + q[1]);
        }
        T("+Home@47 +Home@47", "+Num7");
        T("-Home@47", "block");
        T("+Home@47e", "pass");
        T("+Home@47", "pass", s => s.MacNumpad = false);
        T("+NumLock", "+Esc -Esc");
        T("-NumLock", "block");
        T("+NumLock", "pass", s => s.MacNumpad = false);
        T("+NecEqual", "'='");
        T("-NecEqual", "block");
        T("+Clear@59", "'='");
        T("+Clear", "pass");

        // ^ and <
        T("+Oem5", "+Oem102", s => s.SwapCaretAngle = true);
        T("+Oem102", "+Oem5", s => s.SwapCaretAngle = true);
        T("+Oem5 -Oem5", "-Oem102", s => s.SwapCaretAngle = true);
        T("+X", "pass", s => s.SwapCaretAngle = true);
        T("+Oem5", "pass");

        // more of Apple's shortcuts
        T("+LWin +LShift +Z", "-LShift +Y -Y +LShift");
        T("+LWin +Z", "pass");
        T("+LWin +G", "-LCtrl +F3 -F3 +LCtrl");
        T("+LWin +LShift +G", "-LCtrl +F3 -F3 +LCtrl");
        T("+LWin +H", "Minimize");
        T("+LWin +H +H", "block");
        T("+LWin +LAlt +H", "HideOthers");
        T("+LWin +LShift +H", "pass");
        T("+LWin +LAlt +Esc",
            "+Mask -Mask -LAlt +LShift +Esc -Esc -LShift +LAlt +Mask -Mask");
        T("+LWin +LAlt +Esc +Esc", "block");
        T("+LWin +Esc", "pass");
        T("+LCtrl +LWin +F",
            "+Mask -Mask -LWin -LCtrl +F11 -F11 +LWin +LCtrl +Mask -Mask");
        T("+LCtrl +LWin +F +F", "block");
        T("+LCtrl +LWin +Space", "-LCtrl +Period -Period +LCtrl");
        T("+LCtrl +LWin +Space +Space", "block");
        T("+LCtrl +LWin +X", "pass");
        T("+LCtrl +LWin +Q", "+Mask -Mask Lock");
        T("+LCtrl +LWin +F", "pass", s => s.MacShortcuts = false);
        T("+LCtrl +LWin +F", "-LCtrl +F11 -F11 +LCtrl", s => s.ControlIsWin = false);
        T("+LWin +Back",
            "-LCtrl +LShift +Home -Home -LShift +LCtrl -LCtrl +Back -Back +LCtrl");
        T("+LWin +Back +Back",
            "-LCtrl +LShift +Home -Home -LShift +LCtrl -LCtrl +Back -Back +LCtrl");
        T("+LWin +LAlt +Back", "pass");
        T("+LWin +Back", "-LCtrl +Del -Del +LCtrl", null, Layout.German, false, Place.Files);
        T("+LWin +Back +Back", "block", null, Layout.German, false, Place.Files);
        T("+LWin +LAlt +Back",
            "+Mask -Mask -LCtrl -LAlt +LShift +Del -Del -LShift +LCtrl +LAlt +Mask -Mask",
            null,
            Layout.German,
            false,
            Place.Files);
        T("+LWin +I",
            "-LCtrl +LAlt +Enter -Enter -LAlt +LCtrl",
            null,
            Layout.German,
            false,
            Place.Files);
        T("+LWin +I +I", "block", null, Layout.German, false, Place.Files);
        T("+LWin +I", "pass");
        T("+LWin +LShift +I", "pass", null, Layout.German, false, Place.Files);
        T("+LWin +Up",
            "-LCtrl +LAlt +Up -Up -LAlt +LCtrl",
            null,
            Layout.German,
            false,
            Place.Files);
        T("+LWin +Down",
            "-LCtrl +Enter -Enter +LCtrl",
            null,
            Layout.German,
            false,
            Place.Files);
        T("+LWin +Down +Down", "block", null, Layout.German, false, Place.Files);
        T("+LWin +Up", "+Home -Home");
        T("+LWin +Down", "+End -End", null, Layout.German, false, Place.Browser);
        T("+LWin +LShift +G",
            "-LShift +L -L +LShift",
            null,
            Layout.German,
            false,
            Place.Files);
        T("+LWin +LShift +G +G", "block", null, Layout.German, false, Place.Files);
        // Ö, Ä
        T("+LWin +Oem3@27",
            "-LCtrl +LAlt +Left -Left -LAlt +LCtrl",
            null,
            Layout.German,
            false,
            Place.Browser);
        T("+LWin +Oem7@28",
            "-LCtrl +LAlt +Right -Right -LAlt +LCtrl",
            null,
            Layout.German,
            false,
            Place.Files);
        // [ ]; Shift: previous tab
        T("+LWin +Oem4@1A",
            "-LCtrl +LAlt +Left -Left -LAlt +LCtrl",
            null,
            Layout.US,
            false,
            Place.Browser);
        T("+LWin +LShift +Oem4@1A", "+Tab -Tab", null, Layout.US, false, Place.Browser);
        T("+LWin +LShift +Oem6@1B",
            "-LShift +Tab -Tab +LShift",
            null,
            Layout.US,
            false,
            Place.Browser);
        T("+LWin +Oem6@1B",
            "-LCtrl +LAlt +Right -Right -LAlt +LCtrl",
            null,
            Layout.UK,
            false,
            Place.Files);
        // Cmd++ zooms; Cmd+Ö elsewhere is Ctrl+Ö
        T("+LWin +OemPlus@1B", "pass", null, Layout.German, false, Place.Browser);
        T("+LWin +Oem3@27", "pass");
        T("+LWin +LShift +Z", "pass", s => s.MacShortcuts = false);
        T("+LWin +Back", "pass", s => s.MacShortcuts = false);
        T("+LAlt +Up", "+Mask -Mask -LAlt +LCtrl +Up -Up -LCtrl +LAlt +Mask -Mask");
        T("+LShift +LAlt +Down",
            "+Mask -Mask -LAlt +LCtrl +Down -Down -LCtrl +LAlt +Mask -Mask");
        int asked = 0;
        Engine e2 = new Engine(new Settings())
        {
            Where = () =>
            {
                asked++;
                return Place.Files;
            }
        };
        Play(e2, "+LWin +C");
        Check.Same("the window in front is only asked when needed", asked, 0);

        // reset lets go of everything
        {
            Engine e = new Engine(new Settings());
            Play(e, "+LWin +Home@47");
            List<Out> o = new List<Out>();
            e.Reset(o);
            Check.Same("reset", Text(o), "-LCtrl -Num7");
            Check.Same("after reset", Play(e, "+C"), "pass");
        }
        {
            Engine e = new Engine(new Settings());
            e.Layout = Layout.US;
            Play(e, "+LAlt +E -E -LAlt");
            e.Reset(new List<Out>());
            Check.Same("no accent after reset", Play(e, "+E"), "pass");
        }
        NothingSticks();
    }

    // Random typing with random settings: once every key is up, Windows must not believe any
    // key is still down.
    static void NothingSticks()
    {
        int[] keys =
        {
            VK.LWin, VK.RWin, VK.LCtrl, VK.RCtrl, VK.LAlt, VK.RAlt, VK.LShift, VK.RShift,
            VK.Tab, VK.Space, VK.Left, VK.Up, VK.Back, VK.Caps, VK.Oem5, VK.Oem102, VK.F1,
            VK.F1 + 2, VK.F12, VK.Home, VK.NumLock, 'Q', 'M', 'L', '7', '4'
        };
        Random r = new Random(1);
        int stuck = 0;
        string first = "";
        for (int round = 0; round < 6000; round++)
        {
            Settings s = new Settings
            {
                Cmd = (CmdMode)r.Next(2),
                Fn = (FnKey)r.Next(3),
                MediaFirst = r.Next(2) == 0,
                GameFKeys = r.Next(2) == 0,
                TextNavigation = r.Next(2) == 0,
                MacOptionChars = r.Next(2) == 0,
                SwapCaretAngle = r.Next(2) == 0,
                ControlIsWin = r.Next(2) == 0,
                MacNumpad = r.Next(2) == 0
            };
            Engine e = new Engine(s)
            {
                Layout = (Layout)r.Next(6),
                FullScreen = r.Next(2) == 0
            };
            HashSet<int> windows = new HashSet<int>(), fingers = new HashSet<int>();
            string log = "";
            Action<int, bool> press = delegate(int k, bool down)
            {
                List<Out> o = new List<Out>();
                bool block = e.Process(k, k == VK.Home ? 0x47 : 0, down, o);
                log += (down ? " +" : " -") + Name(k);
                foreach (Out x in o)
                {
                    if (x.Kind != OutKind.Key) continue;
                    if (x.Down) windows.Add(x.Vk);
                    else windows.Remove(x.Vk);
                }
                if (!block)
                {
                    if (down) windows.Add(k);
                    else windows.Remove(k);
                }
                if (down) fingers.Add(k);
                else fingers.Remove(k);
            };

            for (int i = 0; i < 30; i++)
            {
                int k = keys[r.Next(keys.Length)];
                press(k, !fingers.Contains(k) || r.Next(4) == 0);
            }
            foreach (int k in fingers.ToArray()) press(k, false);
            if (windows.Count > 0 && stuck++ == 0)
                first = string.Join(",", windows.Select(Name).ToArray()) + " after" + log;
        }
        Check.Is("no key sticks; " + stuck + " of 6000 did, first " + first, stuck == 0);
    }
}
