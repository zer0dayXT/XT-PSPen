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
        // Stellaris reverses the contrast on bright objects like Sol.
        // Keep the polarity consistent across the arms and the ring.
        return Matches(patch, 1) || Matches(patch, -1);
    }

    static bool Matches(ReadOnlySpan<byte> patch, int polarity)
    {
        const int center = Crop / 2;
        int arms = 0;
        foreach (int dir in new[] { 1, -1, Crop, -Crop })
        {
            int across = Math.Abs(dir) == 1 ? Crop : 1;
            int strong = 0;
            for (int r = 8; r <= 22; r++)
            {
                int k = center * Crop + center + r * dir;
                int line = Math.Max(polarity * patch[k], Math.Max(polarity * patch[k - across], polarity * patch[k + across]));
                int ground = polarity * (patch[k - 4 * across] + patch[k + 4 * across]) / 2;
                if (line - ground >= 18 && (polarity > 0 ? line >= 40 : ground <= -80)) strong++;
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
            int peak = Math.Max(polarity * patch[Index(16)], Math.Max(polarity * patch[Index(17)], polarity * patch[Index(18)]));
            int ground = polarity * (patch[Index(13)] + patch[Index(21)]) / 2;
            if (peak - ground >= 12 && (polarity > 0 ? peak >= 28 : ground <= -65)) ring++;
        }
        return ring >= 9;
    }
}
