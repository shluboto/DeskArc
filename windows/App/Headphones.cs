// MagicBridge - headphones that move along with keyboard and mouse. They stay paired with both
// computers and only connect and disconnect, once keyboard and mouse have arrived. The Mac
// knows which ones the user chose. No Windows calls in here, so it can be tested anywhere.
using System;
using System.Collections.Generic;
using System.Threading;

namespace MagicBridge
{
    public interface IHeadphones
    {
        bool Paired(ulong address);
        bool Connected(ulong address);

        // Asks Windows to connect or disconnect them; returns its answer, for the log. Whether
        // it worked shows in Connected some seconds later.
        string Ask(ulong address, bool connect);
    }

    public class HeadphoneMover
    {
        const int Step = 500;
        readonly Switcher switcher;
        readonly IHeadphones headphones;
        readonly Action<string, bool> notify;
        readonly HashSet<ulong> toldToPair = new HashSet<ulong>();
        int turn; // a new switch ends a move that is still running

        public HeadphoneMover(
            Switcher switcher,
            IHeadphones headphones,
            Action<string, bool> notify)
        {
            this.switcher = switcher;
            this.headphones = headphones;
            this.notify = notify;
        }

        // Keyboard and mouse came to this PC: so do the headphones connected to the Mac.
        public void ToPc(string mac)
        {
            Start(delegate(int mine)
            {
                string text = switcher.Run(mac, "headphones here", 12);
                Dictionary<ulong, string> names = Switcher.NamesIn(text);
                foreach (ulong address in Address.Find(text, true))
                {
                    string name;
                    if (!names.TryGetValue(address, out name)) name = "The headphones";
                    Fetch(address, name, mine);
                }
            });
        }

        // They went to the Mac: so do the headphones connected to this PC.
        public void ToMac(string mac)
        {
            Start(delegate(int mine)
            {
                List<ulong> held = Address.Find(switcher.Run(mac, "headphones", 12), true)
                    .FindAll(headphones.Connected);
                if (held.Count == 0) return;

                foreach (ulong address in held) Ask(address, false);
                Holds(mine, 5, delegate { return !held.Exists(headphones.Connected); });
                if (turn != mine) return;

                switcher.Run(mac, "connect " + Address.Join(held), 120);
            });
        }

        void Start(Action<int> move)
        {
            int mine = Interlocked.Increment(ref turn);
            Thread thread = new Thread(delegate()
            {
                try
                {
                    move(mine);
                }
                catch (Exception error)
                {
                    Switcher.Log("headphones: " + error);
                }
            });

            thread.IsBackground = true;
            thread.Start();
        }

        void Fetch(ulong address, string name, int mine)
        {
            if (!headphones.Paired(address))
            {
                Switcher.Log("headphones " + address.ToString("X12") + ": not paired here");
                if (toldToPair.Add(address))
                {
                    notify(name + " can't come along yet. Pair them with this PC once, in "
                        + "Windows' Bluetooth settings.", true);
                }

                return;
            }

            for (int attempt = 0; attempt < 2 && turn == mine; attempt++)
            {
                Ask(address, true);
                bool arrived = Holds(
                    mine,
                    15,
                    delegate { return headphones.Connected(address); });
                if (!arrived) continue;

                Switcher.Log("headphones " + address.ToString("X12") + ": connected");
                return;
            }

            if (turn != mine) return;

            Switcher.Log("headphones " + address.ToString("X12") + ": didn't connect");
            notify(name + " didn't connect. Choose them in Windows' sound settings.", true);
        }

        void Ask(ulong address, bool connect)
        {
            string answer = headphones.Ask(address, connect);
            Switcher.Log("headphones " + address.ToString("X12")
                + (connect ? ": connect, " : ": disconnect, ") + answer);
        }

        // Waits until it is so. False when the time is up or another switch has begun.
        bool Holds(int mine, int seconds, Func<bool> isSo)
        {
            for (int waited = 0; waited < seconds * 1000 && turn == mine; waited += Step)
            {
                if (isSo()) return true;
                switcher.Wait(Step);
            }

            return turn == mine && isSo();
        }
    }
}
