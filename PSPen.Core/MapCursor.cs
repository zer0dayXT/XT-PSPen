namespace PSPen.Core;

public static class MapCursor
{
    // Look for opposite bright strokes at equal radii around the fixed
    // center. Require both axes, with local contrast to reject solid fills.
    // This is a visual heuristic, not game state.
    public static bool Visible(byte[] frame, int width, int height)
    {
        if (width < 128 || height < 80 || frame.Length != width * height) return false;
        int cx = width / 2, cy = height / 2;
        int outer = Math.Min(height / 4, Math.Max(6, width / 38));
        int At(int x, int y) => frame[(cy + y) * width + cx + x];
        int Contrast(int x, int y, int u, int v)
        {
            int bright = Math.Max(At(x, y), At(x - 1, y - 1));
            int background = (At(x + u, y + v) + At(x - u, y - v)) / 2;
            return bright > 95 ? bright - background : 0;
        }
        int pairs = 0;
        for (int r = 2; r <= outer; r++)
        {
            int a = Contrast(r, 0, 0, 3), b = Contrast(-r, 0, 0, 3);
            int c = Contrast(0, r, 3, 0), d = Contrast(0, -r, 3, 0);
            if (Math.Min(Math.Min(a, b), Math.Min(c, d)) > 28) pairs++;
        }
        return pairs >= 2;
    }
}
