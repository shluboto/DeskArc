// MagicBridge - the PC's part of the diagnosis report. tools/hardware-check.py reads it by
// pattern: keep its lines as they are.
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
        static string Tail(string file, int count)
        {
            try
            {
                string path = Path.IsPathRooted(file) ? file : Path.Combine(Config.Dir, file);
                string[] lines = File.ReadAllLines(path);
                int start = Math.Max(0, lines.Length - count);

                return string.Join("\n", lines, start, Math.Min(count, lines.Length));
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
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
                    return key.GetValue("ProductName")
                        + " " + key.GetValue("DisplayVersion")
                        + " build " + key.GetValue("CurrentBuild")
                        + ", " + Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            }
            catch (Exception)
            {
                return Environment.OSVersion.ToString();
            }
        }

        static string ScrollDriver()
        {
            StringBuilder report = new StringBuilder("scroll driver: ");
            try
            {
                using (RegistryKey service = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Services\\applewirelessmouse"))
                    report.Append(service == null ? "NOT installed" : "installed");
                string driver = Path.Combine(
                    Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows",
                    "System32\\drivers\\applewirelessmouse.sys");
                report.Append(", file " + (File.Exists(driver) ? "present" : "MISSING"));
                string task = ScrollTask.Exists() ? "present" : "MISSING";
                report.Append(", repair task " + task);
                using (RegistryKey bluetooth = Registry.LocalMachine.OpenSubKey(
                    "SYSTEM\\CurrentControlSet\\Enum\\BTHENUM"))
                {
                    if (bluetooth != null) MouseFilters(bluetooth, report);
                }
            }
            catch (Exception error)
            {
                report.Append(" (" + error.Message + ")");
            }

            return report.ToString();
        }

        // One line per Magic Mouse entry: whether the scroll filter is set on it.
        static void MouseFilters(RegistryKey bluetooth, StringBuilder report)
        {
            foreach (string device in bluetooth.GetSubKeyNames())
            {
                int hid = device.IndexOf("00001124", StringComparison.OrdinalIgnoreCase);
                bool isMouse = hid >= 0
                    && Regex.IsMatch(
                        device,
                        "PID&(0323|0269|0310|030D)",
                        RegexOptions.IgnoreCase);
                if (!isMouse) continue;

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
                                bool set = filters != null
                                    && Array.IndexOf(filters, "applewirelessmouse") >= 0;
                                report.Append("\n  mouse " + instance + ": filter "
                                    + (set ? "set" : "MISSING"));
                            }
                        }
                        catch (Exception) { }
                    }
                }
            }
        }

        // withMac: also ask the Mac for its state (the Mac's own report already has that).
        public static string Text(Switcher switcher, bool withMac)
        {
            StringBuilder report = new StringBuilder();
            string mac = switcher.Mac;
            report.Append("===== MagicBridge PC " + Switcher.Version
                + ", " + DateTime.Now.ToString("s") + "\n");
            report.Append("Windows: " + Windows() + "\n");
            AppendSettings(report);
            report.Append("Mac: " + (mac == "" ? "(not connected)" : mac)
                + ", listening: " + switcher.Listening
                + ", busy: " + switcher.Busy + "\n");
            report.Append("Apple input devices on this PC: " + AppleDevices() + "\n");
            report.Append(ScrollDriver() + "\n");
            if (mac != "" && withMac)
            {
                string status = switcher.Run(mac, "status", 12).Replace("\n", " | ");
                report.Append("Mac status: " + status + "\n");
            }

            AppendDevices(report, switcher, mac);
            if (mac != "" && withMac)
                report.Append("--- Mac log\n" + switcher.Run(mac, "maclog", 12) + "\n");

            report.Append("--- PC switch.log\n" + Tail("switch.log", 40) + "\n");
            string driverLog = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "MagicBridge",
                "driver.log");
            report.Append("--- PC driver.log\n" + Tail(driverLog, 20) + "\n");
            report.Append("--- PC brightness.log\n" + Tail("brightness.log", 8) + "\n");

            return report.ToString();
        }

        // The settings file without the key.
        static void AppendSettings(StringBuilder report)
        {
            try
            {
                string[] settings = Array.FindAll(
                    File.ReadAllLines(Path.Combine(Config.Dir, "settings.ini")),
                    delegate(string line) { return !line.StartsWith("MacKey"); });
                report.Append("settings: " + string.Join(" ", settings) + "\n");
            }
            catch (Exception) { }
        }

        static string AppleDevices()
        {
            List<string> apple = new List<string>();
            foreach (RawDevice device in Native.AppleDevices())
            {
                string kind = device.Type == 0 ? " mouse"
                    : device.Type == 1 ? " keyboard"
                    : " other";
                apple.Add(Native.ShortId(device.Name) + kind);
            }

            return apple.Count == 0 ? "none" : string.Join(", ", apple.ToArray());
        }

        static void AppendDevices(StringBuilder report, Switcher switcher, string mac)
        {
            List<ulong> devices = mac != "" ? switcher.Devices(mac) : new List<ulong>();
            // the Mac is off or asleep: the devices it told this PC about
            if (devices.Count == 0) devices = switcher.Known;
            foreach (ulong device in devices)
            {
                report.Append("  " + Address.Join(new List<ulong> { device })
                    + " on PC: " + switcher.Radio.Describe(device) + "\n");
            }

            if (mac != "") AppendHeadphones(report, switcher, mac);
        }

        static void AppendHeadphones(StringBuilder report, Switcher switcher, string mac)
        {
            BluetoothAudio audio = new BluetoothAudio();
            string chosen = switcher.Run(mac, "headphones", 12);
            foreach (ulong address in Address.Find(chosen, true))
            {
                if (!audio.Paired(address))
                {
                    string known = BluetoothAudio.Known();
                    report.Append("  headphones Windows knows: " + known + "\n");
                }

                report.Append("  headphones " + Address.Join(new List<ulong> { address })
                    + " on PC: connected=" + audio.Connected(address)
                    + " paired=" + audio.Paired(address) + "\n");
            }
        }
    }
}
