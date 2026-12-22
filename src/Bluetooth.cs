// MagicBridge - Windows' Bluetooth calls for one known device. When to use them is
// decided in Pairing.cs.
using System;
using System.Runtime.InteropServices;

namespace MagicBridge
{
    public class Bluetooth : IRadio
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEMTIME { public ushort a, b, c, d, e, f, g, h; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint Class;
            public int fConnected, fRemembered, fAuthenticated;
            public SYSTEMTIME seen, used;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        delegate bool AuthProc(IntPtr param, IntPtr p);

        [DllImport("bthprops.cpl")] static extern uint BluetoothGetDeviceInfo(IntPtr radio, ref DEVICE_INFO i);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRemoveDevice(ref ulong addr);
        [DllImport("bthprops.cpl")] static extern uint BluetoothAuthenticateDeviceEx(IntPtr wnd, IntPtr radio, ref DEVICE_INFO i, IntPtr oob, int req);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRegisterForAuthenticationEx(ref DEVICE_INFO i, out IntPtr reg, AuthProc cb, IntPtr p);
        [DllImport("bthprops.cpl")] static extern bool BluetoothUnregisterAuthentication(IntPtr reg);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSendAuthenticationResponseEx(IntPtr radio, byte[] resp);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSetServiceState(IntPtr radio, ref DEVICE_INFO i, ref Guid svc, uint flags);

        public string Describe(ulong addr)
        {
            DEVICE_INFO i = Info(addr);
            return "\"" + i.szName + "\""
                + " connected=" + (i.fConnected != 0)
                + " paired=" + (i.fAuthenticated != 0)
                + " remembered=" + (i.fRemembered != 0);
        }

        static DEVICE_INFO Info(ulong addr)
        {
            DEVICE_INFO i = new DEVICE_INFO();
            i.dwSize = (uint)Marshal.SizeOf(typeof(DEVICE_INFO));
            i.Address = addr;
            i.szName = "";
            BluetoothGetDeviceInfo(IntPtr.Zero, ref i);
            return i;
        }

        public bool Paired(ulong addr) { return Info(addr).fAuthenticated != 0; }

        public bool Connected(ulong addr)
        {
            DEVICE_INFO i = Info(addr);
            return i.fAuthenticated != 0 && i.fConnected != 0;
        }

        public uint Release(ulong addr) { return BluetoothRemoveDevice(ref addr); }

        // Only the given address can trigger the automatic confirmation.
        public uint Pair(ulong addr, Action<string> log)
        {
            DEVICE_INFO i = Info(addr);
            IntPtr reg;
            AuthProc cb = delegate(IntPtr param, IntPtr p) { return Answer(addr, p, log); };
            uint r = BluetoothRegisterForAuthenticationEx(ref i, out reg, cb, IntPtr.Zero);
            // 4 = general bonding: Windows keeps the key. With 0 (no bonding) a device
            // can't reconnect after its connection drops.
            uint a = BluetoothAuthenticateDeviceEx(
                IntPtr.Zero, IntPtr.Zero, ref i, IntPtr.Zero, 4);
            if (r == 0) BluetoothUnregisterAuthentication(reg);
            GC.KeepAlive(cb);
            return a;
        }

        public uint EnableInput(ulong addr)
        {
            DEVICE_INFO i = Info(addr);
            Guid hid = new Guid("00001124-0000-1000-8000-00805F9B34FB");
            return BluetoothSetServiceState(IntPtr.Zero, ref i, ref hid, 1);
        }

        static bool Answer(ulong addr, IntPtr p, Action<string> log)
        {
            int baseSize = Marshal.SizeOf(typeof(DEVICE_INFO));
            if ((ulong)Marshal.ReadInt64(p, 8) != addr) return false;
            int method = Marshal.ReadInt32(p, baseSize);
            log("pairing method " + method
                + ", device can " + Marshal.ReadInt32(p, baseSize + 4)
                + ", device asks for " + Marshal.ReadInt32(p, baseSize + 8));
            byte[] response = Pairing.Confirmation(
                addr, method, Marshal.ReadInt32(p, baseSize + 12));
            return BluetoothSendAuthenticationResponseEx(IntPtr.Zero, response) == 0;
        }
    }
}
