using System.Numerics;

namespace PSPen.Core;

public enum DrivePhase { Acquire, Steer, Recover, Settle, Aligned, Lost }
public readonly record struct Guidance(DrivePhase Phase, Vector2 Stick, Vector2 Stop,
    Vector2 Velocity, string Reason);

// One command stream per target. Times are frame timestamps in uptime ms.
// An inactive or failed stream never coasts on a previous command.
public sealed class SpatialServo(float pitch)
{
    public const int GapLimit = 135;
    const float Tolerance = 9;
    // Median equivalent travel after the rendered stick returned to neutral
    // across ten paired stick / planet traces. Add actual frame age below.
    float coastMs = 77;
    long last = -1, start, change, velocityAt, progressAt, brakeAt;
    int attempts, stable, interruptions;
    float previousError = float.PositiveInfinity;
    Vector2 velocity, anchor, previous, progress, stick, brakePoint, brakeVelocity;
    DrivePhase phase;
    string reason = "";

    public Guidance Update(SpatialSample sample, long at, int age)
    {
        Vector2 p = sample.Target;
        Guidance Halt(string message)
        {
            reason = message;
            phase = DrivePhase.Lost;
            return new(phase, default, p, default, reason);
        }

        if (phase is DrivePhase.Lost or DrivePhase.Aligned) return new(phase, default, p, default, reason);
        if (age < 0 || age > 100 || last >= 0 && (at <= last || at - last > GapLimit)) return Halt("Video gap");
        if (!sample.Reliable || sample.Features.Length < 7)
        {
            if (phase == DrivePhase.Steer && interruptions < 2)
            {
                interruptions++;
                brakeAt = at;
                stick = default;
                phase = DrivePhase.Recover;
            }
            if (phase != DrivePhase.Recover) return Halt("Weak map features");
            stable = 0;
            return new(phase, default, previous, default, "Waiting for map");
        }
        if (last < 0)
        {
            start = velocityAt = last = at;
            previous = anchor = p;
            return new(phase, default, p, default, "");
        }
        if (at - start > 15000 || Vector2.Distance(previous, p) > 5 + 1.6f * (at - last)) return Halt("Uncertain motion");
        stable = Vector2.Distance(previous, p) < 2.2f ? stable + 1 : 0;
        previous = p;
        last = at;
        if (at - velocityAt >= 38)
        {
            var v = (p - anchor) * (1000f / (at - velocityAt));
            velocity = Vector2.Lerp(velocity, v, .72f);
            anchor = p;
            velocityAt = at;
        }
        float error = p.Length();
        Vector2 stop = p + velocity * ((coastMs + age) * .001f);
        if (phase is DrivePhase.Acquire or DrivePhase.Recover or DrivePhase.Settle)
        {
            bool recovering = phase == DrivePhase.Recover;
            bool braking = phase != DrivePhase.Acquire;
            if (at - (braking ? brakeAt : start) > 850) return Halt("Map did not settle");
            if (stable < (recovering ? 4 : 2) || braking && at - brakeAt < 210 ||
                recovering && (sample.Confidence < .72f || sample.Features.Length < 14))
                return new(phase, default, stop, velocity, "");
            if (error <= Tolerance) return new(phase = DrivePhase.Aligned, default, p, default, "");
            if (attempts >= 3 || error >= previousError - 3) return Halt("Correction limit");
            if (braking && !recovering && brakeVelocity.Length() > 65)
            {
                float observed = 1000 * Vector2.Dot(p - brakePoint, brakeVelocity) / brakeVelocity.LengthSquared();
                coastMs = Math.Clamp(.55f * coastMs + .45f * observed, 45, 130);
            }
            previousError = error;
            progress = anchor = p;
            progressAt = velocityAt = at;
            velocity = default;
            stop = p;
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
            if (progress.Length() - error < 3) return Halt("No progress");
            progressAt = at;
            progress = p;
        }
        // Per-axis response is near quadratic. Aim in the map plane, reducing
        // authority near the center and on subsequent precision passes.
        var aim = Vector2.Lerp(p, stop, .65f);
        aim.Y /= Math.Clamp(pitch, .34f, .93f);
        static float Axis(float v) => MathF.CopySign(MathF.Sqrt(Math.Abs(v)), v);
        float power = stop.Length() switch { < 35 => .08f, < 70 => .10f, < 115 => .12f, < 180 => .14f, _ => .16f };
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
