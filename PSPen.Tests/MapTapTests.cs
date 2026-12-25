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

    [Fact]
    public void ImageMotionClosesTheLoopWithIncorrectSpeedAndDrift()
    {
        profile.MapSpeed = 15;
        var nav = new TapPan(new Vector2(.42f, -.26f), true);
        for (int i = 0; i < 18 && !nav.Centered; i++)
        {
            var pulse = nav.Next(profile);
            Assert.Equal(.15f, pulse.Stick.Length(), 5);
            var drift = Vector2.Transform(pulse.Stick, Matrix3x2.CreateRotation(.12f));
            nav.Observe(new(-drift * (pulse.Duration * .30f), 1, 21), 480);
            Assert.True(nav.Refine());
        }
        Assert.True(nav.Centered);
    }

    [Fact]
    public void FineCorrectionFinishesTheDominantAxisWithoutPressingCrossEarly()
    {
        profile.MapSpeed = 20;
        var nav = new TapPan(new(.15f, .04f), true);
        taps.Tap(profile, location, 0);
        Assert.Equal(TapAction.Queued, taps.Tap(profile, location, 250));
        nav.Next(profile);
        nav.Observe(new(new(-24, -6), 1, 21), 480);
        Assert.True(nav.Refine());
        var horizontal = nav.Next(profile);
        Assert.Equal(0, horizontal.Stick.Y);
        Assert.True(horizontal.Stick.X > 0);
        nav.Observe(new(new(-12, 0), 1, 24), 480);
        Assert.True(nav.Refine());
        Assert.False(nav.Centered);
        var vertical = nav.Next(profile);
        Assert.Equal(0, vertical.Stick.X);
        Assert.True(vertical.Stick.Y > 0);
        nav.Observe(new(new(0, -3), 1, 20), 480);
        Assert.True(nav.Centered);
        Assert.True(taps.Arrive());
        Assert.False(taps.Arrive());
    }

    [Fact]
    public void NoMovementAndReversedMotionStopInsteadOfLooping()
    {
        var nav = new TapPan(new(.5f, 0), true);
        nav.Next(profile);
        Assert.True(nav.Refine());
        nav.Next(profile);
        Assert.False(nav.Refine());
        nav = new(new(.5f, 0), true);
        nav.Next(profile);
        nav.Observe(new(new(4, 0), 1, 20), 480);
        Assert.False(nav.Refine());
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
