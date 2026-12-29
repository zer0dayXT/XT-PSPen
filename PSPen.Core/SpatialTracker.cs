using System.Numerics;

namespace PSPen.Core;

// Coordinates are display pixels relative to the crosshair. The inverse of
// the camera projection, followed by planar translation/scale and reprojection,
// is a constrained homography. This avoids an unconstrained eight-parameter
// fit sending an empty target to infinity when the features lie on one arc.
public readonly record struct PlaneWarp(float K, Vector2 Delta, float Scale = 1)
{
    public Vector2 Flatten(Vector2 p) => p / (1 + K * p.Y);
    public Vector2 Apply(Vector2 p)
    {
        var q = Flatten(p) * Scale + Delta;
        return q / (1 - K * q.Y);
    }
}

public readonly record struct FlowPair(Vector2 From, Vector2 To);
public sealed record SpatialSample(Vector2 Target, Vector2[] Features, float Confidence,
    float Scatter, float Scale, int Keys)
{
    public bool Reliable => Confidence >= .48f && float.IsFinite(Target.LengthSquared());
    public float PlaneTravel { get; init; }
    public float Gradient { get; init; }
    public bool Orbit { get; init; }
    public float MeasuredPitch { get; init; }
    public bool Parallax { get; init; }
    public bool BackgroundOnly { get; init; }
    public bool WaitingForMap { get; init; }
    public bool ArcConfirmed { get; init; }
    public bool Reacquired { get; init; }
    public bool PoseUncertain { get; init; }
    public float RelativeScale { get; init; }
    public bool ZoomCarry { get; init; }
    public int FineMatches { get; init; }
    internal Vector2 DetailOffset { get; init; }
}

public sealed class SpatialTracker
{
    public const int Width = 960, Height = 600;
    static readonly Vector2 Unit = new(2960f / Width, 1848f / Height);
    static readonly Vector2 Mid = new(480, 300);
    float k;
    readonly Key origin;
    OrbitFlow? orbit;
    bool usingOrbit, waitingForMap;
    int lastArc = -100;
    // Include high taps whose first frames still have the fallback pitch.
    bool Foreshortened => k >= .00060f || highTarget && k >= .00025f;
    readonly bool highTarget;
    readonly bool structured;
    public float? OrbitPitch { get; }
    public float? ArcPitch { get; }
    public float? SeedPitch { get; }
    public bool SeedConflict { get; }
    float pendingGradient;
    int pendingAge = -100;
    readonly float? rememberedPitch;
    bool parallax;
    Key key;
    Key? previousKey, recoveryKey;
    byte[]? recoveryPixels;
    Vector2? recoveryTarget;
    int keys = 1, age;
    Vector2 estimate, velocity;
    float scale = 1, verticalDrift;
    public int Count => key.Points.Length;
    public float Gradient => k;
    public Vector2 Original { get; }
    public SpatialTracker(byte[] frame, Vector2 tap, float pitch, float? recentPitch = null, byte[]? fine = null)
    {
        if (frame.Length != Width * Height) throw new ArgumentException("Unexpected tracking frame");
        highTarget = tap.Y < -300;
        structured = LiveGeometry.HasStructure(frame);
        OrbitPitch = structured ? LiveGeometry.OrbitPitch(frame) : null;
        // The default camera ratio is a placeholder, not a measured pose.
        // If idle sampling has not locked yet, try the actual pen-down frame.
        rememberedPitch = recentPitch is >= .32f and <= 1f && (structured || recentPitch <= .56f)
            ? recentPitch : null;
        if (structured && OrbitPitch == null && rememberedPitch == null && pitch == .76f)
            ArcPitch = OrbitPerspective.Estimate(frame);
        SeedConflict = rememberedPitch is { } prior && OrbitPitch is { } ring && Math.Abs(prior - ring) > .14f;
        SeedPitch = SeedConflict ? rememberedPitch : OrbitPitch ?? rememberedPitch ?? ArcPitch;
        k = LiveGeometry.Gradient(SeedPitch ?? pitch);
        estimate = Original = tap;
        ValidateFine(fine);
        origin = key = new(frame, tap, fine);
    }

    static void ValidateFine(byte[]? fine)
    {
        if (fine != null && fine.Length != DetailFrame.Width * DetailFrame.Height)
            throw new ArgumentException("Expected 1920 × 1200 detail plane");
    }

