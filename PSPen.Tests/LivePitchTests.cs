using PSPen.Core;

namespace PSPen.Tests;

public class LivePitchTests
{
    [Fact]
    public void TwoMeasurementsSurviveZoomGapButExpire()
    {
        var pitch = new LivePitch();
        pitch.Observe(.36f, 100);
        pitch.Observe(.36f, 116);
        Assert.Null(pitch.Recent(130));
        pitch.Observe(.37f, 340);
        var remembered = pitch.Recent(18_000);
        Assert.InRange(remembered!.Value, .36f, .37f);
        var frame = new byte[960 * 600];
        var tracker = new SpatialTracker(frame, new(400, -680), .76f, remembered);
        Assert.InRange(tracker.Gradient, .00094f, .001f);
        Assert.False(tracker.Observe(frame).Reliable);
        Assert.Null(pitch.Recent(30_341));
    }

    [Fact]
    public void OneOutlierDoesNotChangeTheSeedButARealTiltChangeDoes()
    {
        var pitch = new LivePitch();
        pitch.Observe(.37f, 0);
        pitch.Observe(.36f, 300);
        pitch.Observe(.97f, 600);
        Assert.InRange(pitch.Recent(610)!.Value, .36f, .37f);
        pitch.Observe(.98f, 900);
        Assert.InRange(pitch.Recent(920)!.Value, .97f, .98f);
        var tracker = new SpatialTracker(new byte[960 * 600], new(400, -500), .76f, pitch.Recent(920));
        Assert.Equal(LiveGeometry.Gradient(.76f), tracker.Gradient);
    }

    [Fact]
    public void OnlyIndependentMotionFitsCanRefreshPitch()
    {
        var pitch = new LivePitch();
        var sample = new SpatialSample(new(0, -500), new System.Numerics.Vector2[20], .90f, 1, 1, 1)
        { MeasuredPitch = .36f, PlaneTravel = 45 };
        pitch.ObserveMotion(sample, 10);
        pitch.ObserveMotion(sample, 80);
        Assert.Null(pitch.Recent(100));
        pitch.ObserveMotion(sample with { Parallax = true }, 200);
        pitch.ObserveMotion(sample with { Parallax = true }, 310);
        Assert.Equal(.36f, pitch.Recent(320));
        pitch.ObserveMotion(sample with { Parallax = true, Orbit = true }, 29_900);
        pitch.ObserveMotion(sample with { Parallax = true, Confidence = .3f }, 30_200);
        Assert.Null(pitch.Recent(30_600));
    }
}
