using System.Numerics;

namespace PSPen.Core;

// Coordinates in the reduced frame, relative to its center.
public readonly record struct MapMotion(Vector2 Shift, float Scale, int Matches)
{
    public PatchTravel[]? Patches { get; init; }
    readonly record struct Match(Vector2 From, Vector2 To);

    // Track high-contrast patches in the central map, avoiding the HUD.
    // Ambiguous matches (including uniform black frames) have no vote.
    public static MapMotion? Compare(byte[] before, byte[] after, int width, int height, bool mapPan = false,
        Vector2 target = default, Vector2 expected = default)
    {
        if (width < 128 || height < 80 || before.Length != width * height || after.Length != before.Length)
            return null;
        int radius = mapPan ? 4 : 3;
        int rows = mapPan ? 20 : 10, cols = mapPan ? 30 : 12;
        int rangeX = mapPan ? 68 : 56, rangeY = mapPan ? 62 : 48;
        // Search from zero through the prediction in one pass. The first
        // prediction after a zoom can be many times the real displacement.
        int dx = (int)Math.Clamp(Math.Round(expected.X), -width, width);
        int dy = (int)Math.Clamp(Math.Round(expected.Y), -height, height);
        // Origin points are contrast peaks. Index possible matches by row
        // once, so empty space doesn't cost an 81-pixel comparison per point.
        List<int>[]? edges = null;
        if (mapPan)
        {
            edges = new List<int>[height];
            for (int j = radius; j < height - radius; j++)
            {
                var line = edges[j] = new();
                for (int i = radius; i < width - radius; i++)
                {
                    int k = j * width + i;
                    if (Math.Abs(after[k - 1] - after[k + 1]) +
                        Math.Abs(after[k - width] - after[k + width]) >= 20) line.Add(i);
                }
            }
        }
        var matches = new List<Match>();
        var center = new Vector2(width, height) / 2;
        for (int row = 2; row < rows - 2; row++)
        for (int col = 2; col < cols - 2; col++)
        {
            int x = 0, y = 0, contrast = 0;
            for (int j = row * height / rows; j < (row + 1) * height / rows; j++)
            for (int i = col * width / cols; i < (col + 1) * width / cols; i++)
            {
                // Ignore the fixed reticle, PXPlay control rims and the outliner.
                if (mapPan && (i > width * .78f || j > height * .745f || j < height * .12f ||
                    (j > height * .68f && i < width * .5f) ||
                    (j < height * .26f && i < width * .18f) || i < width * .12f ||
                    (Math.Abs(i - center.X) < width / 32 && Math.Abs(j - center.Y) < width / 32))) continue;
                int k = i + j * width;
                int score = Math.Abs(before[k - 1] - before[k + 1]) + Math.Abs(before[k - width] - before[k + width]);
                if (score > contrast) { x = i; y = j; contrast = score; }
            }
            if (contrast < 40) continue;
            int best = mapPan ? 2100 : 700, second = best, bx = 0, by = 0;
            int left = Math.Max(radius, x + Math.Min(dx, 0) - rangeX);
            int right = Math.Min(width - radius - 1, x + Math.Max(dx, 0) + rangeX);
            int bottom = Math.Min(height - radius - 1, y + Math.Max(dy, 0) + rangeY);
            int a = x + y * width;
            for (int j = Math.Max(radius, y + Math.Min(dy, 0) - rangeY); j <= bottom; j++)
            {
                var line = edges?[j];
                int start = line?.BinarySearch(left) ?? left;
                if (start < 0) start = ~start;
                int end = line?.Count ?? right + 1;
                for (int index = start; index < end; index++)
                {
                    int i = line?[index] ?? index;
                    if (i > right) break;
                    int b = i + j * width;
                    if (Math.Abs(before[a] - after[b]) > 50) continue;
                    int error = 0;
                    for (int v = -radius; v <= radius && error < second; v++)
                    for (int u = -radius; u <= radius; u++)
                        error += Math.Abs(before[a + v * width + u] - after[b + v * width + u]);
                    if (error < best) { second = best; best = error; bx = i; by = j; }
                    else if (error < second) second = error;
                }
            }
            if (best + 10 < second * (mapPan ? .94f : .82f))
                matches.Add(new(new Vector2(x, y) - center, new Vector2(bx, by) - center));
        }

        // The tilted system view produces more travel in the foreground.
        // Find a coherent cluster first, then estimate motion near the tap.
        if (mapPan)
        {
            Vector2 mean = default;
            int votes = 0, fixedCount = 0;
            foreach (var m in matches)
                if (Vector2.DistanceSquared(m.From, m.To) <= 1) fixedCount++;
            bool moving = false;
            float band = width * .08f;
            foreach (var candidate in matches)
            {
                var shift = candidate.To - candidate.From;
                float tolerance = 1.5f + .2f * shift.Length();
                Vector2 total = default;
                float weights = 0;
                int count = 0;
                bool spread = false;
                foreach (var m in matches)
                {
                    if (Vector2.DistanceSquared(m.To - m.From, shift) > tolerance * tolerance) continue;
                    var delta = m.From - target;
                    float weight = 1 / (1 + (delta.X * delta.X + 3 * delta.Y * delta.Y) / (band * band));
                    total += (m.To - m.From) * weight;
                    weights += weight;
                    count++;
                    if (Vector2.Distance(m.From, candidate.From) >= width / 12f) spread = true;
                }
                if (!spread || count < 5) continue;
                // Stationary HUD text can outvote moving planets, especially
                // when a tutorial is open. Prefer a coherent map translation
                // in the commanded direction over a stationary majority.
                var candidateMean = total / weights;
                bool aligned = target.LengthSquared() > 0 && candidateMean.LengthSquared() >= 4 &&
                    Vector2.Dot(-candidateMean, target) >= .9f * candidateMean.Length() * target.Length() &&
                    count >= (matches.Count - fixedCount) * .35f;
                if (moving && !aligned || moving == aligned && count <= votes) continue;
                moving = aligned;
                mean = candidateMean;
                votes = count;
            }
            if (!moving && votes < Math.Max(5, matches.Count * .25f)) return null;
            var result = new MapMotion(mean, 1, votes);
            if (votes >= 7 && mean.LengthSquared() >= 16)
            {
                var samples = new PatchTravel[matches.Count];
                for (int i = 0; i < samples.Length; i++)
                {
                    var m = matches[i];
                    samples[i] = new((m.From + center) / new Vector2(width, height), m.To - m.From);
                }
                result = result with { Patches = samples };
            }
            return result;
        }

        // Fit a uniform scale plus translation by consensus, then refit
        // using all inliers. Independent animations must not steer the map.
        MapMotion bestFit = default;
        for (int i = 0; i < matches.Count; i++)
        for (int j = i + 1; j < matches.Count; j++)
        {
            var a = matches[i];
            var b = matches[j];
            var span = a.From - b.From;
            if (span.Length() < width / 5f) continue;
            float scale = Vector2.Dot(a.To - b.To, span) / span.LengthSquared();
            if (scale is < .65f or > 1.5f) continue;
            var shift = a.To - scale * a.From;
            int count = 0;
            foreach (var m in matches)
                if (Vector2.DistanceSquared(scale * m.From + shift, m.To) <= 3) count++;
            if (count > bestFit.Matches) bestFit = new(shift, scale, count);
        }
        if (bestFit.Matches < Math.Max(7, matches.Count * .6f)) return null;
        var good = matches.Where(m => Vector2.DistanceSquared(bestFit.Scale * m.From + bestFit.Shift, m.To) <= 3).ToArray();
        var from = Vector2.Zero;
        var to = Vector2.Zero;
        foreach (var m in good) { from += m.From; to += m.To; }
        from /= good.Length;
        to /= good.Length;
        float factor = good.Sum(m => Vector2.Dot(m.From - from, m.To - to)) /
            good.Sum(m => (m.From - from).LengthSquared());
        return new(to - factor * from, factor, good.Length);
    }
}

