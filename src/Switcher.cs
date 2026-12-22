// MagicBridge - moves the Bluetooth keyboard and mouse between this PC and a Mac.
// The PC opens the connection to the Mac (Link.cs), so no port is opened on the PC.
using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace MagicBridge
{
    public class Switcher
    {
        readonly Action<string, bool> notify;
        readonly Action released;
        volatile string mac = "";
        volatile byte[] key = new byte[0];
        volatile Link listener;
        int busy;

        // What the tests replace.
        public Action<int> Wait = Thread.Sleep;
        public Func<string[]> Scan = delegate { return new string[0]; };
        public Func<string> Report = delegate { return ""; };
        public readonly IRadio Radio;

        public Switcher(IRadio radio, Action<string, bool> notify, Action released)
        {
            Radio = radio;
            this.notify = notify;
            this.released = released;
        }

        public void Start()
        {
            Thread t = new Thread(ListenLoop);
            t.IsBackground = true;
            t.Start();
        }

        // takes the scroll filter off the entry of a mouse that isn't here
        // (ScrollDriver.Repair)
        public Action BeforePairing = delegate { };
        // called with the new address when the Mac was found at another address
        public Action<string> MacMoved;
        // The Mac's devices and their names as last heard, so they can be fetched and
        // shown while the Mac is off. Remembered saves them in the form Recall reads.
        public List<ulong> Known = new List<ulong>();
        public Dictionary<ulong, string> Names = new Dictionary<ulong, string>();
        public Action<string> Remembered = delegate { };

        public void Recall(string saved)
        {
            Known = Address.Find(saved, false);
            Names = NamesIn(saved);
        }

        static Dictionary<ulong, string> NamesIn(string text)
        {
            Dictionary<ulong, string> d = new Dictionary<ulong, string>();
            foreach (string line in text.Split('\n', '|'))
            {
                Match m = Regex.Match(
                    line.Trim(), @"^((?:[0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2})\s+(.+)$");
                // older settings hold addresses only
                if (m.Success && Address.Find(m.Groups[2].Value, false).Count == 0)
                    d[Address.Parse(m.Groups[1].Value)] = m.Groups[2].Value.Trim();
            }
            return d;
        }

        string Saved()
        {
            return string.Join("|", Known.ConvertAll<string>(delegate(ulong a)
            {
                string n;
                return Address.Join(new List<ulong> { a })
                    + (Names.TryGetValue(a, out n) ? " " + n : "");
            }).ToArray());
        }

        // One line per device for the Settings window.
        public string[] DeviceList()
        {
            return Known.ConvertAll<string>(delegate(ulong a)
            {
                string n;
                if (!Names.TryGetValue(a, out n)) n = Address.Join(new List<ulong> { a });
                return n + ": " + (Radio.Connected(a) ? "on this PC" : "not on this PC");
            }).ToArray();
        }

        // mac = its address, key = the secret both computers got when they were connected.
        public void SetMac(string address, byte[] secret)
        {
            key = secret;
            mac = secret.Length == 32 ? address : "";
            Link l = listener;
            if (l != null) l.Dispose();
        }

        public void Stop() { SetMac("", new byte[0]); }

        public string Mac { get { return mac; } }

        public bool Listening { get { return listener != null; } }

        public bool Busy { get { return busy == 1; } }

        public static void Log(string s)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(Config.Dir, "switch.log"),
                    DateTime.Now.ToString("s") + " " + s + Environment.NewLine);
            }
            catch (Exception) { }
        }

        public const string Version = "2.9.9";

        // ---- finding the Mac again when its address changes ----
        // Another computer only counts as "the Mac" if it proves that it knows the key.
        readonly object findGate = new object();
        DateTime lastFind = DateTime.MinValue;
        public int FindEvery = 30; // seconds between background searches
        // While the Mac sleeps, the same search and error repeat every few seconds: the
        // log keeps one of each until something changes, so the diagnosis report still
        // shows what happened before.
        string lastSearch, lastListen;

        // Looks for the Mac in the local network (the PC's own /24 networks). Returns the
        // new address or null. The background looks at most every 30 s, so a Mac that is
        // off costs little; someone pressing a key is answered at once.
        string Find(string old, bool now)
        {
            lock (findGate)
            {
                if (!now && (DateTime.Now - lastFind).TotalSeconds < FindEvery) return null;
                lastFind = DateTime.Now;
            }
            string[] found = Scan();
            string result = "computers with MagicBridge's port: " + string.Join(", ", found);
            bool quiet = !now && result == lastSearch;
            lastSearch = result;
            if (!quiet)
            {
                Log("looked for the Mac in the network");
                Log(result);
            }
            foreach (string ip in found)
            {
                if (ip == old || Run(ip, "status", 10) == "") continue;
                Log("Mac found at " + ip);
                mac = ip;
                if (MacMoved != null) MacMoved(ip);
                return ip;
            }
            if (!quiet) Log("Mac not found at another address");
            return null;
        }

        // Makes sure the Mac answers, looking for it if it moved. Returns the address to use.
        string Reach(string address)
        {
            if (Run(address, "status", 12) != "") return address;
            string l = Find(address, true);
            if (l != null) notify("Found the Mac at its new address.", false);
            return l ?? address;
        }

        public string Run(string address, string cmd, int seconds)
        {
            string name = cmd.Split('\n')[0];
            try
            {
                using (Link l = Link.Open(address, key, cmd, seconds * 1000))
                using (new Timer(
                    delegate { l.Dispose(); }, null, seconds * 1000, Timeout.Infinite))
                {
                    StringBuilder b = new StringBuilder();
                    string part;
                    while ((part = l.Next()) != null) b.Append(part).Append('\n');
                    string text = b.ToString().Trim();
                    if (name != "maclog" && !name.StartsWith("pcreport"))
                        Log(name + " -> " + text.Replace("\n", " | "));
                    return text;
                }
            }
            catch (Exception e)
            {
                Log(name + ": " + e.Message);
                return "";
            }
        }

        // all: the Mac's whole list. During a switch it names only what it held, which
        // adds to the list instead of replacing it.
        public List<ulong> Devices(string address, bool all = true)
        {
            string text = Run(address, "devices", 12);
            List<ulong> l = Address.Find(text, true);
            if (l.Count > 0)
            {
                string before = Saved();
                if (all)
                {
                    Known = l;
                    Names = NamesIn(text);
                }
                else
                {
                    foreach (ulong a in l) if (!Known.Contains(a)) Known.Add(a);
                    foreach (KeyValuePair<ulong, string> n in NamesIn(text))
                        Names[n.Key] = n.Value;
                }
                if (Saved() != before) Remembered(Saved());
            }
            return l;
        }

        // False when another job is still running.
        bool Start(Action<string> job)
        {
            string address = mac;
            if (address == "")
            {
                notify("Set up the Mac connection first (tray menu).", true);
                return true;
            }
            if (Interlocked.Exchange(ref busy, 1) == 1) return false;
            Thread t = new Thread(delegate()
            {
                try
                {
                    job(address);
                }
                catch (Exception e)
                {
                    Log(e.ToString());
                    notify("Switching failed: " + e.Message, true);
                }
                finally
                {
                    Interlocked.Exchange(ref busy, 0);
                }
            });
            t.IsBackground = true;
            t.Start();
            return true;
        }

        public void Test()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                string s = Run(m, "status", 12);
                bool ok = s.Contains("READY");
                notify(ok
                    ? "Mac is reachable. " + Devices(m).Count + " device(s) set up."
                    : "Mac not ready: " + (s == "" ? "no connection" : s), !ok);
            });
        }

        // Nothing is released until the Mac has confirmed it is ready; on failure the PC
        // takes the devices back.
        public void ToMac()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                if (!Run(m, "status", 12).Contains("READY"))
                {
                    notify("The Mac isn't reachable. Nothing was changed.", true);
                    return;
                }
                List<ulong> d = Devices(m);
                if (d.Count == 0)
                {
                    notify("No devices set up on the Mac. Nothing was changed.", true);
                    return;
                }
                notify(
                    "Moving keyboard and mouse to the Mac - click the mouse once to wake it.",
                    false);
                Wait(700); // let the shortcut keys come up first
                foreach (ulong a in d)
                    Log("release " + a.ToString("X12") + ": " + Radio.Release(a));
                released();

                string r = Run(m, "grab", 240);
                if (r.Contains("GRABBED"))
                {
                    notify("Keyboard and mouse are on the Mac.", false);
                    return;
                }
                // Whatever reached the Mac stays there; only the rest comes back.
                List<ulong> back = r.Contains("FAILED")
                    ? Address.Find(r.Substring(r.IndexOf("FAILED")), false)
                    : new List<ulong>();
                if (back.Count == 0) back = d;
                notify(back.Count < d.Count
                    ? "Not everything reached the Mac. "
                        + "Taking the rest back - click the mouse once to wake it."
                    : "The Mac couldn't connect. "
                        + "Taking them back - click the mouse once to wake it.", true);
                Run(m, "release " + Address.Join(back), 20);
                GrabAll(back);
            });
        }

        public void ToPc()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                List<ulong> d = Devices(m);
                if (d.Count == 0) d = Known; // the Mac is off: fetch the devices it had
                if (d.Count == 0)
                {
                    notify(
                        "The Mac isn't reachable and hasn't told this PC its devices yet.",
                        true);
                    return;
                }
                Run(m, "release", 20);
                List<ulong> failed = GrabAll(d);
                if (failed.Count > 0)
                {
                    foreach (ulong a in failed) Radio.Release(a);
                    if (!Run(m, "grab " + Address.Join(failed), 240).Contains("GRABBED"))
                        notify("Switch the device off and on, then try again.", true);
                }
            });
        }

        // Connects the devices to the PC; returns the ones that didn't connect.
        List<ulong> GrabAll(List<ulong> d)
        {
            // The Mac had them until now, so a pairing left on this PC is out of date.
            foreach (ulong a in d)
            {
                if (!Radio.Connected(a))
                    Log("drop old pairing " + a.ToString("X12") + ": " + Radio.Release(a));
            }
            BeforePairing();
            // The devices work as soon as they are connected, seconds before the last
            // step returns, so that is when it is said.
            string arrived = d.Count > 1
                ? "Keyboard and mouse are on the PC."
                : "Connected to the PC.";
            int told = 0;
            bool done = false;
            Thread watch = new Thread(delegate()
            {
                while (!done && !d.TrueForAll(Radio.Connected)) Thread.Sleep(200);
                if (!done && Interlocked.Exchange(ref told, 1) == 0) notify(arrived, false);
            });
            watch.IsBackground = true;
            watch.Start();

            List<ulong> failed = new List<ulong>();
            foreach (ulong a in d) if (!Pairing.Grab(Radio, a, 40, Log, Wait)) failed.Add(a);
            done = true;
            if (failed.Count == 0)
            {
                if (Interlocked.Exchange(ref told, 1) == 0) notify(arrived, false);
            }
            else if (failed.Count < d.Count)
            {
                notify("Only part arrived on the PC. "
                    + "The rest goes back to the Mac - click the mouse to wake it.", true);
            }
            else
            {
                notify("Couldn't connect to the PC. "
                    + "If a device stays stuck, plug it into the Mac with its cable.", true);
            }
            return failed;
        }

        // Waits for the Mac's shortcut: the Mac sends TAKE after releasing the devices.
        void ListenLoop()
        {
            int fails = 0;
            while (true)
            {
                string address = mac;
                DateTime began = DateTime.Now;
                if (address != "")
                {
                    try
                    {
                        if (fails >= 1)
                        {
                            // the Mac may have a new address
                            fails = 0;
                            Find(address, false);
                            address = mac;
                        }
                        // the Mac sends a sign of life every few seconds
                        using (Link l = Link.Open(address, key, "listen", 20000))
                        {
                            listener = l;
                            lastListen = null;
                            string req;
                            while ((req = l.Next()) != null)
                            {
                                if (Regex.IsMatch(req, @"^REPORT r[0-9-]+$"))
                                {
                                    string id = req.Substring(7), a2 = address;
                                    ThreadPool.QueueUserWorkItem(delegate
                                    {
                                        Run(a2, "pcreport " + id + "\n" + Report(), 15);
                                    });
                                }
                                else if (Regex.IsMatch(req, @"^PING p[0-9-]+$"))
                                {
                                    string id = req.Substring(5), a2 = address;
                                    ThreadPool.QueueUserWorkItem(delegate
                                    {
                                        Run(a2, "pong " + id, 10);
                                    });
                                }
                                else if (req == "TAKE" && !Start(Take))
                                {
                                    // busy: the Mac takes them back at once
                                    string a2 = address;
                                    ThreadPool.QueueUserWorkItem(delegate
                                    {
                                        Run(a2, "fail", 12);
                                    });
                                }
                                else if (req == "GIVE")
                                {
                                    Start(Give);
                                }
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        string s = "listen: " + e.Message;
                        if (s != lastListen || (DateTime.Now - began).TotalSeconds >= 15)
                            Log(s);
                        lastListen = s;
                    }
                    finally
                    {
                        listener = null;
                    }
                }
                if (address != "" && (DateTime.Now - began).TotalSeconds >= 15)
                {
                    fails = 0;
                    lastSearch = null;
                }
                else if (address != "")
                {
                    fails++;
                }
                Wait(address == "" ? 1000 : 5000);
            }
        }

        // The Mac fetches the devices: this PC lets go of them first.
        void Give(string m)
        {
            List<ulong> d = Devices(m);
            if (d.Count == 0) d = Known;
            foreach (ulong a in d)
                Log("release " + a.ToString("X12") + ": " + Radio.Release(a));
            released();
            Run(m, "released", 12);
            notify("Keyboard and mouse are going to the Mac.", false);
        }

        // The Mac has released its devices.
        void Take(string m)
        {
            List<ulong> d = Devices(m, false);
            if (d.Count == 0)
            {
                Run(m, "fail", 12);
                return;
            }
            List<ulong> failed = GrabAll(d);
            foreach (ulong a in failed) Radio.Release(a);
            Run(m, failed.Count == 0 ? "ok" : "fail " + Address.Join(failed), 12);
        }
    }
}
