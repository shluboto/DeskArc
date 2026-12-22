// The Mac's real connection and switching code as a test server (mac/Sources/TestServer),
// for the tests that run the Windows code against it. Needs a Mac with Xcode: it is built
// with swift build, or taken from MAGICBRIDGE_TEST_SERVER. It measures which Mac code these
// tests reach, next to what swift test measures (mac/.build/.../codecov), and CI counts both.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using Xunit;

public sealed class MacServer : IDisposable
{
    public readonly string Folder = TestFolder.Make();
    public readonly string Log;
    public readonly int Port = FreePort();
    readonly Process process;
    // Where the server writes its coverage; null for a server given from outside.
    string coverage;

    public MacServer()
    {
        Log = Path.Combine(TestFolder.Make(), "server.log");
        Assert.SkipUnless(
            OperatingSystem.IsMacOS(),
            "the Mac test server needs a Mac");

        // The server writes straight into the file, so a test sees each line the moment the
        // server has written it.
        ProcessStartInfo start = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("exec \"$0\" \"$1\" \"$2\" > \"$3\"");
        start.ArgumentList.Add(Program());
        start.ArgumentList.Add(Folder);
        start.ArgumentList.Add(Port.ToString());
        start.ArgumentList.Add(Log);
        if (coverage != null)
        {
            string file = Path.Combine(coverage, "TestServer-%p.profraw");
            start.Environment["LLVM_PROFILE_FILE"] = file;
        }

        process = Process.Start(start);

        bool ready = Soon.Holds(
            () => File.Exists(Log) && File.ReadAllText(Log).Contains("ready"));
        Assert.True(ready, "the Mac test server didn't start");
    }

    // The server writes its coverage only when it ends by itself, which the quit file asks.
    public void Dispose()
    {
        File.WriteAllText(Path.Combine(Folder, "quit"), "");
        if (!process.WaitForExit(5000)) process.Kill();
        process.Dispose();
    }

    // A port nobody listens on at the moment.
    public static int FreePort()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    string Program()
    {
        string given = Environment.GetEnvironmentVariable("MAGICBRIDGE_TEST_SERVER");
        if (!string.IsNullOrEmpty(given)) return given;

        const string build = "build --product TestServer --enable-code-coverage";
        string package = Package();
        Swift(package, build);
        string folder = Swift(package, build + " --show-bin-path").Trim();
        coverage = Path.Combine(folder, "codecov");
        Directory.CreateDirectory(coverage);

        return Path.Combine(folder, "TestServer");
    }

    // The Swift package in mac/, found from where the tests run.
    static string Package()
    {
        DirectoryInfo folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "mac", "Package.swift")))
            folder = folder.Parent;

        return Path.Combine(folder.FullName, "mac");
    }

    static string Swift(string package, string arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo(
            "swift",
            arguments + " --package-path \"" + package + "\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using (Process swift = Process.Start(start))
        {
            string output = swift.StandardOutput.ReadToEnd();
            string errors = swift.StandardError.ReadToEnd();
            swift.WaitForExit();
            Assert.True(swift.ExitCode == 0, "swift " + arguments + " failed:\n" + errors);

            return output;
        }
    }
}
