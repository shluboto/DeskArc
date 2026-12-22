// Scrolling, the repair reminder, settings, pairing and releases.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MagicBridge;

static class MouseTests
{
    public static void Run()
    {
        Settings settings = new Settings();
        MouseLogic mouse = new MouseLogic(settings);
        Func<MouseMsg, int, int, int, bool, string> play =
            delegate(MouseMsg message, int x, int y, int wheel, bool fn)
        {
            List<MouseOut> output = new List<MouseOut>();
            bool block = mouse.Process(message, x, y, wheel, fn, output);
            var events = output.Select(item => " " + item.Kind + item.Amount).ToArray();

            return (block ? "block" : "pass") + string.Join("", events);
        };

        Check.Same("move", play(MouseMsg.Move, 5, 5, 0, false), "pass");
        Check.Same("other", play(MouseMsg.Other, 0, 0, 0, false), "pass");
        Check.Same("right up alone", play(MouseMsg.RightUp, 0, 0, 0, false), "pass");

        Check.Same("right down", play(MouseMsg.RightDown, 0, 0, 0, false), "block");
        Check.Same("a small move is still a click",
            play(MouseMsg.Move, 1, 2, 0, false),
            "block");
        Check.Same("right click",
            play(MouseMsg.RightUp, 0, 0, 0, false),
            "block RightClick0");

        play(MouseMsg.RightDown, 0, 0, 0, false);

        Check.Same("drag up scrolls", play(MouseMsg.Move, 0, -10, 0, false), "block Wheel60");
        Check.Same("drag right scrolls",
            play(MouseMsg.Move, 10, 0, 0, false),
            "block HWheel60");
        Check.Same("too little", play(MouseMsg.Move, 1, 0, 0, false), "block");
        Check.Same("no click after scrolling",
            play(MouseMsg.RightUp, 0, 0, 0, false),
            "block");
        Check.Same("with Fn", play(MouseMsg.Move, 0, 10, 0, true), "block Wheel-60");
        Check.Same("wheel", play(MouseMsg.Wheel, 0, 0, 120, false), "pass");

        settings.ReverseScroll = true;

        Check.Same("wheel reversed",
            play(MouseMsg.Wheel, 0, 0, 120, false),
            "block Wheel-120");
        Check.Same("sideways reversed",
            play(MouseMsg.HWheel, 0, 0, 120, false),
            "block HWheel-120");
        Check.Same("drag reversed", play(MouseMsg.Move, 0, 10, 0, true), "block Wheel60");

        settings.RightDragScroll = false;

        Check.Same("switched off", play(MouseMsg.RightDown, 0, 0, 0, false), "pass");
    }
}

static class RepairWatchTests
{
    // connected(ms, calls): whether the mouse is there ms after the repair began, after the
    // PC called it back that often
    static void T(
        string want,
        Func<int, int, bool> connected,
        Func<int, bool> switching = null,
        Func<int, bool> paired = null)
    {
        int elapsed = 0;
        int asked = 0;
        int calls = 0;

        string result = RepairWatch.Run(
            () => paired == null || paired(elapsed),
            () => connected(elapsed, calls),
            () => switching != null && switching(elapsed),
            ms => elapsed += ms,
            () => calls++,
            () => asked++);

        Check.Same("repair", result + "|asked " + asked, want);
    }

    public static void Run()
    {
        T("mouse stayed connected|asked 0", (ms, calls) => true);
        T("mouse reconnected after 0.5 s, called back 1x|asked 0",
            (ms, calls) => ms < 4000 || calls > 0);
        T("mouse reconnected after 3 s, called back 2x|asked 0",
            (ms, calls) => ms < 4000 || calls > 1);
        T("mouse reconnected after 4 s, called back 2x, asked for a click|asked 1",
            (ms, calls) => ms < 4000 || ms >= 8000);
        T("mouse reconnected after 20 s, called back 2x, asked for a click|asked 1",
            (ms, calls) => ms < 4000 || ms >= 24000);
        T("mouse not back after 180 s|asked 1", (ms, calls) => false);
        T("stopped, the mouse is moving to the other computer|asked 0",
            (ms, calls) => true,
            ms => ms > 1000);
        T("stopped, the mouse is moving to the other computer|asked 0",
            (ms, calls) => false,
            null,
            ms => ms < 1000);
    }
}

