// The smallest test runner that does the job.
using System;
using System.IO;
using System.Threading;

static class Check
{
    static int bad, good;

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

    public static string Error(Action a)
    {
        try
        {
            a();
            return "";
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    public static bool Soon(Func<bool> f)
    {
        for (int i = 0; i < 400; i++)
        {
            if (f()) return true;
            Thread.Sleep(25);
        }
        return false;
    }

    static int Main(string[] a)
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
            if (a.Length == 3)
            {
                LinkTests.Run(a[0], int.Parse(a[1]), a[2]);
                SwitcherTests.Run(a[0], int.Parse(a[1]));
            }
        }
        catch (Exception e)
        {
            bad++;
            Console.WriteLine("FAIL  " + e);
        }
        Directory.Delete(dir, true);
        Console.WriteLine("Windows code: " + good + " checks passed, " + bad + " failed");
        Console.Out.Flush();
        return bad == 0 ? 0 : 1;
    }
}
