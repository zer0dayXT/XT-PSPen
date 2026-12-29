using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class OrbitFlowTests
{
    [Theory]
    [InlineData(.001036f, .001f, 0, 70)]
    [InlineData(.000465f, .0005f, 36, 55)]
    public void RefinesPerspectiveBetweenGridSteps(float actual, float seed, float dx, float dy)
    {
        var warp = new PlaneWarp(actual, new(dx, dy));
        var pairs = new List<FlowPair>();
        for (int x = -840; x <= 840; x += 140)
            for (int y = -360; y <= 360; y += 90)
            {
                var p = new Vector2(x, y);
                pairs.Add(new(p, warp.Apply(p)));
                pairs.Add(new(p, p));
                pairs.Add(new(p, p + new Vector2(100, -35)));
            }
        float gradient = seed;
        var matches = pairs.ToArray();
        for (int step = 0; step < 5; step++)
            gradient = SpatialTracker.RefineGradient(matches, gradient, warp.Delta);
        Assert.InRange(Math.Abs(gradient - actual), 0, .000002f);
    }

    [Fact]
    public void SinglePointOrStationarySkyCannotDeterminePerspective()
    {
        const float k = .001f;
        Vector2 pan = new(0, 68);
        var point = new FlowPair(Vector2.Zero, pan);
        var repeated = Enumerable.Repeat(point, 100).ToArray();
        Assert.Equal(k, SpatialTracker.RefineGradient(repeated, k, pan));
        Assert.Equal(k, SpatialTracker.RefineGradient([point], k, pan));
        Assert.Equal(k, SpatialTracker.RefineGradient(new FlowPair[100], k, pan));
    }

    // A stationary star field with an anti-aliased orbit translating beneath it.
    static byte[] Frame(float shift, bool draw = true)
    {
        const int w = SpatialTracker.Width;
        var random = new Random(22);
        var frame = new byte[w * SpatialTracker.Height];
        Array.Fill(frame, (byte)1);
        for (int i = 0; i < 320; i++)
        {
            int z = random.Next(90, 480) * w + random.Next(90, 740);
            frame[z] = 88;
            frame[z + 1] = 50;
            frame[z + w] = 38;
        }
        if (!draw) return frame;
        var warp = new PlaneWarp(.00011f, new Vector2(0, shift));
        for (int i = 0; i < 2400; i++)
        {
            float x = i * .25f - 260;
            var p = warp.Apply(new Vector2(x * 2960 / 960, (-45 - .55f * x + .00043f * x * x) * 1848 / 600));
            int u = (int)MathF.Round(p.X * 960 / 2960 + 480);
            float v = p.Y * 600 / 1848 + 300;
            if (v < 2 || v > 597 || u >= w) continue;
            int k = (int)v * w + u;
            frame[k] = (byte)(1 + 18 * (1 - v % 1));
            frame[k + w] = (byte)(1 + 18 * (v % 1));
        }
        return frame;
    }

    [Fact]
    public void ModelSeedCanFindDisplacedArcButCannotCreateOne()
    {
        var tap = new Vector2(0, -600);
        var tracker = new SpatialTracker(Frame(0), tap, .76f);
        for (int i = 0; i < 5; i++) tracker.Observe(Frame(0));
        for (int i = 1; i <= 12; i++) tracker.Observe(Frame(i * 12));
        var predicted = new PlaneWarp(.00011f, new(0, 245)).Apply(tap);
        Assert.False(tracker.Observe(Frame(0, false), predicted: predicted).Reliable);
        var again = tracker.Observe(Frame(245), predicted: predicted);
        Assert.True(again.Reliable && again.Orbit && again.Reacquired);
        Assert.InRange(Vector2.Distance(again.Target, predicted), 0, 18);
    }

    [Fact]
    public void FollowsMovingOrbitOverStaticStarsAndStopsWhenItDisappears()
    {
        var tap = new Vector2(0, -600);
        var tracker = new SpatialTracker(Frame(0), tap, .76f);
        for (int i = 0; i < 5; i++) Assert.False(tracker.Observe(Frame(0)).Orbit);
        for (int i = 1; i <= 16; i++)
        {
            var s = tracker.Observe(Frame(i * 12));
            Assert.True(s.Reliable);
            if (i < 3) continue;
            Assert.True(s.Orbit);
            var expected = new PlaneWarp(.00011f, new(0, i * 12)).Apply(tap);
            Assert.InRange(Vector2.Distance(s.Target, expected), 0, 18);
        }
        Assert.False(tracker.Observe(Frame(0, false)).Reliable);
    }

    [Fact]
    public void LowerTargetsKeepPointTracking()
    {
        var tracker = new SpatialTracker(Frame(0), new(0, 420), .76f);
        for (int i = 0; i <= 7; i++)
            Assert.False(tracker.Observe(Frame(i * 12)).Orbit);
    }

    [Fact]
    public void WeakFramesStayNeutralWithoutMasqueradingAsMissingVideo()
    {
        var servo = new SpatialServo(.76f);
        var strong = new SpatialSample(new(0, -550), new Vector2[25], 1, 0, 1, 1);
        for (int t = 0; t < 100; t += 20) servo.Update(strong, t, 0);
        for (int t = 100; t <= 300; t += 20)
        {
            var pause = servo.Update(strong with { Confidence = 0 }, t, 0);
            Assert.Equal(DrivePhase.Recover, pause.Phase);
            Assert.Equal(Vector2.Zero, pause.Stick);
        }
        var result = servo.Update(strong, 500, 0);
        Assert.Equal("Video gap", result.Reason);
        Assert.Equal(Vector2.Zero, result.Stick);
    }

    [Fact]
    public void UsesMeasuredPerspectiveOnlyForHighTargets()
    {
        foreach (float y in new[] { -600f, 600f })
        {
            var servo = new SpatialServo(.76f);
            for (int i = 0; i < 15; i++)
                servo.Update(new SpatialSample(new(80, y), new Vector2[24], .95f, 1, 1, 1)
                { PlaneTravel = 52, Gradient = .001f }, i * 20, 0);
            if (y < 0) Assert.InRange(servo.ProjectedPitch, .34f, .45f);
            else Assert.Equal(.76f, servo.ProjectedPitch);
        }
    }
}
