using System.Numerics;

namespace PSPen.Core;

public enum PanResult { Waiting, Aligned, Correct, Unverified }

// One constant-deflection contact. The output worker owns its clock and
// reads HoldMs even if the image reader never delivers a single frame.
public sealed class TimedPan
{
    public const int MaxHold = 15000;
    const int Tolerance = 9;
    // Integrated tablet rise lags cruise by 70 ms. The neutral edge adds
    // 77 ms equivalent travel, so a held command travels about 7 ms extra.
    const int Tail = 7;
    readonly TravelMemory memory;
    readonly float k;
    readonly Vector2 speed, startPlane;
    readonly float nominalMs;
    int hold;
    long started = -1, released = -1, lastFrame = -1, lastFit = -1;
    int held, steady, evidence;
    Vector2 lastPoint;
    long stableSince;
    float fit, measuredTravel;
    public Vector2 Origin { get; }
    public Vector2 Stick { get; }
    public float Pitch { get; }
    public int Zoom { get; }
    public int Pass { get; }
    public float Gain { get; }
    public int InitialMs { get; }
    public int HoldMs => Volatile.Read(ref hold);
    public void Cancel() => Volatile.Write(ref hold, 0);
    public long Started => Interlocked.Read(ref started);
    public bool Released => released >= 0;
    public int Revisions { get; private set; }
    public int Measurements => evidence;
    public PanResult Result { get; private set; }
    public float Error { get; private set; } = float.NaN;

    public TimedPan(Vector2 tap, float pitch, int zoom, int speedPercent, TravelMemory memory, int pass = 1)
    {
        if (!float.IsFinite(tap.LengthSquared()) || !float.IsFinite(pitch))
            throw new ArgumentOutOfRangeException(nameof(tap));
        this.memory = memory;
        Origin = tap;
        Pitch = Math.Clamp(pitch, .34f, .985f);
        Zoom = Math.Clamp(zoom, 1, 100);
        Pass = pass;
        k = LiveGeometry.Gradient(Pitch);
        startPlane = tap / Math.Max(.15f, 1 + k * tap.Y);
        fit = Gain = memory.Estimate(tap, Pitch, Zoom);
        float distance = tap.Length();
        if (distance <= Tolerance) return;

        // Invert projection and the measured per-axis square response.
        var aim = startPlane / new Vector2(1, Pitch);
        static float Axis(float a) => MathF.CopySign(MathF.Sqrt(Math.Abs(a)), a);
        var direction = Vector2.Normalize(new Vector2(Axis(aim.X), Axis(aim.Y)));
        float power = distance switch { < 35 => .08f, < 70 => .10f, < 115 => .12f, < 180 => .14f, _ => .16f };
        float cruise = Math.Clamp((distance - 70) / 110, 0, 1);
        power *= MathF.Sqrt(1 + cruise * (Math.Clamp(speedPercent, 50, 200) / 100f - 1));
        if (pass > 1) power = Math.Min(power, .12f);
        Vector2 PlaneSpeed(float p) => SolResponse.Velocity(direction * p, Pitch, Zoom) * new Vector2(1, Pitch);
        // Keep predicted local movement inside the useful video search range.
        float Rate(float p)
        {
            var v = PlaneSpeed(p);
            return (v + tap * (k * v.Y)).Length() * (1 + k * tap.Y) * Gain;
        }
        if (Rate(power) > 850)
        {
            float lo = .08f;
            for (int i = 0; i < 8; i++)
            {
                float mid = (lo + power) / 2;
                if (Rate(mid) <= 850) lo = mid;
                else power = mid;
            }
            power = lo;
        }
        Stick = direction * power;
        speed = PlaneSpeed(power);
        nominalMs = 1000 * startPlane.Length() / speed.Length();
        InitialMs = hold = (int)Math.Clamp(MathF.Round(nominalMs / Gain - Tail), 30, MaxHold);
    }

    // Started is recorded at the actual MOVE injection, after the neutral dwell.
    public void Start(long at) => Interlocked.CompareExchange(ref started, at, -1);

    public void Release(long at, int actualMs)
    {
        if (Released) return;
        released = at;
        held = actualMs;
        steady = 0;
    }

