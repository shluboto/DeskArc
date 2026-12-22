// Bluetooth addresses, taking a device over, and the numeric comparison answer.
using System;
using System.Collections.Generic;
using System.Text;
using MagicBridge;
using Xunit;

public class PairingTests
{
    static readonly Action<string> Quiet = delegate { };
    static readonly Action<int> NoProgress = delegate { };

    [Fact]
    public void AddressesAreReadAndWritten()
    {
        string lines = "4c-57-00-00-00-01 a 80-4a-00-00-00-02\n80-4a-00-00-00-02 b";
        string text = "FAILED 4c-57-00-00-00-01 x 80:4a:00:00:00:02";

        Assert.Equal(0x4C5700000001UL, Address.Parse("4c-57-00-00-00-01"));
        Assert.Equal(
            "4c-57-00-00-00-01 00-00-00-00-00-01",
            Address.Join(new List<ulong> { 0x4C5700000001UL, 1 }));
        Assert.Equal(2, Address.Find(text, false).Count);
        Assert.Equal(2, Address.Find(lines, true).Count);
    }

    [Fact]
    public void ANewDeviceIsPairedOnce()
    {
        FakeRadio radio = new FakeRadio();

        Assert.True(Pairing.Grab(radio, 1, 40, Quiet, NoProgress));
        Assert.True(Pairing.Grab(radio, 1, 40, Quiet, NoProgress));
        Assert.Equal("pair1 ", radio.did);
    }

    [Fact]
    public void ADeviceThatDoesntAnswerIsTriedAgain()
    {
        FakeRadio radio = new FakeRadio();
        radio.gone.Add(1);

        Assert.False(Pairing.Grab(radio, 1, 5, Quiet, NoProgress));
        Assert.Equal("pair1 pair1 pair1 pair1 pair1 ", radio.did);
    }

    [Fact]
    public void AnOldPairingIsReplaced()
    {
        FakeRadio radio = new FakeRadio();
        radio.paired.Add(1);
        radio.shy.Add(1);

        Assert.False(Pairing.Grab(radio, 1, 7, Quiet, NoProgress));
        Assert.Equal("release1 pair1 ", radio.did);
    }

    [Fact]
    public void ANewPairingIsNeverRemoved()
    {
        FakeRadio radio = new FakeRadio();
        radio.shy.Add(1);
        string log = "";

        bool grabbed = Pairing.Grab(
            radio,
            1,
            40,
            delegate(string line) { log += line; },
            NoProgress);

        Assert.False(grabbed);
        Assert.Equal("pair1 ", radio.did);
        Assert.Contains("waiting for it", log);
    }

    [Fact]
    public void TheNumberIsConfirmed()
    {
        byte[] response = Pairing.Confirmation(0x0102, 3, 123456);

        Assert.Equal(48, response.Length);
        Assert.Equal(2, response[0]);
        Assert.Equal(1, response[1]);
        Assert.Equal(3, response[8]);
        Assert.Equal(123456, BitConverter.ToInt32(response, 12));
    }

    [Fact]
    public void OldPinDevicesGetTheirPin()
    {
        byte[] response = Pairing.Confirmation(1, 1, 0);

        Assert.Equal("0000", Encoding.ASCII.GetString(response, 12, 4));
        Assert.Equal(4, response[28]);
    }
}
