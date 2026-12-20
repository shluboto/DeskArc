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
[assembly: AssemblyVersion("1.1.0.0")]

namespace MagicBridge
{
    public static class Config
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MagicBridge");
        public static string KeyFile { get { return Path.Combine(Dir, "id_magicbridge"); } }
        public static string Mac = "";

        // Takes over the settings, SSH key and Mac identity of KeyBridge, the name this app had before.
        public static void TakeOver(string old, string dir)
        {
            if (!Directory.Exists(old) || Directory.Exists(dir)) return;
            Directory.Move(old, dir);
            foreach (string end in new string[] { "", ".pub" })
            {
                string k = Path.Combine(dir, "id_keybridge" + end);
                if (File.Exists(k)) File.Move(k, Path.Combine(dir, "id_magicbridge" + end));
            }
            string hosts = Path.Combine(dir, "known_hosts");
            if (File.Exists(hosts)) File.WriteAllText(hosts, File.ReadAllText(hosts).Replace("keybridge-mac ", "magicbridge-mac "));
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            Directory.CreateDirectory(Dir);
            string f = Path.Combine(Dir, "settings.ini");
            if (!File.Exists(f)) return s;
            foreach (string line in File.ReadAllLines(f))
            {
                int i = line.IndexOf('='); if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (k == "Mac") { Mac = v; continue; }
                FieldInfo p = typeof(Settings).GetField(k);
                if (p == null) continue;
                try { p.SetValue(s, p.FieldType.IsEnum ? Enum.Parse(p.FieldType, v) : Convert.ChangeType(v, p.FieldType)); } catch (Exception) { }
            }
            return s;
        }

