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
            // While the stick is held, repeated taps on the same target
            // must not tear down the contact or queue multiple presses.
            if (!Moving) first = null;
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
        if (press) first = null;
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

// One reference for each leg of the visual measurement. The stick stays
// down while frames advance. After release both samples use the same origin.
public sealed class PanReference(byte[] origin, Vector2 target = default)
{
    MapMotion? last;

    public MapMotion? Measure(byte[] frame, int width, Vector2 expected = default)
    {
        var aim = target * (width / 2f);
        var offset = expected * (width / 2f);
        return MapMotion.Compare(origin, frame, width, frame.Length / width, mapPan: true,
            target: aim, expected: offset);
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
        var next = (profile.Bindings[Gesture.Hover], profile.MapSpeed, profile.Dial.Percent);
        if (key != next) { key = next; positive = negative = speed = Vector2.One; }
        return speed * new Vector2(target.X < 0 ? negative.X : positive.X, target.Y < 0 ? negative.Y : positive.Y);
    }

    public void Learn(Vector2 expected, Vector2 observed, int matches = 0)
    {
        if (expected.LengthSquared() < 1e-8f || !float.IsFinite(observed.LengthSquared())) return;
        float progress = Vector2.Dot(expected, observed) / expected.LengthSquared();
        float alignment = Vector2.Dot(expected, observed) / (expected.Length() * observed.Length());
        // A 19 px landing still spans three pixels at tracking resolution.
        // Require strong consensus and limit how much a short observation
        // can slow the prediction. Never learn a stall or transverse motion.
        if (observed.Length() < .018f)
        {
            if (matches >= 12 && observed.Length() >= .010f && expected.Length() >= .08f &&
                progress is >= .015f and < .65f && alignment >= .97f)
                ApplySpeed(expected, new(Math.Max(progress, 1f / 3)));
            return;
        }
        if (!(alignment >= .9f)) return;
        // A large, well-aligned miss indicates a different camera speed.
        // Share the speed with the opposite direction. A well-resolved
        // diagonal also measures how perspective affects each axis.
        if (expected.Length() >= .08f &&
            progress is >= .04f and < .65f or > 1.45f and <= 12f &&
            alignment >= .95f)
        {
            var change = new Vector2(progress);
            if (Math.Min(Math.Abs(expected.X), Math.Abs(expected.Y)) >= .08f &&
                Math.Min(Math.Abs(observed.X), Math.Abs(observed.Y)) >= .02f)
                change = Vector2.Clamp(observed / expected, change * .8f, change * 1.2f);
            ApplySpeed(expected, change);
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

    void ApplySpeed(Vector2 expected, Vector2 change)
    {
        // A near-vertical pan cannot measure horizontal speed or vice versa.
        if (Math.Abs(expected.X) < .25f * Math.Abs(expected.Y)) change.X = 1;
        if (Math.Abs(expected.Y) < .25f * Math.Abs(expected.X)) change.Y = 1;
        speed = Vector2.Clamp(speed * change, new(.05f), new(3f));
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
    double plannedMs;
    int lastProgressMs;
    PanResponse? feedback;

    public TapPulse Plan(Profile profile, PanResponse? response = null, float perspective = 1)
    {
        if (InitialMs != 0 || Centered) throw new InvalidOperationException("No new movement needed.");
        var cell = profile.Rate;
        var aim = profile.Rates.AimFor(profile)?.Aim;
        var command = aim?.Correct(target) ?? target;
        double ms = cell.Milliseconds(command.Length());
        if (visual && aim == null)
        {
            // Initial px/s from the SM-X930 Sol system tests at 20%.
            // Opposite pans showed slightly different axis speeds. Use saved
            // rates when available, preserving their calibrated horizontal speed.
            var rate = new Vector2(target.X < 0 ? 1000 : 895, target.Y < 0 ? 760 : 715);
            if (cell.Source == RateSource.Model)
            {
                feedback = response;
                // Scale the Sol estimate by the model's relative zoom speed.
                // The physical stick radius remains the slider percentage.
                var reference = profile.Rates.Lookup(profile.Bindings[Gesture.Hover], 1, 20,
                    profile.SnapMs > 0 ? profile.SnapMs : 600);
                rate *= (float)(cell.UnitsPerSecond / reference.UnitsPerSecond / 1480);
            }
            else rate *= (float)cell.UnitsPerSecond / rate.X;
            // Diagonal speeds followed the square of each stick component.
            // Invert the response once, before the contact starts.
            var seconds = target / rate / (feedback?.For(profile, target) ?? Vector2.One);
            command = new(MathF.CopySign(MathF.Sqrt(Math.Abs(seconds.X)), seconds.X),
                MathF.CopySign(MathF.Sqrt(Math.Abs(seconds.Y)), seconds.Y));
            ms = 1000d * (Math.Abs(seconds.X) + Math.Abs(seconds.Y));
        }
        // Keep the baseline rate for LearnLanding. A deliberate change in
        // hold time must not be learned a second time as a speed change.
        plannedMs = ms;
        InitialMs = HoldMs = DurationAt(visual && aim == null ? perspective : 1);
        return new(profile.Analog(Vector2.Normalize(command) * 100, true), HoldMs);
    }

    public int DurationAt(float factor) => (int)Math.Clamp(
        Math.Round(plannedMs * (float.IsFinite(factor) ? Math.Clamp(factor, .88f, 1.12f) : 1)),
        SnapTravel.MinimumMs, SnapTravel.ConfirmedLimitMs);

    // Use predicted translation only to position the patch search window.
    // Measured frame motion is the sole source of progress.
    public Vector2 ExpectedShift(int videoMs) =>
        -target * (Math.Max(0, videoMs - observedMs) / (float)Math.Max(InitialMs / 2, HoldMs));

    public void LearnLanding(int heldMs, int matches = 0)
    {
        if (heldMs >= 160 && plannedMs >= SnapTravel.MinimumMs)
            feedback?.Learn(target * (float)(heldMs / plannedMs), Travel, matches);
    }

    public void Observe(MapMotion motion, int width) =>
        Remaining = motion.Scale * Remaining + motion.Shift * (2f / width);

    public bool UpdateHold(MapMotion motion, int width, int videoMs)
    {
        if (HoldMs == 0) return false;
        // Advance time and distance together. A subpixel sample still uses
        // the prior origin, so accumulating it here would count it twice.
        if (AdvanceReference(motion))
        {
            Observe(motion, width);
            observedMs = videoMs;
        }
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

    public static bool AdvanceReference(MapMotion motion) => motion.Shift.LengthSquared() >= .5f;
}
