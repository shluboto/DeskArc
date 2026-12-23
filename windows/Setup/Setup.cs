// DeskArc Setup: installs and uninstalls DeskArc for the current user, plus the Magic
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
using DeskArc;

[assembly: AssemblyTitle("DeskArc Setup")]
[assembly: AssemblyProduct("DeskArc")]
[assembly: AssemblyVersion("3.0.0.0")]

static class Setup
{
    const string Version = "3.0.0";
    const string App = "DeskArc";
    const string Old = "MagicBridge"; // the name this app had before
    const string Run = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    const string Apps = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\";
    static readonly string Local =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Dest = Path.Combine(Local, "Programs\\" + App);
    static readonly string Self = Application.ExecutablePath;
    static readonly string Shortcut = ShortcutOf(App);
    static readonly string Exe = Path.Combine(Dest, App + ".exe");
    const int RestartNeeded = 10;
    const int Failed = 1;
    const int NoDriver = 11;
    static bool installed;
    static bool removed;
    static bool startWithWindows = true;
    static int driverCode;

    [STAThread]
    static int Main(string[] args)
    {
        string command = args.Length > 0 ? args[0] : "";
        try
        {
            int? adminCode = AdminPart(command, args);
            if (adminCode.HasValue) return adminCode.Value;
        }
        catch (Exception error)
        {
            MessageBox.Show(
                "The scroll driver: " + error.Message,
                "DeskArc",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return Failed;
        }

        Application.EnableVisualStyles();
        Theme.StayLight();
        if (Array.IndexOf(args, "/quiet") >= 0) return Quiet(command == "/uninstall");

        bool uninstall = command == "/uninstall";
        if (uninstall && Self.StartsWith(Dest, StringComparison.OrdinalIgnoreCase))
        {
            UninstallFromCopy();
            return 0;
        }

        if (uninstall)
        {
            Show(
                "Uninstall",
                "This removes DeskArc, its settings and the Magic Mouse scroll driver."
                    + "\n\nWindows asks once for permission.",
                Uninstall);
        }
        else
        {
            Show(
                "Install",
                "Use your Apple keyboard and Magic Mouse on Windows, "
                    + "and move them between this PC and your Mac with F16.\n\n"
                    + "Windows asks once for permission, "
                    + "to set up scrolling for the Magic Mouse. "
                    + "An earlier version is replaced and your settings stay.",
                Install);
        }

        return 0;
    }

    // The parts that run with admin rights. Null when the command is none of them.
    static int? AdminPart(string command, string[] args)
    {
        if (command == "/driver")
        {
            string files = args.Length > 1 ? args[1] : null;

            return ScrollDriver.Install(Self, files) ? RestartNeeded : 0;
        }

        if (command == "/driver-remove")
        {
            ScrollDriver.Remove();
            DeleteUninstallCopy();
            return 0;
        }

        if (command == "/repair")
        {
            ScrollDriver.Repair();
            return 0;
        }

        return null;
    }

    // The uninstall copy: gone with the restart (needs admin rights, so it is done here).
    static void DeleteUninstallCopy()
    {
        string dir = Path.GetDirectoryName(Self);
        bool isCopy = Path.GetFileName(dir).StartsWith("DeskArc-")
            && dir.StartsWith(
                Path.GetTempPath().TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        if (!isCopy) return;

        // 4: MOVEFILE_DELAY_UNTIL_REBOOT
        MoveFileEx(Self, null, 4);
        MoveFileEx(dir, null, 4);
    }

    // A running program can't delete its own folder. The copy goes in a new folder of its
    // own, removed at the next restart.
    static void UninstallFromCopy()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "DeskArc-" + Guid.NewGuid().ToString("N"));
        string copy = Path.Combine(dir, "DeskArc-Uninstall.exe");
        Directory.CreateDirectory(dir);
        File.Copy(Self, copy, true);

        Process.Start(copy, "/uninstall");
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
        catch (Exception error)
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
                "DeskArc was not installed: " + error.Message,
                "DeskArc",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return Failed;
        }
    }

    static void Show(string verb, string text, Func<Action<string>, string> work)
    {
        Form window = new Form();
        window.Text = App + " " + Version + " Setup";
        Theme.Apply(window);
        window.BackColor = Theme.Card;
        window.ClientSize = Theme.Px(480, 270);
        window.StartPosition = FormStartPosition.CenterScreen;
        window.FormBorderStyle = FormBorderStyle.FixedDialog;
        window.MaximizeBox = false;
        window.MinimizeBox = false;
        try
        {
            window.Icon = Icon.ExtractAssociatedIcon(Self);
        }
        catch (Exception) { }

        Label heading = new Label();
        heading.Text = App;
        heading.Font = Theme.Font(18);
        Theme.Place(heading, 22, 16, 436, 40);
        Label message = new Label();
        message.Text = text;
        message.Location = new Point(Theme.Px(24), Theme.Px(62));
        message.MaximumSize = Theme.Px(432, 0);
        message.AutoSize = true;
        Label step = new Label();
        Theme.Place(step, 24, 166, 432, 22);
        step.ForeColor = Theme.Quiet;
        ProgressBar progress = new ProgressBar();
        Theme.Place(progress, 24, 190, 432, 14);
        progress.Style = ProgressBarStyle.Marquee;
        progress.Visible = false;
        Button go = new Button();
        go.Text = verb;
        Theme.Place(go, 252, 222, 98, 32);
        Button no = new Button();
        no.Text = "Cancel";
        Theme.Place(no, 358, 222, 98, 32);
        no.Click += delegate { window.Close(); };
        CheckBox auto = new CheckBox();
        auto.Text = "Start with Windows";
        auto.AutoSize = true;
        auto.Visible = false;

        bool busy = false;
        window.FormClosing += delegate(object sender, FormClosingEventArgs args)
        {
            args.Cancel = busy;
        };

        window.FormClosed += delegate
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
            go.Enabled = false;
            no.Enabled = false;
            progress.Visible = true;
            Thread worker = new Thread(delegate()
            {
                string result;
                try
                {
                    result = work(delegate(string now)
                    {
                        window.Invoke((Action)delegate { step.Text = now; });
                    });
                }
                catch (Exception error)
                {
                    result = verb + " didn't finish: " + error.Message;
                }

                window.Invoke((Action)delegate
                {
                    busy = false;
                    progress.Visible = false;
                    go.Visible = false;
                    step.Text = "";
                    message.Text = result;
                    ShowLastPage(window, message, auto, no);
                });
            });

            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        };

        Control[] controls = { heading, message, step, progress, auto, go, no };
        window.Controls.AddRange(controls);
        window.AcceptButton = go;
        window.CancelButton = no;
        Application.Run(window);
    }

    // Fits the window to the result text, with "Start with Windows" after an install.
    static void ShowLastPage(Form window, Label message, CheckBox auto, Button no)
    {
        int y = message.Bottom + Theme.Px(18);
        auto.Visible = installed;
        auto.Checked = startWithWindows;
        auto.Location = new Point(Theme.Px(24), y + Theme.Px(6));
        no.Text = installed ? "Finish" : "Close";
        no.Top = y;
        no.Enabled = true;
        window.ClientSize = new Size(Theme.Px(480), y + Theme.Px(48));
        Rectangle area = Screen.FromControl(window).WorkingArea;
        window.Location = new Point(
            area.X + (area.Width - window.Width) / 2,
            area.Y + (area.Height - window.Height) / 2);
        no.Focus();
    }

    static string Install(Action<string> say) { return Install(say, true); }

    static string Install(Action<string> say, bool ask)
    {
        say("Closing the running version...");
        Stop();
        say("Copying files...");
        Directory.CreateDirectory(Dest);
        string exe = Exe;
        string setup = Path.Combine(Dest, "DeskArc-Setup.exe");
        Extract(App + ".exe", exe);
        Extract("Help.txt", Path.Combine(Dest, "Help.txt"));
        if (!string.Equals(Self, setup, StringComparison.OrdinalIgnoreCase))
            File.Copy(Self, setup, true);

        Register(exe, setup);
        try
        {
            MakeShortcut(exe);
        }
        catch (Exception) { }

        int code = SetUpDriver(setup, say, ask);
        installed = true;
        driverCode = code;

        return NextSteps(code);
    }

    // The entry in Windows' list of apps; replaces the old name's.
    static void Register(string exe, string setup)
    {
        using (RegistryKey run = Registry.CurrentUser.CreateSubKey(Run))
        using (RegistryKey before = Registry.CurrentUser.OpenSubKey(Apps + App))
        using (RegistryKey old = Registry.CurrentUser.OpenSubKey(Apps + Old))
        {
            // an update keeps the choice made before
            startWithWindows = (before == null && old == null)
                || run.GetValue(App) != null
                || run.GetValue(Old) != null;
            run.DeleteValue(Old, false);
        }

        using (RegistryKey entry = Registry.CurrentUser.CreateSubKey(Apps + App))
        {
            entry.SetValue("DisplayName", App);
            entry.SetValue("DisplayVersion", Version);
            entry.SetValue("Publisher", App);
            entry.SetValue("DisplayIcon", exe);
            entry.SetValue("InstallLocation", Dest);
            entry.SetValue("UninstallString", "\"" + setup + "\" /uninstall");
            entry.SetValue("NoModify", 1, RegistryValueKind.DWord);
            entry.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        Registry.CurrentUser.DeleteSubKeyTree(Apps + Old, false);
        DeleteFolder(Path.Combine(Local, "Programs\\" + Old));
        try
        {
            File.Delete(ShortcutOf(Old));
        }
        catch (Exception) { }
    }

    // Sets up the scroll driver with admin rights, unless it is there already. Returns the
    // driver part's exit code.
    static int SetUpDriver(string setup, Action<string> say, bool ask)
    {
        if (!ScrollDriver.Fits) return NoDriver;

        bool complete = ScrollDriver.Present && ApplePackage.Installed;
        string files = ask && !complete ? AskForDriver(say) : null;
        try
        {
            // an update doesn't ask again for a driver that was skipped before
            if (files == null && !ScrollDriver.Present) return ask ? Failed : 0;
            if (files == null && ScrollDriver.Current()) return 0;

            say("Setting up scrolling: please allow it in the Windows prompt...");

            return Elevated(setup, files == null ? "/driver" : "/driver \"" + files + "\"");
        }
        finally
        {
            if (files != null) DeleteFolder(files);
        }
    }

    // Gets Apple's files as the user chooses. Returns the new folder they are in, or null when
    // the user skips it.
    static string AskForDriver(Action<string> say)
    {
        while (true)
        {
            say("Waiting for the scroll driver...");
            DriverWindow choice = new DriverWindow(Path.GetDirectoryName(Self));
            choice.ShowDialog();
            if (choice.Result == DriverWindow.Choice.Skip) return null;

            // a copy, because with admin rights a network drive may be out of reach
            string folder = Path.Combine(
                Path.GetTempPath(),
                "DeskArc-driver-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                if (choice.Result == DriverWindow.Choice.File)
                {
                    ApplePackage.CopyFrom(choice.Path, folder);
                }
                else
                {
                    ApplePackage.Download(folder, delegate(int done)
                    {
                        say("Downloading from Apple: " + done + " of "
                            + ApplePackage.Megabytes + " MB");
                    });
                }

                return folder;
            }
            catch (Exception error)
            {
                DeleteFolder(folder);
                MessageBox.Show(
                    "Apple's driver couldn't be fetched: " + error.Message
                        + ".\n\nTry again, choose a copy of your own, or skip it.",
                    "DeskArc Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
    }

    // The last page: what is left to do.
    static string NextSteps(int driver)
    {
        List<string> steps = new List<string>();
        if (driver == RestartNeeded)
        {
            steps.Add("Restart the PC once, so that scrolling with the Magic Mouse works. "
                + "The mouse may not respond until then.");
        }
        else if (driver == NoDriver)
        {
            steps.Add("Swiping to scroll needs Apple's driver, which exists only for PCs "
                + "with an Intel or AMD processor. Hold the right mouse button and move the "
                + "mouse to scroll.");
        }
        else if (driver != 0)
        {
            steps.Add("Scrolling with the Magic Mouse was not set up. "
                + "Run this setup again to do it later. "
                + "Until then, hold the right mouse button and move the mouse to scroll.");
        }

        if (!ConnectedToMac())
        {
            steps.Add("On the Mac: install DeskArc, open it and leave its Settings window "
                + "open.");
            steps.Add("On the PC: click Finish and choose your Mac in the window that opens. "
                + "If both computers show the same code, click Allow on the Mac, then Yes "
                + "on the PC.");
        }

        steps.Add("Press F16 to move keyboard and mouse to the other computer, "
            + "then click the mouse once to wake it. Unplug their cables first.");
        string text = "DeskArc is installed. What's left to do:\n";
        for (int i = 0; i < steps.Count; i++) text += "\n" + (i + 1) + ".  " + steps[i] + "\n";

        return text + "\nYou find DeskArc at its icon near the clock: click it for "
            + "Settings, or use the right button for its menu. After moving the devices "
            + "to this PC, wait about 3 minutes before you restart it.";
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
        using (RegistryKey run = Registry.CurrentUser.CreateSubKey(Run))
        {
            if (on) run.SetValue(App, "\"" + Exe + "\"");
            else run.DeleteValue(App, false);
        }
    }

    static string Uninstall(Action<string> say)
    {
        say("Removing the scroll driver: please allow it in the Windows prompt...");
        if (Elevated(Self, "/driver-remove") != 0)
            return "Windows didn't give permission, so nothing was removed.";

        say("Removing DeskArc...");
        Stop();
        using (RegistryKey run = Registry.CurrentUser.CreateSubKey(Run))
            run.DeleteValue(App, false);

        Registry.CurrentUser.DeleteSubKeyTree(Apps + App, false);
        try
        {
            File.Delete(Shortcut);
        }
        catch (Exception) { }

        DeleteFolder(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            App));
        DeleteFolder(Dest);
        removed = true;

        return "DeskArc was removed. Restart the PC to finish.";
    }

    static void Stop()
    {
        foreach (string name in new string[] { App, Old })
        {
            foreach (Process process in Process.GetProcessesByName(name))
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch (Exception) { }
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool MoveFileEx(string from, string to, int flags);

    static int Elevated(string exe, string arg)
    {
        ProcessStartInfo start = new ProcessStartInfo(exe, arg);
        start.Verb = "runas";
        start.UseShellExecute = true;
        try
        {
            using (Process process = Process.Start(start))
            {
                process.WaitForExit();

                return process.ExitCode;
            }
        }
        catch (Exception)
        {
            return Failed;
        }
    }

    static string ShortcutOf(string name)
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            name + ".lnk");
    }

    static void MakeShortcut(string exe)
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        object link = shell.GetType().InvokeMember(
            "CreateShortcut",
            BindingFlags.InvokeMethod,
            null,
            shell,
            new object[] { Shortcut });
        link.GetType().InvokeMember(
            "TargetPath",
            BindingFlags.SetProperty,
            null,
            link,
            new object[] { exe });

        link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
    }

    static void DeleteFolder(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception) { }
    }

    static void Extract(string name, string path)
    {
        Assembly setup = Assembly.GetExecutingAssembly();
        using (Stream resource = setup.GetManifestResourceStream(name))
        using (FileStream file = File.Create(path))
            resource.CopyTo(file);
    }
}
