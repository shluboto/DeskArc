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
    public class RawDevice
    {
        public IntPtr Handle;
        public uint Type;
        public string Name = "";
        public ushort Page;
        public ushort Usage;
    }

    public static class Native
    {
        public static readonly IntPtr Tag = new IntPtr(0x4D425247);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public int vkCode;
            public int scanCode;
            public int flags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public int x;
            public int y;
            public int mouseData;
            public int flags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion union;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR
        {
            public IntPtr handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string description;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO
        {
            public int size;
            public RECT monitor;
            public RECT work;
            public int flags;
        }

        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        static int fullScreenCheckedAt;
        static bool fullScreenLast;

        // True when the window in front covers its whole screen (games, also full-screen
        // videos).
        public static bool ForegroundFullScreen()
        {
            int now = Environment.TickCount;
            bool fresh = unchecked(now - fullScreenCheckedAt) < 500
                && fullScreenCheckedAt != 0;
            if (fresh) return fullScreenLast;

            fullScreenCheckedAt = now;
            fullScreenLast = false;
            int state;
            // exclusive full screen (Direct3D)
            if (SHQueryUserNotificationState(out state) == 0 && state == 3)
            {
                fullScreenLast = true;
                return true;
            }

            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero || window == GetShellWindow()) return false;

            string windowClass = ClassOf(window);
            bool desktop = windowClass == "Progman"
                || windowClass == "WorkerW"
                || windowClass == "Shell_TrayWnd";
            if (desktop) return false;

            fullScreenLast = CoversScreen(window);

            return fullScreenLast;
        }

        static bool CoversScreen(IntPtr window)
        {
            RECT rect;
            MONITORINFO info = new MONITORINFO();
            info.size = Marshal.SizeOf(typeof(MONITORINFO));
            // WS_MAXIMIZE with a title bar: an ordinary maximized window
            if ((GetWindowLong(window, -16) & 0x01C00000) == 0x01C00000) return false;

            bool measured = GetWindowRect(window, out rect)
                && GetMonitorInfo(MonitorFromWindow(window, 2), ref info);
            if (!measured) return false;

            return rect.left <= info.monitor.left
                && rect.top <= info.monitor.top
                && rect.right >= info.monitor.right
                && rect.bottom >= info.monitor.bottom;
        }

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);

        public static bool DevicePresent(string id)
        {
            uint node;

            return CM_Locate_DevNodeW(out node, id, 0) == 0; // flags 0: present only
        }

        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([In, Out] RAWINPUTDEVICELIST[] list, ref uint count, uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, IntPtr data, ref uint size);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr monitor);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr monitor, uint value);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, IntPtr type, out uint current, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);

        static bool Extended(int vk)
        {
            return (vk >= 0x21 && vk <= 0x28)
                || vk == VK.Ins
                || vk == VK.Del
                || vk == VK.PrtSc
                || vk == VK.LWin
                || vk == VK.RWin
                || vk == VK.RCtrl
                || vk == VK.RAlt
                || (vk >= VK.Mute && vk <= VK.Play);
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        // The pointer in the screen's own pixels, as the mouse hook gives them. Windows scales
        // what it tells this app on a screen with another scaling than the main one, also in
        // GetPhysicalCursorPos.
        public static POINT CursorInPixels()
        {
            POINT point;
            IntPtr perMonitor = new IntPtr(-3); // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE
            IntPtr before = SetThreadDpiAwarenessContext(perMonitor);
            GetCursorPos(out point);
            if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before);

            return point;
        }

        // When the last key or mouse event came, in Environment.TickCount.
        public static int LastInput()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            GetLastInputInfo(ref info);

            return unchecked((int)info.dwTime);
        }

        // Lets go of modifier keys Windows still counts as held, for example when the
        // program was replaced while one was down. The unassigned key in front keeps a
        // lone Win or Alt from opening a menu.
        public static void ReleaseModifiers()
        {
            List<Out> output = new List<Out>();
            int[] modifiers =
            {
                VK.LWin, VK.RWin, VK.LCtrl, VK.RCtrl, VK.LAlt, VK.RAlt, VK.LShift, VK.RShift
            };
            foreach (int vk in modifiers)
            {
                if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                    output.Add(new Out { Kind = OutKind.Key, Vk = vk, Down = false });
            }

            if (output.Count == 0) return;

            output.Insert(0, new Out { Kind = OutKind.Key, Vk = VK.Mask, Down = true });
            output.Insert(1, new Out { Kind = OutKind.Key, Vk = VK.Mask, Down = false });

            Send(output);
        }

        public static void Send(List<Out> items)
        {
            List<INPUT> inputs = new List<INPUT>();
            foreach (Out item in items)
            {
                if (item.Kind == OutKind.Action)
                {
                    RunAction(item.Action);
                    continue;
                }

                inputs.Add(KeyInput(item));
            }

            if (inputs.Count > 0)
                SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT KeyInput(Out item)
        {
            INPUT input = new INPUT();
            input.type = 1;
            input.union.ki.dwExtraInfo = Tag;
            input.union.ki.dwFlags = item.Down ? 0u : 2u;
            if (item.Kind == OutKind.Char)
            {
                input.union.ki.wScan = item.Character;
                input.union.ki.dwFlags |= 4;
            }
            else
            {
                input.union.ki.wVk = (ushort)item.Vk;
                input.union.ki.wScan = (ushort)MapVirtualKey((uint)item.Vk, 0);
                if (Extended(item.Vk)) input.union.ki.dwFlags |= 1;
            }

            return input;
        }

        public static void SendMouse(List<MouseOut> items)
        {
            List<INPUT> inputs = new List<INPUT>();
            foreach (MouseOut item in items)
            {
                if (item.Kind == MouseOutKind.RightClick)
                {
                    inputs.Add(Mouse(0x0008, 0));
                    inputs.Add(Mouse(0x0010, 0));
                }
                else
                {
                    uint flags = item.Kind == MouseOutKind.Wheel ? 0x0800u : 0x1000u;
                    inputs.Add(Mouse(flags, item.Amount));
                }
            }

            if (inputs.Count > 0)
                SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT Mouse(uint flags, int data)
        {
            INPUT input = new INPUT();
            input.union.mi.dwFlags = flags;
            input.union.mi.mouseData = unchecked((uint)data);
            input.union.mi.dwExtraInfo = Tag;

            return input;
        }

        static void RunAction(AppAction action)
        {
            if (action == AppAction.BrightnessUp)
            {
                ChangeBrightness(10);
            }
            else if (action == AppAction.BrightnessDown)
            {
                ChangeBrightness(-10);
            }
            else if (action == AppAction.Lock)
            {
                ThreadPool.QueueUserWorkItem(delegate { LockWorkStation(); });
            }
            else if (action == AppAction.Minimize)
            {
                IntPtr window = GetForegroundWindow();
                ThreadPool.QueueUserWorkItem(delegate { ShowWindow(window, 6); });
            }
            else if (action == AppAction.HideOthers)
            {
                IntPtr window = GetForegroundWindow();
                ThreadPool.QueueUserWorkItem(delegate { MinimizeAllBut(window); });
            }
        }

        delegate bool EnumProc(IntPtr window, IntPtr param);

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr param);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        // Hide others, as on a Mac: every normal app window except the one in front.
        static void MinimizeAllBut(IntPtr keep)
        {
            EnumWindows(delegate(IntPtr window, IntPtr param)
            {
                // no owner, no tool window
                bool app = IsWindowVisible(window)
                    && !IsIconic(window)
                    && GetWindow(window, 4) == IntPtr.Zero
                    && (GetWindowLong(window, -20) & 0x80) == 0;
                bool hide = window != keep
                    && app
                    && ClassOf(window) != "Progman"
                    && ClassOf(window) != "Shell_TrayWnd";
                if (hide) ShowWindow(window, 6);

                return true;
            }, IntPtr.Zero);
        }

        static string ClassOf(IntPtr window)
        {
            StringBuilder name = new StringBuilder(64);
            GetClassName(window, name, 64);

            return name.ToString();
        }

        // Explorer and the desktop behave like the Finder, browsers like Safari.
        public static Place Front()
        {
            IntPtr window = GetForegroundWindow();
            string windowClass = ClassOf(window);
            bool files = windowClass == "CabinetWClass"
                || windowClass == "ExploreWClass"
                || windowClass == "Progman"
                || windowClass == "WorkerW";
            if (files) return Place.Files;
            if (windowClass == "MozillaWindowClass") return Place.Browser;
            // also used by apps such as VS Code, so the program decides
            if (windowClass != "Chrome_WidgetWin_1") return Place.Other;

            try
            {
                return IsBrowser(window) ? Place.Browser : Place.Other;
            }
            catch (Exception)
            {
                return Place.Other;
            }
        }

        // Runs inside the keyboard hook, which Windows drops when it is slow: asks for
        // this one process only.
        static bool IsBrowser(IntPtr window)
        {
            uint processId;
            GetWindowThreadProcessId(window, out processId);
            // PROCESS_QUERY_LIMITED_INFORMATION
            IntPtr process = OpenProcess(0x1000, false, processId);
            if (process == IntPtr.Zero) return false;

            try
            {
                StringBuilder path = new StringBuilder(1024);
                int size = path.Capacity;
                if (!QueryFullProcessImageName(process, 0, path, ref size)) return false;

                string name = System.IO.Path.GetFileNameWithoutExtension(path.ToString())
                    .ToLowerInvariant();
                string[] browsers = { "chrome", "msedge", "brave", "opera", "vivaldi" };

                return Array.IndexOf(browsers, name) >= 0;
            }
            finally
            {
                CloseHandle(process);
            }
        }

        // The keyboard layout of the window in front. Swiss German has a Mac layout of
        // its own, so it isn't German here. A layout handle holds the input language (low
        // word) and the keyboard (high word): English with a German keyboard is German.
        public static Layout KeyboardLayout()
        {
            uint thread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            long layoutHandle = GetKeyboardLayout(thread).ToInt64();
            int id = (int)(layoutHandle >> 16) & 0xFFFF;
            // a variant such as US International: the keyboard it is based on
            if ((id & 0xF000) == 0xF000) id = VariantBase(id & 0x0FFF);

            Layout layout;

            return layouts.TryGetValue(id, out layout) ? layout : Layout.Other;
        }

        // Windows' numbers of the keyboards whose Mac Option characters MagicBridge types.
        static readonly Dictionary<int, Layout> layouts = new Dictionary<int, Layout>
        {
            { 0x0409, Layout.US }, { 0x0809, Layout.UK },
            { 0x0407, Layout.German }, { 0x0C07, Layout.German },
            { 0x0807, Layout.SwissGerman }, { 0x100C, Layout.SwissFrench },
            { 0x040C, Layout.French },
            { 0x080C, Layout.Belgian }, { 0x0813, Layout.Belgian },
            { 0x0410, Layout.Italian },
            { 0x040A, Layout.Spanish }, { 0x0C0A, Layout.Spanish },
            { 0x080A, Layout.LatinAmerican },
            { 0x0816, Layout.Portuguese }, { 0x0416, Layout.Brazilian },
            { 0x0406, Layout.Danish }, { 0x0414, Layout.Norwegian },
            { 0x041D, Layout.Swedish }, { 0x040B, Layout.Finnish }
        };

        static readonly Dictionary<int, int> variants = new Dictionary<int, int>();

        static int VariantBase(int layoutId)
        {
            lock (variants)
            {
                int baseId;
                if (variants.TryGetValue(layoutId, out baseId)) return baseId;

                baseId = 0;
                try
                {
                    baseId = FindVariantBase(layoutId);
                }
                catch (Exception) { }

                variants[layoutId] = baseId;

                return baseId;
            }
        }

        // Looks the variant up in the registry's list of keyboard layouts; 0 when absent.
        static int FindVariantBase(int layoutId)
        {
            using (Microsoft.Win32.RegistryKey all =
                Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts"))
            {
                foreach (string layoutKey in all.GetSubKeyNames())
                {
                    using (Microsoft.Win32.RegistryKey layout = all.OpenSubKey(layoutKey))
                    {
                        string value = layout.GetValue("Layout Id") as string;
                        if (value != null && Convert.ToInt32(value, 16) == layoutId)
                            return Convert.ToInt32(layoutKey, 16) & 0xFFFF;
                    }
                }
            }

            return 0;
        }

        // ---- Apple devices ----

        static readonly Regex AppleId =
            new Regex(@"VID[_&]\w*(05AC|004C)[_&]PID[_&]\w{4}", RegexOptions.IgnoreCase);

        public static string ShortId(string name)
        {
            return AppleId.Match(name).Value.ToUpperInvariant();
        }

        public static List<RawDevice> AppleDevices()
        {
            List<RawDevice> devices = new List<RawDevice>();
            uint count = 0;
            uint entrySize = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
            GetRawInputDeviceList(null, ref count, entrySize);
            if (count == 0) return devices;

            RAWINPUTDEVICELIST[] list = new RAWINPUTDEVICELIST[count];
            uint got = GetRawInputDeviceList(list, ref count, entrySize);
            if (got == uint.MaxValue) return devices;

            for (int i = 0; i < got; i++)
            {
                RawDevice device = AppleDevice(list[i]);
                if (device != null) devices.Add(device);
            }

            return devices;
        }

        // The device with its name and, for HID collections, its usage; null when it
        // isn't Apple's or has no name.
        static RawDevice AppleDevice(RAWINPUTDEVICELIST entry)
        {
            RawDevice device = new RawDevice();
            device.Handle = entry.hDevice;
            device.Type = entry.dwType;
            uint length = 0;
            GetRawInputDeviceInfo(device.Handle, 0x20000007, IntPtr.Zero, ref length);
            if (length == 0) return null;

            IntPtr buffer = Marshal.AllocHGlobal((int)length * 2 + 2);
            uint read = GetRawInputDeviceInfo(device.Handle, 0x20000007, buffer, ref length);
            if (read != uint.MaxValue) device.Name = Marshal.PtrToStringUni(buffer);
            Marshal.FreeHGlobal(buffer);
            if (!AppleId.IsMatch(device.Name)) return null;

            uint infoSize = 32;
            buffer = Marshal.AllocHGlobal(32);
            Marshal.WriteInt32(buffer, 32);
            read = GetRawInputDeviceInfo(device.Handle, 0x2000000b, buffer, ref infoSize);
            if (read != uint.MaxValue && device.Type == 2)
            {
                device.Page = (ushort)Marshal.ReadInt16(buffer, 20);
                device.Usage = (ushort)Marshal.ReadInt16(buffer, 22);
            }

            Marshal.FreeHGlobal(buffer);

            return device;
        }

        // "type": 0 = mouse, 1 = keyboard
        public static bool Present(List<RawDevice> all, uint type)
        {
            return all.Exists(delegate(RawDevice device) { return device.Type == type; });
        }

        // ---- brightness (laptop panels via WMI, external monitors via DDC/CI) ----

        static int pending;
        static int working;
        static bool told;
        public static Action NoBrightness;
        public static Action<int> SoftDim; // dims the picture when no screen takes the command
        public static bool AlwaysSoftDim;
        public static Func<bool> SoftDimActive;

        static void BrightnessLog(string text)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(Config.Dir, "brightness.log"),
                    DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch (Exception) { }
        }

        static void ChangeBrightness(int delta)
        {
            Interlocked.Add(ref pending, delta);
            WorkBrightness();
        }

        static void WorkBrightness()
        {
            if (Interlocked.Exchange(ref working, 1) == 1) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    int delta;
                    while ((delta = Interlocked.Exchange(ref pending, 0)) != 0)
                        BrightnessStep(delta);
                }
                finally
                {
                    Interlocked.Exchange(ref working, 0);
                    // a step that came in meanwhile
                    if (Interlocked.CompareExchange(ref pending, 0, 0) != 0) WorkBrightness();
                }
            });
        }

        // Asks the screens; darkens the picture when none of them changed.
        static void BrightnessStep(int delta)
        {
            bool done = false;
            // brighten: remove the darkening first
            bool lift = delta > 0 && SoftDimActive != null && SoftDimActive();
            if (!AlwaysSoftDim && !lift)
            {
                done = Panel(delta);
                done |= External(delta);
                if (!done) done = SdrBrightness(delta);
            }

            BrightnessLog("step " + delta
                + ": monitor " + (done ? "changed" : "did not change")
                + (AlwaysSoftDim ? " (always dim picture)" : ""));
            if (done) return;

            if (SoftDim != null) SoftDim(delta);
            if (!told && NoBrightness != null)
            {
                told = true;
                NoBrightness();
            }
        }

        // With HDR on, Windows' "SDR content brightness" decides how bright normal
        // content looks. Reading it is documented; setting it uses the same undocumented
        // call as other brightness tools.
        static byte[] Packet(int type, int size, byte[] path)
        {
            byte[] packet = new byte[size];
            BitConverter.GetBytes(type).CopyTo(packet, 0);
            BitConverter.GetBytes(size).CopyTo(packet, 4);
            Array.Copy(path, 20, packet, 8, 12); // target adapter LUID + target id

            return packet;
        }

        static bool SdrBrightness(int delta)
        {
            bool ok = false;
            try
            {
                uint pathCount;
                uint modeCount;
                int sized = GetDisplayConfigBufferSizes(2, out pathCount, out modeCount);
                if (sized != 0) return false;

                byte[] paths = new byte[pathCount * 72];
                byte[] modes = new byte[modeCount * 64];
                int queried = QueryDisplayConfig(
                    2,
                    ref pathCount,
                    paths,
                    ref modeCount,
                    modes,
                    IntPtr.Zero);
                if (queried != 0) return false;

                for (int i = 0; i < pathCount; i++)
                {
                    byte[] path = new byte[72];
                    Array.Copy(paths, i * 72, path, 0, 72);
                    if (SdrStep(path, delta)) ok = true;
                }
            }
            catch (Exception error)
            {
                BrightnessLog("HDR SDR brightness: " + error.Message);
            }

            return ok;
        }

        // One display path: true when HDR is on there and the SDR level really changed.
        static bool SdrStep(byte[] path, int delta)
        {
            byte[] color = Packet(9, 32, path); // advanced color info
            // HDR off here
            bool hdr = DisplayConfigGetDeviceInfo(color) == 0
                && (BitConverter.ToUInt32(color, 20) & 2) != 0;
            if (!hdr) return false;

            byte[] get = Packet(11, 24, path); // SDR white level
            if (DisplayConfigGetDeviceInfo(get) != 0) return false;

            // 1000 = 80 nits; Windows' slider spans 1000-6000
            uint current = BitConverter.ToUInt32(get, 20);
            uint want = (uint)Math.Max(1000, Math.Min(6000, current + delta * 25));
            if (want == current) return false; // at Windows' limit

            byte[] set = Packet(unchecked((int)0xFFFFFFEE), 28, path);
            BitConverter.GetBytes(want).CopyTo(set, 20);
            set[24] = 1;
            int result = DisplayConfigSetDeviceInfo(set);
            DisplayConfigGetDeviceInfo(get);
            uint now = BitConverter.ToUInt32(get, 20);
            BrightnessLog("HDR SDR brightness: " + current + " -> " + want
                + ", result " + result + ", reads " + now);

            return result == 0 && now != current;
        }

        static bool Panel(int delta)
        {
            try
            {
                int current = PanelLevel();
                if (current < 0) return false;

                int want = Math.Max(0, Math.Min(100, current + delta));
                if (want == current) return false; // at the limit: let the next method try

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\WMI",
                    "SELECT * FROM WmiMonitorBrightnessMethods"))
                {
                    foreach (ManagementObject monitor in searcher.Get())
                    {
                        monitor.InvokeMethod(
                            "WmiSetBrightness",
                            new object[] { (uint)1, (byte)want });
                    }
                }

                Thread.Sleep(80);
                int now = PanelLevel();
                BrightnessLog("built-in brightness: " + current + " -> " + want
                    + ", reads " + now);

                return now != current;
            }
            catch (Exception)
            {
                return false; // no built-in panel
            }
        }

        static int PanelLevel()
        {
            int current = -1;
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "root\\WMI",
                "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
            {
                foreach (ManagementObject monitor in searcher.Get())
                    current = Convert.ToInt32(monitor["CurrentBrightness"]);
            }

            return current;
        }

        static bool External(int delta)
        {
            bool ok = false;
            try
            {
                MonitorProc each = delegate(IntPtr screen, IntPtr dc, IntPtr rect, IntPtr data)
                {
                    uint count;
                    bool counted = GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out count);
                    if (!counted || count == 0) return true;

                    PHYSICAL_MONITOR[] monitors = new PHYSICAL_MONITOR[count];
                    if (!GetPhysicalMonitorsFromHMONITOR(screen, count, monitors)) return true;

                    foreach (PHYSICAL_MONITOR monitor in monitors)
                    {
                        if (MonitorStep(monitor, delta)) ok = true;
                        DestroyPhysicalMonitor(monitor.handle);
                    }

                    return true;
                };

                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero);
            }
            catch (Exception) { }

            return ok;
        }

        // Counts only if reading the value back shows the monitor really changed it.
        static bool MonitorStep(PHYSICAL_MONITOR monitor, int delta)
        {
            uint min;
            uint current;
            uint max;
            bool ddc = GetMonitorBrightness(monitor.handle, out min, out current, out max)
                && max > min;
            if (ddc) return DdcStep(monitor, delta, min, current, max);

            // Many monitors take the raw brightness command (VCP 0x10) even when the call
            // above fails.
            bool raw = GetVCPFeatureAndVCPFeatureReply(
                    monitor.handle,
                    0x10,
                    IntPtr.Zero,
                    out current,
                    out max)
                && max > 0;
            if (raw) return RawStep(monitor, delta, current, max);

            BrightnessLog("monitor " + monitor.description
                + ": doesn't answer brightness requests");

            return false;
        }

        static bool DdcStep(
            PHYSICAL_MONITOR monitor,
            int delta,
            uint min,
            uint current,
            uint max)
        {
            uint want = (uint)Math.Max(
                min,
                Math.Min(max, current + (long)delta * (max - min) / 100));
            uint now;
            uint readMin;
            uint readMax;
            bool set = want != current && SetMonitorBrightness(monitor.handle, want);
            Thread.Sleep(60);
            bool back = GetMonitorBrightness(
                monitor.handle,
                out readMin,
                out now,
                out readMax);
            BrightnessLog("monitor " + monitor.description + ": " + current + " -> " + want
                + ", set " + set
                + ", reads " + (back ? now.ToString() : "?"));

            return set && back && now != current;
        }

        static bool RawStep(PHYSICAL_MONITOR monitor, int delta, uint current, uint max)
        {
            uint want = (uint)Math.Max(0, Math.Min(max, current + (long)delta * max / 100));
            uint now;
            uint readMax;
            bool set = want != current && SetVCPFeature(monitor.handle, 0x10, want);
            Thread.Sleep(60);
            bool back = GetVCPFeatureAndVCPFeatureReply(
                monitor.handle,
                0x10,
                IntPtr.Zero,
                out now,
                out readMax);
            BrightnessLog("monitor (raw) " + monitor.description
                + ": " + current + " -> " + want
                + ", set " + set
                + ", reads " + (back ? now.ToString() : "?"));

            return set && back && now != current;
        }
    }
}
