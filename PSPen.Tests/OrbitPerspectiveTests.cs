using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class OrbitPerspectiveTests
{
    // Independent rasterization of four incomplete orbits. No bright core.
    static byte[] Arcs(float ratio, int rings = 4)
    {
        const int W = SpatialTracker.Width;
        var pixels = new byte[W * SpatialTracker.Height];
        Array.Fill(pixels, (byte)8);
        float k = LiveGeometry.Gradient(ratio);
        for (int ring = 0; ring < rings; ring++)
        {
            float radius = 280 + 180 * ring;
            for (float a = .5f; a < 5.86f; a += .0005f)
            {
                if (a is > 2.8f and < 3.2f) continue;
                float y = (-120 + radius * MathF.Sin(a)) * ratio;
                float x = -95 + radius * MathF.Cos(a);
                float u = 480 + x / (1 - k * y) * W / 2960;
                float v = 300 + y / (1 - k * y) / 3.08f;
                if (u is < 30 or > 930 || v is < 40 or > 550) continue;
                for (int j = (int)v; j <= (int)v + 1; j++)
                    for (int i = (int)u; i <= (int)u + 1; i++)
                    {
                        float delta = Vector2.Distance(new(u, v), new(i, j));
                        byte value = (byte)(8 + 22 * Math.Max(0, 1 - delta));
                        pixels[j * W + i] = Math.Max(pixels[j * W + i], value);
                    }
            }
        }
        return pixels;
    }

    [Theory]
    [InlineData(.34f)]
    [InlineData(.61f)]
    [InlineData(.94f)]
    public void CanMeasureBeforeAnyCameraMovement(float ratio)
    {
        var frame = Arcs(ratio);
        var tracker = new SpatialTracker(frame, new(370, -180), .76f);
        Assert.Null(tracker.OrbitPitch);
        Assert.NotNull(tracker.ArcPitch);
        Assert.InRange(Math.Abs(ratio - tracker.ArcPitch.Value), 0, .06f);
        var history = new LivePitch();
        history.ObserveIdle(frame, 0);
        Assert.Null(history.Recent(10));
        history.ObserveIdle(frame, 250);
        Assert.Equal(tracker.ArcPitch, history.Recent(260));
    }

    [Fact]
    public void SingleRingOrParallelEdgesCannotDetermineTilt()
    {
        Assert.Null(OrbitPerspective.Estimate(Arcs(.46f, 1)));
        var lines = new byte[960 * 600];
        Array.Fill(lines, (byte)10);
        for (int y = 110; y < 470; y += 100)
            for (int x = 125; x < 640; x++) lines[y * 960 + x] = 28;
        Assert.Null(OrbitPerspective.Estimate(lines));
    }
}