public sealed class CameraStats
{
    public int Samples { get; set; }
    public double LatencyMs { get; set; }
    public double Variance { get; set; }
    public double JitterMs => Math.Sqrt(Math.Max(0, Variance));
    public float PeakSpeed { get; set; }
    public float Acceleration { get; set; }
    public float Deceleration { get; set; }
    public float Displacement { get; set; }
    public double LogScalePerPoint { get; set; }

    public bool LearnScale(Profile p, double start, double scale)
    {
        double change = p.Dial.Estimated - start;
        if (Math.Abs(change) < 3 || !double.IsFinite(scale) || scale <= 0) return false;
        double gain = Math.Log(scale) / change;
        if (gain is < .001 or > .1) return false;
        if (LogScalePerPoint == 0)
        {
            LogScalePerPoint = gain;
            return true;
        }
        double measured = Math.Log(scale) / LogScalePerPoint;
        double ratio = measured / change;
        if (ratio is < .5 or > 2) return false;
        p.Dial.SetEstimate(p.Zoom, start + measured);
        // Correct the next turn, never send more input after release.
        int range = p.Dial.Range(Math.Sign(change));
        int corrected = (int)Math.Clamp(Math.Round(range * (.75 + .25 / ratio)), 500, 15000);
        if (change > 0) p.Dial.InMs = corrected;
        else p.Dial.OutMs = corrected;
        return true;
    }

