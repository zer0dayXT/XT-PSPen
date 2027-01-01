using System.Numerics;

namespace PSPen.Core;

// Geometry 11, SM-X930 / PXPlay. See camera_lab/geometry11.
// Each axis has a signed quadratic response and its own cutoff.
public readonly record struct StickAxes(int X, int Y, int Z, int Rz)
{
    const float Scale = 32767;
    const float Gain = 2.02f; // sqrt(21868 / 5350)
    const float Bias = .004f;
    const float Floor = .112f;
    public const float Fine = .056f;

    static int Encode(float value) => (int)MathF.Round(Math.Clamp(value, -1, 1) * Scale);

    static float Pan(float value)
    {
        if (Math.Abs(value) < Floor * .707f) return 0;
        return MathF.CopySign(Math.Max(Floor, Math.Abs(value)), value) + Bias;
    }

    public static StickAxes From(Control key, Vector2 deflection, GameKind game = GameKind.Stellaris)
    {
        float length = deflection.Length();
        if (!float.IsFinite(length) || length == 0) return default;
        if (key == Control.RightStick)
        {
            var right = deflection / Math.Max(1, length);
            return new(0, 0, Encode(right.X), Encode(right.Y));
        }
        if (key != Control.LeftStick) return default;
        if (game == GameKind.Standard)
        {
            var raw = deflection / Math.Max(1, length);
            return new(Encode(raw.X), Encode(raw.Y), 0, 0);
        }
        // Match the touch path's travel at Live powers. Keep manual input
        // monotonic and leave headroom for the rest of the physical throw.
        float power = length <= .23f ? length * Gain :
            .23f * Gain + (1 - .23f * Gain) * Math.Min(1, (length - .23f) / .77f);
        var p = deflection / length * Math.Max(power, Floor);
        return new(Encode(Pan(p.X)), Encode(Pan(p.Y)), 0, 0);
    }

    // Predict the actually emitted axes, including components clipped by
    // the game dead zone. Normalize to the measured overhead belt view.
    public Vector2 BeltVelocity()
    {
        static float Speed(int code, float rate)
        {
            if (code == 0) return 0;
            float v = code / Scale - Bias;
            return rate * v * Math.Abs(v);
        }
        return new(Speed(X, 5350), Speed(Y, 5127));
    }

    public static Vector2 Velocity(Vector2 command, float pitch, int zoom)
    {
        var velocity = From(Control.LeftStick, command).BeltVelocity();
        // The small measured Y compression is already applied in projection.
        velocity.Y *= 5350f / 5127;
        return velocity * (SolResponse.Cruise(pitch, zoom) / SolResponse.Cruise(.985f, 66));
    }
}
