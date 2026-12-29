using System.Numerics;

namespace PSPen.Core;

public enum DrivePhase { Acquire, Steer, Recover, Settle, Aligned, Lost }
public readonly record struct Guidance(DrivePhase Phase, Vector2 Stick, Vector2 Stop,
    Vector2 Velocity, string Reason);

// One command stream per target. Times are frame timestamps in uptime ms.
// An inactive or failed stream never coasts on a previous command.
public sealed class SpatialServo(float pitch, int speedPercent = 100)
{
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
    float projectedPitch = Math.Clamp(pitch, .34f, .93f);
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
    void Compare(SpatialSample sample, long at, Vector2 oldVelocity, Vector2 newVelocity)
    {
        if (compareAt >= 0 && at - compareAt >= 70)
        {
            if (at - compareAt <= 100)
            {
                float seconds = (at - compareAt) * .001f;
                float Error(Vector2 v) => Vector2.Distance(sample.Target,
                    LiveGeometry.Predict(comparePoint, v * seconds, compareGradient));
                Geometry4Error += Error(compareOld);
                Geometry5Error += Error(compareNew);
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
        Vector2 p = sample.Target;
        Guidance Halt(string message)
        {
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
            ClearForecasts();
            if (phase is DrivePhase.Steer or DrivePhase.Settle && interruptions < 2)
            {
                interruptions++;
                brakeAt = at;
                stick = default;
                phase = DrivePhase.Recover;
            }
            if (phase != DrivePhase.Recover || at - last > 350 || at - brakeAt > 850)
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
        if (at - start > 15000 || Vector2.Distance(previous, p) > 5 + 1.6f * Math.Min(at - last, 60)) return Halt("Uncertain motion");
        if ((highTarget || sample.MeasuredPitch>0) && sample is { Confidence: >= .7f, Gradient: > 0, PlaneTravel: > 25 } && sample.Features.Length >= 14)
        {
            // Invert the projected horizon slope using the two Sol views
            // measured at ratios .35 and .62. Smooth to avoid stick chatter.
            float measured = sample.MeasuredPitch>0 ? sample.MeasuredPitch : LiveGeometry.Pitch(sample.Gradient);
            projectedPitch += .18f * (measured - projectedPitch);
        }
        stable = Vector2.Distance(previous, p) < 2.2f ? stable + 1 : 0;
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
        var velocity = plane.Velocity ?? smoothed;
        float horizon = (coastMs + age) * .001f;
        Vector2 stop = LiveGeometry.Predict(p, velocity * horizon, sample.Gradient);
        var baseline = UsingPlaneSpeed ? LiveGeometry.Predict(p, smoothed * horizon, sample.Gradient) : stop;
        BaselineStopY = baseline.Y;
        var old = new Vector2(smoothed.X, vertical.Speed ?? smoothed.Y);
        Geometry4Stop = vertical.Speed.HasValue ? LiveGeometry.Predict(p, old * horizon, sample.Gradient) : baseline;
        if (eligible) Compare(sample, at, old, velocity);
        if (phase is DrivePhase.Acquire or DrivePhase.Recover or DrivePhase.Settle)
        {
            bool recovering = phase == DrivePhase.Recover;
            bool braking = phase != DrivePhase.Acquire;
            if (at - (braking ? brakeAt : start) > 850) return Halt("Map did not settle");
            if (stable < (recovering ? 4 : 2) || braking && at - brakeAt < 210 ||
                recovering && (sample.Confidence < .72f || sample.Features.Length < 14))
                return new(phase, default, stop, velocity, "");
            if (error <= Tolerance) return new(phase = DrivePhase.Aligned, default, p, default, "");
            if (attempts >= 3 || attempts > 0 && error >= attemptStart.Length() - 3 &&
                !CompressedProgress(attemptStart, sample)) return Halt("Correction limit");
            if (braking && !recovering && brakeVelocity.Length() > 65)
            {
                float observed = 1000 * Vector2.Dot(p - brakePoint, brakeVelocity) / brakeVelocity.LengthSquared();
                coastMs = Math.Clamp(.55f * coastMs + .45f * observed, 45, 130);
            }
            attemptStart = p;
            progress = anchor = p;
            progressAt = velocityAt = at;
            smoothed = velocity = default;
            if (sample.Confidence >= .72f && sample.Gradient > 0 && !sample.Reacquired)
                plane.Observe(at, p, sample.Gradient, default);
            if (CompareVertical(sample)) vertical.Observe(at, p.Y, sample.Gradient, 0);
            Geometry4Stop = stop = p;
            BaselineStopY = p.Y;
            phase = DrivePhase.Steer;
            if (!recovering) attempts++;
            change = at - 100;
        }
        if (error <= Tolerance || stop.Length() <= 7 || Vector2.Dot(stop, p) <= 0)
        {
            phase = DrivePhase.Settle;
            brakePoint = p;
            brakeAt = at;
            brakeVelocity = velocity;
            stable = 0;
            stick = default;
            return new(phase, stick, stop, velocity, "");
        }
        if (at - progressAt > 460)
        {
            if (progress.Length() - error < 3 && !CompressedProgress(progress, sample))
                return Halt("No progress");
            progressAt = at;
            progress = p;
        }
        // Per-axis response is near quadratic. Aim in the map plane, reducing
        // authority near the center and on subsequent precision passes.
        var aim = Vector2.Lerp(p, stop, .65f);
        aim.Y /= projectedPitch;
        static float Axis(float v) => MathF.CopySign(MathF.Sqrt(Math.Abs(v)), v);
        float power = stop.Length() switch { < 35 => .08f, < 70 => .10f, < 115 => .12f, < 180 => .14f, _ => .16f };
        // At high magnification or on a lone orbit a fast frame step can
        // move the line outside the correspondence search before braking.
        if (highTarget && (sample.Orbit || projectedPitch > .85f ||
            smoothed.Length() > 850 || velocity.Length() > 850))
            power = Math.Min(power, .14f);
        // The measured response is approximately quadratic. Scale cruise
        // velocity, then blend back to the original precision approach.
        float cruise = Math.Clamp((stop.Length() - 70) / 110, 0, 1);
        if (attempts == 1 && !sample.Orbit && sample.Confidence >= .72f &&
            sample.Features.Length >= 14 && age <= 40)
            power *= MathF.Sqrt(1 + cruise * (Math.Clamp(speedPercent, 50, 200) / 100f - 1));
        if (attempts > 1) power = Math.Min(power, .10f);
        var desired = power * Vector2.Normalize(new Vector2(Axis(aim.X), Axis(aim.Y)));
        if (at - change >= 65 && Vector2.Distance(stick, desired) > .007f)
        {
            change = at;
            stick = desired;
        }
        return new(phase, stick, stop, velocity, "");
    }
}
