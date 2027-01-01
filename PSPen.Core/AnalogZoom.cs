namespace PSPen.Core;

// One signed axis at a time. Units are fractions of a full sweep per second.
// See camera_lab/geometry10/analog.md for the SM-X930 pressure sweeps.
public sealed class AnalogZoom
{
    static readonly (int Axis, double InMs, double OutMs)[] Sweep =
    [
        (34, 3320, 3540), (35, 3228, 3436), (48, 2235, 2526),
        (64, 1666, 1897), (120, 809, 1046), (255, 485, 726)
    ];

    public static double Rate(int level)
    {
        int sign = Math.Sign(level), value = Math.Abs(level);
        if (value < 34) return 0;
        double At(int i) => 1000 / (sign > 0 ? Sweep[i].InMs : Sweep[i].OutMs);
        for (int i = 1; i < Sweep.Length; i++)
            if (value <= Sweep[i].Axis)
                return sign * (At(i-1) + (At(i)-At(i-1)) *
                    (value - Sweep[i-1].Axis) / (Sweep[i].Axis - Sweep[i-1].Axis));
        return sign * At(Sweep.Length - 1);
    }

    long last = -1, motion;
    int sign;
    double pending, speed;
    ZoomScale scale = ZoomScale.System;
    double EffectiveRate(int level) => Rate(level) / scale.Factor(level);
    public int Level { get; private set; }
    public double Travel { get; private set; }

    void Integrate(long now)
    {
        if (last >= 0)
        {
            double moved = EffectiveRate(Level) * Math.Max(0, now - last) * .001;
            Travel += moved;
            pending -= sign * moved;
        }
        last = now;
    }

    // One point represents 1/100 of a sweep (99 display intervals).
    public void Turn(double points, long now, ZoomScale? range = null)
    {
        if (points == 0) return;
        Integrate(now);
        scale = range is { In: > 0, Out: > 0 } selected ? selected : ZoomScale.System;
        int next = Math.Sign(points);
        double distance = Math.Abs(points) * .01;
        if (next != sign || now - motion >= ZoomHold.IdleMs)
        {
            pending = speed = 0;
            Level = 0;
        }
        else if (now > motion)
        {
            double current = Math.Min(1.2, distance * 1000 / (now - motion));
            speed += .32 * (current - speed);
        }
        sign = next;
        motion = now;
        pending += distance;
    }

    public int Tick(long now)
    {
        Integrate(now);
        if (sign == 0 || now - motion >= ZoomHold.IdleMs) return Stop(now);
        // Follow angular velocity and pay down the initial recognition arc.
        // Leave only a fraction of a frame of quantization error. At speeds
        // below the first moving level use the two adjacent pressures.
        double min = Math.Abs(EffectiveRate(sign * 34));
        if (pending < min * .008) return Level = sign * 33;
        double rate = Math.Min(pending / .016, speed + pending / .090);
        int low = 34, high = scale == ZoomScale.System ? 120 : 255;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (Math.Abs(EffectiveRate(sign * mid)) < rate) low = mid + 1;
            else high = mid;
        }
        return Level = sign * low;
    }

    public int Stop(long now)
    {
        Integrate(now);
        pending = speed = 0;
        sign = 0;
        return Level = 0;
    }
}
