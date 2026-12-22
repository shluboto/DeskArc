// Key remapping. Keys are written by name; "+" is down, "-" is up. The result lists what
// Windows gets instead, or "pass".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MagicBridge;
using Xunit;

// T(keys, want, ...) is one check; it reads as a table, so it keeps its short name.
public class EngineTests
{
    static readonly Dictionary<string, int> ids = typeof(VK)
        .GetFields()
        .ToDictionary(field => field.Name, field => (int)field.GetValue(null));

    static string Name(int vk)
    {
        foreach (var pair in ids) if (pair.Value == vk) return pair.Key;

        return vk >= 0x60 && vk <= 0x69 ? "Num" + (vk - 0x60)
            : vk == 0x6E ? "Num."
            : vk > VK.F1 && vk < VK.F12 ? "F" + (vk - VK.F1 + 1)
            : ((char)vk).ToString();
    }

    static int Id(string name)
    {
        int vk;

        return ids.TryGetValue(name, out vk) ? vk
            : name[0] == 'F' && name.Length > 1 ? VK.F1 + int.Parse(name.Substring(1)) - 1
            : name[0];
    }

    static string Text(List<Out> output)
    {
        var words = output
            .Select(item => Word(item))
            .Where(word => word != null)
            .ToArray();

        return string.Join(" ", words);
    }

    // One output event as the checks write it; null for a character's key-up.
    static string Word(Out item)
    {
        if (item.Kind == OutKind.Action) return item.Action.ToString();
        if (item.Kind == OutKind.Char) return item.Down ? "'" + item.Character + "'" : null;

        return (item.Down ? "+" : "-") + Name(item.Vk);
    }