    // Exclude the toolbar, both HUD columns, bottom controls, stick regions,
    // the reticle and fixed overlays. A sparse mask is enough for each patch.
    internal static bool Field(int x, int y) => x is >= 75 and < 750 && y is >= 82 and < 490 &&
        !(x < 315 && y > 439) && !(x > 615 && y > 437) &&
        (Math.Abs(x - 480) > 24 || Math.Abs(y - 300) > 24);

    // Zero marks masked pixels only. Preserve weak orbital detail on black.
    public static void Gray(ReadOnlySpan<byte> rgba, int stride, Span<byte> gray)
    {
        for (int y = 0; y < Height; y++)
        {
            var row = rgba.Slice(y * stride, Width * 4);
            for (int x = 0; x < Width; x++)
            {
                int i = x * 4, r = row[i], g = row[i + 1], b = row[i + 2];
                // Fleet panels, green UI, cyan vector overlay and blue badges.
                bool ui = (g > r + 19 && g > 38 && b > r + 9) ||
                    (g > 104 && g > r + 32) || (b > r + 45 && b > g + 24 && b < 119);
                gray[y * Width + x] = ui ? (byte)0 : (byte)Math.Max(1, (77 * r + 150 * g + 29 * b) >> 8);
            }
        }
    }

    static bool Clean(byte[] frame, int center)
    {
        int text = 0;
        for (int j = -8; j <= 8; j += 2)
            for (int i = -8; i <= 8; i += 2)
            {
                int c = frame[center + j * Width + i];
                if (c == 0) return false;
                if (c > 155) text++;
            }
        return text < 4 || text > 38;
    }

    sealed class Key
    {
        public readonly byte[] Pixels;
        public Vector2 Target;
        public readonly Vector2[] Points;
        public readonly FineFlow? Fine;
        public Key(byte[] frame, Vector2 target, byte[]? fine)
        {
            Pixels = (byte[])frame.Clone();
            Target = target;
            var points = new List<Vector2>();
            // Shi-Tomasi corners, one per tile so one planet cannot dominate.
            for (int top = 84; top < 485; top += 36)
                for (int left = 78; left < 740; left += 40)
                {
                    float best = 140;
                    Vector2 point = default;
                    for (int y = top; y < top + 36; y += 3)
                        for (int x = left; x < left + 40; x += 3)
                        {
                            if (!Field(x, y)) continue;
                            int z = y * Width + x;
                            int xx = 0, yy = 0, xy = 0;
                            for (int j = -3; j <= 3; j += 2)
                                for (int i = -3; i <= 3; i += 2)
                                {
                                    int n = z + j * Width + i;
                                    int u = frame[n + 1] - frame[n - 1], v = frame[n + Width] - frame[n - Width];
                                    xx += u * u; yy += v * v; xy += u * v;
                                }
                            float diff = xx - yy;
                            float score = xx + yy - MathF.Sqrt(diff * diff + 4f * xy * xy);
                            if (score <= best || !Clean(frame, z)) continue;
                            best = score;
                            point = new(x, y);
                        }
                    if (best > 140) points.Add(point);
                }
            Points = points.ToArray();
            if (fine != null) Fine = new FineFlow(fine, Points);
        }
    }

    static int Cost(byte[] a, byte[] b, int src, int dst, int bound)
    {
        int cost = 0;
        for (int j = -6; j <= 6; j += 2)
        {
            for (int i = -6; i <= 6; i += 2)
            {
                int offset = j * Width + i;
                cost += Math.Abs(a[src + offset] - b[dst + offset]);
            }
            if (cost >= bound) return cost;
        }
        return cost;
    }

