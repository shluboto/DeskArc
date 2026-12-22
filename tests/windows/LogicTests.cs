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
        Settings s = new Settings();
        MouseLogic m = new MouseLogic(s);
        Func<MouseMsg, int, int, int, bool, string> p =
            delegate(MouseMsg msg, int x, int y, int wheel, bool fn)
        {
            List<MouseOut> o = new List<MouseOut>();
            bool b = m.Process(msg, x, y, wheel, fn, o);
            return (b ? "block" : "pass")
                + string.Join("", o.Select(q => " " + q.Kind + q.Amount).ToArray());
        };

        Check.Same("move", p(MouseMsg.Move, 5, 5, 0, false), "pass");
        Check.Same("other", p(MouseMsg.Other, 0, 0, 0, false), "pass");
        Check.Same("right up alone", p(MouseMsg.RightUp, 0, 0, 0, false), "pass");

        Check.Same("right down", p(MouseMsg.RightDown, 0, 0, 0, false), "block");
        Check.Same("a small move is still a click", p(MouseMsg.Move, 1, 2, 0, false), "block");
        Check.Same("right click", p(MouseMsg.RightUp, 0, 0, 0, false), "block RightClick0");

        p(MouseMsg.RightDown, 0, 0, 0, false);
        Check.Same("drag up scrolls", p(MouseMsg.Move, 0, -10, 0, false), "block Wheel60");
        Check.Same("drag right scrolls", p(MouseMsg.Move, 10, 0, 0, false), "block HWheel60");
        Check.Same("too little", p(MouseMsg.Move, 1, 0, 0, false), "block");
        Check.Same("no click after scrolling", p(MouseMsg.RightUp, 0, 0, 0, false), "block");
        Check.Same("with Fn", p(MouseMsg.Move, 0, 10, 0, true), "block Wheel-60");
        Check.Same("wheel", p(MouseMsg.Wheel, 0, 0, 120, false), "pass");

        s.ReverseScroll = true;
        Check.Same("wheel reversed", p(MouseMsg.Wheel, 0, 0, 120, false), "block Wheel-120");
        Check.Same("sideways reversed",
            p(MouseMsg.HWheel, 0, 0, 120, false), "block HWheel-120");
        Check.Same("drag reversed", p(MouseMsg.Move, 0, 10, 0, true), "block Wheel60");

        s.RightDragScroll = false;
        Check.Same("switched off", p(MouseMsg.RightDown, 0, 0, 0, false), "pass");
    }
}

static class RepairWatchTests
{
    // connected(t, calls): whether the mouse is there t ms after the repair began, after the
    // PC called it back that often
    static void T(
        string want,
        Func<int, int, bool> connected,
        Func<int, bool> switching = null,
        Func<int, bool> paired = null)
    {
        int t = 0, asked = 0, calls = 0;
        string r = RepairWatch.Run(
            () => paired == null || paired(t),
            () => connected(t, calls),
            () => switching != null && switching(t),
            ms => t += ms,
            () => calls++,
            () => asked++);
        Check.Same("repair", r + "|asked " + asked, want);
    }

    public static void Run()
    {
        T("mouse stayed connected|asked 0", (t, c) => true);
        T("mouse reconnected after 0.5 s, called back 1x|asked 0",
            (t, c) => t < 4000 || c > 0);
        T("mouse reconnected after 3 s, called back 2x|asked 0",
            (t, c) => t < 4000 || c > 1);
        T("mouse reconnected after 4 s, called back 2x, asked for a click|asked 1",
            (t, c) => t < 4000 || t >= 8000);
        T("mouse reconnected after 20 s, called back 2x, asked for a click|asked 1",
            (t, c) => t < 4000 || t >= 24000);
        T("mouse not back after 180 s|asked 1", (t, c) => false);
        T("stopped, the mouse is moving to the other computer|asked 0",
            (t, c) => true, t => t > 1000);
        T("stopped, the mouse is moving to the other computer|asked 0",
            (t, c) => false, null, t => t < 1000);
    }
}

