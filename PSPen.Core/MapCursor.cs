namespace PSPen.Core;

public static class MapCursor
{
    // Sample a 96 × 96 center crop at the SM-X930 scale. The gray and
    // highlighted reticles have the same four thin arms and 17 px inner ring.
    // Downsampling the whole screen first can erase an entire arm.
    public const int Crop = 96;
    public static bool Reticle(ReadOnlySpan<byte> patch)
    {
        if (patch.Length != Crop * Crop) return false;
        const int center = Crop / 2;
        int arms = 0;
        foreach (int dir in new[] { 1, -1, Crop, -Crop })
        {
            int across = Math.Abs(dir) == 1 ? Crop : 1;
            int strong = 0;
            for (int r = 8; r <= 22; r++)
            {
                int k = center * Crop + center + r * dir;
                int line = Math.Max(patch[k], Math.Max(patch[k - across], patch[k + across]));
                int ground = (patch[k - 4 * across] + patch[k + 4 * across]) / 2;
                if (line >= 40 && line - ground >= 18) strong++;
            }
            if (strong >= 6) arms++;
        }
        if (arms < 3) return false;
        int ring = 0;
        for (int i = 0; i < 24; i++)
        {
            double a = (i + .5) * Math.PI / 12;
            int Index(int r) => (center + (int)Math.Round(Math.Sin(a) * r)) * Crop
                + center + (int)Math.Round(Math.Cos(a) * r);
            int peak = Math.Max(patch[Index(16)], Math.Max(patch[Index(17)], patch[Index(18)]));
            if (peak >= 28 && peak - (patch[Index(13)] + patch[Index(21)]) / 2 >= 12) ring++;
        }
        return ring >= 9;
    }

}
