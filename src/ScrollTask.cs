// MagicBridge - the scheduled task that repairs the scroll driver setting with admin
// rights. Uses Windows' Task Scheduler interface; shared by the app and the installer.
using System;
using System.Reflection;

namespace MagicBridge
{
    public static class ScrollTask
    {
        public const string Name = "MagicBridge mouse repair";

        static object Call(object target, string name, params object[] args)
        {
            try
            {
                return target.GetType().InvokeMember(
                    name,
                    BindingFlags.InvokeMethod,
                    null,
                    target,
                    args);
            }
            catch (TargetInvocationException error)
            {
                throw error.InnerException ?? error;
            }
        }

        static object Folder()
        {
            object service = Activator.CreateInstance(
                Type.GetTypeFromProgID("Schedule.Service", true));
            Call(service, "Connect");

            return Call(service, "GetFolder", "\\");
        }

        static object Get(object target, string name)
        {
            return target.GetType().InvokeMember(
                name,
                BindingFlags.GetProperty,
                null,
                target,
                null);
        }

        public static bool Exists()
        {
            try
            {
                return Call(Folder(), "GetTask", Name) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void Run()
        {
            Call(Call(Folder(), "GetTask", Name), "Run", new object[] { null });
        }

        // Runs the task and waits until it has finished, up to ms. False when it isn't
        // there or takes too long.
        public static bool RunAndWait(int ms)
        {
            try
            {
                // Done once it ran: seen running, or a newer last run time. Right after
                // Run it may still be queued (not yet running).
                object task = Call(Folder(), "GetTask", Name);
                object before = Get(task, "LastRunTime");
                bool ran = false;
                Call(task, "Run", new object[] { null });
                for (int waited = 0; waited < ms; waited += 100)
                {
                    System.Threading.Thread.Sleep(100);
                    task = Call(Folder(), "GetTask", Name);
                    bool running = (int)Get(task, "State") == 4; // 4 = running
                    ran |= running || !Equals(Get(task, "LastRunTime"), before);
                    if (ran && !running) return true;
                }
            }
            catch (Exception) { }

            return false;
        }

        public static void Delete(string name)
        {
            try
            {
                Call(Folder(), "DeleteTask", name, 0);
            }
            catch (Exception) { }
        }

        // Runs as SYSTEM. Signed-in users may start the task but not change it.
        public static void Create(string exe, string args)
        {
            string xml = "<Task version=\"1.2\" "
                + "xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + "<Principals><Principal id=\"A\"><UserId>S-1-5-18</UserId>"
                + "<RunLevel>HighestAvailable</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>"
                + "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
                + "<ExecutionTimeLimit>PT2M</ExecutionTimeLimit></Settings>"
                + "<Actions Context=\"A\"><Exec><Command>"
                + System.Security.SecurityElement.Escape(exe)
                + "</Command><Arguments>" + args + "</Arguments></Exec></Actions></Task>";

            Call(
                Folder(),
                "RegisterTask",
                Name,
                xml,
                6,
                "SYSTEM",
                null,
                5,
                "D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;AU)");
        }
    }
}