    public void ObserveLatency(double ms)
    {
        double weight = 1.0 / Math.Min(++Samples, 30);
        double delta = ms - LatencyMs;
        LatencyMs += weight * delta;
        Variance = (1 - weight) * (Variance + weight * delta * delta);
    }

    // The total motion includes the coast after release. Estimate a net
    // startup cost from two distinct moves instead of charging streaming
    // delay twice (both edges of a command arrive late).
    public static bool LearnPan(Profile p, Vector2 target, Vector2 motion, int heldMs)
    {
        float distance = motion.Length();
        if (!p.Zoom.Enabled || distance < .04f || target.Length() < .02f || heldMs < 40 ||
            heldMs / distance is < 100 or > 12000) return false;
        var u = Vector2.Normalize(target);
        float error = MathF.Atan2(u.X * motion.Y - u.Y * motion.X, Vector2.Dot(u, motion)) * 180 / MathF.PI;
        if (Math.Abs(error) > 22) return false;
        var prior = p.TravelFit;
        int samples = prior?.VideoSamples ?? 0;
        int startup = prior?.StartupMs ?? 0;
        float edge = heldMs / distance;
        if (prior != null && samples > 0)
        {
            if (Math.Abs(distance - prior.LastShift) > .08f)
            {
                float slope = (heldMs - prior.LastMs) / (distance - prior.LastShift);
                float cost = heldMs - slope * distance;
                if (slope is >= 100 and <= 12000 && cost is >= -100 and <= 220)
                    startup = (int)MathF.Round(cost);
            }
            float observed = (heldMs - startup) / distance;
            if (observed < prior.FarMs * .5f || observed > prior.FarMs * 2f) return false;
            edge = (prior.LastMs + heldMs - 2 * startup) / (prior.LastShift + distance);
        }
        var aim = prior?.Aim ?? default;
        p.TravelFit = new(p.MapSpeed, p.Bindings[Gesture.Hover], 0, 0, 1, (int)MathF.Round(edge))
        {
            ConfirmedRate = samples > 0, VideoSamples = samples + 1,
            Aim = aim.Learn(u, error), LastMs = heldMs, LastShift = distance, StartupMs = startup
        };
        return true;
    }
}
