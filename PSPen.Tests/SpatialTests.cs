using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SpatialTests
{
    [Theory]
    [InlineData(.36f, 35, -11, 1.004f)]
    [InlineData(.75f, -23, 24, .995f)]
    [InlineData(.90f, -12, -38, 1)]
    public void EmptyPointIsTransportedWithoutAttractingItToFeatures(float pitch, float dx, float dy, float scale)
    {
        var warp = new PlaneWarp(SystemProjection.Gradient(pitch), new(dx, dy), scale);
        Vector2 tap = new(416, 105);
        var pairs = new List<FlowPair>();
        for (int x = -700; x <= 700; x += 200)
            for (int y = -320; y <= 410; y += 180)
            {
                var a = new Vector2(x, y);
                pairs.Add(new(a, warp.Apply(a)));
                pairs.Add(new(a, a));
                pairs.Add(new(a, a + new Vector2(x * .1f, y * .1f)));
            }
        var result = SpatialTracker.Fit(pairs.ToArray(), tap, warp.K, warp.Apply(tap));
        Assert.True(result.Reliable);
        Assert.InRange(Vector2.Distance(result.Target, warp.Apply(tap)), 0, .9f);
    }

    [Fact]
    public void TracksEmptyPixelAcrossKeyFrames()
    {
        var random = new Random(511);
        var baseFrame = new byte[960 * 600];
        for (int i = 0; i < baseFrame.Length; i++) baseFrame[i] = (byte)random.Next(10, 95);
        for (int y = 310; y < 375; y++) Array.Fill(baseFrame, (byte)10, y * 960 + 510, 120);
        var tap = new Vector2(250, 142);
        var tracker = new SpatialTracker(baseFrame, tap, .93f);
        var frame = new byte[baseFrame.Length];
        for (int i = 0; i <= 16; i++)
        {
            Array.Copy(baseFrame, i * 2, frame, 0, frame.Length - i * 2);
            var s = tracker.Observe(frame);
            Assert.True(s.Reliable);
            Assert.InRange(Vector2.Distance(s.Target, tap - new Vector2(i * 2 * 2960f / 960, 0)), 0, 5);
            if (i == 16) Assert.True(s.Keys > 1);
        }
        Assert.False(tracker.Observe(new byte[frame.Length]).Reliable);
    }

    static SpatialSample Sample(float x, float y = 0) => new(new(x, y), new Vector2[12], 1, 1, 1, 1);

    [Fact]
    public void SteersBrakesAndWaitsForProofOfArrival()
    {
        var s = new SpatialServo(.8f);
        for (int i = 0; i < 3; i++) s.Update(Sample(193, 10), 20 * i, 0);
        var command = s.Update(Sample(170, 9), 100, 0);
        Assert.True(command.Stick.X > 0 && command.Stick.Y > 0);
        for (int t = 120; t < 400; t += 20) command = s.Update(Sample(220 - .5f * t), t, 0);
        Assert.Equal(DrivePhase.Settle, command.Phase);
        Assert.Equal(Vector2.Zero, command.Stick);
        for (int t = 400; t <= 660; t += 20) command = s.Update(Sample(3), t, 0);
        Assert.Equal(DrivePhase.Aligned, command.Phase);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(200, 1)]
    public void WeakOrStaleFramesImmediatelyRelease(int age, float confidence)
    {
        var servo = new SpatialServo(.5f);
        for (int t = 0; t < 100; t += 20) servo.Update(Sample(300), t, 0);
        Assert.Equal(Vector2.Zero, servo.Update(Sample(290) with { Confidence = confidence }, 100, age).Stick);
        Assert.Equal(Vector2.Zero, servo.Update(Sample(260), 120, 0).Stick);
        Assert.Equal(DrivePhase.Lost, servo.Update(Sample(240), 300, 0).Phase);
    }

    [Fact]
    public void RecoveryWaitsForStationaryReliableReference()
    {
        var servo = new SpatialServo(.35f);
        for (int t = 0; t < 100; t += 20) servo.Update(Sample(300), t, 0);
        var enough = Sample(270) with { Features = new Vector2[25] };
        Assert.Equal(DrivePhase.Recover, servo.Update(enough with { Confidence = 0 }, 100, 0).Phase);
        for (int t = 120; t < 320; t += 20) Assert.Equal(default, servo.Update(enough, t, 0).Stick);
        Assert.Equal(DrivePhase.Steer, servo.Update(enough, 320, 0).Phase);
    }

    [Fact]
    public void FrozenStreamDoesNotHoldStick()
    {
        var servo = new SpatialServo(.7f);
        Guidance g = default;
        for (int i = 0; i < 35; i++) g = servo.Update(Sample(300), i * 20, 0);
        Assert.Equal(DrivePhase.Lost, g.Phase);
        Assert.Equal(Vector2.Zero, g.Stick);
    }
}
