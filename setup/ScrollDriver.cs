// MagicBridge Setup - installs, repairs and removes Apple's Magic Mouse scroll driver (applewirelessmouse.sys). Needs admin rights.
// Apple's unmodified, Microsoft-signed driver comes from github.com/LesleyMurfin/magic-mouse-v3-windows-fix (MIT) at a fixed
// version and is checked against its SHA256. Boot settings, Fast Startup and Secure Boot are not touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using MagicBridge;

static class ScrollDriver
{
    const string Service = "applewirelessmouse", ServiceKey = "SYSTEM\\CurrentControlSet\\Services\\" + Service, Enum = "SYSTEM\\CurrentControlSet\\Enum\\";
    const string Url = "https://raw.githubusercontent.com/LesleyMurfin/magic-mouse-v3-windows-fix/ab7d56a5beabf6d413571df26fef4047697817c8/v1-binary-patch/apple-driver/applewirelessmouse.sys";
    const string Sha256 = "08F33D7E3ECE2C73950A9706F1C4C9057894EAEAF1C4FB355F261F3C2333378F";
    public const string FileName = "applewirelessmouse.sys";
    static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers\\" + FileName);
    public static readonly string Programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MagicBridge");
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MagicBridge");
    public static readonly string LogFile = Path.Combine(Data, "driver.log");

    // Raise this when the driver setup or the repair changes: only then does an update need admin rights.
    const int Level = 2;
    const string LevelKey = "SOFTWARE\\MagicBridge";

    static void Log(string s)
    {
        try { Directory.CreateDirectory(Data); File.AppendAllText(LogFile, DateTime.Now.ToString("s") + " " + s + Environment.NewLine); } catch (Exception) { }
    }

