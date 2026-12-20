// MagicBridge - moves the Bluetooth keyboard and mouse between this PC and a Mac. EXPERIMENTAL.
// The PC opens an SSH connection to the Mac, so no port is opened on the PC.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace MagicBridge
{
    public static class Bluetooth
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEMTIME { public ushort a, b, c, d, e, f, g, h; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVICE_INFO
        {
            public uint dwSize; public ulong Address; public uint Class;
            public int fConnected, fRemembered, fAuthenticated;
            public SYSTEMTIME seen, used;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }
        delegate bool AuthProc(IntPtr param, IntPtr p);

        [DllImport("bthprops.cpl")] static extern uint BluetoothGetDeviceInfo(IntPtr radio, ref DEVICE_INFO i);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRemoveDevice(ref ulong addr);
        [DllImport("bthprops.cpl")] static extern uint BluetoothAuthenticateDeviceEx(IntPtr wnd, IntPtr radio, ref DEVICE_INFO i, IntPtr oob, int req);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRegisterForAuthenticationEx(ref DEVICE_INFO i, out IntPtr reg, AuthProc cb, IntPtr p);
        [DllImport("bthprops.cpl")] static extern bool BluetoothUnregisterAuthentication(IntPtr reg);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSendAuthenticationResponseEx(IntPtr radio, byte[] resp);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSetServiceState(IntPtr radio, ref DEVICE_INFO i, ref Guid svc, uint flags);

        public static bool KeyboardCode;                                // pair keyboards with a typed code
        public static Action<string> ShowCode = delegate { };           // shows the code to type; null hides it
        public static readonly List<ulong> Keyboards = new List<ulong>(); // known by the name the Mac gives them

        public static ulong Parse(string s) { return Convert.ToUInt64(Regex.Replace(s, "[^0-9A-Fa-f]", ""), 16); }

        public static string Describe(ulong addr)
        {
            DEVICE_INFO i = Info(addr);
            return "\"" + i.szName + "\" connected=" + (i.fConnected != 0) + " paired=" + (i.fAuthenticated != 0) + " remembered=" + (i.fRemembered != 0);
        }

        static DEVICE_INFO Info(ulong addr)
        {
            DEVICE_INFO i = new DEVICE_INFO();
            i.dwSize = (uint)Marshal.SizeOf(typeof(DEVICE_INFO)); i.Address = addr; i.szName = "";
            BluetoothGetDeviceInfo(IntPtr.Zero, ref i);
            return i;
        }

        public static bool Paired(ulong addr) { return Info(addr).fAuthenticated != 0; }
        public static bool Connected(ulong addr) { DEVICE_INFO i = Info(addr); return i.fAuthenticated != 0 && i.fConnected != 0; }
        public static uint Release(ulong addr) { return BluetoothRemoveDevice(ref addr); }

        // Pairs with one known address. Only that address can trigger the automatic confirmation.
        public static bool Grab(ulong addr, int seconds, Action<string> log)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            bool fresh = false; // paired by this call: never treat that pairing as a leftover
            while (DateTime.UtcNow < end)
            {
                if (Connected(addr)) return true;
                DEVICE_INFO i = Info(addr);
                if (i.fAuthenticated == 0)
                {
                    IntPtr reg;
                    AuthProc cb = delegate(IntPtr param, IntPtr p) { return Answer(addr, p, log); };
                    uint r = BluetoothRegisterForAuthenticationEx(ref i, out reg, cb, IntPtr.Zero);
                    // 4 = general bonding: Windows keeps the key. With 0 (no bonding) a device can't reconnect after its connection drops.
                    // 5 = the same, and the pairing must be confirmed with a code.
                    int need = KeyboardCode && Keyboards.Contains(addr) ? 5 : 4;
                    uint a = BluetoothAuthenticateDeviceEx(IntPtr.Zero, IntPtr.Zero, ref i, IntPtr.Zero, need);
                    ShowCode(null);
                    if (r == 0) BluetoothUnregisterAuthentication(reg);
                    GC.KeepAlive(cb);
                    log("pair " + addr.ToString("X12") + ": requested " + need + ", register " + r + ", result " + a);
                    if (a == 0) fresh = true;
                }
                i = Info(addr);
                if (i.fAuthenticated != 0)
                {
                    Guid hid = new Guid("00001124-0000-1000-8000-00805F9B34FB");
                    log("keyboard/mouse service: " + BluetoothSetServiceState(IntPtr.Zero, ref i, ref hid, 1));
                    for (int t = 0; t < (fresh ? 40 : 10); t++) { if (Connected(addr)) return true; Thread.Sleep(500); }
                    // An old pairing that won't connect: the device has since been paired elsewhere. Start over.
                    // A pairing made just now stays; the device may simply need a moment.
                    if (!fresh) log("old pairing doesn't connect, removing it: " + Release(addr));
                    else log("paired, waiting for it to connect");
                }
                Thread.Sleep(1000);
            }
            return Connected(addr);
        }

        static bool Answer(ulong addr, IntPtr p, Action<string> log)
        {
            int baseSize = Marshal.SizeOf(typeof(DEVICE_INFO));
            if ((ulong)Marshal.ReadInt64(p, 8) != addr) return false;
            int method = Marshal.ReadInt32(p, baseSize);
            log("pairing method " + method + ", device can " + Marshal.ReadInt32(p, baseSize + 4) + ", device asks for " + Marshal.ReadInt32(p, baseSize + 8));
            if (method == 4) ShowCode(Marshal.ReadInt32(p, baseSize + 12).ToString("D6")); // has to be typed on the keyboard
            byte[] r = new byte[48];
            BitConverter.GetBytes(addr).CopyTo(r, 0);
            BitConverter.GetBytes(method).CopyTo(r, 8);
            if (method == 1) { for (int k = 0; k < 4; k++) r[12 + k] = (byte)'0'; r[28] = 4; } // old PIN devices: 0000
            else BitConverter.GetBytes(Marshal.ReadInt32(p, baseSize + 12)).CopyTo(r, 12);
            return BluetoothSendAuthenticationResponseEx(IntPtr.Zero, r) == 0;
        }
    }

    public class Switcher
    {
        readonly Action<string, bool> notify; readonly Action released;
        volatile string mac = ""; volatile Process listener; int busy;

        public Switcher(Action<string, bool> notify, Action released)
        {
            this.notify = notify; this.released = released;
            Thread t = new Thread(ListenLoop); t.IsBackground = true; t.Start();
        }

        public Action<string> MacMoved; // called with the new login when the Mac was found at another address

        public static bool ValidLogin(string s) { return Regex.IsMatch(s, @"^[A-Za-z0-9_.][A-Za-z0-9_.-]*@[A-Za-z0-9][A-Za-z0-9.-]*$"); }

        public void SetMac(string login) { SetMac(login, false); }

        // fresh = just connected with "Connect to Mac...": remember this Mac's identity anew.
        public void SetMac(string login, bool fresh)
        {
            mac = ValidLogin(login) ? login : "";
            if (mac != "" && (fresh || !Pinned)) Pin(mac.Substring(mac.IndexOf('@') + 1));
            Process p = listener; if (p != null) try { p.Kill(); } catch (Exception) { }
        }

        public void Stop() { SetMac(""); }
        public bool Busy { get { return busy == 1; } }

        public static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(Config.Dir, "switch.log"), DateTime.Now.ToString("s") + " " + s + Environment.NewLine); }
            catch (Exception) { }
        }

        static Process Ssh(string login, string cmd) { return Ssh(login, cmd, false); }

        static Process Ssh(string login, string cmd, bool input)
        {
            string exe = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows", "System32\\OpenSSH\\ssh.exe");
            ProcessStartInfo s = new ProcessStartInfo(exe,
                (input ? "" : "-n ") + "-o BatchMode=yes -o IdentitiesOnly=yes -o ConnectTimeout=5 -o ServerAliveInterval=5 -o ServerAliveCountMax=2 "
                + (Pinned ? "-o HostKeyAlias=" + Alias + " -o UserKnownHostsFile=\"" + KnownHosts + "\" -o StrictHostKeyChecking=yes " : "-o StrictHostKeyChecking=accept-new ")
                + "-i \"" + Config.KeyFile + "\" " + login + " " + cmd);
            s.UseShellExecute = false; s.CreateNoWindow = true; s.RedirectStandardOutput = true; s.RedirectStandardInput = input;
            return Process.Start(s);
        }

        // Sends text to the Mac (used for the PC part of the diagnosis report).
        static void Send(string login, string cmd, string text)
        {
            try
            {
                using (Process p = Ssh(login, cmd, true))
                {
                    p.StandardInput.Write(text.Replace("\r\n", "\n")); p.StandardInput.Close();
                    if (!p.WaitForExit(15000)) p.Kill();
                }
            }
            catch (Exception e) { Log("send report: " + e.Message); }
        }

        // ---- diagnosis report ----
        public const string Version = "1.1.0";

        static string Tail(string file, int n)
        {
            try
            {
                string[] l = File.ReadAllLines(Path.Combine(Config.Dir, file));
                return string.Join("\n", l, Math.Max(0, l.Length - n), Math.Min(n, l.Length));
            }
            catch (Exception) { return "(none)"; }
        }

        static string Windows()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
                    return k.GetValue("ProductName") + " " + k.GetValue("DisplayVersion") + " build " + k.GetValue("CurrentBuild") + ", " + Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            }
            catch (Exception) { return Environment.OSVersion.ToString(); }
        }

        static string ScrollDriver()
        {
            StringBuilder r = new StringBuilder("scroll driver: ");
            try
            {
                using (RegistryKey s = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                    r.Append(s == null ? "NOT installed" : "installed");
                r.Append(", file " + (File.Exists(Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows", "System32\\drivers\\applewirelessmouse.sys")) ? "present" : "MISSING"));
                ProcessStartInfo q = new ProcessStartInfo("schtasks.exe", "/query /tn \"MagicBridge mouse repair\"");
                q.UseShellExecute = false; q.CreateNoWindow = true; q.RedirectStandardOutput = true;
                using (Process p = Process.Start(q)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(5000); r.Append(", repair task " + (p.ExitCode == 0 ? "present" : "MISSING")); }
                using (RegistryKey bt = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                    if (bt != null)
                        foreach (string dev in bt.GetSubKeyNames())
                        {
                            if (dev.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) < 0 ||
                                !Regex.IsMatch(dev, "PID&(0323|0269|0310|030D)", RegexOptions.IgnoreCase)) continue;
                            using (RegistryKey d = bt.OpenSubKey(dev))
                                foreach (string inst in d.GetSubKeyNames())
                                    try
                                    {
                                        using (RegistryKey i = d.OpenSubKey(inst))
                                        {
                                            string[] f = i == null ? null : i.GetValue("LowerFilters") as string[];
                                            r.Append("\n  mouse " + inst + ": filter " + (f != null && Array.IndexOf(f, "applewirelessmouse") >= 0 ? "set" : "MISSING"));
                                        }
                                    }
                                    catch (Exception) { }
                        }
            }
            catch (Exception e) { r.Append(" (" + e.Message + ")"); }
            return r.ToString();
        }

        // withMac: also ask the Mac for its state (the Mac's own report already has that).
        public string Report(bool withMac)
        {
            StringBuilder r = new StringBuilder();
            string m = mac;
            r.Append("===== MagicBridge PC " + Version + ", " + DateTime.Now.ToString("s") + "\n");
            r.Append("Windows: " + Windows() + "\n");
            try { r.Append("settings: " + string.Join(" ", File.ReadAllLines(Path.Combine(Config.Dir, "settings.ini"))) + "\n"); } catch (Exception) { }
            int ssh = 0; foreach (Process p in Process.GetProcessesByName("ssh")) { ssh++; p.Dispose(); }
            r.Append("Mac: " + (m == "" ? "(not connected)" : m) + ", identity saved: " + Pinned + ", listening: " + (listener != null) + ", ssh processes: " + ssh + ", busy: " + Busy + "\n");
            List<string> apple = new List<string>();
            foreach (RawDevice d in Native.AppleDevices()) apple.Add(Native.ShortId(d.Name) + (d.Type == 0 ? " mouse" : d.Type == 1 ? " keyboard" : " other"));
            r.Append("Apple input devices on this PC: " + (apple.Count == 0 ? "none" : string.Join(", ", apple.ToArray())) + "\n");
            r.Append(ScrollDriver() + "\n");
            if (m != "")
            {
                if (withMac) r.Append("Mac status: " + Run(m, "status", 12).Replace("\n", " | ") + "\n");
                foreach (ulong a in Devices(m)) r.Append("  " + Join(new List<ulong> { a }) + " on PC: " + Bluetooth.Describe(a) + "\n");
                if (withMac) r.Append("--- Mac log\n" + Run(m, "maclog", 12) + "\n");
            }
            r.Append("--- PC switch.log\n" + Tail("switch.log", 40) + "\n");
            r.Append("--- PC brightness.log\n" + Tail("brightness.log", 8) + "\n");
            return r.ToString();
        }

        // Puts a copy of the PC report on the Mac, so the Mac's menu can include it.
        public void PushReport(string text)
        {
            string m = mac;
            if (m != "") Send(m, "pcreport manual", text);
        }

        // ---- finding the Mac again when its address changes ----
        // The Mac's SSH host key is kept under a fixed name, so a computer at another address only counts
        // as "the Mac" if it proves it holds that key (and accepts MagicBridge's own key).
        const string Alias = "magicbridge-mac";
        static string KnownHosts { get { return Path.Combine(Config.Dir, "known_hosts"); } }
        static bool Pinned { get { try { return new FileInfo(KnownHosts).Length > 0; } catch (Exception) { return false; } } }

        static void Pin(string host)
        {
            try
            {
                string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh\\known_hosts");
                if (!File.Exists(user)) return;
                string exe = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows", "System32\\OpenSSH\\ssh-keygen.exe");
                ProcessStartInfo s = new ProcessStartInfo(exe, "-F " + host + " -f \"" + user + "\"");
                s.UseShellExecute = false; s.CreateNoWindow = true; s.RedirectStandardOutput = true;
                List<string> keys = new List<string>();
                using (Process p = Process.Start(s))
                {
                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        line = line.Trim(); int sp = line.IndexOf(' ');
                        if (line.StartsWith("#") || sp < 0) continue;
                        keys.Add(Alias + line.Substring(sp));
                    }
                    p.WaitForExit(5000);
                }
                if (keys.Count > 0) { File.WriteAllLines(KnownHosts, keys.ToArray()); Log("Mac identity saved (" + keys.Count + " key(s) from " + host + ")"); }
            }
            catch (Exception e) { Log("pin: " + e.Message); }
        }

        static readonly object findGate = new object();
        static DateTime lastFind = DateTime.MinValue;

        // Looks for the Mac in the local network (the PC's own /24 networks). Returns the new login or null.
        string Find(string login)
        {
            lock (findGate)
            {
                if (!Pinned || (DateTime.Now - lastFind).TotalSeconds < 30) return null;
                lastFind = DateTime.Now;
            }
            string user = login.Substring(0, login.IndexOf('@'));
            Log("looking for the Mac in the network...");
            List<string> open = new List<string>();
            List<Socket> socks = new List<Socket>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = u.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue;
                        for (int i = 1; i < 255; i++)
                        {
                            if (i == b[3]) continue;
                            IPAddress ip = new IPAddress(new byte[] { b[0], b[1], b[2], (byte)i });
                            Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                            socks.Add(s);
                            try
                            {
                                s.BeginConnect(new IPEndPoint(ip, 22), delegate(IAsyncResult ar)
                                {
                                    try { ((Socket)ar.AsyncState).EndConnect(ar); lock (open) open.Add(ip.ToString()); } catch (Exception) { }
                                }, s);
                            }
                            catch (Exception) { }
                        }
                    }
                }
                Thread.Sleep(1500);
            }
            finally { foreach (Socket s in socks) try { s.Close(); } catch (Exception) { } }
            string[] found; lock (open) found = open.ToArray();
            Log("computers with SSH: " + string.Join(", ", found));
            foreach (string ip in found)
            {
                string l = user + "@" + ip;
                if (l == login) continue;
                if (Run(l, "status", 10) != "")
                {
                    Log("Mac found at " + ip);
                    mac = l;
                    if (MacMoved != null) MacMoved(l);
                    return l;
                }
            }
            Log("Mac not found");
            return null;
        }

        // Makes sure the Mac answers, looking for it if it moved. Returns the login to use.
        string Reach(string login)
        {
            if (Run(login, "status", 12) != "") return login;
            string l = Find(login);
            if (l != null) notify("Found the Mac at its new address.", false);
            return l ?? login;
        }

        static string Run(string login, string cmd, int seconds)
        {
            try
            {
                using (Process p = Ssh(login, cmd))
                {
                    string text = "";
                    Thread r = new Thread(delegate() { try { text = p.StandardOutput.ReadToEnd(); } catch (Exception) { } });
                    r.IsBackground = true; r.Start();
                    if (!p.WaitForExit(seconds * 1000)) { p.Kill(); Log(cmd + ": no answer in time"); return ""; }
                    r.Join(2000);
                    Log(cmd + " -> " + text.Trim().Replace("\n", " | "));
                    return text.Trim();
                }
            }
            catch (Exception e) { Log(cmd + ": " + e.Message); return ""; }
        }

        static List<ulong> Devices(string login)
        {
            List<ulong> l = new List<ulong>();
            foreach (Match m in Regex.Matches(Run(login, "devices", 12), @"\b((?:[0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2})\b([^\r\n]*)"))
            {
                ulong a = Bluetooth.Parse(m.Groups[1].Value);
                l.Add(a);
                if (Regex.IsMatch(m.Groups[2].Value, "keyboard|tastatur", RegexOptions.IgnoreCase) && !Bluetooth.Keyboards.Contains(a)) Bluetooth.Keyboards.Add(a);
            }
            return l;
        }

        void Start(Action<string> job)
        {
            string login = mac;
            if (login == "") { notify("Set up the Mac connection first (tray menu).", true); return; }
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            Thread t = new Thread(delegate()
            {
                try { job(login); }
                catch (Exception e) { Log(e.ToString()); notify("Switching failed: " + e.Message, true); }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
            t.IsBackground = true; t.Start();
        }

        public void Test()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                string s = Run(m, "status", 12);
                bool ok = s.Contains("READY");
                notify(ok ? "Mac is reachable. " + Devices(m).Count + " device(s) set up." : "Mac not ready: " + (s == "" ? "no SSH connection" : s), !ok);
            });
        }

        // Nothing is released until the Mac has confirmed it is ready; on failure the PC takes the devices back.
        public void ToMac()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                if (!Run(m, "status", 12).Contains("READY")) { notify("The Mac isn't reachable. Nothing was changed.", true); return; }
                List<ulong> d = Devices(m);
                if (d.Count == 0) { notify("No devices set up on the Mac. Nothing was changed.", true); return; }
                notify("Moving keyboard and mouse to the Mac - click the mouse once to wake it.", false);
                Thread.Sleep(700); // let the shortcut keys come up first
                foreach (ulong a in d) Log("release " + a.ToString("X12") + ": " + Bluetooth.Release(a));
                released();
                string r = Run(m, "grab", 240);
                if (r.Contains("GRABBED")) { notify("Keyboard and mouse are on the Mac.", false); return; }
                // Whatever reached the Mac stays there; only the rest comes back.
                List<ulong> back = r.Contains("FAILED") ? Addresses(r.Substring(r.IndexOf("FAILED"))) : new List<ulong>();
                if (back.Count == 0) back = d;
                notify(back.Count < d.Count ? "Not everything reached the Mac. Taking the rest back - click the mouse once to wake it."
                                            : "The Mac couldn't connect. Taking them back - click the mouse once to wake it.", true);
                Run(m, "release " + Join(back), 20);
                GrabAll(back);
            });
        }

        public void ToPc()
        {
            Start(delegate(string m)
            {
                m = Reach(m);
                List<ulong> d = Devices(m);
                if (d.Count == 0) { notify("The Mac isn't reachable or has no devices set up.", true); return; }
                Run(m, "release", 20);
                List<ulong> failed = GrabAll(d);
                if (failed.Count > 0) { foreach (ulong a in failed) Bluetooth.Release(a); Run(m, "grab " + Join(failed), 240); }
            });
        }

        // Connects the devices to the PC; returns the ones that didn't connect.
        List<ulong> GrabAll(List<ulong> d)
        {
            List<ulong> failed = new List<ulong>();
            foreach (ulong a in d) if (!Bluetooth.Grab(a, 40, Log)) failed.Add(a);
            if (failed.Count == 0) notify(d.Count > 1 ? "Keyboard and mouse are on the PC." : "Connected to the PC.", false);
            else if (failed.Count < d.Count) notify("Only part arrived on the PC. The rest goes back to the Mac - click the mouse to wake it.", true);
            else notify("Couldn't connect to the PC. If a device stays stuck, plug it into the Mac with its cable.", true);
            return failed;
        }

        static List<ulong> Addresses(string s)
        {
            List<ulong> l = new List<ulong>();
            foreach (Match x in Regex.Matches(s, @"\b([0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2}\b")) l.Add(Bluetooth.Parse(x.Value));
            return l;
        }

        static string Join(List<ulong> l)
        {
            List<string> s = new List<string>();
            foreach (ulong a in l) s.Add(Regex.Replace(a.ToString("x12"), "(..)(?!$)", "$1-"));
            return string.Join(" ", s.ToArray());
        }

        // Waits for the Mac's shortcut: the Mac script prints TAKE after releasing the devices.
        void ListenLoop()
        {
            int fails = 0;
            while (true)
            {
                string login = mac;
                DateTime began = DateTime.Now;
                if (login != "")
                    try
                    {
                        if (fails >= 3) { fails = 0; Find(login); login = mac; } // the Mac may have a new address
                        using (Process p = Ssh(login, "listen"))
                        {
                            listener = p;
                            string line;
                            while ((line = p.StandardOutput.ReadLine()) != null)
                            {
                                string req = line.Trim();
                                if (Regex.IsMatch(req, @"^REPORT r[0-9-]+$"))
                                {
                                    string id = req.Substring(7), l2 = login;
                                    ThreadPool.QueueUserWorkItem(delegate { Send(l2, "pcreport " + id, Report(false)); });
                                }
                                else if (req == "TAKE")
                                    Start(delegate(string m)
                                    {
                                        List<ulong> d = Devices(m);
                                        if (d.Count == 0) { Run(m, "fail", 12); return; }
                                        // The Mac had them until now, so a pairing left on this PC is out of date.
                                        foreach (ulong a in d) if (!Bluetooth.Connected(a)) Log("drop old pairing " + a.ToString("X12") + ": " + Bluetooth.Release(a));
                                        List<ulong> failed = GrabAll(d);
                                        foreach (ulong a in failed) Bluetooth.Release(a);
                                        Run(m, failed.Count == 0 ? "ok" : "fail " + Join(failed), 12);
                                    });
                            }
                        }
                    }
                    catch (Exception e) { Log("listen: " + e.Message); }
                    finally { listener = null; }
                if (login != "") fails = (DateTime.Now - began).TotalSeconds < 15 ? fails + 1 : 0;
                Thread.Sleep(5000);
            }
        }
    }
}
