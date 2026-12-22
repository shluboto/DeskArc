// What waits between the mouse hook and the thread that sends it.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MagicBridge;
using Xunit;

public class MouseQueueTests
{
    readonly MouseQueue queue = new MouseQueue();

    static MouseOut Out(MouseOutKind kind, int amount)
    {
        return new MouseOut { Kind = kind, Amount = amount };
    }

    string Taken()
    {
        return string.Join(" ", queue.Take().Select(item => item.Kind + ":" + item.Amount));
    }

    [Fact]
    public void ScrollStepsThatPileUpBecomeOne()
    {
        queue.Add(new List<MouseOut> { Out(MouseOutKind.Wheel, 60) });
        queue.Add(new List<MouseOut> { Out(MouseOutKind.Wheel, 42) });
        queue.Add(new List<MouseOut> { Out(MouseOutKind.Wheel, -12) });

        Assert.Equal("Wheel:90", Taken());
    }

    [Fact]
    public void DirectionsAndClicksKeepTheirOrder()
    {
        queue.Add(new List<MouseOut>
        {
            Out(MouseOutKind.Wheel, 60),
            Out(MouseOutKind.HWheel, 42),
            Out(MouseOutKind.Wheel, 60),
            Out(MouseOutKind.RightClick, 0),
            Out(MouseOutKind.RightClick, 0),
        });

        Assert.Equal("Wheel:60 HWheel:42 Wheel:60 RightClick:0 RightClick:0", Taken());
    }

    [Fact]
    public async Task TakingWaitsUntilSomethingIsThere()
    {
        Task<string> taking = Task.Run(Taken, TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(taking.IsCompleted);

        queue.Add(new List<MouseOut> { Out(MouseOutKind.Wheel, 60) });

        Assert.Equal("Wheel:60", await taking);
    }
}
