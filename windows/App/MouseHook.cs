// MagicBridge - the mouse hook. Windows waits for its answer on every mouse movement and
// drops a hook that is slow, so it has a thread of its own and sends nothing itself: Windows
// can deliver the next movement while SendInput still runs, and a second SendInput inside the
// first one can hang for ever.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MagicBridge
{
    class MouseHook
    {
        readonly Native.HookProc proc;
        readonly MouseLogic logic;
        readonly MouseQueue queue = new MouseQueue();
        readonly Func<bool> fnHeld;
        SynchronizationContext thread;
        IntPtr hook;
        bool logged;

        public bool Installed { get { return hook != IntPtr.Zero; } }

        // when Windows last called the hook, in Environment.TickCount
        public volatile int LastEvent;

        public MouseHook(Settings settings, Func<bool> fnHeld)
        {
            this.fnHeld = fnHeld;
            logic = new MouseLogic(settings);
            proc = OnMouse;
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                Start("mouse hook", delegate { Listen(ready); });
                ready.WaitOne();
            }

            Start("mouse output", Send);
        }

        static void Start(string name, ThreadStart run)
        {
            Thread started = new Thread(run);
            started.Name = name;
            started.IsBackground = true;
            started.Start();
        }

        // A hook needs a message loop on the thread that installed it.
        void Listen(ManualResetEvent ready)
        {
            thread = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(thread);
            ready.Set();
            Application.Run();
        }

        void Send()
        {
            while (true) Native.SendMouse(queue.Take());
        }

        // Installs or removes the hook; fresh also replaces one that is there.
        public void Set(bool want, bool fresh)
        {
            thread.Post(delegate { Change(want, fresh); }, null);
        }

        // Forgets a pressed button, such as one that went to the Mac with the mouse.
        public void Reset()
        {
            thread.Post(delegate { logic.Reset(); }, null);
        }

        void Change(bool want, bool fresh)
        {
            if (hook != IntPtr.Zero && (!want || fresh))
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
                logic.Reset();
            }

            if (want && hook == IntPtr.Zero)
            {
                hook = Native.SetWindowsHookEx(14, proc, Native.GetModuleHandle(null), 0);
                LastEvent = Environment.TickCount;
            }
        }

        IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            LastEvent = Environment.TickCount;
            if (code == 0)
            {
                Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam,
                    typeof(Native.MSLLHOOKSTRUCT));
                bool injected = (info.flags & 1) != 0;
                if (!injected && Remap(wParam.ToInt32(), info)) return new IntPtr(1);
            }

            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        // Hands a mouse event to the scrolling logic and queues what it answers. True to
        // block the event.
        bool Remap(int id, Native.MSLLHOOKSTRUCT info)
        {
            int dx = 0;
            int dy = 0;
            MouseMsg message = MessageOf(id);
            if (message == MouseMsg.Move)
            {
                Native.POINT cursor = Native.CursorInPixels();
                dx = info.x - cursor.x;
                dy = info.y - cursor.y;
            }

            List<MouseOut> output = new List<MouseOut>();
            short wheel = (short)(info.mouseData >> 16);
            bool block = logic.Process(message, dx, dy, wheel, fnHeld(), output);
            if (output.Count > 0) queue.Add(output);
            if (block && message == MouseMsg.Move) LogFirst(dx, dy);

            return block;
        }

        // The first movement that scrolls goes in the log once, so a diagnosis report shows
        // whether the distances are right with this screen's scaling.
        void LogFirst(int dx, int dy)
        {
            if (logged) return;

            logged = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Switcher.Log("scrolling with the button: first movement " + dx + ", " + dy);
            });
        }

        static MouseMsg MessageOf(int id)
        {
            return id == 0x200 ? MouseMsg.Move
                : id == 0x204 ? MouseMsg.RightDown
                : id == 0x205 ? MouseMsg.RightUp
                : id == 0x20A ? MouseMsg.Wheel
                : id == 0x20E ? MouseMsg.HWheel
                : MouseMsg.Other;
        }
    }
}
