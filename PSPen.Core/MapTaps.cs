using System.Numerics;

namespace PSPen.Core;

public enum TapAction { Move, Select, Queued }

public sealed class MapTaps
{
    Vector2? first;
    long at, landedAt;
    public bool Moving { get; private set; }
    public Control Pending { get; private set; } = Control.Off;
    public bool PendingCross => Pending == Control.Cross;
    public bool FleetTarget { get; private set; }

    // A pen-down can be the start of an exit or a replacement order.
    // Withdraw the command immediately, but keep tracking the same point.
    public void BeginFleetGesture()
    {
        if (FleetTarget) Pending = Control.Off;
    }

    public bool QueueFleetHold()
    {
        if (!FleetTarget || !Moving) return false;
        Pending = Control.Square;
        return true;
    }

    public TapAction Tap(Profile profile, Vector2 pointDp, long now, Vector2? fleetCenterDp = null)
    {
        bool fleet = fleetCenterDp.HasValue;
        int radius = Math.Clamp(profile.SelectRadiusDp, 4, 80);
        // Fleet taps are timestamped on pen-down and resolved after the
        // double-tap delay. Arrival can occur between these two events.
        long since = fleet && !Moving ? landedAt : at;
        if (fleet == FleetTarget && first is { } anchor && now >= at &&
            now - since <= Math.Clamp(profile.SelectWindowMs, 100, 5000) &&
            (Vector2.DistanceSquared(pointDp, anchor) <= radius * radius ||
             fleetCenterDp is { } center && Vector2.DistanceSquared(pointDp, center) <= radius * radius))
        {
            // While the stick is held, repeated taps on the same target
            // must not tear down the contact or queue multiple presses.
            if (!Moving) { Cancel(); return TapAction.Select; }
            Pending = Control.Cross;
            return TapAction.Queued;
        }
        first = pointDp;
        at = now;
        FleetTarget = fleet;
        Moving = true;
        Pending = Control.Off;
        return TapAction.Move;
    }

    public bool Arrive() => Complete(false, null, 0) == Control.Cross;

    public Control Complete(bool fleetSelected, float? errorPx, long now)
    {
        if (!Moving) return Control.Off;
        if (FleetTarget && (!fleetSelected || errorPx is not (>= 0 and <= 11)))
        {
            Cancel();
            return Control.Off;
        }
        var press = Pending;
        Moving = false;
        landedAt = now;
        if (press != Control.Off) Cancel();
        return press;
    }

    public void Cancel()
    {
        first = null;
        FleetTarget = Moving = false;
        Pending = Control.Off;
    }
}

public readonly record struct TapPulse(Vector2 Stick, int Duration);

// One reference for each leg of the visual measurement. The stick stays
// down while frames advance. After release both samples use the same origin.
public sealed class PanReference(byte[] origin, Vector2 target = default)
{
    MapMotion? last;

    public MapMotion? Measure(byte[] frame, int width, Vector2 expected = default)
    {
        var aim = target * (width / 2f);
        var offset = expected * (width / 2f);
        var motion = MapMotion.Compare(origin, frame, width, frame.Length / width, mapPan: true,
            target: aim, expected: offset);
        // After zooming, the old prediction can put slow motion entirely
        // outside the search window. Retry near the original positions.
        if (offset.Length() < 55) return motion;
        var nearby = MapMotion.Compare(origin, frame, width, frame.Length / width, mapPan: true, target: aim);
        if (nearby is not { } slow || slow.Matches <= (motion?.Matches ?? 0)) return motion;
        if (motion is { } predicted && predicted.Shift.LengthSquared() >= 4 && slow.Shift.LengthSquared() < 4)
            return predicted;
        return slow;
    }

    public bool Settled(MapMotion? sample, long sinceReleaseMs)
    {
        var prior = last;
        last = sample;
        return sinceReleaseMs >= 300 && prior is { } a && sample is { } b &&
            Vector2.Distance(a.Shift, b.Shift) <= Math.Max(1f, b.Shift.Length() * .06f);
    }
}

