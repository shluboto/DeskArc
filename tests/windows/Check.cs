// The smallest test runner that does the job.
using System;
using System.IO;
using System.Threading;

static class Check
{
    static int bad;
    static int good;

    public static void Is(string what, bool ok)
    {
        lock (typeof(Check))
        {
            if (ok)
            {
                good++;
            }
            else
            {
                bad++;
                Console.WriteLine("FAIL  " + what);
            }
        }
    }

    public static void Same(string what, object got, object want)
    {
        Is(what + "\n        got  " + got + "\n        want " + want, Equals(got, want));
    }

    public static string Error(Action action)
    {
        try
        {
            action();
            return "";
        }
        catch (Exception error)
        {
            return error.Message;
        }
    }

    // Waits up to 10 s for the condition.
    public static bool Soon(Func<bool> condition)
    {
        for (int i = 0; i < 400; i++)
        {
            if (condition()) return true;
            Thread.Sleep(25);
        }

        return false;
    }

    // args: the Mac test server's data folder, its port and its log, for the connection
    // tests; without them only the logic is tested.
    static int Main(string[] args)
    {
        string dir = Path.Combine(Path.GetTempPath(), "mb-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        MagicBridge.Config.Dir = Path.Combine(dir, "config");
        try
        {
            EngineTests.Run();
            MouseTests.Run();
            RepairWatchTests.Run();
            ConfigTests.Run(dir);
            PairingTests.Run();
            ReleaseTests.Run();
            HotkeyTests.Run();
            if (args.Length == 3)
            {
                LinkTests.Run(args[0], int.Parse(args[1]), args[2]);
                SwitcherTests.Run(args[0], int.Parse(args[1]));
            }
        }
        catch (Exception error)
        {
            bad++;
            Console.WriteLine("FAIL  " + error);
        }

        Directory.Delete(dir, true);
        Console.WriteLine("Windows code: " + good + " checks passed, " + bad + " failed");
        Console.Out.Flush();

        return bad == 0 ? 0 : 1;
    }
}
