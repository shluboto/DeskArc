// MagicBridge - connects and disconnects Bluetooth headphones the way Windows' sound settings
// do. When to do it is decided in Headphones.cs.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MagicBridge
{
    class BluetoothAudio : IHeadphones
    {
        // One headset. Windows has several sound devices for it: music, calls, microphone.
        class Headset
        {
            public bool Connected;
            // the driver parts that connect and disconnect it
            public readonly List<string> Filters = new List<string>();
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropertyValue value);
        }

        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out int count);
            [PreserveSig] int GetConnector(int index, out IConnector connector);
        }

        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector
        {
            [PreserveSig] int GetConnectorType(out int type);
            [PreserveSig] int GetDataFlow(out int flow);
            [PreserveSig] int ConnectTo(IConnector other);
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected(out int connected);
            [PreserveSig] int GetConnectedTo(out IConnector other);
            [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl
        {
            [PreserveSig] int KsProperty(ref KsRequest property, int length, IntPtr data, int dataLength, out int returned);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KsRequest
        {
            public Guid Set;
            public int Id;
            public int Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey
        {
            public Guid Format;
            public int Id;
        }

        // PROPVARIANT: 16 bytes on 32-bit and 24 on 64-bit Windows
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyValue
        {
            public short Type;
            public short Reserved1, Reserved2, Reserved3;
            public IntPtr Data;
            public IntPtr More;
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropertyValue value);

        const int Both = 2; // playing and recording
        const int AllStates = 15; // also unplugged ones: headphones that are away
        const int Active = 1;
        const int AllContexts = 23;
        const int Get = 1;

        static IMMDeviceEnumerator Enumerator()
        {
            return (IMMDeviceEnumerator)new DeviceEnumerator();
        }

        public bool Paired(ulong address) { return Find(address) != null; }

        public bool Connected(ulong address)
        {
            Headset headset = Find(address);

            return headset != null && headset.Connected;
        }

        public string Ask(ulong address, bool connect)
        {
            Headset headset = Find(address);
            if (headset == null) return "not paired here";

            List<string> answers = headset.Filters.ConvertAll<string>(delegate(string filter)
            {
                return "0x" + Ask(filter, connect).ToString("X8");
            });

            return "Windows answers " + string.Join(" ", answers.ToArray());
        }

        // For the diagnosis report: what Windows calls the headphones it knows.
        public static string Known()
        {
            List<string> names = All().ConvertAll<string>(delegate(Headset headset)
            {
                return string.Join(" + ", headset.Filters.ToArray());
            });

            return names.Count == 0 ? "none" : string.Join(" | ", names.ToArray());
        }

        // The address is in the name of the driver part for music.
        static Headset Find(ulong address)
        {
            string wanted = address.ToString("X12");

            return All().Find(delegate(Headset headset)
            {
                return headset.Filters.Exists(delegate(string filter)
                {
                    return filter.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;
                });
            });
        }

        static List<Headset> All()
        {
            Dictionary<string, Headset> found = new Dictionary<string, Headset>();
            IMMDeviceCollection endpoints;
            int count;
            if (Enumerator().EnumAudioEndpoints(Both, AllStates, out endpoints) < 0
                || endpoints.GetCount(out count) < 0) return new List<Headset>();

            for (int index = 0; index < count; index++)
            {
                IMMDevice endpoint;
                if (endpoints.Item(index, out endpoint) < 0) continue;

                string filter = BluetoothFilter(endpoint);
                if (filter != null) Add(found, endpoint, filter);
            }

            return new List<Headset>(found.Values);
        }

        static void Add(Dictionary<string, Headset> found, IMMDevice endpoint, string filter)
        {
            string group = Container(endpoint) ?? filter;
            Headset headset;
            if (!found.TryGetValue(group, out headset))
            {
                headset = new Headset();
                found.Add(group, headset);
            }

            int state;
            if (endpoint.GetState(out state) >= 0 && state == Active) headset.Connected = true;
            if (!headset.Filters.Contains(filter)) headset.Filters.Add(filter);
        }

        // The Bluetooth driver part behind a sound device, or null for any other sound device.
        static string BluetoothFilter(IMMDevice endpoint)
        {
            object result;
            Guid topologyId = typeof(IDeviceTopology).GUID;
            if (endpoint.Activate(ref topologyId, AllContexts, IntPtr.Zero, out result) < 0)
                return null;

            IConnector connector;
            if (((IDeviceTopology)result).GetConnector(0, out connector) < 0) return null;

            string id;
            if (connector.GetDeviceIdConnectedTo(out id) < 0 || id == null) return null;

            return id.IndexOf("\\?\\bth", StringComparison.OrdinalIgnoreCase) >= 0 ? id : null;
        }

        // Windows' number for the headset itself, the same for all its sound devices.
        static string Container(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(0, out store) < 0) return null;

            PropertyKey key = new PropertyKey();
            key.Format = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C");
            key.Id = 2;
            PropertyValue value;
            if (store.GetValue(ref key, out value) < 0) return null;

            try
            {
                const int guid = 72;
                if (value.Type != guid) return null;

                return ((Guid)Marshal.PtrToStructure(value.Data, typeof(Guid))).ToString();
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }

        // Microsoft's KSPROPERTY_ONESHOT_RECONNECT and KSPROPERTY_ONESHOT_DISCONNECT. Success
        // only means that the driver tries.
        static int Ask(string filter, bool connect)
        {
            IMMDevice device;
            int result = Enumerator().GetDevice(filter, out device);
            if (result < 0) return result;

            object control;
            Guid controlId = typeof(IKsControl).GUID;
            result = device.Activate(ref controlId, AllContexts, IntPtr.Zero, out control);
            if (result < 0) return result;

            KsRequest request = new KsRequest();
            request.Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
            request.Id = connect ? 0 : 1;
            request.Flags = Get;
            int returned;

            return ((IKsControl)control).KsProperty(
                ref request,
                Marshal.SizeOf(typeof(KsRequest)),
                IntPtr.Zero,
                0,
                out returned);
        }
    }
}
