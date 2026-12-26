using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class MapTapTests
{
    readonly Profile profile = Profile.Assignments();
    readonly Vector2 location = new(111, 240);
    readonly MapTaps taps = new();

    [Fact]
    public void SecondTapUsesOriginalPositionAndIncludesBothLimits()
    {
        Assert.Equal(2000, profile.SelectWindowMs);
        Assert.Equal(24, profile.SelectRadiusDp);
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 50));
        Assert.False(taps.Arrive());
        Assert.Equal(TapAction.Select, taps.Tap(profile, location + new Vector2(24, 0), 2050));
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 2080));
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 4081));
    }

    [Fact]
    public void NewTargetsInterruptAndOnlyOneCrossCanBeQueued()
    {
        taps.Tap(profile, location, 0);
        Assert.Equal(TapAction.Queued, taps.Tap(profile, location, 150));
        Assert.True(taps.Arrive());
        Assert.False(taps.Arrive());
        taps.Tap(profile, location, 200);
        var far = location + new Vector2(18, 18);
        Assert.Equal(TapAction.Move, taps.Tap(profile, far, 210));
        Assert.Equal(TapAction.Queued, taps.Tap(profile, far, 230));
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 270));
        Assert.False(taps.PendingCross);
        taps.Tap(profile, location, 320);
        taps.Cancel();
        Assert.False(taps.Arrive());
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 340));
    }

    [Fact]
    public void SlidersSurviveReloadAndChangeSelection()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.SelectWindowMs = 3600;
        bank.Active.SelectRadiusDp = 35;
        var active = Profiles.Decode(bank.Encode()).Active;
        taps.Tap(active, location, 0);
        taps.Arrive();
        Assert.Equal(TapAction.Select, taps.Tap(active, location + new Vector2(30, 0), 3500));
    }

    [Fact]
    public void RepeatedNearbyTapsWhileMovingKeepOneSelectionAndOnePan()
    {
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 0));
        foreach (int time in new[] { 110, 570, 660 })
            Assert.Equal(TapAction.Queued, taps.Tap(profile, location + new Vector2(5, 1), time));
        Assert.True(taps.Arrive());
        Assert.False(taps.Arrive());
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 800));
        Assert.Equal(TapAction.Queued, taps.Tap(profile, location, 850));
        Assert.Equal(TapAction.Move, taps.Tap(profile, location, 2801));
        Assert.False(taps.Arrive());
    }

    [Fact]
    public void ReplacingTargetExpiresTheHoldButKeepsItsNeutralAndUp()
    {
        var nav = new TapPan(new(.7f, .3f), true);
        var pulse = nav.Plan(profile);
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        controller.Pulse(Control.LeftStick, pulse.Stick, pulse.Duration, _ => { }, () => nav.HoldMs);
        Assert.True(touches[2].UpdatedDelay!() > 0);
        nav.EndHold();
        Assert.False(nav.UpdateHold(new(new(-110, -48), 1, 21), 480, 600));
        controller.Pulse(Control.LeftStick, -pulse.Stick, pulse.Duration, _ => { });
        Assert.Equal(0, touches[2].UpdatedDelay!());
        Assert.Equal([Phase.Move, Phase.Up, Phase.Down], touches.Skip(2).Take(3).Select(t => t.Phase));
        Assert.All(touches.Skip(2).Take(3), t => Assert.Equal(map.Position(Control.LeftStick), t.Position));
    }

    [Fact]
    public void PlainTapRoutesImmediatelyWhileMenuGesturesAndSwipesStillWork()
    {
        List<Signal> events = [];
        List<Vector2> points = [];
        var pen = new AssignmentGestures(profile, events.Add) { MapTap = (p, _, _) => points.Add(p) };
        var size = new Vector2(1000, 800);
        pen.Hover(location, 0, false, size);
        pen.Hover(location + new Vector2(100), 2000, false, size);
        pen.Hover(location, 2010, true, size);
        pen.Hover(location, 2040, false, size);
        pen.Begin(location, 2100, false, size);
        pen.Finish(location + Vector2.One, 2150, false);
        Assert.Equal(location, Assert.Single(points));
        Assert.Empty(events);
        pen.Begin(location, 2210, false, size);
        pen.Finish(location + new Vector2(100, 0), 2310, false);
        Assert.Equal(Gesture.SwipeRight, Assert.Single(events).Gesture);
        pen.MapTap = null;
        pen.Begin(location, 2500, false, size);
        pen.Finish(location, 2530, false);
        pen.Advance(3000);
        Assert.Equal(Control.Cross, events.Last().Control);
        Assert.Single(points);
    }

    [Theory]
    [InlineData(260, -220)]
    [InlineData(-260, 220)]
    [InlineData(-496, 175)]
    [InlineData(0, -510)]
    [InlineData(1000, 0)]
    public void OneContinuousDeflectionFollowsTheCenterToTapLine(float x, float y)
    {
        profile.MapSpeed = 20;
        var target = new Vector2(x, y);
        var nav = new TapPan(target / 1480, true);
        var pulse = nav.Plan(profile);
        Assert.Equal(.2f, pulse.Stick.Length(), 5);
        var unit = Vector2.Normalize(pulse.Stick);
        var velocity = unit * Vector2.Abs(unit) * new Vector2(x < 0 ? 1000 : 895, y < 0 ? 760 : 715);
        Assert.InRange(Vector2.Distance(target, velocity * (pulse.Duration / 1000f)), 0, .5f);
        Assert.Throws<InvalidOperationException>(() => nav.Plan(profile));
    }

    [Fact]
    public void FasterFrameMotionShortensOneContactAndDoesNotRedirectIt()
    {
        profile.MapSpeed = 20;
        var nav = new TapPan(new(.6f, .3f), true);
        var pulse = nav.Plan(profile);
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        List<Touch> touches = [];
        new Controller(map, touches.Add).Pulse(Control.LeftStick, pulse.Stick, pulse.Duration,
            _ => { }, () => nav.HoldMs);
        Assert.True(nav.UpdateHold(new(new(-72, -36), 1, 21), 480, 600));
        Assert.Equal(1200, touches[2].UpdatedDelay!());
        Assert.True(nav.HoldMs < pulse.Duration);
        Assert.Equal([Phase.Down, Phase.Move, Phase.Move, Phase.Up], touches.Select(t => t.Phase));
        Assert.Equal(map.Deflect(Control.LeftStick, pulse.Stick), touches[1].Position);
        Assert.Equal(touches[0].Position, touches[2].Position);
        Assert.Equal(touches[0].Position, touches[3].Position);
        nav.Observe(new(new(-72, -36), 1, 21), 480);
        Assert.True(nav.Centered);
    }

    [Fact]
    public void SettledTravelRefinesOnlyFutureTapsAtTheSameSpeedAndZoom()
    {
        profile.MapSpeed = 20;
        var feedback = new PanResponse();
        var target = new Vector2(.2f, -.15f);
        var first = new TapPan(target, true);
        var pulse = first.Plan(profile, feedback);
        first.Observe(new(new(-55, 36), 1, 25), 480);
        first.LearnLanding(pulse.Duration);
        var next = new TapPan(target, true).Plan(profile, feedback);
        Assert.True(next.Duration < pulse.Duration);
        Assert.True(next.Stick.X < pulse.Stick.X);
        Assert.Equal(pulse.Stick.Length(), next.Stick.Length(), 5);
        Assert.Equal(pulse.Duration, first.HoldMs);
        Assert.NotEqual(Vector2.One, feedback.For(profile, target));
        Assert.Equal(Vector2.One, feedback.For(profile, -target));
        profile.MapSpeed++;
        Assert.Equal(Vector2.One, feedback.For(profile, target));
        feedback.Learn(target, target * 1.2f);
        profile.Dial.SetEstimate(profile.Zoom, 75);
        Assert.Equal(Vector2.One, feedback.For(profile, target));
        feedback.Learn(target, -target);
        Assert.Equal(Vector2.One, feedback.For(profile, target));
    }

    [Fact]
    public void SlowAlignedTravelRenewsOneHoldWithoutChangingStickStrength()
    {
        profile.MapSpeed = 20;
        var target = new Vector2(564, -501) / 1480;
        var pan = new TapPan(target, true);
        var pulse = pan.Plan(profile);
        var shift = -new Vector2(40, -32) * (240f / 1480);
        Assert.True(pan.UpdateHold(new(shift * .5f, 1, 38), 480, 645));
        Assert.InRange(pan.HoldMs, pulse.Duration + 1, 1895);
        Assert.True(pan.UpdateHold(new(shift * .5f, 1, 38), 480, 1290));
        Assert.InRange(pan.HoldMs, 2000, 2540);
        for (int i = 3; i <= 10; i++)
            pan.UpdateHold(new(shift * .5f, 1, 38), 480, i * 645);
        Assert.Equal(SnapTravel.ConfirmedLimitMs, pan.HoldMs);
        Assert.Throws<InvalidOperationException>(() => pan.Plan(profile));
    }

    [Fact]
    public void SlowLandingChangesTheNextDurationInBothDirectionsAndResetsOnZoom()
    {
        profile.MapSpeed = 20;
        var feedback = new PanResponse();
        var target = new Vector2(-281, 135) / 1480;
        var pan = new TapPan(target, true);
        var baseline = pan.Plan(profile, feedback);
        pan.Observe(new(new Vector2(49, -24) * (240f / 1480), 1, 10), 480);
        pan.LearnLanding(469);
        var next = new TapPan(target, true).Plan(profile, feedback);
        Assert.InRange(next.Duration, 2500, 2900);
        Assert.InRange(Vector2.Distance(baseline.Stick, next.Stick), 0, .0001f);
        Assert.True(new TapPan(-target, true).Plan(profile, feedback).Duration > 2500);
        profile.Dial.SetEstimate(profile.Zoom, 90);
        Assert.Equal(baseline, new TapPan(target, true).Plan(profile, feedback));
    }

    [Fact]
    public void DiagonalAtSlowZoomLearnsBothAxesFromTheFirstClearLanding()
    {
        profile.MapSpeed = 20;
        var feedback = new PanResponse();
        var target = new Vector2(-260, 220) / 1480;
        var pan = new TapPan(target, true);
        var first = pan.Plan(profile, feedback);
        pan.Observe(new(new Vector2(56, -38) * (240f / 1480), 1, 17), 480);
        pan.LearnLanding(first.Duration);
        var next = new TapPan(-target, true).Plan(profile, feedback);
        Assert.InRange(next.Duration, 2800, 3200);
        Assert.True(Math.Abs(next.Stick.Y) > Math.Abs(first.Stick.Y));
        Assert.Equal(first.Stick.Length(), next.Stick.Length(), 5);
    }

    [Fact]
    public void UpwardSystemPansLearnFromBothShortLandingsWithoutSlowingHorizontalMotion()
    {
        profile.MapSpeed = 20;
        var response = new PanResponse();
        void Replay(Vector2 target, Vector2 travel, int held, int matches, float expectedGain)
        {
            var pan = new TapPan(target / 1480, true);
            var command = pan.Plan(profile, response);
            pan.Observe(new(-travel * (240f / 1480), 1, matches), 480);
            pan.LearnLanding(held, matches);
            var factors = response.For(profile, target);
            Assert.Equal(1, factors.X);
            Assert.Equal(expectedGain, factors.Y, 4);
            var next = new TapPan(target / 1480, true).Plan(profile, response);
            Assert.True(next.Duration > command.Duration);
            Assert.Equal(.2f, next.Stick.Length(), 5);
        }
        Replay(new(14.1f, -444.1f), new(-1.33f, -19.3f), 600, 27, 1f / 3);
        Replay(new(21.08f, -430.05f), new(-.71f, -25.85f), 589, 24, 1f / 9);
    }

    [Fact]
    public void WeakOrUnrelatedShortShiftsCannotSlowTheNextHold()
    {
        var response = new PanResponse();
        var aim = new Vector2(0, -.3f);
        response.For(profile, aim);
        response.Learn(aim, new(0, -.013f), 8);
        response.Learn(aim, new(0, -.005f), 50);
        response.Learn(aim, new(.013f, 0), 30);
        response.Learn(aim, new(0, .013f), 30);
        Assert.Equal(Vector2.One, response.For(profile, aim));
    }

    [Fact]
    public void SubpixelShiftsFromOneOriginAreNotCountedTwice()
    {
        var pan = new TapPan(new(0, -.4f), true);
        pan.Plan(profile);
        pan.UpdateHold(new(new(0, .5f), 1, 21), 480, 200);
        pan.UpdateHold(new(new(0, .6f), 1, 21), 480, 400);
        Assert.Equal(Vector2.Zero, pan.Travel);
        pan.UpdateHold(new(new(0, 3), 1, 21), 480, 600);
        Assert.Equal(-3f / 240, pan.Travel.Y, 5);
    }

    [Fact]
    public void StationaryOrSidewaysPatchesCannotTrainSlowSpeedOrExtendAMove()
    {
        profile.MapSpeed = 20;
        var feedback = new PanResponse();
        var target = new Vector2(.8f, 0);
        var pan = new TapPan(target, true);
        var baseline = pan.Plan(profile, feedback);
        Assert.False(pan.UpdateHold(new(new(0, 20), 1, 25), 480, 450));
        Assert.True(pan.UpdateHold(new(Vector2.Zero, 1, 25), 480, 900));
        Assert.Equal(SnapTravel.MinimumMs, pan.HoldMs);
        pan.LearnLanding(900);
        Assert.Equal(baseline, new TapPan(target, true).Plan(profile, feedback));
    }

    [Fact]
    public void FixedStickStrengthAndInversionSurviveShortAndLongTargets()
    {
        profile.MapSpeed = 15;
        var first = new TapPan(new(.2f, -.15f), true).Plan(profile);
        profile.InvertX = profile.InvertY = true;
        var second = new TapPan(new(.6f, -.45f), true).Plan(profile);
        Assert.InRange(Vector2.Distance(-first.Stick, second.Stick), 0, .00001f);
        Assert.Equal(.15f, second.Stick.Length(), 5);
        Assert.InRange(Math.Abs(first.Duration * 3 - second.Duration), 0, 2);
    }

    [Fact]
    public void NoMovementAndReversedMotionNeverTriggerAnotherPush()
    {
        var nav = new TapPan(new(.5f, 0), true);
        var pulse = nav.Plan(profile);
        Assert.False(nav.UpdateHold(new(Vector2.Zero, 1, 21), 480, 200));
        Assert.Equal(pulse.Duration, nav.HoldMs);
        Assert.True(nav.UpdateHold(new(new(14, 0), 1, 20), 480, 300));
        Assert.Equal(SnapTravel.MinimumMs, nav.HoldMs);
        Assert.False(nav.WithinReticle);
        Assert.Throws<InvalidOperationException>(() => nav.Plan(profile));
    }

    [Fact]
    public void RecognizesCenteredCrosshairAndRejectsSolidOrOffCenterFrames()
    {
        const int size = MapCursor.Crop;
        byte[] frame = new byte[size * size];
        Array.Fill(frame, (byte)150);
        Assert.False(MapCursor.Reticle(frame));
        foreach (int offset in new[] { 15, 0 })
        foreach (byte intensity in new byte[] { 60, 190 })
        {
            Array.Clear(frame);
            for (int y = -24; y <= 24; y++)
            for (int x = -24; x <= 24; x++)
            {
                double r = Math.Sqrt(x * x + y * y);
                if (Math.Abs(r - 17) < 1.5 || ((x == 0 || y == 0) && r >= 7 && r <= 22))
                    frame[(y + size / 2) * size + x + offset + size / 2] = intensity;
            }
            Assert.Equal(offset == 0, MapCursor.Reticle(frame));
            for (int i = 0; i < frame.Length; i++) frame[i] = (byte)(245 - frame[i]);
            Assert.Equal(offset == 0, MapCursor.Reticle(frame));
        }
    }
}
