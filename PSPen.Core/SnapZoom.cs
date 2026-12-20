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
                return Math.Clamp((int)MathF.Round(estimate), SnapTravel.MinimumMs, Fallback(p, distance));
            }
        }
        return Enabled ? Fallback(p, distance) : p.ManualDuration(distance);
    }

    // At low deflection the old fixed time barely moved the map. Give an
    // untuned snap more time without changing the speed of normal panning.
    static int Fallback(Profile p, float distance) =>
        p.ManualDuration(distance * Math.Clamp(20f / Math.Max(1, p.MapSpeed), 1f, 2f));
}

// An immediate second click along the same axis may be a correction to
// the same star. No screen data or absolute pen coordinates are stored.
public sealed class SnapFeedback
{
    Vector2 previous;
    int duration;
    long ended;
    bool interveningPan;

    public string Status { get; private set; } = "first click";
    public void Clear(string reason = "interrupted")
    {
        duration = 0;
        Status = reason;
    }

    public void ObservePan(Vector2 delta)
    {
        interveningPan = true;
        // Moving the tip toward the displaced star can also start a little
        // ordinary hover pan. In-line travel is still evidence of a shortfall.
        if (duration != 0 && Vector2.Dot(previous, delta) < .94f * previous.Length() * delta.Length())
            Clear("pan changed direction");
    }

    public void Completed(Vector2 offset, int ms, long now)
    {
        interveningPan = false;
        previous = offset;
        duration = ms;
        ended = now;
    }

    public bool Correct(Profile p, Vector2 current, long now)
    {
        if (duration == 0) return false;
        int ms = duration;
        duration = 0;
        bool Skip(string reason) { Status = reason; return false; }
        if (!p.Zoom.Enabled) return Skip("disabled");
        if (now - ended is < 150 or > 5000) return Skip($"outside window ({now - ended} ms)");
        float distance = previous.Length();
        if (distance < .04f || current.Length() < .012f) return Skip("inside center tolerance");
        var direction = previous / distance;
        float remaining = Vector2.Dot(current, direction);
        // The second click indicates where the same star landed. Its residual
        // can be perpendicular to the requested pan even for a small miss.
        var displacement = previous - current;
        float lateral = direction.X * displacement.Y - direction.Y * displacement.X;
        float traveled = distance - remaining;
        if (traveled < Math.Max(.012f, distance * .06f)) return Skip("no clear progress");
        float error = MathF.Atan2(lateral, traveled) * (180 / MathF.PI);
        bool nearTarget = !interveningPan && current.Length() <= distance * .55f &&
            traveled >= SnapTravel.MinTravel && Math.Abs(error) <= 23;
        if ((!nearTarget && Math.Abs(lateral) > Math.Max(.022f, current.Length() * .24f)) ||
            remaining < -distance * 1.5f)
            return Skip("different direction");
        var aim = p.TravelFit?.Aim ?? default;
        if (nearTarget && Math.Abs(lateral) > .008f)
            aim = aim.Learn(direction, error);
        // A small displacement is too noisy to use as an absolute speed.
        // Bound each update and keep the hard limit on the actual pulse.
        float old = ms / distance;
        float measured = ms / displacement.Length();
        float gain = remaining < 0 ? .8f : .65f;
        float edgeMs = Math.Clamp(old + gain * (measured - old), old * .5f, old * 2f);
        if (ms >= SnapTravel.LimitMs && remaining >= 0 && p.TravelFit is { } prior)
            p.TravelFit = prior with { Aim = aim };
        else
            p.TravelFit = new SnapTravel(p.MapSpeed, p.Bindings[Gesture.Hover], 0, 0, 1,
                Math.Min(SnapTravel.MaxLearnedEdgeMs, (int)MathF.Round(edgeMs))) { Aim = aim };
        string kind = Math.Abs(lateral) > Math.Abs(remaining) ? "sideways" :
            remaining < 0 ? "overshoot" : "shortfall";
        Status = $"learned {kind}, {traveled / distance:P0} traveled, {ms} ms pulse, aim {aim.Degrees(direction):F1}°";
        return true;
    }
}
