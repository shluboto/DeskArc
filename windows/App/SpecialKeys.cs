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
            public ushort Page;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint header);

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
            foreach (RawDevice device in all)
            {
                names[device.Handle] = Native.ShortId(device.Name);
                bool isNew = device.Type == 2
                    && device.Page != 0
                    && registered.Add(((uint)device.Page << 16) | device.Usage);
                if (!isNew) continue;

                want.Add(new RAWINPUTDEVICE
                {
                    Page = device.Page,
                    Usage = device.Usage,
                    Flags = 0x100, // 0x100: also in the background
                    Target = Handle
                });
            }

            if (want.Count > 0)
            {
                RegisterRawInputDevices(
                    want.ToArray(),
                    (uint)want.Count,
                    (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x00FF) // WM_INPUT
            {
                try
                {
                    Read(message.LParam);
                }
                catch (Exception) { }
            }

            base.WndProc(ref message);
        }

        void Read(IntPtr input)
        {
            int header = 8 + 2 * IntPtr.Size;
            uint size = 0;
            GetRawInputData(input, 0x10000003, IntPtr.Zero, ref size, (uint)header);
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint read = GetRawInputData(input, 0x10000003, buffer, ref size, (uint)header);
                // 2: HID
                if (read == uint.MaxValue || Marshal.ReadInt32(buffer) != 2) return;

                IntPtr device = Marshal.ReadIntPtr(buffer, 8);
                int each = Marshal.ReadInt32(buffer, header);
                int count = Marshal.ReadInt32(buffer, header + 4);
                byte[] data = new byte[Math.Min(each * count, 64)];
                IntPtr reports = new IntPtr(buffer.ToInt64() + header + 8);
                Marshal.Copy(reports, data, 0, data.Length);
                string id;
                string name = names.TryGetValue(device, out id) ? id : "?";
                string text = name + " sends " + BitConverter.ToString(data);
                if (seen.Count < 40 && seen.Add(text)) Switcher.Log("special key: " + text);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
