// Headphones that move along, against the real Mac code. The server's file "worn" says that
// they are connected to the Mac.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MagicBridge;
using Xunit;

public class HeadphonesTests : IClassFixture<MacServer>, IDisposable
{
    const ulong AirPods = 0xB44000000003;
    readonly string worn;
    readonly List<string> said = new List<string>();
    readonly FakeHeadphones headphones;
    readonly Switcher switcher;

    // Connecting to one computer takes them from the other, as real ones do.
    class FakeHeadphones : IHeadphones
    {
        public string Worn;
        public bool IsPaired = true;
        public bool Answers = true;
        public volatile bool Here;
        public int Asked;

        public bool Paired(ulong address) { return IsPaired; }

        public bool Connected(ulong address) { return Here && address == AirPods; }

        public string Ask(ulong address, bool connect)
        {
            Asked++;
            if (!Answers) return "no";

            if (connect) File.Delete(Worn);
            Here = connect;

            return "ok";
        }
    }

    public HeadphonesTests(MacServer server)
    {
        Config.Dir = TestFolder.Make();
        Link.Port = server.Port;
        Link.ConnectMs = 600;
        worn = Path.Combine(server.Folder, "worn");
        File.Delete(worn);
        headphones = new FakeHeadphones { Worn = worn };

        switcher = new Switcher(
            new FakeRadio(),
            delegate(string text, bool bad) { lock (said) said.Add(text); },
            delegate { });
        switcher.Wait = delegate(int ms) { Thread.Sleep(Math.Min(ms, 15)); };
        switcher.Headphones = new HeadphoneMover(
            switcher,
            headphones,
            delegate(string text, bool bad) { lock (said) said.Add(text); });
        switcher.SetMac("127.0.0.1", Link.Pair("127.0.0.1", "PC", delegate { }));
    }

    public void Dispose() { switcher.Stop(); }

    bool Said(string text)
    {
        return Soon.Holds(delegate
        {
            lock (said) return said.Any(message => message.Contains(text));
        });
    }

    static bool Logged(string text)
    {
        return Soon.Holds(delegate
        {
            try
            {
                return File.ReadAllText(Path.Combine(Config.Dir, "switch.log")).Contains(text);
            }
            catch (IOException)
            {
                return false;
            }
        });
    }

    void SwitchToPc()
    {
        switcher.ToPc();
        Assert.True(Said("are on the PC"), "keyboard and mouse on the PC");
        Assert.True(Soon.Holds(delegate { return !switcher.Busy; }), "switch done");
    }

    [Fact]
    public void TheyComeAlongAndGoBack()
    {
        File.WriteAllText(worn, "");

        SwitchToPc();
        Assert.True(Logged("headphones B44000000003: connected"), "connected to the PC");
        Assert.False(File.Exists(worn));

        switcher.ToMac();
        Assert.True(Said("are on the Mac"), "keyboard and mouse on the Mac");
        Assert.True(Logged("connect b4-40-00-00-00-03 -> CONNECTED"), "back on the Mac");
        Assert.False(headphones.Here);
        Assert.True(File.Exists(worn));
    }

    [Fact]
    public void ThoseInUseElsewhereStayThere()
    {
        SwitchToPc();
        Assert.True(Logged("headphones here -> "), "the Mac was asked");

        switcher.ToMac();
        Assert.True(Logged("headphones -> b4-40-00-00-00-03 Test AirPods"), "asked again");
        Thread.Sleep(300);

        Assert.Equal(0, headphones.Asked);
        Assert.False(File.Exists(worn));
    }

    [Fact]
    public void ThoseThePCDoesntKnowAreNamedOnce()
    {
        headphones.IsPaired = false;
        File.WriteAllText(worn, "");

        switcher.Headphones.ToPc("127.0.0.1");
        Assert.True(Said("Test AirPods can't come along yet"), "says what to do");

        lock (said) said.Clear();
        File.Delete(Path.Combine(Config.Dir, "switch.log"));
        switcher.Headphones.ToPc("127.0.0.1");
        Assert.True(Logged("not paired here"), "tried again");
        Assert.Empty(said);
        Assert.Equal(0, headphones.Asked);
    }

    [Fact]
    public void ThoseThatDontConnectAreNamed()
    {
        headphones.Answers = false;
        File.WriteAllText(worn, "");

        switcher.Headphones.ToPc("127.0.0.1");

        Assert.True(Said("Test AirPods didn't connect"), "says so");
        Assert.Equal(2, headphones.Asked);
    }

    [Fact]
    public void ANewSwitchEndsAMoveThatIsStillRunning()
    {
        headphones.Answers = false;
        File.WriteAllText(worn, "");
        switcher.Wait = Thread.Sleep;

        switcher.Headphones.ToPc("127.0.0.1");
        Assert.True(Soon.Holds(delegate { return headphones.Asked == 1; }), "asked");
        switcher.Headphones.ToMac("127.0.0.1");
        Thread.Sleep(1200);

        Assert.Equal(1, headphones.Asked);
        Assert.Empty(said);
    }

    [Fact]
    public void AnErrorIsLogged()
    {
        switcher.Headphones = new HeadphoneMover(switcher, null, delegate { });
        File.WriteAllText(worn, "");

        switcher.Headphones.ToPc("127.0.0.1");

        Assert.True(Logged("headphones: System.NullReferenceException"), "logged");
    }
}
