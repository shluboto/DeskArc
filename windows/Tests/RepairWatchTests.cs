// What the scroll repair reports, and when it asks for a click.
using System;
using MagicBridge;
using Xunit;

public class RepairWatchTests
{
    // connected(ms, calls): whether the mouse is there ms after the repair began, after the
    // PC called it back that often. Returns the result and how often it asked for a click.
    static string Repair(
        Func<int, int, bool> connected,
        Func<int, bool> switching = null,
        Func<int, bool> paired = null)
    {
        int elapsed = 0;
        int asked = 0;
        int calls = 0;

        string result = RepairWatch.Run(
            () => paired == null || paired(elapsed),
            () => connected(elapsed, calls),
            () => switching != null && switching(elapsed),
            ms => elapsed += ms,
            () => calls++,
            () => asked++);

        return result + "|asked " + asked;
    }

    [Fact]
    public void TheMouseStaysConnected()
    {
        Assert.Equal("mouse stayed connected|asked 0", Repair((ms, calls) => true));
    }

    [Fact]
    public void CallingTheMouseBackBringsItBack()
    {
        Assert.Equal(
            "mouse reconnected after 0.5 s, called back 1x|asked 0",
            Repair((ms, calls) => ms < 4000 || calls > 0));
        Assert.Equal(
            "mouse reconnected after 3 s, called back 2x|asked 0",
            Repair((ms, calls) => ms < 4000 || calls > 1));
    }

    [Fact]
    public void AMouseThatStaysAwayIsAskedForAClick()
    {
        Assert.Equal(
            "mouse reconnected after 4 s, called back 2x, asked for a click|asked 1",
            Repair((ms, calls) => ms < 4000 || ms >= 8000));
        Assert.Equal(
            "mouse reconnected after 20 s, called back 2x, asked for a click|asked 1",
            Repair((ms, calls) => ms < 4000 || ms >= 24000));
        Assert.Equal("mouse not back after 180 s|asked 1", Repair((ms, calls) => false));
    }

    [Fact]
    public void ASwitchStopsTheRepair()
    {
        const string stopped = "stopped, the mouse is moving to the other computer|asked 0";

        Assert.Equal(stopped, Repair((ms, calls) => true, ms => ms > 1000));
        Assert.Equal(stopped, Repair((ms, calls) => false, null, ms => ms < 1000));
    }
}
