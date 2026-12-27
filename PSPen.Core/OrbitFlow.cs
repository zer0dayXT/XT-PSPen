using System.Numerics;

namespace PSPen.Core;

// In the outer system, the stars are on a static sky layer. A moving
// orbit can be the only map feature, and it has no Shi-Tomasi corners.
// Measure its normal displacement along the commanded pan in plane space.
// Do not infer motion from the command duration or a single bright pixel.
internal sealed class OrbitFlow
{
    const int W = SpatialTracker.Width;
    static readonly Vector2 Unit = new(2960f / W, 1848f / SpatialTracker.Height);
    static readonly Vector2 Mid = new(480, 300);
    readonly record struct Anchor(Vector2 Position, int Across);
    readonly List<Anchor> anchors = new();
    readonly Vector2 direction;
    float k;
    Vector2 centroid;
    int observations;
    readonly Vector2 basis;
    float travel, speed;
    public bool Active { get; private set; }

    public OrbitFlow(byte[] frame, Vector2 target, float gradient)
    {
        basis = target;
        k = gradient;
        if (target.LengthSquared() < 100) return;
        direction = -Vector2.Normalize(target);
        // Trace a narrow, continuous ridge in both orientations. Reject
        // isolated stars, filled objects, labels and masked overlay pixels.
        for (int pass = 0; pass < 2; pass++)
        {
            int across = pass == 0 ? 1 : W, along = pass == 0 ? W : 1;
            for (int j = pass == 0 ? 88 : 82; j < (pass == 0 ? 478 : 746); j += 5)
                for (int i = pass == 0 ? 82 : 88; i < (pass == 0 ? 746 : 478); i++)
                {
                    int x = pass == 0 ? i : j, y = pass == 0 ? j : i;
                    if (!SpatialTracker.Field(x, y)) continue;
                    int z = y * W + x;
                    float offset = Peak(frame, z, across);
                    if (!float.IsFinite(offset)) continue;
                    float lo = Neighbor(frame, z - 5 * along, across);
                    float hi = Neighbor(frame, z + 5 * along, across);
                    if (!float.IsFinite(lo + hi) || Math.Abs(lo + hi - 2 * offset) > 1.4f || Math.Abs(hi - lo) > 10.5f) continue;
                    // Reject arcs nearly parallel to the motion (aperture problem).
                    float slope = (hi - lo) * .1f;
                    float normal = pass == 0 ? direction.X - slope * direction.Y : direction.Y - slope * direction.X;
                    if (Math.Abs(normal) < .38f) continue;
                    var point = pass == 0 ? new Vector2(x + offset, y) : new Vector2(x, y + offset);
                    anchors.Add(new((point - Mid) * Unit, across));
                    i += 3;
                    if (anchors.Count > 350) { anchors.Clear(); return; }
                }
        }
        foreach (var a in anchors) centroid += a.Position;
        if (anchors.Count > 0) centroid /= anchors.Count;
    }

    static float Peak(byte[] image, int i, int step)
    {
        int p = image[i];
        if (p < 5 || p > 95 || p < image[i - step] || p <= image[i + step]) return float.NaN;
        int left = image[i - step * 3], right = image[i + step * 3];
        int floor = Math.Max(left, right);
        if (left == 0 || right == 0 || p - floor < 4 || Math.Abs(left - right) > 10) return float.NaN;
        int a = Math.Max(0, image[i - step] - floor), b = Math.Max(0, image[i + step] - floor);
        return (b - a) / (float)(a + b + p - floor);
    }

    static float Neighbor(byte[] frame, int z, int step)
    {
        for (int j = -5; j <= 5; j++)
        {
            var diff = Peak(frame, z + j * step, step);
            if (float.IsFinite(diff)) return diff + j;
        }
        return float.NaN;
    }

