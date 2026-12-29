using System.Numerics;

namespace PSPen.Core;

// Measure three intervals of translation in a single rectified map plane.
// A changing pitch estimate alone must never create apparent motion.
public struct PlaneForecast
{
    readonly record struct Point(long At, Vector2 Position);
    Point a, b, c;
    int count;
    public Vector2? Velocity { get; private set; }

    public void Observe(long at, Vector2 position, float gradient, Vector2 baseline)
    {
        if (count > 0 && at - c.At is < 38 or > 65) this = default;
        var d = new Point(at, position);
        Velocity = count == 3 && gradient is > 0 and <= .0011f && baseline.LengthSquared() <= 1600 * 1600
            ? Estimate(a, b, c, d, gradient) : null;
        a = b;
        b = c;
        c = d;
        count = Math.Min(3, count + 1);
    }

    static Vector2? Estimate(Point a, Point b, Point c, Point d, float k)
    {
        Vector2 Rate(Point left, Point right)
        {
            var p = left.Position;
            var q = right.Position;
            float l = 1 + k * p.Y, r = 1 + k * q.Y;
            if (l < .15f || r < .15f) return default;
            var delta = q - p;
            // q/r - p/l. A vertical move changes horizontal screen scale.
            delta.X += k * (q.X * p.Y - p.X * q.Y);
            return delta / (l * r * ((right.At - left.At) / 1000f));
        }

        Vector2 u = Rate(a, b), v = Rate(b, c), w = Rate(c, d);
        float x = u.Length(), y = v.Length(), z = w.Length();
        float lo = Math.Min(x, Math.Min(y, z)), hi = Math.Max(x, Math.Max(y, z));
        // Retain Geometry 4's speed-change veto in every direction. Discard
        // turns over ~25 degrees, reversals, holds and degenerate projections.
        if (!(lo > .56f * hi) || Vector2.Dot(u, v) < .9063f * x * y ||
            Vector2.Dot(v, w) < .9063f * y * z || Vector2.Dot(u, w) < .9063f * x * z)
            return null;

        static float Median(float i, float j, float k) =>
            Math.Clamp(k, Math.Min(i, j), Math.Max(i, j));
        var rate = new Vector2(Median(u.X, v.X, w.X), Median(u.Y, v.Y, w.Y));
        // Apply the Jacobian of the inverse projection at the latest point.
        float depth = 1 + k * d.Position.Y;
        var velocity = (rate + d.Position * (k * rate.Y)) * depth;
        return float.IsFinite(velocity.LengthSquared()) ? velocity : null;
    }
}
