// MagicBridge Setup: installs and uninstalls MagicBridge for the current user, plus the Magic
// Mouse scroll driver.
//   (no argument)   the install window
//   /uninstall      started from Windows Settings > Apps
//   /driver, /driver-remove   the part that needs admin rights, started by this program itself
//   /repair         started by the scheduled task
//   /quiet          installs, or with /uninstall removes, without a window (updates and tests)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using MagicBridge;

[assembly: AssemblyTitle("MagicBridge Setup")]
[assembly: AssemblyProduct("MagicBridge")]
[assembly: AssemblyVersion("2.9.9.0")]

static class Setup
{
    // Old: the name this app had before
    const string Version = "2.9.9", App = "MagicBridge", Old = "KeyBridge";
    const string Run = "Software\\Microsoft\\Windows\\CurrentVersion\\Run",
        Apps = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\";
    static readonly string Local =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Dest = Path.Combine(Local, "Programs\\" + App),
        Self = Application.ExecutablePath;
    static readonly string Shortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), App + ".lnk");
    static readonly string Exe = Path.Combine(Dest, App + ".exe");
    const int RestartNeeded = 10, Failed = 1, NoDriver = 11;
    static bool installed, removed, startWithWindows = true;
    static int driverCode;

    [STAThread]
    static int Main(string[] args)
    {
        string a = args.Length > 0 ? args[0] : "";
        try
        {
            if (a == "/driver")
                return ScrollDriver.Install(Self, args.Length > 1 ? args[1] : null)
                    ? RestartNeeded
                    : 0;
            if (a == "/driver-remove")
            {
                ScrollDriver.Remove();
                // the uninstall copy: gone with the restart (needs admin rights, so it is done
                // here)
                string dir = Path.GetDirectoryName(Self);
                if (Path.GetFileName(dir).StartsWith("MagicBridge-")
                    && dir.StartsWith(
                        Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    // 4: MOVEFILE_DELAY_UNTIL_REBOOT
                    MoveFileEx(Self, null, 4);
                    MoveFileEx(dir, null, 4);
                }
                return 0;
            }
            if (a == "/repair")
            {
                ScrollDriver.Repair();
                return 0;
            }
        }
        catch (Exception e)
        {
            MessageBox.Show(
                "The scroll driver: " + e.Message,
                "MagicBridge",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return Failed;
        }
        Application.EnableVisualStyles();
        if (Array.IndexOf(args, "/quiet") >= 0) return Quiet(a == "/uninstall");
        if (a == "/uninstall" && Self.StartsWith(Dest, StringComparison.OrdinalIgnoreCase))
        {
            // A running program can't delete its own folder. The copy goes in a new folder of
            // its own, removed at the next restart.
            string dir = Path.Combine(
                Path.GetTempPath(), "MagicBridge-" + Guid.NewGuid().ToString("N"));
            string copy = Path.Combine(dir, "MagicBridge-Uninstall.exe");
            Directory.CreateDirectory(dir);
            File.Copy(Self, copy, true);
            Process.Start(copy, "/uninstall");
            return 0;
        }
        if (a == "/uninstall")
            Show(
                "Uninstall",
                "This removes MagicBridge, its settings and the Magic Mouse scroll driver."
                    + "\n\nWindows asks once for permission.",
                Uninstall);
        else
            Show(
                "Install",
                "Use your Apple keyboard and Magic Mouse on Windows, "
                    + "and move them between this PC and your Mac with F16.\n\n"
                    + "Windows asks once for permission, "
                    + "to set up scrolling for the Magic Mouse. "
                    + "An earlier version is replaced and your settings stay.",
                Install);
        return 0;
    }

    static int Quiet(bool remove)
    {
        try
        {
            if (remove)
            {
                Uninstall(delegate { });
                return removed ? 0 : Failed;
            }
            Install(delegate { }, false);
            StartWithWindows(startWithWindows);
            Process.Start(Exe);
            return driverCode == NoDriver ? 0 : driverCode;
        }
        catch (Exception e)
        {
            // the update stopped the app: don't leave the PC without it
            if (!remove)
            {
                try
                {
                    if (File.Exists(Exe)) Process.Start(Exe);
                }
                catch (Exception) { }
            }
            MessageBox.Show(
                "MagicBridge was not installed: " + e.Message,
                "MagicBridge",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return Failed;
        }
    }

    static void Show(string verb, string text, Func<Action<string>, string> work)
    {
        Form f = new Form();
        f.Text = App + " " + Version + " Setup";
        f.ClientSize = new Size(480, 270);
        f.StartPosition = FormStartPosition.CenterScreen;
        f.FormBorderStyle = FormBorderStyle.FixedDialog;
        f.MaximizeBox = f.MinimizeBox = false;
        f.Font = new Font("Segoe UI", 9.75f);
        f.BackColor = Color.White;
        try
        {
            f.Icon = Icon.ExtractAssociatedIcon(Self);
        }
        catch (Exception) { }

        Label h = new Label();
        h.Text = App;
        h.Font = new Font("Segoe UI", 18);
        h.SetBounds(22, 16, 436, 40);
        Label t = new Label();
        t.Text = text;
        t.Location = new Point(24, 62);
        t.MaximumSize = new Size(432, 0);
        t.AutoSize = true;
        Label s = new Label();
        s.SetBounds(24, 166, 432, 22);
        s.ForeColor = Color.DimGray;
        ProgressBar b = new ProgressBar();
        b.SetBounds(24, 190, 432, 14);
        b.Style = ProgressBarStyle.Marquee;
        b.Visible = false;
        Button go = new Button();
        go.Text = verb;
        go.SetBounds(252, 222, 98, 32);
        Button no = new Button();
        no.Text = "Cancel";
        no.SetBounds(358, 222, 98, 32);
        no.Click += delegate { f.Close(); };
        CheckBox auto = new CheckBox();
        auto.Text = "Start with Windows";
        auto.AutoSize = true;
        auto.Visible = false;

        bool busy = false;
        f.FormClosing += delegate(object o, FormClosingEventArgs e) { e.Cancel = busy; };
        f.FormClosed += delegate
        {
            if (installed)
            {
                StartWithWindows(auto.Checked);
                Process.Start(Exe);
            }
        };
        go.Click += delegate
        {
            busy = true;
            go.Enabled = no.Enabled = false;
            b.Visible = true;
            Thread w = new Thread(delegate()
            {
                string r;
                try
                {
                    r = work(delegate(string m)
                    {
                        f.Invoke((Action)delegate { s.Text = m; });
                    });
                }
                catch (Exception e)
                {
                    r = verb + " didn't finish: " + e.Message;
                }
                f.Invoke((Action)delegate
                {
                    busy = false;
                    b.Visible = go.Visible = false;
                    s.Text = "";
                    t.Text = r;
                    int y = t.Bottom + 18;
                    auto.Visible = installed;
                    auto.Checked = startWithWindows;
                    auto.Location = new Point(24, y + 6);
                    no.Text = installed ? "Finish" : "Close";
                    no.Top = y;
                    no.Enabled = true;
                    f.ClientSize = new Size(480, y + 48);
                    f.Location = new Point(
                        Screen.FromControl(f).WorkingArea.X
                            + (Screen.FromControl(f).WorkingArea.Width - f.Width) / 2,
                        Screen.FromControl(f).WorkingArea.Y
                            + (Screen.FromControl(f).WorkingArea.Height - f.Height) / 2);
                    no.Focus();
                });
            });
            w.SetApartmentState(ApartmentState.STA);
            w.Start();
        };
        f.Controls.AddRange(new Control[] { h, t, s, b, auto, go, no });
        f.AcceptButton = go;
        f.CancelButton = no;
        Application.Run(f);
    }

    static string Install(Action<string> say) { return Install(say, true); }

    static string Install(Action<string> say, bool ask)
    {
        say("Closing the running version...");
        Stop();
        say("Copying files...");
        Directory.CreateDirectory(Dest);
        string exe = Exe, setup = Path.Combine(Dest, "MagicBridge-Setup.exe");
        Extract(App + ".exe", exe);
        Extract("Help.txt", Path.Combine(Dest, "Help.txt"));
        if (!string.Equals(Self, setup, StringComparison.OrdinalIgnoreCase))
            File.Copy(Self, setup, true);
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Run))
        using (RegistryKey before = Registry.CurrentUser.OpenSubKey(Apps + App))
        {
            // an update keeps the choice made before
            startWithWindows = before == null || k.GetValue(App) != null;
            k.DeleteValue(Old, false);
        }
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Apps + App))
        {
            k.SetValue("DisplayName", App);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", App);
            k.SetValue("DisplayIcon", exe);
            k.SetValue("InstallLocation", Dest);
            k.SetValue("UninstallString", "\"" + setup + "\" /uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        Registry.CurrentUser.DeleteSubKeyTree(Apps + Old, false);
        DeleteFolder(Path.Combine(Local, Old));
        try
        {
            MakeShortcut(exe);
        }
        catch (Exception) { }

        int code = 0;
        if (!ScrollDriver.Fits)
        {
            code = NoDriver;
        }
        else if (!ScrollDriver.Current())
        {
            string arg = "/driver", copy = null;
            if (!ScrollDriver.Present && ask)
            {
                say("Waiting for the scroll driver...");
                DriverWindow w = new DriverWindow(Path.GetDirectoryName(Self));
                w.ShowDialog();
                if (w.Result == DriverWindow.Choice.Skip) arg = null;
                if (w.Result == DriverWindow.Choice.File)
                {
                    // with admin rights, a network drive may be out of reach
                    copy = Path.GetTempFileName();
                    File.Copy(w.Path, copy, true);
                    arg += " \"" + copy + "\"";
                }
            }
            if (arg != null)
                say("Setting up scrolling: please allow it in the Windows prompt...");
            code = arg == null ? Failed : Elevated(setup, arg);
            if (copy != null) File.Delete(copy);
        }
        installed = true;
        driverCode = code;
        return NextSteps(code);
    }

    // The last page: what is left to do.
    static string NextSteps(int driver)
    {
        List<string> l = new List<string>();
        if (driver == RestartNeeded)
            l.Add("Restart the PC once, so that scrolling with the Magic Mouse works.");
        else if (driver == NoDriver)
            l.Add("Swiping to scroll needs Apple's driver, which exists only for PCs with an "
                + "Intel or AMD processor. Hold the right mouse button and move the mouse to "
                + "scroll.");
        else if (driver != 0)
            l.Add("Scrolling with the Magic Mouse was not set up. "
                + "Run this setup again to do it later. "
                + "Until then, hold the right mouse button and move the mouse to scroll.");
        if (!ConnectedToMac())
        {
            l.Add("On the Mac: install MagicBridge, open it and leave its Settings window "
                + "open.");
            l.Add("On the PC: click Finish and choose your Mac in the window that opens. "
                + "If both computers show the same code, click Allow on the Mac.");
        }
        l.Add("Press F16 to move keyboard and mouse to the other computer, "
            + "then click the mouse once to wake it. Unplug their cables first.");
        string t = "MagicBridge is installed. What's left to do:\n";
        for (int i = 0; i < l.Count; i++) t += "\n" + (i + 1) + ".  " + l[i] + "\n";
        return t + "\nYou find MagicBridge at its icon near the clock: right-click it for the "
            + "menu and Settings. After moving the devices to this PC, wait about 3 minutes "
            + "before you restart it.";
    }

    static bool ConnectedToMac()
    {
        try
        {
            string settings = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                App + "\\settings.ini");
            return File.ReadAllText(settings).Contains("MacKey=");
        }
        catch (Exception)
        {
            return false;
        }
    }

    static void StartWithWindows(bool on)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Run))
        {
            if (on) k.SetValue(App, "\"" + Exe + "\"");
            else k.DeleteValue(App, false);
        }
    }

    static string Uninstall(Action<string> say)
    {
        say("Removing the scroll driver: please allow it in the Windows prompt...");
        if (Elevated(Self, "/driver-remove") != 0)
            return "Windows didn't give permission, so nothing was removed.";
        say("Removing MagicBridge...");
        Stop();
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Run))
            k.DeleteValue(App, false);
        Registry.CurrentUser.DeleteSubKeyTree(Apps + App, false);
        try
        {
            File.Delete(Shortcut);
        }
        catch (Exception) { }
        DeleteFolder(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App));
        DeleteFolder(Dest);
        removed = true;
        return "MagicBridge was removed. Restart the PC to finish.";
    }

    static void Stop()
    {
        foreach (string n in new string[] { App, Old })
        {
            foreach (Process p in Process.GetProcessesByName(n))
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
                catch (Exception) { }
            }
        }
        try // KeyBridge reached the Mac with ssh.exe, which can outlive it
        {
            using (System.Management.ManagementObjectSearcher q =
                new System.Management.ManagementObjectSearcher(
                    "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='ssh.exe'"))
            {
                foreach (System.Management.ManagementObject o in q.Get())
                {
                    if (!("" + o["CommandLine"]).Contains("id_keybridge")) continue;
                    try
                    {
                        Process.GetProcessById(Convert.ToInt32(o["ProcessId"])).Kill();
                    }
                    catch (Exception) { }
                }
            }
        }
        catch (Exception) { }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);

    static int Elevated(string exe, string arg)
    {
        ProcessStartInfo i = new ProcessStartInfo(exe, arg);
        i.Verb = "runas";
        i.UseShellExecute = true;
        try
        {
            using (Process p = Process.Start(i))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
        catch (Exception)
        {
            return Failed;
        }
    }

    static void MakeShortcut(string exe)
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        object l = shell.GetType().InvokeMember(
            "CreateShortcut",
            BindingFlags.InvokeMethod,
            null,
            shell,
            new object[] { Shortcut });
        l.GetType().InvokeMember(
            "TargetPath", BindingFlags.SetProperty, null, l, new object[] { exe });
        l.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
    }

    static void DeleteFolder(string d)
    {
        try
        {
            if (Directory.Exists(d)) Directory.Delete(d, true);
        }
        catch (Exception) { }
    }

    static void Extract(string name, string path)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (FileStream f = File.Create(path))
            s.CopyTo(f);
    }
}