    static string Hash(byte[] b) { using (SHA256 h = new SHA256Managed()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", ""); }
    public static bool IsDriver(string file) { try { return new FileInfo(file).Length < 1 << 20 && Hash(File.ReadAllBytes(file)) == Sha256; } catch (Exception) { return false; } }
    public static bool Present { get { return File.Exists(Target); } }
    static bool FileOk() { return IsDriver(Target); }

    // Apple's driver exists only for Intel and AMD processors. On another Windows it would stop the mouse from working.
    public static bool Fits
    {
        get
        {
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Environment")) return "AMD64".Equals(k.GetValue("PROCESSOR_ARCHITECTURE")); }
            catch (Exception) { return false; }
        }
    }

    // True when the driver and the repair task of this version are in place.
    public static bool Current()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(ServiceKey)) if (k == null) return false;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(LevelKey)) if (k == null || !Level.Equals(k.GetValue("DriverLevel"))) return false;
            return FileOk() && File.Exists(Path.Combine(Programs, "MagicBridge-Setup.exe")) && ScrollTask.Exists();
        }
        catch (Exception) { return false; }
    }

    // file = a copy of the driver, or null to download it. Returns true when Windows has to be restarted once.
    public static bool Install(string setupExe, string file)
    {
        Log("install");
        if (!Fits) throw new Exception("Apple's driver only works on PCs with an Intel or AMD processor.");
        bool first = false;
        if (File.Exists(Target) && !FileOk()) throw new Exception("A different Magic Mouse driver is already installed, so nothing was changed.");
        if (!File.Exists(Target))
        {
            byte[] driver;
            if (file != null) driver = File.ReadAllBytes(file);
            else
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (WebClient w = new WebClient()) driver = w.DownloadData(Url);
            }
            // checked in memory: nobody can exchange the file between the check and the copy
            if (Hash(driver) != Sha256) throw new Exception("This is not the expected driver file, so nothing was changed.");
            RestorePoint();
            File.WriteAllBytes(Target, driver);
            Log(file != null ? "driver file copied" : "driver file downloaded");
            first = true;
        }
        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(ServiceKey))
        {
            k.SetValue("Type", 1, RegistryValueKind.DWord); k.SetValue("Start", 1, RegistryValueKind.DWord); k.SetValue("ErrorControl", 1, RegistryValueKind.DWord);
            k.SetValue("ImagePath", "\\SystemRoot\\System32\\drivers\\applewirelessmouse.sys", RegistryValueKind.ExpandString);
            k.SetValue("DisplayName", "Apple Magic Mouse scrolling (MagicBridge)");
        }
        foreach (string id in Mice()) if (AddFilter(id)) Log("filter added: " + id);
        Directory.CreateDirectory(Programs);
        string copy = Path.Combine(Programs, "MagicBridge-Setup.exe"); // the task runs as SYSTEM, so its program is in an admin-only folder
        File.Copy(setupExe, copy, true);
        ScrollTask.Create(copy, "/repair");
        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(LevelKey)) k.SetValue("DriverLevel", Level, RegistryValueKind.DWord);
        RemoveOld();
        Log(first ? "done, restart needed" : "done");
        return first;
    }

    // Started by the scheduled task after the mouse was paired again, which makes Windows forget the filter.
    // Windows deletes a mouse's settings when it is paired again, with the scroll filter. So the filter is also written ahead, for
    // every Apple mouse seen here before: when the mouse comes back, Windows should find it and need no restart.
    public static void Repair()
    {
        if (!FileOk()) { Log("repair: driver missing"); return; }
        string known = Path.Combine(Data, "mice.txt");
        List<string> mice = Mice(), seen = File.Exists(known) ? new List<string>(File.ReadAllLines(known)) : new List<string>();
        foreach (string id in mice) if (!seen.Contains(id)) seen.Add(id);
        Directory.CreateDirectory(Data); File.WriteAllLines(known, seen.ToArray());
        foreach (string id in seen)
            if (!mice.Contains(id))
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Enum + id)) k.SetValue("LowerFilters", new string[] { Service }, RegistryValueKind.MultiString);
                    Log("repair: filter prepared: " + id);
                }
                catch (Exception e) { Log("repair: couldn't prepare " + id + ": " + e.Message); }
        foreach (string id in mice)
            if (AddFilter(id)) { Log("repair: filter added: " + id); try { Restart(id); Log("repair: mouse restarted"); } catch (Exception e) { Log("repair: restart failed: " + e.Message); } }
    }

    public static void Remove()
    {
        ScrollTask.Delete(ScrollTask.Name);
        using (RegistryKey bt = Registry.LocalMachine.OpenSubKey(Enum + "BTHENUM"))
            if (bt != null)
                foreach (string dev in bt.GetSubKeyNames())
                    using (RegistryKey d = bt.OpenSubKey(dev))
                        foreach (string inst in d.GetSubKeyNames())
                            try { RemoveFilter("BTHENUM\\" + dev + "\\" + inst); } catch (Exception e) { Log("remove: " + e.Message); }
        Registry.LocalMachine.DeleteSubKeyTree(ServiceKey, false); Registry.LocalMachine.DeleteSubKeyTree(LevelKey, false);
        try { File.Delete(Target); } catch (Exception) { Log("the driver file is in use; it does nothing any more"); }
        RemoveOld();
        foreach (string d in new string[] { Programs, Data }) DeleteFolder(d);
    }

    // What the former version of this app, KeyBridge, set up.
    static void RemoveOld()
    {
        ScrollTask.Delete("KeyBridge mouse repair");
        DeleteFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KeyBridge"));
        DeleteFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KeyBridge"));
    }
    static void DeleteFolder(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception) { } }

    static List<string> Mice()
    {
        List<string> l = new List<string>();
        using (RegistryKey bt = Registry.LocalMachine.OpenSubKey(Enum + "BTHENUM"))
            if (bt != null)
                foreach (string dev in bt.GetSubKeyNames())
                    if (dev.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        Regex.IsMatch(dev, "VID&(0001004C|000205AC|05AC|004C).*PID&(0323|0269|0310|030D)", RegexOptions.IgnoreCase))
                        using (RegistryKey d = bt.OpenSubKey(dev)) foreach (string inst in d.GetSubKeyNames()) l.Add("BTHENUM\\" + dev + "\\" + inst);
        return l;
    }

    static bool AddFilter(string id)
    {
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Enum + id, true))
        {
            List<string> f = new List<string>(k.GetValue("LowerFilters") as string[] ?? new string[0]);
            f.RemoveAll(delegate(string x) { return x == ""; });
            if (f.Contains(Service)) return false;
            f.Insert(0, Service); k.SetValue("LowerFilters", f.ToArray(), RegistryValueKind.MultiString); return true;
        }
    }

    static void RemoveFilter(string id)
    {
        string[] v; using (RegistryKey r = Registry.LocalMachine.OpenSubKey(Enum + id)) v = r.GetValue("LowerFilters") as string[];
        if (v == null || Array.IndexOf(v, Service) < 0) return;
        List<string> f = new List<string>(v); f.RemoveAll(delegate(string x) { return x == "" || x == Service; });
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Enum + id, true))
            if (f.Count > 0) k.SetValue("LowerFilters", f.ToArray(), RegistryValueKind.MultiString); else k.DeleteValue("LowerFilters");
    }

    static void RestorePoint()
    {
        try
        {
            using (System.Management.ManagementClass c = new System.Management.ManagementClass("\\\\.\\root\\default", "SystemRestore", null))
                c.InvokeMethod("CreateRestorePoint", new object[] { "Before MagicBridge mouse driver", 12, 100 });
        }
        catch (Exception e) { Log("no restore point: " + e.Message); }
    }

    // ---- restart one device, so that Windows loads the filter now ----
    [StructLayout(LayoutKind.Sequential)] struct DEVINFO { public int cbSize; public Guid guid; public int inst; public IntPtr reserved; }
    [StructLayout(LayoutKind.Sequential)] struct PROPCHANGE { public int cbSize, function, stateChange, scope, hwProfile; }
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr guid, IntPtr wnd);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr wnd, int flags, ref DEVINFO d);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetClassInstallParamsW(IntPtr set, ref DEVINFO d, ref PROPCHANGE p, int size);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiCallClassInstaller(int function, IntPtr set, ref DEVINFO d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    static void Restart(string id)
    {
        IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        if (set == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
        try
        {
            DEVINFO d = new DEVINFO(); d.cbSize = Marshal.SizeOf(typeof(DEVINFO));
            PROPCHANGE p = new PROPCHANGE(); p.cbSize = 8; p.function = 0x12; p.stateChange = 3; p.scope = 2; // DIF_PROPERTYCHANGE, DICS_PROPCHANGE, this hardware profile
            if (!SetupDiOpenDeviceInfoW(set, id, IntPtr.Zero, 0, ref d) ||
                !SetupDiSetClassInstallParamsW(set, ref d, ref p, Marshal.SizeOf(typeof(PROPCHANGE))) ||
                !SetupDiCallClassInstaller(0x12, set, ref d)) throw new System.ComponentModel.Win32Exception();
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
