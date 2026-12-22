// MagicBridge - the PC's part of the diagnosis report.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MagicBridge
{
    static class Report
    {
        static string Tail(string file, int n)
        {
            try
            {
                string[] l = File.ReadAllLines(
                    Path.IsPathRooted(file) ? file : Path.Combine(Config.Dir, file));
                return string.Join("\n", l, Math.Max(0, l.Length - n), Math.Min(n, l.Length));
            }
            catch (Exception)
            {
                return "(none)";
            }
        }

        static string Windows()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(
                    "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
                    return k.GetValue("ProductName")
                        + " " + k.GetValue("DisplayVersion")
                        + " build " + k.GetValue("CurrentBuild")
                        + ", " + Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            }
            catch (Exception)
            {
                return Environment.OSVersion.ToString();
            }
        }

        static string ScrollDriver()
        {
            StringBuilder r = new StringBuilder("scroll driver: ");
            try
            {
                using (RegistryKey s = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                    r.Append(s == null ? "NOT installed" : "installed");
                string sys = Path.Combine(
                    Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows",
                    "System32\\drivers\\applewirelessmouse.sys");
                r.Append(", file " + (File.Exists(sys) ? "present" : "MISSING"));
                r.Append(", repair task " + (ScrollTask.Exists() ? "present" : "MISSING"));
                using (RegistryKey bt = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                {
                    if (bt != null)
                    {
                        foreach (string dev in bt.GetSubKeyNames())
                        {
                            if (dev.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) < 0
                                || !Regex.IsMatch(
                                    dev, "PID&(0323|0269|0310|030D)", RegexOptions.IgnoreCase))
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
                                            bool set = f != null
                                                && Array.IndexOf(f, "applewirelessmouse") >= 0;
                                            r.Append("\n  mouse " + inst + ": filter "
                                                + (set ? "set" : "MISSING"));
                                        }
                                    }
                                    catch (Exception) { }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                r.Append(" (" + e.Message + ")");
            }
            return r.ToString();
        }

        // withMac: also ask the Mac for its state (the Mac's own report already has that).
        public static string Text(Switcher w, bool withMac)
        {
            StringBuilder r = new StringBuilder();
            string m = w.Mac;
            r.Append("===== MagicBridge PC " + Switcher.Version
                + ", " + DateTime.Now.ToString("s") + "\n");
            r.Append("Windows: " + Windows() + "\n");
            try
            {
                string[] settings = Array.FindAll(
                    File.ReadAllLines(Path.Combine(Config.Dir, "settings.ini")),
                    delegate(string x) { return !x.StartsWith("MacKey"); });
                r.Append("settings: " + string.Join(" ", settings) + "\n");
            }
            catch (Exception) { }
            r.Append("Mac: " + (m == "" ? "(not connected)" : m)
                + ", listening: " + w.Listening
                + ", busy: " + w.Busy + "\n");
            List<string> apple = new List<string>();
            foreach (RawDevice d in Native.AppleDevices())
                apple.Add(Native.ShortId(d.Name)
                    + (d.Type == 0 ? " mouse" : d.Type == 1 ? " keyboard" : " other"));
            r.Append("Apple input devices on this PC: "
                + (apple.Count == 0 ? "none" : string.Join(", ", apple.ToArray())) + "\n");
            r.Append(ScrollDriver() + "\n");
            if (m != "" && withMac)
                r.Append("Mac status: " + w.Run(m, "status", 12).Replace("\n", " | ") + "\n");
            List<ulong> devices = m != "" ? w.Devices(m) : new List<ulong>();
            // the Mac is off or asleep: the devices it told this PC about
            if (devices.Count == 0) devices = w.Known;
            foreach (ulong a in devices)
                r.Append("  " + Address.Join(new List<ulong> { a })
                    + " on PC: " + w.Radio.Describe(a) + "\n");
            if (m != "" && withMac) r.Append("--- Mac log\n" + w.Run(m, "maclog", 12) + "\n");
            r.Append("--- PC switch.log\n" + Tail("switch.log", 40) + "\n");
            string driverLog = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "MagicBridge",
                "driver.log");
            r.Append("--- PC driver.log\n" + Tail(driverLog, 20) + "\n");
            r.Append("--- PC brightness.log\n" + Tail("brightness.log", 8) + "\n");
            return r.ToString();
        }
    }
}
