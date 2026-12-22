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

        public Settings Settings;
        bool pressed;
        bool scrolling;
        int scrollX;
        int scrollY;
        int travel;

        public MouseLogic(Settings settings) { Settings = settings; }

        public void Reset()
        {
            pressed = false;
            scrolling = false;
            scrollX = 0;
            scrollY = 0;
            travel = 0;
        }

        // dx/dy: movement since the current pointer position. Returns true to block the
        // original event.
        public bool Process(
            MouseMsg message,
            int dx,
            int dy,
            int wheel,
            bool fnHeld,
            List<MouseOut> output)
        {
            switch (message)
            {
                case MouseMsg.RightDown:
                    if (!Settings.RightDragScroll) return false;
                    Reset();
                    pressed = true;
                    return true;
                case MouseMsg.RightUp:
                    if (!pressed) return false;
                    if (!scrolling) Add(output, MouseOutKind.RightClick, 0);
                    Reset();
                    return true;
                case MouseMsg.Wheel:
                case MouseMsg.HWheel:
                    if (!Settings.ReverseScroll) return false;
                    MouseOutKind kind = message == MouseMsg.Wheel
                        ? MouseOutKind.Wheel
                        : MouseOutKind.HWheel;
                    Add(output, kind, -wheel);
                    return true;
                case MouseMsg.Move:
                    return Move(dx, dy, fnHeld, output);
            }

            return false;
        }

        // Scrolls by the movement while the right button or Fn is held.
        bool Move(int dx, int dy, bool fnHeld, List<MouseOut> output)
        {
            if (!pressed && !fnHeld)
            {
                scrollX = 0;
                scrollY = 0;
                return false;
            }

            if (pressed && !scrolling)
            {
                travel += Math.Abs(dx) + Math.Abs(dy);
                if (travel < Threshold) return true;
                scrolling = true;
            }

            int sign = Settings.ReverseScroll ? -1 : 1;
            scrollX += dx * PerPixel;
            scrollY -= dy * PerPixel;
            if (Math.Abs(scrollY) >= Step && Math.Abs(scrollY) >= Math.Abs(scrollX))
            {
                Add(output, MouseOutKind.Wheel, scrollY * sign);
                scrollX = 0;
                scrollY = 0;
            }
            else if (Math.Abs(scrollX) >= Step)
            {
                Add(output, MouseOutKind.HWheel, scrollX * sign);
                scrollX = 0;
                scrollY = 0;
            }

            return true;
        }

        static void Add(List<MouseOut> output, MouseOutKind kind, int amount)
        {
            output.Add(new MouseOut { Kind = kind, Amount = amount });
        }
    }
}
