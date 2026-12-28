using System.Numerics;

namespace PSPen.Core;

// Store small reference patches, not an entire high resolution keyframe.
// A second subpixel fit is allowed to refine only the already verified
// planar motion. No search for the nearest object, even on an empty tap.
internal sealed class FineFlow
{
    const int Side = 16, W = DetailFrame.Width;
    static readonly Vector2 Unit = new(2960f / W, 1848f / DetailFrame.Height);
    readonly byte[] patches;

    public FineFlow(byte[] fine, Vector2[] points)
    {
        patches = new byte[points.Length * Side * Side];
        for (int i = 0; i < points.Length; i++)
        {
            int p = (int)points[i].Y * 2 * W + (int)points[i].X * 2 - 7 * W - 7;
            for (int j = 0; j < Side; j++)
                fine.AsSpan(p + j * W, Side).CopyTo(patches.AsSpan((i * Side + j) * Side));
        }
    }

    Vector2? Residual(byte[] image, int index, FlowPair pair)
    {
        Vector2 center = pair.To / Unit + new Vector2(960, 600);
        int x = (int)MathF.Round(center.X), y = (int)MathF.Round(center.Y);
        if (x < 10 || y < 10 || x >= W - 10 || y >= DetailFrame.Height - 10) return null;
        int offset = index * Side * Side;
        int xx = 0, yy = 0, xy = 0, xt = 0, yt = 0, err = 0;
        for (int j = 1; j < Side - 1; j++)
        {
            int z = (y + j - 7) * W + x - 7, a = offset + j * Side;
            for (int i = 1; i < Side - 1; i++)
            {
                int p = z + i;
                int u = image[p+1] - image[p-1] + patches[a+i+1] - patches[a+i-1];
                int v = image[p+W] - image[p-W] + patches[a+i+Side] - patches[a+i-Side];
                int t = patches[a+i] - image[p];
                xx += u*u; yy += v*v; xy += u*v; xt += u*t; yt += v*t; err += t*t;
            }
        }
        float det = (float)xx * yy - (float)xy * xy;
        if (det < 1300f * (xx + yy) + 1 || err > (xx + yy) * .14f + 2500) return null;
        var step = new Vector2((float)xt*yy - (float)yt*xy, (float)yt*xx - (float)xt*xy) * (4 / det);
        var residual = (new Vector2(x, y) - center + step) * Unit;
        if (step.LengthSquared() > 2.25f || residual.LengthSquared() > 4) return null;
        return residual;
    }

    public SpatialSample Refine(byte[] image, ReadOnlySpan<FlowPair> pairs, ReadOnlySpan<int> ids,
        Vector2 origin, SpatialSample sample)
    {
        if (!sample.Reliable || sample.Features.Length < 7 || sample.PlaneTravel < 3) return sample;
        float k = sample.Gradient;
        var plane = new PlaneWarp(k, default);
        var flatTarget = plane.Flatten(sample.Target);
        var travel = flatTarget - plane.Flatten(origin) * sample.Scale;
        Vector2 sum = default;
        float total = 0;
        int n = 0;
        for (int i = 0; i < pairs.Length && n < 48; i++)
        {
            var pair = pairs[i];
            var flat = plane.Flatten(pair.To);
            if (Vector2.DistanceSquared(flat - plane.Flatten(pair.From)*sample.Scale, travel) > 25 ||
                Vector2.DistanceSquared(pair.From, pair.To) < 4 ||
                Residual(image, ids[i], pair) is not { } delta) continue;
            var diff = plane.Flatten(pair.To + delta) - flat;
            float weight = 1 / (1 + diff.LengthSquared() +
                Math.Min(Vector2.DistanceSquared(pair.To, sample.Target), pair.To.LengthSquared()) / 250000);
            sum += weight * diff;
            total += weight;
            n++;
        }
        if (n < 5 || total < 1.5f) return sample;
        var adjusted = new PlaneWarp(k, sum / total).Apply(sample.Target);
        if (Vector2.DistanceSquared(adjusted, sample.Target) > 1) return sample;
        return sample with { DetailOffset = adjusted - sample.Target, FineMatches = n };
    }
}