static class ConfigTests
{
    public static void Run(string dir)
    {
        Settings s = Config.Load();
        Check.Is("defaults",
            s.Enabled && s.Cmd == CmdMode.Ctrl && Config.MacKey.Length == 0);

        byte[] key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        s.Enabled = false;
        s.ReverseScroll = true;
        s.SwitchKey = "Ctrl+F12";
        s.Fn = FnKey.CapsLock;
        s.Cmd = CmdMode.Windows;
        Config.Mac = "192.0.2.7";
        Config.MacKey = key;
        Config.Devices = "4c-57-00-00-00-01";
        Config.Save(s);
        Config.Devices = "";
        string f = Path.Combine(Config.Dir, "settings.ini");
        Check.Is("the key is not readable on disk",
            !File.ReadAllText(f).Contains(Convert.ToBase64String(key)));

        File.AppendAllText(f, "nonsense\nOldSetting=1\nCmd=What\n");
        Config.Mac = "";
        Config.MacKey = new byte[0];
        s = Config.Load();
        Check.Is("devices come back", Config.Devices == "4c-57-00-00-00-01");
        Check.Is("settings come back",
            !s.Enabled
            && s.ReverseScroll
            && s.SwitchKey == "Ctrl+F12"
            && Config.Mac == "192.0.2.7"
            && Config.MacKey.SequenceEqual(key));
        Check.Is("hidden settings behave like a Mac",
            s.Fn == FnKey.RightCommand && s.Cmd == CmdMode.Ctrl);

        File.WriteAllText(f, "Mac=anna@192.0.2.7\nMacKey=broken\n");
        Config.Mac = "";
        Config.MacKey = new byte[0];
        Config.Load();
        Check.Is("KeyBridge's address and a broken key are ignored",
            Config.Mac == "" && Config.MacKey.Length == 0);

        string old = Path.Combine(dir, "KeyBridge"), now = Path.Combine(dir, "MagicBridge");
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
    public readonly HashSet<ulong> paired = new HashSet<ulong>(),
        connected = new HashSet<ulong>(),
        gone = new HashSet<ulong>(),
        shy = new HashSet<ulong>();
    public string did = "";

    void Did(string s) { lock (this) did += s + " "; }

    public bool Paired(ulong a) { lock (this) return paired.Contains(a); }

    public bool Connected(ulong a) { lock (this) return connected.Contains(a); }

    public uint Pair(ulong a, Action<string> log)
    {
        Did("pair" + a % 16);
        lock (this)
        {
            if (gone.Contains(a)) return 258;
            paired.Add(a);
            return 0;
        }
    }

    public uint EnableInput(ulong a)
    {
        lock (this) if (!shy.Contains(a)) connected.Add(a);
        return 0;
    }

    public uint Release(ulong a)
    {
        Did("release" + a % 16);
        lock (this)
        {
            connected.Remove(a);
            return paired.Remove(a) ? 0u : 1168u;
        }
    }

    public string Describe(ulong a) { return "device"; }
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
        Check.Same("find at line starts",
            Address.Find("4c-57-00-00-00-01 a 80-4a-00-00-00-02\n80-4a-00-00-00-02 b", true)
                .Count,
            2);

        Action<string> quiet = delegate { };
        Action<int> none = delegate { };
        FakeRadio r = new FakeRadio();
        Check.Is("a new device", Pairing.Grab(r, 1, 40, quiet, none) && r.did == "pair1 ");
        Check.Is("already connected",
            Pairing.Grab(r, 1, 40, quiet, none) && r.did == "pair1 ");

        r = new FakeRadio();
        r.gone.Add(1);
        Check.Is("no answer",
            !Pairing.Grab(r, 1, 5, quiet, none)
            && r.did == "pair1 pair1 pair1 pair1 pair1 ");

        r = new FakeRadio();
        r.paired.Add(1);
        r.shy.Add(1);
        Check.Is("an old pairing is replaced",
            !Pairing.Grab(r, 1, 7, quiet, none) && r.did == "release1 pair1 ");

        r = new FakeRadio();
        r.shy.Add(1);
        string log = "";
        Check.Is("a new pairing is never removed",
            !Pairing.Grab(r, 1, 40, delegate(string s) { log += s; }, none)
            && r.did == "pair1 "
            && log.Contains("waiting for it"));

        byte[] c = Pairing.Confirmation(0x0102, 3, 123456);
        Check.Is("confirm a number",
            c.Length == 48
            && c[0] == 2
            && c[1] == 1
            && c[8] == 3
            && BitConverter.ToInt32(c, 12) == 123456);
        c = Pairing.Confirmation(1, 1, 0);
        Check.Is("old PIN devices",
            Encoding.ASCII.GetString(c, 12, 4) == "0000" && c[28] == 4);
    }
}

static class ReleaseTests
{
    public static void Run()
    {
        const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        byte[] file = Encoding.ASCII.GetBytes("abc");
        Release r = Release.Parse(
            "2.10.0\r\n" + abc.ToUpper() + "  a.exe\n" + abc.Replace('b', 'c') + " b.exe\n");
        string asked = "";
        Check.Is("newer",
            r.NewerThan("2.9.1") && !r.NewerThan("2.10.0") && !r.NewerThan("3.0.0"));

        Check.Is("fetch", r.Fetch("a.exe", delegate(string u)
        {
            asked = u;
            return file;
        }) == file);
        Check.Same("address",
            asked,
            "https://github.com/shluboto/MagicBridge/releases/download/v2.10.0/a.exe");
        Check.Is("damaged",
            Check.Error(delegate { r.Fetch("b.exe", delegate { return file; }); })
                .Contains("damaged"));
        Check.Is("missing",
            Check.Error(delegate { r.Fetch("c.exe", delegate { return file; }); })
                .Contains("missing"));
        Check.Is("not a version file",
            Check.Error(delegate { Release.Parse("<html>"); }).Contains("can't be read"));

        string f = Path.GetTempFileName();
        File.WriteAllText(f, "abc");
        Check.Is("download", Release.Download(new Uri(f).AbsoluteUri).SequenceEqual(file));
        File.Delete(f);
    }
}

static class HotkeyTests
{
    public static void Run()
    {
        Check.Same("default", Hotkey.Default.ToString(), "F16");
        Check.Same("the dropdown",
            string.Join(" ", Hotkey.Choices.Select(k => k.ToString()).ToArray()),
            "F13 F14 F15 F16 F17 F18 F19");
        string[] texts =
        {
            "F16", "Ctrl+Alt+K", "Ctrl+Win+Alt+Shift+Space", "Win+Num 5",
            "Ctrl+Page Down", "Ctrl+7", "F24", "Ctrl+Key BA"
        };
        foreach (string t in texts)
            Check.Same("round trip " + t, Hotkey.Parse(t).ToString(), t);

        Check.Is("broken text gives F16",
            Hotkey.Parse("Hyper+X").Equals(Hotkey.Default)
            && Hotkey.Parse("Ctrl+Nothing").Equals(Hotkey.Default)
            && Hotkey.Parse(null).Equals(Hotkey.Default));
        Check.Is("modifier values",
            new Hotkey(Hotkey.Ctrl | Hotkey.Alt, 'K').Mods == 3
            && new Hotkey(0xFF, 1).Mods == 15
            && new Hotkey(0, 1).GetHashCode() == 1);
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
