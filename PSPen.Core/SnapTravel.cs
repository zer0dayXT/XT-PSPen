using System.Numerics;

namespace PSPen.Core;

// Use the displacement of one stationary landmark, in half-screen widths.
// The origin and one observed distance define a speed. Keep both fields
// so the two nonzero samples saved by 0.14 continue to work.
public sealed record SnapTravel(int Speed, Control Stick, float Near, int NearMs, float Far, int FarMs)
{
    public SnapAim Aim { get; init; }
    // Two consistent observations of the same target at the current zoom.
    // Older automatic fits can contain arbitrarily large times, so they
    // must not opt in to longer holds when a profile is upgraded.
    public bool ConfirmedRate { get; init; }
    public int VideoSamples { get; init; }
    public int StartupMs { get; init; }
    public float LastShift { get; init; }
    public int LastMs { get; init; }
    public const int MinimumMs = 17;
    public const int LimitMs = 900;
    public const int MaxLearnedEdgeMs = 2400;
    public const int ConfirmedLimitMs = 6500;
    public const float MinTravel = .08f;
    // Aim for roughly twice the minimum displacement, leaving room for
    // the landmark to stay visible. Calibration sends the raw slider value.
    public static ReadOnlySpan<int> TestDurations => [120, 320, 800, 1600];
    public static int SuggestedTest(Profile profile)
    {
        double ms = profile.UsingMap ? profile.CalibrationRate.Milliseconds(2 * MinTravel)
            : 2 * MinTravel * profile.SnapMs * 100 / Math.Max(1, profile.MapSpeed);
        int i = 0;
        while (i + 1 < TestDurations.Length && ms * ms > TestDurations[i] * TestDurations[i + 1]) i++;
        return i;
    }

    public static int MinimumPixels(int width) => (int)MathF.Ceiling(width * MinTravel / 2);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Reliable => Near >= 0 && Far > Near && Far >= MinTravel &&
        FarMs > NearMs && NearMs >= 0 && (Near == 0) == (NearMs == 0);

    public static SnapTravel? Measure(Profile profile, Vector2 before, Vector2 after, float width, int duration)
    {
        var distance = Vector2.Distance(before, after);
        if (width <= 0 || duration <= 0 || !float.IsFinite(distance)) return null;
        var sample = new SnapTravel(profile.MapSpeed, profile.Bindings[Gesture.Hover], 0, 0, distance * 2 / width, duration);
        return sample.Reliable ? sample : null;
    }

    public bool Matches(Profile profile) => Speed == profile.MapSpeed && profile.UseAssignments &&
        Stick == profile.Bindings[Gesture.Hover] && Reliable;

    public int Duration(float distance)
    {
        if (ConfirmedRate && Near == 0 && Far == 1)
            return (int)Math.Clamp(MathF.Round(distance * FarMs + StartupMs), MinimumMs, ConfirmedLimitMs);
        // 0.17 could save a huge slope after repeatedly hitting the pulse
        // limit. Its automatic estimates use the origin and a unit distance.
        int farMs = Near == 0 && Far == 1 ? Math.Min(MaxLearnedEdgeMs, FarMs) : FarMs;
        float ms = NearMs + (distance - Near) * (farMs - NearMs) / (Far - Near);
        // With deceleration the fitted line may cross zero above zero travel.
        // For those close targets interpolate from the origin instead.
        if (Near > 0 && distance < Near) ms = Math.Max(ms, NearMs * distance / Near);
        return (int)Math.Clamp(MathF.Round(ms), MinimumMs, Math.Min(LimitMs, FarMs * 3f));
    }
}
