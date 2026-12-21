// MagicBridge - Windows calls: sending keys, finding Apple devices, brightness.
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MagicBridge
{
    public class RawDevice { public IntPtr Handle; public uint Type; public string Name = ""; public ushort Page, Usage; }

    public static class Native
    {
        public static readonly IntPtr Tag = new IntPtr(0x4D425247);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public int x, y, mouseData, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x, y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICELIST { public IntPtr hDevice; public uint dwType; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string desc; }

        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        delegate bool MonitorProc(IntPtr mon, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint c, uint t);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int size; public RECT mon, work; public int flags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        static int fsTick; static bool fsLast;
        // True when the window in front covers its whole screen (games, also full-screen videos).
        public static bool ForegroundFullScreen()
        {
            int now = Environment.TickCount;
            if (unchecked(now - fsTick) < 500 && fsTick != 0) return fsLast;
            fsTick = now; fsLast = false;
            int st;
            if (SHQueryUserNotificationState(out st) == 0 && st == 3) return fsLast = true; // exclusive full screen (Direct3D)
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow()) return false;
            StringBuilder c = new StringBuilder(64); GetClassName(h, c, 64);
            string cls = c.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
            RECT r; MONITORINFO mi = new MONITORINFO(); mi.size = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
            return fsLast = r.l <= mi.mon.l && r.t <= mi.mon.t && r.r >= mi.mon.r && r.b >= mi.mon.b;
        }
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint t);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([In, Out] RAWINPUTDEVICELIST[] l, ref uint n, uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, IntPtr data, ref uint size);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, MonitorProc p, IntPtr d);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PHYSICAL_MONITOR[] a);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint v);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);

        static bool Extended(int vk)
        {
            return (vk >= 0x21 && vk <= 0x28) || vk == VK.Ins || vk == VK.Del || vk == VK.PrtSc || vk == VK.LWin || vk == VK.RWin
                || vk == VK.RCtrl || vk == VK.RAlt || (vk >= VK.Mute && vk <= VK.Play);
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        // Lets go of modifier keys Windows still counts as held, for example when the program was replaced while one was down.
        // The unassigned key in front keeps a lone Win or Alt from opening a menu.
        public static void ReleaseModifiers()
        {
            List<Out> l = new List<Out>();
            foreach (int vk in new int[] { VK.LWin, VK.RWin, VK.LCtrl, VK.RCtrl, VK.LAlt, VK.RAlt, VK.LShift, VK.RShift })
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) l.Add(new Out { Kind = OutKind.Key, Vk = vk, Down = false });
            if (l.Count == 0) return;
            l.Insert(0, new Out { Kind = OutKind.Key, Vk = VK.Mask, Down = true }); l.Insert(1, new Out { Kind = OutKind.Key, Vk = VK.Mask, Down = false });
            Send(l);
        }

        public static void Send(List<Out> items)
        {
            List<INPUT> l = new List<INPUT>();
            foreach (Out x in items)
            {
                if (x.Kind == OutKind.Action) { RunAction(x.Action); continue; }
                INPUT i = new INPUT(); i.type = 1;
                i.u.ki.dwExtraInfo = Tag;
                i.u.ki.dwFlags = x.Down ? 0u : 2u;
                if (x.Kind == OutKind.Char) { i.u.ki.wScan = x.Ch; i.u.ki.dwFlags |= 4; }
                else
                {
                    i.u.ki.wVk = (ushort)x.Vk;
                    i.u.ki.wScan = (ushort)MapVirtualKey((uint)x.Vk, 0);
                    if (Extended(x.Vk)) i.u.ki.dwFlags |= 1;
                }
                l.Add(i);
            }
            if (l.Count > 0) SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendMouse(List<MouseOut> items)
        {
            List<INPUT> l = new List<INPUT>();
            foreach (MouseOut x in items)
                if (x.Kind == MouseOutKind.RightClick) { l.Add(Mouse(0x0008, 0)); l.Add(Mouse(0x0010, 0)); }
                else l.Add(Mouse(x.Kind == MouseOutKind.Wheel ? 0x0800u : 0x1000u, x.Amount));
            if (l.Count > 0) SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT Mouse(uint flags, int data)
        {
            INPUT i = new INPUT(); i.u.mi.dwFlags = flags; i.u.mi.mouseData = unchecked((uint)data); i.u.mi.dwExtraInfo = Tag; return i;
        }

        static void RunAction(AppAction a)
        {
            if (a == AppAction.BrightnessUp) ChangeBrightness(10);
            else if (a == AppAction.BrightnessDown) ChangeBrightness(-10);
            else if (a == AppAction.Lock) ThreadPool.QueueUserWorkItem(delegate { LockWorkStation(); });
            else if (a == AppAction.Minimize) { IntPtr h = GetForegroundWindow(); ThreadPool.QueueUserWorkItem(delegate { ShowWindow(h, 6); }); }
            else if (a == AppAction.HideOthers) { IntPtr h = GetForegroundWindow(); ThreadPool.QueueUserWorkItem(delegate { MinimizeAllBut(h); }); }
        }

        delegate bool EnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        // Hide others, as on a Mac: every normal app window except the one in front.
        static void MinimizeAllBut(IntPtr keep)
        {
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                bool app = IsWindowVisible(h) && !IsIconic(h) && GetWindow(h, 4) == IntPtr.Zero && (GetWindowLong(h, -20) & 0x80) == 0; // no owner, no tool window
                if (h != keep && app && ClassOf(h) != "Progman" && ClassOf(h) != "Shell_TrayWnd") ShowWindow(h, 6);
                return true;
            }, IntPtr.Zero);
        }

        static string ClassOf(IntPtr h) { System.Text.StringBuilder s = new System.Text.StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }

        // Explorer and the desktop behave like the Finder, browsers like Safari.
        public static Place Front()
        {
            IntPtr h = GetForegroundWindow(); string c = ClassOf(h);
            if (c == "CabinetWClass" || c == "ExploreWClass" || c == "Progman" || c == "WorkerW") return Place.Files;
            if (c == "MozillaWindowClass") return Place.Browser;
            if (c != "Chrome_WidgetWin_1") return Place.Other; // also used by apps such as VS Code, so the program decides
            try
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                using (System.Diagnostics.Process p = System.Diagnostics.Process.GetProcessById((int)pid))
                    return Array.IndexOf(new string[] { "chrome", "msedge", "brave", "opera", "vivaldi" }, p.ProcessName.ToLowerInvariant()) >= 0 ? Place.Browser : Place.Other;
            }
            catch (Exception) { return Place.Other; }
        }

        // German (Germany/Austria) layout in the active window? Swiss German differs on the Mac, so it is left out.
        // The layout of the window in front. Swiss German has a Mac layout of its own, so it isn't German here.
        public static Layout KeyboardLayout()
        {
            long id = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero)).ToInt64() & 0xFFFF;
            return id == 0x0407 || id == 0x0C07 ? Layout.German : id == 0x0409 ? Layout.US : id == 0x0809 ? Layout.UK
                 : id == 0x0807 ? Layout.SwissGerman : id == 0x040C ? Layout.French : Layout.Other;
        }

        // ---- Apple devices ----

        static readonly Regex AppleId = new Regex(@"VID[_&]\w*(05AC|004C)[_&]PID[_&]\w{4}", RegexOptions.IgnoreCase);
        public static string ShortId(string name) { return AppleId.Match(name).Value.ToUpperInvariant(); }

        public static List<RawDevice> AppleDevices()
        {
            List<RawDevice> r = new List<RawDevice>();
            uint n = 0, sz = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
            GetRawInputDeviceList(null, ref n, sz);
            if (n == 0) return r;
            RAWINPUTDEVICELIST[] l = new RAWINPUTDEVICELIST[n];
            uint got = GetRawInputDeviceList(l, ref n, sz);
            if (got == uint.MaxValue) return r;
            for (int i = 0; i < got; i++)
            {
                RawDevice d = new RawDevice(); d.Handle = l[i].hDevice; d.Type = l[i].dwType;
                uint len = 0;
                GetRawInputDeviceInfo(d.Handle, 0x20000007, IntPtr.Zero, ref len);
                if (len == 0) continue;
                IntPtr buf = Marshal.AllocHGlobal((int)len * 2 + 2);
                if (GetRawInputDeviceInfo(d.Handle, 0x20000007, buf, ref len) != uint.MaxValue) d.Name = Marshal.PtrToStringUni(buf);
                Marshal.FreeHGlobal(buf);
                if (!AppleId.IsMatch(d.Name)) continue;
                uint isz = 32; buf = Marshal.AllocHGlobal(32); Marshal.WriteInt32(buf, 32);
                if (GetRawInputDeviceInfo(d.Handle, 0x2000000b, buf, ref isz) != uint.MaxValue && d.Type == 2)
                { d.Page = (ushort)Marshal.ReadInt16(buf, 20); d.Usage = (ushort)Marshal.ReadInt16(buf, 22); }
                Marshal.FreeHGlobal(buf);
                r.Add(d);
            }
            return r;
        }

        // "type": 0 = mouse, 1 = keyboard
        public static bool Present(List<RawDevice> all, uint type) { return all.Exists(delegate(RawDevice d) { return d.Type == type; }); }

        // ---- brightness (laptop panels via WMI, external monitors via DDC/CI) ----

        static int pending; static int working; static bool told;
        public static Action NoBrightness;
        public static Action<int> SoftDim; // dims the picture when no screen takes the command
        public static bool AlwaysSoftDim;
        public static Func<bool> SoftDimActive;
        static void BLog(string s)
        {
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Config.Dir, "brightness.log"), DateTime.Now.ToString("s") + " " + s + Environment.NewLine); } catch (Exception) { }
        }
        static void ChangeBrightness(int delta)
        {
            Interlocked.Add(ref pending, delta);
            if (Interlocked.Exchange(ref working, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { int d; while ((d = Interlocked.Exchange(ref pending, 0)) != 0) 
                {
                    bool done = false;
                    bool lift = d > 0 && SoftDimActive != null && SoftDimActive(); // brighten: remove the darkening first
                    if (!AlwaysSoftDim && !lift) { done = Panel(d); done |= External(d); if (!done) done = SdrBrightness(d); }
                    BLog("step " + d + ": monitor " + (done ? "changed" : "did not change") + (AlwaysSoftDim ? " (always dim picture)" : ""));
                    if (!done)
                    {
                        if (SoftDim != null) SoftDim(d);
                        if (!told && NoBrightness != null) { told = true; NoBrightness(); }
                    }
                } }
                finally { Interlocked.Exchange(ref working, 0); }
            });
        }

        // With HDR on, Windows' "SDR content brightness" decides how bright normal content looks.
        // Reading it is documented; setting it uses the same undocumented call as other brightness tools.
        static byte[] Packet(int type, int size, byte[] path)
        {
            byte[] p = new byte[size];
            BitConverter.GetBytes(type).CopyTo(p, 0); BitConverter.GetBytes(size).CopyTo(p, 4);
            Array.Copy(path, 20, p, 8, 12); // target adapter LUID + target id
            return p;
        }

        static bool SdrBrightness(int delta)
        {
            bool ok = false;
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(2, out np, out nm) != 0) return false;
                byte[] paths = new byte[np * 72], modes = new byte[nm * 64];
                if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return false;
                for (int i = 0; i < np; i++)
                {
                    byte[] path = new byte[72]; Array.Copy(paths, i * 72, path, 0, 72);
                    byte[] color = Packet(9, 32, path);                       // advanced color info
                    if (DisplayConfigGetDeviceInfo(color) != 0 || (BitConverter.ToUInt32(color, 20) & 2) == 0) continue; // HDR off here
                    byte[] get = Packet(11, 24, path);                        // SDR white level
                    if (DisplayConfigGetDeviceInfo(get) != 0) continue;
                    uint cur = BitConverter.ToUInt32(get, 20);                // 1000 = 80 nits; Windows' slider spans 1000-6000
                    uint want = (uint)Math.Max(1000, Math.Min(6000, cur + delta * 25));
                    if (want == cur) continue; // at Windows' limit
                    byte[] set = Packet(unchecked((int)0xFFFFFFEE), 28, path);
                    BitConverter.GetBytes(want).CopyTo(set, 20); set[24] = 1;
                    int r = DisplayConfigSetDeviceInfo(set);
                    DisplayConfigGetDeviceInfo(get);
                    uint now = BitConverter.ToUInt32(get, 20);
                    BLog("HDR SDR brightness: " + cur + " -> " + want + ", result " + r + ", reads " + now);
                    if (r == 0 && now != cur) ok = true;
                }
            }
            catch (Exception e) { BLog("HDR SDR brightness: " + e.Message); }
            return ok;
        }

        static bool Panel(int delta)
        {
            try
            {
                int cur = PanelLevel();
                if (cur < 0) return false;
                int want = Math.Max(0, Math.Min(100, cur + delta));
                if (want == cur) return false; // at the limit: let the next method try
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (ManagementObject m in s.Get())
                        m.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)want });
                Thread.Sleep(80);
                int now = PanelLevel();
                BLog("built-in brightness: " + cur + " -> " + want + ", reads " + now);
                return now != cur;
            }
            catch (Exception) { return false; } // no built-in panel
        }

        static int PanelLevel()
        {
            int cur = -1;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                foreach (ManagementObject m in s.Get()) cur = Convert.ToInt32(m["CurrentBrightness"]);
            return cur;
        }

        static bool External(int delta)
        {
            bool ok = false;
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr mon, IntPtr dc, IntPtr rc, IntPtr data)
                {
                    uint n;
                    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(mon, out n) || n == 0) return true;
                    PHYSICAL_MONITOR[] a = new PHYSICAL_MONITOR[n];
                    if (!GetPhysicalMonitorsFromHMONITOR(mon, n, a)) return true;
                    foreach (PHYSICAL_MONITOR p in a)
                    {
                        uint min, cur, max;
                        // Counts only if reading the value back shows the monitor really changed it.
                        if (GetMonitorBrightness(p.h, out min, out cur, out max) && max > min)
                        {
                            uint want = (uint)Math.Max(min, Math.Min(max, cur + (long)delta * (max - min) / 100));
                            uint now, rmin, rmax;
                            bool set = want != cur && SetMonitorBrightness(p.h, want);
                            Thread.Sleep(60);
                            bool back = GetMonitorBrightness(p.h, out rmin, out now, out rmax);
                            BLog("monitor " + p.desc + ": " + cur + " -> " + want + ", set " + set + ", reads " + (back ? now.ToString() : "?"));
                            if (set && back && now != cur) ok = true;
                        }
                        // Many monitors take the raw brightness command (VCP 0x10) even when the call above fails.
                        else if (GetVCPFeatureAndVCPFeatureReply(p.h, 0x10, IntPtr.Zero, out cur, out max) && max > 0)
                        {
                            uint want = (uint)Math.Max(0, Math.Min(max, cur + (long)delta * max / 100));
                            uint now, b;
                            bool set = want != cur && SetVCPFeature(p.h, 0x10, want);
                            Thread.Sleep(60);
                            bool back = GetVCPFeatureAndVCPFeatureReply(p.h, 0x10, IntPtr.Zero, out now, out b);
                            BLog("monitor (raw) " + p.desc + ": " + cur + " -> " + want + ", set " + set + ", reads " + (back ? now.ToString() : "?"));
                            if (set && back && now != cur) ok = true;
                        }
                        else BLog("monitor " + p.desc + ": doesn't answer brightness requests");
                        DestroyPhysicalMonitor(p.h);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception) { }
            return ok;
        }
    }
}
