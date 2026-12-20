// KeyBridge Setup: installs KeyBridge for the current user, plus the Magic Mouse scroll driver (needs admin once).
//   KeyBridge-Setup.exe           shows the install window
//   KeyBridge-Setup.exe /update   installs without asking (used by the tray menu's update item)
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("KeyBridge Setup")]
[assembly: AssemblyProduct("KeyBridge")]
[assembly: AssemblyVersion("1.0.2.0")]

static class Setup
{
    const string Version = "1.0.2";
    static readonly string Dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyBridge");
    static readonly string[] Files = { "KeyBridge.exe", "driver.ps1", "prep.ps1", "connect-mac.cmd", "Uninstall.cmd", "README.txt" };

    [STAThread]
    static void Main(string[] args)
    {
        bool quiet = args.Length > 0 && args[0] == "/update";
        Application.EnableVisualStyles();
        if (quiet) { Install(null); return; }

        Form f = new Form();
        f.Text = "KeyBridge " + Version + " Setup"; f.ClientSize = new Size(460, 220); f.StartPosition = FormStartPosition.CenterScreen;
        f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false;
        Label t = new Label(); t.SetBounds(20, 18, 420, 120); t.Font = new Font("Segoe UI", 10);
        t.Text = "KeyBridge makes your Apple keyboard and Magic Mouse work on Windows, and moves them between this PC and your Mac with F16.\n\n" +
                 "It is installed for your user and starts with Windows (KB icon near the clock). Windows asks once for admin rights for the mouse scroll driver.";
        Button go = new Button(); go.Text = "Install"; go.SetBounds(250, 170, 90, 32);
        Button no = new Button(); no.Text = "Cancel"; no.SetBounds(350, 170, 90, 32); no.Click += delegate { f.Close(); };
        Label s = new Label(); s.SetBounds(20, 140, 420, 24); s.ForeColor = Color.DimGray;
        go.Click += delegate
        {
            go.Enabled = no.Enabled = false; f.Cursor = Cursors.WaitCursor;
            string r = Install(delegate(string m) { s.Text = m; s.Refresh(); });
            f.Cursor = Cursors.Default;
            MessageBox.Show(f, r, "KeyBridge");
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
            say("Closing KeyBridge...");
            foreach (Process p in Process.GetProcessesByName("KeyBridge")) try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
            Directory.CreateDirectory(Dest);
            say("Copying files...");
            foreach (string n in Files) Extract(n, Path.Combine(Dest, n));
            Hidden("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dest, "prep.ps1") + "\" -Folder \"" + Dest + "\"", 20000);

            string exe = Path.Combine(Dest, "KeyBridge.exe");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                k.SetValue("KeyBridge", "\"" + exe + "\"");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\KeyBridge"))
            {
                k.SetValue("DisplayName", "KeyBridge"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "KeyBridge");
                k.SetValue("DisplayIcon", exe); k.SetValue("InstallLocation", Dest);
                k.SetValue("UninstallString", "\"" + Path.Combine(Dest, "Uninstall.cmd") + "\"");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            say("Starting KeyBridge...");
            ProcessStartInfo run = new ProcessStartInfo(exe); run.UseShellExecute = true; run.WorkingDirectory = Dest;
            Process.Start(run);

            // Scroll driver: only when it isn't installed yet, or its script changed.
            string done = "KeyBridge " + Version + " is installed and running: look for the KB icon near the clock.";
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

    static bool DriverCurrent()
    {
        using (RegistryKey s = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
            if (s == null) return false;
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KeyBridge\\driver.ps1");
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
