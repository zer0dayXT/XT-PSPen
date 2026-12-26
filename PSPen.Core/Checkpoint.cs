using System.Numerics;

namespace PSPen.Core;

// Coordinates are offsets from the reticle in 2960-wide display pixels.
// A checkpoint keeps one immutable image from before the pulse. Only the
// small patches around the tap are searched in subsequent images.
public sealed class TargetPatch
{
    const int Width = 960, Height = 600;
    static readonly Vector2 Scale = new(960f / 2960, 600f / 1848);
    static readonly Vector2 Center = new(480, 300);
    static readonly (int X, int Y)[] Offsets = [(0, 0), (-13, -13), (13, -13), (-13, 13), (13, 13)];
    static readonly ParallelOptions Workers = new() { MaxDegreeOfParallelism = 2 };
    readonly byte[] image;
    readonly Vector2 target;
    readonly List<(int X, int Y)> tiles = [];

    public TargetPatch(byte[] image, Vector2 target)
    {
        this.image = image;
        this.target = target;
        if (image.Length != Width * Height) return;
        var point = Center + target * Scale;
        foreach (var (u, v) in Offsets)
        {
            int x = (int)MathF.Round(point.X) + u, y = (int)MathF.Round(point.Y) + v;
            if (x < 43 || x > 758 || y < 72 || y > 510 || y > 448 && x < 310 ||
                Math.Abs(x - 480) < 20 && Math.Abs(y - 300) < 20) continue;
            int lo = 255, hi = 0, edges = 0;
            for (int j = -10; j <= 10; j += 2)
                for (int i = -10; i <= 10; i += 2)
                {
                    int k = (y + j) * Width + x + i;
                    int p = image[k];
                    lo = Math.Min(lo, p);
                    hi = Math.Max(hi, p);
                    if (Math.Abs(p - image[k + 2]) + Math.Abs(p - image[k + Width * 2]) > 25) edges++;
                }
            if (hi - lo >= 45 && edges >= 7) tiles.Add((x, y));
        }
    }

    public bool Usable => tiles.Count >= 2;

    public Vector2? Locate(byte[] after, Vector2 predicted, int range = 39)
    {
        if (!Usable || after.Length != Width * Height) return null;
        Vector2 prior = (predicted - target) * Scale;
        var matches = new Vector2?[tiles.Count];
        Parallel.For(0, tiles.Count, Workers, n =>
        {
            var (x, y) = tiles[n];
            int a = (int)MathF.Round(x + prior.X), b = (int)MathF.Round(y + prior.Y);
            int best = 121 * 22, bx = -1, by = -1;
            int left = Math.Max(10, a - range), right = Math.Min(Width - 11, a + range);
            int top = Math.Max(10, b - range), bottom = Math.Min(Height - 11, b + range);
            int Cost(int u, int v, int bound)
            {
                int sum = 0;
                for (int j = -10; j <= 10; j += 2)
                {
                    int src = (y + j) * Width + x, dst = (v + j) * Width + u;
                    for (int i = -10; i <= 10; i += 2)
                        sum += Math.Abs(image[src + i] - after[dst + i]);
                    if (sum >= bound) return sum;
                }
                return sum;
            }
            for (int j = top; j <= bottom; j++)
                for (int i = left; i <= right; i++)
                {
                    int cost = Cost(i, j, best);
                    if (cost < best) (best, bx, by) = (cost, i, j);
                }
            if (bx <= left || bx >= right || by <= top || by >= bottom) return;
            // Another plausible location can be a repeated label or icon.
            int limit = best + Math.Max(130, best / 4);
            for (int j = top; j <= bottom; j++)
                for (int i = left; i <= right; i++)
                    if ((Math.Abs(i - bx) > 4 || Math.Abs(j - by) > 4) && Cost(i, j, limit) < limit) return;
            matches[n] = new Vector2(bx - x, by - y);
        });
        int count = 0;
        Vector2 result = default;
        foreach (var candidate in matches)
        {
            if (candidate is not { } shift) continue;
            var sum = Vector2.Zero;
            int votes = 0;
            foreach (var m in matches)
                if (m is { } delta && Vector2.DistanceSquared(delta, shift) <= 9)
                { sum += delta; votes++; }
            if (votes > count) { count = votes; result = sum / votes; }
            else if (votes == count && Vector2.Distance(result, sum / votes) > 4) return null;
        }
        return count >= 2 ? target + result / Scale : null;
    }
}

public readonly record struct Landing(Vector2 Residual, bool Local);

// Immutable per-contact state. Camera processing may finish after a replacement
// tap, so the Android service also checks the identity of this leg on delivery.
public sealed class Checkpoint
{
    public const int Limit = 10;
    public required Vector2 Target { get; init; }
    public required Vector2 Expected { get; init; }
    public required TapPulse Pulse { get; init; }
    public required TargetPatch Patch { get; init; }
    public required SystemProjection? View { get; init; }
    public int Number { get; init; }

    public static Checkpoint? Create(Vector2 target, byte[]? image, SystemProjection? view, int number = 1)
    {
        if (image == null || number > Limit || target.Length() <= 9) return null;
        var patch = new TargetPatch(image, target);
        if (view is not { Supported: true }) view = null;
        if (view == null && !patch.Usable) return null;
        // E is a measured intermediate pitch. Without a registered orbit,
        // allow a shorter probe and require direct evidence of target motion.
        var model = view ?? new SystemProjection(default, 69, .64f, 1);
        if (model.Checkpoint(target, view == null, out var expected) is not { } pulse) return null;
        return new() { Target = target, Expected = expected, Pulse = pulse, View = view, Patch = patch, Number = number };
    }

    public Landing? Measure(byte[] image, SystemProjection? end)
    {
        Vector2? projected = null;
        if (View is { } start && end is { Supported: true } finish)
        {
            projected = start.Remaining(Target, finish);
            if (!projected.HasValue) return null;
        }
        var local = Patch.Locate(image, projected ?? Expected, projected.HasValue ? 17 : 50);
        if (projected is { } p)
        {
            // Fixed stars in the backdrop can dominate the local search. Only
            // trust local motion consistent with the system plane.
            if (local is { } q && Vector2.Distance(q, p) <= 15 && Vector2.Distance(q, Target) > 4)
                return new(q, true);
            if (local is { } conflicting && Vector2.Distance(conflicting, Target) > 5 &&
                Vector2.Distance(conflicting, p) > 24) return null;
            return new(p, false);
        }
        return local is { } tracked ? new(tracked, true) : null;
    }

    public bool CanContinue(Vector2 residual)
    {
        if (Number >= Limit || residual.Length() <= 11) return false;
        Vector2 travel = Target - residual;
        float initial = Target.Length();
        if (residual.Length() >= initial - Math.Max(6, initial * .05f) ||
            Vector2.Dot(travel, Target) < .75f * travel.Length() * initial) return false;
        // Permit one small overshoot correction only after substantial progress.
        return Vector2.Dot(Target, residual) >= 0 || residual.Length() < Math.Min(65, initial * .5f);
    }
}
