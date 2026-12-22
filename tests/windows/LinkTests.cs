// The Windows connection code against the real Mac connection code (tests/mac/server).
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Threading;
using MagicBridge;

static class LinkTests
{
    const string Mouse = "4c-57-00-00-00-01";
    const string Keyboard = "80-4a-00-00-00-02";
    static string dir;
    static string log;
    static int port;

    static void Is(string what, bool ok) { Check.Is(what, ok); }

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

    public static void Run(string dataDir, int serverPort, string logFile)
    {
        dir = dataDir;
        port = serverPort;
        log = logFile;
        Is("the Mac says its name", Link.Hello("127.0.0.1", port) == "Test Mac");

        Flag("closed", true);
        string error = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Is("no pairing while Settings is closed: " + error,
            error != null && error.Contains("open Settings"));
        Flag("closed", false);

        Flag("refuse", true);
        error = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Is("refused on the Mac: " + error, error != null && error.Contains("allow"));
        Flag("refuse", false);

        string code = "";
        byte[] key = Link.Pair(
            "127.0.0.1",
            "Büro-PC",
            delegate(string shown) { code = shown; },
            port);
        Thread.Sleep(100);
        Is("both show the same code " + code,
            code.Length == 6 && Log().Contains("ask Büro-PC " + code));
        Is("status", Run(key, "status") == "READY");
        Is("devices",
            Run(key, "devices") == Mouse + " Test Mouse\n" + Keyboard + " Test Keyboard");

        Commands(key);
        Switches(key);
    }

    static void Commands(byte[] key)
    {
        byte[] wrong = (byte[])key.Clone();
        wrong[0] ^= 1;
        string error = Fails(delegate { Run(wrong, "status"); });
        Is("wrong key is refused: " + error, error != null);

        int before = Log().Length;
        error = Fails(delegate { Run(key, "release", Tamper()); });
        Is("a changed command is refused: " + error, error != null && Log().Length == before);
        Is("release one",
            Run(key, "release " + Mouse) == "" && Log().EndsWith("unpair " + Mouse + "\n"));
    }

    static void Switches(byte[] key)
    {
        string result = Switch(key, "ok");
        Is("F16 moves only what the Mac has",
            result.StartsWith(Keyboard + " Test Keyboard#")
            && result.Contains("are on the PC")
            && !result.Contains("unpair " + Mouse));
        result = Switch(key, "");
        Is("F16 with nothing on the Mac", result.Contains("aren't on this Mac"));

        Is("grab all", Run(key, "grab") == "GRABBED");
        result = Switch(key, "fail " + Keyboard);
        Is("only the failed device comes back",
            result.Contains("pair " + Keyboard)
            && result.Contains("Only part")
            && !result.Contains("\npair " + Mouse));

        Is("grab all", Run(key, "grab") == "GRABBED");
        result = Switch(key, "");
        Is("no answer from the PC: both come back",
            result.Contains("couldn't connect")
            && result.Contains("\npair " + Keyboard)
            && result.Contains("\npair " + Mouse));

        Flag("cable", true);
        result = Switch(key, "");
        Is("a cable stops F16",
            result.Contains("Unplug the cable") && !result.Contains("unpair"));
        Flag("cable", false);

        string report = "pcreport r1-1\n" + new string('x', 300000);
        Is("a long report", Run(key, report) == "");
        Is("the log", Run(key, "maclog").Contains("to the PC"));
        Check.Is("nobody there", Link.Hello("127.0.0.1", 1) == null);
    }
}
