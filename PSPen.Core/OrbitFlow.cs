using System.Numerics;

namespace PSPen.Core;

// In the outer system, the stars are on a static sky layer. A moving
// orbit can be the only map feature, and it has no Shi-Tomasi corners.
// Measure its normal displacement along the commanded pan in plane space.
// Do not infer motion from the command duration or a single bright pixel.
internal sealed class OrbitFlow
{
    const int W = SpatialTracker.Width;
    static readonly Vector2 Unit = new(2960f / W, 1848f / SpatialTracker.Height);
    static readonly Vector2 Mid = new(480, 300);
    readonly record struct Anchor(Vector2 Position, int Across, float Slope);
    readonly List<Anchor> anchors = new();
    readonly Vector2 direction;
    float k;
    Vector2 centroid;
    int observations;
    readonly Vector2 basis;
    float travel, speed;
    float lateral;
    Vector2 Side => new(-direction.Y,direction.X);
    public bool Active { get; private set; }

    // While points are healthy, look for a distinct ridge peak around the
    // motion they imply. Keep an independently checked position so the arc
    // search need not start at zero several hundred pixels into a pan.
    public bool Confirm(byte[] image, Vector2 point, float gradient)
    {
        if (anchors.Count < 18) return false;
        var plane = new PlaneWarp(gradient, default);
        var offset = plane.Flatten(point) - plane.Flatten(basis);
        float along = Vector2.Dot(direction, offset), side = Vector2.Dot(Side, offset);
        if (along < 7 || Math.Abs(side) > 30) return false;
        float At(float distance) => Score(image, distance, gradient, sideStep: side - lateral);
        float center = At(along), left = At(along - 3), right = At(along + 3);
        float best = Math.Max(center, Math.Max(left, right));
        if (best < Math.Max(12, anchors.Count * .30f) ||
            Score(image, 0, gradient, sideStep: -lateral) > best * .60f ||
            Math.Max(At(along - 16), At(along + 16)) > best * .78f) return false;
        float measured = along + (best == center ? 0 : best == left ? -3 : 3);
        speed = Active ? Math.Clamp(.5f * (speed + measured - travel), -12, 24) : 0;
        travel = measured;
        lateral = side;
        k = gradient;
        Active = true;
        return true;
    }

    public OrbitFlow(byte[] frame, Vector2 target, float gradient)
    {
        basis = target;
        k = gradient;
        if (target.LengthSquared() < 100) return;
        direction = -Vector2.Normalize(target);
        // Trace a narrow, continuous ridge in both orientations. Reject
        // isolated stars, filled objects, labels and masked overlay pixels.
        for (int pass = 0; pass < 2; pass++)
        {
            int across = pass == 0 ? 1 : W, along = pass == 0 ? W : 1;
            for (int j = pass == 0 ? 88 : 82; j < (pass == 0 ? 478 : 746); j += 5)
                for (int i = pass == 0 ? 82 : 88; i < (pass == 0 ? 746 : 478); i++)
                {
                    int x = pass == 0 ? i : j, y = pass == 0 ? j : i;
                    if (!SpatialTracker.Field(x, y)) continue;
                    int z = y * W + x;
                    float offset = Peak(frame, z, across);
                    if (!float.IsFinite(offset)) continue;
                    float lo = Neighbor(frame, z - 5 * along, across);
                    float hi = Neighbor(frame, z + 5 * along, across);
                    if (!float.IsFinite(lo + hi) || Math.Abs(lo + hi - 2 * offset) > 1.4f || Math.Abs(hi - lo) > 10.5f) continue;
                    // Reject arcs nearly parallel to the motion (aperture problem).
                    float slope = (hi - lo) * .1f;
                    float normal = pass == 0 ? direction.X - slope * direction.Y : direction.Y - slope * direction.X;
                    if (Math.Abs(normal) < .38f) continue;
                    var point = pass == 0 ? new Vector2(x + offset, y) : new Vector2(x, y + offset);
                    anchors.Add(new((point - Mid) * Unit, across, slope));
                    i += 3;
                    if (anchors.Count > 350) { anchors.Clear(); return; }
                }
        }
        foreach (var a in anchors) centroid += a.Position;
        if (anchors.Count > 0) centroid /= anchors.Count;
    }

