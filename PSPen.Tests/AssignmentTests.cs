using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class AssignmentTests
{
    readonly List<Signal> events = [];
    readonly AssignmentGestures pen;
    static readonly Vector2 p = new(400, 300), screen = new(800, 600);
    public AssignmentTests() => pen = new(Profile.Assignments(), events.Add);

    [Theory]
    [InlineData(1, false, Control.Cross)]
    [InlineData(2, false, Control.Circle)]
    [InlineData(3, false, Control.Options)]
    [InlineData(1, true, Control.L3)]
    [InlineData(2, true, Control.R3)]
    public void TapSequenceFiresOnlyLongestMatch(int count, bool button, Control key)
    {
        for (int i = 0; i < count; i++)
        {
            pen.Begin(p, i * 200, button, screen);
            pen.Advance(i * 200 + 60);
            pen.Finish(p, i * 200 + 80, false);
        }
        pen.Advance(1000);
        Assert.Equal(key, Assert.Single(events).Control);
    }

    [Fact]
    public void HoldIsOneSquare()
    {
        pen.Begin(p, 0, false, screen);
        pen.Advance(460);
        pen.Advance(800);
        pen.Finish(p, 900, false);
        pen.Advance(1200);
        Assert.Equal(Control.Square, Assert.Single(events).Control);
    }

    [Theory]
    [InlineData(-60, 0, Control.Left, Control.L1)]
    [InlineData(60, 0, Control.Right, Control.R1)]
    [InlineData(0, -60, Control.Up, Control.R2)]
    [InlineData(0, 60, Control.Down, Control.L2)]
    public void AnywhereSwipes(int x, int y, Control normal, Control modified)
    {
        foreach (bool side in new[] { false, true })
        {
            pen.Begin(p, 0, side, screen);
            pen.Move(p + new Vector2(x, y), 120, side);
            pen.Finish(p + new Vector2(x, y), 150, false);
            pen.Advance(1000);
            Assert.Equal(side ? modified : normal, Assert.Single(events).Control);
            events.Clear();
        }
    }

    [Theory]
    [InlineData(1, false, Control.HoldTriangle, 950)]
    [InlineData(-1, false, Control.Triangle, 55)]
    [InlineData(1, true, Control.Touchpad, 55)]
    public void CirclesDeliverCalibratedPress(int sign, bool side, Control key, int duration)
    {
        Vector2 At(int step) => p + new Vector2(40 * MathF.Cos(step * MathF.PI / 20), sign * 50 * MathF.Sin(step * MathF.PI / 20));
        pen.Begin(At(0), 0, side, screen);
        for (int i = 1; i < 40; i++) pen.Move(At(i), i * 30, side);
        pen.Finish(At(40), 1200, false);
        pen.Advance(1500);
        Assert.Equal(key, Assert.Single(events).Control);
        var map = new Calibration { Width = 1600, Height = 900 };
        map.Place(side ? Control.Touchpad : Control.Triangle, p);
        List<Touch> touches = [];
        new Controller(map, touches.Add).Press(key);
        Assert.Equal(side ? 4 : 2, touches.Count);
        Assert.Equal(new Touch(Phase.Down, p), touches[0]);
        Assert.Equal(new Touch(Phase.Up, p, duration), touches[1]);
    }

    [Fact]
    public void SustainedButtonDragTracksChangesThenReleases()
    {
        pen.Begin(p, 0, true, screen);
        pen.Move(p + new Vector2(90, 90), 100, true);
        Assert.Empty(events);
        pen.Advance(270);
        Assert.Equal(Control.RightStick, Assert.Single(events).Control);
        pen.Move(p + new Vector2(0, -90), 350, true);
        Assert.Equal(-Vector2.UnitY, events[1].Deflection);
        pen.Finish(p, 400, false);
        Assert.True(events[2].End);
        Assert.False(pen.NeedsTimer);
    }

    [Fact]
    public void HoverSpeedDependsOnSensitivityAndDirectionOnly()
    {
        var profile = Profile.Assignments();
        profile.Sensitivity = 75;
        profile.Travel = 75;
        profile.InvertX = true;
        var reader = new AssignmentGestures(profile, events.Add);
        reader.Hover(p, 0, false);
        reader.Hover(p + new Vector2(10, 0), 1500, false);
        Assert.Empty(events);
        reader.Hover(p + new Vector2(12, 0), 1510, false);
        reader.Hover(p + new Vector2(300, 0), 1520, false);
        reader.Hover(p + new Vector2(45, 60), 1530, false);
        Assert.Equal(3, events.Count);
        Assert.All(events, e => Assert.Equal(.75f, e.Deflection!.Value.Length(), 5));
        Assert.Equal(new Vector2(-.75f, 0), events[0].Deflection);
        Assert.Equal(-.45f, events[2].Deflection!.Value.X, 5);
        Assert.Equal(.60f, events[2].Deflection!.Value.Y, 5);
        reader.Hover(p, 1540, false);
        Assert.Equal(Vector2.Zero, events[^1].Deflection);
        reader.Hover(p - new Vector2(12, 0), 1550, false);
        Assert.Equal(new Vector2(.75f, 0), events[^1].Deflection);
        reader.Leave();
        Assert.True(events[^1].End);
    }

    [Fact]
    public void FixedHoverCapsAtFullTiltAndKeepsButtonDragProportional()
    {
        var profile = Profile.Assignments();
        profile.Sensitivity = 150;
        var reader = new AssignmentGestures(profile, events.Add);
        reader.Hover(p, 0, false);
        reader.Hover(p + new Vector2(30, 0), 1500, false);
        Assert.Equal(Vector2.UnitX, Assert.Single(events).Deflection);
        reader.Begin(p, 1600, true, screen);
        reader.Move(p + new Vector2(30, 0), 1900, true);
        Assert.Equal(Control.RightStick, events[^1].Control);
        Assert.Equal(new Vector2(.375f, 0), events[^1].Deflection);
        reader.Move(p + new Vector2(50, 0), 1920, true);
        Assert.Equal(new Vector2(.75f, 0), events[^1].Deflection);
    }

    [Fact]
    public void HoverReturnsToNeutralOnIdleContactAndExit()
    {
        foreach (long t in new long[] { 0, 3000, 6000 })
        {
            pen.Hover(p, t, false);
            pen.Advance(t + 1200);
            pen.Hover(p + new Vector2(5, 0), t + 1500, false);
            Assert.Empty(events);
            pen.Hover(p + new Vector2(90, 0), t + 1550, false);
            Assert.Equal(new Signal(Gesture.Hover, Control.LeftStick, Vector2.UnitX), Assert.Single(events));
            if (t == 0) pen.Advance(t + 1710);
            else if (t == 3000) pen.Leave();
            else pen.Begin(p, t + 1600, false, screen);
            pen.Cancel();
            Assert.Equal(2, events.Count);
            Assert.True(events[1].End);
            Assert.False(events[1].Cancel);
            events.Clear();
        }
    }

    [Fact]
    public void HoverWaitsForContinuousProximityAndIgnoresTravelDuringDelay()
    {
        pen.Hover(p, 0, false);
        var moved = p + new Vector2(200, 0);
        pen.Hover(moved, 1499, false);
        pen.Hover(moved, 1500, false);
        Assert.Empty(events);
        pen.Hover(moved + new Vector2(0, 90), 1501, false);
        Assert.Equal(Vector2.UnitY, Assert.Single(events).Deflection);
        pen.Advance(1661);
        Assert.True(events[^1].End);
        Assert.False(pen.NeedsTimer);
        pen.Hover(moved, 1900, false);
        Assert.Equal(-Vector2.UnitY, events[^1].Deflection);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    [InlineData(1500)]
    [InlineData(5000)]
    public void HoverDelayPersistsAndRestartsOnExitOrButton(int delay)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.HoverDelayMs = delay;
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(delay, saved.HoverDelayMs);
        var reader = new AssignmentGestures(saved, events.Add);
        reader.Hover(p, 0, false);
        reader.Leave();
        reader.Hover(p, 6000, false);
        reader.Hover(p, 12000, true);
        reader.Hover(p, 13000, false);
        if (delay > 0) reader.Hover(p + new Vector2(150, 0), 13000 + delay - 1, false);
        Assert.Empty(events);
        reader.Hover(p + new Vector2(300, 0), 13000 + Math.Max(1, delay), false);
        Assert.Equal(Control.LeftStick, Assert.Single(events).Control);
    }

    [Fact]
    public void ExistingProfileDefaultsToOneAndAHalfSeconds()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.Sensitivity = 75;
        var old = profiles.Encode().Replace("\"HoverDelayMs\":1500,", "");
        Assert.DoesNotContain("HoverDelayMs", old);
        var saved = Profiles.Decode(old).Active;
        Assert.Equal(1500, saved.HoverDelayMs);
        Assert.Equal(75, saved.Sensitivity);
        Assert.Equal(19, saved.Bindings.Count);
    }

    [Fact]
    public void CancelDropsPendingTapAndReleasesStickOnlyOnce()
    {
        pen.Begin(p, 0, false, screen);
        pen.Finish(p, 50, false);
        pen.Cancel();
        pen.Advance(500);
        pen.Begin(p, 600, true, screen);
        pen.Move(p + new Vector2(90, 0), 900, true);
        pen.Cancel();
        pen.Cancel();
        Assert.Equal(2, events.Count);
        Assert.True(events[1].End && events[1].Cancel);
    }

    [Fact]
    public void IncompleteStrokeIsNotATap()
    {
        pen.Begin(p, 0, false, screen);
        pen.Move(p + new Vector2(18, 0), 100, false);
        pen.Finish(p, 180, false);
        pen.Advance(500);
        Assert.Empty(events);
    }

    [Fact]
    public void SavedStickTuningKeepsAllBindingsAndCrossAfterHover()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.Sensitivity = 75;
        profiles.Active.DeadZone = 10;
        profiles.Active.Travel = 75;
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(Profile.Assignments().Bindings, saved.Bindings);
        Assert.Equal(.75f, saved.Analog(new(75, 0)).X, 4);

        var map = new Calibration { Width = 1600, Height = 900 };
        var center = new Vector2(220, 675);
        var cross = new Vector2(1400, 675);
        map.Place(Control.Cross, cross);
        map.Place(Control.LeftStick, center);
        Assert.True(map.SetRadius(Control.LeftStick, center + new Vector2(100, 0)));
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        var reader = new AssignmentGestures(saved, s =>
        {
            if (s.End) controller.Release(s.Cancel);
            else if (s.Deflection is { } v) controller.Drag(s.Control, v);
            else controller.Press(s.Control);
        });
        reader.Hover(p, 0, false);
        reader.Hover(p + new Vector2(75, 0), 1500, false);
        reader.Begin(p, 1530, false, screen);
        reader.Finish(p, 1580, false);
        reader.Hover(p, 1610, false);
        reader.Advance(1840);
        Assert.Equal([Phase.Down, Phase.Move, Phase.Move, Phase.Up, Phase.Down, Phase.Up],
            touches.Select(t => t.Phase));
        Assert.Equal(center + new Vector2(75, 0), touches[1].Position);
        Assert.Equal(new Touch(Phase.Down, cross), touches[^2]);
        Assert.Equal(new Touch(Phase.Up, cross, 55), touches[^1]);
    }

    [Fact]
    public void FingerShortcutDuringHoverReleasesStickBeforePressingButton()
    {
        var map = new Calibration { Width = 1600, Height = 900 };
        map.Place(Control.LeftStick, p);
        map.SetRadius(Control.LeftStick, p + new Vector2(100, 0));
        map.Place(Control.L1, new(100, 120));
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        controller.Drag(Control.LeftStick, Vector2.UnitX);
        controller.Press(Control.L1);
        controller.Release();
        Assert.Equal([Phase.Down, Phase.Move, Phase.Move, Phase.Up, Phase.Down, Phase.Up],
            touches.Select(t => t.Phase));
        Assert.Equal(p, touches[3].Position);
        Assert.Equal(map.Position(Control.L1), touches[4].Position);
    }

    [Fact]
    public void MigrationPreservesClassicAndUserChoice()
    {
        var old = new Profiles();
        old.Active.Bindings[Gesture.Tap] = Control.L2;
        old.Items["Stellaris · S Pen 19"] = new();
        var profiles = Profiles.Decode(old.Encode());
        profiles.AddAssignments();
        Assert.True(profiles.Active.UseAssignments);
        Assert.Equal(19, profiles.Active.Bindings.Count);
        profiles.Selected = "Stellaris";
        var restored = Profiles.Decode(profiles.Encode());
        restored.AddAssignments();
        Assert.Equal(3, restored.Items.Count);
        Assert.Equal(Control.L2, restored.Active.Bindings[Gesture.Tap]);
        Assert.False(restored.Active.UseAssignments);
    }
}
