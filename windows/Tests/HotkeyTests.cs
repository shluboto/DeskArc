// The switch key: its text, the choices, and which keys aren't allowed.
using System.Linq;
using MagicBridge;
using Xunit;

public class HotkeyTests
{
    [Fact]
    public void F16IsTheDefaultAndF13ToF19AreOffered()
    {
        string[] choices = Hotkey.Choices.Select(hotkey => hotkey.ToString()).ToArray();

        Assert.Equal("F16", Hotkey.Default.ToString());
        Assert.Equal("F13 F14 F15 F16 F17 F18 F19", string.Join(" ", choices));
    }

    [Theory]
    [InlineData("F16")]
    [InlineData("Ctrl+Alt+K")]
    [InlineData("Ctrl+Win+Alt+Shift+Space")]
    [InlineData("Win+Num 5")]
    [InlineData("Ctrl+Page Down")]
    [InlineData("Ctrl+7")]
    [InlineData("F24")]
    [InlineData("Ctrl+Key BA")]
    public void TheTextComesBackTheSame(string text)
    {
        Assert.Equal(text, Hotkey.Parse(text).ToString());
    }

    [Fact]
    public void BrokenTextGivesF16()
    {
        Assert.Equal(Hotkey.Default, Hotkey.Parse("Hyper+X"));
        Assert.Equal(Hotkey.Default, Hotkey.Parse("Ctrl+Nothing"));
        Assert.Equal(Hotkey.Default, Hotkey.Parse(null));
    }

    [Fact]
    public void ModifiersBecomeWindowsValues()
    {
        Assert.Equal(3u, new Hotkey(Hotkey.Ctrl | Hotkey.Alt, 'K').Mods);
        Assert.Equal(15u, new Hotkey(0xFF, 1).Mods);
        Assert.Equal(1, new Hotkey(0, 1).GetHashCode());
    }

    [Fact]
    public void FKeysAndKeysWithModifiersAreAllowed()
    {
        Assert.Null(Hotkey.Parse("F13").Problem());
        Assert.Null(Hotkey.Parse("Ctrl+Alt+K").Problem());
        Assert.Null(Hotkey.Parse("Win+Space").Problem());
        Assert.Null(Hotkey.Parse("Ctrl+Shift+C").Problem());
    }

    [Fact]
    public void APlainKeyIsRefused()
    {
        Assert.Contains("F13-F19", Hotkey.Parse("K").Problem());
        Assert.Contains("F13-F19", Hotkey.Parse("Alt+K").Problem());
        Assert.NotNull(Hotkey.Parse("F5").Problem());
    }

    [Fact]
    public void AModifierAloneIsRefused()
    {
        Assert.Contains("not only", new Hotkey(Hotkey.Ctrl, 0x11).Problem());
        Assert.NotNull(new Hotkey(0, 0).Problem());
    }

    [Fact]
    public void CopyAndPasteStay()
    {
        Assert.Contains("copying", Hotkey.Parse("Ctrl+C").Problem());
        Assert.NotNull(Hotkey.Parse("Ctrl+V").Problem());
    }

    [Fact]
    public void HotkeysAreEqualByValue()
    {
        Assert.True(Hotkey.Parse("F16").Equals(Hotkey.Default));
        Assert.False(Hotkey.Parse("F16").Equals("F16"));
    }
}