    // Integer block matching initialized by the motion forecast, then a
    // Lucas-Kanade least-squares update for fractional translation.
    static Vector2? Track(byte[] a, byte[] b, Vector2 start, Vector2 expected, int radius)
    {
        int x = (int)MathF.Round(expected.X), y = (int)MathF.Round(expected.Y);
        if (!Field(x, y)) return null;
        int src = (int)start.Y * Width + (int)start.X;
        // Start at the forecast. This usually gives a much tighter early
        // exit bound than starting in the top left of the search window.
        // Include equal costs so the Geometry 2 scan order still breaks ties.
        int best = Math.Min(49 * 14, Cost(a, b, src, y * Width + x, 49 * 14) + 1);
        int bx = -1, by = -1;
        for (int j = y - radius; j <= y + radius; j++)
            for (int i = x - radius; i <= x + radius; i++)
            {
                int cost = Cost(a, b, src, j * Width + i, best);
                if (cost < best) { best = cost; bx = i; by = j; }
            }
        if (!Field(bx, by) || Math.Abs(bx - x) == radius || Math.Abs(by - y) == radius) return null;
        int dst = by * Width + bx;
        if (!Clean(b, dst)) return null;
        float xx = 0, xy = 0, yy = 0, xt = 0, yt = 0, err = 0;
        for (int j = -5; j <= 5; j++)
            for (int i = -5; i <= 5; i++)
            {
                int n = j * Width + i, z = dst + n;
                float u = (b[z + 1] - b[z - 1]) * .5f, v = (b[z + Width] - b[z - Width]) * .5f;
                float t = a[src + n] - b[z];
                xx += u * u; xy += u * v; yy += v * v; xt += u * t; yt += v * t; err += t * t;
            }
        float det = xx * yy - xy * xy;
        if (det < 60 * (xx + yy) + 1 || err > (xx + yy) * 2 + 1800) return null;
        var shift = new Vector2(xt * yy - yt * xy, yt * xx - xt * xy) / det;
        if (shift.LengthSquared() > 1.6f) return null;
        return new Vector2(bx, by) + shift;
    }

    public static SpatialSample Fit(ReadOnlySpan<FlowPair> pairs, Vector2 target, float gradient,
        Vector2 expected, int keys = 1)
    {
        var plane = new PlaneWarp(gradient, default);
        var prior = plane.Flatten(expected) - plane.Flatten(target);
        Span<Vector2> shifts = stackalloc Vector2[pairs.Length];
        for (int i = 0; i < pairs.Length; i++)
            shifts[i] = plane.Flatten(pairs[i].To) - plane.Flatten(pairs[i].From);
        // Consensus in the inverse-projected plane. An isolated moving ship
        // cannot win. Suppress fixed HUD/background matches once panning.
        float best = 0;
        Vector2 mode = default;
        for (int i = 0; i < shifts.Length; i++)
        {
            bool fixedPoint = shifts[i].LengthSquared() < 9;
            int votes = 0;
            foreach (var other in shifts)
                if (fixedPoint == (other.LengthSquared() < 9) && Vector2.DistanceSquared(shifts[i], other) < 36) votes++;
            float score = votes / (1 + Vector2.Distance(prior, shifts[i]) * .035f);
            // A hundred stars can agree on zero during a real map pan.
            // Keep static evidence for settling but cap its total vote.
            if (fixedPoint) score = Math.Min(score*.09f,prior.LengthSquared()>36 ? .25f : 1.8f);
            else if (votes < 5) continue;
            if (score > best) { best = score; mode = shifts[i]; }
        }
        var support = new List<Vector2>();
        Vector2 center = default, delta = default;
        for (int i = 0; i < shifts.Length; i++)
        {
            if (Vector2.DistanceSquared(mode, shifts[i]) > 49 || mode.LengthSquared() >= 9 && shifts[i].LengthSquared() < 9) continue;
            center += plane.Flatten(pairs[i].From);
            delta += shifts[i];
            support.Add(pairs[i].To);
        }
        int count = support.Count;
        if (count < 4) return new(target, [], 0, 99, 1, keys);
        center /= count; delta /= count;
        float spread = 0, variance = 0, covariance = 0;
        for (int i = 0; i < shifts.Length; i++)
        {
            if (Vector2.DistanceSquared(mode, shifts[i]) > 49 || mode.LengthSquared() >= 9 && shifts[i].LengthSquared() < 9) continue;
            var a = plane.Flatten(pairs[i].From) - center;
            var b = shifts[i] - delta;
            spread += a.LengthSquared();
            variance += b.LengthSquared();
            covariance += Vector2.Dot(a, b);
        }
        float rms = MathF.Sqrt(variance / count), coverage = MathF.Sqrt(spread / count);
        float confidence = Math.Clamp(count / 9f, 0, 1) * Math.Clamp(coverage / 180, 0, 1) *
            Math.Clamp(1.2f - rms * .1f, 0, 1);
        int comparable = 0;
        foreach (var shift in shifts)
            if (mode.LengthSquared() < 9 || shift.LengthSquared() >= 9) comparable++;
        if (count < comparable * .22f || Vector2.Distance(delta, prior) > 55 ||
            mode.LengthSquared() < 9 && prior.LengthSquared() > 100) confidence = 0;
        float zoom = count >= 9 && coverage > 250 && Math.Abs(covariance) > .0025f * spread
            ? Math.Clamp(covariance / spread, -.02f, .02f) : 0;
        var warp = new PlaneWarp(gradient, delta - zoom * center, 1 + zoom);
        var point = warp.Apply(target);
        if (Vector2.Distance(point, expected) > 75) confidence = 0;
        return new SpatialSample(point, support.ToArray(), confidence, rms, warp.Scale, keys)
        { PlaneTravel = warp.Delta.Length(), Gradient = gradient };
    }

