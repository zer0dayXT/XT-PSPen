using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class ProjectionTests
{
    static readonly SystemProjection View = new(new(12, -118), 69, .64f, 2);

    [Fact]
    public void ReplaysReservedArrakisTap()
    {
        var pulse = View.Plan(View.Star)!.Value;
        Assert.InRange(pulse.Duration, 569, 573);
        Assert.Equal(.4f, pulse.Stick.Length(), 5);
        Assert.InRange(pulse.Stick.X, .072f, .079f);
        Assert.True(pulse.Stick.Y < -.39f);
        var pan = new TapPan(View.Star / 1480, true);
        Assert.Equal(pulse, pan.Plan(Profile.Assignments(), measured: pulse));
        Assert.Equal(pulse.Duration, pan.HoldMs);
        pan.EndHold();
        Assert.Equal(0, pan.HoldMs);
    }

    [Fact]
    public void TracksTheSamePointInPlaneCoordinates()
    {
        var after = View with { Star = new(13, -12) };
        Vector2 residual = View.Remaining(View.Star, after)!.Value;
        Assert.True(Vector2.Distance(after.Star, residual) < .001f);
        var tap = new Vector2(-30, 20);
        Vector2 updated = View.Remaining(tap, after)!.Value;
        Assert.True(Vector2.Distance(View.Plane(updated) - View.Plane(tap),
            View.Plane(after.Star) - View.Plane(View.Star)) < .001f);
        Assert.Null(View.Remaining(tap, after with { Radius = 76 }));
        Assert.Null(View.Remaining(tap, after with { Pitch = .51f }));
    }

    [Fact]
    public void UnsupportedGeometryReturnsToExistingPlanner()
    {
        Assert.Null(SystemProjection.Detect(new int[960 * 600]));
        Assert.Null(SystemProjection.Detect([]));
        Assert.Null(View.Plan(new(6000, 0)));
        Assert.Null(View.Plan(new(float.NaN, 10)));
        Assert.Null((View with { Radius = 28 }).Plan(new(42, 0)));
        Assert.Null((View with { Confidence = .1f }).Plan(new(42, 0)));
    }

    [Fact]
    public void DirectionAndTimingHaveIndependentCalibration()
    {
        var right = View.Plan(new(103, 0))!.Value;
        Assert.Equal(420, right.Duration);
        Assert.Equal(0, right.Stick.Y);
        Assert.True(View.Plan(new(0, 103))!.Value.Duration > right.Duration);
        Assert.True(View.Plan(new(0, -103))!.Value.Duration > View.Plan(new(0, 103))!.Value.Duration);
        Assert.True(View.Plan(new(-70, 44.8f))!.Value.Duration < View.Plan(new(70, 44.8f))!.Value.Duration);
        Assert.Equal(780, View.Plan(new(312, 0))!.Value.Duration);
    }
}
