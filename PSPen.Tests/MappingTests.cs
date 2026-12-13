using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class MappingTests
{
    readonly List<Signal> events = [];
    static readonly Vector2 center = new(200, 200), screen = new(800, 500);
    readonly Profile profile = new();
    readonly Gestures pen;
    public MappingTests() => pen = new(profile, events.Add);

    void Tap(long time, bool side = false)
    {
        pen.Begin(center, time, side, screen);
        pen.Finish(center, time + 50, side);
    }

    [Fact]
    public void TapWaitsForDoubleWindow()
    {
        Tap(0);
        pen.Advance(289);
        Assert.Empty(events);
        pen.Advance(290);
        Assert.Equal(Control.Cross, Assert.Single(events).Control);
    }

    [Fact]
    public void DoubleTapReplacesBothSingles()
    {
        Tap(0); Tap(120); pen.Advance(1000);
        Assert.Equal(Control.Square, Assert.Single(events).Control);
    }

    [Fact]
    public void DisableDoubleForInstantTaps()
    {
        profile.Bindings[Gesture.DoubleTap] = Control.Off;
        profile.Bindings[Gesture.Tap] = Control.R1;
        Tap(0);
        Assert.Equal(Control.R1, Assert.Single(events).Control);
    }

    [Fact]
    public void HoldIsNotRepeated()
    {
        pen.Begin(center, 0, false, screen);
        pen.Advance(460); pen.Advance(1000);
        pen.Finish(center, 1250, false); pen.Advance(2000);
        Assert.Equal(Control.Circle, Assert.Single(events).Control);
    }

    [Fact]
    public void SideButtonIsLatched()
    {
        Tap(0, true);
        pen.Begin(center, 100, true, screen);
        pen.Move(center + new Vector2(100, 0), 120, false);
        pen.Cancel();
        Assert.Equal([Control.Triangle, Control.RightStick, Control.RightStick], events.Select(e => e.Control));
        Assert.True(events.Last().Cancel);
    }

    [Theory]
    [InlineData(0, 60, Control.Down)]
    [InlineData(0, -60, Control.Up)]
    [InlineData(-60, 0, Control.Left)]
    [InlineData(60, 0, Control.Right)]
    public void EdgeSwipeOnlyOnce(int x, int y, Control key)
    {
        Vector2 start = new(200, 36);
        pen.Begin(start, 0, false, screen);
        pen.Move(start + new Vector2(x, y), 30, false);
        pen.Finish(start, 80, false);
        Assert.Equal(key, Assert.Single(events).Control);
    }

    [Fact]
    public void CanceledTapNeverFires()
    {
        Tap(0); pen.Cancel(); pen.Advance(2000);
        Assert.Empty(events);
    }

    [Fact]
    public void StickVectorRespectsTravelAndInversion()
    {
        Assert.Equal(Vector2.Zero, profile.Analog(new(3, 4)));
        Assert.Equal(.5f, profile.Analog(new(50, 0)).X, 4);
        profile.InvertY = true;
        profile.Sensitivity = 200;
        Assert.Equal(-1f, profile.Analog(new(0, 50)).Y, 4);
        Assert.Equal(1f, profile.Analog(new(300, 400)).Length(), 4);
    }

    [Fact]
    public void MovementKeepsDeflectionUntilLift()
    {
        pen.Begin(center, 0, false, screen);
        pen.Move(center + new Vector2(90, 0), 50, false);
        pen.Advance(2000);
        Assert.Equal(Vector2.UnitX, Assert.Single(events).Deflection);
        pen.Finish(center, 2100, false);
        Assert.True(events.Last().End);
        Assert.False(events.Last().Cancel);
    }

    [Fact]
    public void DragBoundToButtonFiresOnce()
    {
        profile.Bindings[Gesture.Drag] = Control.R2;
        pen.Begin(center, 0, false, screen);
        pen.Move(center + new Vector2(20, 0), 50, false);
        pen.Move(center + new Vector2(40, 0), 100, false);
        pen.Finish(center, 500, false);
        Assert.Equal(Control.R2, Assert.Single(events).Control);
    }

    [Fact]
    public void StickClickUsesTwoPressesAtCalibratedCenter()
    {
        var target = new Calibration { Width = 1000, Height = 500 };
        var trace = new List<Touch>();
        var output = new Controller(target, trace.Add);
        output.Press(Control.L3);
        Assert.Empty(trace);
        target.Place(Control.LeftStick, center);
        output.Press(Control.L3);
        Assert.Equal([Phase.Down, Phase.Up, Phase.Down, Phase.Up], trace.Select(t => t.Phase));
        Assert.All(trace, t => Assert.Equal(center, t.Position));
    }

    [Fact]
    public void ProfileRoundTripAndRecovery()
    {
        var bank = new Profiles();
        bank.Items["Second"] = new() { InvertY = true };
        bank.Selected = "Second";
        bank.Active.Bindings[Gesture.Drag] = Control.RightStick;
        bank.Active.Shortcuts[0] = Control.Off;
        var copy = Profiles.Decode(bank.Encode());
        Assert.True(copy.Active.InvertY);
        Assert.Equal(Control.RightStick, copy.Active.Bindings[Gesture.Drag]);
        Assert.Equal(Control.Off, copy.Active.Shortcuts[0]);
        Assert.Equal("Stellaris", Profiles.Decode("bad data").Selected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StickDownOnceThenReleaseOrCancel(bool cancel)
    {
        Calibration map = new() { Width = 1000, Height = 500, Rotation = 1 };
        Assert.False(map.Matches(1000, 500, 3));
        Assert.False(map.Matches(1000, 500, 1, "0,60,1000,460"));
        map.Place(Control.LeftStick, center);
        Assert.Equal(.2f, map.Targets[Control.LeftStick].X);
        Assert.False(map.SetRadius(Control.LeftStick, center));
        Assert.True(map.SetRadius(Control.LeftStick, new(250, 200)));
        var trace = new List<Touch>();
        var controller = new Controller(map, trace.Add);
        controller.Drag(Control.LeftStick, Vector2.UnitX);
        controller.Drag(Control.LeftStick, Vector2.UnitY);
        controller.Release(cancel); controller.Release();
        Assert.Single(trace, t => t.Phase == Phase.Down);
        Assert.Equal(new Vector2(250, 200), trace[1].Position);
        Assert.Equal(cancel ? Phase.Cancel : Phase.Up, trace.Last().Phase);
        if (!cancel) Assert.Equal(center, trace.Last().Position);
    }
}
