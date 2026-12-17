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
    public void RepairIncludesNearbyMissesAndPreservesOtherTargetsUntilSaved()
    {
        var saved = new Calibration { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "full" };
        saved.Place(Control.LeftStick, new(2820, 104));
        saved.SetRadius(Control.LeftStick, new(2900, 104));
        saved.Place(Control.RightStick, new(2835, 101));
        saved.Place(Control.Square, new(2833, 102));
        saved.Place(Control.Triangle, new(2834, 107));
        saved.Place(Control.Up, new(2832, 109));
        saved.Place(Control.Down, new(2825, 108));
        saved.Place(Control.Left, new(2829, 108));
        saved.Place(Control.Right, new(2826, 107));
        saved.Place(Control.Cross, new(2722, 219));
        saved.Place(Control.Circle, new(2805, 171));
        saved.Place(Control.L1, new(315, 727));
        saved.Place(Control.R1, new(2679, 736));
        saved.Place(Control.L2, new(133, 631));
        saved.Place(Control.R2, new(2824, 626));
        saved.Place(Control.Options, new(1632, 1707));
        saved.Place(Control.Touchpad, new(1476, 384));

        var draft = saved.Copy();
        Assert.True(draft.Matches(2960, 1848, 1, "full"));
        Assert.True(draft.Overlaps(Control.Cross, new(2830, 100)));
        var bad = draft.SuspectTargets();
        Assert.Equal(10, bad.Length);
        Assert.Contains(Control.Cross, bad);
        Assert.Contains(Control.Circle, bad);
        for (int i = 0; i < bad.Length; i++) draft.Place(bad[i], new(200 + i * 230, 1200));
        draft.SetRadius(Control.LeftStick, new(320, 1200));
        Assert.Empty(draft.SuspectTargets());
        Assert.Equal(10, saved.SuspectTargets().Length);
        Assert.NotEqual(saved.Radii[Control.LeftStick], draft.Radii[Control.LeftStick]);
        Assert.Equal(saved.Position(Control.Options), draft.Position(Control.Options));

        saved.WindowFrame = "0,0,2960,1848";
        var repaired = TabletLayout.Repair(saved, 1.75f)!;
        Assert.Empty(repaired.SuspectTargets());
        Assert.Equal(16, repaired.Targets.Count);
        Assert.Equal(10, saved.SuspectTargets().Length);
        foreach (var k in saved.Targets.Keys.Except(bad)) Assert.Equal(saved.Position(k), repaired.Position(k));
        Assert.InRange(repaired.Position(Control.Cross).X, 2661, 2856);
        Assert.InRange(repaired.Position(Control.Cross).Y, 1049, 1244);
        Assert.Null(TabletLayout.Repair(repaired, 1.75f));
    }

    [Fact]
    public void TabletPresetRequiresTheMeasuredDisplayAndFullScreen()
    {
        var empty = new Calibration { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" };
        Assert.Null(TabletLayout.Repair(empty, 2));
        var map = TabletLayout.Repair(empty, 1.75f)!;
        Assert.All(Enum.GetValues<Control>().Except([Control.Off]), k => Assert.True(map.Ready(k)));
        foreach (var key in new[] { Control.LeftStick, Control.RightStick })
        {
            Assert.Equal(157.5f, map.Radii[key] * map.Height, 2);
            Assert.InRange(map.Position(key).Y, 758, 1757);
        }
        empty.WindowFrame = "31,61,1503,1750";
        Assert.Null(TabletLayout.Repair(empty, 1.75f));
        empty.WindowFrame = "0,0,2960,1848";
        empty.Rotation = 0;
        Assert.Null(TabletLayout.Repair(empty, 1.75f));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(75)]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(250)]
    public void SensitivityChangesStickTravelButKeepsButtonPositions(int percent)
    {
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.Travel = 75;
        bank.Active.Sensitivity = percent;
        var active = Profiles.Decode(bank.Encode()).Active;
        var touches = new List<Touch>();
        var controller = new Controller(map, touches.Add);
        foreach (var stick in new[] { Control.LeftStick, Control.RightStick })
        {
            controller.Drag(stick, active.Analog(new(36, 0)));
            controller.Release();
            Assert.Equal(157.5f * .4f * percent / 100, touches[1].Position.X - touches[0].Position.X, 2);
            Assert.Equal(touches[0].Position, touches[^1].Position);
            touches.Clear();
        }
        controller.Press(active.Bindings[Gesture.Tap]);
        Assert.Equal(new Vector2(2759, 1147), touches[0].Position);
        Assert.Equal(touches[0].Position, touches[1].Position);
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
