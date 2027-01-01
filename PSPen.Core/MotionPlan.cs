using System.Numerics;

namespace PSPen.Core;

// Immutable hint shared with the capture thread. Never a visual observation.
public sealed record PanHint(long At, Vector2 Point, Vector2 PlaneVelocity, float Gradient, int HoldMs)
{
    public Vector2? Predict(long at)
    {
        long elapsed = at - At;
        if (elapsed < 0 || elapsed > HoldMs + 110) return null;
        var delta = PlaneVelocity * (Math.Min(elapsed, HoldMs + 70) * .001f);
        var point = new PlaneWarp(Gradient, delta).Apply(Point);
        return Vector2.DistanceSquared(point, Point) <= 235 * 235 ? point : null;
    }
}

// One rest-to-rest pass. Integrate changes to the commanded ground velocity.
// A new deflection changes only the incremental velocity, never restarts
// acceleration on the entire stream or moves the original tap to a feature.
public sealed class MotionPlan(int zoom, bool nativeSticks = false)
{
    Vector2 Velocity(Vector2 command, float pitch) => nativeSticks
        ? StickAxes.Velocity(command, pitch, zoom) : SolResponse.Velocity(command, pitch, zoom);
    readonly record struct Edge(long Time, Vector2 Delta);
    readonly List<Edge> edges = new(8);
    Vector2 commanded, issued, visible, estimate, observation, reference;
    long sentAt, measuredAt;
    public float Gain { get; private set; } = 1;
    public float Innovation { get; private set; }
    public int InitialMs { get; private set; }
    public int RemainingMs { get; private set; }
    public int Updates { get; private set; }
    public bool VideoFallback { get; private set; }
    public Vector2 Position => estimate;
    public long LastSpeedCheck { get; private set; } = -1;

    internal PanHint? Hint(SpatialSample sample, float pitch, long at)
    {
        if (VideoFallback || LastSpeedCheck < 0 || at - LastSpeedCheck > 170 ||
            RemainingMs < 48 || Innovation > 12 || sample.Gradient <= 0) return null;
        var velocity = -commanded * Gain * new Vector2(1, pitch);
        var point = sample.Target;
        float local = (velocity + point * (sample.Gradient * velocity.Y)).Length()
            * (1 + sample.Gradient * point.Y);
        if (local is < 25 or > 1000 ||
            -Vector2.Dot(point, velocity) < .94f * point.Length() * velocity.Length()) return null;
        // Never start or retarget on a missing image. Allow a short part of
        // an already measured run, reserving a frame before planned release.
        int ms = Math.Min(320, Math.Min(RemainingMs - 20, (int)(160000 / local)));
        return new(at, point, velocity, sample.Gradient, ms);
    }

    internal void Start(Vector2 point, long at)
    {
        edges.Clear();
        commanded = issued = visible = reference = default;
        estimate = observation = point;
        measuredAt = at;
        sentAt = 0;
        InitialMs = RemainingMs = 0;
        VideoFallback = false;
        LastSpeedCheck = -1;
        Innovation = 0;
    }

    // Only the most recent 100 ms of commands can still be accelerating at
    // Live's 23% cap. Older changes collapse to one steady velocity.
    Vector2 Pending(long at, int age)
    {
        Vector2 tail = default, settled = default;
        int count = 0;
        foreach (var edge in edges)
        {
            long dt = at - edge.Time;
            float lag = dt >= 100 ? 70 : dt - SolResponse.TravelMs(dt, .23f);
            tail += edge.Delta * ((age + lag) * .001f);
            if (dt >= 100) { settled += edge.Delta; count++; }
        }
        if (count > 1)
        {
            edges.RemoveRange(0, count - 1);
            edges[0] = new(at - 100, settled);
        }
        return tail;
    }

    static Vector2 Ground(Vector2 point, float k, float pitch) =>
        point / Math.Max(.15f, 1 + k * point.Y) / new Vector2(1, pitch);

    static Vector2 Project(Vector2 ground, float k, float pitch)
    {
        var plane = ground * new Vector2(1, pitch);
        return plane / Math.Max(.15f, 1 - k * plane.Y);
    }