    internal static float Peak(byte[] image, int i, int step)
    {
        int p = image[i];
        if (p < 5 || p > 95 || p < image[i - step] || p <= image[i + step]) return float.NaN;
        int left = image[i - step * 3], right = image[i + step * 3];
        int floor = Math.Max(left, right);
        if (left == 0 || right == 0 || p - floor < 4 || Math.Abs(left - right) > 10) return float.NaN;
        int a = Math.Max(0, image[i - step] - floor), b = Math.Max(0, image[i + step] - floor);
        return (b - a) / (float)(a + b + p - floor);
    }

    internal static float Neighbor(byte[] frame, int z, int step)
    {
        for (int j = -5; j <= 5; j++)
        {
            var diff = Peak(frame, z + j * step, step);
            if (float.IsFinite(diff)) return diff + j;
        }
        return float.NaN;
    }

    // Score the continuous line in the current image, with subpixel sampling
    // normal to the line. All anchors remain relative to one reference.
    float Score(byte[] image, float distance, float gradient, List<Vector2>? points = null,
        float sideStep = 0)
    {
        var warp = new PlaneWarp(gradient, direction * distance + Side*(lateral+sideStep));
        float score = 0;
        foreach (var a in anchors)
        {
            var current = warp.Apply(a.Position);
            var pixel = current / Unit + Mid;
            int x = (int)MathF.Round(pixel.X), y = (int)MathF.Round(pixel.Y);
            if (!SpatialTracker.Field(x, y)) continue;
            int z = y * W + x, s = a.Across;
            int floor = Math.Max(image[z - 3 * s], image[z + 3 * s]);
            if (image[z] == 0 || image[z] > 105 || floor == 0) continue;
            float contrast = image[z] - floor;
            if (contrast < 2) continue;
            float frac = s == 1 ? pixel.X - x : pixel.Y - y;
            float next = image[z + (frac >= 0 ? s : -s)] - floor;
            float v = contrast + (next - contrast) * Math.Abs(frac);
            if (v < 3) continue;
            score += Math.Min(v / 10, 1);
            points?.Add(current);
        }
        return score;
    }

    // Fit a small transverse correction only when independent arc normals
    // constrain both axes. With a single straight line the normal equations
    // are singular, so the original along-pan estimator stays in charge.
    Vector2 Correction(byte[] image, float distance, float gradient)
    {
        var warp = new PlaneWarp(gradient,direction*distance+Side*lateral);
        float xx=0,xy=0,yy=0,xt=0,yt=0;
        int n=0;
        foreach (var a in anchors)
        {
            var q=warp.Apply(a.Position);
            var px=q/Unit+Mid;
            int x=(int)MathF.Round(px.X),y=(int)MathF.Round(px.Y);
            if (!SpatialTracker.Field(x,y)) continue;
            int s=a.Across,z=y*W+x;
            float frac=s==1 ? px.X-x : px.Y-y;
            float residual=float.MaxValue;
            for (int j=-2;j<=2;j++)
            {
                float d=j+Peak(image,z+j*s,s)-frac;
                if (Math.Abs(d)<Math.Abs(residual)) residual=d;
            }
            if (Math.Abs(residual)>1.65f) continue;
            Vector2 normal=s==1 ? new(1,-a.Slope) : new(-a.Slope,1);
            float scale=1+gradient*q.Y;
            // J^T n for the perspective projection evaluated at this arc.
            Vector2 row=new(normal.X*scale,scale*(normal.X*gradient*q.X+normal.Y*scale));
            float w=1/(normal.LengthSquared()*(1+residual*residual));
            float t=residual*(s==1 ? Unit.X : Unit.Y);
            xx+=w*row.X*row.X; xy+=w*row.X*row.Y; yy+=w*row.Y*row.Y;
            xt+=w*row.X*t; yt+=w*row.Y*t;
            n++;
        }
        float det=xx*yy-xy*xy;
        if (n<24 || det<.045f*(xx+yy)*(xx+yy) || det<.001f) return default;
        var delta=new Vector2(yy*xt-xy*yt,xx*yt-xy*xt)/det;
        return delta.LengthSquared()<=36 ? delta : default;
    }

