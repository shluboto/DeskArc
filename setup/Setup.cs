// MagicBridge Setup: installs MagicBridge for the current user, plus the Magic Mouse scroll driver (needs admin once).
//   MagicBridge-Setup.exe           shows the install window
//   MagicBridge-Setup.exe /update   installs without asking (used by the tray menu's update item)
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MagicBridge Setup")]
[assembly: AssemblyProduct("MagicBridge")]
[assembly: AssemblyVersion("1.1.0.0")]

static class Setup
{
    const string Version = "1.1.0";
    static readonly string Dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MagicBridge");
    const string Old = "KeyBridge"; // the name this app had before
    static readonly string[] Files = { "MagicBridge.exe", "driver.ps1", "prep.ps1", "connect-mac.cmd", "Uninstall.cmd", "README.txt" };

    [STAThread]
    static void Main(string[] args)
    {
        bool quiet = args.Length > 0 && args[0] == "/update";
        Application.EnableVisualStyles();
        if (quiet) { Install(null); return; }

        Form f = new Form();
        f.Text = "MagicBridge " + Version + " Setup"; f.ClientSize = new Size(460, 220); f.StartPosition = FormStartPosition.CenterScreen;
        f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false;
        Label t = new Label(); t.SetBounds(20, 18, 420, 120); t.Font = new Font("Segoe UI", 10);
        t.Text = "MagicBridge makes your Apple keyboard and Magic Mouse work on Windows, and moves them between this PC and your Mac with F16.\n\n" +
                 "It is installed for your user and starts with Windows (MB icon near the clock). Windows asks once for admin rights for the mouse scroll driver.";
        Button go = new Button(); go.Text = "Install"; go.SetBounds(250, 170, 90, 32);
        Button no = new Button(); no.Text = "Cancel"; no.SetBounds(350, 170, 90, 32); no.Click += delegate { f.Close(); };
        Label s = new Label(); s.SetBounds(20, 140, 420, 24); s.ForeColor = Color.DimGray;
        go.Click += delegate
        {
            go.Enabled = no.Enabled = false; f.Cursor = Cursors.WaitCursor;
            string r = Install(delegate(string m) { s.Text = m; s.Refresh(); });
            f.Cursor = Cursors.Default;
            MessageBox.Show(f, r, "MagicBridge");
            f.Close();
        };
        f.Controls.AddRange(new Control[] { t, s, go, no }); f.AcceptButton = go; f.CancelButton = no;
        Application.Run(f);
    }

    static string Install(Action<string> say)
    {
        if (say == null) say = delegate { };
        try
        {
            say("Closing MagicBridge...");
            foreach (string n in new string[] { "MagicBridge", Old })
                foreach (Process p in Process.GetProcessesByName(n)) try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
            Directory.CreateDirectory(Dest);
            say("Copying files...");
            foreach (string n in Files) Extract(n, Path.Combine(Dest, n));
            Hidden("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dest, "prep.ps1") + "\" -Folder \"" + Dest + "\"", 20000);

            string exe = Path.Combine(Dest, "MagicBridge.exe");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                k.SetValue("MagicBridge", "\"" + exe + "\"");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\MagicBridge"))
            {
                k.SetValue("DisplayName", "MagicBridge"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "MagicBridge");
                k.SetValue("DisplayIcon", exe); k.SetValue("InstallLocation", Dest);
                k.SetValue("UninstallString", "\"" + Path.Combine(Dest, "Uninstall.cmd") + "\"");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            RemoveOld();
            say("Starting MagicBridge...");
            ProcessStartInfo run = new ProcessStartInfo(exe); run.UseShellExecute = true; run.WorkingDirectory = Dest;
            Process.Start(run);

            // Scroll driver: only when it isn't installed yet, or its script changed.
            string done = "MagicBridge " + Version + " is installed and running: look for the MB icon near the clock.";
            if (DriverCurrent()) return done;
            say("Magic Mouse scroll driver: Windows asks for admin rights...");
            ProcessStartInfo d = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dest, "driver.ps1") + "\" install");
            d.Verb = "runas"; d.UseShellExecute = true;
            try { using (Process p = Process.Start(d)) p.WaitForExit(); }
            catch (Exception) { return done + "\n\nThe scroll driver was not set up (admin rights declined). Run Setup again to retry."; }
            return done;
        }
        catch (Exception e) { return "Setup failed: " + e.Message; }
    }

    // The settings in AppData stay: MagicBridge takes them over when it starts. driver.ps1 replaces the old repair task.
    static void RemoveOld()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) k.DeleteValue(Old, false);
            Registry.CurrentUser.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + Old, false);
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Old);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception) { }
    }

    static bool DriverCurrent()
    {
        using (RegistryKey s = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
            if (s == null) return false;
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MagicBridge\\driver.ps1");
        try { return File.ReadAllText(installed) == File.ReadAllText(Path.Combine(Dest, "driver.ps1")); } catch (Exception) { return false; }
    }

    static void Extract(string name, string path)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (FileStream f = File.Create(path)) s.CopyTo(f);
    }

    static void Hidden(string exe, string args, int ms)
    {
        try
        {
            ProcessStartInfo i = new ProcessStartInfo(exe, args); i.UseShellExecute = false; i.CreateNoWindow = true;
            using (Process p = Process.Start(i)) p.WaitForExit(ms);
        }
        catch (Exception) { }
    }
}
