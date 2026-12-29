using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class ModelNavigationTests
{
    static SpatialSample Point(Vector2 point, float pitch) => new(point, new Vector2[25], .95f, 0, 1, 0)
        { Gradient = LiveGeometry.Gradient(pitch), MeasuredPitch = pitch };

    [Theory]
    [InlineData(.34f, 1, 1667)]
    [InlineData(.34f, 100, 1695)]
    [InlineData(.985f, 1, 4732)]
    [InlineData(.985f, 100, 11302)]
    public void ReproducesFullStickCenterSpeeds(float pitch, int zoom, float expected)
    {
        foreach (int sign in new[] { -1, 1 })
        {
            var v = SolResponse.Velocity(sign * Vector2.UnitY, pitch, zoom);
            Assert.Equal(0, v.X);
            Assert.InRange(Math.Abs(v.Y * pitch - expected * sign), 0, .01f);
        }
    }

    [Fact]
    public void ResponseIsMonotoneAtEachMillisecondAndHoldsCruise()
    {
        foreach (float power in new[] { .08f, .20f, .40f, 1f })
        {
            float previous = 0;
            for (int i = 0; i <= 500; i++)
            {
                float v = SolResponse.TravelMs(i, power) - SolResponse.TravelMs(i-1, power);
                Assert.InRange(v, previous - .0001f, 1.0001f);
                if (i >= 206) Assert.Equal(1, v, 4);
                previous = v;
            }
        }
        // Equivalent ms read from synchronized tablet runs and wide sweeps.
        Assert.InRange(SolResponse.TravelMs(160, .16f), 87, 94);
        Assert.InRange(SolResponse.TravelMs(200, 1), 84, 91);
        Assert.InRange(SolResponse.TravelMs(280, 1), 163, 169);
    }

    [Fact]
    public void PlanPrecedesMotionAndChangesWithView()
    {
        int Time(float pitch, int zoom, int y)
        {
            var servo = new SpatialServo(pitch, 80, estimatedZoom: zoom, modelFirst: true);
            var point = Point(new(0, y), pitch);
            servo.Update(point, 0, 8);
            servo.Update(point, 16, 8);
            var command = servo.Update(point, 32, 8);
            Assert.Equal(Math.Sign(y), Math.Sign(command.Stick.Y));
            Assert.Equal(0, command.Stick.X);
            Assert.Equal(0, servo.Plan!.Updates);
            return servo.Plan.InitialMs;
        }
        Assert.True(Time(.985f, 1, 300) > 2 * Time(.985f, 100, 300));
        Assert.True(Time(.34f, 100, -300) > Time(.34f, 100, 300));
        Assert.True(Time(.34f, 1, 300) > Time(.34f, 100, 300));
    }

    [Theory]
    [InlineData(.34f, 1, .65f)]
    [InlineData(.34f, 100, 1.4f)]
    [InlineData(.75f, 50, .78f)]
    [InlineData(.985f, 100, .55f)]
    [InlineData(.985f, 1, 1.35f)]
    public void CorrectsWrongSpeedInAllOctants(float pitch, int zoom, float ratio)
    {
        // Independent plant with a pure 80 ms delay, a square response and
        // a different gain. Camera sees only the projected empty coordinate.
        float k = LiveGeometry.Gradient(pitch);
        for (int i = 0; i < 8; i++)
        {
            var servo = new SpatialServo(pitch, 200, estimatedZoom: zoom, modelFirst: true);
            var axis = Vector2.Transform(Vector2.UnitX, Matrix3x2.CreateRotation(i * MathF.PI / 4));
            var p = axis * 245;
            var ground = p / (1 + k * p.Y) / new Vector2(1, pitch);
            Queue<Vector2> queue = new(new Vector2[5]);
            Guidance drive = default;
            for (int t = 0; t <= 15000; t += 16)
            {
                var plane = ground * new Vector2(1, pitch);
                p = plane / (1 - k * plane.Y);
                drive = servo.Update(Point(p, pitch), t, 6);
                if (drive.Phase is DrivePhase.Aligned or DrivePhase.Lost) break;
                Assert.InRange(drive.Stick.Length(), 0, .231f);
                queue.Enqueue(drive.Stick);
                var stick = queue.Dequeue();
                ground -= stick * Vector2.Abs(stick) * (15000 * ratio * .016f);
            }
            Assert.True(drive.Phase == DrivePhase.Aligned,
                $"Angle {45*i} at {p} phase {drive.Phase} {drive.Reason} gain={servo.Plan!.Gain}");
            Assert.InRange(p.Length(), 0, 9);
            Assert.Equal(Vector2.Zero, drive.Stick);
            Assert.True(servo.Plan.Updates > 0);
        }
    }

    [Fact]
    public void PredictsAndLimitsExcessiveFrameTravelBeforeAnyMotion()
    {
        var servo = new SpatialServo(.985f, 200, estimatedZoom: 100, modelFirst: true);
        var point = Point(new(500, 0), .985f);
        servo.Update(point, 0, 6);
        servo.Update(point, 16, 6);
        var drive = servo.Update(point, 32, 6);
        Assert.InRange(SolResponse.Velocity(drive.Stick, .985f, 100).X, 830, 850);
        Assert.InRange(servo.Plan!.InitialMs, 587, 605);
        servo.Update(point with { PoseUncertain = true }, 48, 6);
        Assert.True(servo.Plan.VideoFallback);
        servo.Update(point, 64, 6);
        Assert.False(servo.Plan.VideoFallback);
    }

    [Fact]
    public void BlindFramesImmediatelyReleaseAndStaticVideoCannotCertifyArrival()
    {
        foreach (bool lost in new[] { true, false })
        {
            var servo = new SpatialServo(.8f, 200, modelFirst: true);
            var p = Point(new(110, 0), .8f);
            Guidance drive = default;
            for (int t = 0; t < 1200; t += 16)
            {
                bool blind = lost && t >= 160;
                drive = servo.Update(blind ? p with { Confidence = .1f } : p, t, 8);
                if (blind) Assert.Equal(Vector2.Zero, drive.Stick);
                Assert.NotEqual(DrivePhase.Aligned, drive.Phase);
            }
            Assert.Equal(DrivePhase.Lost, drive.Phase);
        }
    }
}
