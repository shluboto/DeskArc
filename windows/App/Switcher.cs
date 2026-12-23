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
        // moves the headphones too; null = there are none to move
        public HeadphoneMover Headphones;

        public Switcher(IRadio radio, Action<string, bool> notify, Action released)
        {
            Radio = radio;
            this.notify = notify;
            this.released = released;
        }

        public void Start()
        {
            Thread thread = new Thread(ListenLoop);
            thread.IsBackground = true;
            thread.Start();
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

        internal static Dictionary<ulong, string> NamesIn(string text)
        {
            Dictionary<ulong, string> names = new Dictionary<ulong, string>();
            foreach (string line in text.Split('\n', '|'))
            {
                Match match = Regex.Match(
                    line.Trim(),
                    @"^((?:[0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2})\s+(.+)$");
                string name = match.Groups[2].Value;
                // older settings hold addresses only
                if (match.Success && Address.Find(name, false).Count == 0)
                    names[Address.Parse(match.Groups[1].Value)] = name.Trim();
            }

            return names;
        }

        string Saved()
        {
            List<string> lines = Known.ConvertAll<string>(delegate(ulong address)
            {
                string name;
                string suffix = Names.TryGetValue(address, out name) ? " " + name : "";

                return Address.Join(new List<ulong> { address }) + suffix;
            });

            return string.Join("|", lines.ToArray());
        }

        // One line per device for the Settings window.
        public string[] DeviceList()
        {
            List<string> lines = Known.ConvertAll<string>(delegate(ulong address)
            {
                string name;
                if (!Names.TryGetValue(address, out name))
                    name = Address.Join(new List<ulong> { address });

                string place = Radio.Connected(address) ? "on this PC" : "not on this PC";

                return name + ": " + place;
            });

            return lines.ToArray();
        }

        // mac = its address, key = the secret both computers got when they were connected.
        public void SetMac(string address, byte[] secret)
        {
            key = secret;
            mac = secret.Length == 32 ? address : "";
            Link link = listener;
            if (link != null) link.Dispose();
        }

        public void Stop() { SetMac("", new byte[0]); }

        public string Mac { get { return mac; } }

        public bool Listening { get { return listener != null; } }

        public bool Busy { get { return busy == 1; } }

        public static void Log(string text)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(Config.Dir, "switch.log"),
                    DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception) { }
        }

        public const string Version = "2.10.0";

        // ---- finding the Mac again when its address changes ----
        // Another computer only counts as "the Mac" if it proves that it knows the key.
        readonly object findGate = new object();
        DateTime lastFind = DateTime.MinValue;
        public int FindEvery = 30; // seconds between background searches
        // While the Mac sleeps, the same search and error repeat every few seconds: the
        // log keeps one of each until something changes, so the diagnosis report still
        // shows what happened before.
        string lastSearch;
        string lastListen;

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

            string found = Find(address, true);
            if (found != null) notify("Found the Mac at its new address.", false);

            return found ?? address;
        }

        public string Run(string address, string command, int seconds)
        {
            string name = command.Split('\n')[0];
            try
            {
                using (Link link = Link.Open(address, key, command, seconds * 1000))
                using (new Timer(
                    delegate { link.Dispose(); },
                    null,
                    seconds * 1000,
                    Timeout.Infinite))
                {
                    StringBuilder answer = new StringBuilder();
                    string part;
                    while ((part = link.Next()) != null) answer.Append(part).Append('\n');
                    string text = answer.ToString().Trim();
                    if (name != "maclog" && !name.StartsWith("pcreport"))
                        Log(name + " -> " + text.Replace("\n", " | "));

                    return text;
                }
            }
            catch (Exception error)
            {
                Log(name + ": " + error.Message);
                return "";
            }
        }

        // all: the Mac's whole list. During a switch it names only what it held, which
        // adds to the list instead of replacing it.
        public List<ulong> Devices(string address, bool all = true)
        {
            string text = Run(address, "devices", 12);
            List<ulong> devices = Address.Find(text, true);
            if (devices.Count > 0) Remember(devices, text, all);

            return devices;
        }

        void Remember(List<ulong> devices, string text, bool all)
        {
            string before = Saved();
            if (all)
            {
                Known = devices;
                Names = NamesIn(text);
            }
            else
            {
                foreach (ulong device in devices)
                    if (!Known.Contains(device)) Known.Add(device);

                foreach (KeyValuePair<ulong, string> name in NamesIn(text))
                    Names[name.Key] = name.Value;
            }

            if (Saved() != before) Remembered(Saved());
        }

        // False when another job is still running.
        bool Start(Action<string> job)
        {
            string address = mac;
            if (address == "")
            {
                notify("Connect to the Mac first, in Settings.", true);
                return true;
            }

            if (Interlocked.Exchange(ref busy, 1) == 1) return false;

            Thread thread = new Thread(delegate() { RunJob(job, address); });
            thread.IsBackground = true;
            thread.Start();

            return true;
        }

        void RunJob(Action<string> job, string address)
        {
            try
            {
                job(address);
            }
            catch (Exception error)
            {
                Log(error.ToString());
                notify("Switching failed: " + error.Message, true);
            }
            finally
            {
                Interlocked.Exchange(ref busy, 0);
            }
        }

        public void Test() { Start(TestConnection); }

        void TestConnection(string address)
        {
            address = Reach(address);
            string status = Run(address, "status", 12);
            bool ok = status.Contains("READY");

            notify(ok
                ? "Mac is reachable. " + Devices(address).Count + " device(s) set up."
                : "Mac not ready: " + (status == "" ? "no connection" : status), !ok);
        }

        // Nothing is released until the Mac has confirmed it is ready; on failure the PC
        // takes the devices back.
        public void ToMac() { Start(MoveToMac); }

        void MoveToMac(string address)
        {
            address = Reach(address);
            if (!Run(address, "status", 12).Contains("READY"))
            {
                notify("The Mac isn't reachable. Nothing was changed.", true);
                return;
            }

            List<ulong> devices = Devices(address);
            if (devices.Count == 0)
            {
                notify("No devices set up on the Mac. Nothing was changed.", true);
                return;
            }

            notify(
                "Moving keyboard and mouse to the Mac - click the mouse once to wake it.",
                false);
            Wait(700); // let the shortcut keys come up first
            ReleaseAll(devices);
            string reply = Run(address, "grab", 240);
            if (reply.Contains("GRABBED"))
            {
                notify("Keyboard and mouse are on the Mac.", false);
                if (Headphones != null) Headphones.ToMac(address);
                return;
            }

            TakeBack(address, reply, devices);
        }

        // Whatever reached the Mac stays there; only the rest comes back.
        void TakeBack(string address, string reply, List<ulong> devices)
        {
            List<ulong> back = reply.Contains("FAILED")
                ? Address.Find(reply.Substring(reply.IndexOf("FAILED")), false)
                : new List<ulong>();
            if (back.Count == 0) back = devices;
            notify(back.Count < devices.Count
                ? "Not everything reached the Mac. "
                    + "Taking the rest back - click the mouse once to wake it."
                : "The Mac couldn't connect. "
                    + "Taking them back - click the mouse once to wake it.", true);
            Run(address, "release " + Address.Join(back), 20);

            GrabAll(back);
        }

        public void ToPc() { Start(MoveToPc); }

        void MoveToPc(string address)
        {
            address = Reach(address);
            List<ulong> devices = Devices(address);
            // the Mac is off: fetch the devices it had
            if (devices.Count == 0) devices = Known;
            if (devices.Count == 0)
            {
                notify(
                    "The Mac isn't reachable and hasn't told this PC its devices yet.",
                    true);
                return;
            }

            Run(address, "release", 20);
            List<ulong> failed = GrabAll(devices);
            if (failed.Count == 0)
            {
                if (Headphones != null) Headphones.ToPc(address);
                return;
            }

            foreach (ulong device in failed) Radio.Release(device);
            if (!Run(address, "grab " + Address.Join(failed), 240).Contains("GRABBED"))
                notify("Switch the device off and on, then try again.", true);
        }

        void ReleaseAll(List<ulong> devices)
        {
            foreach (ulong device in devices)
                Log("release " + device.ToString("X12") + ": " + Radio.Release(device));

            released();
        }

        // Connects the devices to the PC; returns the ones that didn't connect.
        List<ulong> GrabAll(List<ulong> devices)
        {
            // The Mac had them until now, so a pairing left on this PC is out of date.
            foreach (ulong device in devices)
            {
                if (!Radio.Connected(device))
                {
                    uint result = Radio.Release(device);
                    Log("drop old pairing " + device.ToString("X12") + ": " + result);
                }
            }

            BeforePairing();
            // The devices work as soon as they are connected, seconds before the last
            // step returns, so that is when it is said.
            string arrived = devices.Count > 1
                ? "Keyboard and mouse are on the PC."
                : "Connected to the PC.";
            int told = 0;
            bool done = false;
            Thread watch = new Thread(delegate()
            {
                while (!done && !devices.TrueForAll(Radio.Connected)) Thread.Sleep(200);
                if (!done && Interlocked.Exchange(ref told, 1) == 0) notify(arrived, false);
            });

            watch.IsBackground = true;
            watch.Start();
            List<ulong> failed = new List<ulong>();
            foreach (ulong device in devices)
                if (!Pairing.Grab(Radio, device, 40, Log, Wait)) failed.Add(device);

            done = true;
            if (failed.Count == 0)
            {
                if (Interlocked.Exchange(ref told, 1) == 0) notify(arrived, false);
            }
            else
            {
                TellPartial(failed.Count < devices.Count);
            }

            return failed;
        }

        void TellPartial(bool someArrived)
        {
            if (someArrived)
            {
                notify("Only part arrived on the PC. "
                    + "The rest goes back to the Mac - click the mouse to wake it.", true);
                return;
            }

            notify("Couldn't connect to the PC. "
                + "If a device stays stuck, plug it into the Mac with its cable.", true);
        }

        // Waits for the Mac's shortcut: the Mac sends TAKE after releasing the devices.
        void ListenLoop()
        {
            int fails = 0;
            while (true)
            {
                string address = mac;
                DateTime began = DateTime.Now;
                if (address != "") address = Listen(address, began, ref fails);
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

        // One "listen" connection, until it ends. Returns the address it used.
        string Listen(string address, DateTime began, ref int fails)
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
                using (Link link = Link.Open(address, key, "listen", 20000))
                {
                    listener = link;
                    lastListen = null;
                    string request;
                    while ((request = link.Next()) != null) Answer(request, address);
                }
            }
            catch (Exception error)
            {
                string text = "listen: " + error.Message;
                if (text != lastListen || (DateTime.Now - began).TotalSeconds >= 15) Log(text);
                lastListen = text;
            }
            finally
            {
                listener = null;
            }

            return address;
        }

        void Answer(string request, string address)
        {
            if (Regex.IsMatch(request, @"^REPORT r[0-9-]+$"))
            {
                string id = request.Substring(7);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Run(address, "pcreport " + id + "\n" + Report(), 15);
                });
            }
            else if (Regex.IsMatch(request, @"^PING p[0-9-]+$"))
            {
                string id = request.Substring(5);
                ThreadPool.QueueUserWorkItem(delegate { Run(address, "pong " + id, 10); });
            }
            else if (request == "TAKE" && !Start(Take))
            {
                // busy: the Mac takes them back at once
                ThreadPool.QueueUserWorkItem(delegate { Run(address, "fail", 12); });
            }
            else if (request == "GIVE")
            {
                Start(Give);
            }
        }

        // The Mac fetches the devices: this PC lets go of them first.
        void Give(string address)
        {
            List<ulong> devices = Devices(address);
            if (devices.Count == 0) devices = Known;
            ReleaseAll(devices);
            Run(address, "released", 12);
            if (Headphones != null) Headphones.ToMac(address);

            notify("Keyboard and mouse are going to the Mac.", false);
        }

        // The Mac has released its devices.
        void Take(string address)
        {
            List<ulong> devices = Devices(address, false);
            if (devices.Count == 0)
            {
                Run(address, "fail", 12);
                return;
            }

            List<ulong> failed = GrabAll(devices);
            foreach (ulong device in failed) Radio.Release(device);

            Run(address, failed.Count == 0 ? "ok" : "fail " + Address.Join(failed), 12);
            if (failed.Count == 0 && Headphones != null) Headphones.ToPc(address);
        }
    }
}
