// MagicBridge - the switch key: which key or combination moves keyboard and mouse. No Windows
// calls in here.
using System;
using System.Collections.Generic;

namespace MagicBridge
{
    public struct Hotkey
    {
        // the modifier values RegisterHotKey uses
        public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;
        public readonly uint Mods;
        public readonly uint Vk;

        public Hotkey(uint mods, uint vk)
        {
            Mods = mods & 15;
            Vk = vk;
        }

        public static readonly Hotkey Default = new Hotkey(0, 0x7F); // F16

        // what the dropdown offers; "Press a combination..." records anything else
        public static readonly Hotkey[] Choices =
        {
            new Hotkey(0, 0x7C), new Hotkey(0, 0x7D), new Hotkey(0, 0x7E), Default,
            new Hotkey(0, 0x80), new Hotkey(0, 0x81), new Hotkey(0, 0x82)
        };

        static readonly Dictionary<uint, string> names = new Dictionary<uint, string>
        {
            { 0x20, "Space" }, { 0x0D, "Enter" }, { 0x09, "Tab" }, { 0x08, "Backspace" },
            { 0x2E, "Delete" }, { 0x24, "Home" }, { 0x23, "End" }, { 0x21, "Page Up" },
            { 0x22, "Page Down" }, { 0x25, "Left" }, { 0x26, "Up" }, { 0x27, "Right" },
            { 0x28, "Down" }, { 0x2D, "Insert" }
        };

        static string KeyName(uint vk)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9'))
                return ((char)vk).ToString();

            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);

            string name;

            return names.TryGetValue(vk, out name) ? name : "Key " + vk.ToString("X2");
        }

        // On an Apple keyboard Cmd counts as Ctrl and control as Win (see Settings), so
        // the Mac names come along.
        public override string ToString()
        {
            string modifiers = "";
            if ((Mods & Ctrl) != 0) modifiers += "Ctrl+";
            if ((Mods & Win) != 0) modifiers += "Win+";
            if ((Mods & Alt) != 0) modifiers += "Alt+";
            if ((Mods & Shift) != 0) modifiers += "Shift+";

            return modifiers + KeyName(Vk);
        }

        public static Hotkey Parse(string text)
        {
            uint mods = 0;
            string[] parts = (text ?? "").Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim())
                {
                    case "Ctrl":
                        mods |= Ctrl;
                        break;
                    case "Win":
                        mods |= Win;
                        break;
                    case "Alt":
                        mods |= Alt;
                        break;
                    case "Shift":
                        mods |= Shift;
                        break;
                    default:
                        return Default;
                }
            }

            string keyName = parts[parts.Length - 1].Trim();
            for (uint vk = 1; vk < 255; vk++)
                if (KeyName(vk) == keyName) return new Hotkey(mods, vk);

            return Default;
        }

        static bool IsModifier(uint vk)
        {
            return vk == 0x10
                || vk == 0x11
                || vk == 0x12
                || vk == 0x5B
                || vk == 0x5C
                || (vk >= 0xA0 && vk <= 0xA5)
                || vk == 0x14;
        }

        // Why this key can't be the switch key, or null when it can.
        public string Problem()
        {
            if (Vk == 0 || IsModifier(Vk))
                return "Press a key, not only Ctrl, Alt, Shift or Win.";

            // F13-F24: nothing else uses them
            if (Vk >= 0x7C && Vk <= 0x87) return null;
            if ((Mods & (Ctrl | Win)) == 0)
                return "Use F13-F19, or hold Cmd or control (Ctrl or Win) with the key, "
                    + "so it doesn't get in the way of typing.";

            bool isEditingKey = Vk == 'C'
                || Vk == 'V'
                || Vk == 'X'
                || Vk == 'Z'
                || Vk == 'A'
                || Vk == 'S';
            if (Mods == Ctrl && isEditingKey)
                return ToString() + " is needed for copying and saving.";

            return null;
        }

        public override bool Equals(object other)
        {
            return other is Hotkey
                && ((Hotkey)other).Mods == Mods
                && ((Hotkey)other).Vk == Vk;
        }

        public override int GetHashCode() { return (int)(Mods << 16 | Vk); }
    }
}
