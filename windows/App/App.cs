// MagicBridge - tray app, settings, keyboard hook.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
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

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x312 && Pressed != null) Pressed();
            base.WndProc(ref message);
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
                foreach (Screen screen in Screen.AllScreens) layers.Add(Make(screen));
            }

            foreach (Form layer in layers)
            {
                layer.Opacity = level / 100.0;
                NativeLayer.Top(layer.Handle);
            }
        }

        public void Clear()
        {
            foreach (Form layer in layers) layer.Close();
            layers.Clear();
        }

        static Form Make(Screen screen)
        {
            Form layer = new LayerForm();
            layer.FormBorderStyle = FormBorderStyle.None;
            layer.ShowInTaskbar = false;
            layer.BackColor = Color.Black;
            layer.StartPosition = FormStartPosition.Manual;
            layer.Bounds = screen.Bounds;
            layer.TopMost = true;
            layer.Opacity = 0;
            layer.Show();

            return layer;
        }

        class LayerForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                // layered, click-through, no taskbar button, never takes focus
                get
                {
                    CreateParams parameters = base.CreateParams;
                    parameters.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8;

                    return parameters;
                }
            }
        }
    }

    static class NativeLayer
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        public static void Top(IntPtr window)
        {
            SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
    }

    class TrayApp : ApplicationContext
    {
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        readonly Settings settings = Config.Load();
        readonly Engine engine;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly HotkeyWindow hotkeyWindow = new HotkeyWindow();
        SpecialKeys special; // logs keys such as eject, to find out what Windows lets through
        readonly SynchronizationContext ui;
        readonly Native.HookProc keyProc;
        readonly Native.HookProc mouseProc;
        readonly MouseLogic mouse;
        readonly Switcher switcher;
        readonly IRadio radio = new Bluetooth();
        readonly Dimmer dimmer = new Dimmer();
        IntPtr keyHook;
        IntPtr mouseHook;
        bool keyboardPresent;
        bool mousePresent;
        bool active;

        public TrayApp()
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            engine = new Engine(settings);
            engine.Where = Native.Front;
            keyProc = OnKey;
            mouse = new MouseLogic(settings);
            mouseProc = OnMouse;
            Look();
            SetUpTray();
            switcher = new Switcher(
                radio,
                Notify,
                delegate { ui.Post(delegate { ReleaseAll(); }, null); });
            SetUpBrightness();
            SetUpSwitcher();
            hotkeyWindow.Pressed = switcher.ToMac;
            try
            {
                special = new SpecialKeys();
            }
            catch (Exception error)
            {
                Switcher.Log("special keys: " + error.Message);
            }

            TakeSwitchKey();
            InstallHook();
            Native.ReleaseModifiers();
            Refresh();
            tray.Visible = true;
            if (Config.MacKey.Length == 0) ui.Post(delegate { AskMac(); }, null);
            StartTimer();
            WatchSettingsRequests();
            // light or dark taskbar
            SystemEvents.UserPreferenceChanged += delegate
            {
                ui.Post(delegate { ShowIcon(); }, null);
            };

            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
        }

        void SetUpTray()
        {
            tray.ContextMenuStrip = new ContextMenuStrip();
            // Built when opened, because the switcher must exist first. Windows cancels
            // opening a menu that was empty until now.
            tray.ContextMenuStrip.Opening +=
                delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                BuildMenu();
                args.Cancel = false;
            };

            tray.MouseClick += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left) Toggle();
            };
        }

        void Notify(string text, bool bad)
        {
            ui.Post(delegate
            {
                tray.ShowBalloonTip(
                    4000,
                    "MagicBridge",
                    text,
                    bad ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }, null);
        }

        void SetUpBrightness()
        {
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

            Native.AlwaysSoftDim = settings.DimPicture;
            Native.SoftDimActive = delegate { return dimmer.Active; };
            Native.SoftDim = delegate(int delta)
            {
                ui.Post(delegate { dimmer.Change(delta); }, null);
            };
        }

        void SetUpSwitcher()
        {
            switcher.MacMoved = delegate(string address)
            {
                ui.Post(delegate
                {
                    Config.Mac = address;
                    Config.Save(settings);
                }, null);
            };

            switcher.Scan = NetworkScan.Run;
            switcher.BeforePairing = delegate
            {
                Switcher.Log("scroll filter checked: " + ScrollTask.RunAndWait(8000));
            };

            switcher.Report = delegate { return Report.Text(switcher, false); };
            switcher.Recall(Config.Devices);
            switcher.Remembered = delegate(string devices)
            {
                ui.Post(delegate
                {
                    Config.Devices = devices;
                    Config.Save(settings);
                }, null);
            };

            switcher.SetMac(Config.Mac, Config.MacKey);
            switcher.Start();
        }

        void StartTimer()
        {
            timer.Interval = 3000;
            timer.Tick += delegate
            {
                Look();
                Refresh();
                if (!keyTaken) TakeSwitchKey();
            };

            timer.Start();
        }

        // A second start of MagicBridge asks this one to show its Settings.
        void WatchSettingsRequests()
        {
            EventWaitHandle again = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                Program.ShowSettingsEvent);
            Thread wait = new Thread(delegate()
            {
                while (again.WaitOne()) ui.Post(delegate { ShowSettings(); }, null);
            });

            wait.IsBackground = true;
            wait.Start();
        }

        void OnSession(object sender, SessionSwitchEventArgs args)
        {
            ui.Post(delegate
            {
                ReleaseAll();
                InstallHook();
            }, null);
        }

        void OnPower(object sender, PowerModeChangedEventArgs args)
        {
            ui.Post(delegate
            {
                ReleaseAll();
                InstallHook();
            }, null);
        }

        void InstallHook()
        {
            if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook);
            keyHook = Native.SetWindowsHookEx(13, keyProc, Native.GetModuleHandle(null), 0);
            if (keyHook == IntPtr.Zero)
            {
                MessageBox.Show(
                    "Windows refused the keyboard hook (error "
                        + Marshal.GetLastWin32Error() + ").",
                    "MagicBridge");
            }

            UpdateMouseHook(true);
        }

        IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == 0 && active)
            {
                Native.KBDLLHOOKSTRUCT key = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam,
                    typeof(Native.KBDLLHOOKSTRUCT));
                // leave keys sent by programs (including ourselves) alone
                bool injected = (key.flags & 0x10) != 0;
                if (!injected && RemapKey(key)) return new IntPtr(1);
            }

            return Native.CallNextHookEx(keyHook, code, wParam, lParam);
        }

        // Hands a key to the engine and sends what it answers. True to block the key.
        bool RemapKey(Native.KBDLLHOOKSTRUCT key)
        {
            List<Out> output = new List<Out>();
            engine.Layout = Native.KeyboardLayout();
            engine.Extended = (key.flags & 1) != 0;
            engine.CapsLock = (Native.GetKeyState(0x14) & 1) != 0;
            if (key.vkCode >= VK.F1 && key.vkCode <= VK.F12)
                engine.FullScreen = settings.GameFKeys && Native.ForegroundFullScreen();

            bool down = (key.flags & 0x80) == 0;
            bool block = engine.Process(key.vkCode, key.scanCode, down, output);
            if (output.Count > 0) Native.Send(output);

            return block;
        }

        void Look()
        {
            List<RawDevice> all = Native.AppleDevices();
            keyboardPresent = Native.Present(all, 1);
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
            bool tooSoon = (DateTime.Now - lastRepair).TotalSeconds < 60
                || (switcher != null && switcher.Busy);
            if (tooSoon) return;

            ulong address = MouseWithoutScrollDriver();
            if (address == 0)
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
                WatchRepair(address);
            }
            catch (Exception error)
            {
                Switcher.Log("repair: " + error.Message);
            }
        }

        void WatchRepair(ulong address)
        {
            Thread thread = new Thread(delegate()
            {
                try
                {
                    string result = RepairWatch.Run(
                        delegate { return radio.Paired(address); },
                        delegate { return radio.Connected(address); },
                        delegate { return switcher.Busy; },
                        Thread.Sleep,
                        delegate
                        {
                            Switcher.Log("scroll repair: calling the mouse back: "
                                + radio.EnableInput(address));
                        },
                        // the click was already asked for when the repair started
                        delegate { });
                    Switcher.Log("scroll repair: " + result);
                }
                catch (Exception error)
                {
                    Switcher.Log("scroll repair: " + error.Message);
                }
            });

            thread.IsBackground = true;
            thread.Start();
        }

        // The Bluetooth address of a mouse that lacks the scroll driver setting, or 0.
        static ulong MouseWithoutScrollDriver()
        {
            try
            {
                using (RegistryKey service = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                {
                    if (service == null) return 0; // driver not installed: nothing to repair
                }

                using (RegistryKey bluetooth = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                {
                    if (bluetooth == null) return 0;

                    foreach (string device in bluetooth.GetSubKeyNames())
                    {
                        if (!IsMagicMouse(device)) continue;
                        ulong address = InstanceWithoutFilter(bluetooth, device);
                        if (address != 0) return address;
                    }
                }
            }
            catch (Exception) { }

            return 0;
        }

        static bool IsMagicMouse(string device)
        {
            return device.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0
                && Regex.IsMatch(
                    device,
                    "VID&(0001004C|000205AC|05AC|004C).*PID&(0323|0269|0310|030D)",
                    RegexOptions.IgnoreCase);
        }

        // The address of the device's entry that is here and lacks the filter, or 0.
        static ulong InstanceWithoutFilter(RegistryKey bluetooth, string device)
        {
            using (RegistryKey deviceKey = bluetooth.OpenSubKey(device))
            {
                foreach (string instance in deviceKey.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey instanceKey = deviceKey.OpenSubKey(instance))
                        {
                            string[] filters = instanceKey == null
                                ? null
                                : instanceKey.GetValue("LowerFilters") as string[];
                            Match address = Regex.Match(
                                instance,
                                "&([0-9A-F]{12})_",
                                RegexOptions.IgnoreCase);
                            // Windows keeps the entries of mice that left; only one that
                            // is here counts, as the setup sees it.
                            bool lacksFilter = instanceKey != null
                                && (filters == null
                                    || Array.IndexOf(filters, "applewirelessmouse") < 0)
                                && Native.DevicePresent(
                                    "BTHENUM\\" + device + "\\" + instance);
                            if (lacksFilter)
                            {
                                return address.Success
                                    ? Address.Parse(address.Groups[1].Value)
                                    : ulong.MaxValue;
                            }
                        }
                    }
                    catch (Exception) { }
                }
            }

            return 0;
        }

        IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == 0)
            {
                Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam,
                    typeof(Native.MSLLHOOKSTRUCT));
                bool injected = (info.flags & 1) != 0;
                if (!injected && RemapMouse(wParam.ToInt32(), info)) return new IntPtr(1);
            }

            return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        }

        // Hands a mouse event to the scrolling logic and sends what it answers. True to
        // block the event.
        bool RemapMouse(int id, Native.MSLLHOOKSTRUCT info)
        {
            int dx = 0;
            int dy = 0;
            MouseMsg message = MessageOf(id);
            if (message == MouseMsg.Move)
            {
                // the hook's point is in screen pixels, also with display scaling
                Native.POINT cursor;
                Native.GetPhysicalCursorPos(out cursor);
                dx = info.x - cursor.x;
                dy = info.y - cursor.y;
            }

            List<MouseOut> output = new List<MouseOut>();
            short wheel = (short)(info.mouseData >> 16);
            bool fnHeld = active && engine.FnHeld;
            bool block = mouse.Process(message, dx, dy, wheel, fnHeld, output);
            if (output.Count > 0) Native.SendMouse(output);

            return block;
        }

        static MouseMsg MessageOf(int id)
        {
            return id == 0x200 ? MouseMsg.Move
                : id == 0x204 ? MouseMsg.RightDown
                : id == 0x205 ? MouseMsg.RightUp
                : id == 0x20A ? MouseMsg.Wheel
                : id == 0x20E ? MouseMsg.HWheel
                : MouseMsg.Other;
        }

        // The mouse hook only exists while it is needed.
        void UpdateMouseHook(bool fresh)
        {
            bool want = settings.Enabled && (mousePresent || !settings.OnlyWithAppleKeyboard);
            if (mouseHook != IntPtr.Zero && (!want || fresh))
            {
                Native.UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
                mouse.Reset();
            }

            if (want && mouseHook == IntPtr.Zero)
            {
                mouseHook = Native.SetWindowsHookEx(
                    14,
                    mouseProc,
                    Native.GetModuleHandle(null),
                    0);
            }
        }

        void ReleaseAll()
        {
            mouse.Reset();
            List<Out> output = new List<Out>();
            engine.Reset(output);

            Native.Send(output);
        }

        void Refresh()
        {
            bool now = settings.Enabled
                && (keyboardPresent || !settings.OnlyWithAppleKeyboard);
            if (now != active || tray.Icon == null)
            {
                if (active) ReleaseAll();
                active = now;
                ShowIcon();
            }

            UpdateMouseHook(false);
            string state = active ? "on"
                : !settings.Enabled ? "off"
                : "waiting for Apple keyboard";

            tray.Text = "MagicBridge: " + state;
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
            Color color = !on ? Color.Gray : IsLightTheme() ? Color.Black : Color.White;
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                    Glyph.Draw(graphics, 32, color);

                handle = bitmap.GetHicon();

                return Icon.FromHandle(handle);
            }
        }

        static bool IsLightTheme()
        {
            bool light = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                    light = key != null && 1.Equals(key.GetValue("SystemUsesLightTheme"));
            }
            catch (Exception) { }

            return light;
        }

        void Toggle()
        {
            settings.Enabled = !settings.Enabled;
            Changed();
        }

        void Changed()
        {
            ReleaseAll();
            Config.Save(settings);
            Refresh();
        }

        ToolStripMenuItem Item(string text, bool check, Action action)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Checked = check;
            item.Click += delegate { action(); };

            return item;
        }

        void BuildMenu()
        {
            ToolStripItemCollection items = tray.ContextMenuStrip.Items;
            items.Clear();
            ToolStripMenuItem state = new ToolStripMenuItem(State());
            state.Enabled = false;
            items.Add(state);
            items.Add(new ToolStripSeparator());
            ToolStripMenuItem move = Item("Move to Mac", false, switcher.ToMac);
            move.ShortcutKeyDisplayString = settings.SwitchKey;
            items.Add(move);
            items.Add(Item("Bring here", false, delegate { switcher.ToPc(); }));
            items.Add(new ToolStripSeparator());
            items.Add(Item("Settings...", false, ShowSettings));
            items.Add(Item("Check for updates...", false, CheckForUpdates));
            items.Add(Item("Quit", false, Quit));
        }

        string State()
        {
            string keys = !settings.Enabled ? "off (click the icon)"
                : active ? "on"
                : "waiting for an Apple keyboard";
            string mac = Config.MacKey.Length == 0 ? ", no Mac connected"
                : switcher != null && switcher.Listening ? ", Mac connected"
                : ", Mac not reachable";

            return "MagicBridge: " + keys + mac;
        }

        // Right after an update the old program may still hold the key for a moment, so a
        // refused key is tried again for half a minute.
        bool keyTaken;
        int keyTries;

        void TakeSwitchKey()
        {
            string busy = SetSwitchKey(Hotkey.Parse(settings.SwitchKey));
            keyTaken = busy == null || ++keyTries > 10;
            if (busy == null)
            {
                if (keyTries > 0)
                {
                    Switcher.Log("switch key " + settings.SwitchKey
                        + " taken after " + keyTries + " tries");
                }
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
        string SetSwitchKey(Hotkey hotkey)
        {
            string problem = hotkey.Problem();
            if (problem != null) return problem;

            Native.UnregisterHotKey(hotkeyWindow.Handle, 2);
            // 0x4000: not again while held
            bool registered = Native.RegisterHotKey(
                hotkeyWindow.Handle,
                2,
                0x4000 | hotkey.Mods,
                hotkey.Vk);
            if (!registered)
            {
                Hotkey old = Hotkey.Parse(settings.SwitchKey);
                Native.RegisterHotKey(hotkeyWindow.Handle, 2, 0x4000 | old.Mods, old.Vk);
                return hotkey + " is already used by another program.";
            }

            settings.SwitchKey = hotkey.ToString();
            Config.Save(settings);

            return null;
        }

        SettingsWindow settingsWindow;

        void ShowSettings()
        {
            if (settingsWindow != null)
            {
                settingsWindow.Activate();
                return;
            }

            settingsWindow = NewSettingsWindow();
            System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer();
            refresh.Interval = 1000;
            EventHandler show = delegate
            {
                settingsWindow.ShowState(
                    Config.MacKey.Length == 0 ? "Not set up yet"
                        : switcher.Listening ? "Connected"
                        : "Not reachable: is the Mac on and awake?",
                    switcher.DeviceList());
            };

            refresh.Tick += show;
            refresh.Start();
            show(null, null);
            settingsWindow.FormClosed += delegate
            {
                refresh.Dispose();
                settingsWindow = null;
            };

            settingsWindow.Show();
            settingsWindow.Activate();
        }

        SettingsWindow NewSettingsWindow()
        {
            Action[] buttons =
            {
                AskMac,
                delegate { switcher.Test(); },
                delegate { switcher.ToPc(); },
                ShowReport,
                OpenHelp
            };

            return new SettingsWindow(
                settings,
                delegate
                {
                    Native.AlwaysSoftDim = settings.DimPicture;
                    if (!settings.DimPicture) dimmer.Clear();
                    Changed();
                },
                buttons,
                AutoStart,
                SetAutoStart,
                settings.SwitchKey,
                SetSwitchKey,
                delegate(bool on)
                {
                    if (on) SetSwitchKey(Hotkey.Parse(settings.SwitchKey));
                    else Native.UnregisterHotKey(hotkeyWindow.Handle, 2);
                });
        }

        static void OpenHelp()
        {
            try
            {
                string folder = Path.GetDirectoryName(Application.ExecutablePath);
                System.Diagnostics.Process.Start(Path.Combine(folder, "Help.txt"));
            }
            catch (Exception) { }
        }

        bool updating;

        void CheckForUpdates()
        {
            if (updating) return;

            updating = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string text = System.Text.Encoding.UTF8.GetString(
                        Release.Download(Release.Url + "version.txt"));
                    Release release = Release.Parse(text);
                    if (!release.NewerThan(Switcher.Version))
                    {
                        OnUi(delegate
                        {
                            updating = false;
                            MessageBox.Show(
                                "You have the newest version (" + Switcher.Version + ").",
                                "MagicBridge");
                        });
                        return;
                    }

                    OnUi(delegate { OfferUpdate(release); });
                }
                catch (Exception error)
                {
                    OnUi(delegate
                    {
                        updating = false;
                        UpdateFailed(error);
                    });
                }
            });
        }

        void OnUi(Action action) { ui.Post(delegate { action(); }, null); }

        void OfferUpdate(Release release)
        {
            DialogResult install = MessageBox.Show(
                "Version " + release.Version + " is available. You have "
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
                "Downloading version " + release.Version + "...",
                ToolTipIcon.Info);
            ThreadPool.QueueUserWorkItem(delegate { InstallUpdate(release); });
        }

        void InstallUpdate(Release release)
        {
            try
            {
                string file = Path.Combine(
                    Path.GetTempPath(),
                    "MagicBridge-Setup-" + release.Version + ".exe");
                byte[] setup = release.Fetch("MagicBridge-Setup.exe", Release.Download);
                File.WriteAllBytes(file, setup);
                // closes this program, replaces it and starts the new one
                System.Diagnostics.Process.Start(file, "/quiet");
            }
            catch (Exception error)
            {
                OnUi(delegate
                {
                    updating = false;
                    UpdateFailed(error);
                });
            }
        }

        static void UpdateFailed(Exception error)
        {
            MessageBox.Show(
                "The update didn't work: " + error.Message + "\n\nNothing was changed. "
                    + "You can also download it from "
                    + "github.com/shluboto/MagicBridge/releases.",
                "MagicBridge");
        }

        Form connectWindow;

        void AskMac()
        {
            if (connectWindow != null)
            {
                connectWindow.Activate();
                return;
            }

            connectWindow = new ConnectWindow(delegate(string address, byte[] key)
            {
                Config.Mac = address;
                Config.MacKey = key;
                Config.Save(settings);
                switcher.SetMac(address, key);
                tray.ShowBalloonTip(
                    4000,
                    "MagicBridge",
                    "Connected to the Mac. F16 now moves keyboard and mouse.",
                    ToolTipIcon.Info);
            });

            connectWindow.FormClosed += delegate { connectWindow = null; };
            connectWindow.Show();
        }

        void ShowReport()
        {
            tray.ShowBalloonTip(
                3000,
                "MagicBridge",
                "Collecting the diagnosis report...",
                ToolTipIcon.Info);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = Report.Text(switcher, true);
                ui.Post(delegate { ShowReportWindow(text); }, null);
            });
        }

        static void ShowReportWindow(string text)
        {
            Form window = new Form();
            window.Text = "MagicBridge diagnosis report";
            window.ClientSize = new Size(820, 560);
            window.StartPosition = FormStartPosition.CenterScreen;

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.Dock = DockStyle.Fill;
            box.Font = new Font("Consolas", 9);
            box.BackColor = Color.White;
            box.Text = text.Replace("\n", "\r\n");

            Label label = new Label();
            label.Dock = DockStyle.Top;
            label.Height = 40;
            label.Padding = new Padding(8);
            label.Text = "The report of both computers is copied. Paste it with Ctrl+V.";

            Button copy = new Button();
            copy.Text = "Copy again";
            copy.Dock = DockStyle.Bottom;
            copy.Height = 34;
            copy.Click += delegate { Clipboard.SetText(box.Text); };

            window.Controls.Add(box);
            window.Controls.Add(label);
            window.Controls.Add(copy);
            try
            {
                Clipboard.SetText(box.Text);
            }
            catch (Exception) { }

            window.Show();
            window.Activate();
        }

        static string AutoPath { get { return "\"" + Application.ExecutablePath + "\""; } }

        static bool AutoStart()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && AutoPath.Equals(key.GetValue("MagicBridge"));
        }

        static void SetAutoStart(bool on)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue("MagicBridge", AutoPath);
                else key.DeleteValue("MagicBridge", false);
            }
        }

        void Quit()
        {
            SystemEvents.SessionSwitch -= OnSession;
            SystemEvents.PowerModeChanged -= OnPower;
            ReleaseAll();
            dimmer.Clear();
            switcher.Stop();
            Native.UnhookWindowsHookEx(keyHook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            Native.UnregisterHotKey(hotkeyWindow.Handle, 2);
            tray.Visible = false;

            ExitThread();
        }
    }

    static class Program
    {
        static void Crashed(Exception error, bool ending)
        {
            string text = DateTime.Now.ToString("s") + " " + error + Environment.NewLine;
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.AppendAllText(Path.Combine(Config.Dir, "crash.log"), text);
            }
            catch (Exception) { }

            MessageBox.Show(
                "MagicBridge ran into an error" + (ending ? " and has to stop" : "") + ":\n\n"
                    + (error == null ? "unknown" : error.Message)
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
            using (Mutex single = new Mutex(true, "MagicBridge.SingleInstance", out first))
            {
                // opened again from the Start menu: the running MagicBridge shows its Settings
                if (!first)
                {
                    AskRunningToShowSettings();
                    return;
                }

                Application.EnableVisualStyles();
                if (!TakeOverKeyBridge()) return;

                // a start that fails says so, instead of ending without a trace
                Application.ThreadException +=
                    delegate(object sender, ThreadExceptionEventArgs args)
                {
                    Crashed(args.Exception, false);
                };

                AppDomain.CurrentDomain.UnhandledException +=
                    delegate(object sender, UnhandledExceptionEventArgs args)
                {
                    Crashed(args.ExceptionObject as Exception, true);
                };

                TrayApp app;
                try
                {
                    app = new TrayApp();
                }
                catch (Exception error)
                {
                    Crashed(error, true);
                    return;
                }

                Application.Run(app);
            }
        }

        static void AskRunningToShowSettings()
        {
            try
            {
                using (EventWaitHandle request =
                    EventWaitHandle.OpenExisting(ShowSettingsEvent))
                    request.Set();
            }
            catch (Exception) { }
        }

        // False when the settings of KeyBridge couldn't be taken over, after saying so.
        static bool TakeOverKeyBridge()
        {
            try
            {
                Config.TakeOver(
                    Path.Combine(Path.GetDirectoryName(Config.Dir), "KeyBridge"),
                    Config.Dir);

                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    "The settings of KeyBridge couldn't be taken over. "
                        + "Restart the PC, then start MagicBridge again.\n\n" + error.Message,
                    "MagicBridge");
                return false;
            }
        }
    }
}
