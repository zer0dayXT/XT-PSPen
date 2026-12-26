using System.Numerics;

namespace PSPen.Core;

// Fits in camera_lab/test4. Distances are in the projected system plane.
// Integrate a linear speed ramp up to the directional speed limit, then
// invert that distance. The release offset represents extra settled travel
// in equivalent milliseconds of motion. Transport latency shifts both edges.
public readonly record struct CameraRamp(float Acceleration, float Speed)
{
    public float MotionSeconds(float distance)
    {
        float rise = Speed / Acceleration;
        return distance < Speed * rise / 2
            ? MathF.Sqrt(2 * distance / Acceleration)
            : distance / Speed + rise / 2;
    }

    public static int Duration(SystemProjection view, float distance, Vector2 direction, bool fast)
    {
        // The per-axis response is close to the square of the stick component.
        float factor = (direction * direction).Length();
        bool sol = view.Camera == CameraProfile.Sol;
        var ramp = sol ? new CameraRamp(27500, 3800 * factor)
            : new CameraRamp(fast ? 1100 : 820, 570 * factor);
        float ms = ramp.MotionSeconds(distance) * 1000;
        if (sol)
        {
            // Measured axis endpoints at 90, 143, 255 and 416 ms.
            ms -= fast ? 24 : 7;
            // V1, V3 and V4 all overshot by 7–10 ms of travel at close
            // zoom. Fade the correction out toward either axis.
            if (view.Radius is >= 145 and <= 185)
                ms -= 8 * Math.Clamp((1 - factor) / .16f, 0, 1);
        }
        else
        {
            float diagonal = Math.Clamp((1 - factor) / .293f, 0, 1);
            float extra = fast ? 135 : 43 + 22 * diagonal;
            // Share the acceleration fit across angles and zoom. At distances
            // already measured in Test 2 use the settled endpoint as a residual
            // correction, fading to the video curve outside its coverage.
            float shortMs = fast ? SystemProjection.Interpolate(distance,
                [19, 46, 60, 64, 111, 122, 168, 185], [76, 121, 170, 220, 305, 318, 420, 450])
                : SystemProjection.Interpolate(distance, [20, 32, 73, 103, 226, 312], [175, 220, 318, 420, 621, 780]);
            float blend = fast ? Math.Clamp((distance - 90) / 75, 0, 1)
                : Math.Clamp((distance - 103) / 70, 0, 1);
            float coverage = Math.Clamp((110 - view.Radius) / 30, 0, 1) *
                Math.Clamp((view.Pitch - .36f) / .12f, 0, 1);
            blend = float.Lerp(blend, Math.Clamp((distance - (fast ? 185 : 312)) / 120, 0, 1), coverage);
            ms = float.Lerp(shortMs, ms - extra, blend);
        }
        return Math.Max(65, (int)MathF.Round(ms));
    }
}
