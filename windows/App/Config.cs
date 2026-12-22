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
            foreach (string name in files)
            {
                if (File.Exists(Path.Combine(old, name)))
                    File.Copy(Path.Combine(old, name), Path.Combine(dir, name));
            }

            Directory.Delete(old, true);
        }

        // Only what the Settings window and the tray icon still offer is read back; everything
        // else behaves like a Mac, so an old choice nobody can see anymore doesn't stay in
        // effect.
        static readonly string[] Shown = { "Enabled", "ReverseScroll", "SwitchKey" };

        public static Settings Load()
        {
            Settings settings = new Settings();
            Directory.CreateDirectory(Dir);
            string file = Path.Combine(Dir, "settings.ini");
            if (!File.Exists(file)) return settings;

            foreach (string line in File.ReadAllLines(file))
            {
                int cut = line.IndexOf('=');
                if (cut < 1) continue;
                string key = line.Substring(0, cut);
                string value = line.Substring(cut + 1);
                if (!ReadConnection(key, value)) ReadSetting(settings, key, value);
            }

            return settings;
        }

        // The Mac, its key and its devices. False when the key is none of them.
        static bool ReadConnection(string key, string value)
        {
            if (key == "Devices")
            {
                Devices = value;
                return true;
            }

            if (key == "Mac")
            {
                if (value.IndexOf('@') < 0) Mac = value;
                return true;
            }

            if (key != "MacKey") return false;

            try
            {
                MacKey = ProtectedData.Unprotect(
                    Convert.FromBase64String(value),
                    null,
                    DataProtectionScope.CurrentUser);
            }
            catch (Exception) { }

            return true;
        }

        static void ReadSetting(Settings settings, string key, string value)
        {
            FieldInfo field = typeof(Settings).GetField(key);
            if (field == null || Array.IndexOf(Shown, key) < 0) return;

            try
            {
                field.SetValue(settings, field.FieldType.IsEnum
                    ? Enum.Parse(field.FieldType, value)
                    : Convert.ChangeType(value, field.FieldType));
            }
            catch (Exception) { }
        }

        public static void Save(Settings settings)
        {
            List<string> lines = new List<string>();
            foreach (FieldInfo field in typeof(Settings).GetFields())
                lines.Add(field.Name + "=" + field.GetValue(settings));

            lines.Add("Mac=" + Mac);
            if (Devices != "") lines.Add("Devices=" + Devices);
            if (MacKey.Length > 0)
            {
                byte[] sealedKey = ProtectedData.Protect(
                    MacKey,
                    null,
                    DataProtectionScope.CurrentUser);
                lines.Add("MacKey=" + Convert.ToBase64String(sealedKey));
            }

            File.WriteAllLines(Path.Combine(Dir, "settings.ini"), lines.ToArray());
        }
    }
}