        public static void Save(Settings s)
        {
            List<string> l = new List<string>();
            foreach (FieldInfo p in typeof(Settings).GetFields()) l.Add(p.Name + "=" + p.GetValue(s));
            l.Add("Mac=" + Mac);
            File.WriteAllLines(Path.Combine(Dir, "settings.ini"), l.ToArray());
        }
    }

    class HotkeyWindow : NativeWindow
    {
        public Action Pressed;
        public HotkeyWindow() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x312 && Pressed != null) Pressed(); base.WndProc(ref m); }
    }

    // Darkens all screens with a click-through black layer, for screens that ignore brightness commands.
    class Dimmer
    {
        readonly List<Form> layers = new List<Form>();
        volatile int level; // 0 = off, up to 80 percent darker
        public bool Active { get { return level > 0; } }

        public void Change(int delta)
        {
            level = Math.Max(0, Math.Min(80, level - delta));
            if (level == 0) { Clear(); return; }
            if (layers.Count != Screen.AllScreens.Length) { Clear(); foreach (Screen s in Screen.AllScreens) layers.Add(Make(s)); }
            foreach (Form f in layers) { f.Opacity = level / 100.0; NativeLayer.Top(f.Handle); }
        }

        public void Clear() { foreach (Form f in layers) f.Close(); layers.Clear(); }

        static Form Make(Screen s)
        {
            Form f = new LayerForm();
            f.FormBorderStyle = FormBorderStyle.None; f.ShowInTaskbar = false; f.BackColor = Color.Black;
            f.StartPosition = FormStartPosition.Manual; f.Bounds = s.Bounds; f.TopMost = true; f.Opacity = 0;
            f.Show();
            return f;
        }

        class LayerForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                // layered, click-through, no taskbar button, never takes focus
                get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8; return c; }
            }
        }
    }

    static class NativeLayer
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        public static void Top(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
    }

    class TrayApp : ApplicationContext
    {
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        readonly Settings s = Config.Load();
        readonly Engine engine;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly HotkeyWindow hot = new HotkeyWindow();
        readonly SynchronizationContext ui;
        readonly Native.HookProc proc, mouseProc;
        readonly MouseLogic mouse;
        readonly Switcher switcher;
        readonly Dimmer dimmer = new Dimmer();
        IntPtr hook, mouseHook; bool present, mousePresent, active; Form diag;

        public TrayApp()
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            engine = new Engine(s); proc = OnKey;
            mouse = new MouseLogic(s); mouseProc = OnMouse;
            Look();
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += delegate { BuildMenu(); };
            BuildMenu();
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); };
            switcher = new Switcher(
                delegate(string t, bool bad) { ui.Post(delegate { tray.ShowBalloonTip(4000, "MagicBridge", t, bad ? ToolTipIcon.Warning : ToolTipIcon.Info); }, null); },
                delegate { ui.Post(delegate { ReleaseAll(); }, null); });
            Native.NoBrightness = delegate { ui.Post(delegate { tray.ShowBalloonTip(6000, "MagicBridge", "This screen ignores brightness commands, so F1/F2 now darken the picture instead.", ToolTipIcon.Info); }, null); };
            Native.AlwaysSoftDim = s.DimPicture;
            Native.SoftDimActive = delegate { return dimmer.Active; };
            Native.SoftDim = delegate(int d) { ui.Post(delegate { dimmer.Change(d); }, null); };
            switcher.MacMoved = delegate(string l) { ui.Post(delegate { Config.Mac = l; Config.Save(s); }, null); };
            Bluetooth.KeyboardCode = s.KeyboardCode;
            Bluetooth.ShowCode = delegate(string code) { ui.Post(delegate { ShowCode(code); }, null); };
            switcher.SetMac(Config.Mac);
            hot.Pressed = switcher.ToMac;
            bool hotOk = Native.RegisterHotKey(hot.Handle, 2, 0x4000, 0x7F); // F16, no repeat
            hotOk |= Native.RegisterHotKey(hot.Handle, 1, 0x400B, 'K'); // backup: Win+Ctrl+Alt+K = control+option+cmd+K
            InstallHook(); Refresh(); tray.Visible = true;
            if (!hotOk) tray.ShowBalloonTip(4000, "MagicBridge", "F16 is used by another program, so use the tray menu to switch.", ToolTipIcon.Warning);
            timer.Interval = 3000; timer.Tick += delegate { Look(); Refresh(); }; timer.Start();
            SystemEvents.SessionSwitch += OnSession; SystemEvents.PowerModeChanged += OnPower;
        }

        void OnSession(object o, SessionSwitchEventArgs e) { ui.Post(delegate { ReleaseAll(); InstallHook(); }, null); }
        void OnPower(object o, PowerModeChangedEventArgs e) { ui.Post(delegate { ReleaseAll(); InstallHook(); }, null); }

        void InstallHook()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) MessageBox.Show("Windows refused the keyboard hook (error " + Marshal.GetLastWin32Error() + ").", "MagicBridge");
            UpdateMouseHook(true);
        }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && active)
            {
                Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                if ((k.flags & 0x10) == 0) // leave keys sent by programs (including ourselves) alone
                {
                    List<Out> o = new List<Out>();
                    engine.GermanLayout = Native.IsGermanLayout();
                    engine.Extended = (k.flags & 1) != 0;
                    if (k.vkCode >= VK.F1 && k.vkCode <= VK.F12) engine.FullScreen = s.GameFKeys && Native.ForegroundFullScreen();
                    bool block = engine.Process(k.vkCode, k.scanCode, (k.flags & 0x80) == 0, o);
                    if (o.Count > 0) Native.Send(o);
                    if (block) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }

        void Look()
        {
            List<RawDevice> all = Native.AppleDevices();
            present = Native.Present(all, 1); mousePresent = Native.Present(all, 0);
            if (mousePresent) RepairScroll();
        }

        // After the mouse is paired again (e.g. back from the Mac), Windows forgets the scroll driver
        // setting. A scheduled task set up by Install.cmd puts it back; it runs only when needed.
        DateTime lastRepair = DateTime.MinValue; int repairs;
        void RepairScroll()
        {
            if ((DateTime.Now - lastRepair).TotalSeconds < 60 || (switcher != null && switcher.Busy)) return; // never during a switch
            ulong addr = MouseWithoutScrollDriver();
            if (addr == 0) { repairs = 0; return; } // all fine: allow repairs again after the next switch
            if (repairs >= 3) return;                             // gave up until the setting is back
            lastRepair = DateTime.Now; repairs++;
            try
            {
                System.Diagnostics.ProcessStartInfo p = new System.Diagnostics.ProcessStartInfo("schtasks.exe", "/run /tn \"MagicBridge mouse repair\"");
                p.UseShellExecute = false; p.CreateNoWindow = true;
                System.Diagnostics.Process.Start(p);
                Switcher.Log("scroll driver setting missing, repair started");
                WatchRepair(addr);
            }
            catch (Exception e) { Switcher.Log("repair: " + e.Message); }
        }

        void WatchRepair(ulong addr)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    string r = RepairWatch.Run(
                        delegate { return Bluetooth.Paired(addr); }, delegate { return Bluetooth.Connected(addr); },
                        delegate { return switcher.Busy; }, Thread.Sleep,
                        delegate { ui.Post(delegate { tray.ShowBalloonTip(6000, "MagicBridge", "Scrolling is set up. Click the mouse once more to reconnect it.", ToolTipIcon.Info); }, null); });
                    Switcher.Log("scroll repair: " + r);
                }
                catch (Exception e) { Switcher.Log("scroll repair: " + e.Message); }
            });
            t.IsBackground = true; t.Start();
        }

        // The Bluetooth address of a mouse that lacks the scroll driver setting, or 0.
        static ulong MouseWithoutScrollDriver()
        {
            try
            {
                using (RegistryKey svc = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                    if (svc == null) return 0; // driver not installed: nothing to repair
                using (RegistryKey bt = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                {
                    if (bt == null) return 0;
                    foreach (string dev in bt.GetSubKeyNames())
                    {
                        if (dev.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) < 0 ||
                            !System.Text.RegularExpressions.Regex.IsMatch(dev, "PID&(0323|0269|0310|030D)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                        using (RegistryKey d = bt.OpenSubKey(dev))
                            foreach (string inst in d.GetSubKeyNames())
                                try
                                {
                                    using (RegistryKey i = d.OpenSubKey(inst))
                                    {
                                        string[] f = i == null ? null : i.GetValue("LowerFilters") as string[];
                                        System.Text.RegularExpressions.Match a = System.Text.RegularExpressions.Regex.Match(inst, "&([0-9A-F]{12})_", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                        if (i != null && (f == null || Array.IndexOf(f, "applewirelessmouse") < 0)) return a.Success ? Bluetooth.Parse(a.Groups[1].Value) : ulong.MaxValue;
                                    }
                                }
                                catch (Exception) { }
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
                Native.MSLLHOOKSTRUCT k = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.MSLLHOOKSTRUCT));
                if ((k.flags & 1) == 0)
                {
                    int id = w.ToInt32(), dx = 0, dy = 0;
                    MouseMsg m = id == 0x200 ? MouseMsg.Move : id == 0x204 ? MouseMsg.RightDown : id == 0x205 ? MouseMsg.RightUp
                        : id == 0x20A ? MouseMsg.Wheel : id == 0x20E ? MouseMsg.HWheel : MouseMsg.Other;
                    if (m == MouseMsg.Move) { Native.POINT p; Native.GetCursorPos(out p); dx = k.x - p.x; dy = k.y - p.y; }
                    List<MouseOut> o = new List<MouseOut>();
                    bool block = mouse.Process(m, dx, dy, (short)(k.mouseData >> 16), active && engine.FnHeld, o);
                    if (o.Count > 0) Native.SendMouse(o);
                    if (block) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(mouseHook, code, w, l);
        }

        // The mouse hook only exists while it is needed.
        void UpdateMouseHook(bool fresh)
        {
            bool want = s.Enabled && diag == null && (mousePresent || !s.OnlyWithAppleKeyboard);
            if (mouseHook != IntPtr.Zero && (!want || fresh)) { Native.UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; mouse.Reset(); }
            if (want && mouseHook == IntPtr.Zero) mouseHook = Native.SetWindowsHookEx(14, mouseProc, Native.GetModuleHandle(null), 0);
        }

        void ReleaseAll() { mouse.Reset(); List<Out> o = new List<Out>(); engine.Reset(o); Native.Send(o); }

        void Refresh()
        {
            bool now = s.Enabled && diag == null && (present || !s.OnlyWithAppleKeyboard);
            if (now != active || tray.Icon == null)
            {
                if (active) ReleaseAll();
                active = now; tray.Icon = MakeIcon(active);
            }
            UpdateMouseHook(false);
            tray.Text = "MagicBridge: " + (active ? "on" : !s.Enabled ? "off" : diag != null ? "paused (diagnostics)" : "waiting for Apple keyboard");
        }

        static Icon MakeIcon(bool on)
        {
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (Brush bg = new SolidBrush(on ? Color.FromArgb(30, 110, 220) : Color.Gray))
                using (Font f = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.FillRectangle(bg, 1, 5, 30, 22);
                    g.DrawString("MB", f, Brushes.White, 2, 4);
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }

        void Toggle() { s.Enabled = !s.Enabled; Changed(); }
        void Changed() { ReleaseAll(); Config.Save(s); Refresh(); }

        ToolStripMenuItem Item(string text, bool check, Action a)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text); i.Checked = check; i.Click += delegate { a(); }; return i;
        }

        void BuildMenu()
        {
            ToolStripItemCollection m = tray.ContextMenuStrip.Items;
            m.Clear();
            m.Add(Item("Enabled", s.Enabled, Toggle));
            m.Add(Item("Only when Apple devices are connected", s.OnlyWithAppleKeyboard, delegate { s.OnlyWithAppleKeyboard = !s.OnlyWithAppleKeyboard; Changed(); }));
            m.Add(new ToolStripSeparator());
            ToolStripMenuItem c = new ToolStripMenuItem("Cmd key works as");
            c.DropDownItems.Add(Item("Ctrl, like on a Mac", s.Cmd == CmdMode.Ctrl, delegate { s.Cmd = CmdMode.Ctrl; Changed(); }));
            c.DropDownItems.Add(Item("Windows key", s.Cmd == CmdMode.Windows, delegate { s.Cmd = CmdMode.Windows; Changed(); }));
            m.Add(c);
            m.Add(Item("Control key works as Windows key", s.ControlIsWin, delegate { s.ControlIsWin = !s.ControlIsWin; Changed(); }));
            ToolStripMenuItem f = new ToolStripMenuItem("Substitute for Fn");
            f.DropDownItems.Add(Item("Right Cmd", s.Fn == FnKey.RightCommand, delegate { s.Fn = FnKey.RightCommand; Changed(); }));
            f.DropDownItems.Add(Item("Caps Lock", s.Fn == FnKey.CapsLock, delegate { s.Fn = FnKey.CapsLock; Changed(); }));
            f.DropDownItems.Add(Item("None", s.Fn == FnKey.None, delegate { s.Fn = FnKey.None; Changed(); }));
            m.Add(f);
            m.Add(Item("Top row: media keys first", s.MediaFirst, delegate { s.MediaFirst = !s.MediaFirst; Changed(); }));
            m.Add(Item("Games (full screen): F1-F12 are normal F-keys", s.GameFKeys, delegate { s.GameFKeys = !s.GameFKeys; Changed(); }));
            m.Add(Item("Mac arrow shortcuts (Cmd/Option + arrows)", s.TextNavigation, delegate { s.TextNavigation = !s.TextNavigation; Changed(); }));
            m.Add(Item("German Mac characters (Option+L = @)", s.GermanMacChars, delegate { s.GermanMacChars = !s.GermanMacChars; Changed(); }));
            m.Add(Item("F1/F2 darken the picture (if the monitor ignores brightness)", s.DimPicture, delegate { s.DimPicture = !s.DimPicture; Native.AlwaysSoftDim = s.DimPicture; if (!s.DimPicture) dimmer.Clear(); Changed(); }));
            m.Add(Item("Number pad: always numbers, clear = Esc", s.MacNumpad, delegate { s.MacNumpad = !s.MacNumpad; Changed(); }));
            m.Add(Item("Swap ^ and < keys", s.SwapCaretAngle, delegate { s.SwapCaretAngle = !s.SwapCaretAngle; Changed(); }));
            m.Add(new ToolStripSeparator());
            m.Add(Item("Scroll: hold right mouse button and move", s.RightDragScroll, delegate { s.RightDragScroll = !s.RightDragScroll; Changed(); }));
            m.Add(Item("Reverse scroll direction", s.ReverseScroll, delegate { s.ReverseScroll = !s.ReverseScroll; Changed(); }));
            m.Add(new ToolStripSeparator());
            ToolStripMenuItem b = new ToolStripMenuItem("Switch PC / Mac (experimental)");
            b.DropDownItems.Add(Item("Move to Mac   (F16)", false, delegate { switcher.ToMac(); }));
            b.DropDownItems.Add(Item("Bring to PC", false, delegate { switcher.ToPc(); }));
            b.DropDownItems.Add(Item("Test connection", false, delegate { switcher.Test(); }));
            b.DropDownItems.Add(Item("Connect to Mac...", false, AskMac));
            b.DropDownItems.Add(Item("Pair the keyboard with a code", s.KeyboardCode, delegate { s.KeyboardCode = !s.KeyboardCode; Bluetooth.KeyboardCode = s.KeyboardCode; Changed(); }));
            m.Add(b);
            m.Add(new ToolStripSeparator());
            m.Add(Item("Diagnosis report (copy for Claude)", false, ShowReport));
            m.Add(Item("Key and mouse test...", false, ShowDiag));
            m.Add(Item("Install update from Downloads", false, UpdateFromDownloads));
            m.Add(Item("Start with Windows", AutoStart(), delegate { SetAutoStart(!AutoStart()); }));
            m.Add(Item("Quit", false, Quit));
        }

        Form codeWindow;
        void ShowCode(string code)
        {
            if (codeWindow != null) { codeWindow.Dispose(); codeWindow = null; }
            if (code == null) return;
            Form f = codeWindow = new Form();
            f.Text = "MagicBridge"; f.ClientSize = new Size(460, 170); f.StartPosition = FormStartPosition.CenterScreen;
            f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false; f.TopMost = true;
            Label l = new Label(); l.Text = "Type this code on the Apple keyboard, then press Enter:"; l.SetBounds(12, 16, 436, 28);
            l.Font = new Font("Segoe UI", 11); l.TextAlign = ContentAlignment.MiddleCenter;
            Label c = new Label(); c.Text = code; c.SetBounds(12, 56, 436, 90);
            c.Font = new Font("Segoe UI", 44, FontStyle.Bold); c.TextAlign = ContentAlignment.MiddleCenter;
            f.Controls.Add(l); f.Controls.Add(c);
            f.Show();
        }

        void AskMac()
        {
            using (Form d = new Form())
            {
                d.Text = "MagicBridge - Connect to Mac"; d.ClientSize = new Size(400, 120); d.StartPosition = FormStartPosition.CenterScreen;
                d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = d.MinimizeBox = false;
                Label l = new Label(); l.Text = "The line the Mac installer showed, e.g. anna@Annas-Mac.local"; l.SetBounds(12, 12, 376, 20);
                TextBox t = new TextBox(); t.Text = Config.Mac; t.SetBounds(12, 40, 376, 24);
                Button ok = new Button(); ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.SetBounds(308, 80, 80, 28);
                d.Controls.AddRange(new Control[] { l, t, ok }); d.AcceptButton = ok;
                if (d.ShowDialog() != DialogResult.OK) return;
                string v = t.Text.Trim();
                if (v != "" && !Switcher.ValidLogin(v)) { MessageBox.Show("Please use the form name@address.", "MagicBridge"); return; }
                if (v == "") { Config.Mac = ""; Config.Save(s); switcher.SetMac(""); return; }
                string cmd = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "connect-mac.cmd");
                if (!File.Exists(cmd)) { MessageBox.Show("connect-mac.cmd is missing. Run MagicBridge-Setup.exe again.", "MagicBridge"); return; }
                ThreadPool.QueueUserWorkItem(delegate
                {
                    int code = -1;
                    try
                    {
                        using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(cmd, v)) { p.WaitForExit(); code = p.ExitCode; }
                    }
                    catch (Exception) { }
                    ui.Post(delegate
                    {
                        if (code != 0) { tray.ShowBalloonTip(5000, "MagicBridge", "Connecting to the Mac didn't work. Nothing was changed.", ToolTipIcon.Warning); return; }
                        Config.Mac = v; Config.Save(s); switcher.SetMac(v, true); switcher.Test();
                    }, null);
                });
            }
        }

        void ShowReport()
        {
            tray.ShowBalloonTip(3000, "MagicBridge", "Collecting the diagnosis report...", ToolTipIcon.Info);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = switcher.Report(true);
                switcher.PushReport(text);
                ui.Post(delegate
                {
                    Form f = new Form(); f.Text = "MagicBridge diagnosis report"; f.ClientSize = new Size(820, 560); f.StartPosition = FormStartPosition.CenterScreen;
                    TextBox b = new TextBox(); b.Multiline = true; b.ReadOnly = true; b.ScrollBars = ScrollBars.Both; b.WordWrap = false;
                    b.Dock = DockStyle.Fill; b.Font = new Font("Consolas", 9); b.BackColor = Color.White; b.Text = text.Replace("\n", "\r\n");
                    Label l = new Label(); l.Dock = DockStyle.Top; l.Height = 40; l.Padding = new Padding(8);
                    l.Text = "Copied. Paste it into the chat (ctrl+V or cmd+V). It is also on the Mac: menu bar MB > Copy diagnosis report.";
                    Button c = new Button(); c.Text = "Copy again"; c.Dock = DockStyle.Bottom; c.Height = 34;
                    c.Click += delegate { Clipboard.SetText(b.Text); };
                    f.Controls.Add(b); f.Controls.Add(l); f.Controls.Add(c);
                    try { Clipboard.SetText(b.Text); } catch (Exception) { }
                    f.Show(); f.Activate();
                }, null);
            });
        }

        // Runs the newest MagicBridge-Setup*.exe from Downloads in update mode.
        void UpdateFromDownloads()
        {
            string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            FileInfo newest = null;
            try { foreach (string z in Directory.GetFiles(dl, "MagicBridge*Setup*.exe")) { FileInfo f = new FileInfo(z); if (newest == null || f.LastWriteTime > newest.LastWriteTime) newest = f; } }
            catch (Exception) { }
            if (newest == null) { MessageBox.Show("No MagicBridge-Setup.exe found in Downloads. Download the newest one from the chat first.", "MagicBridge"); return; }
            if (MessageBox.Show("Install " + newest.Name + " (" + newest.LastWriteTime.ToString("g") + ")?", "MagicBridge update", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                // downloaded files carry a "from the internet" mark; this update was asked for here, so remove it
                System.Diagnostics.ProcessStartInfo u = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                    "-NoProfile -Command \"Unblock-File -LiteralPath '" + newest.FullName.Replace("'", "''") + "'\"");
                u.UseShellExecute = false; u.CreateNoWindow = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(u)) p.WaitForExit(20000);
                System.Diagnostics.ProcessStartInfo r = new System.Diagnostics.ProcessStartInfo(newest.FullName, "/update");
                r.UseShellExecute = true;
                System.Diagnostics.Process.Start(r);
            }
            catch (Exception e) { MessageBox.Show("The update didn't work: " + e.Message, "MagicBridge"); }
        }

        void ShowDiag()
        {
            if (diag != null) { diag.Activate(); return; }
            diag = new Diagnostics(); Refresh();
            diag.FormClosed += delegate { diag = null; Refresh(); };
            diag.Show();
        }

        static string AutoPath { get { return "\"" + Application.ExecutablePath + "\""; } }
        static bool AutoStart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && AutoPath.Equals(k.GetValue("MagicBridge"));
        }
        static void SetAutoStart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("MagicBridge", AutoPath); else k.DeleteValue("MagicBridge", false);
        }

        void Quit()
        {
            SystemEvents.SessionSwitch -= OnSession; SystemEvents.PowerModeChanged -= OnPower;
            ReleaseAll(); dimmer.Clear(); switcher.Stop(); Native.UnhookWindowsHookEx(hook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            Native.UnregisterHotKey(hot.Handle, 1); Native.UnregisterHotKey(hot.Handle, 2);
            tray.Visible = false; ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex m = new Mutex(true, "MagicBridge.SingleInstance", out first))
            {
                if (!first) { MessageBox.Show("MagicBridge is already running. Look for the MB icon near the clock.", "MagicBridge"); return; }
                Application.EnableVisualStyles();
                try { Config.TakeOver(Path.Combine(Path.GetDirectoryName(Config.Dir), "KeyBridge"), Config.Dir); }
                catch (Exception e) { MessageBox.Show("The settings of KeyBridge couldn't be taken over. Restart the PC, then start MagicBridge again.\n\n" + e.Message, "MagicBridge"); return; }
                Application.Run(new TrayApp());
            }
        }
    }
}