// Only keep numeric feedback while the same map session and settings are
// active. A different zoom, speed or stick must not inherit the last fit.
public sealed class PanResponse
{
    (Control Stick, int Speed, int Zoom) key;
    Vector2 positive = Vector2.One, negative = Vector2.One;
    Vector2 speed = Vector2.One;

    public Vector2 For(Profile profile, Vector2 target)
    {
        var next = (profile.Bindings[Gesture.Hover], profile.MapSpeed, profile.CurrentDial.Percent);
        if (key != next) { key = next; positive = negative = speed = Vector2.One; }
        return speed * new Vector2(target.X < 0 ? negative.X : positive.X, target.Y < 0 ? negative.Y : positive.Y);
    }

    public void Learn(Vector2 expected, Vector2 observed)
    {
        // A large, well-aligned miss indicates a different camera speed.
        // Share the speed with the opposite direction. A well-resolved
        // diagonal also measures how perspective affects each axis.
        float progress = Vector2.Dot(expected, observed) / expected.LengthSquared();
        if (expected.Length() >= .08f && observed.Length() >= .018f &&
            progress is >= .04f and < .65f or > 1.45f and <= 12f &&
            Vector2.Dot(expected, observed) >= .95f * expected.Length() * observed.Length())
        {
            var change = new Vector2(progress);
            if (Math.Min(Math.Abs(expected.X), Math.Abs(expected.Y)) >= .08f &&
                Math.Min(Math.Abs(observed.X), Math.Abs(observed.Y)) >= .02f)
                change = Vector2.Clamp(observed / expected, change * .8f, change * 1.2f);
            speed = Vector2.Clamp(speed * change, new(.05f), new(3f));
            return;
        }
        static float Adjust(float prior, float planned, float actual)
        {
            if (Math.Abs(planned) < .055f) return prior;
            float ratio = actual / planned;
            if (!float.IsFinite(ratio) || ratio is < .65f or > 1.45f) return prior;
            return Math.Clamp(prior * (1 + .55f * (ratio - 1)), .6f, 1.6f);
        }
        if (expected.X < 0) negative.X = Adjust(negative.X, expected.X, observed.X);
        else positive.X = Adjust(positive.X, expected.X, observed.X);
        if (expected.Y < 0) negative.Y = Adjust(negative.Y, expected.Y, observed.Y);
        else positive.Y = Adjust(positive.Y, expected.Y, observed.Y);
    }
}

// One heading and one deflection for the entire tap. Distances on both
// axes are in half-screen widths. The scene moves opposite to the stick.
public sealed class TapPan
{
    readonly Vector2 target;
    readonly bool visual;

    public TapPan(Vector2 target, bool visual)
    {
        this.target = Remaining = target;
        this.visual = visual;
    }

    public Vector2 Remaining { get; private set; }
    public Vector2 Travel => target - Remaining;
    public bool Centered => Remaining.Length() <= .006f;
    public bool WithinReticle => Remaining.Length() <= .015f;
    public int InitialMs { get; private set; }
    public int HoldMs { get; private set; }
    // Superseded while still in the game. Wake the output worker and let
    // the existing neutral move and up finish before the next contact.
    public void EndHold() => HoldMs = 0;
    int observedMs;
    float plannedMs;
    int lastProgressMs;
    PanResponse? feedback;

