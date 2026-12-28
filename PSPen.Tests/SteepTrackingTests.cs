using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SteepTrackingTests
{
    static readonly Vector2 Tap = new(-460, 0);
    static readonly float K = LiveGeometry.Gradient(.36f);

    // Independent layers. The whole map translates in the plane, while
    // sharp background stars remain fixed. Points and arcs can drop out
    // independently to exercise a change of reference in mid-pan.
    static byte[] Frame(float distance, bool points = true, bool arcs = true, float vertical = 0)
    {
        const int W = SpatialTracker.Width;
        var image = new byte[W * SpatialTracker.Height];
        Array.Fill(image, (byte)8);
        var noise = new Random(91);
        for (int i = 0; i < 130; i++)
        {
            int z = noise.Next(100, 470) * W + noise.Next(90, 735);
            image[z] = 76; image[z + 1] = 42; image[z + W] = 38;
        }
        var warp = new PlaneWarp(K, new(distance, vertical));
        if (arcs)
        {
            foreach (float slope in new[] { -.61f, .72f })
                for (int y = 100; y < 470; y++)
                {
                    float x = (slope < 0 ? -320 : 340) + slope * (y - 260) * 3;
                    var p = warp.Apply(new(x, (y - 300) * 3.08f));
                    float u = p.X * W / 2960 + 480;
                    int z = y * W + (int)u;
                    image[z] = (byte)(8 + 14 * (1 - u % 1));
                    image[z + 1] = (byte)(8 + 14 * (u % 1));
                }
        }
        if (points)
        {
            for (int y = 105; y < 460; y += 42)
                for (int x = 120; x < 710; x += 53)
                {
                    var p = warp.Apply(new((x - 480) * 2960f / W, (y - 300) * 3.08f));
                    float u = p.X * W / 2960 + 480;
                    float v = p.Y / 3.08f + 300;
                    if (u < 6 || u > W - 6 || v < 6 || v > SpatialTracker.Height - 6) continue;
                    for (int j = (int)v - 4; j <= v + 4; j++)
                        for (int i = (int)u - 4; i <= u + 4; i++)
                        {
                            float strength = Math.Max(0, 1 - ((i - u) * (i - u) + (j - v) * (j - v)) / 18);
                            if (strength > 0) image[j * W + i] = (byte)(8 + 112 * strength);
                        }
                }
        }
        return image;
    }

    [Fact]
    public void TransferFromPointsToOrbitAfterMovingAndRefresh()
    {
        var tracker = new SpatialTracker(Frame(0), Tap, .36f);
        SpatialSample? sample = null;
        for (int i = 0; i <= 16; i++) sample = tracker.Observe(Frame(i * 9));
        Assert.False(sample!.Orbit);
        Assert.True(sample.Keys >= 2, sample.ToString());
        Assert.True(sample.ArcConfirmed, sample.ToString());
        for (int i = 17; i <= 22; i++)
        {
            sample = tracker.Observe(Frame(i * 9, points: false));
            Assert.True(sample.Orbit && sample.Reliable, sample.ToString());
            Assert.InRange(Vector2.Distance(sample.Target, Tap + new Vector2(i * 9, 0)), 0, 6);
        }
        Assert.False(tracker.Observe(Frame(0, false, false)).Reliable);
    }

    [Fact]
    public void LostFirstMotionWaitsForMapAndRetainsOriginalTap()
    {
        var tracker = new SpatialTracker(Frame(0, arcs: false), Tap, .36f);
        var servo = new SpatialServo(.36f);
        Guidance drive = default;
        for (int t = 0; t <= 160; t += 20)
            drive = servo.Update(tracker.Observe(Frame(0, arcs: false)), t, 0);
        Assert.NotEqual(Vector2.Zero, drive.Stick);
        for (int t = 180; t <= 240; t += 20)
        {
            var empty = tracker.Observe(Frame(0, false, false));
            Assert.True(empty.WaitingForMap, empty.ToString());
            drive = servo.Update(empty, t, 0);
            Assert.Equal(DrivePhase.Recover, drive.Phase);
            Assert.Equal(Vector2.Zero, drive.Stick);
        }
        var stationary = tracker.Observe(Frame(0, arcs: false));
        Assert.False(stationary.Reliable);
        Assert.Equal(Vector2.Zero, servo.Update(stationary, 260, 0).Stick);
        for (int t = 280; t <= 440; t += 20)
        {
            var restored = tracker.Observe(Frame(20, arcs: false));
            Assert.True(restored.Reliable, restored.ToString());
            Assert.InRange(Vector2.Distance(restored.Target, Tap + new Vector2(20, 0)), 0, 3);
            drive = servo.Update(restored, t, 0);
            if (t < 390) Assert.Equal(Vector2.Zero, drive.Stick);
        }
        Assert.Equal(DrivePhase.Steer, drive.Phase);
        Assert.True(drive.Stick.X < 0);
    }

    [Fact]
    public void SteepUpperTargetWithNoVisibleSunSurvivesFirstMotionOcclusion()
    {
        Vector2 tap = new(394, -712);
        var tracker = new SpatialTracker(Frame(0, arcs: false), tap, .76f, .36f);
        var servo = new SpatialServo(.76f);
        for (int i = 0; i < 10; i++)
            servo.Update(tracker.Observe(Frame(0, arcs: false)), i * 20, 0);
        Assert.Equal(.36f, servo.ProjectedPitch);
        var release = servo.Update(tracker.Observe(Frame(0, false, false)), 200, 0);
        Assert.Equal(DrivePhase.Recover, release.Phase);
        Assert.Equal(Vector2.Zero, release.Stick);
        var coast = Frame(-12, arcs: false, vertical: 22);
        var expected = new PlaneWarp(K, new(-12, 22)).Apply(tap);
        Guidance drive = default;
        for (int t = 220; t <= 480; t += 20)
        {
            var sample = tracker.Observe(coast);
            Assert.True(sample.Reliable, sample.ToString());
            Assert.InRange(Vector2.Distance(expected, sample.Target), 0, 4);
            drive = servo.Update(sample, t, 0);
            Assert.True(drive.Phase != DrivePhase.Lost, $"{t} {drive.Reason} {sample}");
        }
        Assert.Equal(DrivePhase.Steer, drive.Phase);
        Assert.True(drive.Stick.X > 0 && drive.Stick.Y < 0);
    }

    [Fact]
    public void RefittingPerspectiveOnAStationaryUpperTargetIsNotProgress()
    {
        var servo = new SpatialServo(.36f);
        var sample = new SpatialSample(new(400, -712), new Vector2[25], 1, 0, 1, 1);
        Guidance drive = default;
        for (int t = 0; t < 650; t += 20)
            drive = servo.Update(sample with { Gradient = .00105f - t * .0000006f, PlaneTravel = 40 }, t, 0);
        Assert.Equal(DrivePhase.Lost, drive.Phase);
        Assert.Equal("No progress", drive.Reason);
        Assert.Equal(Vector2.Zero, drive.Stick);
    }

    [Fact]
    public void PersistentLossTimesOutAtNeutralAndCannotQueueSelection()
    {
        var servo = new SpatialServo(.36f);
        var sample = new SpatialSample(Tap, new Vector2[25], 1, 0, 1, 1);
        for (int t = 0; t < 100; t += 20) servo.Update(sample, t, 0);
        Guidance drive = default;
        for (int t = 100; t < 500; t += 20)
        {
            drive = servo.Update(sample with { Target = default, WaitingForMap = true }, t, 0);
            Assert.Equal(Vector2.Zero, drive.Stick);
            Assert.NotEqual(DrivePhase.Aligned, drive.Phase);
        }
        Assert.Equal(DrivePhase.Lost, drive.Phase);
        Assert.Equal("Map reference lost", drive.Reason);
        Assert.Equal(DrivePhase.Lost, servo.Update(sample, 500, 0).Phase);
    }
}
