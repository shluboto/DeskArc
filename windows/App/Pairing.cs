// MagicBridge - how a device is connected to this PC. No Windows calls in here, so it can be
// tested anywhere.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MagicBridge
{
    public interface IRadio
    {
        bool Paired(ulong address);
        bool Connected(ulong address);
        uint Pair(ulong address, Action<string> log); // 0 = paired
        uint EnableInput(ulong address); // switches on the keyboard/mouse service
        uint Release(ulong address);
        string Describe(ulong address);
    }

    public static class Address
    {
        const string Pattern = @"\b([0-9a-fA-F]{2}[-:]){5}[0-9a-fA-F]{2}\b";

        public static ulong Parse(string text)
        {
            return Convert.ToUInt64(Regex.Replace(text, "[^0-9A-Fa-f]", ""), 16);
        }

        // Every address in a text, or only those at the start of a line.
        public static List<ulong> Find(string text, bool lineStart)
        {
            List<ulong> addresses = new List<ulong>();
            string pattern = (lineStart ? "(?m)^" : "") + Pattern;
            foreach (Match match in Regex.Matches(text, pattern))
                addresses.Add(Parse(match.Value));

            return addresses;
        }

        public static string Join(List<ulong> addresses)
        {
            List<string> texts = addresses.ConvertAll<string>(delegate(ulong address)
            {
                return Regex.Replace(address.ToString("x12"), "(..)(?!$)", "$1-");
            });

            return string.Join(" ", texts.ToArray());
        }
    }

    public static class Pairing
    {
        // Connects one device. wait(ms) pauses; the time limit counts only these pauses
        // and the pairing itself.
        public static bool Grab(
            IRadio radio,
            ulong address,
            int seconds,
            Action<string> log,
            Action<int> wait)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            int paused = 0;
            Action<int> pause = delegate(int ms)
            {
                paused += ms;
                DateTime start = DateTime.UtcNow;
                wait(ms);
                end = end.AddMilliseconds((DateTime.UtcNow - start).TotalMilliseconds);
            };

            bool fresh = false; // paired by this call: never treat that pairing as a leftover
            while (DateTime.UtcNow.AddMilliseconds(paused) < end)
            {
                if (radio.Connected(address)) return true;
                if (!radio.Paired(address))
                {
                    uint result = radio.Pair(address, log);
                    log("pair " + address.ToString("X12") + ": result " + result);
                    if (result == 0) fresh = true;
                }

                bool connects = radio.Paired(address)
                    && ConnectsSoon(radio, address, fresh, log, pause);
                if (connects) return true;
                pause(1000);
            }

            return radio.Connected(address);
        }

        // Waits for a paired device to connect; removes an old pairing that doesn't.
        static bool ConnectsSoon(
            IRadio radio,
            ulong address,
            bool fresh,
            Action<string> log,
            Action<int> pause)
        {
            log("keyboard/mouse service: " + radio.EnableInput(address));
            for (int i = 0; i < (fresh ? 40 : 10); i++)
            {
                if (radio.Connected(address)) return true;
                pause(500);
            }

            // An old pairing that won't connect: the device has since been paired
            // elsewhere. Start over. A pairing made just now stays; the device
            // may simply need a moment.
            if (fresh)
            {
                log("paired, waiting for it to connect");
                return false;
            }

            log("old pairing doesn't connect, removing it: " + radio.Release(address));

            return false;
        }

        // Windows' BLUETOOTH_AUTHENTICATE_RESPONSE: confirms the number the device and Windows
        // agreed on.
        public static byte[] Confirmation(ulong address, int method, int number)
        {
            byte[] response = new byte[48];
            BitConverter.GetBytes(address).CopyTo(response, 0);
            BitConverter.GetBytes(method).CopyTo(response, 8);
            if (method == 1)
            {
                // old PIN devices: 0000
                for (int i = 0; i < 4; i++) response[12 + i] = (byte)'0';
                response[28] = 4;
            }
            else
            {
                BitConverter.GetBytes(number).CopyTo(response, 12);
            }

            return response;
        }
    }
}
