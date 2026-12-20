using System.Numerics;

namespace PSPen.Core;

// Use the displacement of one stationary landmark, in half-screen widths.
// The origin and one observed distance define a speed. Keep both fields
// so the two nonzero samples saved by 0.14 continue to work.
public sealed record SnapTravel(int Speed, Control Stick, float Near, int NearMs, float Far, int FarMs)
{
    public const int MinimumMs = 17;
    public const int LimitMs = 5000;

    public static SnapTravel? Measure(Profile profile, Vector2 before, Vector2 after, float width, int duration)
    {
        var distance = Vector2.Distance(before, after);
        if (width <= 0 || duration <= 0 || !float.IsFinite(distance) || distance < 4) return null;
        return new(profile.MapSpeed, profile.Bindings[Gesture.Hover], 0, 0, distance * 2 / width, duration);
    }

    public bool Matches(Profile profile) => Speed == profile.MapSpeed && profile.UseAssignments &&
        Stick == profile.Bindings[Gesture.Hover] && Near >= 0 && Far > Near &&
        FarMs > NearMs && NearMs >= 0 && (Near == 0) == (NearMs == 0);

    public int Duration(float distance)
    {
        float ms = NearMs + (distance - Near) * (FarMs - NearMs) / (Far - Near);
        // With deceleration the fitted line may cross zero above zero travel.
        // For those close targets interpolate from the origin instead.
        if (Near > 0 && distance < Near) ms = Math.Max(ms, NearMs * distance / Near);
        return (int)Math.Clamp(MathF.Round(ms), MinimumMs, LimitMs);
    }
}