    public TapPulse Plan(Profile profile, PanResponse? response = null, TapPulse? measured = null)
    {
        if (InitialMs != 0 || Centered) throw new InvalidOperationException("No new movement needed.");
        if (measured is { } calibrated)
        {
            InitialMs = HoldMs = calibrated.Duration;
            return calibrated;
        }
        var drive = profile.Drive;
        var aim = profile.CurrentRates.AimFor(profile)?.Aim;
        var command = aim?.Correct(target) ?? target;
        double ms = drive.Rate.Milliseconds(command.Length());
        if (visual && aim == null)
        {
            // Initial px/s from the SM-X930 Sol system tests at 20%.
            // Opposite pans showed slightly different axis speeds. Use saved
            // rates when available, preserving their calibrated horizontal speed.
            var rate = new Vector2(target.X < 0 ? 1000 : 895, target.Y < 0 ? 760 : 715);
            if (drive.Rate.Source == RateSource.Model)
            {
                feedback = response;
                rate *= (float)(drive.StickPercent / 20 / 1480);
            }
            else rate *= (float)drive.Rate.UnitsPerSecond / rate.X;
            // Diagonal speeds followed the square of each stick component.
            // Invert the response once, before the contact starts.
            var seconds = target / rate / (feedback?.For(profile, target) ?? Vector2.One);
            command = new(MathF.CopySign(MathF.Sqrt(Math.Abs(seconds.X)), seconds.X),
                MathF.CopySign(MathF.Sqrt(Math.Abs(seconds.Y)), seconds.Y));
            ms = 1000d * (Math.Abs(seconds.X) + Math.Abs(seconds.Y));
        }
        plannedMs = (float)ms;
        InitialMs = HoldMs = (int)Math.Clamp(Math.Round(ms), SnapTravel.MinimumMs, SnapTravel.ConfirmedLimitMs);
        return new(profile.Analog(Vector2.Normalize(command) * 100, true), HoldMs);
    }

    // Use predicted translation only to position the patch search window.
    // Measured frame motion is the sole source of progress.
    public Vector2 ExpectedShift(int videoMs) =>
        -target * (Math.Max(0, videoMs - observedMs) / (float)Math.Max(InitialMs / 2, HoldMs));

    public void LearnLanding(int heldMs)
    {
        if (heldMs >= 160 && plannedMs >= SnapTravel.MinimumMs)
            feedback?.Learn(target * (heldMs / plannedMs), Travel);
    }

    public void Observe(MapMotion motion, int width) =>
        Remaining = motion.Scale * Remaining + motion.Shift * (2f / width);

    public bool UpdateHold(MapMotion motion, int width, int videoMs)
    {
        if (HoldMs == 0) return false;
        Observe(motion, width);
        observedMs = videoMs;
        float progress = Vector2.Dot(target - Remaining, target) / target.LengthSquared();
        if (progress >= 1 || progress < -.08f)
        {
            HoldMs = SnapTravel.MinimumMs;
            return true;
        }
        if (videoMs < 160 || motion.Matches < 7) return false;
        // Only extend while the scene is still moving along the original
        // line. Do not keep pushing against the edge of a map.
        float forward = Vector2.Dot(-motion.Shift, Vector2.Normalize(target));
        if (forward >= .6f) lastProgressMs = videoMs;
        else if (videoMs - lastProgressMs >= 850)
        {
            HoldMs = SnapTravel.MinimumMs;
            return true;
        }
        if (progress <= 0 || Travel.Length() * width / 2 < 1.8f ||
            Vector2.Dot(target, Travel) < .94f * target.Length() * Travel.Length()) return false;
        int estimate = (int)Math.Round(videoMs / progress);
        if (videoMs < 260 && estimate < 2 * InitialMs) return false;
        if (InitialMs < 750 && estimate <= InitialMs * 1.5f) return false;
        if (estimate > HoldMs && forward < .6f) return false;
        // Blend small revisions on long holds so one delayed video frame
        // doesn't override a consistent rate from a previous landing.
        if (InitialMs >= 1500 && Math.Abs(estimate - InitialMs) < InitialMs * .18f)
            estimate = (2 * InitialMs + estimate) / 3;
        // A slow map can need many times the original duration. Renew the
        // same contact a little at a time, with an absolute 6.5 s cutoff.
        int next = Math.Clamp(estimate, SnapTravel.MinimumMs,
            Math.Min(SnapTravel.ConfirmedLimitMs, Math.Max(InitialMs, videoMs + 1250)));
        if (Math.Abs(HoldMs - next) < 15) return false;
        HoldMs = next;
        return true;
    }
}
