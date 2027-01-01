using System.Numerics;

namespace PSPen.Core;

// Coordinates here are physical display pixels. The rest of the pen
// recognizer works in dp. Keep the two units separate.
public sealed class CornerHold
{
    Vector2 start;
    long deadline;
    public bool Active { get; private set; }
    public static int Pixels(float dpi, float density) =>
        (int)Math.Round((dpi > 0 ? dpi : density * 160) * 20 / 25.4);
    public bool Begin(Vector2 p, int width, int height, long now, int duration)
    {
        Cancel();
        if (p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height) return false;
        start = p;
        deadline = now + Math.Clamp(duration, 250, 1500);
        return Active = true;
    }
    public void Move(Vector2 p, int width, int height)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height ||
            Vector2.Distance(start, p) > Math.Min(width, height) * .22f) deadline = 0;
    }
    public bool Reveal(long now)
    {
        if (!Active || deadline == 0 || now < deadline) return false;
        deadline = 0;
        return true;
    }
    public void Cancel() { Active = false; deadline = 0; }
}
