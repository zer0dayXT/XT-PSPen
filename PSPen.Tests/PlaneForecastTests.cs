using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class PlaneForecastTests
{
    static SpatialSample Point(Vector2 p, float k) =>
        new(p, new Vector2[25], .95f, 0, 1, 0) { Gradient = k };

    [Theory]
    [InlineData(.34f)]
    [InlineData(.52f)]
    [InlineData(.76f)]
    [InlineData(.98f)]
    public void PredictsEmptySpaceInEveryDirectionAndComparesAtFrameTime(float pitch)
    {
        float k = LiveGeometry.Gradient(pitch);
        for (int angle = 0; angle < 360; angle += 10)
        {
            var axis = Vector2.Transform(Vector2.UnitX, Matrix3x2.CreateRotation(angle * MathF.PI / 180));
            // Independent constant translation on the ground, projected at
            // each observation. The target need not be a visible feature.
            Vector2 At(int ms)
            {
                var plane = axis * (310 - ms * .40f);
                return plane / (1 - k * plane.Y);
            }
            var servo = new SpatialServo(pitch, 200);
            servo.Update(Point(At(0), k), 0, 5);
            servo.Update(Point(At(0), k), 16, 5);
            for (int i = 0; i <= 15; i++)
            {
                var drive = servo.Update(Point(At(i * 16), k), 32 + i * 16, 5);
                Assert.Equal(DrivePhase.Steer, drive.Phase);
                if (i < 9 || i % 3 != 0) continue;
                Assert.True(servo.UsingPlaneSpeed, $"Pitch {pitch}, angle {angle}");
                var endpoint = At(i * 16 + 82);
                Assert.InRange(Vector2.Distance(endpoint, servo.Geometry5Stop), 0, .003f);
                Assert.True(Vector2.Distance(endpoint, drive.Stop) <=
                    Vector2.Distance(endpoint, servo.Geometry4Stop) + .003f);
            }
            Assert.Equal(1, servo.ForecastPairs);
            Assert.InRange(servo.Geometry5Error, 0, .003f);
        }
    }

    [Fact]
    public void RejectsTurnsPausesReversalsAndAbruptSpeedChanges()
    {
        foreach (var last in new Vector2[] { new(0, 20), new(0, 0), new(-20, 0), new(45, 0) })
        {
            PlaneForecast forecast = default;
            for (int i = 0; i <= 3; i++)
                forecast.Observe(i * 50, new(-200 + 20 * i, 70), .0009f, new(400, 0));
            Assert.NotNull(forecast.Velocity);
            forecast.Observe(200, new Vector2(-140, 70) + last, .0009f, new(400, 0));
            Assert.Null(forecast.Velocity);
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(.00105f, 1)]
    [InlineData(.00105f, 1650)]
    public void RejectsInvalidGeometryHorizonAndOverspeed(float k, float speed)
    {
        PlaneForecast forecast = default;
        for (int i = 0; i <= 3; i++)
            forecast.Observe(i * 50, new(300 - 16 * i, speed == 1 ? -825 : -200), k, new(speed, 0));
        Assert.Null(forecast.Velocity);
    }

    [Fact]
    public void RelocalizationFlushesBothPredictionsAndPendingPair()
    {
        var servo = new SpatialServo(.6f);
        for (int i = -2; i <= 15; i++)
        {
            var point = Point(new(-300 + Math.Max(0, i) * 5, 90), .0005f);
            servo.Update(point with { Reacquired = i == 10 }, 32 + i * 16, 8);
            Assert.Equal(i == 9, servo.UsingPlaneSpeed);
        }
        Assert.Equal(1, servo.Relocalizations);
        Assert.Equal(0, servo.ForecastPairs);
    }

    [Fact]
    public void LostFrameWhileBrakingRequiresStableRecoveryBeforeArrival()
    {
        var servo = new SpatialServo(.76f);
        for (int i = 0; i <= 4; i++) servo.Update(Point(new(32, 0), .000325f), i * 16, 8);
        var near = Point(new(7, 0), .000325f);
        Assert.Equal(DrivePhase.Settle, servo.Update(near, 80, 8).Phase);
        var weak = servo.Update(near with { Confidence = .2f }, 96, 8);
        Assert.Equal(DrivePhase.Recover, weak.Phase);
        Assert.Equal(Vector2.Zero, weak.Stick);
        for (int i = 112; i <= 304; i += 16)
        {
            var waiting = servo.Update(near, i, 8);
            Assert.Equal(DrivePhase.Recover, waiting.Phase);
            Assert.Equal(Vector2.Zero, waiting.Stick);
        }
        Assert.Equal(DrivePhase.Aligned, servo.Update(near, 320, 8).Phase);
    }
}
