// MagicBridge - the settings file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace MagicBridge
{
    public static class Config
    {
        public static string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MagicBridge");
        // the Mac's address
        public static string Mac = "";
        // the secret shared with the Mac, encrypted for this Windows user on disk
        public static byte[] MacKey = new byte[0];
        // the Mac's devices as last heard, see Switcher.Known
        public static string Devices = "";

        // Takes over the settings of KeyBridge, the name this app had before. The Mac has to
        // be connected again.
        public static void TakeOver(string old, string dir)
        {
            if (!Directory.Exists(old) || Directory.Exists(dir)) return;
            Directory.CreateDirectory(dir);
            string[] files = { "settings.ini", "switch.log", "brightness.log" };
            foreach (string n in files)
            {
                if (File.Exists(Path.Combine(old, n)))
                    File.Copy(Path.Combine(old, n), Path.Combine(dir, n));
            }
            Directory.Delete(old, true);
        }

        // Only what the Settings window and the tray icon still offer is read back; everything
        // else behaves like a Mac, so an old choice nobody can see anymore doesn't stay in
        // effect.
        static readonly string[] Shown = { "Enabled", "ReverseScroll", "SwitchKey" };

        public static Settings Load()
        {
            Settings s = new Settings();
            Directory.CreateDirectory(Dir);
            string f = Path.Combine(Dir, "settings.ini");
            if (!File.Exists(f)) return s;
            foreach (string line in File.ReadAllLines(f))
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (k == "Devices")
                {
                    Devices = v;
                    continue;
                }
                if (k == "Mac")
                {
                    if (v.IndexOf('@') < 0) Mac = v;
                    continue;
                }
                if (k == "MacKey")
                {
                    try
                    {
                        MacKey = ProtectedData.Unprotect(
                            Convert.FromBase64String(v),
                            null,
                            DataProtectionScope.CurrentUser);
                    }
                    catch (Exception) { }
                    continue;
                }
                FieldInfo p = typeof(Settings).GetField(k);
                if (p == null || Array.IndexOf(Shown, k) < 0) continue;
                try
                {
                    p.SetValue(s, p.FieldType.IsEnum
                        ? Enum.Parse(p.FieldType, v)
                        : Convert.ChangeType(v, p.FieldType));
                }
                catch (Exception) { }
            }
            return s;
        }

        public static void Save(Settings s)
        {
            List<string> l = new List<string>();
            foreach (FieldInfo p in typeof(Settings).GetFields())
                l.Add(p.Name + "=" + p.GetValue(s));
            l.Add("Mac=" + Mac);
            if (Devices != "") l.Add("Devices=" + Devices);
            if (MacKey.Length > 0)
            {
                byte[] sealedKey = ProtectedData.Protect(
                    MacKey, null, DataProtectionScope.CurrentUser);
                l.Add("MacKey=" + Convert.ToBase64String(sealedKey));
            }
            File.WriteAllLines(Path.Combine(Dir, "settings.ini"), l.ToArray());
        }
    }
}