    // At 600 px above center, rounding k to .0001 can lose a full
    // orbit-line spacing. Refine the coarse consensus with the derivative
    // of Flatten(p) with respect to k, which is -flat * flat.Y. A common
    // translation is unknown, so center both the gradient and the shift.
    public static float RefineGradient(ReadOnlySpan<FlowPair> pairs, float gradient, Vector2 translation)
    {
        var plane = new PlaneWarp(gradient, default);
        Vector2 sumSlope = default, sumDelta = default;
        float weight = 0, variance = 0, covariance = 0;
        foreach (var pair in pairs)
        {
            var a = plane.Flatten(pair.From);
            var b = plane.Flatten(pair.To);
            var delta = b - a - translation;
            if (delta.LengthSquared() > 49) continue;
            var slope = a * a.Y - b * b.Y;
            // Far-away matches carry larger inverse-projection errors.
            float w = Math.Clamp(1 + gradient * pair.From.Y, .35f, 1.4f);
            w = w * w / Math.Max(1, delta.Length() * .4f);
            sumSlope += w * slope;
            sumDelta += w * delta;
            weight += w;
            variance += w * slope.LengthSquared();
            covariance += w * Vector2.Dot(slope, delta);
        }
        if (weight < 8) return gradient;
        variance -= sumSlope.LengthSquared() / weight;
        if (variance < weight * 12000 * 12000) return gradient;
        covariance -= Vector2.Dot(sumSlope, sumDelta) / weight;
        float correction = Math.Clamp(-covariance / variance, -.000045f, .000045f);
        return Math.Clamp(gradient + .6f * correction, .00005f, .0011f);
    }

