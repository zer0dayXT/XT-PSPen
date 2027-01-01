using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class AssignmentTests
{
    readonly List<Signal> events = [];
    readonly AssignmentGestures pen;
    static readonly Vector2 p = new(400, 300), screen = new(800, 600);
    public AssignmentTests()
    {
        var profile = Profile.Assignments();
        profile.Dial.Enabled = false; // Original swipe and touchpad bindings.
        profile.HoldToTurn = false; // Original side-button camera option.
        profile.PanOnlyWhileMoving = false;
        pen = new(profile, events.Add);
    }

    [Theory]
    [InlineData(1, false, Control.Cross)]
    [InlineData(2, false, Control.Circle)]
    [InlineData(3, false, Control.R3)]
    [InlineData(1, true, Control.L3)]
    [InlineData(2, true, Control.Options)]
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
    [InlineData(1, false, Control.HoldTriangle, 600)]
    [InlineData(-1, false, Control.Triangle, 100)]
    [InlineData(1, true, Control.Touchpad, 55)]
    public void CirclesDeliverCalibratedPress(int sign, bool side, Control key, int duration)
    {
        Vector2 At(int step) => p + new Vector2(54 * MathF.Cos(step * MathF.PI / 20), sign * 58 * MathF.Sin(step * MathF.PI / 20));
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
        Assert.Equal(new Touch(Phase.Down, p, MinimumGap: side ? 0 : 85), touches[0]);
        Assert.Equal(new Touch(Phase.Up, p, duration), touches[1]);
    }

    [Theory]
    [InlineData(200, 300)]
    [InlineData(550, 550)]
    [InlineData(2000, 1200)]
    public void SpeedHoldOnlyChangesOneTrianglePress(int setting, int expected)
    {
        var map = new Calibration { Width = 1600, Height = 900 };
        map.Place(Control.Triangle, p);
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        controller.Press(Control.HoldTriangle, speedMs: setting);
        controller.Press(Control.Triangle, speedMs: setting);
        Assert.Equal([Phase.Down, Phase.Up, Phase.Down, Phase.Up], touches.Select(t => t.Phase));
        Assert.Equal([0, expected, 0, 100], touches.Select(t => t.Delay));
    }

    [Theory]
    [InlineData(12, 12, 12, Control.HoldTriangle)]
    [InlineData(12, 12, -12, Control.Triangle)]
    [InlineData(43, 43, -15, Control.Triangle)]
    [InlineData(38, 20, 15, Control.HoldTriangle)]
    [InlineData(34, 26, -10, Control.Triangle)]
    [InlineData(38, 38, 7, Control.Off)]
    [InlineData(38, 5, 12, Control.Off)]
    public void GlassLoopsAcceptSmallAndOverdrawnCirclesButRejectArcs(int x, int y, int steps, Control key)
    {
        var legacy = Profile.Assignments();
        legacy.ButtonZoom = true;
        var pen = new AssignmentGestures(legacy, events.Add, circleDiameterDp: 0);
        Vector2 At(int i) => p + new Vector2(x * MathF.Cos(i * MathF.PI / 6),
            Math.Sign(steps) * y * MathF.Sin(i * MathF.PI / 6));
        pen.Begin(At(0), 0, false, screen);
        for (int i = 1; i < Math.Abs(steps); i++) pen.Move(At(i), 25 * i, false);
        pen.Finish(At(Math.Abs(steps)), 400, false);
        pen.Advance(2000);
        if (key == Control.Off) Assert.Empty(events);
        else Assert.Equal(key, Assert.Single(events).Control);
    }

    [Fact]
    public void HoverClickFreezesTargetAndReleasesBeforeRestartingDelay()
    {
        var right = p + new Vector2(200, 0);
        pen.Hover(right, 0, false, screen);
        pen.Advance(1500);
        pen.Hover(right, 1510, true, screen);
        Assert.True(events[1].End);
        pen.Hover(Vector2.Zero, 1550, true, screen);
        pen.Hover(Vector2.Zero, 1600, false, screen);
        Assert.Equal(new Signal(Gesture.Hover, Control.LeftStick, Vector2.UnitX, SnapMs: 300), events[2]);
        Assert.True(pen.NeedsTimer);
        pen.Hover(Vector2.Zero, 1620, false, screen);
        pen.Advance(1899);
        Assert.Equal(3, events.Count);
        pen.Advance(1900);
        Assert.True(events[3].End);
        pen.Hover(right, 1901, false, screen);
        pen.Advance(3400);
        Assert.Equal(4, events.Count);
        pen.Hover(right + Vector2.One, 3401, false, screen);
        pen.Advance(8000);
        Assert.Equal(4, events.Count);
        Assert.False(pen.NeedsTimer);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(5000)]
    public void SnapStopsAtCenterAndTapSelectsWithoutAnotherStickTouch(int delay)
    {
        var profile = Profile.Assignments();
        profile.MapSpeed = 10;
        profile.HoverDelayMs = delay;
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        List<Touch> touches = [];
        var output = new Controller(map, touches.Add);
        var reader = new AssignmentGestures(profile, signal =>
        {
            if (signal.End) output.Release(signal.Cancel);
            else if (signal.Deflection is { } v) output.Drag(signal.Control, v);
            else output.Press(signal.Control);
        });
        var target = p + new Vector2(100, 0);
        reader.Hover(target, 0, true, screen);
        reader.Hover(target, 50, false, screen);
        var ended = 50 + profile.SnapDuration(.25f);
        reader.Advance(ended);
        var center = map.Position(Control.LeftStick);
        Assert.Equal(new Touch(Phase.Move, center), touches[^2]);
        Assert.Equal(new Touch(Phase.Up, center), touches[^1]);
        for (int t = ended + 1; t < 6000; t += 16)
        {
            reader.Hover(target + new Vector2(t % 3, 0), t, false, screen);
            reader.Advance(t);
        }
        reader.Leave();
        reader.Begin(target, 6000, false, screen);
        reader.Finish(target, 6040, false);
        reader.Advance(6300);
        Assert.Equal([Phase.Down, Phase.Move, Phase.Move, Phase.Up, Phase.Down, Phase.Up],
            touches.Select(t => t.Phase));
        Assert.Equal(map.Position(Control.Cross), touches[^1].Position);
    }

    [Fact]
    public void ReleasingDragButtonInTheAirDoesNotSnapAndFreshClicksBypassHoverDelay()
    {
        pen.Begin(p, 0, true, screen);
        pen.Move(p + new Vector2(90, 0), 300, true);
        pen.Finish(p, 350, true);
        pen.Hover(Vector2.Zero, 400, true, screen);
        pen.Hover(Vector2.Zero, 800, false, screen);
        Assert.Equal(2, events.Count);
        Assert.True(events[^1].End);
        for (int i = 0; i < 2; i++)
        {
            long start = 900 + 900 * i;
            pen.Hover(Vector2.Zero, start, true, screen);
            pen.Hover(Vector2.Zero, start + 50, false, screen);
            Assert.Equal(750, events[^1].SnapMs);
            pen.Advance(start + 800);
            Assert.True(events[^1].End);
        }
        Assert.Equal(6, events.Count);
    }

    [Fact]
    public void SnapCanBeInterruptedAndButtonContactsStillWork()
    {
        pen.Hover(Vector2.Zero, 0, true, screen);
        pen.Begin(p, 40, true, screen);
        pen.Finish(p, 80, false);
        pen.Advance(430);
        Assert.Equal(Control.L3, Assert.Single(events).Control);
        pen.Hover(Vector2.Zero, 700, true, screen);
        pen.Hover(Vector2.Zero, 720, false, screen);
        Assert.Equal(750, events[1].SnapMs);
        pen.Cancel();
        pen.Advance(3000);
        Assert.True(events[2].Cancel && events[2].End);
        Assert.Equal(3, events.Count);
        Assert.False(pen.NeedsTimer);
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(500, 5)]
    [InlineData(500, 400)]
    public void SnapUsesSavedDurationSpeedAndDeadZone(int duration, int distance)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.SnapMs = duration;
        profiles.Active.OfflineMap = false;
        profiles.Active.Zoom.Enabled = false;
        profiles.Active.MapSpeed = 10;
        var reader = new AssignmentGestures(Profiles.Decode(profiles.Encode()).Active, events.Add);
        var target = p + new Vector2(distance, 0);
        reader.Hover(target, 0, true, screen);
        reader.Hover(target, 50, false, screen);
        if (duration == 0 || distance == 5) Assert.Empty(events);
        else
        {
            Assert.Equal(duration, Assert.Single(events).SnapMs);
            Assert.Equal(.1f, events[0].Deflection!.Value.X, 5);
            reader.Leave();
            Assert.True(events[1].End);
        }
    }

    [Fact]
    public void VerticalButtonStrokeAllowsTimeToZoomButLongerHoldStillDrags()
    {
        pen.Begin(p, 0, true, screen);
        pen.Move(p - new Vector2(0, 50), 275, true);
        pen.Finish(p - new Vector2(0, 80), 380, false);
        Assert.Equal(Control.R2, Assert.Single(events).Control);
        pen.Begin(p, 500, true, screen);
        pen.Move(p + new Vector2(0, 50), 810, true);
        pen.Finish(p + new Vector2(0, 75), 950, false);
        Assert.Equal(Control.L2, events[1].Control);
        pen.Begin(p, 1100, true, screen);
        pen.Move(p + new Vector2(0, 50), 1400, true);
        pen.Advance(1580);
        pen.Finish(p, 1690, false);
        Assert.Equal(Control.RightStick, events[2].Control);
        Assert.True(events[3].End);
        Assert.Equal(4, events.Count);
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
    public void StillPenCanAimBeforeAndAfterSnapAndMovingRestartsOnlyAfterCooldown()
    {
        var profile = Profile.Assignments();
        profile.PanOnlyWhileMoving = true;
        profile.HoverDelayMs = 1000;
        var reader = new AssignmentGestures(profile, events.Add);
        var right = p + new Vector2(200, 0);
        reader.Hover(right, 0, false, screen);
        reader.Advance(1000);
        reader.Hover(right + Vector2.One, 2400, false, screen);
        Assert.Empty(events);
        reader.Hover(right, 2450, true, screen);
        reader.Hover(right, 2500, false, screen);
        Assert.Equal(300, Assert.Single(events).SnapMs);
        reader.Hover(p, 2650, false, screen);
        reader.Advance(2800);
        Assert.True(events[^1].End);
        reader.Hover(p, 3400, false, screen);
        reader.Hover(right, 3799, false, screen);
        reader.Hover(right, 3800, false, screen);
        reader.Hover(right + Vector2.One, 4000, false, screen);
        Assert.Equal(2, events.Count);
        reader.Hover(right - new Vector2(20, 0), 4200, false, screen);
        Assert.Equal(Vector2.UnitX, events[2].Deflection);
        reader.Advance(4360);
        Assert.True(events[3].End);
        reader.Advance(6300);
        Assert.Equal(4, events.Count);
        Assert.False(reader.NeedsTimer);
    }

    [Fact]
    public void SnapInterruptsMovingPenAndDoesNotFollowItDuringThePulse()
    {
        var reader = new AssignmentGestures(Profile.Assignments(), events.Add);
        reader.Hover(p, 0, false, screen);
        reader.Hover(p + new Vector2(0, 100), 1499, false, screen);
        Assert.Empty(events);
        reader.Hover(p + new Vector2(0, 130), 1500, false, screen);
        Assert.Equal(Vector2.UnitY, Assert.Single(events).Deflection);
        reader.Hover(p + new Vector2(200, 0), 1520, true, screen);
        Assert.True(events[1].End);
        reader.Hover(Vector2.Zero, 1570, false, screen);
        Assert.Equal(new Signal(Gesture.Hover, Control.LeftStick, Vector2.UnitX, SnapMs: 300), events[2]);
        reader.Hover(screen, 1830, false, screen);
        reader.Hover(screen, 1870, false, screen);
        Assert.True(events[3].End);
        reader.Hover(p, 3369, false, screen);
        Assert.Equal(4, events.Count);
        reader.Hover(p + new Vector2(-60, 0), 3370, false, screen);
        Assert.Equal(-Vector2.UnitX, events[4].Deflection);
    }

    [Fact]
    public void PointingStartsAfterDelayAndHoldsUntilCenterOrExit()
    {
        var mid = screen / 2;
        var right = mid + new Vector2(150, 0);
        pen.Hover(right, 100, false, screen);
        Assert.True(pen.NeedsTimer);
        pen.Advance(1599);
        Assert.Empty(events);
        pen.Advance(1600);
        Assert.Equal(Vector2.UnitX, Assert.Single(events).Deflection);
        Assert.False(pen.NeedsTimer);
        pen.Advance(4500);
        pen.Hover(right, 4510, false, screen);
        Assert.Single(events);
        pen.Hover(mid + new Vector2(4, 4), 4520, false, screen);
        Assert.True(events[1].End);
        pen.Hover(mid, 4530, false, screen);
        Assert.Equal(2, events.Count);
        pen.Hover(mid - new Vector2(0, 60), 4540, false, screen);
        Assert.Equal(-Vector2.UnitY, events[2].Deflection);
        pen.Leave();
        pen.Leave();
        Assert.True(events[3].End);
        Assert.Equal(4, events.Count);
        pen.Hover(right, 4600, false, screen);
        pen.Advance(5500);
        Assert.Equal(4, events.Count);
    }

    [Fact]
    public void PointingUsesLatestPositionAndFixedSpeedAcrossTheGameFrame()
    {
        var profile = Profile.Assignments();
        profile.PanOnlyWhileMoving = false;
        profile.MapSpeed = 10;
        profile.InvertY = true;
        var reader = new AssignmentGestures(profile, events.Add);
        var size = new Vector2(2960, 1848) / 1.75f;
        reader.Hover(Vector2.Zero, 0, false, size);
        reader.Hover(size / 2 + new Vector2(30, 40), 1499, false, size);
        reader.Advance(1500);
        Assert.Equal(.06f, Assert.Single(events).Deflection!.Value.X, 5);
        Assert.Equal(-.08f, events[0].Deflection!.Value.Y, 5);
        reader.Hover(size / 2 + new Vector2(300, 400), 1550, false, size);
        Assert.Equal(.1f, events[1].Deflection!.Value.Length(), 5);
        reader.Cancel();
        Assert.True(events[^1].End && events[^1].Cancel);
        Assert.False(reader.NeedsTimer);
    }

    [Fact]
    public void ExitingBeforeActivationCancelsAndTappingStopsThePanBeforeCross()
    {
        pen.Hover(Vector2.One, 0, false, screen);
        pen.Leave();
        pen.Advance(1800);
        Assert.Empty(events);
        pen.Hover(Vector2.One, 2000, false, screen);
        pen.Advance(3500);
        pen.Begin(p, 3600, false, screen);
        pen.Finish(p, 3680, false);
        pen.Advance(4000);
        Assert.Equal(3, events.Count);
        Assert.True(events[1].End);
        Assert.Equal(Control.Cross, events[2].Control);
    }

    [Fact]
    public void RelativeHoverOptionPersistsAndStillStopsOnIdle()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.PointToPan = false;
        var saved = Profiles.Decode(profiles.Encode()).Active;
        var reader = new AssignmentGestures(saved, events.Add);
        reader.Hover(Vector2.Zero, 0, false, screen);
        reader.Advance(2000);
        Assert.Empty(events);
        reader.Hover(new(90, 0), 2010, false, screen);
        Assert.Equal(Vector2.UnitX, Assert.Single(events).Deflection);
        reader.Advance(2170);
        Assert.True(events[^1].End);
    }

    [Fact]
    public void HoverSpeedDependsOnMapSpeedAndDirectionOnly()
    {
        var profile = Profile.Assignments();
        profile.MapSpeed = 75;
        profile.Sensitivity = 25;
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
    public void FineMapSpeedStepsAreBoundedAndDoNotChangeDragSensitivity()
    {
        var profile = Profile.Assignments();
        profile.Sensitivity = 25;
        profile.MapSpeed = 26;
        for (int i = 25; i >= 1; i--)
        {
            profile.AdjustSpeed(false);
            Assert.Equal(i, profile.MapSpeed);
        }
        profile.AdjustSpeed(false);
        Assert.Equal(1, profile.MapSpeed);
        for (int i = 2; i <= 25; i++)
        {
            profile.AdjustSpeed(true);
            Assert.Equal(i, profile.MapSpeed);
        }
        profile.AdjustSpeed(true);
        Assert.Equal(30, profile.MapSpeed);
        for (int i = 0; i < 20; i++) profile.AdjustSpeed(true);
        Assert.Equal(100, profile.MapSpeed);
        Assert.Equal(25, profile.Sensitivity);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(24)]
    public void SlowHoverSurvivesSavingAndProducesRealPixelMovement(int speed)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.Sensitivity = 25;
        profiles.Active.MapSpeed = speed;
        var saved = Profiles.Decode(profiles.Encode()).Active;
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        var reader = new AssignmentGestures(saved, events.Add);
        reader.Hover(p, 0, false);
        reader.Hover(p + new Vector2(12, 0), 1500, false);
        reader.Hover(p + new Vector2(200, 200), 1550, false);
        Assert.Equal(2, events.Count);
        foreach (var e in events)
        {
            var delta = e.Deflection!.Value;
            Assert.Equal(speed / 100f, delta.Length(), 5);
            var touch = map.Deflect(e.Control, delta);
            var center = map.Position(e.Control);
            Assert.NotEqual(((int)center.X, (int)center.Y), ((int)touch.X, (int)touch.Y));
        }
        Assert.Equal(.25f, saved.Analog(new(90, 0)).X);
        Assert.Equal(1500, saved.HoverDelayMs);
    }

    [Theory]
    [InlineData(25, 25)]
    [InlineData(75, 75)]
    [InlineData(150, 100)]
    public void ExistingProfilesInheritTheFormerHoverSpeedOnce(int sensitivity, int expected)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.Active.Sensitivity = sensitivity;
        string old = profiles.Encode().Replace("\"MapSpeed\":100,", "");
        var migrated = Profiles.Decode(old);
        Assert.Equal(expected, migrated.Active.MapSpeed);
        migrated.Active.Sensitivity = 80;
        Assert.Equal(expected, Profiles.Decode(migrated.Encode()).Active.MapSpeed);
    }

    [Fact]
    public void FixedHoverCapsAtFullTiltAndKeepsButtonDragProportional()
    {
        var profile = Profile.Assignments();
        profile.HoldToTurn = false;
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
        Assert.Equal(20, saved.Bindings.Count);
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
        profiles.Active.MapSpeed = 75;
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
        Assert.Equal(20, profiles.Active.Bindings.Count);
        profiles.Selected = "Stellaris";
        var restored = Profiles.Decode(profiles.Encode());
        restored.AddAssignments();
        Assert.Equal(3, restored.Items.Count);
        Assert.Equal(Control.L2, restored.Active.Bindings[Gesture.Tap]);
        Assert.False(restored.Active.UseAssignments);
    }
}
