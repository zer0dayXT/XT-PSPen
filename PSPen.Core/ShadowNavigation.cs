using System.Numerics;

namespace PSPen.Core;

// Read-only observer of the G7 command stream. No controller, output
// callback, timer or reference to the live learning table is retained.
public sealed class ShadowNavigation(float pitch, int speed, LiveLearning active, int zoom, TravelMemory memory)
{
    readonly SpatialServo replay = new(pitch, speed, LiveLearning.Decode(active.Encode()), zoom,
        modelFirst: true, shadowRecovery: true);
    readonly record struct Edge(long At, Vector2 Change);
    readonly List<Edge> edges = new(12);
    PanHint? forecast;
    DrivePhase previous;
    Vector2 velocity, start, stop7, stop9, nominal;
    long began;
    float tilt, gain, k, scale;
    bool score, clean, carry;
    int passes, hintPairs, holdMs;
    float hintError, error7, error9;
    public TimedPan? Opening { get; private set; }
    public bool Diverged { get; private set; }
    public int Bridges => replay.Bridges;
    public int Pairs { get; private set; }

    static bool Strong(SpatialSample s, int age) => age is >= 0 and <= 40 &&
        s.Reliable && !s.BackgroundOnly && !s.WaitingForMap && !s.Reacquired &&
        !s.PoseUncertain && !s.Orbit && s.Confidence >= .8f && s.Features.Length >= 14 &&
        s.Gradient > 0 && 1 + s.Gradient * s.Target.Y >= .15f;

    // Integrate each change of the actual requested velocity. For G7's
    // partial deflections neutral adds 7 equivalent ms to the total hold.
    // The difference between total and rendered travel predicts coast.
    void Brake(SpatialSample s, Guidance drive, long at, int age)
    {
        nominal = default;
        Vector2 visible = default;
        foreach (var edge in edges)
        {
            long dt = at - edge.At;
            nominal += edge.Change * ((dt + age + 7) * .001f);
            visible += edge.Change * (SolResponse.TravelMs(dt, .23f) * .001f);
        }
        stop7 = drive.Stop;
        stop9 = new PlaneWarp(k, (visible - nominal) * gain).Apply(s.Target);
        score = Strong(s, age) && float.IsFinite(stop9.LengthSquared()) && float.IsFinite(stop7.LengthSquared());
    }

    void Settled(SpatialSample s, DrivePhase phase, int age)
    {
        if (!score || !Strong(s, age)) return;
        Pairs++;
        error7 += Vector2.Distance(stop7, s.Target);
        error9 += Vector2.Distance(stop9, s.Target);
        // Never learn from a projected endpoint or a different hypothetical
        // contact. Require a single clean pass with measured motion.
        if (!clean || phase != DrivePhase.Aligned || passes != 1 || holdMs < 180 ||
            s.PlaneTravel < 12 || nominal.Length() < 25 || edges.Count == 0) return;
        var warp = new PlaneWarp(k, default);
        var actual = warp.Flatten(start) - warp.Flatten(s.Target);
        float dot = Vector2.Dot(nominal, actual);
        if (dot >= .98f * nominal.Length() * actual.Length())
            memory.Observe(start, tilt, zoom, dot / nominal.LengthSquared());
    }

    public void Observe(SpatialSample s, long at, int age, Guidance drive, float projectedPitch,
        bool zoomCarry, float shadowScale)
    {
        carry |= zoomCarry;
        if (zoomCarry) scale = shadowScale;
        if (replay.Hint is { } hint) replay.ExpirePrediction(hint, at + age);
        var alternative = replay.Update(s with { ZoomCarry = zoomCarry,
            RelativeScale = zoomCarry ? shadowScale : s.RelativeScale }, at, age);
        // A forecast can be checked up to, but never beyond, the first
        // different command. Later video belongs only to the actual path.
        if (!Diverged && forecast is { } prior && at - prior.At >= 80)
        {
            if (Strong(s, age) && prior.Predict(at) is { } predicted)
            {
                hintError += Vector2.Distance(predicted, s.Target);
                hintPairs++;
            }
            forecast = null;
        }
        Diverged |= alternative.Stick != drive.Stick;
        if (!Diverged) forecast ??= replay.Hint;

        long now = at + age;
        if (previous == DrivePhase.Settle)
        {
            if (!Strong(s, age)) score = false;
            if (drive.Phase is DrivePhase.Aligned or DrivePhase.Steer)
                Settled(s, drive.Phase, age);
        }
        if (drive.Phase == DrivePhase.Steer)
        {
            if (previous != DrivePhase.Steer)
            {
                passes++;
                edges.Clear();
                velocity = default;
                start = s.Target;
                tilt = projectedPitch;
                k = s.Gradient;
                began = now;
                clean = Strong(s, age) && previous == DrivePhase.Acquire;
                gain = memory.Estimate(start, tilt, zoom);
                Opening ??= new TimedPan(start, tilt, zoom, speed, memory);
            }
            var v = SolResponse.Velocity(drive.Stick, projectedPitch, zoom) * new Vector2(1, projectedPitch);
            if (v != velocity) edges.Add(new(now, v - velocity));
            velocity = v;
        }
        if (previous == DrivePhase.Steer && drive.Phase == DrivePhase.Settle)
        {
            if (passes == 1) holdMs = (int)(now - began);
            Brake(s, drive, at, age);
        }
        if (!s.Reliable || s.BackgroundOnly || s.Orbit || s.PoseUncertain || s.Reacquired ||
            age > 70 || Math.Abs(tilt - projectedPitch) > .06f) clean = false;
        previous = drive.Phase;
    }

    public string Summary()
    {
        static string Mean(float sum, int n) => n > 0 ? (sum / n).ToString("F2") : "na";
        return $"Shadow active=G7 zoom={zoom} zoomCarry={carry} scale={scale:F2} bridges={Bridges} " +
            $"sparse={replay.SparseRecoveries} diverged={Diverged} hintPairs={hintPairs} g8HintPx={Mean(hintError, hintPairs)} " +
            $"g9PlanMs={Opening?.InitialMs ?? 0} g9Stick={Opening?.Stick} gain={Opening?.Gain:F2} g7HoldMs={holdMs} " +
            $"brakePairs={Pairs} g7BrakePx={Mean(error7, Pairs)} g9BrakePx={Mean(error9, Pairs)} learned={memory.Samples}";
    }
}