    SpatialSample Match(Key basis, byte[] frame, Vector2 forecast, int radius, byte[]? fine = null)
    {
        Span<FlowPair> pairs = stackalloc FlowPair[basis.Points.Length];
        Span<int> indices = stackalloc int[basis.Points.Length];
        bool wideMatch = false;
        int n = 0;
        var flat = new PlaneWarp(k, default);
        float magnification = basis == key ? scale : 1;
        var warp = new PlaneWarp(k, flat.Flatten(forecast) - magnification * flat.Flatten(basis.Target), magnification);
        for (int id = 0; id < basis.Points.Length; id++)
        {
            var point = basis.Points[id];
            var from = (point - Mid) * Unit;
            var predicted = warp.Apply(from) / Unit + Mid;
            // After a lost frame the foreground may have coasted several
            // times farther than the upper field. Widen only recovery
            // searches and keep the original subpixel fit and vote gates.
            int reach = radius;
            if (waitingForMap && radius == 6)
            {
                float d = 1 + k * from.Y;
                reach = Math.Clamp((int)MathF.Ceiling(9 * d * d), 7, 23);
            }
            if (Track(basis.Pixels, frame, point, predicted, reach) is not { } to) continue;
            indices[n] = id;
            pairs[n++] = new(from, (to - Mid) * Unit);
        }
        // Fit the horizon from parallax across the field once the baseline
        // is long enough. A hidden star or a stale orbit fit need not lock
        // the whole journey to the starting pitch.
        var result = Fit(pairs[..n], basis.Target, k, forecast, keys);
        if (basis==key && radius==6 && result.PlaneTravel<3 && age>1)
        {
            // On a fast first frame the map can leave the normal search
            // window while the static sky still matches perfectly. Expand
            // only patches that changed, without using the stick as evidence.
            Span<Vector2> changed = stackalloc Vector2[basis.Points.Length];
            int count=0;
            foreach (var point in basis.Points)
            {
                int z=(int)point.Y*Width+(int)point.X;
                if (Cost(basis.Pixels,frame,z,z,110)>=110) changed[count++]=point;
            }
            if (count>=7)
            {
                Span<FlowPair> wide = stackalloc FlowPair[count];
                int m=0;
                foreach (var point in changed[..count])
                {
                    if (Track(basis.Pixels,frame,point,point,23) is not { } to) continue;
                    if (Vector2.DistanceSquared(point,to)<1) continue;
                    wide[m++] = new((point-Mid)*Unit,(to-Mid)*Unit);
                }
                var motion=Fit(wide[..m],basis.Target,k,forecast,keys);
                if (motion.Reliable && motion.Features.Length>=7 && motion.PlaneTravel>=4)
                {
                    wide[..m].CopyTo(pairs);
                    wideMatch = true;
                    n=m;
                    result=motion;
                }
                else if (count>=Math.Max(12,basis.Points.Length/4) && result.Features.Length<.80f*basis.Points.Length)
                {
                    // The image changed substantially while only the sky
                    // re-registered. Do not treat this as proof of arrival.
                    result=result with { Confidence=0, BackgroundOnly=true };
                }
            }
        }
        // A far point may move just 10 px while nearby features move 60.
        // Trigger the pitch solve from feature motion, not tap displacement.
        int moving = 0;
        for (int i = 0; i < n; i++)
            if (Vector2.DistanceSquared(pairs[i].From, pairs[i].To) > 100) moving++;
        if (moving >= 12 && (age % 3 == 0 || !result.Reliable))
        {
            var originalFit = result;
            static float Score(SpatialSample s) => s.Reliable ? s.Features.Length / (1 + s.Scatter * .13f) : 0;
            float best = Score(result) * 1.08f, gradient = k;
            for (int i = 1; i <= 11; i++)
            {
                float candidate = i * .0001f;
                var test = Fit(pairs[..n], basis.Target, candidate, forecast, keys);
                // A few points on one banner can imitate a large change of
                // tilt. Require broader support before replacing the pose.
                if (Score(test) <= best || test.Features.Length < 12 ||
                    result.Reliable && Math.Abs(candidate-k)>.00025f && test.Features.Length<18) continue;
                best = Score(test);
                gradient = candidate;
                result = test;
            }
            if (basis == key && result.Reliable && result.Features.Length >= 16 &&
                result.PlaneTravel >= 38 && result.Scale == 1)
            {
                var plane = new PlaneWarp(gradient, default);
                var translation = plane.Flatten(result.Target) - plane.Flatten(basis.Target);
                float refined = RefineGradient(pairs[..n], gradient, translation);
                if (Math.Abs(refined - gradient) > .0000005f)
                {
                    var fit = Fit(pairs[..n], basis.Target, refined, forecast, keys);
                    if (fit.Reliable && Score(fit) >= .96f * Score(result))
                    {
                        gradient = refined;
                        result = fit;
                    }
                }
            }
            if (basis == key && Usable(result))
            {
                // A tracker seeded from a measured view should not flip to
                // an incompatible projection on one frame. A default seed
                // stays free to acquire the first independent parallax fit.
                if (SeedPitch.HasValue && Math.Abs(gradient - k) > .00025f)
                {
                    if (age - pendingAge is < 1 or > 6 || Math.Abs(gradient - pendingGradient) > .0001f)
                    {
                        pendingAge = age;
                        pendingGradient = gradient;
                        return originalFit with { PoseUncertain = true };
                    }
                    pendingAge = -100;
                }
                if (result.PlaneTravel > 25 && result.Features.Length >= 14 &&
                    Math.Abs(gradient - k) > .000002f)
                {
                    parallax = true;
                    result = result with { Parallax = true };
                }
                k = gradient;
            }
        }
        return !wideMatch && fine != null && basis.Fine != null
            ? basis.Fine.Refine(fine, pairs[..n], indices[..n], basis.Target, result) : result;
    }

