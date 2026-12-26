using System.Numerics;

namespace PSPen.Core;

// Display pixels relative to the reticle, normalized to the measured 2960 px width.
// Pitch is the projected axis ratio. Radius is a relative scale for the same star.
public enum CameraProfile { Arrakis, Sol }
public readonly record struct SystemProjection(Vector2 Star, float Radius, float Pitch, float Confidence,
    CameraProfile Camera = CameraProfile.Arrakis)
{
    public static float Gradient(float pitch) => .00031f + (.76f - pitch) * .00135f;
    public Vector2 Plane(Vector2 q) => new Vector2(q.X, q.Y / Pitch) / (1 + Gradient(Pitch) * q.Y);
    public Vector2 Screen(Vector2 plane)
    {
        float y = plane.Y * Pitch;
        return new Vector2(plane.X, y) / (1 - Gradient(Pitch) * y);
    }

    public bool Supported => Camera == CameraProfile.Sol
        ? Pitch == .76f && Confidence >= 1
        : Pitch is >= .34f and <= .8f && Confidence >= .8f && Radius is >= 53 and <= 134;

    // A stationary reference and a target on the system plane share a translation.
    public Vector2? Remaining(Vector2 tap, SystemProjection after)
    {
        if (Camera == CameraProfile.Sol || !after.Supported || Camera != after.Camera || Math.Abs(Pitch - after.Pitch) > .035f ||
            Math.Abs(Radius - after.Radius) > Math.Max(3.5f, Radius * .045f)) return null;
        return Screen(Plane(tap) + Plane(after.Star) - Plane(Star));
    }

    public TapPulse? Plan(Vector2 target)
    {
        if (!Supported || target.Length() <= 9) return null;
        var v = Plane(target);
        float distance = v.Length();
        if (!float.IsFinite(distance) || distance < 9 || distance > 6000) return null;
        // After removing perspective, a 20 degree input produced about 7
        // degrees of travel, 30 produced 18 and 45 remained diagonal.
        var m = Vector2.Abs(v);
        float angle = MathF.Atan2(Math.Min(m.X, m.Y), Math.Max(m.X, m.Y)) * (180 / MathF.PI);
        float stickAngle = Interpolate(angle, [0, 7, 18, 28, 37, 45], [0, 20, 30, 36, 41, 45]);
        var (small, large) = MathF.SinCos(stickAngle * (MathF.PI / 180));
        Vector2 command = m.X > m.Y ? new(large, small) : new(small, large);
        command = new(MathF.CopySign(command.X, v.X), MathF.CopySign(command.Y, v.Y));
        // A faster response was measured throughout stick angles 110 to 160.
        bool fast = v.X < 0 && v.Y > 0 && stickAngle >= 19;
        int ms = CameraRamp.Duration(this, distance, command, fast);
        return ms <= 6500 ? new(command * .4f, ms) : null;
    }

    internal static float Interpolate(float value, ReadOnlySpan<float> from, ReadOnlySpan<float> to)
    {
        int i = 1;
        while (i + 1 < from.Length && value > from[i]) i++;
        return to[i - 1] + (value - from[i - 1]) * (to[i] - to[i - 1]) / (from[i] - from[i - 1]);
    }

    const int W = 960, H = 600;
    // At the measured Sol zoom the four fleet emblems obscure the disc.
    // Require their measured spacing, a warm glow and a dark surrounding
    // field. This is a local profile, not a generic zoom classification.
    static SystemProjection? DetectSol(int[] pixels)
    {
        int dark = 0;
        var blue = new byte[pixels.Length];
        for (int y = 60; y < 510; y++)
            for (int x = 95; x < 755; x++)
            {
                int i = y * W + x;
                int c = pixels[i], r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
                if (r + g + b < 60) dark++;
                if (b > 65 && b - r > 35 && b - g > 15) blue[i] = 1;
            }
        if (dark < 660 * 450 * .65f) return null;
        Vector2? center = null;
        int best = 0;
        for (int y = 66; y < 432; y++)
            for (int x = 101; x < 711; x++)
            {
                int i = y * W + x;
                if (blue[i] == 0 || blue[i + 72 * W] == 0) continue;
                int score = 0;
                for (int k = 0; k < 4; k++)
                {
                    int count = 0;
                    for (int j = -6; j <= 6; j++)
                        for (int u = -6; u <= 6; u++)
                            count += blue[i + (k * 24 + j) * W + u];
                    if (count < 21) { score = 0; break; }
                    score += count;
                }
                if (score <= best) continue;
                int warm = 0;
                for (int j = 18; j < 66; j++)
                    for (int u = 12; u < 49; u++)
                    {
                        int c = pixels[i + j * W + u];
                        if (((c >> 16) & 255) - (c & 255) > 70 && ((c >> 8) & 255) > 55) warm++;
                    }
                if (warm < 55) continue;
                best = score;
                center = new Vector2(x + 23 - 480, y + 36 - 300) * new Vector2(2960f / W, 1848f / H);
            }
        return center is { } pos ? new(pos, 0, .76f, 1, CameraProfile.Sol) : null;
    }
    static readonly Vector2[] Directions = Enumerable.Range(0, 180)
        .Select(i => new Vector2(MathF.Cos(MathF.Tau * i / 180), MathF.Sin(MathF.Tau * i / 180))).ToArray();

    // Find a resolved warm stellar disc, then test whether the faint lines
    // around it become concentric circles under a single inverse projection.
    public static byte[] Gray(int[] pixels)
    {
        var gray = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int c = pixels[i];
            gray[i] = (byte)((77 * ((c >> 16) & 255) + 150 * ((c >> 8) & 255) + 29 * (c & 255)) >> 8);
        }
        return gray;
    }

    public static SystemProjection? Detect(int[] pixels, byte[]? frame = null)
    {
        if (pixels.Length != W * H) return null;
        var gray = frame ?? Gray(pixels);
        if (gray.Length != pixels.Length) return null;
        var mask = new bool[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int c = pixels[i], r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
            mask[i] = r > 214 && g > 130 && r - b > 104 && r - g > 10;
        }
        int count = 0, x0 = 0, x1 = 0, y0 = 0, y1 = 0;
        var stack = new Stack<int>();
        for (int y = 110; y < 460; y++)
            for (int x = 190; x < 730; x++)
            {
                int idx = y * W + x;
                if (!mask[idx]) continue;
                stack.Push(idx);
                int n = 0, l = x, r = x, t = y, b = y;
                while (stack.TryPop(out int j))
                {
                    if (!mask[j]) continue;
                    mask[j] = false;
                    int u = j % W, v = j / W;
                    if (u <= 1 || u >= W - 2 || v <= 1 || v >= H - 2) continue;
                    n++;
                    l = Math.Min(l, u); r = Math.Max(r, u); t = Math.Min(t, v); b = Math.Max(b, v);
                    stack.Push(j + 1); stack.Push(j - 1); stack.Push(j + W); stack.Push(j - W);
                }
                if (n > count) (count, x0, x1, y0, y1) = (n, l, r, t, b);
            }
        if (count < 260 || x1 - x0 < 22) return DetectSol(pixels);
        if (x1 - x0 > 110 || y1 - y0 < (x1 - x0) * .55f || y1 - y0 > (x1 - x0) * 1.3f) return null;
        // Refine from the bright outer rim. Ignore occluded rays.
        Vector2 center = new((x0 + x1 + 1) / 2f, (y0 + y1 + 1) / 2f);
        float radius = (x1 - x0) * .445f;
        for (int iter = 0; iter < 5; iter++)
        {
            float xx = 0, yy = 0, xy = 0, xe = 0, ye = 0, sum = 0;
            int n = 0;
            foreach (var dir in Directions)
            {
                int best = 18; float dr = 0;
                for (float d = radius - 6; d <= radius + 6; d += .5f)
                {
                    Vector2 a = center + dir * (d - 1.5f), b = center + dir * (d + 1.5f);
                    if (a.X < 1 || b.X < 1 || a.Y < 1 || b.Y < 1 || a.X >= W || b.X >= W || a.Y >= H || b.Y >= H) return null;
                    int i = (int)a.X + (int)a.Y * W, j = (int)b.X + (int)b.Y * W;
                    if (!maskColor(pixels[i])) continue;
                    int drop = ((pixels[i] >> 8) & 255) - ((pixels[j] >> 8) & 255);
                    if (drop > best) { best = drop; dr = d - radius; }
                }
                if (best <= 18 || Math.Abs(dr) > 6 - iter * .65f) continue;
                float u = dir.X, v = dir.Y;
                xx += u * u; yy += v * v; xy += u * v; xe += u * dr; ye += v * dr; sum += dr; n++;
            }
            float det = xx * yy - xy * xy;
            if (n < 60 || det < n * n * .08f) return null;
            center += new Vector2(yy * xe - xy * ye, xx * ye - xy * xe) / det;
            radius += sum / n;
        }
        var star = (center - new Vector2(480, 300)) * new Vector2(2960f / 960, 1848f / 600);
        var edge = new float[gray.Length];
        for (int j = 78; j < 450; j++)
            for (int i = 140; i < 740; i++)
            {
                int z = j * W + i;
                if (gray[z] >= 130) continue;
                float diff = gray[z] - (gray[z - 3] + gray[z + 3] + gray[z - 3 * W] + gray[z + 3 * W] +
                    gray[z - 2 * W - 2] + gray[z + 2 * W - 2] + gray[z - 2 * W + 2] + gray[z + 2 * W + 2]) / 8f;
                if (diff is > 0 and < 12) edge[z] = Math.Min(6, diff);
            }
        float top = 0, pitch = 0, second = 0;
        const int firstPitch = 33;
        Span<float> scores = stackalloc float[51];
        Span<float> radial = stackalloc float[330];
        for (int index = 0; index < scores.Length; index++)
        {
            float p = (firstPitch + index) * .01f, k = Gradient(p);
            Vector2 origin = star / (1 + k * star.Y);
            for (int j = 0; j < radial.Length; j++)
            {
                float total = 0; int n = 0;
                foreach (var dir in Directions)
                {
                    float d = 145 + 3 * j, u = origin.X + d * dir.X, v = origin.Y + d * p * dir.Y;
                    float a = 1 / (1 - k * v);
                    int x = (int)(480 + u * a * (960f / 2960)), y = (int)(300 + v * a * (600f / 1848));
                    if (x <= 140 || x >= 740 || y <= 78 || y >= 450) continue;
                    total += edge[y * W + x]; n++;
                }
                radial[j] = total / Math.Max(60, n);
            }
            float peak = 0;
            for (int j = 4; j < radial.Length - 4; j++)
                peak = Math.Max(peak, radial[j] - (radial[j - 4] + radial[j + 4]) / 2);
            scores[index] = peak;
            if (peak > top) { top = peak; pitch = p; }
        }
        for (int i = 0; i < scores.Length; i++)
            if (Math.Abs((firstPitch + i) * .01f - pitch) > .05f) second = Math.Max(second, scores[i]);
        if (top < .65f || top < second * 1.25f) return null;
        return new(star, radius * (2960f / 960) / (1 + Gradient(pitch) * star.Y), pitch, top);
        static bool maskColor(int c) => ((c >> 16) & 255) - (c & 255) > 75;
    }
}
