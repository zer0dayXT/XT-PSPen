using System.Numerics;

namespace PSPen.Core;

// Coordinates are in dp, with positive Y down. Acquire a center from the
// initial arc, then unwrap successive angles so direction can reverse.
internal sealed class TurnZoom(float minimumDiameter)
{
    const int PointsPerTurn = 50;
    readonly List<Vector2> arc = [];
    Vector2 center, last;
    float angle;
    int steps;
    public bool Locked { get; private set; }
    public bool Curving { get; private set; }
    public bool TracedArc { get; private set; }
    public bool Running { get; private set; }
    public long LastMotion { get; private set; }

    public void Reset()
    {
        arc.Clear();
        Locked = Running = Curving = TracedArc = false;
        steps = 0;
        angle = 0;
    }

    public bool Stop()
    {
        bool wasRunning = Running;
        Running = false;
        return wasRunning;
    }

    static float Turn(Vector2 a, Vector2 b) =>
        MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b));

    public int Add(Vector2 p, long now)
    {
        if (arc.Count != 0 && Vector2.DistanceSquared(last, p) < 4) return 0;
        if (!Locked)
        {
            last = p;
            Curving = false;
            if (arc.Count >= 240) arc.RemoveAt(0);
            arc.Add(p);
            if (arc.Count < 5) return 0;
            Vector2 a = arc[0], b = arc[arc.Count / 2] - a, c = p - a;
            float cross = b.X * c.Y - b.Y * c.X;
            if (Math.Abs(cross) < 30 || b.Length() < 7 || (b - c).Length() < 7) return 0;
            float u = b.LengthSquared(), v = c.LengthSquared();
            center = a + new Vector2(c.Y * u - b.Y * v, b.X * v - c.X * u) / (2 * cross);
            float r = Vector2.Distance(a, center);
            if (r is < 5 or > 320) return 0;
            float sum = 0, absolute = 0;
            for (int i = 1; i < arc.Count; i++)
            {
                var radial = arc[i] - center;
                if (Math.Abs(radial.Length() - r) > Math.Max(3, r * .19f)) return 0;
                float step = Turn(arc[i - 1] - center, radial);
                if (Math.Abs(step) > 1.6f) return 0;
                sum += step;
                absolute += Math.Abs(step);
            }
            Curving = Math.Abs(sum) >= Math.Max(.36f, absolute * .85f);
            if (!Curving || Math.Abs(sum) < 1.15f) return 0;
            TracedArc = true;
            // Estimate diameter from the arc so a quarter turn can zoom.
            // Require a substantial chord too, since tiny wobbles can fit
            // a circle of almost any radius.
            if (r < 9 || 2 * r + .001f < minimumDiameter || c.Length() < .55f * minimumDiameter) return 0;
            angle = sum;
            Locked = true;
        }
        else
        {
            float step = Turn(last - center, p - center);
            last = p;
            if (Math.Abs(step) > 1.6f || (p - center).Length() < 5) return 0;
            if (Math.Abs(step) >= .02f) LastMotion = now;
            angle += step;
        }
        int next = (int)MathF.Round(angle * PointsPerTurn / MathF.Tau, MidpointRounding.AwayFromZero);
        int delta = next - steps;
        steps = next;
        if (delta != 0) { LastMotion = now; Running = true; }
        return delta;
    }
}

public sealed class ZoomDial
{
    public bool Enabled { get; set; } = true;
    public bool Smooth { get; set; } = true;
    public int InMs { get; set; } = 3000;
    public int OutMs { get; set; } = 3000;
    double target = 50;
    public int Requested { get => (int)Math.Clamp(Math.Round(target), 1, 100); set => target = Math.Clamp(value, 1, 100); }
    public double Estimated { get; set; } = 50;
    public int Percent => (int)Math.Round(Estimated);
    public int Range(int sign) => Math.Clamp(sign > 0 ? InMs : OutMs, ZoomHold.MinRange, 15000);

    public void Anchor() => target = Estimated;

    // The display has 99 intervals between 1 and 100. Keep fractional
    // positions so 50 angular steps use exactly half the calibrated time.
    // Only the readout has endpoints. A timing estimate cannot tell whether
    // Stellaris is actually at a limit. Always accept fresh rotation.
    public void Request(double delta, bool preview = false)
    {
        target += delta * .99;
        // Diagnostics has no trigger delivery to debit past an endpoint.
        if (preview) target = Math.Clamp(target, 1, 100);
    }

    public void SetEstimate(SnapZoom zoom, double value)
    {
        int old = Percent;
        Estimated = Math.Clamp(value, 1, 100);
        zoom.Level += Percent - old;
    }

    public void Delivered(SnapZoom zoom, int sign, long ms)
        => Travel(zoom, sign * ms / (double)Range(sign));

    public void Travel(SnapZoom zoom, double fraction)
    {
        double raw = Estimated + fraction * 99;
        SetEstimate(zoom, raw);
        // Debit the full delivered time even when the displayed zoom saturates.
        target += Estimated - raw;
    }

    public int RemainingMs(int sign) =>
        Math.Max(0, (int)Math.Round((target - Estimated) * sign * Range(sign) / 99));
}

// The dial charges the actual contact time only after UP. While held,
// subtract elapsed time so another angular sample extends the same press
// by just the additional arc. Never issue a timer-driven catch-up press.
public static class ZoomHold
{
    public const int IdleMs = 120;
    public const int MinRange = 200;
    // One short PXPlay contact per decision. On the SM-X930 the observed
    // travel across Sol took about 26–28 R2 or 30–34 L2 short contacts.
    public const int PulseMs = 17;
    public const int ProInMs = 27 * PulseMs, ProOutMs = 32 * PulseMs;
    public const int MinIntervalMs = 55;
    public static bool Pulsed(ZoomDial dial, int sign) => dial.Range(sign) <= 700;

    // Never queue a burst. The angle retains the fractional remainder
    // after each UP. A new pulse requires another angular sample.
    public static int Pulse(ZoomDial dial, int sign, long sinceStart) =>
        sign != 0 && sinceStart >= MinIntervalMs && dial.RemainingMs(sign) > PulseMs / 2 ? PulseMs : 0;

    public static int Delay(ZoomDial dial, int sign, long elapsedMs)
    {
        long remaining = dial.RemainingMs(sign) - elapsedMs;
        if (remaining <= 0 || (elapsedMs == 0 && remaining < 12 && dial.Requested is not (1 or 100))) return 0;
        return (int)Math.Min(remaining, IdleMs);
    }
}
