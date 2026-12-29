namespace PSPen.Core;

// Three successive velocity intervals from a single steering attempt.
// Keep raw rows so a refined gradient cannot move a stationary target.
public struct VerticalForecast
{
    public const float MinimumGradient = .00095f;
    readonly record struct Row(long At, float Y);
    Row a, b, c;
    int count;

    // Null means the caller should use its original screen-space velocity.
    public float? Speed { get; private set; }

    public void Observe(long at, float y, float gradient, float baseline)
    {
        if (count > 0 && at - c.At is < 38 or > 65) this = default;
        var d = new Row(at, y);
        Speed = count == 3 ? Estimate(a, b, c, d, gradient, baseline) : null;
        a = b;
        b = c;
        c = d;
        count = Math.Min(3, count + 1);
    }

    static float? Estimate(Row a, Row b, Row c, Row d, float k, float baseline)
    {
        if (k < MinimumGradient || Math.Abs(baseline) > 1600) return null;
        float Rate(Row left, Row right)
        {
            float l = 1 + k * left.Y, r = 1 + k * right.Y;
            if (l < .15f || r < .15f) return 0;
            float seconds = (right.At - left.At) / 1000f;
            // Difference of y/(1+k*y) without subtracting two large projections.
            return (right.Y - left.Y) / (l * r * seconds);
        }

        float u = Rate(a, b), v = Rate(b, c), w = Rate(c, d);
        float lo = Math.Min(u, Math.Min(v, w)), hi = Math.Max(u, Math.Max(v, w));
        // A pause, reversal or strong speed change makes the median stale.
        if (!(lo > 0 && lo > .56f * hi || hi < 0 && hi < .56f * lo)) return null;
        float median = u + v + w - lo - hi;
        float depth = 1 + k * d.Y;
        return median * depth * depth;
    }
}