    // Plays "+LWin +C" and returns the answer to the last key. "@52" gives a key's scan code,
    // "e" marks it as extended.
    static string Play(Engine engine, string keys)
    {
        string last = "";
        foreach (string key in keys.Split(' '))
        {
            string[] parts = key.Substring(1).Split('@');
            engine.Extended = parts.Length > 1 && parts[1].EndsWith("e");
            int scan = parts.Length > 1 ? Convert.ToInt32(parts[1].TrimEnd('e'), 16) : 0;
            List<Out> output = new List<Out>();
            bool block = engine.Process(Id(parts[0]), scan, key[0] == '+', output);
            string text = Text(output);
            last = block
                ? (text == "" ? "block" : text)
                : (text == "" ? "pass" : "pass " + text);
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
        Settings settings = new Settings();
        if (set != null) set(settings);
        Engine engine = new Engine(settings)
        {
            Layout = layout,
            FullScreen = full,
            CapsLock = caps,
            Where = () => where
        };

        // The keys are part of both sides, so a failure shows which check it was.
        string label = keys + " in " + where + ": ";
        Assert.Equal(label + want, label + Play(engine, keys));
    }

    [Fact]
    public void CmdActsAsCtrl()
    {
        T("+C", "pass");
        T("+C -C", "pass");
        T("+LWin", "+LCtrl");
        T("+LWin +LWin", "block");
        T("+LWin +C", "pass");
        T("+LWin -LWin", "-LCtrl");
        T("+LWin +RWin -RWin", "block", settings => settings.Fn = FnKey.None);
        T("-LWin", "pass");
        T("+LWin", "pass", settings => settings.Cmd = CmdMode.Windows);
        T("+LWin -LWin", "pass", settings => settings.Cmd = CmdMode.Windows);
    }

    [Fact]
    public void CmdTabSwitchesWindows()
    {
        T("+LWin +Tab", "-LCtrl +LAlt +Tab -Tab");
        T("+LWin +Tab +Tab", "+Tab -Tab");
        T("+LWin +Tab +Left", "pass");
        T("+LWin +Tab -LWin", "-LAlt");
        T("+LWin +Tab +LAlt", "block");
        T("+LWin +Tab +LAlt", "block", null, Layout.Other);
        T("+LWin +Tab +LAlt -LAlt", "block", null, Layout.Other);
        T("+LWin +Tab +LAlt -LWin", "block", null, Layout.Other);
        T("+LWin +Tab +LCtrl -LWin",
            "-LAlt +LCtrl",
            settings => settings.ControlIsWin = false);
        T("+LWin +Tab +LCtrl", "block", settings => settings.ControlIsWin = false);
        T("+LAlt +LWin +Tab -LWin", "block");
        T("+LAlt +LWin +Tab", "-LCtrl +Tab -Tab");
    }

    [Fact]
    public void CmdShortcuts()
    {
        T("+LWin +Space", "-LCtrl +LWin +S -S -LWin +LCtrl");
        T("+LWin +Space +Space", "block");
        T("+LWin +Q", "-LCtrl +LAlt +F4 -F4 -LAlt +LCtrl");
        T("+LWin +Q +Q", "block");
        T("+LWin +M", "Minimize");
        T("+LWin +M +M", "block");
        T("+LCtrl +LWin +Q", "+Mask -Mask Lock", settings => settings.ControlIsWin = false);
        T("+LCtrl +LWin +Q +Q", "block", settings => settings.ControlIsWin = false);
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
        T("+LWin +Left", "pass", settings => settings.TextNavigation = false);
    }

    [Fact]
    public void ControlActsAsTheWindowsKey()
    {
        T("+LCtrl", "+LWin");
        T("+LCtrl +LCtrl", "block");
        T("+LCtrl -LCtrl", "-LWin");
        // -LCtrl: its down went past us
        T("-LCtrl", "pass");
        T("+LCtrl +LWin +Left", "pass");
        T("+LCtrl", "pass", settings => settings.ControlIsWin = false);
        T("+LCtrl -LCtrl", "pass", settings => settings.ControlIsWin = false);
        T("+LCtrl +LWin -LCtrl", "block", settings => settings.ControlIsWin = false);
        T("+LCtrl +LWin", "block", settings => settings.ControlIsWin = false);
        T("+LCtrl +LWin -LWin", "block", settings => settings.ControlIsWin = false);
    }

    [Fact]
    public void ControlTabSwitchesTabs()
    {
        T("+LCtrl +Tab", "+Mask -Mask -LWin +LCtrl +Tab -Tab");
        T("+LCtrl +Tab -Tab", "block");
        T("+LCtrl +Tab -Tab +Tab", "+Tab -Tab");
        T("+LCtrl +Tab -Tab -LCtrl", "-LCtrl");
        T("+LCtrl +Tab -Tab -LCtrl +LCtrl", "+LWin");
        T("+LCtrl +LShift +Tab", "+Mask -Mask -LWin +LCtrl +Tab -Tab");
        T("+LCtrl +Tab -Tab +LWin -LCtrl", "block");
        T("+LCtrl +Tab -Tab +LWin -LWin", "-LCtrl");
        T("+LCtrl +Tab -Tab +LWin -LWin +Tab", "+LCtrl +Tab -Tab");
        T("+LCtrl +LWin +Tab", "pass");
        T("+LCtrl +LAlt +Tab", "pass");
        T("+LCtrl +Tab", "pass", settings => settings.ControlIsWin = false);
        T("+LCtrl +Tab", "pass", settings => settings.MacShortcuts = false);
    }

    [Fact]
    public void OptionTypesTheMacCharacters()
    {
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
        T("+LAlt +Left", "pass", settings => settings.TextNavigation = false);
        T("+RCtrl +LAlt +Left", "pass");
        string[] german =
        {
            "L@", "E\u20AC", "5[", "6]", "7|", "8{", "9}", "0\u2260", "2\u201C",
            "G\u00A9", "R\u00AE", "M\u00B5", "P\u03C0"
        };
        foreach (string pair in german)
            T("+LAlt +" + pair[0], "+Mask -Mask -LAlt '" + pair[1] + "' +LAlt +Mask -Mask");

        T("+LAlt +Oem5", "+Mask -Mask -LAlt '\u201E' +LAlt +Mask -Mask");
        T("+LAlt +Minus", "+Mask -Mask -LAlt '\u2013' +LAlt +Mask -Mask");
        T("+LAlt +Period", "+Mask -Mask -LAlt '\u2026' +LAlt +Mask -Mask");
        T("+LShift +LAlt +7", "+Mask -Mask -LShift -LAlt '\\' +LShift +LAlt +Mask -Mask");
        T("+LShift +LAlt +2", "+Mask -Mask -LShift -LAlt '\u201D' +LShift +LAlt +Mask -Mask");
        T("+LShift +LAlt +Minus",
            "+Mask -Mask -LShift -LAlt '\u2014' +LShift +LAlt +Mask -Mask");
        T("+LAlt +E", "+Mask -Mask -LAlt '\u20AC' +LAlt +Mask -Mask");
        T("+LAlt +L", "pass", null, Layout.Other);
        T("+LAlt +F4", "pass");
    }

    [Fact]
    public void GermanOptionLayer()
    {
        OptionTypes(
            Layout.German,
            "1 \u00A1 \u00AC",
            "3 \u00B6 #",
            "A \u00E5 \u00C5",
            "C \u00E7 \u00C7",
            "Y \u00A5 \u2021",
            "Z \u03A9 \u02C7",
            "X \u2248 \u00D9",
            "Oem3 \u0153 \u0152",
            "Oem7 \u00E6 \u00C6",
            "Oem2 \u2018 \u2019",
            "Oem6 ' \u02DA",
            "Oem102 \u2264 \u2265");
        AccentJoins(Layout.German, "N", "N", "\u00F1");
        AccentJoins(Layout.German, "N", "Space", "~");
        AccentJoins(Layout.German, "U", "E", "\u00EB");
        T("+LAlt +N -N -LAlt +LShift +7", "pass -LShift '~' +LShift");
        T("+LAlt +N -N -LAlt +Enter", "pass '~'");
        T("+LShift +LAlt +6 -6 -LAlt -LShift +E", "'\u00EA'");
        T("+LShift +LAlt +OemPlus", "pass");
    }

    [Fact]
    public void UsAndUkOptionLayersAndAccents()
    {
        string[] us = { "G\u00A9", "2\u2122", "3\u00A3", "O\u00F8", "S\u00DF", "5\u221E" };
        foreach (string pair in us)
        {
            T("+LAlt +" + pair[0],
                "+Mask -Mask -LAlt '" + pair[1] + "' +LAlt +Mask -Mask",
                null,
                Layout.US);
        }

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
        T("+LAlt +Oem3 -Oem3 -LAlt +A", "'\u00E0'", null, Layout.US);
        T("+LAlt +E -E -LAlt +X", "pass '\u00B4'", null, Layout.US);
        foreach (string pair in new string[] { "I\u00EE", "A\u00E2" })
            T("+LAlt +I -I -LAlt +" + pair[0], "'" + pair[1] + "'", null, Layout.US);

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
    }

    // Each entry: a key, what it types with Option and what with Shift and Option.
    static void OptionTypes(Layout layout, params string[] entries)
    {
        foreach (string entry in entries)
        {
            string[] parts = entry.Split(' ');
            T("+LAlt +" + parts[0],
                "+Mask -Mask -LAlt '" + parts[1] + "' +LAlt +Mask -Mask",
                null,
                layout);
            T("+LShift +LAlt +" + parts[0],
                "+Mask -Mask -LShift -LAlt '" + parts[2] + "' +LShift +LAlt +Mask -Mask",
                null,
                layout);
        }
    }

    // Option+key, then the letter it joins.
    static void AccentJoins(Layout layout, string accentKey, string letter, string joined)
    {
        T("+LAlt +" + accentKey, "+Mask -Mask", null, layout);
        T("+LAlt +" + accentKey + " -" + accentKey + " -LAlt +" + letter,
            "'" + joined + "'",
            null,
            layout);
    }

    [Fact]
    public void UkOptionLayerDiffersFromTheUsOne()
    {
        OptionTypes(
            Layout.UK,
            "2 \u20AC \u2122",
            "3 # \u2039",
            "R \u00AE \u00C2",
            "Z \u03A9 \u00DB",
            "Oem3 \u00E6 \u00C6",
            "Oem7 \u00AB \u00BB");
        AccentJoins(Layout.UK, "Oem8", "A", "\u00E0");
        AccentJoins(Layout.UK, "N", "N", "\u00F1");
        AccentJoins(Layout.UK, "N", "Space", "~");
        AccentJoins(Layout.UK, "I", "Space", "^");
        AccentJoins(Layout.US, "N", "Space", "\u02DC");
        AccentJoins(Layout.US, "I", "Space", "\u02C6");
    }

    [Fact]
    public void SwissGermanOptionLayer()
    {
        OptionTypes(
            Layout.SwissGerman,
            "G @ \u201A",
            "2 \u201C \u201D",
            "3 # \u2039",
            "5 [ [",
            "6 ] ]",
            "7 | \\",
            "8 { \u00D2",
            "9 } \u00D4",
            "0 \u2260 \u00DA",
            "E \u20AC \u00CB",
            "Y \u00A5 \u0178",
            "Oem8 \u00B6 \u2022",
            "Minus \u2013 \u2014");
        AccentJoins(Layout.SwissGerman, "N", "N", "\u00F1");
        AccentJoins(Layout.SwissGerman, "N", "Space", "~");
        AccentJoins(Layout.SwissGerman, "Oem6", "E", "\u00E9");
        T("+LAlt +N -N -LAlt +Oem2", "pass '~'", null, Layout.SwissGerman);
        T("+LShift +LAlt +C", "pass", null, Layout.SwissGerman);
    }

    [Fact]
    public void FrenchOptionLayer()
    {
        OptionTypes(
            Layout.French,
            "5 { [",
            "Oem4 } ]",
            "Oem5 @ #",
            "L \u00AC |",
            "Oem2 \u00F7 \\",
            "Oem1 \u20AC \u00A5",
            "A \u00E6 \u00C6",
            "Q \u2021 \u03A9",
            "M \u00B5 \u00D3",
            "Oem8 \u2260 \u00B1");
        AccentJoins(Layout.French, "N", "O", "\u00F5");
        AccentJoins(Layout.French, "N", "Space", "~");
        T("+LShift +LAlt +1 -1 -LAlt -LShift +E", "'\u00E9'", null, Layout.French);
        T("+LAlt +1", "pass", null, Layout.French);
    }

    // One key of each layout that a wrong table would get wrong.
    [Fact]
    public void OtherOptionLayers()
    {
        OptionTypes(Layout.SwissFrench, "G @ \u201A", "Oem8 \u00B6 \u2022");
        OptionTypes(Layout.Belgian, "5 { [", "Oem5 @ #");
        OptionTypes(Layout.Italian, "Oem3 @ \u00C7", "Oem1 [ {", "OemPlus ] }");
        OptionTypes(Layout.Spanish, "2 @ \u02DD", "Oem7 { \u00AB", "Oem2 } \u00BB");
        OptionTypes(Layout.Portuguese, "2 @ \uFB01", "8 [ {", "9 ] }");
        OptionTypes(Layout.Danish, "Oem2 @ \u00BA", "8 [ {", "9 ] }");
        OptionTypes(Layout.Norwegian, "8 [ {", "9 ] }", "7 | \\");
        OptionTypes(Layout.Swedish, "2 @ \u201D", "7 | \\", "8 [ {");
        OptionTypes(Layout.Finnish, "2 @ \u201D", "7 | \\", "8 [ {");
        T("+LAlt +Q", "+Mask -Mask -LAlt '@' +LAlt +Mask -Mask", null, Layout.LatinAmerican);
        T("+LAlt +Oem7", "+Mask -Mask -LAlt '~' +LAlt +Mask -Mask", null, Layout.Brazilian);
        AccentJoins(Layout.Italian, "N", "Space", "\u02DC");
        AccentJoins(Layout.Swedish, "Oem1", "Space", "~");
    }

    // A Mac has these on a key that types something else on Windows.
    [Fact]
    public void CharactersWindowsHasOnAltGrStay()
    {
        T("+LAlt +2", "+Mask -Mask -LAlt '@' +LAlt +Mask -Mask", null, Layout.Norwegian);
        T("+LAlt +4", "+Mask -Mask -LAlt '$' +LAlt +Mask -Mask", null, Layout.Norwegian);
        AccentJoins(Layout.Norwegian, "Oem4", "E", "\u00E9");
        AccentJoins(Layout.French, "Oem7", "Space", "`");
        AccentJoins(Layout.Belgian, "Oem7", "Space", "`");
        foreach (Layout nordic in new[] { Layout.Danish, Layout.Swedish, Layout.Finnish })
            T("+LAlt +E", "+Mask -Mask -LAlt '\u20AC' +LAlt +Mask -Mask", null, nordic);
    }

    [Fact]
    public void TopRowKeys()
    {
        string[] row =
        {
            "BrightnessDown", "BrightnessUp", "+LWin +Tab -Tab -LWin", "+LWin +S -S -LWin",
            "+LWin +H -H -LWin", "+LWin +N -N -LWin", "+Prev -Prev", "+Play -Play",
            "+Next -Next", "+Mute -Mute", "+VolDown -VolDown", "+VolUp -VolUp"
        };
        for (int number = 1; number <= 12; number++)
        {
            string key = "+F" + number;
            T(key, row[number - 1]);
            T(key, "pass", null, Layout.German, true);
            T("+RWin " + key, "pass");
            T(key, "pass", settings => settings.MediaFirst = false);
            T("+RWin " + key, row[number - 1], settings => settings.MediaFirst = false);
            T(key + " " + key, number > 2 && number < 11 ? "block" : row[number - 1]);
            T("+LShift " + key, "pass");
        }

        T("+F5", row[4], settings => settings.GameFKeys = false, Layout.German, true);
    }

    [Fact]
    public void FnSubstitute()
    {
        T("+RWin", "block");
        T("+RWin -RWin", "block");
        T("+Caps", "block", settings => settings.Fn = FnKey.CapsLock);
        T("+Caps", "pass");
        T("+RWin", "+LCtrl", settings => settings.Fn = FnKey.CapsLock);
        string[] fnKeys =
        {
            "Left Home", "Right End", "Up PgUp", "Down PgDn", "Back Del", "Enter Ins"
        };
        foreach (string pair in fnKeys)
        {
            string[] keys = pair.Split(' ');
            T("+RWin +" + keys[0], "+" + keys[1] + " -" + keys[1]);
        }

        T("+RWin +X", "pass");
        T("+RWin +Left -Left", "block");
    }

    [Fact]
    public void FnLetsGoAfterTheSettingChanged()
    {
        Settings settings = new Settings();
        Engine engine = new Engine(settings);
        Play(engine, "+RWin");
        Assert.True(engine.FnHeld);

        settings.Fn = FnKey.None;
        string answer = Play(engine, "-RWin");

        Assert.Equal("block", answer);
        Assert.False(engine.FnHeld);
    }

    [Fact]
    public void NumberPad()
    {
        string pad = "52:Num0 4F:Num1 50:Num2 51:Num3 4B:Num4 4C:Num5 4D:Num6 "
            + "47:Num7 48:Num8 49:Num9 53:Num.";
        foreach (string pair in pad.Split(' '))
        {
            string[] parts = pair.Split(':');
            string scan = parts[0];
            string digit = parts[1];
            T("+Home@" + scan, "+" + digit);
            T("+Home@" + scan + " -Home@" + scan, "-" + digit);
        }

        T("+Home@47 +Home@47", "+Num7");
        T("-Home@47", "block");
        T("+Home@47e", "pass");
        T("+Home@47", "pass", settings => settings.MacNumpad = false);
        T("+NumLock", "+Esc -Esc");
        T("-NumLock", "block");
        T("+NumLock", "pass", settings => settings.MacNumpad = false);
        T("+NecEqual", "'='");
        T("-NecEqual", "block");
        T("+Clear@59", "'='");
        T("+Clear", "pass");
    }

    [Fact]
    public void CaretAndAngleBracketSwap()
    {
        T("+Oem5", "+Oem102", settings => settings.SwapCaretAngle = true);
        T("+Oem102", "+Oem5", settings => settings.SwapCaretAngle = true);
        T("+Oem5 -Oem5", "-Oem102", settings => settings.SwapCaretAngle = true);
        T("+X", "pass", settings => settings.SwapCaretAngle = true);
        T("+Oem5", "pass");
    }

    [Fact]
    public void MoreOfApplesShortcuts()
    {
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
        T("+LCtrl +LWin +F", "pass", settings => settings.MacShortcuts = false);
        T("+LCtrl +LWin +F",
            "-LCtrl +F11 -F11 +LCtrl",
            settings => settings.ControlIsWin = false);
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
        T("+LWin +LShift +Z", "pass", settings => settings.MacShortcuts = false);
        T("+LWin +Back", "pass", settings => settings.MacShortcuts = false);
        T("+LAlt +Up", "+Mask -Mask -LAlt +LCtrl +Up -Up -LCtrl +LAlt +Mask -Mask");
        T("+LShift +LAlt +Down",
            "+Mask -Mask -LAlt +LCtrl +Down -Down -LCtrl +LAlt +Mask -Mask");
    }

    [Fact]
    public void TheWindowInFrontIsOnlyAskedWhenNeeded()
    {
        int asked = 0;
        Engine counting = new Engine(new Settings())
        {
            Where = () =>
            {
                asked++;

                return Place.Files;
            }
        };

        Play(counting, "+LWin +C");

        Assert.Equal(0, asked);
    }

    [Fact]
    public void ResetLetsGoOfEverything()
    {
        Engine engine = new Engine(new Settings());
        Play(engine, "+LWin +Home@47");
        List<Out> output = new List<Out>();

        engine.Reset(output);

        Assert.Equal("-LCtrl -Num7", Text(output));
        Assert.Equal("pass", Play(engine, "+C"));
    }

    [Fact]
    public void ResetForgetsAPendingAccent()
    {
        Engine engine = new Engine(new Settings());
        engine.Layout = Layout.US;
        Play(engine, "+LAlt +E -E -LAlt");

        engine.Reset(new List<Out>());

        Assert.Equal("pass", Play(engine, "+E"));
    }

    // Random typing with random settings: once every key is up, Windows must not believe any
    // key is still down.
    [Fact]
    public void NothingSticks()
    {
        Random random = new Random(1);
        int stuck = 0;
        string first = "";
        for (int round = 0; round < 6000; round++)
        {
            string held = TypeAtRandom(random);
            if (held != null && stuck++ == 0) first = held;
        }

        Assert.True(stuck == 0, stuck + " of 6000 rounds left a key down, first " + first);
    }

    static readonly int[] RandomKeys =
    {
        VK.LWin, VK.RWin, VK.LCtrl, VK.RCtrl, VK.LAlt, VK.RAlt, VK.LShift, VK.RShift,
        VK.Tab, VK.Space, VK.Left, VK.Up, VK.Back, VK.Caps, VK.Oem5, VK.Oem102, VK.F1,
        VK.F1 + 2, VK.F12, VK.Home, VK.NumLock, 'Q', 'M', 'L', '7', '4'
    };

    // One round: random settings, 30 random key events, then every finger up. Returns the
    // keys Windows still believes down and what was typed, or null when none stuck.
    static string TypeAtRandom(Random random)
    {
        Engine engine = new Engine(RandomSettings(random))
        {
            Layout = (Layout)random.Next(6),
            FullScreen = random.Next(2) == 0
        };
        HashSet<int> windows = new HashSet<int>();
        HashSet<int> fingers = new HashSet<int>();
        string log = "";
        Action<int, bool> press = delegate(int vk, bool down)
        {
            List<Out> output = new List<Out>();
            bool block = engine.Process(vk, vk == VK.Home ? 0x47 : 0, down, output);
            log += (down ? " +" : " -") + Name(vk);
            foreach (Out item in output)
            {
                if (item.Kind != OutKind.Key) continue;
                if (item.Down) windows.Add(item.Vk);
                else windows.Remove(item.Vk);
            }

            if (!block)
            {
                if (down) windows.Add(vk);
                else windows.Remove(vk);
            }

            if (down) fingers.Add(vk);
            else fingers.Remove(vk);
        };

        for (int i = 0; i < 30; i++)
        {
            int vk = RandomKeys[random.Next(RandomKeys.Length)];
            press(vk, !fingers.Contains(vk) || random.Next(4) == 0);
        }

        foreach (int vk in fingers.ToArray()) press(vk, false);
        if (windows.Count == 0) return null;

        return string.Join(",", windows.Select(Name).ToArray()) + " after" + log;
    }

    static Settings RandomSettings(Random random)
    {
        return new Settings
        {
            Cmd = (CmdMode)random.Next(2),
            Fn = (FnKey)random.Next(3),
            MediaFirst = random.Next(2) == 0,
            GameFKeys = random.Next(2) == 0,
            TextNavigation = random.Next(2) == 0,
            MacOptionChars = random.Next(2) == 0,
            SwapCaretAngle = random.Next(2) == 0,
            ControlIsWin = random.Next(2) == 0,
            MacNumpad = random.Next(2) == 0
        };
    }
}