static class ConfigTests
{
    public static void Run(string dir)
    {
        Settings settings = Config.Load();
        Check.Is("defaults",
            settings.Enabled && settings.Cmd == CmdMode.Ctrl && Config.MacKey.Length == 0);

        byte[] key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        settings.Enabled = false;
        settings.ReverseScroll = true;
        settings.SwitchKey = "Ctrl+F12";
        settings.Fn = FnKey.CapsLock;
        settings.Cmd = CmdMode.Windows;
        Config.Mac = "192.0.2.7";
        Config.MacKey = key;
        Config.Devices = "4c-57-00-00-00-01";
        Config.Save(settings);
        Config.Devices = "";
        string file = Path.Combine(Config.Dir, "settings.ini");
        Check.Is("the key is not readable on disk",
            !File.ReadAllText(file).Contains(Convert.ToBase64String(key)));

        File.AppendAllText(file, "nonsense\nOldSetting=1\nCmd=What\n");
        Config.Mac = "";
        Config.MacKey = new byte[0];
        settings = Config.Load();
        Check.Is("devices come back", Config.Devices == "4c-57-00-00-00-01");
        Check.Is("settings come back",
            !settings.Enabled
            && settings.ReverseScroll
            && settings.SwitchKey == "Ctrl+F12"
            && Config.Mac == "192.0.2.7"
            && Config.MacKey.SequenceEqual(key));
        Check.Is("hidden settings behave like a Mac",
            settings.Fn == FnKey.RightCommand && settings.Cmd == CmdMode.Ctrl);

        File.WriteAllText(file, "Mac=anna@192.0.2.7\nMacKey=broken\n");
        Config.Mac = "";
        Config.MacKey = new byte[0];
        Config.Load();
        Check.Is("KeyBridge's address and a broken key are ignored",
            Config.Mac == "" && Config.MacKey.Length == 0);

        TakeOver(dir);
    }

    static void TakeOver(string dir)
    {
        string old = Path.Combine(dir, "KeyBridge");
        string now = Path.Combine(dir, "MagicBridge");
        Config.TakeOver(old, now);
        Check.Is("nothing to take over", !Directory.Exists(now));

        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "settings.ini"), "Enabled=False");
        File.WriteAllText(Path.Combine(old, "id_keybridge"), "key");
        Config.TakeOver(old, now);
        Check.Is("settings are taken over, the old key is not",
            File.Exists(Path.Combine(now, "settings.ini"))
            && !File.Exists(Path.Combine(now, "id_keybridge"))
            && !Directory.Exists(old));

        Directory.CreateDirectory(old);
        Config.TakeOver(old, now);
        Check.Is("an existing setup stays", Directory.Exists(old));
        Directory.Delete(old);
    }
}

// Pretend Bluetooth: pairs unless the device is "gone", and connects as told.
class FakeRadio : IRadio
{
    public readonly HashSet<ulong> paired = new HashSet<ulong>();
    public readonly HashSet<ulong> connected = new HashSet<ulong>();
    public readonly HashSet<ulong> gone = new HashSet<ulong>();
    public readonly HashSet<ulong> shy = new HashSet<ulong>();
    public string did = "";

    void Did(string step) { lock (this) did += step + " "; }

    public bool Paired(ulong address) { lock (this) return paired.Contains(address); }

    public bool Connected(ulong address) { lock (this) return connected.Contains(address); }

    public uint Pair(ulong address, Action<string> log)
    {
        Did("pair" + address % 16);
        lock (this)
        {
            if (gone.Contains(address)) return 258;
            paired.Add(address);

            return 0;
        }
    }

    public uint EnableInput(ulong address)
    {
        lock (this) if (!shy.Contains(address)) connected.Add(address);

        return 0;
    }

    public uint Release(ulong address)
    {
        Did("release" + address % 16);
        lock (this)
        {
            connected.Remove(address);

            return paired.Remove(address) ? 0u : 1168u;
        }
    }

    public string Describe(ulong address) { return "device"; }
}

static class PairingTests
{
    public static void Run()
    {
        Check.Same("address", Address.Parse("4c-57-00-00-00-01"), 0x4C5700000001UL);
        Check.Same("join",
            Address.Join(new List<ulong> { 0x4C5700000001UL, 1 }),
            "4c-57-00-00-00-01 00-00-00-00-00-01");
        Check.Same("find all",
            Address.Find("FAILED 4c-57-00-00-00-01 x 80:4a:00:00:00:02", false).Count,
            2);
        string lines = "4c-57-00-00-00-01 a 80-4a-00-00-00-02\n80-4a-00-00-00-02 b";
        Check.Same("find at line starts", Address.Find(lines, true).Count, 2);

        Grab();
        Confirmation();
    }

    static void Grab()
    {
        Action<string> quiet = delegate { };
        Action<int> none = delegate { };
        FakeRadio radio = new FakeRadio();
        Check.Is("a new device",
            Pairing.Grab(radio, 1, 40, quiet, none) && radio.did == "pair1 ");
        Check.Is("already connected",
            Pairing.Grab(radio, 1, 40, quiet, none) && radio.did == "pair1 ");

        radio = new FakeRadio();
        radio.gone.Add(1);
        Check.Is("no answer",
            !Pairing.Grab(radio, 1, 5, quiet, none)
            && radio.did == "pair1 pair1 pair1 pair1 pair1 ");

        radio = new FakeRadio();
        radio.paired.Add(1);
        radio.shy.Add(1);
        Check.Is("an old pairing is replaced",
            !Pairing.Grab(radio, 1, 7, quiet, none) && radio.did == "release1 pair1 ");

        radio = new FakeRadio();
        radio.shy.Add(1);
        string log = "";
        Check.Is("a new pairing is never removed",
            !Pairing.Grab(radio, 1, 40, delegate(string line) { log += line; }, none)
            && radio.did == "pair1 "
            && log.Contains("waiting for it"));
    }

