using System.Numerics;

namespace PSPen.Core;

public enum TapAction { Move, Select, Queued }

public sealed class MapTaps
{
    Vector2? first;
    long at;
    public bool Moving { get; private set; }
    public bool PendingCross { get; private set; }

    public TapAction Tap(Profile profile, Vector2 pointDp, long now)
    {
        int radius = Math.Clamp(profile.SelectRadiusDp, 4, 80);
        if (first is { } anchor && now >= at && now - at <= Math.Clamp(profile.SelectWindowMs, 100, 5000) &&
            Vector2.DistanceSquared(pointDp, anchor) <= radius * radius)
        {
            first = null;
            PendingCross = Moving;
            return Moving ? TapAction.Queued : TapAction.Select;
        }
        first = pointDp;
        at = now;
        Moving = true;
        PendingCross = false;
        return TapAction.Move;
    }

    public bool Arrive()
    {
        bool press = PendingCross;
        Moving = PendingCross = false;
        return press;
    }

    public void Cancel()
    {
        first = null;
        Moving = PendingCross = false;
    }
}

public readonly record struct TapPulse(Vector2 Stick, int Duration);

// Each measurement is relative to the same pre-pulse frame. A blurred or
// missing frame cannot add a spurious displacement or double-count travel.
public sealed class PanReference(byte[] origin, Vector2 target = default)
{
    MapMotion? last;

    public MapMotion? Measure(byte[] frame, int width) =>
        MapMotion.Compare(origin, frame, width, frame.Length / width, mapPan: true, target: target * (width / 2f));

    public bool Settled(MapMotion? sample, long sinceReleaseMs)
    {
        var prior = last;
        last = sample;
        return sinceReleaseMs >= 350 && prior is { } a && sample is { } b &&
            Vector2.Distance(a.Shift, b.Shift) <= Math.Max(1f, b.Shift.Length() * .06f);
    }
}

// All offsets use half the screen width as one unit, including vertical
// distances. MapMotion describes the stars' motion, opposite to camera travel.
public sealed class TapPan(Vector2 target, bool visual)
{
    public Vector2 Remaining { get; private set; } = target;
    // At 20% deflection one video frame of camera travel is about 12 px
    // on the tablet. Allow a small landing tolerance to avoid reversing
    // the stick repeatedly when the target is already under the center dot.
    public bool Centered => Remaining.Length() <= .006f;
    public int Steps { get; private set; }
    Vector2 previous;
    float ratio = 1, angle;
    float predicted;
    int misses;

    public TapPulse Next(Profile profile)
    {
        previous = Remaining;
        var goal = Vector2.Transform(Remaining, Matrix3x2.CreateRotation(angle));
        bool fine = visual && Steps > 0 && Remaining.Length() < .075f;
        // A nearly horizontal/vertical correction often loses its small
        // component to the per-axis dead zone. Finish the long axis first.
        if (fine && Math.Abs(Remaining.X) > 1.6f * Math.Abs(Remaining.Y))
            goal = new(Remaining.X, 0);
        else if (fine && Math.Abs(Remaining.Y) > 1.6f * Math.Abs(Remaining.X))
            goal = new(0, Remaining.Y);
        var command = profile.Rates.AimFor(profile)?.Aim?.Correct(goal) ?? goal;
        var drive = profile.Drive;
        // The uncalibrated model substantially underestimated PXPlay's
        // travel in the Sol system. Start conservatively until the first
        // measured displacement replaces this estimate.
        if (visual && Steps == 0 && drive.Rate.Source == RateSource.Model) ratio = .55f;
        if (fine && misses == 0 && drive.Rate.Source == RateSource.Model)
            ratio = Math.Min(.55f, ratio);
        double ms = drive.Rate.Milliseconds(command.Length()) * ratio;
        if (visual)
        {
            // Stay inside the image matcher's search area with room for
            // unexpected camera speed. Slow down near the target.
            ms *= Math.Min(fine ? .76 : .88, (Steps == 0 ? .10 : .14) / Remaining.Length());
        }
        int duration = (int)Math.Clamp(Math.Round(ms), SnapTravel.MinimumMs,
            visual ? 850 : SnapTravel.ConfirmedLimitMs);
        predicted = goal.Length() * duration /
            (float)(drive.Rate.Milliseconds(command.Length()) * ratio);
        Steps++;
        return new(profile.Analog(Vector2.Normalize(command) * 100, true), duration);
    }

    public void Observe(MapMotion motion, int width) =>
        Remaining = motion.Scale * Remaining + motion.Shift * (2f / width);

    // Update the next pulse only from a settled, tracked displacement.
    // No learning leaks from one target to the next.
    public bool Refine()
    {
        if (Centered) return true;
        var actual = previous - Remaining;
        if (Steps >= 18 || !float.IsFinite(Remaining.Length())) return false;
        if (actual.Length() < .003f)
        {
            // A short command can be swallowed by stick startup latency.
            ratio = Math.Min(5, ratio * 1.5f);
            return ++misses < 2;
        }
        misses = 0;
        float dot = Vector2.Dot(previous, actual);
        if (dot <= 0 || Remaining.Length() >= previous.Length() * 1.15f) return false;
        float error = MathF.Atan2(previous.X * actual.Y - previous.Y * actual.X, dot);
        angle = Math.Clamp(angle - error * .7f, -.45f, .45f);
        ratio = Math.Clamp(ratio * Math.Clamp(predicted / actual.Length(), .5f, 2), .2f, 5);
        return true;
    }
}
