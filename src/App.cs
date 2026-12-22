// MagicBridge - tray app, settings, keyboard hook.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MagicBridge")]
[assembly: AssemblyVersion("2.9.9.0")]

namespace MagicBridge
{
    class HotkeyWindow : NativeWindow
    {
        public Action Pressed;

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && Pressed != null) Pressed();
            base.WndProc(ref m);
        }
    }

    // Darkens all screens with a click-through black layer, for screens that ignore
    // brightness commands.
    class Dimmer
    {
        readonly List<Form> layers = new List<Form>();
        volatile int level; // 0 = off, up to 80 percent darker

        public bool Active { get { return level > 0; } }

        public void Change(int delta)
        {
            level = Math.Max(0, Math.Min(80, level - delta));
            if (level == 0)
            {
                Clear();
                return;
            }
            if (layers.Count != Screen.AllScreens.Length)
            {
                Clear();
                foreach (Screen s in Screen.AllScreens) layers.Add(Make(s));
            }
            foreach (Form f in layers)
            {
                f.Opacity = level / 100.0;
                NativeLayer.Top(f.Handle);
            }
        }

        public void Clear()
        {
            foreach (Form f in layers) f.Close();
            layers.Clear();
        }

        static Form Make(Screen s)
        {
            Form f = new LayerForm();
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = false;
            f.BackColor = Color.Black;
            f.StartPosition = FormStartPosition.Manual;
            f.Bounds = s.Bounds;
            f.TopMost = true;
            f.Opacity = 0;
            f.Show();
            return f;
        }

        class LayerForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                // layered, click-through, no taskbar button, never takes focus
                get
                {
                    CreateParams c = base.CreateParams;
                    c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8;
                    return c;
                }
            }
        }
    }

    static class NativeLayer
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);

        public static void Top(IntPtr h)
        {
            SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
    }

    class TrayApp : ApplicationContext
    {
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        readonly Settings s = Config.Load();
        readonly Engine engine;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly HotkeyWindow hot = new HotkeyWindow();
        SpecialKeys special; // logs keys such as eject, to find out what Windows lets through
        readonly SynchronizationContext ui;
        readonly Native.HookProc proc, mouseProc;
        readonly MouseLogic mouse;
        readonly Switcher switcher;
        readonly IRadio radio = new Bluetooth();
        readonly Dimmer dimmer = new Dimmer();
        IntPtr hook, mouseHook;
        bool present, mousePresent, active;

        public TrayApp()
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            engine = new Engine(s);
            engine.Where = Native.Front;
            proc = OnKey;
            mouse = new MouseLogic(s);
            mouseProc = OnMouse;
            Look();
            tray.ContextMenuStrip = new ContextMenuStrip();
            // Built when opened, because the switcher below must exist first. Windows
            // cancels opening a menu that was empty until now.
            tray.ContextMenuStrip.Opening +=
                delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                BuildMenu();
                e.Cancel = false;
            };
            tray.MouseClick += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Toggle();
            };
            switcher = new Switcher(
                radio,
                delegate(string t, bool bad)
                {
                    ui.Post(delegate
                    {
                        tray.ShowBalloonTip(
                            4000,
                            "MagicBridge",
                            t,
                            bad ? ToolTipIcon.Warning : ToolTipIcon.Info);
                    }, null);
                },
                delegate { ui.Post(delegate { ReleaseAll(); }, null); });
            Native.NoBrightness = delegate
            {
                ui.Post(delegate
                {
                    tray.ShowBalloonTip(
                        6000,
                        "MagicBridge",
                        "This screen ignores brightness commands, "
                            + "so F1/F2 now darken the picture instead.",
                        ToolTipIcon.Info);
                }, null);
            };
            Native.AlwaysSoftDim = s.DimPicture;
            Native.SoftDimActive = delegate { return dimmer.Active; };
            Native.SoftDim = delegate(int d)
            {
                ui.Post(delegate { dimmer.Change(d); }, null);
            };
            switcher.MacMoved = delegate(string l)
            {
                ui.Post(delegate
                {
                    Config.Mac = l;
                    Config.Save(s);
                }, null);
            };
            switcher.Scan = NetworkScan.Run;
            switcher.BeforePairing = delegate
            {
                Switcher.Log("scroll filter checked: " + ScrollTask.RunAndWait(8000));
            };
            switcher.Report = delegate { return Report.Text(switcher, false); };
            switcher.Recall(Config.Devices);
            switcher.Remembered = delegate(string l)
            {
                ui.Post(delegate
                {
                    Config.Devices = l;
                    Config.Save(s);
                }, null);
            };
            switcher.SetMac(Config.Mac, Config.MacKey);
            switcher.Start();
            hot.Pressed = switcher.ToMac;
            try
            {
                special = new SpecialKeys();
            }
            catch (Exception e)
            {
                Switcher.Log("special keys: " + e.Message);
            }
            TakeSwitchKey();
            InstallHook();
            Native.ReleaseModifiers();
            Refresh();
            tray.Visible = true;
            if (Config.MacKey.Length == 0) ui.Post(delegate { AskMac(); }, null);
            timer.Interval = 3000;
            timer.Tick += delegate
            {
                Look();
                Refresh();
                if (!keyTaken) TakeSwitchKey();
            };
            timer.Start();
            EventWaitHandle again = new EventWaitHandle(
                false, EventResetMode.AutoReset, Program.ShowSettingsEvent);
            Thread wait = new Thread(delegate()
            {
                while (again.WaitOne()) ui.Post(delegate { ShowSettings(); }, null);
            });
            wait.IsBackground = true;
            wait.Start();
            // light or dark taskbar
            SystemEvents.UserPreferenceChanged += delegate
            {
                ui.Post(delegate { ShowIcon(); }, null);
            };
            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
        }

        void OnSession(object o, SessionSwitchEventArgs e)
        {
            ui.Post(delegate
            {
                ReleaseAll();
                InstallHook();
            }, null);
        }

        void OnPower(object o, PowerModeChangedEventArgs e)
        {
            ui.Post(delegate
            {
                ReleaseAll();
                InstallHook();
            }, null);
        }

        void InstallHook()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
                MessageBox.Show(
                    "Windows refused the keyboard hook (error "
                        + Marshal.GetLastWin32Error() + ").",
                    "MagicBridge");
            UpdateMouseHook(true);
        }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && active)
            {
                Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    l, typeof(Native.KBDLLHOOKSTRUCT));
                // leave keys sent by programs (including ourselves) alone
                if ((k.flags & 0x10) == 0)
                {
                    List<Out> o = new List<Out>();
                    engine.Layout = Native.KeyboardLayout();
                    engine.Extended = (k.flags & 1) != 0;
                    engine.CapsLock = (Native.GetKeyState(0x14) & 1) != 0;
                    if (k.vkCode >= VK.F1 && k.vkCode <= VK.F12)
                        engine.FullScreen = s.GameFKeys && Native.ForegroundFullScreen();
                    bool block = engine.Process(
                        k.vkCode, k.scanCode, (k.flags & 0x80) == 0, o);
                    if (o.Count > 0) Native.Send(o);
                    if (block) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }

        void Look()
        {
            List<RawDevice> all = Native.AppleDevices();
            present = Native.Present(all, 1);
            mousePresent = Native.Present(all, 0);
            if (special != null) special.See(all);
            if (mousePresent) RepairScroll();
        }

        // After the mouse is paired again (e.g. back from the Mac), Windows forgets the
        // scroll driver setting. A scheduled task set up by the installer puts it back;
        // it runs only when needed.
        DateTime lastRepair = DateTime.MinValue;
        int repairs;

        void RepairScroll()
        {
            // never during a switch
            if ((DateTime.Now - lastRepair).TotalSeconds < 60
                || (switcher != null && switcher.Busy))
                return;
            ulong addr = MouseWithoutScrollDriver();
            if (addr == 0)
            {
                // all fine: allow repairs again after the next switch
                repairs = 0;
                return;
            }
            if (repairs >= 3) return; // gave up until the setting is back
            lastRepair = DateTime.Now;
            repairs++;
            try
            {
                ScrollTask.Run();
                Switcher.Log("scroll driver setting missing, repair started");
                tray.ShowBalloonTip(
                    5000,
                    "MagicBridge",
                    "The mouse pauses briefly for scrolling: click it once to bring it back.",
                    ToolTipIcon.Info);
                WatchRepair(addr);
            }
            catch (Exception e)
            {
                Switcher.Log("repair: " + e.Message);
            }
        }

        void WatchRepair(ulong addr)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    string r = RepairWatch.Run(
                        delegate { return radio.Paired(addr); },
                        delegate { return radio.Connected(addr); },
                        delegate { return switcher.Busy; },
                        Thread.Sleep,
                        delegate
                        {
                            Switcher.Log("scroll repair: calling the mouse back: "
                                + radio.EnableInput(addr));
                        },
                        // the click was already asked for when the repair started
                        delegate { });
                    Switcher.Log("scroll repair: " + r);
                }
                catch (Exception e)
                {
                    Switcher.Log("scroll repair: " + e.Message);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // The Bluetooth address of a mouse that lacks the scroll driver setting, or 0.
        static ulong MouseWithoutScrollDriver()
        {
            try
            {
                using (RegistryKey svc = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                {
                    if (svc == null) return 0; // driver not installed: nothing to repair
                }
                using (RegistryKey bt = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                {
                    if (bt == null) return 0;
                    foreach (string dev in bt.GetSubKeyNames())
                    {
                        if (dev.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) < 0
                            || !System.Text.RegularExpressions.Regex.IsMatch(
                                dev,
                                "VID&(0001004C|000205AC|05AC|004C).*PID&(0323|0269|0310|030D)",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                            continue;
                        using (RegistryKey d = bt.OpenSubKey(dev))
                        {
                            foreach (string inst in d.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey i = d.OpenSubKey(inst))
                                    {
                                        string[] f = i == null
                                            ? null
                                            : i.GetValue("LowerFilters") as string[];
                                        System.Text.RegularExpressions.Match a =
                                            System.Text.RegularExpressions.Regex.Match(
                                                inst,
                                                "&([0-9A-F]{12})_",
                                                System.Text.RegularExpressions.RegexOptions
                                                    .IgnoreCase);
                                        // Windows keeps the entries of mice that left;
                                        // only one that is here counts, as the setup sees
                                        // it.
                                        if (i != null
                                            && (f == null
                                                || Array.IndexOf(f, "applewirelessmouse") < 0)
                                            && Native.DevicePresent(
                                                "BTHENUM\\" + dev + "\\" + inst))
                                            return a.Success
                                                ? Address.Parse(a.Groups[1].Value)
                                                : ulong.MaxValue;
                                    }
                                }
                                catch (Exception) { }
                            }
                        }
                    }
                }
            }
            catch (Exception) { }
            return 0;
        }

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            if (code == 0)
            {
                Native.MSLLHOOKSTRUCT k = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                    l, typeof(Native.MSLLHOOKSTRUCT));
                if ((k.flags & 1) == 0)
                {
                    int id = w.ToInt32(), dx = 0, dy = 0;
                    MouseMsg m = id == 0x200 ? MouseMsg.Move
                        : id == 0x204 ? MouseMsg.RightDown
                        : id == 0x205 ? MouseMsg.RightUp
                        : id == 0x20A ? MouseMsg.Wheel
                        : id == 0x20E ? MouseMsg.HWheel
                        : MouseMsg.Other;
                    if (m == MouseMsg.Move)
                    {
                        // the hook's point is in screen pixels, also with display scaling
                        Native.POINT p;
                        Native.GetPhysicalCursorPos(out p);
                        dx = k.x - p.x;
                        dy = k.y - p.y;
                    }
                    List<MouseOut> o = new List<MouseOut>();
                    bool block = mouse.Process(
                        m, dx, dy, (short)(k.mouseData >> 16), active && engine.FnHeld, o);
                    if (o.Count > 0) Native.SendMouse(o);
                    if (block) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(mouseHook, code, w, l);
        }

        // The mouse hook only exists while it is needed.
        void UpdateMouseHook(bool fresh)
        {
            bool want = s.Enabled && (mousePresent || !s.OnlyWithAppleKeyboard);
            if (mouseHook != IntPtr.Zero && (!want || fresh))
            {
                Native.UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
                mouse.Reset();
            }
            if (want && mouseHook == IntPtr.Zero)
                mouseHook = Native.SetWindowsHookEx(
                    14, mouseProc, Native.GetModuleHandle(null), 0);
        }

        void ReleaseAll()
        {
            mouse.Reset();
            List<Out> o = new List<Out>();
            engine.Reset(o);
            Native.Send(o);
        }

        void Refresh()
        {
            bool now = s.Enabled && (present || !s.OnlyWithAppleKeyboard);
            if (now != active || tray.Icon == null)
            {
                if (active) ReleaseAll();
                active = now;
                ShowIcon();
            }
            UpdateMouseHook(false);
            tray.Text = "MagicBridge: "
                + (active ? "on" : !s.Enabled ? "off" : "waiting for Apple keyboard");
        }

        // White on a dark taskbar, black on a light one; grey while switched off. Each
        // drawn icon holds a Windows handle: the previous one is given back, or a
        // long-running app runs out of them.
        Icon icon;
        IntPtr iconHandle;

        void ShowIcon()
        {
            Icon old = icon;
            IntPtr oldHandle = iconHandle;
            icon = MakeIcon(active, out iconHandle);
            tray.Icon = icon;
            if (old != null)
            {
                old.Dispose();
                Native.DestroyIcon(oldHandle);
            }
        }

        static Icon MakeIcon(bool on, out IntPtr handle)
        {
            bool light = false;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                    light = k != null && 1.Equals(k.GetValue("SystemUsesLightTheme"));
            }
            catch (Exception) { }
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                    Glyph.Draw(g, 32, !on ? Color.Gray : light ? Color.Black : Color.White);
                handle = b.GetHicon();
                return Icon.FromHandle(handle);
            }
        }

        void Toggle()
        {
            s.Enabled = !s.Enabled;
            Changed();
        }

        void Changed()
        {
            ReleaseAll();
            Config.Save(s);
            Refresh();
        }

        ToolStripMenuItem Item(string text, bool check, Action a)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text);
            i.Checked = check;
            i.Click += delegate { a(); };
            return i;
        }

        void BuildMenu()
        {
            ToolStripItemCollection m = tray.ContextMenuStrip.Items;
            m.Clear();
            ToolStripMenuItem state = new ToolStripMenuItem(State());
            state.Enabled = false;
            m.Add(state);
            m.Add(new ToolStripSeparator());
            ToolStripMenuItem move =
                Item("Move to Mac", false, delegate { switcher.ToMac(); });
            move.ShortcutKeyDisplayString = s.SwitchKey;
            m.Add(move);
            m.Add(Item("Bring here", false, delegate { switcher.ToPc(); }));
            m.Add(new ToolStripSeparator());
            m.Add(Item("Settings...", false, ShowSettings));
            m.Add(Item("Check for updates...", false, CheckForUpdates));
            m.Add(Item("Quit", false, Quit));
        }

        string State()
        {
            return "MagicBridge: "
                + (!s.Enabled ? "off (click the icon)"
                    : active ? "on"
                    : "waiting for an Apple keyboard")
                + (Config.MacKey.Length == 0 ? ", no Mac connected"
                    : switcher != null && switcher.Listening ? ", Mac connected"
                    : ", Mac not reachable");
        }

        // Right after an update the old program may still hold the key for a moment, so a
        // refused key is tried again for half a minute.
        bool keyTaken;
        int keyTries;

        void TakeSwitchKey()
        {
            string busy = SetSwitchKey(Hotkey.Parse(s.SwitchKey));
            keyTaken = busy == null || ++keyTries > 10;
            if (busy == null)
            {
                if (keyTries > 0)
                    Switcher.Log("switch key " + s.SwitchKey
                        + " taken after " + keyTries + " tries");
            }
            else if (keyTaken)
            {
                Switcher.Log("switch key: " + busy);
                tray.ShowBalloonTip(
                    5000,
                    "MagicBridge",
                    busy + " Choose another switch key in Settings.",
                    ToolTipIcon.Warning);
            }
        }

        // Returns why the key can't be used, or null. The old key stays when the new one
        // fails.
        string SetSwitchKey(Hotkey k)
        {
            string p = k.Problem();
            if (p != null) return p;
            Native.UnregisterHotKey(hot.Handle, 2);
            // 0x4000: not again while held
            if (!Native.RegisterHotKey(hot.Handle, 2, 0x4000 | k.Mods, k.Vk))
            {
                Hotkey old = Hotkey.Parse(s.SwitchKey);
                Native.RegisterHotKey(hot.Handle, 2, 0x4000 | old.Mods, old.Vk);
                return k + " is already used by another program.";
            }
            s.SwitchKey = k.ToString();
            Config.Save(s);
            return null;
        }

        SettingsWindow settings;

        void ShowSettings()
        {
            if (settings != null)
            {
                settings.Activate();
                return;
            }
            settings = new SettingsWindow(
                s,
                delegate
                {
                    Native.AlwaysSoftDim = s.DimPicture;
                    if (!s.DimPicture) dimmer.Clear();
                    Changed();
                },
                new Action[]
                {
                    AskMac,
                    delegate { switcher.Test(); },
                    delegate { switcher.ToPc(); },
                    ShowReport,
                    delegate
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(Path.Combine(
                                Path.GetDirectoryName(Application.ExecutablePath),
                                "Help.txt"));
                        }
                        catch (Exception) { }
                    }
                },
                AutoStart,
                SetAutoStart,
                s.SwitchKey,
                SetSwitchKey,
                delegate(bool on)
                {
                    if (on) SetSwitchKey(Hotkey.Parse(s.SwitchKey));
                    else Native.UnregisterHotKey(hot.Handle, 2);
                });
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1000;
            EventHandler show = delegate
            {
                settings.ShowState(
                    Config.MacKey.Length == 0 ? "Not set up yet"
                        : switcher.Listening ? "Connected"
                        : "Not reachable: is the Mac on and awake?",
                    switcher.DeviceList());
            };
            t.Tick += show;
            t.Start();
            show(null, null);
            settings.FormClosed += delegate
            {
                t.Dispose();
                settings = null;
            };
            settings.Show();
            settings.Activate();
        }

        bool updating;

        void CheckForUpdates()
        {
            if (updating) return;
            updating = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Action<Action> back = delegate(Action a) { ui.Post(delegate { a(); }, null); };
                try
                {
                    Release r = Release.Parse(System.Text.Encoding.UTF8.GetString(
                        Release.Download(Release.Url + "version.txt")));
                    if (!r.NewerThan(Switcher.Version))
                    {
                        back(delegate
                        {
                            updating = false;
                            MessageBox.Show(
                                "You have the newest version (" + Switcher.Version + ").",
                                "MagicBridge");
                        });
                        return;
                    }
                    back(delegate
                    {
                        DialogResult install = MessageBox.Show(
                            "Version " + r.Version + " is available. You have "
                                + Switcher.Version + ".\n\nInstall it now? MagicBridge "
                                + "restarts and your settings stay. Update the Mac as well.",
                            "MagicBridge",
                            MessageBoxButtons.YesNo);
                        if (install != DialogResult.Yes)
                        {
                            updating = false;
                            return;
                        }
                        tray.ShowBalloonTip(
                            4000,
                            "MagicBridge",
                            "Downloading version " + r.Version + "...",
                            ToolTipIcon.Info);
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                string f = Path.Combine(
                                    Path.GetTempPath(),
                                    "MagicBridge-Setup-" + r.Version + ".exe");
                                File.WriteAllBytes(
                                    f, r.Fetch("MagicBridge-Setup.exe", Release.Download));
                                // closes this program, replaces it and starts the new one
                                System.Diagnostics.Process.Start(f, "/quiet");
                            }
                            catch (Exception e)
                            {
                                back(delegate
                                {
                                    updating = false;
                                    UpdateFailed(e);
                                });
                            }
                        });
                    });
                }
                catch (Exception e)
                {
                    back(delegate
                    {
                        updating = false;
                        UpdateFailed(e);
                    });
                }
            });
        }

        static void UpdateFailed(Exception e)
        {
            MessageBox.Show(
                "The update didn't work: " + e.Message + "\n\nNothing was changed. "
                    + "You can also download it from "
                    + "github.com/shluboto/MagicBridge/releases.",
                "MagicBridge");
        }

        Form connect;

        void AskMac()
        {
            if (connect != null)
            {
                connect.Activate();
                return;
            }
            connect = new ConnectWindow(delegate(string address, byte[] key)
            {
                Config.Mac = address;
                Config.MacKey = key;
                Config.Save(s);
                switcher.SetMac(address, key);
                tray.ShowBalloonTip(
                    4000,
                    "MagicBridge",
                    "Connected to the Mac. F16 now moves keyboard and mouse.",
                    ToolTipIcon.Info);
            });
            connect.FormClosed += delegate { connect = null; };
            connect.Show();
        }

        void ShowReport()
        {
            tray.ShowBalloonTip(
                3000, "MagicBridge", "Collecting the diagnosis report...", ToolTipIcon.Info);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = Report.Text(switcher, true);
                ui.Post(delegate
                {
                    Form f = new Form();
                    f.Text = "MagicBridge diagnosis report";
                    f.ClientSize = new Size(820, 560);
                    f.StartPosition = FormStartPosition.CenterScreen;

                    TextBox b = new TextBox();
                    b.Multiline = true;
                    b.ReadOnly = true;
                    b.ScrollBars = ScrollBars.Both;
                    b.WordWrap = false;
                    b.Dock = DockStyle.Fill;
                    b.Font = new Font("Consolas", 9);
                    b.BackColor = Color.White;
                    b.Text = text.Replace("\n", "\r\n");

                    Label l = new Label();
                    l.Dock = DockStyle.Top;
                    l.Height = 40;
                    l.Padding = new Padding(8);
                    l.Text = "The report of both computers is copied. Paste it with Ctrl+V.";

                    Button c = new Button();
                    c.Text = "Copy again";
                    c.Dock = DockStyle.Bottom;
                    c.Height = 34;
                    c.Click += delegate { Clipboard.SetText(b.Text); };

                    f.Controls.Add(b);
                    f.Controls.Add(l);
                    f.Controls.Add(c);
                    try
                    {
                        Clipboard.SetText(b.Text);
                    }
                    catch (Exception) { }
                    f.Show();
                    f.Activate();
                }, null);
            });
        }

        static string AutoPath { get { return "\"" + Application.ExecutablePath + "\""; } }

        static bool AutoStart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && AutoPath.Equals(k.GetValue("MagicBridge"));
        }

        static void SetAutoStart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("MagicBridge", AutoPath);
                else k.DeleteValue("MagicBridge", false);
            }
        }

        void Quit()
        {
            SystemEvents.SessionSwitch -= OnSession;
            SystemEvents.PowerModeChanged -= OnPower;
            ReleaseAll();
            dimmer.Clear();
            switcher.Stop();
            Native.UnhookWindowsHookEx(hook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            Native.UnregisterHotKey(hot.Handle, 2);
            tray.Visible = false;
            ExitThread();
        }
    }

    static class Program
    {
        static void Crashed(Exception e, bool ending)
        {
            string text = DateTime.Now.ToString("s") + " " + e + Environment.NewLine;
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.AppendAllText(Path.Combine(Config.Dir, "crash.log"), text);
            }
            catch (Exception) { }
            MessageBox.Show(
                "MagicBridge ran into an error" + (ending ? " and has to stop" : "") + ":\n\n"
                    + (e == null ? "unknown" : e.Message)
                    + "\n\nThe details are in " + Path.Combine(Config.Dir, "crash.log") + ".",
                "MagicBridge",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        public const string ShowSettingsEvent = "MagicBridge.ShowSettings";

        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex m = new Mutex(true, "MagicBridge.SingleInstance", out first))
            {
                // opened again from the Start menu: the running MagicBridge shows its Settings
                if (!first)
                {
                    try
                    {
                        using (EventWaitHandle w =
                            EventWaitHandle.OpenExisting(ShowSettingsEvent))
                            w.Set();
                    }
                    catch (Exception) { }
                    return;
                }
                Application.EnableVisualStyles();
                try
                {
                    Config.TakeOver(
                        Path.Combine(Path.GetDirectoryName(Config.Dir), "KeyBridge"),
                        Config.Dir);
                }
                catch (Exception e)
                {
                    MessageBox.Show(
                        "The settings of KeyBridge couldn't be taken over. "
                            + "Restart the PC, then start MagicBridge again.\n\n" + e.Message,
                        "MagicBridge");
                    return;
                }
                // a start that fails says so, instead of ending without a trace
                Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e)
                {
                    Crashed(e.Exception, false);
                };
                AppDomain.CurrentDomain.UnhandledException +=
                    delegate(object o, UnhandledExceptionEventArgs e)
                {
                    Crashed(e.ExceptionObject as Exception, true);
                };
                TrayApp app;
                try
                {
                    app = new TrayApp();
                }
                catch (Exception e)
                {
                    Crashed(e, true);
                    return;
                }
                Application.Run(app);
            }
        }
    }
}
