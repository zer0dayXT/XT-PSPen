using System.Numerics;

namespace PSPen.Core;

// Use the displacement of one stationary landmark, in half-screen widths.
// Two pulse lengths distinguish startup time from sustained travel speed.
public sealed record SnapTravel(int Speed, Control Stick, float Near, int NearMs, float Far, int FarMs)
{
    public const int FirstMs = 160;
    public const int LimitMs = 5000;

    public static float Measure(Vector2 before, Vector2 after, float width, int direction)
    {
        float shift = (before.X - after.X) * direction;
        if (width <= 0 || shift < width * .012f || shift > width * .9f ||
            Math.Abs(before.Y - after.Y) > Math.Max(width * .012f, shift * .25f)) return 0;
        return shift * 2 / width;
    }

    public static int ReturnMs(float first) => first switch
    {
        > .42f => 80,
        < .12f => 480,
        _ => 320
    };

    public static SnapTravel? Fit(Profile profile, float first, float second)
    {
        int next = ReturnMs(first);
        var (near, a, far, b) = next < FirstMs
            ? (second, next, first, FirstMs) : (first, FirstMs, second, next);
        if (near <= 0 || far < 1.25f * near || far > 1.8f || far / near > 4f * b / a) return null;
        return new(profile.MapSpeed, profile.Bindings[Gesture.Hover], near, a, far, b);
    }

    public bool Matches(Profile profile) => Speed == profile.MapSpeed &&
        Stick == profile.Bindings[Gesture.Hover] && Near > 0 && Far > Near && FarMs > NearMs && NearMs > 0;

    public int Duration(float distance)
    {
        float ms = NearMs + (distance - Near) * (FarMs - NearMs) / (Far - Near);
        // With deceleration the fitted line may cross zero above zero travel.
        // For those close targets interpolate from the origin instead.
        if (distance < Near) ms = Math.Max(ms, NearMs * distance / Near);
        return Math.Clamp((int)MathF.Round(ms), 45, LimitMs);
    }
}
