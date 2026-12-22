// The whole switch, seen from the PC: the real Switcher and the real Mac code, with pretend
// Bluetooth on both sides.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MagicBridge;

static class SwitcherTests
{
    const ulong M = 0x4C5700000001, K = 0x804A00000002;
    static string dir, LogFile;
    static readonly List<string> said = new List<string>();

    static void Flag(string n, bool on = true)
    {
        string p = Path.Combine(dir, n);
        if (on) File.WriteAllText(p, "");
        else File.Delete(p);
    }

    static bool Said(string s)
    {
        bool r = Check.Soon(delegate { lock (said) return said.Any(x => x.Contains(s)); });
        lock (said)
        {
            if (!r) Console.WriteLine("        said: " + string.Join(" / ", said.ToArray()));
            said.Clear();
        }
        return r;
    }

    static void Idle(Switcher w)
    {
        Check.Soon(delegate { return !w.Busy; });
        Thread.Sleep(400);
        lock (said) said.Clear();
    }

    static string MacLog()
    {
        try
        {
            return File.ReadAllText(Path.Combine(dir, "log.txt"));
        }
        catch (IOException)
        {
            return "";
        }
    }

    static Switcher New(IRadio r)
    {
        Switcher w = new Switcher(
            r,
            delegate(string t, bool bad) { lock (said) said.Add(t); },
            delegate { lock (said) said.Add("keys released"); });
        w.Wait = delegate(int ms) { Thread.Sleep(Math.Min(ms, 15)); };
        w.Report = delegate { return "REPORT OF THE PC"; };
        return w;
    }

    class Broken : FakeRadio, IRadio
    {
        uint IRadio.Release(ulong a) { throw new Exception("radio broke"); }
    }

