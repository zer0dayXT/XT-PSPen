using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class VerticalForecastTests
{
    const float K = .001035f;
    static float Project(float z) => z / (1 - K * z);

    [Theory]
    [InlineData(-540, 800)]
    [InlineData(260, -600)]
    public void ReprojectsMedianAtLatestRowWithUnevenTiming(float start, float speed)
    {
        var forecast = new VerticalForecast();
        // One interval is 25% faster. Earlier pitch estimates also vary.
        foreach (int t in new[] { 0, 38, 90 })
        {
            float elapsed = t == 90 ? 103 : t;
            forecast.Observe(8000000000L + t, Project(start + speed * elapsed / 1000), .00108f, speed);
            Assert.Null(forecast.Speed);
        }
        float z = start + speed * .168f;
        float y = Project(z);
        forecast.Observe(8000000155L, y, K, speed);
        Assert.NotNull(forecast.Speed);
        var predicted = LiveGeometry.Predict(new(0, y), new(0, forecast.Speed.Value * .083f), K);
        Assert.InRange(Math.Abs(predicted.Y - Project(z + speed * .083f)), 0, .002f);
    }

    [Theory]
    [InlineData(-300, -285, -285, -270)] // held still
    [InlineData(-300, -285, -290, -275)] // reversed
    [InlineData(-300, -285, -270, -266)] // braking
    [InlineData(250, 245, 220, 195)]     // accelerating
    [InlineData(-830, -825, -820, -815)] // horizon
    [InlineData(-300, -285, -270, -255, .00094f)]
    [InlineData(-300, -285, -270, -255, K, 1601)]
    public void RejectsUnsupportedWindows(float a, float b, float c, float d, float k = K, float speed = 300)
    {
        var forecast = new VerticalForecast();
        foreach (var (time, y) in new[] { (0, a), (50, b), (100, c), (150, d) })
            forecast.Observe(time, y, k, speed);
        Assert.Null(forecast.Speed);
    }

    [Theory]
    [InlineData(37)]
    [InlineData(66)]
    public void IrregularIntervalRequiresThreeFreshIntervals(int gap)
    {
        var forecast = new VerticalForecast();
        for (int i = 0; i <= 3; i++)
            forecast.Observe(i * 50, -400 + i * 10, K, 200);
        Assert.NotNull(forecast.Speed);
        for (int i = 0; i <= 3; i++)
        {
            forecast.Observe(150 + gap + i * 50, -360 + i * 10, K, 200);
            Assert.Equal(i == 3, forecast.Speed.HasValue);
        }
    }

    static SpatialSample Point(float y, float x = 0, float k = K) =>
        new(new(x, y), new Vector2[25], .95f, 0, 1, 0) { Gradient = k };

    static SpatialServo Start(SpatialSample p)
    {
        var servo = new SpatialServo(LiveGeometry.Pitch(p.Gradient), 200);
        servo.Update(p, 0, 6);
        servo.Update(p, 16, 6);
        Assert.Equal(DrivePhase.Steer, servo.Update(p, 32, 6).Phase);
        return servo;
    }

    [Theory]
    [InlineData(-400, 600)]
    [InlineData(280, -500)]
    public void ServoForecastsBothDirectionsThenFallsBackToIndependentFilter(float start, float rate)
    {
        var servo = Start(Point(Project(start)));
        float previous = Project(start), ema = 0;
        for (int i = 1; i <= 9; i++)
        {
            float z = start + rate * (i * .016f);
            float y = Project(z);
            var drive = servo.Update(Point(y), 32 + 16 * i, 6);
            Assert.Equal(DrivePhase.Steer, drive.Phase);
            Assert.Equal(i == 9, servo.UsingPlaneSpeed);
            if (i % 3 != 0) continue;
            ema = float.Lerp(ema, (y - previous) * (1000f / 48), .72f);
            previous = y;
            if (i != 9) continue;
            float expected = Project(z + rate * .083f);
            Assert.InRange(Math.Abs(drive.Stop.Y - expected), 0, .002f);
            Assert.True(Math.Abs(servo.BaselineStopY - expected) > .5f);
        }
        var weak = servo.Update(Point(previous) with { Confidence = .6f }, 192, 6);
        Assert.False(servo.UsingPlaneSpeed);
        Assert.Equal(ema, weak.Velocity.Y, .001f);
        Assert.Equal(1, servo.PlaneUpdates);
        Assert.Equal(DrivePhase.Steer, weak.Phase);
    }

    [Theory]
    [InlineData(0, 0, .000065f)] // overhead
    [InlineData(200, 0, K)]      // diagonal target
    [InlineData(0, 4, K)]        // drifting sideways
    public void OtherViewsAndDirectionsKeepIndependentFallback(float x, float dx, float k)
    {
        var servo = Start(Point(-300, x, k));
        var ema = Vector2.Zero;
        for (int i = 1; i <= 12; i++)
        {
            var p = Point(-300 + 6 * i, x + dx * i, k);
            var drive = servo.Update(p, 32 + 16 * i, 6);
            if (i % 3 == 0) ema = Vector2.Lerp(ema, new Vector2(dx, 6) * 3 * (1000f / 48), .72f);
            Assert.Equal(LiveGeometry.Predict(p.Target, ema * (83 * .001f), k), servo.Geometry4Stop);
            Assert.Equal(i >= 9, servo.UsingPlaneSpeed);
            if (i < 9) Assert.Equal(ema, drive.Velocity);
        }
        Assert.Equal(2, servo.PlaneUpdates);
    }

    [Fact]
    public void BrakeReleasesStickAndCannotContaminateCorrection()
    {
        var servo = Start(Point(-115));
        Guidance drive = default;
        for (int i = 1; i <= 9; i++)
            drive = servo.Update(Point(-115 + i * 8), 32 + i * 16, 6);
        Assert.Equal(DrivePhase.Settle, drive.Phase);
        Assert.True(servo.UsingPlaneSpeed);
        Assert.Equal(Vector2.Zero, drive.Stick);
        for (int i = 1; i <= 14; i++)
        {
            drive = servo.Update(Point(i <= 3 ? -43 + 8 * i : -19), 176 + 16 * i, 6);
            Assert.False(servo.UsingPlaneSpeed);
        }
        Assert.Equal(DrivePhase.Steer, drive.Phase);
        Assert.Equal(Vector2.Zero, drive.Velocity);
        Assert.Equal(1, servo.PlaneUpdates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReferenceSwitchOrLossClearsForecastImmediately(bool lost)
    {
        var servo = Start(Point(-300));
        for (int i = 1; i <= 9; i++)
            servo.Update(Point(-300 + 6 * i), 32 + 16 * i, 6);
        Assert.True(servo.UsingPlaneSpeed);
        var drive = servo.Update(Point(-240) with { Orbit = !lost, WaitingForMap = lost }, 192, 6);
        Assert.False(servo.UsingPlaneSpeed);
        Assert.Equal(lost ? DrivePhase.Recover : DrivePhase.Steer, drive.Phase);
        if (lost) Assert.Equal(Vector2.Zero, drive.Stick);
    }
}
