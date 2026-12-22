// MagicBridge - how a device is connected to this PC. No Windows calls in here, so it can be
// tested anywhere.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MagicBridge
{
    public interface IRadio
    {
        bool Paired(ulong addr);
        bool Connected(ulong addr);
        uint Pair(ulong addr, Action<string> log);   // 0 = paired
        uint EnableInput(ulong addr);                // switches on the keyboard/mouse service
        uint Release(ulong addr);
        string Describe(ulong addr);
    }

    public static class Address
    {
        const string Pattern = @"\b([0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2}\b";

        public static ulong Parse(string s)
        {
            return Convert.ToUInt64(Regex.Replace(s, "[^0-9A-Fa-f]", ""), 16);
        }

        // Every address in a text, or only those at the start of a line.
        public static List<ulong> Find(string s, bool lineStart)
        {
            List<ulong> l = new List<ulong>();
            foreach (Match m in Regex.Matches(s, (lineStart ? "(?m)^" : "") + Pattern))
                l.Add(Parse(m.Value));
            return l;
        }

        public static string Join(List<ulong> l)
        {
            return string.Join(" ", l.ConvertAll<string>(delegate(ulong a)
            {
                return Regex.Replace(a.ToString("x12"), "(..)(?!$)", "$1-");
            }).ToArray());
        }
    }

    public static class Pairing
    {
        // Connects one device. wait(ms) pauses; the time limit counts only these pauses
        // and the pairing itself.
        public static bool Grab(
            IRadio radio, ulong addr, int seconds, Action<string> log, Action<int> wait)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            int paused = 0;
            Action<int> pause = delegate(int ms)
            {
                paused += ms;
                DateTime t = DateTime.UtcNow;
                wait(ms);
                end = end.AddMilliseconds((DateTime.UtcNow - t).TotalMilliseconds);
            };
            bool fresh = false; // paired by this call: never treat that pairing as a leftover
            while (DateTime.UtcNow.AddMilliseconds(paused) < end)
            {
                if (radio.Connected(addr)) return true;
                if (!radio.Paired(addr))
                {
                    uint a = radio.Pair(addr, log);
                    log("pair " + addr.ToString("X12") + ": result " + a);
                    if (a == 0) fresh = true;
                }
                if (radio.Paired(addr))
                {
                    log("keyboard/mouse service: " + radio.EnableInput(addr));
                    for (int t = 0; t < (fresh ? 40 : 10); t++)
                    {
                        if (radio.Connected(addr)) return true;
                        pause(500);
                    }
                    // An old pairing that won't connect: the device has since been paired
                    // elsewhere. Start over. A pairing made just now stays; the device
                    // may simply need a moment.
                    if (!fresh)
                        log("old pairing doesn't connect, removing it: "
                            + radio.Release(addr));
                    else log("paired, waiting for it to connect");
                }
                pause(1000);
            }
            return radio.Connected(addr);
        }

        // Windows' BLUETOOTH_AUTHENTICATE_RESPONSE: confirms the number the device and Windows
        // agreed on.
        public static byte[] Confirmation(ulong addr, int method, int number)
        {
            byte[] r = new byte[48];
            BitConverter.GetBytes(addr).CopyTo(r, 0);
            BitConverter.GetBytes(method).CopyTo(r, 8);
            if (method == 1)
            {
                // old PIN devices: 0000
                for (int k = 0; k < 4; k++) r[12 + k] = (byte)'0';
                r[28] = 4;
            }
            else
            {
                BitConverter.GetBytes(number).CopyTo(r, 12);
            }
            return r;
        }
    }
}
