// Pretend Bluetooth: pairs unless the device is "gone", and connects as told.
using System;
using System.Collections.Generic;
using MagicBridge;

public class FakeRadio : IRadio
{
    public readonly HashSet<ulong> paired = new HashSet<ulong>();
    public readonly HashSet<ulong> connected = new HashSet<ulong>();
    public readonly HashSet<ulong> gone = new HashSet<ulong>();
    public readonly HashSet<ulong> shy = new HashSet<ulong>();
    public string did = "";

    void Did(string step) { lock (this) did += step + " "; }

    public bool Paired(ulong address) { lock (this) return paired.Contains(address); }

    public bool Connected(ulong address) { lock (this) return connected.Contains(address); }

    public uint Pair(ulong address, Action<string> log)
    {
        Did("pair" + address % 16);
        lock (this)
        {
            if (gone.Contains(address)) return 258;
            paired.Add(address);

            return 0;
        }
    }

    public uint EnableInput(ulong address)
    {
        lock (this) if (!shy.Contains(address)) connected.Add(address);

        return 0;
    }

    public uint Release(ulong address)
    {
        Did("release" + address % 16);
        lock (this)
        {
            connected.Remove(address);

            return paired.Remove(address) ? 0u : 1168u;
        }
    }

    public string Describe(ulong address) { return "device"; }
}
