using System.Numerics;

namespace PSPen.Core;

// Estimate tilt even if the sun is behind the HUD or off screen. In a
// rectified plane the normal of every orbit passes through the same center.
// No part of this fit chooses or moves the user's target.
public static class OrbitPerspective
{
    const int W = SpatialTracker.Width;
    readonly record struct Edge(Vector2 Point, Vector2 Tangent);

    static int Collect(byte[] frame, Span<Edge> edges)
    {
        int count = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            int across = pass == 0 ? 1 : W, along = pass == 0 ? W : 1;
            for (int j = pass == 0 ? 88 : 82; j < (pass == 0 ? 478 : 746); j += 6)
                for (int i = pass == 0 ? 82 : 88; i < (pass == 0 ? 746 : 478); i++)
                {
                    int x = pass == 0 ? i : j, y = pass == 0 ? j : i;
                    if (!SpatialTracker.Field(x, y)) continue;
                    int z = y * W + x;
                    float p = OrbitFlow.Peak(frame, z, across);
                    if (!float.IsFinite(p)) continue;
                    float a = OrbitFlow.Neighbor(frame, z - 5 * along, across);
                    float b = OrbitFlow.Neighbor(frame, z + 5 * along, across);
                    if (!float.IsFinite(a + b) || Math.Abs(a + b - 2 * p) > 1 || Math.Abs(b - a) > 10) continue;
                    float slope = (b - a) * .1f;
                    Vector2 point = pass == 0 ? new(x + p, y) : new(x, y + p);
                    Vector2 tangent = pass == 0 ? new(slope, 1) : new(1, slope);
                    edges[count++] = new((point - new Vector2(480, 300)) * new Vector2(2960f / W, 3.08f), tangent);
                    if (count == edges.Length) return 0;
                    i += 3;
                }
        }
        return count;
    }

    public static float? Estimate(byte[] image) => Estimate(image, out _);

    public static float? Estimate(byte[] image, out float[] radii)
    {
        radii = [];
        if (image.Length != W * SpatialTracker.Height) throw new ArgumentException("Expected 960 x 600 frame");
        Span<Edge> edges = stackalloc Edge[480];
        int n = Collect(image, edges);
        if (n < 36) return null;
        Span<Edge> projected = stackalloc Edge[n];
        Span<float> scores = stackalloc float[23];
        Span<float> peaks = stackalloc float[44], best = stackalloc float[44];
        int bestCount = 0;
        int winner = 0;
        for (int i = 0; i < scores.Length; i++)
        {
            float ratio = .34f + .03f * i;
            float k = LiveGeometry.Gradient(ratio);
            for (int j = 0; j < n; j++)
            {
                var (p, t) = edges[j];
                float d = 1 + k * p.Y;
                var point = new Vector2(p.X, p.Y / ratio) / d;
                var tangent = Vector2.Normalize(new Vector2(t.X * d - k * p.X * t.Y, t.Y / ratio));
                projected[j] = new(point, tangent);
            }
            scores[i] = Score(projected, peaks, out int count);
            if (i == 0 || scores[i] > scores[winner])
            {
                winner = i;
                bestCount = count;
                peaks[..count].CopyTo(best);
            }
        }
        float rival = 0;
        for (int i = 0; i < scores.Length; i++)
            if (Math.Abs(i - winner) > 3) rival = Math.Max(rival, scores[i]);
        if (scores[winner] < 30 || scores[winner] < rival * 1.24f) return null;
        if (bestCount >= 3) radii = best[..bestCount].ToArray();
        return .34f + .03f * winner;
    }

    static float Score(ReadOnlySpan<Edge> edges, Span<float> radii, out int peaks)
    {
        peaks = 0;
        // Deterministic two-normal hypotheses. Avoid nearly parallel pairs.
        int best = 0, n = edges.Length;
        Vector2 center = default;
        uint state = 517;
        for (int test = 0; test < 96; test++)
        {
            state = unchecked(state * 1664525 + 1013904223);
            var (p, a) = edges[(int)((state >> 8) % n)];
            state = unchecked(state * 1664525 + 1013904223);
            var (q, b) = edges[(int)((state >> 8) % n)];
            float det = a.X * b.Y - a.Y * b.X;
            if (Math.Abs(det) < .35f) continue;
            float u = Vector2.Dot(p, a), v = Vector2.Dot(q, b);
            var c = new Vector2(u * b.Y - v * a.Y, v * a.X - u * b.X) / det;
            if (c.LengthSquared() > 3500 * 3500) continue;
            int votes = 0;
            foreach (var e in edges)
            {
                var delta = e.Point - c;
                float residual = Vector2.Dot(delta, e.Tangent);
                if (residual * residual < .008f * delta.LengthSquared()) votes++;
            }
            if (votes > best) { best = votes; center = c; }
        }
        if (best < Math.Max(28, n / 4)) return 0;
        for (int iter = 0; iter < 3; iter++)
        {
            float xx = 0, xy = 0, yy = 0, x = 0, y = 0;
            foreach (var (p, t) in edges)
            {
                var delta = p - center;
                float r = Vector2.Dot(delta, t);
                float w = Math.Max(0, 1 - r * r / (.016f * delta.LengthSquared() + 1));
                float dot = Vector2.Dot(p, t);
                xx += w * t.X * t.X;
                xy += w * t.X * t.Y;
                yy += w * t.Y * t.Y;
                x += w * t.X * dot;
                y += w * t.Y * dot;
            }
            float det = xx * yy - xy * xy;
            if (det < .05f * (xx + yy) * (xx + yy) || det <= 0) return 0;
            center = new Vector2(x * yy - y * xy, y * xx - x * xy) / det;
        }
        // Check for multiple circular ridges with angular extent. Spokes
        // and parallel lines alone must not produce an accepted pose.
        Span<int> bins = stackalloc int[129];
        Span<uint> sectors = stackalloc uint[128];
        bins.Clear();
        sectors.Clear();
        foreach (var (p, t) in edges)
        {
            var delta = p - center;
            float distance = delta.Length();
            int bin = (int)(distance / 16);
            if (bin is < 6 or >= 127 || Math.Abs(Vector2.Dot(delta, t)) > .10f * distance) continue;
            int sector = (int)((MathF.Atan2(delta.Y, delta.X) + MathF.PI) * (16 / MathF.PI));
            bins[bin]++;
            sectors[bin] |= 1u << sector;
        }
        float score = 0;
        for (int j = 6; j < 127; j++)
        {
            int votes = bins[j] + bins[j + 1];
            if (votes < 10 || bins[j + 1] < bins[j - 1] || bins[j] <= bins[j + 2]) continue;
            int coverage = BitOperations.PopCount(sectors[j] | sectors[j + 1]);
            if (coverage < 5) continue;
            radii[peaks++] = 16 * (j + .5f + (float)bins[j + 1] / votes);
            score += votes * Math.Min(1, coverage * .1f);
            j += 2;
        }
        return peaks >= 2 ? score : 0;
    }
}
