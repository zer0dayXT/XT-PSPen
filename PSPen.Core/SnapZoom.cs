using System.Numerics;

namespace PSPen.Core;

public sealed record ZoomSample(int Level, SnapTravel Travel);

// Remote Play exposes no camera position. Level counts the zoom commands
// delivered by PSPen, relative to the starting view.
public sealed class SnapZoom
{
    public bool Enabled { get; set; } = true;
    public int Level { get; set; }
    public List<ZoomSample> Samples { get; set; } = [];

    public void Step(Control button)
    {
        if (!Enabled) return;
        int delta = button switch { Control.R2 => 1, Control.L2 => -1, _ => 0 };
        Level = Math.Clamp(Level + delta, -1000, 1000);
    }

    public SnapTravel? Current(Profile p) =>
        Samples.FirstOrDefault(s => s.Level == Level && s.Travel.Matches(p))?.Travel;

    public void Store(Profile p, SnapTravel? fit)
    {
        if (fit != null && !fit.Matches(p)) return;
        Samples.RemoveAll(s => s.Level == Level && s.Travel.Matches(p));
        if (fit == null) return;
        Samples.Add(new(Level, fit));
        if (Samples.Count > 128) Samples.RemoveAt(0);
    }

    public int Duration(Profile p, float distance)
    {
        if (Current(p) is { } exact) return exact.Duration(distance);
        if (Enabled)
        {
            ZoomSample? low = null, high = null;
            foreach (var sample in Samples)
            {
                if (!sample.Travel.Matches(p)) continue;
                if (sample.Level < Level && (low == null || low.Level < sample.Level)) low = sample;
                if (sample.Level > Level && (high == null || high.Level > sample.Level)) high = sample;
            }
            if (low != null && high != null)
            {
                // Interpolate ratios, keeping estimates between the measured bounds.
                float t = (float)(Level - low.Level) / (high.Level - low.Level);
                float a = low.Travel.Duration(distance), b = high.Travel.Duration(distance);
                return (int)MathF.Round(a * MathF.Pow(b / a, t));
            }
            // Outside the measured range use the closest pair's slope, capped
            // at a 20% change. Never project a slow sample into a long pan.
            if ((low ?? high) is { } nearest)
            {
                var previous = Samples.Where(s => s.Level != nearest.Level && s.Travel.Matches(p))
                    .MinBy(s => Math.Abs(s.Level - nearest.Level));
                float estimate = nearest.Travel.Duration(distance);
                if (previous != null)
                {
                    float steps = (float)(Level - nearest.Level) / (nearest.Level - previous.Level);
                    float ratio = estimate / previous.Travel.Duration(distance);
                    estimate *= Math.Clamp(MathF.Pow(ratio, steps), .8f, 1.2f);
                }
                return Math.Clamp((int)MathF.Round(estimate), SnapTravel.MinimumMs, p.ManualDuration(distance));
            }
        }
        return p.ManualDuration(distance);
    }
}

// An immediate second click along the same axis may be a correction to
// the same star. No screen data or absolute pen coordinates are stored.
public sealed class SnapFeedback
{
    Vector2 previous;
    int duration;
    long ended;

    public void Clear() => duration = 0;

    public void Completed(Vector2 offset, int ms, long now)
    {
        previous = offset;
        duration = ms;
        ended = now;
    }

    public bool Correct(Profile p, Vector2 current, long now)
    {
        int ms = duration;
        Clear();
        if (!p.Zoom.Enabled || ms < 35 || now - ended is < 180 or > 2500) return false;
        float distance = previous.Length();
        if (distance < .08f || current.Length() < .02f) return false;
        var direction = previous / distance;
        float remaining = Vector2.Dot(current, direction);
        float drift = (current - remaining * direction).Length();
        if (drift > Math.Max(.018f, current.Length() * .18f) ||
            remaining > distance * .75f || remaining < -distance * 1.5f) return false;
        float traveled = distance - remaining;
        if (traveled < SnapTravel.MinTravel) return false;
        // A reversal suggests overshoot. Shorten faster than we lengthen, and
        // bound the impact of a coincidentally aligned second target.
        float old = ms / distance;
        float measured = ms / traveled;
        float gain = remaining < 0 ? .8f : .45f;
        float edgeMs = Math.Clamp(old + gain * (measured - old), old * .5f, old * 1.25f);
        var fit = new SnapTravel(p.MapSpeed, p.Bindings[Gesture.Hover], 0, 0,
            ms / edgeMs, ms);
        if (!fit.Matches(p)) return false;
        p.TravelFit = fit;
        return true;
    }
}
