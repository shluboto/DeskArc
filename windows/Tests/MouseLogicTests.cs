// Scrolling by dragging with the right button, and the reversed wheel.
using System.Collections.Generic;
using System.Linq;
using MagicBridge;
using Xunit;

public class MouseLogicTests
{
    readonly Settings settings = new Settings();
    readonly MouseLogic mouse;

    public MouseLogicTests()
    {
        mouse = new MouseLogic(settings);
    }

    // What the mouse logic does with one message: "pass" or "block", then what it sends.
    string Play(MouseMsg message, int x, int y, int wheel, bool fn)
    {
        List<MouseOut> output = new List<MouseOut>();
        bool block = mouse.Process(message, x, y, wheel, fn, output);
        var events = output.Select(item => " " + item.Kind + item.Amount).ToArray();

        return (block ? "block" : "pass") + string.Join("", events);
    }

    [Fact]
    public void OrdinaryMessagesPass()
    {
        Assert.Equal("pass", Play(MouseMsg.Move, 5, 5, 0, false));
        Assert.Equal("pass", Play(MouseMsg.Other, 0, 0, 0, false));
        Assert.Equal("pass", Play(MouseMsg.RightUp, 0, 0, 0, false));
        Assert.Equal("pass", Play(MouseMsg.Wheel, 0, 0, 120, false));
    }

    [Fact]
    public void ARightClickWithASmallMoveIsStillAClick()
    {
        Assert.Equal("block", Play(MouseMsg.RightDown, 0, 0, 0, false));
        Assert.Equal("block", Play(MouseMsg.Move, 1, 2, 0, false));
        Assert.Equal("block RightClick0", Play(MouseMsg.RightUp, 0, 0, 0, false));
    }

    [Fact]
    public void DraggingWithTheRightButtonScrolls()
    {
        Play(MouseMsg.RightDown, 0, 0, 0, false);

        Assert.Equal("block Wheel60", Play(MouseMsg.Move, 0, -10, 0, false));
        Assert.Equal("block HWheel60", Play(MouseMsg.Move, 10, 0, 0, false));
        Assert.Equal("block", Play(MouseMsg.Move, 1, 0, 0, false));
        Assert.Equal("block", Play(MouseMsg.RightUp, 0, 0, 0, false));
    }

    [Fact]
    public void FnReversesTheDrag()
    {
        Play(MouseMsg.RightDown, 0, 0, 0, false);

        Assert.Equal("block Wheel-60", Play(MouseMsg.Move, 0, 10, 0, true));
    }

    [Fact]
    public void ReverseScrollTurnsTheWheelAndTheDragAround()
    {
        settings.ReverseScroll = true;

        Assert.Equal("block Wheel-120", Play(MouseMsg.Wheel, 0, 0, 120, false));
        Assert.Equal("block HWheel-120", Play(MouseMsg.HWheel, 0, 0, 120, false));

        Play(MouseMsg.RightDown, 0, 0, 0, false);

        Assert.Equal("block Wheel60", Play(MouseMsg.Move, 0, 10, 0, true));
    }

    [Fact]
    public void DragScrollingCanBeSwitchedOff()
    {
        settings.RightDragScroll = false;

        Assert.Equal("pass", Play(MouseMsg.RightDown, 0, 0, 0, false));
    }
}
