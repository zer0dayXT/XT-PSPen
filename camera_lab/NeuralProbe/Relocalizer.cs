using System.Numerics;
using PSPen.Core;

namespace NeuralProbe;

// Match two non-adjacent frames without integrating intermediate motion.
// The inputs can be either raw gray or the learned detail response. Votes
// from other features, never proximity to the tap, decide correspondence.
internal static class Relocalizer
{
    const int W = SpatialTracker.Width;
    static readonly Vector2 Unit = new(2960f / W, 1848f / SpatialTracker.Height);
    readonly record struct Feature(Vector2 Pixel, Vector2 Flat, float Brightness, float[] Patch);
    readonly record struct Candidate(int From, int To, Vector2 Delta, float Cost);

    static List<Feature> Describe(byte[] image, PlaneWarp plane)
    {
        var result = new List<Feature>();
        // Keep one well-localized peak per tile. Reject color masks and
        // bright text. A 7x7 descriptor carries the surrounding structure.
        for (int top = 88; top < 475; top += 20)
            for (int left = 80; left < 740; left += 22)
            {
                int best = 0, contrast = 8;
                for (int y = top; y < top + 20; y++)
                    for (int x = left; x < left + 22; x++)
                    {
                        int z = y*W+x, c = image[z];
                        if (c <= contrast || c > 150 || !SpatialTracker.Field(x,y)) continue;
                        int d = c - Math.Max(Math.Max(image[z-3],image[z+3]), Math.Max(image[z-3*W],image[z+3*W]));
                        if (d > contrast) { best = z; contrast = d; }
                    }
                if (best == 0) continue;
                float sum = 0, sx = 0, sy = 0;
                int floor = image[best]-contrast;
                var patch = new float[49];
                float norm = 0;
                bool masked = false;
                for (int j = -3; j <= 3; j++)
                    for (int i = -3; i <= 3; i++)
                    {
                        int v = image[best+j*W+i];
                        if (v == 0 || v > 155) masked = true;
                        float weight = Math.Max(0, v-floor);
                        patch[(j+3)*7+i+3] = weight;
                        norm += weight*weight;
                        if (Math.Abs(i)>1 || Math.Abs(j)>1) continue;
                        sum += weight;
                        sx += i*weight;
                        sy += j*weight;
                    }
                if (masked || sum < 12) continue;
                norm = MathF.Sqrt(norm);
                for (int i = 0; i < patch.Length; i++) patch[i] /= norm;
                var point = new Vector2(best%W-480+sx/sum,best/W-300+sy/sum)*Unit;
                result.Add(new(point,plane.Flatten(point),contrast,patch));
            }
        return result;
    }

    internal static SpatialSample? Estimate(byte[] first, byte[] last, Vector2 original, float gradient)
    {
        var plane = new PlaneWarp(gradient,default);
        var a = Describe(first, plane);
        var b = Describe(last, plane);
        var candidates = new List<Candidate>();
        var votes = new Dictionary<(int X,int Y),int>();
        for (int i = 0; i < a.Count; i++)
            for (int j = 0; j < b.Count; j++)
            {
                var delta = b[j].Flat - a[i].Flat;
                if (delta.LengthSquared() is < 144 or > 490000) continue;
                float ratio = a[i].Brightness / b[j].Brightness;
                if (ratio is < .38f or > 2.6f) continue;
                float dot = 0;
                for (int k = 0; k < 49; k++) dot += a[i].Patch[k] * b[j].Patch[k];
                if (dot < .76f) continue;
                var bin = ((int)MathF.Round(delta.X/8),(int)MathF.Round(delta.Y/8));
                votes[bin] = votes.GetValueOrDefault(bin)+1;
                candidates.Add(new(i,j,delta,1-dot));
            }
        if (votes.Count == 0) return null;
        var peak = votes.MaxBy(pair => pair.Value);
        if (peak.Value < 9) return null;
        Vector2 center = new(8*peak.Key.X,8*peak.Key.Y);
        foreach (var (key,count) in votes)
            if (count > .7f*peak.Value && Vector2.DistanceSquared(center,new(8*key.X,8*key.Y))>256)
                return null;
        var usedA = new HashSet<int>();
        var usedB = new HashSet<int>();
        var support = new List<FlowPair>();
        foreach (var c in candidates.Where(c => Vector2.DistanceSquared(center,c.Delta)<64)
                     .OrderBy(c => c.Cost+.006f*Vector2.DistanceSquared(center,c.Delta)))
        {
            if (usedA.Contains(c.From) || usedB.Contains(c.To)) continue;
            usedA.Add(c.From);
            usedB.Add(c.To);
            support.Add(new(a[c.From].Pixel,b[c.To].Pixel));
        }
        if (support.Count < 14) return null;
        var forecast = new PlaneWarp(gradient,center).Apply(original);
        var s = SpatialTracker.Fit(support.ToArray(),original,gradient,forecast);
        return s.Reliable && s.Confidence >= .75f && s.Features.Length >= 14 && s.Scatter < 3.5f ? s : null;
    }
}