    // Score the continuous line in the current image, with subpixel sampling
    // normal to the line. All anchors remain relative to one reference.
    float Score(byte[] image, float distance, float gradient, List<Vector2>? points = null)
    {
        var warp = new PlaneWarp(gradient, direction * distance);
        float score = 0;
        foreach (var a in anchors)
        {
            var current = warp.Apply(a.Position);
            var pixel = current / Unit + Mid;
            int x = (int)MathF.Round(pixel.X), y = (int)MathF.Round(pixel.Y);
            if (!SpatialTracker.Field(x, y)) continue;
            int z = y * W + x, s = a.Across;
            int floor = Math.Max(image[z - 3 * s], image[z + 3 * s]);
            if (image[z] == 0 || image[z] > 105 || floor == 0) continue;
            float contrast = image[z] - floor;
            if (contrast < 2) continue;
            float frac = s == 1 ? pixel.X - x : pixel.Y - y;
            float next = image[z + (frac >= 0 ? s : -s)] - floor;
            float v = contrast + (next - contrast) * Math.Abs(frac);
            if (v < 3) continue;
            score += Math.Min(v / 10, 1);
            points?.Add(current);
        }
        return score;
    }

    public SpatialSample? Measure(byte[] frame, int keys)
    {
        if (anchors.Count < 18) return null;
        float center = travel + speed, gradient = k, prior = travel;
        float peak = 0, best = center, other = 0;
        // Search locally, then reject a competing line or insufficient
        // evidence of actual displacement versus the unshifted reference.
        Span<float> scores = stackalloc float[41];
        for (int i = 0; i < scores.Length; i++)
        {
            float d = center + (i - 16) * 2;
            scores[i] = Score(frame, d, k);
            if (scores[i] > peak) { peak = scores[i]; best = d; }
        }
        for (int i = 0; i < scores.Length; i++)
            if (Math.Abs(center + (i - 16) * 2 - best) > 13) other = Math.Max(other, scores[i]);
        // A missing Sun can leave an incorrect initial pitch. Fit the
        // perspective from how each section of the arc moves. Compare
        // candidates at equal displacement near the center of the arc.
        if (peak >= 6 && best >= 12 && (!Active || ++observations % 3 == 0 || peak < anchors.Count * .50f))
        {
            var observed = new PlaneWarp(k, direction * best).Apply(centroid);
            float threshold = peak * 1.04f;
            int range = travel < 85 ? 10 : 2;
            for (int j = -range; j <= range; j++)
            {
                if (j == 0) continue;
                float g = k + j * (range == 10 ? .0001f : .00005f);
                if (g is < .000045f or > .00108f) continue;
                var plane = new PlaneWarp(g, default);
                float shift = Vector2.Dot(plane.Flatten(observed) - plane.Flatten(centroid), direction);
                for (int offset = -6; offset <= 6; offset += 2)
                {
                    float candidate = shift + offset;
                    float score = Score(frame, candidate, g);
                    if (score <= threshold) continue;
                    threshold = peak = score;
                    gradient = g;
                    best = candidate;
                }
            }
            if (gradient != k)
            {
                var plane = new PlaneWarp(gradient, default);
                prior = Vector2.Dot(plane.Flatten(new PlaneWarp(k, direction * travel).Apply(centroid)) - plane.Flatten(centroid), direction);
                center = prior + speed;
            }
        }
        if (peak < Math.Max(12, anchors.Count * .24f) || other > peak * .86f || best - center is <= -32 or >= 48)
            return null;
        if (!Active && (best < 7 || Score(frame, 0, gradient) > peak * .48f)) return null;
        float left = Score(frame, best - 2, gradient), right = Score(frame, best + 2, gradient);
        best += Math.Clamp((right - left) / Math.Max(.001f, 2 * peak - left - right), -1, 1);
        var points = new List<Vector2>();
        Score(frame, best, gradient, points);
        if (points.Count < 14) return null;
        var min = points[0]; var max = min;
        foreach (var point in points) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        if (Vector2.Distance(min, max) < 230) return null;
        float confidence = Math.Min(.84f, peak / anchors.Count + .24f);
        k = gradient;
        var warp = new PlaneWarp(k, direction * best);
        speed = Active ? Math.Clamp(.5f * speed + .5f * (best - prior), -24, 36) : 0;
        travel = best;
        Active = true;
        return new SpatialSample(warp.Apply(basis), points.ToArray(), confidence, 0, 1, keys)
        { PlaneTravel = Math.Abs(travel), Orbit = true, Gradient = k };
    }
}