    static void Confirmation()
    {
        byte[] response = Pairing.Confirmation(0x0102, 3, 123456);
        Check.Is("confirm a number",
            response.Length == 48
            && response[0] == 2
            && response[1] == 1
            && response[8] == 3
            && BitConverter.ToInt32(response, 12) == 123456);

        response = Pairing.Confirmation(1, 1, 0);
        Check.Is("old PIN devices",
            Encoding.ASCII.GetString(response, 12, 4) == "0000" && response[28] == 4);
    }
}

static class ReleaseTests
{
    public static void Run()
    {
        const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        byte[] file = Encoding.ASCII.GetBytes("abc");
        Release release = Release.Parse(
            "2.10.0\r\n" + abc.ToUpper() + "  a.exe\n" + abc.Replace('b', 'c') + " b.exe\n");
        string asked = "";
        Check.Is("newer",
            release.NewerThan("2.9.1")
            && !release.NewerThan("2.10.0")
            && !release.NewerThan("3.0.0"));

        byte[] fetched = release.Fetch("a.exe", delegate(string url)
        {
            asked = url;

            return file;
        });

        Check.Is("fetch", fetched == file);
        Check.Same("address",
            asked,
            "https://github.com/shluboto/MagicBridge/releases/download/v2.10.0/a.exe");
        Check.Is("damaged",
            Check.Error(delegate { release.Fetch("b.exe", delegate { return file; }); })
                .Contains("damaged"));
        Check.Is("missing",
            Check.Error(delegate { release.Fetch("c.exe", delegate { return file; }); })
                .Contains("missing"));
        Check.Is("not a version file",
            Check.Error(delegate { Release.Parse("<html>"); }).Contains("can't be read"));

        string path = Path.GetTempFileName();
        File.WriteAllText(path, "abc");
        Check.Is("download", Release.Download(new Uri(path).AbsoluteUri).SequenceEqual(file));
        File.Delete(path);
    }
}

static class HotkeyTests
{
    public static void Run()
    {
        Check.Same("default", Hotkey.Default.ToString(), "F16");
        string[] choices = Hotkey.Choices.Select(hotkey => hotkey.ToString()).ToArray();
        Check.Same("the dropdown", string.Join(" ", choices), "F13 F14 F15 F16 F17 F18 F19");
        string[] texts =
        {
            "F16", "Ctrl+Alt+K", "Ctrl+Win+Alt+Shift+Space", "Win+Num 5",
            "Ctrl+Page Down", "Ctrl+7", "F24", "Ctrl+Key BA"
        };
        foreach (string text in texts)
            Check.Same("round trip " + text, Hotkey.Parse(text).ToString(), text);

        Check.Is("broken text gives F16",
            Hotkey.Parse("Hyper+X").Equals(Hotkey.Default)
            && Hotkey.Parse("Ctrl+Nothing").Equals(Hotkey.Default)
            && Hotkey.Parse(null).Equals(Hotkey.Default));
        Check.Is("modifier values",
            new Hotkey(Hotkey.Ctrl | Hotkey.Alt, 'K').Mods == 3
            && new Hotkey(0xFF, 1).Mods == 15
            && new Hotkey(0, 1).GetHashCode() == 1);
        Problems();
    }

    static void Problems()
    {
        Check.Is("allowed",
            Hotkey.Parse("F13").Problem() == null
            && Hotkey.Parse("Ctrl+Alt+K").Problem() == null
            && Hotkey.Parse("Win+Space").Problem() == null
            && Hotkey.Parse("Ctrl+Shift+C").Problem() == null);
        Check.Is("a plain key",
            Hotkey.Parse("K").Problem().Contains("F13-F19")
            && Hotkey.Parse("Alt+K").Problem().Contains("F13-F19")
            && Hotkey.Parse("F5").Problem() != null);
        Check.Is("a modifier alone",
            new Hotkey(Hotkey.Ctrl, 0x11).Problem().Contains("not only")
            && new Hotkey(0, 0).Problem() != null);
        Check.Is("copy and paste stay",
            Hotkey.Parse("Ctrl+C").Problem().Contains("copying")
            && Hotkey.Parse("Ctrl+V").Problem() != null);
        Check.Is("equal",
            Hotkey.Parse("F16").Equals(Hotkey.Default) && !Hotkey.Parse("F16").Equals("F16"));
    }
}
