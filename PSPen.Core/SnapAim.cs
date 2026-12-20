using System.Numerics;

namespace PSPen.Core;

// Learn an angular correction, in degrees, without changing stick strength.
// The three terms let horizontal, vertical and diagonal errors differ.
public readonly record struct SnapAim(float Rotation, float Axes, float Diagonals)
{
    const float MaxTurn = 12;

    public float Degrees(Vector2 target)
    {
        if (target == Vector2.Zero) return 0;
        var u = Vector2.Normalize(target);
        return Math.Clamp(Rotation + Axes * (u.X * u.X - u.Y * u.Y) +
            Diagonals * 2 * u.X * u.Y, -MaxTurn, MaxTurn);
    }

    public Vector2 Apply(Vector2 target)
    {
        float degrees = Degrees(target);
        return degrees == 0 ? target :
            Vector2.Transform(target, Matrix3x2.CreateRotation(degrees * (MathF.PI / 180)));
    }

    public SnapAim Learn(Vector2 direction, float errorDegrees)
    {
        // Weight a new observation by cos²(angle between directions).
        // It has full effect along that line and zero on its perpendicular.
        float old = Degrees(direction);
        float step = Math.Clamp(-.55f * errorDegrees, -4f, 4f);
        float delta = (Math.Clamp(old + step, -MaxTurn, MaxTurn) - old) / 2;
        return new(Rotation + delta, Axes + delta * (direction.X * direction.X - direction.Y * direction.Y),
            Diagonals + delta * 2 * direction.X * direction.Y);
    }
}
