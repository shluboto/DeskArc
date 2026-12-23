// Every place that names the version names the same one, so a release can't ship half
// updated. Switcher.Version is the one the others follow.
using System.IO;
using MagicBridge;
using Xunit;

public class VersionTests
{
    // The repository, found from where the tests run.
    static string Repository()
    {
        DirectoryInfo folder = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AGENTS.md")))
            folder = folder.Parent;

        return folder.FullName;
    }

    [Theory]
    [InlineData("windows/App/App.cs", "AssemblyVersion(\"{0}.0\")")]
    [InlineData("windows/Setup/Setup.cs", "AssemblyVersion(\"{0}.0\")")]
    [InlineData("windows/Setup/Setup.cs", "Version = \"{0}\"")]
    [InlineData("mac/Sources/MagicBridgeCore/Bridge.swift", "appVersion = \"{0}\"")]
    [InlineData("mac/App/Info.plist", "ShortVersionString</key><string>{0}<")]
    [InlineData("mac/App/Info.plist", "BundleVersion</key><string>{0}<")]
    [InlineData("CHANGELOG.md", "\n## {0}\n")]
    public void TheFileNamesTheSameVersion(string file, string pattern)
    {
        string text = File.ReadAllText(Path.Combine(Repository(), file));

        Assert.Contains(string.Format(pattern, Switcher.Version), text);
    }
}
