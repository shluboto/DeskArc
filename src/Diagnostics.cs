// MagicBridge - shows what the Apple devices send. Reads only; never records which letter or digit was typed.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MagicBridge
{
    class Diagnostics : Form
    {
        readonly TextBox box = new TextBox();
        readonly Dictionary<IntPtr, RawDevice> devices = new Dictionary<IntPtr, RawDevice>();
        readonly List<Native.RAWINPUTDEVICE> registered = new List<Native.RAWINPUTDEVICE>();
        string last = ""; int lines;

        public Diagnostics()
        {
            Text = "MagicBridge diagnostics"; ClientSize = new Size(760, 520); StartPosition = FormStartPosition.CenterScreen;
            box.Multiline = true; box.ReadOnly = true; box.ScrollBars = ScrollBars.Vertical; box.Dock = DockStyle.Fill;
            box.Font = new Font("Consolas", 9); box.BackColor = Color.White;
            Button copy = new Button(); copy.Text = "Copy everything"; copy.Dock = DockStyle.Bottom; copy.Height = 36; copy.TabStop = false;
            copy.Click += delegate { Clipboard.SetText(box.Text); };
            Controls.Add(box); Controls.Add(copy);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Say("MagicBridge " + Switcher.Version + " on " + Environment.OSVersion.Version + ", " + Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")
                + ", input language " + InputLanguage.CurrentInputLanguage.Culture.Name);
            foreach (string d in new string[] { "applewirelessmouse", "AppleKeyboardMagic2", "keymagic2", "keymagic", "MagicMouse" })
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + d))
                    if (k != null) Say("Driver already installed: " + d);
            Add(1, 6); Add(1, 2); Add(12, 1);
            Say(""); Say("Apple devices:");
            foreach (RawDevice d in Native.AppleDevices())
            {
                devices[d.Handle] = d;
                string kind = d.Type == 0 ? "mouse" : d.Type == 1 ? "keyboard" : "other, page " + d.Page.ToString("X4") + " usage " + d.Usage.ToString("X4");
                Say("  " + Native.ShortId(d.Name) + "  " + kind);
                if (d.Type == 2) Add(d.Page, d.Usage);
            }
            if (devices.Count == 0) Say("  none found - connect them, then reopen this window");
            foreach (Native.RAWINPUTDEVICE r in registered)
                if (!Native.RegisterRawInputDevices(new Native.RAWINPUTDEVICE[] { r }, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE))))
                    Say("  can't listen to page " + r.usUsagePage.ToString("X4") + " usage " + r.usUsage.ToString("X4"));
            Say("");
            Say("Now press, one after the other: Fn, F1, F12, Eject/Lock, left Cmd, right Cmd, ^, <, clear, = (number pad)");
            Say("Then swipe up and down on the mouse, and click left and right.");
            Say("Letters and digits are shown only as 'letter/digit', but don't type passwords here.");
            Say("");
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            foreach (Native.RAWINPUTDEVICE r in registered)
            {
                Native.RAWINPUTDEVICE x = r; x.dwFlags = 1; x.hwndTarget = IntPtr.Zero;
                Native.RegisterRawInputDevices(new Native.RAWINPUTDEVICE[] { x }, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
            }
            base.OnFormClosed(e);
        }

        void Add(ushort page, ushort usage)
        {
            if (registered.Exists(delegate(Native.RAWINPUTDEVICE q) { return q.usUsagePage == page && q.usUsage == usage; })) return;
            Native.RAWINPUTDEVICE r = new Native.RAWINPUTDEVICE(); r.usUsagePage = page; r.usUsage = usage; r.hwndTarget = Handle;
            registered.Add(r);
        }

        void Say(string t)
        {
            if (t != "" && t == last) return;
            if (++lines > 600) return;
            last = t; box.AppendText(t + Environment.NewLine);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0xFF) Raw(m.LParam);
            base.WndProc(ref m);
        }

        void Raw(IntPtr h)
        {
            uint size = 0; int head = 8 + 2 * IntPtr.Size;
            Native.GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, (uint)head);
            if (size == 0 || size > 4096) return;
            IntPtr b = Marshal.AllocHGlobal((int)size);
            try
            {
                if (Native.GetRawInputData(h, 0x10000003, b, ref size, (uint)head) == uint.MaxValue) return;
                RawDevice d;
                if (!devices.TryGetValue(Marshal.ReadIntPtr(b, 8), out d)) return; // Apple devices only
                int type = Marshal.ReadInt32(b);
                if (type == 1)
                {
                    int make = (ushort)Marshal.ReadInt16(b, head), fl = (ushort)Marshal.ReadInt16(b, head + 2), vk = (ushort)Marshal.ReadInt16(b, head + 6);
                    string up = (fl & 1) != 0 ? " up" : " down";
                    bool secret = (vk >= 0x30 && vk <= 0x5A) || (vk >= 0x60 && vk <= 0x6F) || (vk >= 0xBA && vk <= 0xDF && vk != 0xDC);
                    Say(secret ? "key letter/digit" : "key " + (Keys)vk + " vk " + vk.ToString("X2") + " scan " + make.ToString("X2") + " flags " + (fl & ~1) + up);
                }
                else if (type == 0)
                {
                    int bf = (ushort)Marshal.ReadInt16(b, head + 4);
                    if ((bf & 0x400) != 0) Say("mouse wheel (vertical) works");
                    else if ((bf & 0x800) != 0) Say("mouse wheel (horizontal) works");
                    else if (bf != 0) Say("mouse button flags " + bf.ToString("X"));
                }
                else
                {
                    int each = Marshal.ReadInt32(b, head), n = Math.Min(Marshal.ReadInt32(b, head + 4), 4);
                    for (int i = 0; i < n; i++)
                    {
                        StringBuilder t = new StringBuilder("raw " + Native.ShortId(d.Name) + " page " + d.Page.ToString("X4") + ":");
                        for (int j = 0; j < Math.Min(each, 48); j++) t.Append(' ').Append(Marshal.ReadByte(b, head + 8 + i * each + j).ToString("X2"));
                        Say(t.ToString());
                    }
                }
            }
            finally { Marshal.FreeHGlobal(b); }
        }
    }
}
