// MagicBridge - looks for computers with MagicBridge's port open.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace MagicBridge
{
    static class NetworkScan
    {
        // Addresses in the PC's own /24 networks where MagicBridge's port is open.
        public static string[] Run()
        {
            List<string> open = new List<string>();
            List<Socket> sockets = new List<Socket>();
            try
            {
                NetworkInterface[] networks = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface network in networks)
                {
                    bool usable = network.OperationalStatus == OperationalStatus.Up
                        && network.NetworkInterfaceType != NetworkInterfaceType.Loopback;
                    if (!usable) continue;

                    UnicastIPAddressInformationCollection addresses =
                        network.GetIPProperties().UnicastAddresses;
                    foreach (UnicastIPAddressInformation address in addresses)
                    {
                        AddressFamily family = address.Address.AddressFamily;
                        if (family != AddressFamily.InterNetwork) continue;
                        byte[] own = address.Address.GetAddressBytes();
                        if (own[0] == 169 && own[1] == 254) continue;
                        ProbeNeighbours(own, sockets, open);
                    }
                }

                Thread.Sleep(1500);
            }
            finally
            {
                foreach (Socket socket in sockets)
                {
                    try
                    {
                        socket.Close();
                    }
                    catch (Exception) { }
                }
            }

            lock (open) return open.ToArray();
        }

        // Starts a connection to every other address of the /24 network; those that
        // answer are added to open.
        static void ProbeNeighbours(byte[] own, List<Socket> sockets, List<string> open)
        {
            for (int i = 1; i < 255; i++)
            {
                if (i == own[3]) continue;
                IPAddress ip = new IPAddress(new byte[] { own[0], own[1], own[2], (byte)i });
                Socket socket = new Socket(
                    AddressFamily.InterNetwork,
                    SocketType.Stream,
                    ProtocolType.Tcp);
                sockets.Add(socket);
                try
                {
                    socket.BeginConnect(
                        new IPEndPoint(ip, Link.Port),
                        delegate(IAsyncResult result)
                        {
                            try
                            {
                                ((Socket)result.AsyncState).EndConnect(result);
                                lock (open) open.Add(ip.ToString());
                            }
                            catch (Exception) { }
                        },
                        socket);
                }
                catch (Exception) { }
            }
        }
    }
}
