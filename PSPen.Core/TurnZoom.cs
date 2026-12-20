using System.Numerics;

namespace PSPen.Core;

// Coordinates are in dp, with positive Y down. Acquire a center from the
// initial arc, then unwrap successive angles so direction can reverse.
internal sealed class TurnZoom
{
    readonly List<Vector2> arc = [];
    Vector2 center, last;
    float angle;
    int steps;
    public bool Locked { get; private set; }
    public bool Curving { get; private set; }
    public bool Running { get; private set; }
    public long LastMotion { get; private set; }

    public void Reset()
    {
        arc.Clear();
        Locked = Running = Curving = false;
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
            if (arc.Count >= 128) arc.RemoveAt(0);
            arc.Add(p);
            if (arc.Count < 5) return 0;
            Vector2 a = arc[0], b = arc[arc.Count / 2] - a, c = p - a;
            float cross = b.X * c.Y - b.Y * c.X;
            if (Math.Abs(cross) < 30 || b.Length() < 7 || (b - c).Length() < 7) return 0;
            float u = b.LengthSquared(), v = c.LengthSquared();
            center = a + new Vector2(c.Y * u - b.Y * v, b.X * v - c.X * u) / (2 * cross);
            float r = Vector2.Distance(a, center);
            if (r is < 9 or > 230) return 0;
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
            if (!Curving || Math.Abs(sum) < 1.35f) return 0;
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
        int next = (int)MathF.Round(angle * 25 / MathF.Tau);
        int delta = next - steps;
        steps = next;
        if (delta != 0) { LastMotion = now; Running = true; }
        return delta;
    }
}

public sealed class ZoomDial
{
    public bool Enabled { get; set; } = true;
    // Independent of the stored endpoint calibration. Some games zoom a
    // whole step on every down, even for an extremely short trigger press.
    public int MaxTurnMs { get; set; } = 120;
    public int InMs { get; set; } = 3000;
    public int OutMs { get; set; } = 3000;
    public int Requested { get; set; } = 50;
    public double Estimated { get; set; } = 50;
    public int Percent => (int)Math.Round(Estimated);
    public int Range(int sign) => Math.Clamp(sign > 0 ? InMs : OutMs, 500, 15000);
    public double CommandRange(int sign) => Math.Min(Range(sign), Math.Clamp(MaxTurnMs, 40, 1500) * 99.0 / 25);

    public void Request(int delta) => Requested = Math.Clamp(Requested + delta, 1, 100);

    public void SetEstimate(SnapZoom zoom, double value)
    {
        int old = Percent;
        Estimated = Math.Clamp(value, 1, 100);
        zoom.Level += Percent - old;
    }

    public void Delivered(SnapZoom zoom, int sign, long ms) =>
        SetEstimate(zoom, Estimated + sign * ms * 99.0 / CommandRange(sign));

    public int RemainingMs(int sign) =>
        Math.Max(0, (int)Math.Round((Requested - Estimated) * sign * CommandRange(sign) / 99));
}

// Only a fresh angular sample can start a pulse. A stationary pen cannot
// spend leftover time from a fast turn, even if a callback arrives late.
public sealed class ZoomPulses
{
    long earliest;
    public int Next(ZoomDial dial, int sign, long now)
    {
        int ms = dial.RemainingMs(sign);
        if (now < earliest || ms == 0) return 0;
        // A short final step must still be able to reach 1% and 100%.
        if (ms < 32 && dial.Requested is not (1 or 100)) return 0;
        earliest = now + 150;
        return Math.Clamp(ms, 32, 48);
    }
}
