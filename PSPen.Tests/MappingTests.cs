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
    public void ShortEdgeStrokeNeverBecomesAHoldOrTap()
    {
        var start = new Vector2(70, 180);
        pen.Begin(start, 0, false, screen);
        pen.Move(start + new Vector2(12, 0), 30, false);
        pen.Advance(600);
        pen.Finish(start, 700, false);
        pen.Advance(1200);
        Assert.Empty(events);
    }

    [Theory]
    [InlineData(70, 200, 21, 0, Control.Right)]
    [InlineData(730, 200, -21, 0, Control.Left)]
    [InlineData(400, 70, 0, 21, Control.Down)]
    [InlineData(400, 430, 0, -21, Control.Up)]
    public void EdgeSwipeWorksOnLiftWithLargeStickDeadZone(float x, float y, float dx, float dy, Control target)
    {
        profile.DeadZone = 32;
        var start = new Vector2(x, y);
        pen.Begin(start, 0, false, screen);
        pen.Finish(start + new Vector2(dx, dy), 50, false);
        Assert.Equal(target, Assert.Single(events).Control);
    }

    [Fact]
    public void WiderZonePreservesOrdinaryTapsAndSideDrags()
    {
        var start = new Vector2(70, 230);
        pen.Begin(start, 0, false, screen);
        pen.Finish(start, 30, false);
        pen.Advance(400);
        pen.Begin(start, 500, true, screen);
        pen.Move(start + new Vector2(50, 0), 520, true);
        Assert.Equal([Control.Cross, Control.RightStick], events.Select(e => e.Control));
    }

    [Fact]
    public void LegacyProfileGetsVisibleZonesAndNewSettingsRoundTrip()
    {
        var bank = Profiles.Decode("""{"Selected":"Game","Items":{"Game":{}}}""");
        Assert.Equal("Game", bank.Selected);
        Assert.True(bank.Active.ShowSwipeZones);
        Assert.Equal(96, bank.Active.SwipeWidth);
        bank.Active.SwipeWidth = 48;
        bank.Active.ShowSwipeZones = false;
        var saved = Profiles.Decode(bank.Encode());
        Assert.False(saved.Active.ShowSwipeZones);
        Assert.False(saved.Active.InSwipeZone(new(70, 230), screen));
        Assert.True(saved.Active.InSwipeZone(new(48, 230), screen));
    }

    [Fact]
    public void SwipePressesCalibratedTargetExactlyOnce()
    {
        Calibration map = new() { Width = 2960, Height = 1848 };
        Vector2 dpadUp = new(346, 870);
        map.Place(Control.Up, dpadUp);
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        var gestures = new Gestures(profile, signal => controller.Press(signal.Control));
        gestures.Begin(new(72, 200), 0, false, screen);
        gestures.Move(new(72, 165), 30, false);
        gestures.Finish(new(72, 135), 60, false);
        Assert.Equal([Phase.Down, Phase.Up], touches.Select(t => t.Phase));
        Assert.All(touches, t => Assert.True(Vector2.Distance(dpadUp, t.Position) < .001f));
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
