// MagicBridge - what the mouse hook wants sent, waiting for the thread that sends it. No
// Windows calls in here, so it can be tested anywhere.
using System.Collections.Generic;
using System.Threading;

namespace MagicBridge
{
    public class MouseQueue
    {
        readonly object gate = new object();
        List<MouseOut> waiting = new List<MouseOut>();

        // Scrolling in the same direction joins the step before it, so a slow receiver gets
        // one large step instead of a growing line of small ones.
        public void Add(List<MouseOut> items)
        {
            lock (gate)
            {
                foreach (MouseOut item in items) Join(item);
                Monitor.Pulse(gate);
            }
        }

        void Join(MouseOut item)
        {
            int last = waiting.Count - 1;
            bool joins = last >= 0
                && item.Kind != MouseOutKind.RightClick
                && waiting[last].Kind == item.Kind;
            if (joins) item.Amount += waiting[last].Amount;

            if (joins) waiting[last] = item;
            else waiting.Add(item);
        }

        // Everything added since the last call; waits until there is something.
        public List<MouseOut> Take()
        {
            lock (gate)
            {
                while (waiting.Count == 0) Monitor.Wait(gate);
                List<MouseOut> taken = waiting;
                waiting = new List<MouseOut>();

                return taken;
            }
        }
    }
}
