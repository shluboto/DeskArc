// Reading a release's version file and checking what it fetches.
using System;
using System.IO;
using System.Text;
using MagicBridge;
using Xunit;

public class UpdateTests
{
    const string Abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    static readonly byte[] AbcBytes = Encoding.ASCII.GetBytes("abc");
    static readonly Release ParsedRelease = Release.Parse(
        "2.10.0\r\n" + Abc.ToUpper() + "  a.exe\n" + Abc.Replace('b', 'c') + " b.exe\n");

    [Fact]
    public void OnlyANewerVersionIsOffered()
    {
        Assert.True(ParsedRelease.NewerThan("2.9.1"));
        Assert.False(ParsedRelease.NewerThan("2.10.0"));
        Assert.False(ParsedRelease.NewerThan("3.0.0"));
    }

    [Fact]
    public void AFileIsFetchedFromTheRelease()
    {
        string asked = "";

        byte[] fetched = ParsedRelease.Fetch("a.exe", delegate(string url)
        {
            asked = url;

            return AbcBytes;
        });

        Assert.Same(AbcBytes, fetched);
        Assert.Equal(
            "https://github.com/shluboto/MagicBridge/releases/download/v2.10.0/a.exe",
            asked);
    }

    [Fact]
    public void ADamagedOrMissingFileIsRefused()
    {
        Exception damaged = Record.Exception(
            delegate { ParsedRelease.Fetch("b.exe", delegate { return AbcBytes; }); });
        Exception missing = Record.Exception(
            delegate { ParsedRelease.Fetch("c.exe", delegate { return AbcBytes; }); });

        Assert.Contains("damaged", damaged.Message);
        Assert.Contains("missing", missing.Message);
    }

    [Fact]
    public void APageThatIsNoVersionFileIsRefused()
    {
        Exception error = Record.Exception(delegate { Release.Parse("<html>"); });

        Assert.Contains("can't be read", error.Message);
    }

    [Fact]
    public void ADownloadReadsTheWholeFile()
    {
        string path = Path.Combine(TestFolder.Make(), "abc");
        File.WriteAllText(path, "abc");

        byte[] downloaded = Release.Download(new Uri(path).AbsoluteUri);

        Assert.Equal(AbcBytes, downloaded);
    }
}
