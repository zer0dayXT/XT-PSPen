using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class ShadowNavigationTests
{
    static SpatialSample Point(float x, float pitch = .34f) => new(new(x, 0), new Vector2[25], .95f, 0, 1, 0)
    {
        Gradient = LiveGeometry.Gradient(pitch), MeasuredPitch = pitch, PlaneTravel = 40
    };

    [Fact]
    public void LiveReleasesEvenWhenShadowWouldContinueThroughMissingFrames()
    {
        var baseline = new SpatialServo(.34f, 100, estimatedZoom: 17, modelFirst: true);
        var active = new LiveLearning();
        var live = new SpatialServo(.34f, 100, active, 17, modelFirst: true);
        var memory = new TravelMemory();
        var shadow = new ShadowNavigation(.34f, 100, active, 17, memory);
        Guidance drive = default;
        for (int t = 0; t <= 336; t += 16)
        {
            var s = t == 336 ? Point(0) with { Confidence = 0, Features = [] } :
                Point(550 - .4f * Math.Max(0, t - 112));
            drive = live.Update(s with { ZoomCarry = true }, t, 7);
            Assert.Equal(baseline.Update(s, t, 7), drive);
            var prior = active.Encode();
            shadow.Observe(s, t, 7, drive, live.ProjectedPitch, true, .65f);
            Assert.Equal(prior, active.Encode());
        }
        Assert.Equal(DrivePhase.Recover, drive.Phase);
        Assert.Equal(Vector2.Zero, drive.Stick);
        Assert.Equal(0, live.Bridges);
        Assert.True(shadow.Diverged);
        Assert.Equal(1, shadow.Bridges);
        Assert.Equal(0, memory.Samples);
        Assert.Contains("g9BrakePx=na", shadow.Summary());
    }

    [Theory]
    [InlineData(.34f, 1)]
    [InlineData(.7f, 44)]
    [InlineData(.985f, 100)]
    public void IdenticalActiveCommandsWithDifferentShadowPriors(float pitch, int zoom)
    {
        var baseline = new SpatialServo(pitch, 200, estimatedZoom: zoom, modelFirst: true);
        var learning = new LiveLearning();
        var live = new SpatialServo(pitch, 200, learning, zoom, modelFirst: true);
        var memory = new TravelMemory();
        memory.Observe(new(320, 0), pitch, zoom, 1.65f);
        var shadow = new ShadowNavigation(pitch, 200, learning, zoom, memory);
        Queue<float> delay = new(new float[5]);
        float x = 320;
        Guidance drive = default;
        for (int t = 0; t <= 8000; t += 16)
        {
            var s = Point(x, pitch);
            drive = live.Update(s, t, 6);
            shadow.Observe(s, t, 6, drive, live.ProjectedPitch, true, 3f);
            Assert.Equal(baseline.Update(s, t, 6), drive);
            if (drive.Phase is DrivePhase.Aligned or DrivePhase.Lost) break;
            delay.Enqueue(SolResponse.Velocity(drive.Stick, pitch, zoom).X);
            x -= .016f * delay.Dequeue();
        }
        Assert.Equal(DrivePhase.Aligned, drive.Phase);
        Assert.True(shadow.Opening!.Gain > 1);
        Assert.True(shadow.Diverged);
        Assert.True(shadow.Pairs > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LearnOnlyFromSettledVisualEvidenceAndScoreActualContact(bool clean)
    {
        var memory = new TravelMemory();
        var shadow = new ShadowNavigation(.7f, 100, new(), 50, memory);
        var stick = new Vector2(.16f, 0);
        float speed = SolResponse.Velocity(stick, .7f, 50).X;
        float origin = speed * .407f;
        void Frame(int t, float x, DrivePhase phase, bool reliable = true)
        {
            var drive = new Guidance(phase, phase == DrivePhase.Steer ? stick : default, new(5, 0), default, "");
            shadow.Observe(Point(x, .7f) with { Reacquired = !reliable }, t, 0, drive, .7f, false, 0);
        }
        Frame(0, origin, DrivePhase.Acquire);
        for (int t = 20; t < 420; t += 20)
            Frame(t, origin - speed * .001f * SolResponse.TravelMs(t-20, .16f), DrivePhase.Steer);
        Frame(420, speed * .077f, DrivePhase.Settle);
        for (int t = 440; t < 680; t += 20) Frame(t, 0, DrivePhase.Settle, clean || t != 540);
        Frame(680, 0, DrivePhase.Aligned);
        Assert.Equal(clean ? 1 : 0, shadow.Pairs);
        Assert.Equal(clean ? 1 : 0, TravelMemory.Decode(memory.Encode()).Samples);
        Assert.Contains(clean ? "g9BrakePx=" + 0f.ToString("F2") : "g9BrakePx=na", shadow.Summary());
    }

    [Fact]
    public void SpeedMemorySurvivesOnlyValidDataAndDoesNotCrossTiltBands()
    {
        var m = new TravelMemory();
        m.Observe(Vector2.UnitY, .34f, 60, 1.6f);
        var copy = TravelMemory.Decode(m.Encode());
        Assert.True(copy.Estimate(Vector2.UnitY, .34f, 60) > 1.2f);
        Assert.Equal(1, copy.Estimate(Vector2.UnitY, .98f, 60));
        Assert.Equal(0, TravelMemory.Decode(m.Encode()[4..]).Samples);
    }
}