    public SpatialSample? Measure(byte[] frame, int keys, Vector2? predicted = null)
    {
        if (anchors.Count < 18) return null;
        float center = travel + speed, gradient = k, prior = travel;
        if (predicted is { } predictedPoint)
        {
            if (!Active || 1 + k * predictedPoint.Y < .15f) return null;
            var plane = new PlaneWarp(k, default);
            float hint = Vector2.Dot(plane.Flatten(predictedPoint) - plane.Flatten(basis), direction);
            if (hint - center is < 12 or > 240) return null;
            center = hint;
        }
        float peak = 0, best = center, other = 0;
        // Search locally, then reject a competing line or insufficient
        // evidence of actual displacement versus the unshifted reference.
        Span<float> scores = stackalloc float[41];
        for (int i = 0; i < scores.Length; i++)
        {
            float d = center + (i - 16) * 2;
            scores[i] = Score(frame, d, k);
            if (scores[i] > peak) { peak = scores[i]; best = d; }
        }
        for (int i = 0; i < scores.Length; i++)
            if (Math.Abs(center + (i - 16) * 2 - best) > 13) other = Math.Max(other, scores[i]);
        // A missing Sun can leave an incorrect initial pitch. Fit the
        // perspective from how each section of the arc moves. Compare
        // candidates at equal displacement near the center of the arc.
        if (peak >= 6 && best >= 12 && (!Active || ++observations % 3 == 0 || peak < anchors.Count * .50f))
        {
            var observed = new PlaneWarp(k, direction * best).Apply(centroid);
            float threshold = peak * 1.04f;
            int range = travel < 85 ? 10 : 2;
            for (int j = -range; j <= range; j++)
            {
                if (j == 0) continue;
                float g = k + j * (range == 10 ? .0001f : .00005f);
                if (g is < .000045f or > .00108f) continue;
                var plane = new PlaneWarp(g, default);
                float shift = Vector2.Dot(plane.Flatten(observed) - plane.Flatten(centroid), direction);
                for (int offset = -6; offset <= 6; offset += 2)
                {
                    float candidate = shift + offset;
                    float score = Score(frame, candidate, g);
                    if (score <= threshold) continue;
                    threshold = peak = score;
                    gradient = g;
                    best = candidate;
                }
            }
            if (gradient != k)
            {
                var plane = new PlaneWarp(gradient, default);
                prior = Vector2.Dot(plane.Flatten(new PlaneWarp(k, direction * travel).Apply(centroid)) - plane.Flatten(centroid), direction);
                center = prior + speed;
            }
        }
        if (peak < Math.Max(12, anchors.Count * .24f) || other > peak * .86f || best - center is <= -32 or >= 48)
            return null;
        if (!Active && (best < 7 || Score(frame, 0, gradient) > peak * .48f)) return null;
        float left = Score(frame, best - 2, gradient), right = Score(frame, best + 2, gradient);
        best += Math.Clamp((right - left) / Math.Max(.001f, 2 * peak - left - right), -1, 1);
        var correction=Correction(frame,best,gradient);
        float side=Vector2.Dot(correction,Side);
        float adjusted=best+Vector2.Dot(correction,direction);
        if (correction!=default && Math.Abs(lateral+side)<36 &&
            Score(frame,adjusted,gradient,sideStep:side)>Score(frame,best,gradient)*1.01f)
            best=adjusted;
        else side=0;
        var points = new List<Vector2>();
        Score(frame, best, gradient, points,side);
        if (points.Count < 14) return null;
        var min = points[0]; var max = min;
        foreach (var point in points) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        if (Vector2.Distance(min, max) < 230) return null;
        float confidence = Math.Min(.84f, peak / anchors.Count + .24f);
        var warp = new PlaneWarp(gradient, direction * best+Side*(lateral+side));
        if (predicted is { } expected && (confidence < .72f ||
            Vector2.Distance(warp.Apply(basis), expected) > 24 ||
            Score(frame, travel, gradient) > peak * .6f)) return null;
        k = gradient;
        lateral+=side;
        speed = Active ? Math.Clamp(.5f * speed + .5f * (best - prior), -24, 36) : 0;
        travel = best;
        Active = true;
        return new SpatialSample(warp.Apply(basis), points.ToArray(), confidence, 0, 1, keys)
        { PlaneTravel = Math.Abs(travel), Orbit = true, Gradient = k };
    }
}
