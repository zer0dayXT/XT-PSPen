using System.Numerics;

namespace PSPen.Core;

// Display-sized ground plane, seconds for velocity and milliseconds for time.
// See camera_lab/geometry7 for the full-stick and synchronized tablet traces.
public static class SolResponse
{
    static float Mix(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);

    // Divide out pitch at the two observed elevations before interpolating.
    public static float Cruise(float pitch, int zoom)
    {
        float close = (zoom - 1) / 99f;
        return Mix(Mix(1667, 1695, close) / .34f, Mix(4732, 11302, close) / .985f,
            (pitch - .34f) / (.985f - .34f));
    }

    // Piecewise square law for partial commands. The 40% Pro calibration
    // and full-stick sweeps constrain the upper end, outside Live's cap.
    static float Response(float power)
    {
        float Band(float lo, float hi, float a, float b) =>
            Mix(a, b, (power * power - lo * lo) / (hi * hi - lo * lo));
        return power switch
        {
            <= .04f => 0,
            <= .08f => Band(.04f, .08f, 0, 106.55f),
            <= .16f => Band(.08f, .16f, 106.55f, 400),
            <= .20f => Band(.16f, .20f, 400, 595.5f),
            <= .40f => Band(.20f, .40f, 595.5f, 3800),
            _ => Band(.40f, 1, 3800, 4800)
        };
    }

    public static Vector2 Velocity(Vector2 stick, float pitch, int zoom)
    {
        float power = stick.Length();
        if (power <= .04f) return default;
        var unit = stick / power;
        return unit * Vector2.Abs(unit) * (Response(power) * Cruise(pitch, zoom) / 4800);
    }

    // Integral of a linear speed ramp, in equivalent ms at cruise.
    // The full-stick clock starts at visible onset. The low-power clock
    // starts at rendered touch. Both continue at constant speed on hold.
    public static float TravelMs(long elapsed, float power)
    {
        float Ramp(float delay, float rise)
        {
            float t = Math.Max(0, elapsed - delay);
            return t < rise ? t * t / (2 * rise) : t - rise / 2;
        }
        float mid = Ramp(0, 138);
        return power <= .4f
            ? Mix(Ramp(40, 60), mid, (power - .23f) / .17f)
            : Mix(mid, Ramp(20, 185), (power - .4f) / .6f);
    }
}
