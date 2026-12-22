// MagicBridge - listens to what Apple keyboards send besides normal keys (such as the
// eject key) and logs each new kind once, so the diagnosis report shows which of them
// Windows lets through.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MagicBridge
{
    class SpecialKeys : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint header);

        readonly HashSet<string> seen = new HashSet<string>();
        readonly Dictionary<IntPtr, string> names = new Dictionary<IntPtr, string>();
        readonly HashSet<uint> registered = new HashSet<uint>();

        public SpecialKeys()
        {
            CreateHandle(new CreateParams());
            See(Native.AppleDevices());
        }

        // Listens to every collection of the Apple devices that isn't an ordinary
        // keyboard or mouse. Called again with each look at the devices, as a keyboard
        // back from the Mac comes with a new handle and perhaps none was there when the
        // app started.
        public void See(List<RawDevice> all)
        {
            List<RAWINPUTDEVICE> want = new List<RAWINPUTDEVICE>();
            foreach (RawDevice d in all)
            {
                names[d.Handle] = Native.ShortId(d.Name);
                if (d.Type == 2
                    && d.Page != 0
                    && registered.Add(((uint)d.Page << 16) | d.Usage))
                    want.Add(new RAWINPUTDEVICE
                    {
                        Page = d.Page,
                        Usage = d.Usage,
                        Flags = 0x100, // 0x100: also in the background
                        Target = Handle
                    });
            }
            if (want.Count > 0)
                RegisterRawInputDevices(
                    want.ToArray(),
                    (uint)want.Count,
                    (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF) // WM_INPUT
            {
                try
                {
                    Read(m.LParam);
                }
                catch (Exception) { }
            }
            base.WndProc(ref m);
        }

        void Read(IntPtr h)
        {
            int header = 8 + 2 * IntPtr.Size;
            uint size = 0;
            GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, (uint)header);
            IntPtr b = Marshal.AllocHGlobal((int)size);
            try
            {
                // 2: HID
                if (GetRawInputData(h, 0x10000003, b, ref size, (uint)header) == uint.MaxValue
                    || Marshal.ReadInt32(b) != 2)
                    return;
                IntPtr device = Marshal.ReadIntPtr(b, 8);
                int each = Marshal.ReadInt32(b, header);
                int count = Marshal.ReadInt32(b, header + 4);
                byte[] data = new byte[Math.Min(each * count, 64)];
                Marshal.Copy(new IntPtr(b.ToInt64() + header + 8), data, 0, data.Length);
                string id, text = (names.TryGetValue(device, out id) ? id : "?")
                    + " sends " + BitConverter.ToString(data);
                if (seen.Count < 40 && seen.Add(text)) Switcher.Log("special key: " + text);
            }
            finally
            {
                Marshal.FreeHGlobal(b);
            }
        }
    }
}
