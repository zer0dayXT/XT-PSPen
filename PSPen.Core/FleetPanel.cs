namespace PSPen.Core;

// Normalized to the 960 × 600 PXPlay frame. The two measured command
// panels have different portraits, headings and colors but share the three
// footer glyphs, tab bar and bottom border. Ignore outliner fleet badges.
public static class FleetPanel
{
    // The left command panel remains stationary over the moving map.
    // Exclude the portrait, labels and borders from feature and orbit fits.
    public static void Mask(Span<byte> gray)
    {
        for (int y = 247; y < 523; y++)
            gray.Slice(y * SpatialTracker.Width, 358).Clear();
    }

    enum Ink { Cross, Back, Square, Text, Border }
    static int Count(ReadOnlySpan<int> image, int stride, int step, bool rgba,
        int x, int y, int w, int h, Ink ink)
    {
        int count = 0;
        for (int j = y; j < y + h; j++)
        for (int i = x; i < x + w; i++)
        {
            int p = image[(j * step + step / 2) * stride + i * step + step / 2];
            int r = (p >> (rgba ? 0 : 16)) & 255, g = (p >> 8) & 255, b = (p >> (rgba ? 16 : 0)) & 255;
            if (ink switch
            {
                Ink.Cross => g - r > 28 && b - r > 28 && g > 86,
                Ink.Back => r - g > 27 && r - b > 12 && r > 105,
                Ink.Square => r - g > 18 && b - g > 16 && r > 100,
                Ink.Text => g > 140 && r > 140 && b > 140,
                _ => g > r + 4 && g >= b - 3 && g < 75
            }) count++;
        }
        return count;
    }

    public static bool Visible(ReadOnlySpan<int> image, int stride = 960, int step = 1, bool rgba = false)
    {
        if (step is not (1 or 2) || stride < 960 * step || image.Length < stride * 520 * step) return false;
        int icons = 0;
        if (Count(image, stride, step, rgba, 44, 500, 18, 17, Ink.Cross) >= 10) icons++;
        if (Count(image, stride, step, rgba, 111, 500, 18, 17, Ink.Back) >= 12) icons++;
        if (Count(image, stride, step, rgba, 172, 500, 18, 17, Ink.Square) >= 10) icons++;
        return icons >= 2 &&
            Count(image, stride, step, rgba, 53, 260, 70, 14, Ink.Text) >= 26 &&
            Count(image, stride, step, rgba, 161, 260, 58, 14, Ink.Text) >= 20 &&
            Count(image, stride, step, rgba, 140, 488, 195, 7, Ink.Border) >= 660;
    }
}
