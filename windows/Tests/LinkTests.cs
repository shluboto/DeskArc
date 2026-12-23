// The Windows connection code against the real Mac connection code (MacServer).
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Threading;
using MagicBridge;
using Xunit;

// The steps run in order: each starts where the one before ended.
public class LinkTests : IClassFixture<MacServer>
{
    const string Mouse = "4c-57-00-00-00-01";
    const string Keyboard = "80-4a-00-00-00-02";
    static string dir;
    static string log;
    static int port;

    static string Log()
    {
        using (FileStream file = new FileStream(
            log,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite))
            return new StreamReader(file).ReadToEnd();
    }

    static void Flag(string name, bool on)
    {
        string path = Path.Combine(dir, name);
        if (on) File.WriteAllText(path, "");
        else File.Delete(path);

        Thread.Sleep(200);
    }

    static string Run(byte[] key, string command, int otherPort = 0)
    {
        int target = otherPort == 0 ? port : otherPort;
        using (Link link = Link.Open("127.0.0.1", key, command, 15000, target))
        {
            List<string> parts = new List<string>();
            string part;
            while ((part = link.Next()) != null) parts.Add(part);

            return string.Join("\n", parts.ToArray());
        }
    }

    static string Fails(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception error)
        {
            return error.GetType().Name + ": " + error.Message;
        }
    }

    // Passes everything on and flips one bit of the command the PC sends after the handshake.
    static int Tamper()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        new Thread(delegate() { Relay(listener); }) { IsBackground = true }.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    static void Relay(TcpListener listener)
    {
        try
        {
            TcpClient pc = listener.AcceptTcpClient();
            TcpClient mac = new TcpClient("127.0.0.1", port);
            new Thread(delegate()
            {
                try
                {
                    mac.GetStream().CopyTo(pc.GetStream());
                }
                catch (Exception) { }

                pc.Close();
            }) { IsBackground = true }.Start();

            byte[] data = new byte[65536];
            int length;
            int frames = 0;
            while ((length = pc.GetStream().Read(data, 0, data.Length)) > 0)
            {
                if (++frames >= 2 && length >= 68) data[length - 40] ^= 1;
                mac.GetStream().Write(data, 0, length);
            }
        }
        catch (Exception) { }
    }

    // Plays the PC during a switch: waits for TAKE, reads the devices, answers.
    static string Switch(byte[] key, string answer, bool press = true)
    {
        string seen = "";
        using (Link link = Link.Open("127.0.0.1", key, "listen", 8000, port))
        {
            link.Next();
            Thread.Sleep(100);
            int from = Log().Length;
            Flag("go", true);
            string request;
            DateTime end = DateTime.Now.AddSeconds(12);
            while (DateTime.Now < end && (request = link.Next()) != null)
            {
                if (request == "TAKE")
                {
                    seen = Run(key, "devices");
                    if (answer != "") Run(key, answer);
                    break;
                }
                else if (Log().IndexOf("done", from) > 0)
                {
                    break;
                }
            }

            while (DateTime.Now < end && Log().IndexOf("done", from) < 0) Thread.Sleep(50);

            return seen + "#" + Log().Substring(from);
        }
    }

    public LinkTests(MacServer server)
    {
        dir = server.Folder;
        port = server.Port;
        log = server.Log;
    }

    [Fact]
    public void PairingCommandsAndSwitching()
    {
        Assert.True(Link.Hello("127.0.0.1", port) == "Test Mac", "the Mac says its name");

        Flag("closed", true);
        string error = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Assert.True(
            error != null && error.Contains("open Settings"),
            "no pairing while Settings is closed: " + error);
        Flag("closed", false);

        Flag("refuse", true);
        error = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Assert.True(error != null && error.Contains("allow"), "refused on the Mac: " + error);
        Flag("refuse", false);

        string code = "";
        byte[] key = Link.Pair(
            "127.0.0.1",
            "Büro-PC",
            delegate(string shown) { code = shown; },
            port);
        Thread.Sleep(100);
        Assert.True(
            code.Length == 6 && Log().Contains("ask Büro-PC " + code),
            "both show the same code " + code);
        Assert.True(Run(key, "status") == "READY", "status");
        Assert.True(
            Run(key, "devices") == Keyboard + " Test Keyboard\n" + Mouse + " Test Mouse",
            "devices, the keyboard first");

        Commands(key);
        Switches(key);
    }

    static void Commands(byte[] key)
    {
        byte[] wrong = (byte[])key.Clone();
        wrong[0] ^= 1;
        string error = Fails(delegate { Run(wrong, "status"); });
        Assert.True(error != null, "wrong key is refused: " + error);

        int before = Log().Length;
        error = Fails(delegate { Run(key, "release", Tamper()); });
        Assert.True(
            error != null && Log().Length == before,
            "a changed command is refused: " + error);
        Assert.True(
            Run(key, "release " + Mouse) == "" && Log().EndsWith("unpair " + Mouse + "\n"),
            "release one");
    }

    static void Switches(byte[] key)
    {
        string result = Switch(key, "ok");
        Assert.True(
            result.StartsWith(Keyboard + " Test Keyboard#")
            && result.Contains("are on the PC")
            && !result.Contains("unpair " + Mouse),
            "F16 moves only what the Mac has");
        result = Switch(key, "");
        Assert.True(result.Contains("aren't on this Mac"), "F16 with nothing on the Mac");

        Assert.True(Run(key, "grab") == "GRABBED", "grab all");
        result = Switch(key, "fail " + Keyboard);
        Assert.True(
            result.Contains("pair " + Keyboard)
            && result.Contains("Only part")
            && !result.Contains("\npair " + Mouse),
            "only the failed device comes back");

        Assert.True(Run(key, "grab") == "GRABBED", "grab all");
        result = Switch(key, "");
        Assert.True(
            result.Contains("couldn't connect")
            && result.Contains("\npair " + Keyboard)
            && result.Contains("\npair " + Mouse),
            "no answer from the PC: both come back");

        Flag("cable", true);
        result = Switch(key, "");
        Assert.True(
            result.Contains("Unplug the cable") && !result.Contains("unpair"),
            "a cable stops F16");
        Flag("cable", false);

        string report = "pcreport r1-1\n" + new string('x', 300000);
        Assert.True(Run(key, report) == "", "a long report");
        Assert.True(Run(key, "maclog").Contains("to the PC"), "the log");
        Assert.True(Link.Hello("127.0.0.1", 1) == null, "nobody there");
    }
}