    public static void Run(string folder, int port)
    {
        dir = folder;
        LogFile = Environment.GetCommandLineArgs()[3];
        Link.Port = port;
        Link.ConnectMs = 600;
        byte[] key = Link.Pair("127.0.0.1", "PC", delegate { });
        FakeRadio r = new FakeRadio();
        Switcher w = New(r);

        w.ToMac();
        Check.Is("not set up", Said("Set up the Mac connection"));
        w.SetMac("127.0.0.1", new byte[0]);
        Check.Same("no key, no Mac", w.Mac, "");

        w.Start();
        w.SetMac("127.0.0.1", key);
        Check.Is("listening", Check.Soon(delegate { return w.Listening; }));
        w.Test();
        Check.Is("test", Said("Mac is reachable. 2 device(s)"));
        Idle(w);

        w.ToPc();
        Check.Is("bring to the PC", Said("are on the PC") && r.Connected(M) && r.Connected(K));
        Idle(w);
        w.ToMac();
        Check.Is("to the Mac", Said("are on the Mac") && !r.Paired(M) && !r.Paired(K));
        Idle(w);

        Flag("go");
        Check.Soon(delegate { return r.Connected(M) && r.Connected(K) && !w.Busy; });
        Thread.Sleep(500);
        int arrived;
        lock (said) arrived = said.Count(x => x.Contains("are on the PC"));
        Check.Is("F16 on the Mac, said once", Said("are on the PC") && arrived == 1);
        Idle(w);
        Check.Is("the keys are let go on the way out", Keys(w));
        Idle(w);

        w.ToMac();
        Check.Is("back to the Mac", Said("are on the Mac"));
        Idle(w);
        r.gone.Add(K);
        Flag("go");
        Check.Is("only the mouse arrives",
            Said("Only part arrived") && r.Connected(M) && !r.Paired(K));
        Idle(w);
        w.ToPc();
        Check.Is("the keyboard still doesn't come", Said("Only part arrived"));
        Idle(w);
        r.gone.Add(M);
        r.Release(M);
        w.ToPc();
        Check.Is("nothing comes", Said("Couldn't connect to the PC"));
        Idle(w);
        r.gone.Clear();
        w.ToPc();
        Check.Is("now they do", Said("are on the PC"));
        Idle(w);

        Flag("stuck2");
        w.ToMac();
        Check.Is("only the mouse reaches the Mac",
            Said("Not everything reached the Mac")
            && Check.Soon(delegate { return r.Connected(K) && !r.Paired(M); }));
        Idle(w);
        Flag("go");
        Check.Is("one device", Said("Connected to the PC."));
        Check.Is("and the PC still knows both", w.Known.Count == 2);
        Idle(w);
        Flag("stuck1");
        w.ToMac();
        Check.Is("the Mac gets nothing",
            Said("The Mac couldn't connect")
            && Check.Soon(delegate { return r.Connected(K) && r.Connected(M); }));
        Idle(w);
        Flag("stuck1", false);
        Flag("stuck2", false);

        Flag("off");
        w.ToMac();
        Check.Is("Mac without Bluetooth",
            Said("isn't reachable. Nothing was changed") && r.Connected(M));
        Idle(w);
        w.Test();
        Check.Is("test says why", Said("Bluetooth is off"));
        Idle(w);
        Flag("off", false);

        int from = File.ReadAllText(LogFile).Length;
        string remembered = null;
        w.Remembered = l => remembered = l;
        w.Known = new List<ulong>();
        w.ToMac();
        Check.Is("to the Mac again", Said("are on the Mac"));
        Idle(w);
        Flag("go");
        Check.Is("back on the PC", Said("are on the PC"));
        Idle(w);
        Check.Is("the PC remembers the devices",
            remembered != null
            && Address.Find(remembered, false).Count == 2
            && w.Known.Count == 2);

        Switcher back = New(r);
        back.Recall(remembered);
        string[] shown = back.DeviceList();
        Check.Is("and their names, also after a restart",
            back.Known.Count == 2
            && shown.Length == 2
            && shown[0].Contains(": on this PC")
            && !shown[0].StartsWith(Address.Join(new List<ulong> { back.Known[0] })));
        back.Recall(Address.Join(back.Known));
        r.Release(back.Known[0]);
        Check.Is("no name: the address",
            back.DeviceList()[0]
            == Address.Join(new List<ulong> { back.Known[0] }) + ": not on this PC");
        r.Pair(back.Known[0], null);
        r.EnableInput(back.Known[0]);

        from = File.ReadAllText(LogFile).Length;
        Flag("give");
        Check.Is("the Mac fetches them",
            Said("going to the Mac")
            && Check.Soon(delegate
            {
                return !r.Paired(M)
                    && !r.Paired(K)
                    && MacLog().Contains("the PC let go of them");
            }));
        Check.Soon(delegate
        {
            return File.ReadAllText(LogFile).IndexOf("on this Mac", from) > 0;
        });
        Idle(w);
        Flag("give");
        Check.Is("already on the Mac", Check.Soon(delegate
        {
            return File.ReadAllText(LogFile).IndexOf("already on this Mac", from) > 0;
        }));
        Idle(w);

        // F16 on the Mac while the PC is busy: the PC refuses at once, so the Mac doesn't wait for nothing
        w.Wait = delegate(int ms) { Thread.Sleep(ms == 700 ? 3000 : ms); };
        from = File.ReadAllText(LogFile).Length;
        w.ToMac();
        Thread.Sleep(300);
        DateTime pressed = DateTime.Now;
        Flag("go");
        bool refused = Check.Soon(delegate
        {
            return File.ReadAllText(LogFile).IndexOf("couldn't connect", from) > 0;
        });
        Check.Is("a switch while the PC is busy is refused at once",
            refused && (DateTime.Now - pressed).TotalSeconds < 4);
        Idle(w);
        w.Wait = Thread.Sleep;

        Flag("ping");
        string ping = Path.Combine(dir, "ping.txt");
        Check.Is("the Mac tests the connection", Check.Soon(delegate
        {
            return File.Exists(ping) && File.ReadAllText(ping).Contains("The PC answers");
        }));
        Flag("report");
        string rep = Path.Combine(dir, "report.txt");
        Check.Is("report of both",
            Check.Soon(delegate { return File.Exists(rep); })
            && File.ReadAllText(rep).Contains("REPORT OF THE PC"));
        w.Stop();
        Check.Is("stopped", Check.Soon(delegate { return !w.Listening; }));

        string moved = "";
        w = New(r);
        w.Scan = delegate { return new string[] { "127.0.0.9", "127.0.0.1" }; };
        w.MacMoved = delegate(string a) { moved = a; };
        w.SetMac("127.0.0.9", key);
        w.Test();
        Check.Is("the Mac is found at its new address",
            Said("Found the Mac at its new address")
            && moved == "127.0.0.1"
            && w.Mac == "127.0.0.1");
        Idle(w);

        w = New(r);
        w.SetMac("127.0.0.9", key);
        w.ToPc();
        Check.Is("the Mac is gone and unknown", Said("hasn't told this PC its devices"));
        Idle(w);
        w.Test();
        Check.Is("test: gone", Said("no connection"));
        Idle(w);
        r.Release(M);
        r.Release(K);
        w.Known = new List<ulong> { M, K };
        w.ToPc();
        Check.Is("fetched while the Mac is off",
            Said("are on the PC") && r.Connected(M) && r.Connected(K));
        Idle(w);
        r.Release(K);
        r.gone.Add(K);
        w.ToPc();
        Check.Is("a device that won't come", Said("Switch the device off and on"));
        Idle(w);
        r.gone.Clear();

        byte[] wrong = (byte[])key.Clone();
        wrong[0] ^= 1;
        w = New(r);
        int scans = 0;
        w.Scan = delegate
        {
            scans++;
            return new string[0];
        };
        w.SetMac("127.0.0.1", wrong);
        w.Start();
        Check.Is("a Mac that refuses the key is looked for",
            Check.Soon(delegate { return scans == 1; }));
        w.Test();
        Check.Is("a key press looks again at once",
            Check.Soon(delegate { return scans == 2; }));
        Idle(w);
        w.Stop();

        string log = Path.Combine(Config.Dir, "switch.log");
        int at = File.ReadAllText(log).Length;
        scans = 0;
        w = New(r);
        w.Scan = delegate
        {
            scans++;
            return new string[0];
        };
        w.FindEvery = 0;
        w.Wait = delegate { Thread.Sleep(20); };
        w.SetMac("127.0.0.1", wrong);
        w.Start();
        Check.Soon(delegate { return scans >= 3; });
        w.Stop();
        Check.Soon(delegate { return !w.Listening; });
        string quiet = File.ReadAllText(log).Substring(at);
        Check.Is("a sleeping Mac is looked for quietly",
            scans >= 3
            && Count(quiet, "looked for the Mac") == 1
            && Count(quiet, "listen: ") == 1);

        w = New(new Broken());
        w.SetMac("127.0.0.1", key);
        w.ToMac();
        Check.Is("errors are shown", Said("Switching failed: radio broke"));
        Idle(w);
        Check.Is("the log",
            File.ReadAllText(Path.Combine(Config.Dir, "switch.log"))
                .Contains("grab -> GRABBED"));
        string d = Config.Dir;
        Config.Dir = Path.Combine(d, "missing");
        Switcher.Log("no folder");
        Config.Dir = d;
        Flag("quit");
    }

    static int Count(string s, string part)
    {
        return (s.Length - s.Replace(part, "").Length) / part.Length;
    }

    static bool Keys(Switcher w)
    {
        w.ToMac();
        bool k = Said("keys released");
        Check.Soon(delegate { return !w.Busy; });
        Flag("go");
        return k && Said("are on the PC");
    }
}
