namespace PSPen.Core;

// A scale relative to one stable view of this map. The largest visible ring
// could be any orbit. Match the spacing of at least three, never its size alone.
public sealed class OrbitScale(OrbitLibrary? library = null)
{
    readonly OrbitLibrary known = library ?? new();
    float[] pending = [];
    public bool Recognized { get; private set; }
    long measuredAt = -1, pendingAt = -1;
    float scale, logChange;
    public bool Projected { get; private set; }

    public float Recent(long at) => measuredAt >= 0 && at - measuredAt is >= 0 and <= 30_000
        ? scale * MathF.Exp(logChange) : 0;

    // Keep the last measured radius as the origin. A delivered trigger is
    // a scale prior only. It never writes a pattern or extends its lifetime.
    public void AdvanceZoom(long at, float points, float pitch, float calibratedSlope = 0)
    {
        pending = [];
        pendingAt = -1;
        Recognized = false;
        if (Recent(at) <= 0) { InvalidateView(); return; }
        Projected = true;
        // Approximate full-range plane ratios from close Sol crossing time
        // times center speed / pitch. Bound an unverified scale extrapolation.
        float full = 25 + 27 * Math.Clamp((pitch - .34f) / .645f, 0, 1);
        float slope = calibratedSlope is >= .001f and <= .1f ? calibratedSlope : MathF.Log(full) / 99;
        logChange = Math.Clamp(logChange + points * slope, -MathF.Log(4), MathF.Log(4));
    }

    public void InvalidateView()
    {
        measuredAt = pendingAt = -1;
        pending = [];
        Recognized = false;
        Projected = false;
        logChange = 0;
    }

    public void Observe(float[] rings, long at)
    {
        if (rings.Length is < 3 or > 42) return;
        for (int i = 0; i < rings.Length; i++)
            if (!float.IsFinite(rings[i]) || rings[i] <= 0 || i > 0 && rings[i] <= rings[i-1]) return;
        bool stable = pendingAt >= 0 && at - pendingAt is >= 100 and < 900 &&
            Match(pending, rings) is >= .96f and <= 1.04f;
        pending = (float[])rings.Clone();
        pendingAt = at;
        if (!stable) return;
        var fresh = known.Resolve(pending);
        if (fresh.Scale == 0 && Projected && Recent(at) > 0) return;
        (scale, Recognized) = fresh;
        Projected = false;
        logChange = 0;
        measuredAt = scale > 0 ? at : -1;
    }

    internal static float Match(float[] before, float[] after)
    {
        // Monotone, one-to-one radius correspondences with allowance for
        // occluded inner or outer rings. Reject competing scales.
        int best = 2;
        float winner = 0;
        bool ambiguous = false;
        foreach (float a in before)
            foreach (float b in after)
            {
                float guess = b / a;
                if (guess is < .25f or > 4) continue;
                int index = 0, count = 0;
                float sum = 0, first = 0, last = 0;
                foreach (float r in before)
                {
                    float target = guess * r, tolerance = Math.Max(12, .035f * target);
                    while (index < after.Length && after[index] < target - tolerance) index++;
                    if (index >= after.Length) break;
                    if (after[index] > target + tolerance) continue;
                    if (count == 0) first = r;
                    last = r;
                    sum += after[index++] / r;
                    count++;
                }
                if (count < 3 || count < best || last < first * 1.4f) continue;
                float fit = sum / count;
                if (count > best) { best = count; winner = fit; ambiguous = false; }
                else if (Math.Abs(fit / winner - 1) > .07f) ambiguous = true;
            }
        return ambiguous || best < Math.Min(4, Math.Min(before.Length, after.Length)) ? 0 : winner;
    }
}

// RAM only. Keep an immutable geometric baseline to avoid compounding scale
// drift on repeated zooms. Names, planetary labels and images are not needed.
public sealed class OrbitLibrary
{
    const int Capacity = 24;
    readonly List<float[]> patterns = [];
    public int Count { get { lock (patterns) return patterns.Count; } }
    public void Clear() { lock (patterns) patterns.Clear(); }

    internal (float Scale, bool Recognized) Resolve(float[] fresh)
    {
        lock (patterns)
        {
            int match = -1;
            float scale = 1;
            for (int i = 0; i < patterns.Count; i++)
            {
                float ratio = OrbitScale.Match(patterns[i], fresh);
                if (ratio == 0) continue;
                if (match >= 0) return (0, false);
                match = i;
                scale = ratio;
            }
            if (match >= 0)
            {
                var previous = patterns[match];
                patterns.RemoveAt(match);
                // A wider view can reveal additional rings. Retain the
                // first view's units when extending its radius list.
                patterns.Add(fresh.Length > previous.Length
                    ? Array.ConvertAll(fresh, value => value / scale) : previous);
                return (scale, true);
            }
            if (patterns.Count == Capacity) patterns.RemoveAt(0);
            patterns.Add(fresh);
            return (1, false);
        }
    }
}
