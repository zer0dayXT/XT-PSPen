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

    public MapMotion? Measure(byte[] frame, int width, Vector2 expected = default) =>
        MapMotion.Compare(origin, frame, width, frame.Length / width, mapPan: true,
            target: target * (width / 2f), expected: expected * (width / 2f));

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

    public Vector2 For(Profile profile, Vector2 target)
    {
        var next = (profile.Bindings[Gesture.Hover], profile.MapSpeed, profile.Dial.Percent);
        if (key != next) { key = next; positive = negative = Vector2.One; }
        return new(target.X < 0 ? negative.X : positive.X, target.Y < 0 ? negative.Y : positive.Y);
    }

    public void Learn(Vector2 expected, Vector2 observed)
    {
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
    PanResponse? feedback;

    public TapPulse Plan(Profile profile, PanResponse? response = null)
    {
        if (InitialMs != 0 || Centered) throw new InvalidOperationException("No new movement needed.");
        var drive = profile.Drive;
        var aim = profile.Rates.AimFor(profile)?.Aim;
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
        InitialMs = HoldMs = (int)Math.Clamp(Math.Round(ms), SnapTravel.MinimumMs, SnapTravel.ConfirmedLimitMs);
        return new(profile.Analog(Vector2.Normalize(command) * 100, true), HoldMs);
    }

    // Use predicted translation only to position the patch search window.
    // Measured frame motion is the sole source of progress.
    public Vector2 ExpectedShift(int videoMs) =>
        -target * (Math.Max(0, videoMs - observedMs) / (float)Math.Max(InitialMs / 2, HoldMs));

    public void LearnLanding(int heldMs)
    {
        if (heldMs >= 160 && InitialMs > 0 && InitialMs < SnapTravel.ConfirmedLimitMs)
            feedback?.Learn(target * ((float)heldMs / InitialMs), Travel);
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
        // Short pans may have only one sample, heavily influenced by stream
        // latency. Leave those on the original timer.
        if (InitialMs < 750 || videoMs < 260 || progress < .1f || motion.Matches < 7) return false;
        // A late frame or a changing scene must never create an unlimited hold.
        int estimate = (int)Math.Round(videoMs / progress);
        int next = Math.Clamp(estimate, Math.Max(SnapTravel.MinimumMs, InitialMs / 2),
            Math.Min(SnapTravel.ConfirmedLimitMs, InitialMs * 3 / 2));
        if (Math.Abs(HoldMs - next) < 15) return false;
        HoldMs = next;
        return true;
    }
}