    static bool Usable(SpatialSample sample) => sample.Reliable && sample.Features.Length >= 7;

    // A previous reference can survive a HUD occlusion or a poor refresh.
    // Demand moving, distributed evidence at the predicted position. A
    // perfect registration of stationary background stars is insufficient.
    SpatialSample? Relocalize(byte[] frame, Vector2 forecast)
    {
        SpatialSample? Try(Key basis)
        {
            var s = Match(basis, frame, forecast, 9);
            return s is { Reliable: true, Features.Length: >= 10, Confidence: >= .72f,
                PlaneTravel: >= 5, BackgroundOnly: false } && Vector2.Distance(s.Target, forecast) <= 32
                ? s with { Reacquired = true } : null;
        }
        if (recoveryTarget is { } anchor)
        {
            recoveryKey ??= new Key(recoveryPixels!, anchor, null);
            if (Try(recoveryKey) is { } closest) return closest;
        }
        if (previousKey != null && Try(previousKey) is { } recent) return recent;
        return key != origin ? Try(origin) : null;
    }

    public SpatialSample Observe(byte[] frame, byte[]? fine = null, Vector2? predicted = null)
    {
        ValidateFine(fine);
        if (frame.Length != Width * Height) throw new ArgumentException("Unexpected tracking frame");
        if (!structured) return new SpatialSample(estimate,[],0,99,1,keys) { BackgroundOnly=true };
        var sample=ObserveMap(frame, fine, predicted);
        // Apply fine localization to the servo and overlay, keeping the
        // coarse search forecast independent of subpixel feedback. Otherwise
        // a fraction of a pixel can change integer matches on the next key.
        return sample with
        {
            Target = sample.Target + sample.DetailOffset,
            MeasuredPitch = parallax ? LiveGeometry.Pitch(k) : SeedPitch ?? 0,
            PoseUncertain = sample.PoseUncertain || age - pendingAge <= 6 || SeedConflict && !parallax
        };
    }

