// MagicBridge - the scroll repair restarts the mouse, which often stays disconnected until it
// is clicked.
using System;

namespace MagicBridge
{
    public static class RepairWatch
    {
        // A Magic Mouse waits for a click before it reconnects by itself, so the PC calls it
        // back (reconnect) as soon as it is gone, twice at most, and asks for a click only if
        // that doesn't help. Stops when a switch starts or the mouse is no longer paired with
        // this PC. wait(ms) pauses; returns what happened, for the log.
        public static string Run(
            Func<bool> paired,
            Func<bool> connected,
            Func<bool> switching,
            Action<int> wait,
            Action reconnect,
            Action ask)
        {
            const int step = 500, dropWithin = 30000, retry = 3000, grace = 3500;
            const int giveUp = 180000;
            int t = 0, gone = 0, calls = 0;
            bool asked = false;
            while (t < giveUp)
            {
                if (switching() || !paired())
                    return "stopped, the mouse is moving to the other computer";
                if (connected())
                {
                    if (gone > 0)
                        return "mouse reconnected after "
                            + (gone / 1000.0).ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " s"
                            + (calls > 0 ? ", called back " + calls + "x" : "")
                            + (asked ? ", asked for a click" : "");
                    if (t >= dropWithin) return "mouse stayed connected";
                }
                else
                {
                    gone += step;
                    if (gone == step || (gone == retry && calls == 1))
                    {
                        calls++;
                        reconnect();
                    }
                    if (gone > grace && !asked)
                    {
                        asked = true;
                        ask();
                    }
                }
                wait(step);
                t += step;
            }
            return "mouse not back after " + gone / 1000 + " s";
        }
    }
}
