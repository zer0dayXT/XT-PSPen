using System.Numerics;

namespace PSPen.Core;

// Each pair of taps measures how the scene moved under a fixed stick
// command. Camera travel is opposite to the displacement of the landmark.
public readonly record struct AimReading(Vector2 Velocity, SnapTravel Travel)
{
    public static Vector2 Direction(int round) => round switch
    {
        0 => Vector2.UnitX,
        1 => Vector2.UnitY,
        2 => Vector2.Normalize(Vector2.One),
        _ => throw new ArgumentOutOfRangeException(nameof(round))
    };

    public static AimReading? Measure(Profile p, int round, Vector2 start, Vector2 end, int width, int ms)
    {
        var travel = SnapTravel.Measure(p, start, end, width, ms);
        if (travel == null) return null;
        var velocity = (start - end) * (1000f / ms);
        // Reject reversed motions and obvious mismatches between stars.
        if (Vector2.Dot(Vector2.Normalize(velocity), Direction(round)) < .8660254f) return null;
        return new AimReading(velocity, travel);
    }
}

// Horizontal and vertical velocities are the columns of the camera response
// matrix, expressed relative to horizontal speed. D is the diagonal response
// in this basis. Store scalar components so Android's JSON context preserves them.
public sealed record DirectionalAim(float Hx, float Hy, float Vx, float Vy, float Dx, float Dy,
    bool InvertX, bool InvertY)
{
    float Determinant => Hx * Vy - Vx * Hy;
    Vector2 Resolve(Vector2 v) => new((Vy * v.X - Vx * v.Y) / Determinant,
        (Hx * v.Y - Hy * v.X) / Determinant);

    public static DirectionalAim? Fit(Profile p, AimReading horizontal, AimReading vertical, AimReading diagonal)
    {
        float speed = horizontal.Velocity.Length();
        var h = horizontal.Velocity / speed;
        var v = vertical.Velocity / speed;
        var axes = new DirectionalAim(h.X, h.Y, v.X, v.Y, 0, 0, p.InvertX, p.InvertY);
        var d = axes.Resolve(diagonal.Velocity / speed);
        var fit = axes with { Dx = d.X, Dy = d.Y };
        return fit.Usable(p) ? fit : null;
    }

    public bool Usable(Profile p) => InvertX == p.InvertX && InvertY == p.InvertY &&
        Hx is >= .85f and <= 1.01f && Math.Abs(Hy) <= .51f && Vy is >= .25f and <= 4 &&
        Math.Abs(Vx) <= .6f * Vy && Determinant > .2f &&
        Dx is >= .12f and <= 2 && Dy is >= .12f and <= 2;

    // Split the desired travel into a diagonal portion and one remaining
    // axis. Reflect in the calibrated axes for untested quadrants. The result
    // encodes stick direction and the equivalent horizontal travel for timing.
    public Vector2 Correct(Vector2 target)
    {
        var axes = Resolve(target);
        var distance = Vector2.Abs(axes);
        float diagonal = Math.Min(distance.X / Dx, distance.Y / Dy);
        var input = distance + diagonal * (Vector2.Normalize(Vector2.One) - new Vector2(Dx, Dy));
        return new(MathF.CopySign(input.X, axes.X), MathF.CopySign(input.Y, axes.Y));
    }
}
