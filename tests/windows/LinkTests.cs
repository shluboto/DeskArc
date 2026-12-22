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
    static string dir, log;
    static int port;

    static void Is(string what, bool ok) { Check.Is(what, ok); }

    static string Log()
    {
        using (FileStream f = new FileStream(
            log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            return new StreamReader(f).ReadToEnd();
    }

    static void Flag(string n, bool on)
    {
        string p = Path.Combine(dir, n);
        if (on) File.WriteAllText(p, "");
        else File.Delete(p);
        Thread.Sleep(200);
    }

    static string Run(byte[] k, string cmd, int p = 0)
    {
        using (Link l = Link.Open("127.0.0.1", k, cmd, 15000, p == 0 ? port : p))
        {
            List<string> r = new List<string>();
            string s;
            while ((s = l.Next()) != null) r.Add(s);
            return string.Join("\n", r.ToArray());
        }
    }

    static string Fails(Action a)
    {
        try
        {
            a();
            return null;
        }
        catch (Exception e)
        {
            return e.GetType().Name + ": " + e.Message;
        }
    }

    // Passes everything on and flips one bit of the command the PC sends after the handshake.
    static int Tamper()
    {
        TcpListener t = new TcpListener(IPAddress.Loopback, 0);
        t.Start();
        new Thread(delegate()
        {
            try
            {
                TcpClient a = t.AcceptTcpClient(), b = new TcpClient("127.0.0.1", port);
                new Thread(delegate()
                {
                    try
                    {
                        b.GetStream().CopyTo(a.GetStream());
                    }
                    catch (Exception) { }
                    a.Close();
                }) { IsBackground = true }.Start();
                byte[] d = new byte[65536];
                int n, i = 0;
                while ((n = a.GetStream().Read(d, 0, d.Length)) > 0)
                {
                    if (++i >= 2 && n >= 68) d[n - 40] ^= 1;
                    b.GetStream().Write(d, 0, n);
                }
            }
            catch (Exception) { }
        }) { IsBackground = true }.Start();
        return ((IPEndPoint)t.LocalEndpoint).Port;
    }

    // Plays the PC during a switch: waits for TAKE, reads the devices, answers.
    static string Switch(byte[] k, string answer, bool press = true)
    {
        string seen = "";
        using (Link l = Link.Open("127.0.0.1", k, "listen", 8000, port))
        {
            l.Next();
            Thread.Sleep(100);
            int from = Log().Length;
            Flag("go", true);
            string s;
            DateTime end = DateTime.Now.AddSeconds(12);
            while (DateTime.Now < end && (s = l.Next()) != null)
            {
                if (s == "TAKE")
                {
                    seen = Run(k, "devices");
                    if (answer != "") Run(k, answer);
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

    public static void Run(string d, int p, string l)
    {
        dir = d;
        port = p;
        log = l;
        const string M = "4c-57-00-00-00-01", K = "80-4a-00-00-00-02";
        Is("the Mac says its name", Link.Hello("127.0.0.1", port) == "Test Mac");

        Flag("closed", true);
        string e = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Is("no pairing while Settings is closed: " + e,
            e != null && e.Contains("open Settings"));
        Flag("closed", false);

        Flag("refuse", true);
        e = Fails(delegate { Link.Pair("127.0.0.1", "PC", delegate { }, port); });
        Is("refused on the Mac: " + e, e != null && e.Contains("allow"));
        Flag("refuse", false);

        string code = "";
        byte[] k = Link.Pair("127.0.0.1", "Büro-PC", delegate(string c) { code = c; }, port);
        Thread.Sleep(100);
        Is("both show the same code " + code,
            code.Length == 6 && Log().Contains("ask Büro-PC " + code));
        Is("status", Run(k, "status") == "READY");
        Is("devices", Run(k, "devices") == M + " Test Mouse\n" + K + " Test Keyboard");

        byte[] wrong = (byte[])k.Clone();
        wrong[0] ^= 1;
        e = Fails(delegate { Run(wrong, "status"); });
        Is("wrong key is refused: " + e, e != null);

        int before = Log().Length;
        e = Fails(delegate { Run(k, "release", Tamper()); });
        Is("a changed command is refused: " + e, e != null && Log().Length == before);
        Is("release one",
            Run(k, "release " + M) == "" && Log().EndsWith("unpair " + M + "\n"));

        string r = Switch(k, "ok");
        Is("F16 moves only what the Mac has",
            r.StartsWith(K + " Test Keyboard#")
            && r.Contains("are on the PC")
            && !r.Contains("unpair " + M));
        r = Switch(k, "");
        Is("F16 with nothing on the Mac", r.Contains("aren't on this Mac"));

        Is("grab all", Run(k, "grab") == "GRABBED");
        r = Switch(k, "fail " + K);
        Is("only the failed device comes back",
            r.Contains("pair " + K)
            && r.Contains("Only part")
            && !r.Contains("\npair " + M));

        Is("grab all", Run(k, "grab") == "GRABBED");
        r = Switch(k, "");
        Is("no answer from the PC: both come back",
            r.Contains("couldn't connect")
            && r.Contains("\npair " + K)
            && r.Contains("\npair " + M));

        Flag("cable", true);
        r = Switch(k, "");
        Is("a cable stops F16", r.Contains("Unplug the cable") && !r.Contains("unpair"));
        Flag("cable", false);

        Is("a long report", Run(k, "pcreport r1-1\n" + new string('x', 300000)) == "");
        Is("the log", Run(k, "maclog").Contains("to the PC"));
        Check.Is("nobody there", Link.Hello("127.0.0.1", 1) == null);
    }
}
