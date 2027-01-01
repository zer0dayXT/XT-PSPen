using System.Numerics;

namespace PSPen.Core;

public enum DrivePhase { Acquire, Steer, Recover, Settle, Aligned, Lost }
public readonly record struct Guidance(DrivePhase Phase, Vector2 Stick, Vector2 Stop,
    Vector2 Velocity, string Reason);

// One command stream per target. Times are frame timestamps in uptime ms.
// An inactive or failed stream never coasts on a previous command.
public sealed class SpatialServo(float pitch, int speedPercent = 100, LiveLearning? learning = null,
    int estimatedZoom = 50, bool modelFirst = false, bool shadowRecovery = false, bool nativeSticks = false)
{
    // Keep the original video-only controller available for paired replays.
    public MotionPlan? Plan { get; } = modelFirst ? new(estimatedZoom, nativeSticks) : null;
    public PanHint? Hint { get; private set; }
    public int Bridges { get; private set; }
    public int SparseRecoveries { get; private set; }
    public bool Predicting { get; private set; }
    long lastBridge = -1000;
    int sparseStable;

    // Called on the same thread as Update. A stale release timer must not
    // interrupt tracking after a new observation or a retarget.
    public bool ExpirePrediction(PanHint hint, long now)
    {
        if (!Predicting || !ReferenceEquals(Hint, hint) || now < hint.At + hint.HoldMs) return false;
        Predicting = false;
        interruptions++;
        phase = DrivePhase.Recover;
        brakeAt = now;
        stick = default;
        stable = sparseStable = 0;
        return true;
    }
    readonly LiveLearning model = learning ?? new();
    public float PlaneWeight { get; private set; } = .5f;
    public float Geometry6Error { get; private set; }
    public Vector2 Geometry5Stop { get; private set; }
    public float SpeedLimit { get; private set; } = .23f;
    long cautiousUntil;
    int compareCell;
    Vector2 compareBlend;
    bool learnPair;
    public const int GapLimit = 135;
    const float Tolerance = 9;
    // Median equivalent travel after the rendered stick returned to neutral
    // across ten paired stick / planet traces. Add actual frame age below.
    float coastMs = 77;
    long last = -1, lastFrame = -1, start, change, velocityAt, progressAt, brakeAt;
    bool highTarget, verticalTarget, orbitReference;
    PlaneForecast plane;
    VerticalForecast vertical;
    public int PlaneUpdates { get; private set; }
    public bool UsingPlaneSpeed => plane.Velocity.HasValue;
    public int Relocalizations { get; private set; }
    public Vector2 Geometry4Stop { get; private set; }
    public int ForecastPairs { get; private set; }
    public float Geometry4Error { get; private set; }
    public float Geometry5Error { get; private set; }
    long compareAt = -1;
    Vector2 comparePoint, compareOld, compareNew;
    float compareGradient;
    public float BaselineStopY { get; private set; }
    float projectedPitch = Math.Clamp(pitch, .34f, modelFirst ? .985f : .93f);
    public float ProjectedPitch => projectedPitch;
    int attempts, stable, interruptions;
    Vector2 attemptStart;
    Vector2 smoothed, anchor, previous, progress, stick, brakePoint, brakeVelocity;
    DrivePhase phase;
    string reason = "";

    // Retain the Geometry 4 calculation as an independent comparison on
    // the same observations. It never writes to the steering filter.
    static bool MostlyVertical(Vector2 v) => Math.Abs(v.X) <= .2f * Math.Abs(v.Y);

    bool CompareVertical(SpatialSample sample) => verticalTarget && MostlyVertical(attemptStart) &&
        sample.Confidence >= .72f && sample.Gradient >= VerticalForecast.MinimumGradient;

    void ClearForecasts()
    {
        vertical = default;
        plane = default;
        compareAt = -1;
    }

    // Score predictions against the same future frame at its actual time.
    // This measures short-term tracking, not the physical landing error.
    void Compare(SpatialSample sample, long at, Vector2 oldVelocity, Vector2 newVelocity,
        Vector2 blend, int cell, bool trustworthy)
    {
        learnPair &= trustworthy;
        if (compareAt >= 0 && at - compareAt >= 70)
        {
            if (at - compareAt <= 100)
            {
                float seconds = (at - compareAt) * .001f;
                Vector2 Project(Vector2 v) => LiveGeometry.Predict(comparePoint, v * seconds, compareGradient);
                var g4 = Project(compareOld);
                var g5 = Project(compareNew);
                float e4 = Vector2.Distance(sample.Target, g4), e5 = Vector2.Distance(sample.Target, g5);
                Geometry4Error += e4;
                Geometry5Error += e5;
                Geometry6Error += Vector2.Distance(sample.Target, Project(compareBlend));
                if (learnPair && Math.Abs(compareGradient - sample.Gradient) <= .0001f &&
                    Vector2.DistanceSquared(sample.Target, comparePoint) >= 4)
                    model.Observe(compareCell, e4, e5, Vector2.Distance(g4, g5));
                ForecastPairs++;
            }
            compareAt = -1;
        }
        if (compareAt < 0 && UsingPlaneSpeed && velocityAt == at)
        {
            compareAt = at;
            comparePoint = sample.Target;
            compareGradient = sample.Gradient;
            compareOld = oldVelocity;
            compareNew = newVelocity;
            compareBlend = blend;
            compareCell = cell;
            learnPair = trustworthy;
        }
    }

    static bool CompressedProgress(Vector2 from, SpatialSample sample)
    {
        // Near the far rim a 25 px plane translation can project to just
        // 2 px. Reproject both endpoints with the same gradient so changing
        // the pitch estimate alone can never register as progress.
        var to = sample.Target;
        float k = sample.Gradient;
        if (from.Y >= -300 || k < .00060f || sample.Confidence < .72f ||
            sample.Features.Length < 14 || sample.PlaneTravel < 8 ||
            1 + k * Math.Min(from.Y, to.Y) < .15f || from.Length() - to.Length() < 1)
            return false;
        var plane = new PlaneWarp(k, default);
        return plane.Flatten(from).Length() - plane.Flatten(to).Length() >= 6;
    }

    public Guidance Update(SpatialSample sample, long at, int age)
    {
        if (!shadowRecovery && sample.ZoomCarry) sample = sample with { ZoomCarry = false };
        Vector2 p = sample.Target;
        Guidance Halt(string message)
        {
            Hint = null;
            Predicting = false;
            ClearForecasts();
            reason = message;
            phase = DrivePhase.Lost;
            return new(phase, default, p, default, reason);
        }

        if (phase is DrivePhase.Lost or DrivePhase.Aligned) return new(phase, default, p, default, reason);
        // The frame clock advances even if no reliable features survived.
        // Hold neutral during recovery and still reject any real stream gap.
        if (age < 0 || age > 100 || lastFrame >= 0 && (at <= lastFrame || at - lastFrame > GapLimit)) return Halt("Video gap");
        lastFrame = at;
        if (sample.BackgroundOnly) return Halt("Only background visible");
        if (sample.WaitingForMap || !sample.Reliable || sample.Features.Length < 7)
        {
            cautiousUntil = at + 500;
            ClearForecasts();
            sparseStable = 0;
            if (phase == DrivePhase.Steer && interruptions < 2 && sample.ZoomCarry && !sample.WaitingForMap &&
                !sample.PoseUncertain && age <= 40 && at - start < 15000 &&
                Hint is { } hint && at + age < hint.At + hint.HoldMs &&
                (Predicting || Bridges < 2 && at - lastBridge > 350) &&
                hint.Predict(at) is { } prediction)
            {
                if (!Predicting) Bridges++;
                lastBridge = at;
                Predicting = true;
                return new(phase, stick, prediction, default, "Predicted travel");
            }
            Predicting = false;
            if (phase is DrivePhase.Steer or DrivePhase.Settle && interruptions < 2)
            {
                interruptions++;
                brakeAt = at;
                stick = default;
                phase = DrivePhase.Recover;
            }
            if (phase != DrivePhase.Recover || at - Math.Max(last, lastBridge) > 350 || at - brakeAt > 850)
                return Halt(sample.WaitingForMap ? "Map reference lost" : "Weak map features");
            stable = 0;
            return new(phase, default, previous, default, "Waiting for map");
        }
        if (last < 0)
        {
            if (sample.MeasuredPitch>0) projectedPitch=sample.MeasuredPitch;
            highTarget = p.Y < -300;
            verticalTarget = MostlyVertical(p);
            start = velocityAt = last = at;
            previous = anchor = p;
            return new(phase, default, p, default, "");
        }
        bool bridged = Predicting;
        Predicting = false;
        bool confirmed = bridged && sample.ZoomCarry && sample.Confidence >= .72f &&
            sample.Features.Length >= 10 && Hint?.Predict(at) is { } expected &&
            Vector2.Distance(expected, p) <= 28;
        Hint = null;
        bool jump = Vector2.Distance(previous, p) > 5 + 1.6f * Math.Min(at - last, 60);
        if (at - start > 15000) return Halt("Uncertain motion");
        if (!confirmed && (jump || bridged))
        {
            // A new arc can account for several rendered steps in one frame.
            // Stop and demand a stable visual fix before restarting.
            if (!sample.ZoomCarry || phase != DrivePhase.Steer || interruptions >= 2 ||
                !(bridged || sample.Orbit && sample.Confidence >= .78f) ||
                Vector2.Distance(previous, p) > 105) return Halt("Uncertain motion");
            interruptions++;
            brakeAt = at;
            stick = default;
            phase = DrivePhase.Recover;
            stable = 0;
            cautiousUntil = at + 500;
        }
        if ((highTarget || sample.MeasuredPitch>0) && sample is { Confidence: >= .7f, Gradient: > 0, PlaneTravel: > 25 } && sample.Features.Length >= 14)
        {
            // Invert the projected horizon slope using the two Sol views
            // measured at ratios .35 and .62. Smooth to avoid stick chatter.
            float measured = sample.MeasuredPitch>0 ? sample.MeasuredPitch : LiveGeometry.Pitch(sample.Gradient);
            projectedPitch += Math.Clamp(.18f * (measured - projectedPitch), -.03f, .03f);
        }
        stable = Vector2.Distance(previous, p) < 2.2f ? stable + 1 : 0;
        long elapsed = at - last;
        previous = p;
        last = at;
        bool eligible = phase == DrivePhase.Steer && sample.Confidence >= .72f &&
            sample.Gradient > 0 && !sample.Reacquired;
        if (sample.Reacquired) Relocalizations++;
        if (!eligible || sample.Orbit != orbitReference) ClearForecasts();
        if (!CompareVertical(sample)) vertical = default;
        orbitReference = sample.Orbit;
        if (at - velocityAt >= 38)
        {
            var v = (p - anchor) * (1000f / (at - velocityAt));
            smoothed = Vector2.Lerp(smoothed, v, .72f);
            if (eligible)
            {
                plane.Observe(at, p, sample.Gradient, smoothed);
                if (CompareVertical(sample) && MostlyVertical(smoothed))
                    vertical.Observe(at, p.Y, sample.Gradient, smoothed.Y);
                else vertical = default;
                if (UsingPlaneSpeed) PlaneUpdates++;
            }
            anchor = p;
            velocityAt = at;
        }
        float error = p.Length();
        var old = new Vector2(smoothed.X, vertical.Speed ?? smoothed.Y);
        var candidate = plane.Velocity ?? smoothed;
        int cell = LiveLearning.Context(attemptStart, projectedPitch, estimatedZoom);
        PlaneWeight = model.PlaneWeight(cell);
        var velocity = UsingPlaneSpeed ? Vector2.Lerp(old, candidate, PlaneWeight) : smoothed;
        float horizon = (coastMs + age) * .001f;
        Vector2 stop = LiveGeometry.Predict(p, velocity * horizon, sample.Gradient);
        var baseline = UsingPlaneSpeed ? LiveGeometry.Predict(p, smoothed * horizon, sample.Gradient) : stop;
        BaselineStopY = baseline.Y;
        Geometry4Stop = vertical.Speed.HasValue ? LiveGeometry.Predict(p, old * horizon, sample.Gradient) : baseline;
        Geometry5Stop = UsingPlaneSpeed ? LiveGeometry.Predict(p, candidate * horizon, sample.Gradient) : baseline;
        if (eligible) Compare(sample, at, old, candidate, velocity, cell,
            age <= 40 && !sample.Orbit && !sample.PoseUncertain && sample.Features.Length >= 12);
        if (phase == DrivePhase.Steer && Plan != null)
            stop = Plan.Forecast(sample, projectedPitch, at, age, coastMs, stop);
        if (phase is DrivePhase.Acquire or DrivePhase.Recover or DrivePhase.Settle)
        {
            bool recovering = phase == DrivePhase.Recover;
            bool braking = phase != DrivePhase.Acquire;
            if (at - (braking ? brakeAt : start) > 850) return Halt("Map did not settle");
            sparseStable = recovering && sample.ZoomCarry && !sample.Orbit && !sample.PoseUncertain &&
                sample.Features.Length is >= 10 and < 14 && sample.Confidence >= .78f &&
                sample.PlaneTravel >= 7 && stable > 0 && error > Tolerance ? sparseStable + 1 : 0;
            bool sparse = sparseStable >= 6;
            if (stable < (recovering ? 4 : 2) || braking && at - brakeAt < 210 ||
                recovering && !sparse && (sample.Confidence < .72f || sample.Features.Length < 14))
                return new(phase, default, stop, velocity, "");
            if (sparse) SparseRecoveries++;
            if (error <= Tolerance) return new(phase = DrivePhase.Aligned, default, p, default, "");
            if (attempts >= 3 || attempts > 0 && error >= attemptStart.Length() - 3 &&
                !CompressedProgress(attemptStart, sample)) return Halt("Correction limit");
            if (braking && !recovering && brakeVelocity.Length() > 65)
            {
                float observed = 1000 * Vector2.Dot(p - brakePoint, brakeVelocity) / brakeVelocity.LengthSquared();
                coastMs = Math.Clamp(.55f * coastMs + .45f * observed, 45, 130);
            }
            attemptStart = p;
            Plan?.Start(p, at);
            progress = anchor = p;
            progressAt = velocityAt = at;
            smoothed = velocity = default;
            if (sample.Confidence >= .72f && sample.Gradient > 0 && !sample.Reacquired)
                plane.Observe(at, p, sample.Gradient, default);
            if (CompareVertical(sample)) vertical.Observe(at, p.Y, sample.Gradient, 0);
            Geometry4Stop = Geometry5Stop = stop = p;
            BaselineStopY = p.Y;
            phase = DrivePhase.Steer;
            if (!recovering) attempts++;
            change = at - 100;
        }
        Guidance Brake()
        {
            phase = DrivePhase.Settle;
            brakePoint = p;
            brakeAt = at;
            brakeVelocity = velocity;
            stable = 0;
            stick = default;
            return new(phase, stick, stop, velocity, "");
        }
        if (error <= Tolerance || stop.Length() <= 7 || Vector2.Dot(stop, p) <= 0)
            return Brake();
        if (at - progressAt > 460)
        {
            if (progress.Length() - error < 3 && !CompressedProgress(progress, sample))
                return Halt("No progress");
            progressAt = at;
            progress = p;
        }
        // Per-axis response is near quadratic. Aim in the map plane, reducing
        // authority near the center and on subsequent precision passes.
        var aim = Vector2.Lerp(Plan?.Position ?? p, stop, Plan == null ? .65f : .85f);
        aim.Y /= projectedPitch;
        static float Axis(float v) => MathF.CopySign(MathF.Sqrt(Math.Abs(v)), v);
        float power = stop.Length() switch { < 35 => .08f, < 70 => .10f, < 115 => .12f, < 180 => .14f, _ => .16f };
        if (nativeSticks && stop.Length() < 35)
            power = Math.Clamp(stop.Length() / 400, StickAxes.Fine, .08f);
        // At high magnification or on a lone orbit a fast frame step can
        // move the line outside the correspondence search before braking.
        if (highTarget && (sample.Orbit || projectedPitch > .85f ||
            smoothed.Length() > 850 || velocity.Length() > 850))
            power = Math.Min(power, .14f);
        // The measured response is approximately quadratic. Scale cruise
        // velocity, then blend back to the original precision approach.
        float cruise = Math.Clamp((stop.Length() - 70) / 110, 0, 1);
        // Extra cruise speed is available only with a fresh, dense feature
        // field, away from braking, reacquisition and steep upward travel.
        bool boost = speedPercent > 200 && attempts == 1 && !highTarget && !sample.Orbit &&
            sample.Confidence >= .82f && sample.Features.Length >= 20 && age <= 28 &&
            !sample.PoseUncertain && !sample.Reacquired && stop.Length() > 220;
        float speed = Math.Clamp(speedPercent, 50, boost ? 350 : 200) / 100f;
        if (attempts == 1 && !sample.Orbit && sample.Confidence >= .72f &&
            sample.Features.Length >= 14 && age <= 40)
            power *= MathF.Sqrt(1 + cruise * (speed - 1));
        if (attempts > 1) power = Math.Min(power, .10f);
        // Reduce travel between frames before a fragile reference leaves the
        // search region. On a long trip wait for actual motion before boosting.
        bool fragile = sample.Confidence < .72f || sample.Features.Length < 12 ||
            age > 40 || sample.PoseUncertain || sample.Reacquired;
        float screenLimit = 850 + Math.Max(0, speed - 2) * 200;
        if (fragile || smoothed.LengthSquared() > (screenLimit + 50) * (screenLimit + 50))
            cautiousUntil = Math.Max(cautiousUntil, at + 210);
        bool launching = attemptStart.LengthSquared() > 700 * 700 &&
            at - start < 300 && Vector2.DistanceSquared(p, attemptStart) < 24 * 24;
        float cap = fragile ? .12f : at < cautiousUntil || launching ? .14f : boost ? .30f : .23f;
        if (sample.RelativeScale > 1.5f && at - start < 300) cap = Math.Min(cap, .14f);
        SpeedLimit = Math.Min(cap, SpeedLimit + .00055f * Math.Min(50, elapsed));
        power = Math.Min(power, SpeedLimit);
        var direction = Vector2.Normalize(new Vector2(Axis(aim.X), Axis(aim.Y)));
        if (Plan != null)
            power = Plan.LimitPower(direction, power, sample.Gradient, projectedPitch, screenLimit);
        var desired = power * direction;
        if ((at - change >= 65 || stick.Length() > SpeedLimit + .007f) && Vector2.Distance(stick, desired) > .007f)
        {
            change = at;
            stick = desired;
        }
        if (Plan != null)
        {
            Plan.Command(stick, stop, sample.Gradient, projectedPitch, at + age);
            // Release now if the next frame would be farther past the
            // modeled endpoint. Alignment still needs settled video.
            if (Plan.RemainingMs <= Math.Min(12, elapsed / 2) && error < 100 &&
                Vector2.Dot(stick, aim) > 0) return Brake();
            if (sample.ZoomCarry && !sample.PoseUncertain && !sample.Reacquired &&
                age <= 40 && at - change >= 65 && at - progressAt < 455)
                Hint = Plan.Hint(sample, projectedPitch, at);
        }
        return new(phase, stick, stop, velocity, "");
    }
}
