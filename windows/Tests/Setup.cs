// What every test shares: a configuration folder of its own, and one test at a time, because
// Config and Link keep their state in static fields, as the app does.
using System;
using System.IO;
using System.Threading;
using MagicBridge;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]
[assembly: AssemblyFixture(typeof(TestFolder))]

public sealed class TestFolder : IDisposable
{
    public static readonly string Root =
        Path.Combine(Path.GetTempPath(), "mb-" + Guid.NewGuid());

    public TestFolder()
    {
        Directory.CreateDirectory(Root);
        Config.Dir = Path.Combine(Root, "config");
    }

    public void Dispose()
    {
        Directory.Delete(Root, true);
    }

    // A new empty folder inside the test folder.
    public static string Make()
    {
        string folder = Path.Combine(Root, Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);

        return folder;
    }
}

public static class Soon
{
    // Waits up to 10 s for the condition.
    public static bool Holds(Func<bool> condition)
    {
        for (int i = 0; i < 400; i++)
        {
            if (condition()) return true;
            Thread.Sleep(25);
        }

        return false;
    }
}
