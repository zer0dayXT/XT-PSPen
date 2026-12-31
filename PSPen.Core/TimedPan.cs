using System.Numerics;

namespace PSPen.Core;

// Geometry 9's opening fixed-contact plan, without its output worker or
// follow-up corrections. There is no physical timer in this replay.
public sealed class TimedPan
{
    const int Tolerance = 9, Tail = 7, MaxHold = 15000;
    public Vector2 Origin { get; }
    public Vector2 Stick { get; }
    public float Pitch { get; }
    public int Zoom { get; }
    public float Gain { get; }
    public int InitialMs { get; }

    public TimedPan(Vector2 tap, float pitch, int zoom, int speedPercent, TravelMemory memory)
    {
        if (!float.IsFinite(tap.LengthSquared()) || !float.IsFinite(pitch))
            throw new ArgumentOutOfRangeException(nameof(tap));
        Origin = tap;
        Pitch = Math.Clamp(pitch, .34f, .985f);
        Zoom = Math.Clamp(zoom, 1, 100);

        float k = LiveGeometry.Gradient(Pitch);
        var startPlane = tap / Math.Max(.15f, 1 + k * tap.Y);
        Gain = memory.Estimate(tap, Pitch, Zoom);
        float distance = tap.Length();
        if (distance <= Tolerance) return;

        // Invert projection and the measured per-axis square response.
        var aim = startPlane / new Vector2(1, Pitch);
        static float Axis(float a) => MathF.CopySign(MathF.Sqrt(Math.Abs(a)), a);
        var direction = Vector2.Normalize(new Vector2(Axis(aim.X), Axis(aim.Y)));
        float power = distance switch { < 35 => .08f, < 70 => .10f, < 115 => .12f, < 180 => .14f, _ => .16f };
        float cruise = Math.Clamp((distance - 70) / 110, 0, 1);
        power *= MathF.Sqrt(1 + cruise * (Math.Clamp(speedPercent, 50, 200) / 100f - 1));

        Vector2 PlaneSpeed(float p) => SolResponse.Velocity(direction * p, Pitch, Zoom) * new Vector2(1, Pitch);
        // Keep predicted local movement inside the useful video search range.
        float Rate(float p)
        {
            var v = PlaneSpeed(p);
            return (v + tap * (k * v.Y)).Length() * (1 + k * tap.Y) * Gain;
        }
        if (Rate(power) > 850)
        {
            float lo = .08f;
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + power) / 2;
                if (Rate(mid) <= 850) lo = mid;
                else power = mid;
            }
            power = lo;
        }
        Stick = direction * power;
        var speed = PlaneSpeed(power);
        float nominalMs = 1000 * startPlane.Length() / speed.Length();
        InitialMs = (int)Math.Clamp(MathF.Round(nominalMs / Gain - Tail), 30, MaxHold);
    }
}