    Vector2 Project(float equivalentMs)
    {
        var plane = startPlane - speed * (equivalentMs * fit * .001f);
        return plane / Math.Max(.15f, 1 - k * plane.Y);
    }

    public Vector2 Predict(long at)
    {
        long start = Started;
        if (start < 0 || at <= start || InitialMs == 0) return Origin;
        float travel = SolResponse.TravelMs(at - start, Stick.Length());
        return Project(Math.Min(travel, (Released ? held : HoldMs) + Tail));
    }

    public Vector2 Stop => Project((Released ? held : HoldMs) + Tail);

    public PanHint? SearchHint(SpatialSample sample, long at)
    {
        if (Released || evidence < 2 || lastFit != at) return null;
        int remaining = HoldMs - (int)(at - Started);
        return remaining > 0 ? new(at, sample.Target, -speed * fit, k, Math.Min(320, remaining)) : null;
    }

    // Poor observations leave the last scheduled neutral return untouched.
    // Require motion along the requested axis before revising any timing.
    public void Observe(SpatialSample sample, long at, int age)
    {
        long start = Started;
        if (Result != PanResult.Waiting || start < 0 || at <= lastFrame || at < start ||
            InitialMs > 0 && HoldMs == 0) return;
        bool gap = lastFrame >= 0 && at - lastFrame > 85;
        lastFrame = at;
        if (age is < 0 or > 70 || !sample.Reliable || sample.BackgroundOnly ||
            sample.WaitingForMap || sample.PoseUncertain || sample.Reacquired ||
            sample.Confidence < .75f || sample.Features.Length < 10 || 1 + k * sample.Target.Y < .15f)
        {
            steady = 0;
            return;
        }
        var point = sample.Target;
        var delta = startPlane - point / (1 + k * point.Y);
        float along = Vector2.Dot(delta, speed) / Math.Max(1, speed.Length());
        float distance = delta.Length();
        if (!Released)
        {
            long elapsed = at - start;
            if (elapsed < 125 || elapsed >= HoldMs || at - lastFit < 48 ||
                along < 12 || along < measuredTravel + 4 || along < .94f * distance || sample.PlaneTravel < 4) return;
            float ms = SolResponse.TravelMs(elapsed, Stick.Length());
            float ratio = 1000 * along / (ms * speed.Length());
            if (ratio is not (>= .4f and <= 2.2f)) return;
            lastFit = at;
            measuredTravel = along;
            evidence++;
            fit += .4f * (ratio - fit);
            if (evidence < 2) return;
            // Do not chase an edge or a stationary background indefinitely.
            int revised = Math.Clamp((int)MathF.Round(nominalMs / fit - Tail),
                Math.Max(30, InitialMs / 2), Math.Min(MaxHold, InitialMs * 3 / 2));
            if (Math.Abs(revised - HoldMs) < 6) return;
            Volatile.Write(ref hold, revised);
            Revisions++;
            return;
        }
        // A projected location or a single orbit cannot authorize selection.
        if (at < released + 155 || sample.Orbit || sample.Features.Length < 14 || sample.Confidence < .8f)
        {
            steady = 0;
            return;
        }
        if (gap || steady == 0 || Vector2.Distance(lastPoint, point) > 2.2f)
        {
            steady = 0;
            stableSince = at;
        }
        lastPoint = point;
        if (++steady < 4 || at - stableSince < 50 || at - released < 220) return;
        Error = point.Length();
        if (InitialMs == 0)
        {
            Result = Error <= Tolerance ? PanResult.Aligned : PanResult.Unverified;
            return;
        }
        bool progress = along >= Math.Min(6, startPlane.Length() * .5f) && along >= .9f * distance;
        float actualGain = 1000 * along / (speed.Length() * (held + Tail));
        if (!progress || actualGain is not (>= .4f and <= 2.2f) || evidence < 2 && held > 280)
        {
            Result = PanResult.Unverified;
            return;
        }
        if (Error <= Tolerance)
        {
            if (evidence >= 2 && held >= 180 && along >= .98f * distance)
                memory.Observe(Origin, Pitch, Zoom, actualGain);
            Result = PanResult.Aligned;
        }
        else Result = Pass < 3 && Error < Origin.Length() * .65f && Error <= 180 &&
            evidence >= 2 ? PanResult.Correct : PanResult.Unverified;
    }
}
