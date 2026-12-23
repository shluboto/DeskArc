// The whole switch, seen from the PC: the real Switcher and the real Mac code, with pretend
// Bluetooth on both sides. The steps run in order: each starts where the one before ended.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MagicBridge;
using Xunit;

public class SwitcherTests : IClassFixture<MacServer>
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
        bool found = Soon.Holds(delegate
        {
            lock (said) return said.Any(message => message.Contains(text));
        });

        lock (said)
        {
            if (!found)
                TestContext.Current.TestOutputHelper?.WriteLine(
                    "said: " + string.Join(" / ", said.ToArray()));

            said.Clear();
        }

        return found;
    }

    static void Idle(Switcher switcher)
    {
        Soon.Holds(delegate { return !switcher.Busy; });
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

    public SwitcherTests(MacServer server)
    {
        Config.Dir = TestFolder.Make();
        dir = server.Folder;
        serverLog = server.Log;
        Link.Port = server.Port;
    }

    [Fact]
    public void SwitchingBothWays()
    {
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
        Assert.True(Said("Connect to the Mac first"), "not set up");
        switcher.SetMac("127.0.0.1", new byte[0]);
        Assert.Equal("", switcher.Mac);

        switcher.Start();
        switcher.SetMac("127.0.0.1", key);
        Assert.True(Soon.Holds(delegate { return switcher.Listening; }), "listening");
        switcher.Test();
        Assert.True(Said("Mac is reachable. 2 device(s)"), "test");
        Idle(switcher);
    }

    static void BothWays()
    {
        switcher.ToPc();
        Assert.True(
            Said("are on the PC") && radio.Connected(Mouse) && radio.Connected(Keyboard),
            "bring to the PC");
        Idle(switcher);
        switcher.ToMac();
        Assert.True(
            Said("are on the Mac") && !radio.Paired(Mouse) && !radio.Paired(Keyboard),
            "to the Mac");
        Idle(switcher);

        radio.did = "";
        Flag("go");
        Soon.Holds(delegate
        {
            return radio.Connected(Mouse) && radio.Connected(Keyboard) && !switcher.Busy;
        });

        Thread.Sleep(500);
        int arrived;
        lock (said) arrived = said.Count(message => message.Contains("are on the PC"));
        Assert.True(Said("are on the PC") && arrived == 1, "F16 on the Mac, said once");
        Assert.EndsWith("pair2 pair1 ", radio.did); // the keyboard before the mouse
        Idle(switcher);
        Assert.True(Keys(switcher), "the keys are let go on the way out");
        Idle(switcher);
    }

    static void PartlyArrived()
    {
        switcher.ToMac();
        Assert.True(Said("are on the Mac"), "back to the Mac");
        Idle(switcher);
        radio.gone.Add(Keyboard);
        Flag("go");
        Assert.True(
            Said("Only part arrived") && radio.Connected(Mouse) && !radio.Paired(Keyboard),
            "only the mouse arrives");
        Idle(switcher);
        switcher.ToPc();
        Assert.True(Said("Only part arrived"), "the keyboard still doesn't come");
        Idle(switcher);
        radio.gone.Add(Mouse);
        radio.Release(Mouse);
        switcher.ToPc();
        Assert.True(Said("Couldn't connect to the PC"), "nothing comes");
        Idle(switcher);
        radio.gone.Clear();
        switcher.ToPc();
        Assert.True(Said("are on the PC"), "now they do");
        Idle(switcher);
    }

    static void PartlyReachedTheMac()
    {
        Flag("stuck2");
        switcher.ToMac();
        Assert.True(
            Said("Not everything reached the Mac")
            && Soon.Holds(delegate
            {
                return radio.Connected(Keyboard) && !radio.Paired(Mouse);
            }),
            "only the mouse reaches the Mac");

        Idle(switcher);
        Flag("go");
        Assert.True(Said("Connected to the PC."), "one device");
        Assert.True(switcher.Known.Count == 2, "and the PC still knows both");
        Idle(switcher);
        Flag("stuck1");
        switcher.ToMac();
        Assert.True(
            Said("The Mac couldn't connect")
            && Soon.Holds(delegate
            {
                return radio.Connected(Keyboard) && radio.Connected(Mouse);
            }),
            "the Mac gets nothing");

        Idle(switcher);
        Flag("stuck1", false);
        Flag("stuck2", false);
    }

    static void MacWithoutBluetooth()
    {
        Flag("off");
        switcher.ToMac();
        Assert.True(
            Said("isn't reachable. Nothing was changed") && radio.Connected(Mouse),
            "Mac without Bluetooth");
        Idle(switcher);
        switcher.Test();
        Assert.True(Said("Bluetooth is off"), "test says why");
        Idle(switcher);
        Flag("off", false);
    }

    static void Remembering()
    {
        string remembered = null;
        switcher.Remembered = saved => remembered = saved;
        switcher.Known = new List<ulong>();
        switcher.ToMac();
        Assert.True(Said("are on the Mac"), "to the Mac again");
        Idle(switcher);
        Flag("go");
        Assert.True(Said("are on the PC"), "back on the PC");
        Idle(switcher);
        Assert.True(
            remembered != null
            && Address.Find(remembered, false).Count == 2
            && switcher.Known.Count == 2,
            "the PC remembers the devices");

        Switcher back = New(radio);
        back.Recall(remembered);
        string[] shown = back.DeviceList();
        Assert.True(
            back.Known.Count == 2
            && shown.Length == 2
            && shown[0].Contains(": on this PC")
            && !shown[0].StartsWith(Address.Join(new List<ulong> { back.Known[0] })),
            "and their names, also after a restart");

        back.Recall(Address.Join(back.Known));
        radio.Release(back.Known[0]);
        Assert.True(
            back.DeviceList()[0]
            == Address.Join(new List<ulong> { back.Known[0] }) + ": not on this PC",
            "no name: the address");
        radio.Pair(back.Known[0], null);
        radio.EnableInput(back.Known[0]);
    }

    static void MacFetches()
    {
        int from = LogEnd();
        Flag("give");
        Assert.True(
            Said("going to the Mac")
            && Soon.Holds(delegate
            {
                return !radio.Paired(Mouse)
                    && !radio.Paired(Keyboard)
                    && MacLog().Contains("the PC let go of them");
            }),
            "the Mac fetches them");

        Soon.Holds(delegate { return LoggedSince("on this Mac", from); });
        Idle(switcher);


        Flag("give");
        Assert.True(
            Soon.Holds(delegate { return LoggedSince("already on this Mac", from); }),
            "already on the Mac");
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
        bool refused = Soon.Holds(delegate { return LoggedSince("couldn't connect", from); });
        Assert.True(
            refused && (DateTime.Now - pressed).TotalSeconds < 4,
            "a switch while the PC is busy is refused at once");
        Idle(switcher);
        switcher.Wait = Thread.Sleep;
    }

    static void PingAndReport()
    {
        Flag("ping");
        string ping = Path.Combine(dir, "ping.txt");
        Assert.True(
            Soon.Holds(delegate
        {
            return File.Exists(ping) && File.ReadAllText(ping).Contains("The PC answers");
        }),
            "the Mac tests the connection");

        Flag("report");
        string report = Path.Combine(dir, "report.txt");
        Assert.True(
            Soon.Holds(delegate { return File.Exists(report); })
            && File.ReadAllText(report).Contains("REPORT OF THE PC"),
            "report of both");
        switcher.Stop();
        Assert.True(Soon.Holds(delegate { return !switcher.Listening; }), "stopped");
    }

    static void MacMoved()
    {
        string moved = "";
        switcher = New(radio);
        switcher.Scan = delegate { return new string[] { "127.0.0.9", "127.0.0.1" }; };
        switcher.MacMoved = delegate(string address) { moved = address; };
        switcher.SetMac("127.0.0.9", key);
        switcher.Test();
        Assert.True(
            Said("Found the Mac at its new address")
            && moved == "127.0.0.1"
            && switcher.Mac == "127.0.0.1",
            "the Mac is found at its new address");
        Idle(switcher);
    }

    static void MacGone()
    {
        switcher = New(radio);
        switcher.SetMac("127.0.0.9", key);
        switcher.ToPc();
        Assert.True(Said("hasn't told this PC its devices"), "the Mac is gone and unknown");
        Idle(switcher);
        switcher.Test();
        Assert.True(Said("no connection"), "test: gone");
        Idle(switcher);

        radio.Release(Mouse);
        radio.Release(Keyboard);
        switcher.Known = new List<ulong> { Mouse, Keyboard };
        switcher.ToPc();
        Assert.True(
            Said("are on the PC") && radio.Connected(Mouse) && radio.Connected(Keyboard),
            "fetched while the Mac is off");
        Idle(switcher);
        radio.Release(Keyboard);
        radio.gone.Add(Keyboard);
        switcher.ToPc();
        Assert.True(Said("Switch the device off and on"), "a device that won't come");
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
        Assert.True(
            Soon.Holds(delegate { return scans == 1; }),
            "a Mac that refuses the key is looked for");
        switcher.Test();
        Assert.True(
            Soon.Holds(delegate { return scans == 2; }),
            "a key press looks again at once");
        Idle(switcher);
        switcher.Stop();

        SearchesQuietly();
    }

    // Nobody answers, as with a sleeping Mac. The test server wouldn't do: knocked on this
    // fast, it is full now and then and refuses with another error.
    static void SearchesQuietly()
    {
        int serverPort = Link.Port;
        Link.Port = MacServer.FreePort();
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
        switcher.SetMac("127.0.0.1", key);
        switcher.Start();
        Soon.Holds(delegate { return scans >= 3; });
        switcher.Stop();
        Soon.Holds(delegate { return !switcher.Listening; });
        Link.Port = serverPort;
        string quiet = File.ReadAllText(log).Substring(at);
        string all = scans + " searches, the log:\n" + quiet;
        Assert.True(scans >= 3, "a sleeping Mac is looked for again: " + all);
        Assert.True(Count(quiet, "looked for the Mac") == 1, "searches are quiet: " + all);
        Assert.True(Count(quiet, "listen: ") == 1, "the same error is quiet: " + all);
    }

    static void Errors()
    {
        switcher = New(new Broken());
        switcher.SetMac("127.0.0.1", key);
        switcher.ToMac();
        Assert.True(Said("Switching failed: radio broke"), "errors are shown");
        Idle(switcher);
        string log = File.ReadAllText(Path.Combine(Config.Dir, "switch.log"));
        Assert.True(log.Contains("grab -> GRABBED"), "the log");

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
        Soon.Holds(delegate { return !switcher.Busy; });
        Flag("go");

        return released && Said("are on the PC");
    }
}
