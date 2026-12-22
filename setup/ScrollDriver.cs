// MagicBridge Setup - installs, repairs and removes Apple's Magic Mouse scroll driver
// (applewirelessmouse.sys). Needs admin rights.
// Apple's unmodified, Microsoft-signed driver comes from
// github.com/LesleyMurfin/magic-mouse-v3-windows-fix (MIT) at a fixed version and is checked
// against its SHA256. Boot settings, Fast Startup and Secure Boot are not touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using MagicBridge;

static class ScrollDriver
{
    const string Service = "applewirelessmouse";
    const string ServiceKey = "SYSTEM\\CurrentControlSet\\Services\\" + Service;
    const string Enum = "SYSTEM\\CurrentControlSet\\Enum\\";
    // one literal: tests/windows-install.ps1 reads it from here
    const string Url = "https://raw.githubusercontent.com/LesleyMurfin/magic-mouse-v3-windows-fix/ab7d56a5beabf6d413571df26fef4047697817c8/v1-binary-patch/apple-driver/applewirelessmouse.sys";
    const string Sha256 = "08F33D7E3ECE2C73950A9706F1C4C9057894EAEAF1C4FB355F261F3C2333378F";
    public const string FileName = "applewirelessmouse.sys";
    static readonly string Target = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers\\" + FileName);
    public static readonly string Programs = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "MagicBridge");
    public static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "MagicBridge");
    public static readonly string LogFile = Path.Combine(Data, "driver.log");

    // Raise this when the driver setup or the repair changes: only then does an update need
    // admin rights.
    const int Level = 5;
    const string LevelKey = "SOFTWARE\\MagicBridge";

    static void Log(string text)
    {
        try
        {
            if (SafeData())
            {
                File.AppendAllText(
                    LogFile,
                    DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
        }
        catch (Exception) { }
    }

    // This runs as SYSTEM, and standard users may create folders in ProgramData: a folder they
    // prepared (or a link to another place) is replaced by one only administrators can change.
    static bool SafeData()
    {
        DirectoryInfo folder = new DirectoryInfo(Data);
        if (folder.Exists)
        {
            bool link = (folder.Attributes & FileAttributes.ReparsePoint) != 0;
            if (!link && OwnedByAdmins(folder)) return true;

            if (link) folder.Delete(); // deleting a link leaves where it points alone
            else folder.Delete(true);
        }

        Directory.CreateDirectory(Data, AdminsOnly());
        folder = new DirectoryInfo(Data); // someone may have made it again in the meantime
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;

        return OwnedByAdmins(folder);
    }

    static bool OwnedByAdmins(DirectoryInfo folder)
    {
        DirectorySecurity security = folder.GetAccessControl();
        SecurityIdentifier owner =
            security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;

        return owner != null
            && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
                || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
    }

    // SYSTEM and administrators may change the folder, users only read it.
    static DirectorySecurity AdminsOnly()
    {
        DirectorySecurity security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(
            Rule(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl));
        security.AddAccessRule(
            Rule(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl));
        security.AddAccessRule(
            Rule(WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute));

        return security;
    }

    static FileSystemAccessRule Rule(WellKnownSidType who, FileSystemRights rights)
    {
        InheritanceFlags all =
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        return new FileSystemAccessRule(
            new SecurityIdentifier(who, null),
            rights,
            all,
            PropagationFlags.None,
            AccessControlType.Allow);
    }

    static string Hash(byte[] data)
    {
        using (SHA256 sha = new SHA256Managed())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
    }

    public static bool IsDriver(string file)
    {
        try
        {
            return new FileInfo(file).Length < 1 << 20
                && Hash(File.ReadAllBytes(file)) == Sha256;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool Present { get { return File.Exists(Target); } }

    static bool FileOk() { return IsDriver(Target); }

    // Apple's driver exists only for Intel and AMD processors. On another Windows it would
    // stop the mouse from working.
    public static bool Fits
    {
        get
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Environment"))
                    return "AMD64".Equals(key.GetValue("PROCESSOR_ARCHITECTURE"));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    // True when the driver and the repair task of this version are in place.
    public static bool Current()
    {
        try
        {
            using (RegistryKey service = Registry.LocalMachine.OpenSubKey(ServiceKey))
            {
                if (service == null) return false;
            }

            using (RegistryKey level = Registry.LocalMachine.OpenSubKey(LevelKey))
            {
                bool current = level != null && Level.Equals(level.GetValue("DriverLevel"));
                if (!current) return false;
            }

            return FileOk()
                && File.Exists(Path.Combine(Programs, "MagicBridge-Setup.exe"))
                && ScrollTask.Exists();
        }
        catch (Exception)
        {
            return false;
        }
    }

    // file = a copy of the driver, or null to download it. Returns true when Windows has to be
    // restarted once.
    public static bool Install(string setupExe, string file)
    {
        Log("install");
        if (!Fits)
        {
            throw new Exception(
                "Apple's driver only works on PCs with an Intel or AMD processor.");
        }

        bool first = false;
        if (File.Exists(Target) && !FileOk())
        {
            throw new Exception("A different Magic Mouse driver is already installed, "
                + "so nothing was changed.");
        }

        if (!File.Exists(Target))
        {
            PlaceDriverFile(file);
            first = true;
        }

        RegisterService();
        foreach (string id in Mice())
        {
            if (!Here(id))
            {
                if (RemoveFilter(id)) Log("filter removed, mouse not here: " + id);
            }
            else if (AddFilter(id))
            {
                Log("filter added: " + id);
            }
        }

        InstallRepairTask(setupExe);
        RemoveOld();
        Log(first ? "done, restart needed" : "done");

        return first;
    }

    // Copies the given file or downloads the driver, after checking its hash.
    static void PlaceDriverFile(string file)
    {
        byte[] driver;
        if (file != null)
        {
            driver = File.ReadAllBytes(file);
        }
        else
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (WebClient client = new WebClient()) driver = client.DownloadData(Url);
        }

        // checked in memory: nobody can exchange the file between the check and the copy
        if (Hash(driver) != Sha256)
        {
            throw new Exception(
                "This is not the expected driver file, so nothing was changed.");
        }

        RestorePoint();
        File.WriteAllBytes(Target, driver);
        Log(file != null ? "driver file copied" : "driver file downloaded");
    }

    static void RegisterService()
    {
        using (RegistryKey service = Registry.LocalMachine.CreateSubKey(ServiceKey))
        {
            service.SetValue("Type", 1, RegistryValueKind.DWord);
            service.SetValue("Start", 1, RegistryValueKind.DWord);
            service.SetValue("ErrorControl", 1, RegistryValueKind.DWord);
            service.SetValue(
                "ImagePath",
                "\\SystemRoot\\System32\\drivers\\applewirelessmouse.sys",
                RegistryValueKind.ExpandString);
            service.SetValue("DisplayName", "Apple Magic Mouse scrolling (MagicBridge)");
        }
    }

    // The task runs as SYSTEM, so its program is in an admin-only folder.
    static void InstallRepairTask(string setupExe)
    {
        Directory.CreateDirectory(Programs);
        string copy = Path.Combine(Programs, "MagicBridge-Setup.exe");
        File.Copy(setupExe, copy, true);
        ScrollTask.Create(copy, "/repair");
        using (RegistryKey level = Registry.LocalMachine.CreateSubKey(LevelKey))
            level.SetValue("DriverLevel", Level, RegistryValueKind.DWord);
    }

    // Started by the scheduled task after the mouse was paired again, which makes Windows
    // forget the filter, and by the app before pairing. A mouse that is paired while its entry
    // already holds the filter doesn't work, and Windows keeps the entry of a mouse that left:
    // so the filter goes on a mouse that is here, and comes off the entry of one that isn't.
    public static void Repair()
    {
        if (!FileOk())
        {
            Log("repair: driver missing");
            return;
        }

        // left by versions that wrote the filter ahead
        try
        {
            if (SafeData()) File.Delete(Path.Combine(Data, "mice.txt"));
        }
        catch (Exception) { }

        foreach (string id in Mice())
        {
            if (!Here(id))
            {
                if (RemoveFilter(id)) Log("repair: filter removed, mouse not here: " + id);
            }
            else if (AddFilter(id))
            {
                Log("repair: filter added: " + id);
                RestartMouse(id);
            }
        }
    }

    static void RestartMouse(string id)
    {
        try
        {
            Restart(id);
            Log("repair: mouse restarted");
        }
        catch (Exception error)
        {
            Log("repair: restart failed: " + error.Message);
        }
    }

    public static void Remove()
    {
        ScrollTask.Delete(ScrollTask.Name);
        RemoveAllFilters();
        Registry.LocalMachine.DeleteSubKeyTree(ServiceKey, false);
        Registry.LocalMachine.DeleteSubKeyTree(LevelKey, false);
        try
        {
            File.Delete(Target);
        }
        catch (Exception)
        {
            Log("the driver file is in use; it does nothing any more");
        }

        RemoveOld();
        foreach (string folder in new string[] { Programs, Data }) DeleteFolder(folder);
    }

    // Takes the filter off every Bluetooth device entry.
    static void RemoveAllFilters()
    {
        using (RegistryKey bluetooth = Registry.LocalMachine.OpenSubKey(Enum + "BTHENUM"))
        {
            if (bluetooth == null) return;

            foreach (string device in bluetooth.GetSubKeyNames())
            {
                using (RegistryKey deviceKey = bluetooth.OpenSubKey(device))
                {
                    foreach (string instance in deviceKey.GetSubKeyNames())
                    {
                        try
                        {
                            RemoveFilter("BTHENUM\\" + device + "\\" + instance);
                        }
                        catch (Exception error)
                        {
                            Log("remove: " + error.Message);
                        }
                    }
                }
            }
        }
    }

    // What the former version of this app, KeyBridge, set up.
    static void RemoveOld()
    {
        ScrollTask.Delete("KeyBridge mouse repair");
        DeleteFolder(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "KeyBridge"));
        DeleteFolder(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "KeyBridge"));
    }

    static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception) { }
    }

    static List<string> Mice()
    {
        List<string> mice = new List<string>();
        using (RegistryKey bluetooth = Registry.LocalMachine.OpenSubKey(Enum + "BTHENUM"))
        {
            if (bluetooth == null) return mice;

            foreach (string device in bluetooth.GetSubKeyNames())
            {
                if (!IsMagicMouse(device)) continue;

                using (RegistryKey deviceKey = bluetooth.OpenSubKey(device))
                {
                    foreach (string instance in deviceKey.GetSubKeyNames())
                        mice.Add("BTHENUM\\" + device + "\\" + instance);
                }
            }
        }

        return mice;
    }

    static bool IsMagicMouse(string device)
    {
        return device.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0
            && Regex.IsMatch(
                device,
                "VID&(0001004C|000205AC|05AC|004C).*PID&(0323|0269|0310|030D)",
                RegexOptions.IgnoreCase);
    }

    static bool AddFilter(string id)
    {
        using (RegistryKey entry = Registry.LocalMachine.OpenSubKey(Enum + id, true))
        {
            List<string> filters = new List<string>(
                entry.GetValue("LowerFilters") as string[] ?? new string[0]);
            filters.RemoveAll(delegate(string filter) { return filter == ""; });
            if (filters.Contains(Service)) return false;

            filters.Insert(0, Service);
            entry.SetValue("LowerFilters", filters.ToArray(), RegistryValueKind.MultiString);

            return true;
        }
    }

    // A mouse Windows has set up and that is connected now; an entry Windows keeps for a mouse
    // that left isn't.
    static bool Here(string id)
    {
        uint node;

        return CM_Locate_DevNodeW(out node, id, 0) == 0;
    }

    static bool RemoveFilter(string id)
    {
        string[] old;
        using (RegistryKey entry = Registry.LocalMachine.OpenSubKey(Enum + id))
            old = entry.GetValue("LowerFilters") as string[];

        if (old == null || Array.IndexOf(old, Service) < 0) return false;

        List<string> filters = new List<string>(old);
        filters.RemoveAll(delegate(string filter)
        {
            return filter == "" || filter == Service;
        });


        using (RegistryKey entry = Registry.LocalMachine.OpenSubKey(Enum + id, true))
        {
            if (filters.Count > 0)
            {
                entry.SetValue(
                    "LowerFilters",
                    filters.ToArray(),
                    RegistryValueKind.MultiString);
            }
            else
            {
                entry.DeleteValue("LowerFilters");
            }
        }

        return true;
    }

    static void RestorePoint()
    {
        try
        {
            using (System.Management.ManagementClass restore =
                new System.Management.ManagementClass(
                    "\\\\.\\root\\default",
                    "SystemRestore",
                    null))
            {
                restore.InvokeMethod(
                    "CreateRestorePoint",
                    new object[] { "Before MagicBridge mouse driver", 12, 100 });
            }
        }
        catch (Exception error)
        {
            Log("no restore point: " + error.Message);
        }
    }

    // ---- restart one device, so that Windows loads the filter now ----
    [StructLayout(LayoutKind.Sequential)]
    struct DEVINFO
    {
        public int cbSize;
        public Guid guid;
        public int inst;
        public IntPtr reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPCHANGE
    {
        public int cbSize;
        public int function;
        public int stateChange;
        public int scope;
        public int hwProfile;
    }

    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr guid, IntPtr window);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr window, int flags, ref DEVINFO info);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetClassInstallParamsW(IntPtr set, ref DEVINFO info, ref PROPCHANGE change, int size);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiCallClassInstaller(int function, IntPtr set, ref DEVINFO info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, int flags); // flags 0: present only

    static void Restart(string id)
    {
        IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        if (set == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();

        try
        {
            DEVINFO info = new DEVINFO();
            info.cbSize = Marshal.SizeOf(typeof(DEVINFO));
            // DIF_PROPERTYCHANGE, DICS_PROPCHANGE, this hardware profile
            PROPCHANGE change = new PROPCHANGE();
            change.cbSize = 8;
            change.function = 0x12;
            change.stateChange = 3;
            change.scope = 2;
            bool restarted = SetupDiOpenDeviceInfoW(set, id, IntPtr.Zero, 0, ref info)
                && SetupDiSetClassInstallParamsW(
                    set,
                    ref info,
                    ref change,
                    Marshal.SizeOf(typeof(PROPCHANGE)))
                && SetupDiCallClassInstaller(0x12, set, ref info);
            if (!restarted) throw new System.ComponentModel.Win32Exception();
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }
}
