// The settings file, the sealed key, and taking over a MagicBridge setup.
using System;
using System.IO;
using System.Linq;
using DeskArc;
using Xunit;

public class ConfigTests
{
    readonly string folder = TestFolder.Make();

    public ConfigTests()
    {
        Config.Dir = Path.Combine(folder, "config");
        Config.Mac = "";
        Config.MacKey = new byte[0];
        Config.Devices = "";
    }

    string SettingsFile() { return Path.Combine(Config.Dir, "settings.ini"); }

    [Fact]
    public void WithoutAFileTheDefaultsApply()
    {
        Settings settings = Config.Load();

        Assert.True(settings.Enabled);
        Assert.Equal(CmdMode.Ctrl, settings.Cmd);
        Assert.Empty(Config.MacKey);
    }

    [Fact]
    public void SettingsComeBackAndTheKeyIsSealed()
    {
        byte[] key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        Settings settings = Config.Load();
        settings.Enabled = false;
        settings.ReverseScroll = true;
        settings.SwitchKey = "Ctrl+F12";
        settings.Fn = FnKey.CapsLock;
        settings.Cmd = CmdMode.Windows;
        Config.Mac = "192.0.2.7";
        Config.MacKey = key;
        Config.Devices = "4c-57-00-00-00-01";
        Config.Save(settings);
        Config.Devices = "";
        Config.Mac = "";
        Config.MacKey = new byte[0];
        File.AppendAllText(SettingsFile(), "nonsense\nOldSetting=1\nCmd=What\n");

        settings = Config.Load();

        Assert.DoesNotContain(Convert.ToBase64String(key), File.ReadAllText(SettingsFile()));
        Assert.Equal("4c-57-00-00-00-01", Config.Devices);
        Assert.False(settings.Enabled);
        Assert.True(settings.ReverseScroll);
        Assert.Equal("Ctrl+F12", settings.SwitchKey);
        Assert.Equal("192.0.2.7", Config.Mac);
        Assert.Equal(key, Config.MacKey);
    }

    [Fact]
    public void HiddenSettingsBehaveLikeAMac()
    {
        Settings settings = Config.Load();
        settings.Fn = FnKey.CapsLock;
        settings.Cmd = CmdMode.Windows;
        Config.Save(settings);

        settings = Config.Load();

        Assert.Equal(FnKey.RightCommand, settings.Fn);
        Assert.Equal(CmdMode.Ctrl, settings.Cmd);
    }

    [Fact]
    public void ABrokenKeyIsIgnored()
    {
        Config.Save(Config.Load());
        File.WriteAllText(SettingsFile(), "Mac=192.0.2.7\nMacKey=broken\n");

        Config.Load();

        Assert.Equal("192.0.2.7", Config.Mac);
        Assert.Empty(Config.MacKey);
    }

    [Fact]
    public void MagicBridgesSettingsAreTakenOver()
    {
        string old = Path.Combine(folder, "MagicBridge");
        string now = Path.Combine(folder, "DeskArc");
        Config.TakeOver(old, now);
        Assert.False(Directory.Exists(now));

        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "settings.ini"), "Enabled=False");
        Config.TakeOver(old, now);

        Assert.Equal("Enabled=False", File.ReadAllText(Path.Combine(now, "settings.ini")));
        Assert.False(Directory.Exists(old));
    }

    [Fact]
    public void AnExistingSetupStays()
    {
        string old = Path.Combine(folder, "MagicBridge");
        string now = Path.Combine(folder, "DeskArc");
        Directory.CreateDirectory(old);
        Directory.CreateDirectory(now);

        Config.TakeOver(old, now);

        Assert.True(Directory.Exists(old));
    }
}