    internal Vector2 Forecast(SpatialSample sample, float pitch, long at, int age,
        float coastMs, Vector2 videoStop)
    {
        var p = sample.Target;
        float k = sample.Gradient;
        var pending = Pending(at, age);
        var rendered = issued + commanded * ((at + age - sentAt) * .001f) - pending;
        var motion = rendered - visible;
        visible = rendered;
        bool trusted = sample.Confidence >= .72f && sample.Features.Length >= 12 &&
            !sample.PoseUncertain && !sample.Reacquired && age <= 40 && 1 + k * p.Y >= .15f;
        // Correct scale over several frames. Compare both ends with today's
        // geometry so a revised pitch alone cannot manufacture motion.
        if (!trusted || at - measuredAt >= 80)
        {
            var expected = rendered - reference;
            var actual = Ground(observation, k, pitch) - Ground(p, k, pitch);
            float dot = Vector2.Dot(expected, actual);
            if (trusted && expected.LengthSquared() >= 36 &&
                dot > .8f * expected.Length() * actual.Length())
            {
                float ratio = dot / expected.LengthSquared();
                Gain += .32f * (Math.Clamp(ratio, .25f, 2.5f) - Gain);
                LastSpeedCheck = at;
                Updates++;
            }
            measuredAt = at;
            observation = p;
            reference = rendered;
        }
        var predicted = Project(Ground(estimate, k, pitch) - motion * Gain, k, pitch);
        Innovation = Vector2.Distance(predicted, p);
        // Keep the correction bounded in display pixels even near the horizon.
        // On a relock the new video measurement replaces stale state immediately.
        estimate = trusted ? Vector2.Lerp(predicted, p,
            Math.Max(.42f, 1 - 5 / Math.Max(1, Innovation))) : p;
        VideoFallback = !trusted;
        if (VideoFallback) return videoStop;

        // The rise already accounts for 70 ms of travel not yet visible.
        // Only add the difference to the measured neutral edge.
        var tail = pending + commanded * ((coastMs - 70) * .001f);
        var modelStop = Project(Ground(estimate, k, pitch) - Gain * tail, k, pitch);
        float disagreement = Vector2.Distance(modelStop, videoStop);
        // Large disagreement is a reason to brake on the observed motion.
        return Vector2.Lerp(modelStop, videoStop,
            Math.Clamp(.20f + (disagreement - 6) / 55, .20f, .85f));
    }

    // Predict the local screen velocity before injecting a command. In the
    // foreground, perspective can magnify the step beyond the tracker's
    // search window even when a center crossing would be safe.
    internal float LimitPower(Vector2 direction, float maximum, float k, float pitch, float screenLimit = 850)
    {
        float factor = 1 + k * estimate.Y;
        float ScreenRate(float power)
        {
            var plane = Velocity(direction * power, pitch) * new Vector2(1, pitch);
            return (plane + estimate * (k * plane.Y)).Length() * factor * Gain;
        }
        if (VideoFallback || ScreenRate(maximum) <= screenLimit) return maximum;
        float low = nativeSticks ? StickAxes.Fine : .08f;
        for (int i = 0; i < 7; i++)
        {
            float mid = (low + maximum) / 2;
            if (ScreenRate(mid) <= screenLimit) low = mid;
            else maximum = mid;
        }
        return low;
    }

    internal void Command(Vector2 stick, Vector2 stop, float k, float pitch, long now)
    {
        var speed = Velocity(stick, pitch);
        if (speed != commanded)
        {
            issued += commanded * ((now - sentAt) * .001f);
            edges.Add(new(now, speed - commanded));
            commanded = speed;
            sentAt = now;
        }
        // Remaining time if this command were held. The unseen travel at
        // release is already in stop. Replan as deflection or gain changes.
        var remaining = Ground(stop, k, pitch);
        RemainingMs = (int)Math.Clamp(MathF.Round(1000 * Vector2.Dot(remaining, speed) /
            Math.Max(1, Gain * speed.LengthSquared())), 0, 60000);
        if (InitialMs == 0) InitialMs = RemainingMs;
    }
}
