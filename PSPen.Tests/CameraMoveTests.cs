using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class CameraMoveTests
{
    [Fact]
    public void ProTimingIsDefaultAndConsoleChoicePersists()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        Assert.True(profiles.Active.ProCamera);
        profiles.Active.ProCamera = false;
        Assert.False(Profiles.Decode(profiles.Encode()).Active.ProCamera);
    }

    [Fact]
    public void ReplaysSingleHoldProValidation()
    {
        var pro = SystemProjection.ProDefault with { Radius = 169, Pitch = .91f };
        var move = CameraMove.Create(new(-94.53f, 256.83f), Blank, pro)!;
        Assert.Equal(119, move.Pulse.Duration);
        Assert.Equal(.4f, move.Pulse.Stick.Length(), 5);
        Assert.True(move.Pulse.Stick.X < 0 && move.Pulse.Stick.Y > 0);
    }

    [Fact]
    public void ProUsesSameRampForTheSamePlaneDistanceAtTwoTilts()
    {
        var near = SystemProjection.ProDefault with { Radius = 165 };
        var tilted = near with { Pitch = .90f };
        Vector2 plane = new(0, 265);
        Assert.Equal(near.Plan(near.Screen(plane)), tilted.Plan(tilted.Screen(plane)));
        Assert.InRange(tilted.Plan(tilted.Screen(plane))!.Value.Duration, 117, 135);
        Assert.Null(near.Remaining(plane, SystemProjection.ProDefault));
        Assert.Null(SystemProjection.ProDefault.Remaining(plane, near));
    }

    static readonly SystemProjection View = new(new(-183, -109), 120, .57f, 1.7f);
    static readonly byte[] Blank = new byte[960 * 600];

    [Theory]
    [InlineData(-800, 145)]
    [InlineData(831, 24)]
    [InlineData(52, -292)]
    [InlineData(-246, 88)]
    [InlineData(114, 315)]
    public void DistantTapsGetOneFullDuration(float x, float y)
    {
        Vector2 target = new(x, y);
        var step = CameraMove.Create(target, Blank, View)!;
        Assert.NotNull(step);
        Assert.Equal(.4f, step.Pulse.Stick.Length(), 5);
        Assert.True(Vector2.Dot(step.Pulse.Stick, target) > 0);
        Assert.Equal(View.Plan(target)!.Value, step.Pulse);
        Assert.True(step.Pulse.Duration > View.Plan(target / 2)!.Value.Duration);
    }

    [Fact]
    public void NoArrivalFromRearrangedFleetLabelsOrIncompatibleAngles()
    {
        Vector2 target = new(117, -8);
        var move = CameraMove.Create(target, Blank, View)!;
        Assert.Null(move.Measure(Blank, null));
        Assert.Null(move.Measure(Blank, View with { Pitch = .7f }));
        Assert.Null(CameraMove.Create(target, Blank, null));
        var sol = new SystemProjection(target, 0, .76f, 1, CameraProfile.Sol);
        Assert.Null(CameraMove.Create(target, Blank, sol)!.Measure(Blank, sol with { Star = default }));
    }

    [Fact]
    public void RampInvertsAccelerationAndCruise()
    {
        var ramp = new CameraRamp(820, 570);
        Assert.Equal(.4f, ramp.MotionSeconds(.5f * 820 * .4f * .4f), 5);
        Assert.Equal(1.2f, ramp.MotionSeconds(570 * (1.2f - .5f * 570 / 820)), 5);
    }

    [Theory]
    [InlineData(374, 0, 964)]
    [InlineData(-379, 0, 962)]
    [InlineData(0, 370, 961)]
    [InlineData(214, 214, 935)]
    [InlineData(-213, 213, 799)]
    [InlineData(458, 0, 1117)]
    public void InvertsMeasuredArrakisTravel(float x, float y, int actual)
    {
        var pose = View with { Pitch = .36f, Radius = 127 };
        var plan = pose.Plan(pose.Screen(new Vector2(x, y)))!.Value;
        Assert.InRange(plan.Duration, actual - 35, actual + 35);
        Assert.Equal(.4f, plan.Stick.Length(), 5);
    }

    [Theory]
    [InlineData(132, 89)]
    [InlineData(329, 143)]
    [InlineData(735, 255)]
    [InlineData(-1341, 416)]
    public void InvertsSolAxisTravel(float x, int actual)
    {
        var pose = new SystemProjection(default, 0, .76f, 1, CameraProfile.Sol);
        Assert.InRange(pose.Plan(new(x, 0))!.Value.Duration, actual - 15, actual + 15);
    }

    [Fact]
    public void DurationDoesNotDecreaseAsTargetGetsFarther()
    {
        foreach (var pose in new[] { View, new SystemProjection(default, 0, .76f, 1, CameraProfile.Sol) })
            foreach (var direction in new[] { Vector2.UnitX, Vector2.One, new Vector2(-1, 1) })
            {
                int prior = 0;
                for (int d = 10; d <= 850; d++)
                {
                    int ms = pose.Plan(pose.Screen(d * direction))!.Value.Duration;
                    Assert.True(ms >= prior);
                    prior = ms;
                }
            }
    }

    [Fact]
    public void FollowsLocalFeaturesWithoutAnOrbitAndRejectsDuplicateTargets()
    {
        byte[] image = new byte[960 * 600], end = new byte[960 * 600];
        var random = new Random(42);
        for (int y = 265; y <= 335; y++)
            for (int x = 565; x <= 635; x++)
            {
                byte value = (byte)random.Next(256);
                image[x + y * 960] = value;
                end[x - 120 + y * 960] = value;
            }
        var target = new Vector2(370, 0);
        var move = CameraMove.Create(target, image, View)!;
        var sample = move.Measure(end, null);
        Assert.NotNull(sample);
        Assert.True(sample.Value.Local);
        Assert.InRange(sample.Value.Residual.X, -.01f, .01f);

        Assert.Null(move.Measure(Blank, null));
        var duplicate = new byte[960 * 600];
        for (int y = 265; y <= 335; y++)
            for (int x = 565; x <= 635; x++)
            {
                duplicate[x - 160 + y * 960] = image[x + y * 960];
                duplicate[x - 80 + y * 960] = image[x + y * 960];
            }
        Assert.Null(move.Measure(duplicate, null));
    }

    [Fact]
    public void CloseTapPreservesMeasuredTiming()
    {
        Vector2 target = new(126, 10);
        var move = CameraMove.Create(target, Blank, View)!;
        Assert.Equal(View.Plan(target)!.Value, move.Pulse);

        var end = View with { Star = View.Screen(View.Plane(View.Star) - View.Plane(target)) };
        var landed = move.Measure(Blank, end);
        Assert.NotNull(landed);
        Assert.True(landed.Value.Residual.Length() < .01f);
    }
}
