// MagicBridge - scrolling without a driver: hold the right button (or the Fn substitute) and
// move the mouse. No Windows calls in here, so it can be tested anywhere.
using System;
using System.Collections.Generic;

namespace MagicBridge
{
    public enum MouseMsg { Move, RightDown, RightUp, Wheel, HWheel, Other }

    public enum MouseOutKind { Wheel, HWheel, RightClick }

    public struct MouseOut
    {
        public MouseOutKind Kind;
        public int Amount;
    }

    public class MouseLogic
    {
        const int Threshold = 6;   // pixels before a right press turns into scrolling
        const int PerPixel = 6;    // 120 units = one wheel notch
        const int Step = 40;

        public Settings S;
        bool pressed, scrolling;
        int ax, ay, travel;

        public MouseLogic(Settings s) { S = s; }

        public void Reset()
        {
            pressed = scrolling = false;
            ax = ay = travel = 0;
        }

        // dx/dy: movement since the current pointer position. Returns true to block the
        // original event.
        public bool Process(
            MouseMsg m, int dx, int dy, int wheel, bool fnHeld, List<MouseOut> o)
        {
            int sign = S.ReverseScroll ? -1 : 1;
            switch (m)
            {
                case MouseMsg.RightDown:
                    if (!S.RightDragScroll) return false;
                    Reset();
                    pressed = true;
                    return true;
                case MouseMsg.RightUp:
                    if (!pressed) return false;
                    if (!scrolling) o.Add(new MouseOut { Kind = MouseOutKind.RightClick });
                    Reset();
                    return true;
                case MouseMsg.Wheel:
                case MouseMsg.HWheel:
                    if (!S.ReverseScroll) return false;
                    o.Add(new MouseOut
                    {
                        Kind = m == MouseMsg.Wheel ? MouseOutKind.Wheel : MouseOutKind.HWheel,
                        Amount = -wheel
                    });
                    return true;
                case MouseMsg.Move:
                    if (!pressed && !fnHeld)
                    {
                        ax = ay = 0;
                        return false;
                    }
                    if (pressed && !scrolling)
                    {
                        travel += Math.Abs(dx) + Math.Abs(dy);
                        if (travel < Threshold) return true;
                        scrolling = true;
                    }
                    ax += dx * PerPixel;
                    ay -= dy * PerPixel;
                    if (Math.Abs(ay) >= Step && Math.Abs(ay) >= Math.Abs(ax))
                    {
                        o.Add(new MouseOut { Kind = MouseOutKind.Wheel, Amount = ay * sign });
                        ax = ay = 0;
                    }
                    else if (Math.Abs(ax) >= Step)
                    {
                        o.Add(new MouseOut { Kind = MouseOutKind.HWheel, Amount = ax * sign });
                        ax = ay = 0;
                    }
                    return true;
            }
            return false;
        }
    }
}
