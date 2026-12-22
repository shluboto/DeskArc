// The whole switch, seen from the PC: the real Switcher and the real Mac code, with pretend
// Bluetooth on both sides. The steps run in order: each starts where the one before ended.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MagicBridge;

static class SwitcherTests
{
    const ulong Mouse = 0x4C5700000001;
    const ulong Keyboard = 0x804A00000002;
    static string dir;
    static string serverLog;
    static readonly List<string> said = new List<string>();
    static byte[] key;
    static FakeRadio radio;
    static Switcher switcher;

    static void Flag(string name, bool on = true)
    {
        string path = Path.Combine(dir, name);
        if (on) File.WriteAllText(path, "");
        else File.Delete(path);
    }

    static bool Said(string text)
    {
        bool found = Check.Soon(delegate
        {
            lock (said) return said.Any(message => message.Contains(text));
        });

        lock (said)
        {
            if (!found)
                Console.WriteLine("        said: " + string.Join(" / ", said.ToArray()));

            said.Clear();
        }

        return found;
    }

    static void Idle(Switcher switcher)
    {
        Check.Soon(delegate { return !switcher.Busy; });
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

    // How long the server's log is: what a step writes comes after it.
    static int LogEnd() { return File.ReadAllText(serverLog).Length; }

    static bool LoggedSince(string text, int from)
    {
        return File.ReadAllText(serverLog).IndexOf(text, from) > 0;
    }

    static Switcher New(IRadio radio)
    {
        Switcher created = new Switcher(
            radio,
            delegate(string text, bool bad) { lock (said) said.Add(text); },
            delegate { lock (said) said.Add("keys released"); });
        created.Wait = delegate(int ms) { Thread.Sleep(Math.Min(ms, 15)); };
        created.Report = delegate { return "REPORT OF THE PC"; };

        return created;
    }

    class Broken : FakeRadio, IRadio
    {
        uint IRadio.Release(ulong address) { throw new Exception("radio broke"); }
    }

    public static void Run(string folder, int port)
    {
        dir = folder;
        serverLog = Environment.GetCommandLineArgs()[3];
        Link.Port = port;
        Link.ConnectMs = 600;
        key = Link.Pair("127.0.0.1", "PC", delegate { });
        radio = new FakeRadio();
        switcher = New(radio);

        SetUp();
        BothWays();
        PartlyArrived();
        PartlyReachedTheMac();
        MacWithoutBluetooth();
        Remembering();
        MacFetches();
        RefusedWhileBusy();
        PingAndReport();
        MacMoved();
        MacGone();
        WrongKey();
        Errors();
    }

    static void SetUp()
    {
        switcher.ToMac();
        Check.Is("not set up", Said("Set up the Mac connection"));
        switcher.SetMac("127.0.0.1", new byte[0]);
        Check.Same("no key, no Mac", switcher.Mac, "");

        switcher.Start();
        switcher.SetMac("127.0.0.1", key);
        Check.Is("listening", Check.Soon(delegate { return switcher.Listening; }));
        switcher.Test();
        Check.Is("test", Said("Mac is reachable. 2 device(s)"));
        Idle(switcher);
    }

    static void BothWays()
    {
        switcher.ToPc();
        Check.Is("bring to the PC",
            Said("are on the PC") && radio.Connected(Mouse) && radio.Connected(Keyboard));
        Idle(switcher);
        switcher.ToMac();
        Check.Is("to the Mac",
            Said("are on the Mac") && !radio.Paired(Mouse) && !radio.Paired(Keyboard));
        Idle(switcher);

        Flag("go");
        Check.Soon(delegate
        {
            return radio.Connected(Mouse) && radio.Connected(Keyboard) && !switcher.Busy;
        });

        Thread.Sleep(500);
        int arrived;
        lock (said) arrived = said.Count(message => message.Contains("are on the PC"));
        Check.Is("F16 on the Mac, said once", Said("are on the PC") && arrived == 1);
        Idle(switcher);
        Check.Is("the keys are let go on the way out", Keys(switcher));
        Idle(switcher);
    }

    static void PartlyArrived()
    {
        switcher.ToMac();
        Check.Is("back to the Mac", Said("are on the Mac"));
        Idle(switcher);
        radio.gone.Add(Keyboard);
        Flag("go");
        Check.Is("only the mouse arrives",
            Said("Only part arrived") && radio.Connected(Mouse) && !radio.Paired(Keyboard));
        Idle(switcher);
        switcher.ToPc();
        Check.Is("the keyboard still doesn't come", Said("Only part arrived"));
        Idle(switcher);
        radio.gone.Add(Mouse);
        radio.Release(Mouse);
        switcher.ToPc();
        Check.Is("nothing comes", Said("Couldn't connect to the PC"));
        Idle(switcher);
        radio.gone.Clear();
        switcher.ToPc();
        Check.Is("now they do", Said("are on the PC"));
        Idle(switcher);
    }

    static void PartlyReachedTheMac()
    {
        Flag("stuck2");
        switcher.ToMac();
        Check.Is("only the mouse reaches the Mac",
            Said("Not everything reached the Mac")
            && Check.Soon(delegate
            {
                return radio.Connected(Keyboard) && !radio.Paired(Mouse);
            }));

        Idle(switcher);
        Flag("go");
        Check.Is("one device", Said("Connected to the PC."));
        Check.Is("and the PC still knows both", switcher.Known.Count == 2);
        Idle(switcher);
        Flag("stuck1");
        switcher.ToMac();
        Check.Is("the Mac gets nothing",
            Said("The Mac couldn't connect")
            && Check.Soon(delegate
            {
                return radio.Connected(Keyboard) && radio.Connected(Mouse);
            }));

        Idle(switcher);
        Flag("stuck1", false);
        Flag("stuck2", false);
    }

    static void MacWithoutBluetooth()
    {
        Flag("off");
        switcher.ToMac();
        Check.Is("Mac without Bluetooth",
            Said("isn't reachable. Nothing was changed") && radio.Connected(Mouse));
        Idle(switcher);
        switcher.Test();
        Check.Is("test says why", Said("Bluetooth is off"));
        Idle(switcher);
        Flag("off", false);
    }

    static void Remembering()
    {
        string remembered = null;
        switcher.Remembered = saved => remembered = saved;
        switcher.Known = new List<ulong>();
        switcher.ToMac();
        Check.Is("to the Mac again", Said("are on the Mac"));
        Idle(switcher);
        Flag("go");
        Check.Is("back on the PC", Said("are on the PC"));
        Idle(switcher);
        Check.Is("the PC remembers the devices",
            remembered != null
            && Address.Find(remembered, false).Count == 2
            && switcher.Known.Count == 2);

        Switcher back = New(radio);
        back.Recall(remembered);
        string[] shown = back.DeviceList();
        Check.Is("and their names, also after a restart",
            back.Known.Count == 2
            && shown.Length == 2
            && shown[0].Contains(": on this PC")
            && !shown[0].StartsWith(Address.Join(new List<ulong> { back.Known[0] })));

        back.Recall(Address.Join(back.Known));
        radio.Release(back.Known[0]);
        Check.Is("no name: the address",
            back.DeviceList()[0]
            == Address.Join(new List<ulong> { back.Known[0] }) + ": not on this PC");
        radio.Pair(back.Known[0], null);
        radio.EnableInput(back.Known[0]);
    }

    static void MacFetches()
    {
        int from = LogEnd();
        Flag("give");
        Check.Is("the Mac fetches them",
            Said("going to the Mac")
            && Check.Soon(delegate
            {
                return !radio.Paired(Mouse)
                    && !radio.Paired(Keyboard)
                    && MacLog().Contains("the PC let go of them");
            }));

        Check.Soon(delegate { return LoggedSince("on this Mac", from); });
        Idle(switcher);


        Flag("give");
        Check.Is("already on the Mac",
            Check.Soon(delegate { return LoggedSince("already on this Mac", from); }));
        Idle(switcher);
    }

    // F16 on the Mac while the PC is busy: the PC refuses at once, so the Mac doesn't wait
    // for nothing
    static void RefusedWhileBusy()
    {
        switcher.Wait = delegate(int ms) { Thread.Sleep(ms == 700 ? 3000 : ms); };
        int from = LogEnd();
        switcher.ToMac();
        Thread.Sleep(300);
        DateTime pressed = DateTime.Now;
        Flag("go");
        bool refused = Check.Soon(delegate { return LoggedSince("couldn't connect", from); });
        Check.Is("a switch while the PC is busy is refused at once",
            refused && (DateTime.Now - pressed).TotalSeconds < 4);
        Idle(switcher);
        switcher.Wait = Thread.Sleep;
    }

    static void PingAndReport()
    {
        Flag("ping");
        string ping = Path.Combine(dir, "ping.txt");
        Check.Is("the Mac tests the connection", Check.Soon(delegate
        {
            return File.Exists(ping) && File.ReadAllText(ping).Contains("The PC answers");
        }));

        Flag("report");
        string report = Path.Combine(dir, "report.txt");
        Check.Is("report of both",
            Check.Soon(delegate { return File.Exists(report); })
            && File.ReadAllText(report).Contains("REPORT OF THE PC"));
        switcher.Stop();
        Check.Is("stopped", Check.Soon(delegate { return !switcher.Listening; }));
    }

    static void MacMoved()
    {
        string moved = "";
        switcher = New(radio);
        switcher.Scan = delegate { return new string[] { "127.0.0.9", "127.0.0.1" }; };
        switcher.MacMoved = delegate(string address) { moved = address; };
        switcher.SetMac("127.0.0.9", key);
        switcher.Test();
        Check.Is("the Mac is found at its new address",
            Said("Found the Mac at its new address")
            && moved == "127.0.0.1"
            && switcher.Mac == "127.0.0.1");
        Idle(switcher);
    }

    static void MacGone()
    {
        switcher = New(radio);
        switcher.SetMac("127.0.0.9", key);
        switcher.ToPc();
        Check.Is("the Mac is gone and unknown", Said("hasn't told this PC its devices"));
        Idle(switcher);
        switcher.Test();
        Check.Is("test: gone", Said("no connection"));
        Idle(switcher);

        radio.Release(Mouse);
        radio.Release(Keyboard);
        switcher.Known = new List<ulong> { Mouse, Keyboard };
        switcher.ToPc();
        Check.Is("fetched while the Mac is off",
            Said("are on the PC") && radio.Connected(Mouse) && radio.Connected(Keyboard));
        Idle(switcher);
        radio.Release(Keyboard);
        radio.gone.Add(Keyboard);
        switcher.ToPc();
        Check.Is("a device that won't come", Said("Switch the device off and on"));
        Idle(switcher);
        radio.gone.Clear();
    }

    static void WrongKey()
    {
        byte[] wrong = (byte[])key.Clone();
        wrong[0] ^= 1;
        switcher = New(radio);
        int scans = 0;
        switcher.Scan = delegate
        {
            scans++;

            return new string[0];
        };

        switcher.SetMac("127.0.0.1", wrong);
        switcher.Start();
        Check.Is("a Mac that refuses the key is looked for",
            Check.Soon(delegate { return scans == 1; }));
        switcher.Test();
        Check.Is("a key press looks again at once",
            Check.Soon(delegate { return scans == 2; }));
        Idle(switcher);
        switcher.Stop();

        SearchesQuietly(wrong);
    }

    static void SearchesQuietly(byte[] wrong)
    {
        string log = Path.Combine(Config.Dir, "switch.log");
        int at = File.ReadAllText(log).Length;
        int scans = 0;
        switcher = New(radio);
        switcher.Scan = delegate
        {
            scans++;

            return new string[0];
        };

        switcher.FindEvery = 0;
        switcher.Wait = delegate { Thread.Sleep(20); };
        switcher.SetMac("127.0.0.1", wrong);
        switcher.Start();
        Check.Soon(delegate { return scans >= 3; });
        switcher.Stop();
        Check.Soon(delegate { return !switcher.Listening; });
        string quiet = File.ReadAllText(log).Substring(at);
        Check.Is("a sleeping Mac is looked for quietly",
            scans >= 3
            && Count(quiet, "looked for the Mac") == 1
            && Count(quiet, "listen: ") == 1);
    }

    static void Errors()
    {
        switcher = New(new Broken());
        switcher.SetMac("127.0.0.1", key);
        switcher.ToMac();
        Check.Is("errors are shown", Said("Switching failed: radio broke"));
        Idle(switcher);
        string log = File.ReadAllText(Path.Combine(Config.Dir, "switch.log"));
        Check.Is("the log", log.Contains("grab -> GRABBED"));

        string configDir = Config.Dir;
        Config.Dir = Path.Combine(configDir, "missing");
        Switcher.Log("no folder");
        Config.Dir = configDir;
        Flag("quit");
    }

    static int Count(string text, string part)
    {
        return (text.Length - text.Replace(part, "").Length) / part.Length;
    }

    static bool Keys(Switcher switcher)
    {
        switcher.ToMac();
        bool released = Said("keys released");
        Check.Soon(delegate { return !switcher.Busy; });
        Flag("go");

        return released && Said("are on the PC");
    }
}
