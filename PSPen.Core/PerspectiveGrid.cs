using System.Numerics;

namespace PSPen.Core;

// A patch center in screen fractions (0..1) and its displacement in the
// reduced frame. No pixels or object identity leave the frame matcher.
public readonly record struct PatchTravel(Vector2 Position, Vector2 Shift);

public sealed class PerspectiveGrid
{
    const int Side = 5;
    struct Cell { public float Sum, Weight; }
    readonly Cell[,,] cells = new Cell[10, Side, Side];
    public static int Band(int zoom) => (Math.Clamp(zoom, 1, 100) - 1) / 10;

    // Compare patches from the SAME frame interval. Dividing by the speed
    // at mid-height factors out the duration, latency and global pan rate.
    public bool Observe(int zoom, MapMotion motion) => Observe(zoom, motion, out _);

    public bool Observe(int zoom, MapMotion motion, out float gradient)
    {
        gradient = 0;
        if (motion.Patches is not { Length: >= 7 } patches || motion.Shift.LengthSquared() < 16 ||
            motion.Scale != 1) return false;
        var unit = Vector2.Normalize(motion.Shift);
        float speed = motion.Shift.Length();
        int n = 0;
        float sumY = 0, sumYY = 0, sumV = 0, sumYV = 0;
        bool Project(PatchTravel p, out float v)
        {
            v = Vector2.Dot(p.Shift, unit);
            return v >= speed * .65f && v <= speed * 1.35f && v >= p.Shift.Length() * .96f;
        }
        foreach (var p in patches)
        {
            if (!Project(p, out float v)) continue;
            float y = p.Position.Y - .5f;
            sumY += y;
            sumYY += y * y;
            sumV += v;
            sumYV += y * v;
            n++;
        }
        if (n < 7) return false;
        float variance = sumYY / n - MathF.Pow(sumY / n, 2);
        if (variance < .008f || Math.Abs(sumY / n) > .22f) return false;
        float slope = (sumYV / n - sumY * sumV / (n * n)) / variance;
        float center = (sumV - slope * sumY) / n;
        if (!float.IsFinite(center) || center < speed * .75f || center > speed * 1.25f) return false;
        // Relative speed change per screen height. A positive gradient
        // means foreground features move faster. This is not a pitch angle.
        gradient = slope / center;

        // Each frame has at most one vote per cell, even if an object
        // contains many features. Decay old evidence in populated cells.
        int band = Band(zoom);
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            var node = new Vector2(x, y) / (Side - 1);
            float sum = 0, weight = 0;
            foreach (var p in patches)
            {
                if (!Project(p, out float v)) continue;
                var span = Vector2.Abs(p.Position - node);
                float w = Math.Max(0, 1 - span.X / .45f) * Math.Max(0, 1 - span.Y / .32f);
                sum += w * Math.Clamp(v / center - 1, -.25f, .25f);
                weight += w;
            }
            if (weight < .2f) continue;
            ref var cell = ref cells[band, x, y];
            float vote = Math.Min(1, weight);
            cell.Sum = .85f * cell.Sum + vote * sum / weight;
            cell.Weight = .85f * cell.Weight + vote;
        }
        return true;
    }

    float LocalRate(int band, Vector2 position)
    {
        var p = Vector2.Clamp(position, Vector2.Zero, Vector2.One) * (Side - 1);
        int x = Math.Min((int)p.X, Side - 2), y = Math.Min((int)p.Y, Side - 2);
        float rate = 1;
        for (int i = x; i <= x + 1; i++)
        for (int j = y; j <= y + 1; j++)
        {
            var c = cells[band, i, j];
            float w = (1 - Math.Abs(p.X - i)) * (1 - Math.Abs(p.Y - j));
            // Unknown cells are neutral. Ease in as evidence accumulates.
            rate += w * c.Sum / Math.Max(2, c.Weight);
        }
        return rate;
    }

    public float DurationFactor(int zoom, Vector2 position)
    {
        int band = Band(zoom);
        var center = new Vector2(.5f);
        // Integrate inverse speed over the route to the reticle.
        float factor = 0;
        for (int i = 0; i < 4; i++)
            factor += .25f / LocalRate(band, Vector2.Lerp(position, center, (i + .5f) / 4));
        return Math.Clamp(factor, .88f, 1.12f);
    }
}