    SpatialSample ObserveMap(byte[] frame, byte[]? fine, Vector2? predicted)
    {
        age++;
        var forecast = estimate + velocity;
        if (usingOrbit && orbit != null)
        {
            // A static sky match is not a valid replacement for a lost orbit.
            var nextArc = orbit.Measure(frame, keys);
            if (nextArc == null && predicted.HasValue &&
                orbit.Measure(frame, keys, predicted) is { } recovered)
                nextArc = recovered with { Reacquired = true };
            if (nextArc == null) return new SpatialSample(estimate, [], 0, 99, 1, keys) { Orbit = true };
            estimate = nextArc.Target;
            k = nextArc.Gradient;
            return nextArc;
        }
        var result = Match(key, frame, forecast, 6, fine);
        if (!Usable(result) && !result.BackgroundOnly)
            result = Match(key, frame, estimate, 10, fine);
        if (!Usable(result) && Relocalize(frame, forecast) is { } restored)
            result = restored;
        if (!Usable(result) && predicted is { } point && Vector2.Distance(point, forecast) > 6 &&
            1 + k * point.Y >= .15f)
        {
            // Only the search center comes from the model. The observed
            // translation must still have independent, moving support.
            var retry = Match(key, frame, point, 10, fine);
            if (retry is { Reliable: true, Features.Length: >= 10, Confidence: >= .75f,
                PlaneTravel: >= 7, BackgroundOnly: false } && Vector2.Distance(retry.Target, point) <= 24)
                result = retry with { Reacquired = true };
        }
        bool initial = key == origin && age >= 3 && result.PlaneTravel < 5 &&
            Vector2.Distance(estimate, Original) < 5;
        bool weak = !Usable(result);
        if (Foreshortened && !weak && result.PlaneTravel >= 7 && result.Confidence >= .72f)
        {
            orbit ??= new OrbitFlow(key.Pixels, key.Target, k);
            if (orbit.Confirm(frame, result.Target, k))
            {
                lastArc = age;
                result = result with { ArcConfirmed = true };
            }
        }
        if (initial || Foreshortened && (weak || waitingForMap || result.PlaneTravel < 3))
        {
            // Never hand off to a stale parallel track. A fresh key can
            // acquire motion directly, just as the first frame can.
            bool nearKey = Vector2.Distance(estimate, key.Target) < 5;
            if (initial || age - lastArc <= 5 || nearKey && age >= 3)
            {
                orbit ??= new OrbitFlow(key.Pixels, key.Target, k);
                if (orbit.Measure(frame, keys) is { } arc &&
                    (initial || Vector2.Distance(arc.Target, forecast) < 32))
                {
                    usingOrbit = true;
                    waitingForMap = false;
                    estimate = arc.Target;
                    k = arc.Gradient;
                    return arc;
                }
            }
        }
        // A changed map with stationary matches is ambiguous for the first
        // few frames of a steep pan. Preserve the last trusted key and tap.
        // The servo releases immediately. A static re-match of the sky
        // cannot clear this latch, even if it has hundreds of matches.
        if (result.BackgroundOnly) waitingForMap = true;
        if (waitingForMap)
        {
            if (weak || result.PlaneTravel < 4 || result.Confidence < .72f ||
                result.Features.Length < 10 || Vector2.Distance(result.Target, forecast) > 65)
                return result with { Target = estimate, Confidence = 0, BackgroundOnly = false, WaitingForMap = true };
            waitingForMap = false;
        }
        // Never integrate a measurement rejected by the servo or let it
        // become the basis of the next keyframe.
        if (weak) return result with { Target = estimate, Confidence = 0 };
        // Re-register the original reference directly whenever it still
        // overlaps, instead of integrating frame-to-frame flow indefinitely.
        if (!result.Reacquired && key != origin && age % 10 == 0 && velocity.LengthSquared() > 1)
        {
            var direct = Match(origin, frame, result.Target, 6);
            if (direct.Reliable && direct.Features.Length >= 12 && Vector2.Distance(direct.Target, result.Target) < 15)
            {
                // Correct the coordinate in the current key. Replacing the
                // whole key here repeatedly erased the parallax baseline
                // just as the real stick slowed down on approach.
                var plane = new PlaneWarp(k, default);
                var correction = (plane.Flatten(direct.Target) - plane.Flatten(result.Target)) * .45f;
                key.Target = new PlaneWarp(k, correction / result.Scale).Apply(key.Target);
                result = result with { Target = new PlaneWarp(k, correction).Apply(result.Target) };
            }
        }
        // Two orbit lines in the steep Sol sweep showed 1.8% excess
        // vertical travel in plane space after refining the gradient.
        // Integrate only observed motion. Keep the unadjusted coordinates
        // for feature registration and taper outside the measured view.
        if (highTarget && Original.Y < -450 && k > .00095f)
        {
            var plane = new PlaneWarp(k, default);
            float travel = plane.Flatten(result.Target).Y - plane.Flatten(estimate).Y;
            float weight = Math.Min(1, (k - .00095f) / .00008f)
                * Math.Min(1, (-450 - Original.Y) / 120)
                * Math.Max(0, 1 - Math.Abs(Original.X / Original.Y));
            verticalDrift += .018f * weight * travel;
        }
        velocity = Vector2.Lerp(velocity, result.Target - estimate, .65f);
        estimate = result.Target;
        if (!result.Reacquired) scale = result.Scale;
        if (result.Reacquired || Vector2.Distance(estimate, key.Target) > 85 ||
            highTarget && (result.PlaneTravel > 78 || result.PlaneTravel > 32 && result.Features.Length < 18))
        {
            var next = new Key(frame, estimate, fine);
            if (next.Points.Length >= 8)
            {
                if (!result.Reacquired && key != origin) previousKey = key;
                key = next;
                recoveryKey = null;
                recoveryTarget = null;
                scale = 1;
                keys++;
                orbit = null;
                lastArc = -100;
            }
        }
        else if (result.Features.Length is >= 9 and <= 20 && result.Confidence >= .72f &&
            result.PlaneTravel >= 7 && (recoveryTarget == null || Vector2.Distance(recoveryTarget.Value, estimate) >= 10))
        {
            // Save a short baseline before the remaining landmarks leave the
            // search area. Keep the main key unchanged on healthy frames.
            frame.CopyTo(recoveryPixels ??= new byte[frame.Length], 0);
            recoveryTarget = estimate;
            recoveryKey = null;
        }
        return verticalDrift == 0 ? result : result with
        {
            Target = new PlaneWarp(k, new(0, -verticalDrift)).Apply(estimate)
        };
    }
}
