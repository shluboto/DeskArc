// MagicBridge - Windows' Bluetooth calls for one known device. When to use them is
// decided in Pairing.cs.
using System;
using System.Runtime.InteropServices;

namespace MagicBridge
{
    public class Bluetooth : IRadio
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEMTIME
        {
            public ushort wYear;
            public ushort wMonth;
            public ushort wDayOfWeek;
            public ushort wDay;
            public ushort wHour;
            public ushort wMinute;
            public ushort wSecond;
            public ushort wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint Class;
            public int fConnected;
            public int fRemembered;
            public int fAuthenticated;
            public SYSTEMTIME seen;
            public SYSTEMTIME used;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        delegate bool AuthProc(IntPtr param, IntPtr request);

        [DllImport("bthprops.cpl")] static extern uint BluetoothGetDeviceInfo(IntPtr radio, ref DEVICE_INFO info);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRemoveDevice(ref ulong address);
        [DllImport("bthprops.cpl")] static extern uint BluetoothAuthenticateDeviceEx(IntPtr window, IntPtr radio, ref DEVICE_INFO info, IntPtr oob, int requirement);
        [DllImport("bthprops.cpl")] static extern uint BluetoothRegisterForAuthenticationEx(ref DEVICE_INFO info, out IntPtr registration, AuthProc callback, IntPtr param);
        [DllImport("bthprops.cpl")] static extern bool BluetoothUnregisterAuthentication(IntPtr registration);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSendAuthenticationResponseEx(IntPtr radio, byte[] response);
        [DllImport("bthprops.cpl")] static extern uint BluetoothSetServiceState(IntPtr radio, ref DEVICE_INFO info, ref Guid service, uint flags);

        public string Describe(ulong address)
        {
            DEVICE_INFO info = Info(address);

            return "\"" + info.szName + "\""
                + " connected=" + (info.fConnected != 0)
                + " paired=" + (info.fAuthenticated != 0)
                + " remembered=" + (info.fRemembered != 0);
        }

        static DEVICE_INFO Info(ulong address)
        {
            DEVICE_INFO info = new DEVICE_INFO();
            info.dwSize = (uint)Marshal.SizeOf(typeof(DEVICE_INFO));
            info.Address = address;
            info.szName = "";
            BluetoothGetDeviceInfo(IntPtr.Zero, ref info);

            return info;
        }

        public bool Paired(ulong address) { return Info(address).fAuthenticated != 0; }

        public bool Connected(ulong address)
        {
            DEVICE_INFO info = Info(address);

            return info.fAuthenticated != 0 && info.fConnected != 0;
        }

        public uint Release(ulong address) { return BluetoothRemoveDevice(ref address); }

        // Only the given address can trigger the automatic confirmation.
        public uint Pair(ulong address, Action<string> log)
        {
            DEVICE_INFO info = Info(address);
            IntPtr registration;
            AuthProc callback = delegate(IntPtr param, IntPtr request)
            {
                return Answer(address, request, log);
            };

            uint registered = BluetoothRegisterForAuthenticationEx(
                ref info,
                out registration,
                callback,
                IntPtr.Zero);
            // 4 = general bonding: Windows keeps the key. With 0 (no bonding) a device
            // can't reconnect after its connection drops.
            uint result = BluetoothAuthenticateDeviceEx(
                IntPtr.Zero,
                IntPtr.Zero,
                ref info,
                IntPtr.Zero,
                4);
            if (registered == 0) BluetoothUnregisterAuthentication(registration);
            GC.KeepAlive(callback);

            return result;
        }

        public uint EnableInput(ulong address)
        {
            DEVICE_INFO info = Info(address);
            Guid hid = new Guid("00001124-0000-1000-8000-00805F9B34FB");

            return BluetoothSetServiceState(IntPtr.Zero, ref info, ref hid, 1);
        }

        // Windows' BLUETOOTH_AUTHENTICATION_CALLBACK_PARAMS: the device info, then the
        // method, what the device can and asks for, and the number.
        static bool Answer(ulong address, IntPtr request, Action<string> log)
        {
            int baseSize = Marshal.SizeOf(typeof(DEVICE_INFO));
            if ((ulong)Marshal.ReadInt64(request, 8) != address) return false;

            int method = Marshal.ReadInt32(request, baseSize);
            log("pairing method " + method
                + ", device can " + Marshal.ReadInt32(request, baseSize + 4)
                + ", device asks for " + Marshal.ReadInt32(request, baseSize + 8));
            byte[] response = Pairing.Confirmation(
                address,
                method,
                Marshal.ReadInt32(request, baseSize + 12));

            return BluetoothSendAuthenticationResponseEx(IntPtr.Zero, response) == 0;
        }
    }
}
