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
            List<Socket> socks = new List<Socket>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up
                        || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    UnicastIPAddressInformationCollection addresses =
                        ni.GetIPProperties().UnicastAddresses;
                    foreach (UnicastIPAddressInformation u in addresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = u.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue;
                        for (int i = 1; i < 255; i++)
                        {
                            if (i == b[3]) continue;
                            IPAddress ip =
                                new IPAddress(new byte[] { b[0], b[1], b[2], (byte)i });
                            Socket s = new Socket(
                                AddressFamily.InterNetwork,
                                SocketType.Stream,
                                ProtocolType.Tcp);
                            socks.Add(s);
                            try
                            {
                                s.BeginConnect(
                                    new IPEndPoint(ip, Link.Port),
                                    delegate(IAsyncResult ar)
                                    {
                                        try
                                        {
                                            ((Socket)ar.AsyncState).EndConnect(ar);
                                            lock (open) open.Add(ip.ToString());
                                        }
                                        catch (Exception) { }
                                    },
                                    s);
                            }
                            catch (Exception) { }
                        }
                    }
                }
                Thread.Sleep(1500);
            }
            finally
            {
                foreach (Socket s in socks)
                {
                    try
                    {
                        s.Close();
                    }
                    catch (Exception) { }
                }
            }
            lock (open) return open.ToArray();
        }
    }
}
