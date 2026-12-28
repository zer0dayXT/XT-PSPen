using System.Numerics;
using NeuralProbe;
using PSPen.Core;

namespace PSPen.Tests;

public class NeuralFusionTests
{
    static SpatialSample Point(float x, float y) =>
        new(new(x, y), new Vector2[25], .86f, 1, 1, 3);

    [Fact]
    public void NeverRestartsWhenThePrimaryTrackerStops()
    {
        var weak = Point(560, -225) with { Confidence = .3f };
        var prediction = Point(0, 0);
        var combined = Fusion.Combine(weak, prediction, prediction, 10);
        Assert.Same(weak, combined);
        Assert.False(combined.Reliable);
    }

    [Fact]
    public void RejectsStaleContradictoryOrNonfiniteHints()
    {
        var raw = Point(500, -120);
        var hint = Point(502, -121);
        Assert.Same(raw, Fusion.Combine(raw, hint, null, 112));
        Assert.Same(raw, Fusion.Combine(raw, hint, Point(10, -20), 8));
        Assert.Same(raw, Fusion.Combine(raw, hint with { Scale = 1.1f }, null, 8));
        Assert.Same(raw, Fusion.Combine(raw, hint with { Scale = float.NaN }, null, 8));
        Assert.Same(raw, Fusion.Combine(raw, hint with { Scatter = float.NaN }, null, 8));
        Assert.Same(raw, Fusion.Combine(raw, Point(512, -105), null, 8));
        Assert.Same(raw, Fusion.Combine(raw, Point(float.NaN, 0), null, 8));
        Assert.Same(raw, Fusion.Combine(raw, hint with { Features = [] }, null, 8));
    }

    [Fact]
    public void EmptyCoordinateReceivesBoundedCorrectionWithoutInflatingConfidence()
    {
        var raw = Point(-440, -395);
        var result = Fusion.Combine(raw, Point(-437, -395), null, 6);
        Assert.Equal(raw.Confidence, result.Confidence);
        Assert.Equal(raw.Keys, result.Keys);
        Assert.InRange(result.Target.X, -439.99f, -439f);
        Assert.Equal(raw.Target.Y, result.Target.Y, 3);
        Assert.Same(raw.Features, result.Features);
    }
}
