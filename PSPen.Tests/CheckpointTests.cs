using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class CheckpointTests
{
    static readonly SystemProjection View = new(new(-183, -109), 120, .57f, 1.7f);
    static readonly byte[] Blank = new byte[960 * 600];

    [Theory]
    [InlineData(-800, 145)]
    [InlineData(831, 24)]
    [InlineData(52, -292)]
    [InlineData(-246, 88)]
    [InlineData(114, 315)]
    public void DistantTapsStopAtAnIntermediatePoint(float x, float y)
    {
        Vector2 target = new(x, y);
        var step = Checkpoint.Create(target, Blank, View)!;
        Assert.NotNull(step);
        Assert.Equal(.4f, step.Pulse.Stick.Length(), 5);
        Assert.True(Vector2.Dot(step.Pulse.Stick, target) > 0);
        Assert.True(step.Expected.Length() > 11 && step.Expected.Length() < target.Length());
        Assert.True(step.CanContinue(step.Expected));
        Assert.InRange(step.Pulse.Duration, 65, 780);
    }

    [Fact]
    public void NoBlindRetryOrRunawayCorrection()
    {
        Vector2 target = new(117, -8);
        var leg = Checkpoint.Create(target, Blank, View)!;
        Assert.False(leg.CanContinue(target));
        Assert.False(leg.CanContinue(new(-128, 10)));
        Assert.False(leg.CanContinue(new(2, 7)));
        Assert.False(leg.CanContinue(new(110, 40)));
        Assert.Null(leg.Measure(Blank, null));
        Assert.Null(leg.Measure(Blank, View with { Pitch = .7f }));
        Assert.Null(Checkpoint.Create(target, Blank, null));
        Assert.Null(Checkpoint.Create(target, Blank, View, Checkpoint.Limit + 1));
        Assert.False(Checkpoint.Create(target, Blank, View, Checkpoint.Limit)!.CanContinue(new(52, 0)));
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
                end[x - 40 + y * 960] = value;
            }
        var target = new Vector2(370, 0);
        var leg = Checkpoint.Create(target, image, null)!;
        var sample = leg.Measure(end, null);
        Assert.NotNull(sample);
        Assert.True(sample.Value.Local);
        Assert.InRange(sample.Value.Residual.X, 246, 247);
        Assert.True(leg.CanContinue(sample.Value.Residual));
        Assert.Null(leg.Measure(Blank, null));
        var duplicate = new byte[960 * 600];
        for (int y = 265; y <= 335; y++)
            for (int x = 565; x <= 635; x++)
            {
                duplicate[x + y * 960] = image[x + y * 960];
                duplicate[x - 80 + y * 960] = image[x + y * 960];
            }
        Assert.Null(leg.Measure(duplicate, null));
    }

    [Fact]
    public void CloseTapPreservesMeasuredTiming()
    {
        Vector2 target = new(126, 10);
        var leg = Checkpoint.Create(target, Blank, View)!;
        Assert.Equal(View.Plan(target)!.Value, leg.Pulse);
        Assert.Equal(Vector2.Zero, leg.Expected);
        var end = View with { Star = View.Screen(View.Plane(View.Star) - View.Plane(target)) };
        var landed = leg.Measure(Blank, end);
        Assert.NotNull(landed);
        Assert.True(landed.Value.Residual.Length() < .01f);
    }
}
