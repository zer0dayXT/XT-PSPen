namespace PSPen.Core;

public enum RateSource { Model, Measured, Interpolated, Projected }

// Use half-widths per second to retain the same timing at other resolutions.
public readonly record struct CameraRate(double UnitsPerSecond, RateSource Source)
{
    public double PixelsPerSecond(int width) => UnitsPerSecond * width / 2;
    public double Milliseconds(double distance) => distance * 1000 / UnitsPerSecond;
    public int Duration(double distance) => (int)Math.Clamp(Math.Round(Milliseconds(distance)),
        SnapTravel.MinimumMs, SnapTravel.ConfirmedLimitMs);
}

public sealed record CameraSample(Control Stick, int Zoom, int Speed, double UnitsPerSecond)
{
    public DirectionalAim? Aim { get; init; }
}
public readonly record struct CameraDrive(double StickPercent, CameraRate Rate, bool Limited);

public sealed class CameraMap
{
    // The old relative zoom counter and inferred click corrections are
    // deliberately not training data. Only an explicit Tune snap save adds a row.
    public List<CameraSample> Samples { get; set; } = [];
    public int ZoomRatioPercent { get; set; } = 100;
    CameraRate[,]? rates;
    (Control Stick, int BaseMs, int Ratio) key;

    public void Record(int zoom, SnapTravel motion, DirectionalAim? aim = null)
    {
        if (zoom is < 1 or > 100 || motion.Speed is < 1 or > 100 || !motion.Reliable ||
            !Calibration.IsStick(motion.Stick) || !float.IsFinite(motion.Far))
            throw new ArgumentException("Expected a valid landmark measurement.");
        int index = Samples.FindIndex(s => s.Zoom == zoom && s.Speed == motion.Speed && s.Stick == motion.Stick);
        var sample = new CameraSample(motion.Stick, zoom, motion.Speed, motion.Far * 1000.0 / motion.FarMs)
        {
            Aim = aim ?? (index < 0 ? null : Samples[index].Aim)
        };
        // Keep the first calibration zoom stable when a cell is remeasured.
        if (index < 0) Samples.Add(sample);
        else Samples[index] = sample;
        rates = null;
    }

    // Reuse relative axis response at nearby settings. The existing camera
    // grid still supplies the horizontal rate at the actual stick strength.
    public CameraSample? AimFor(Profile p)
    {
        if (!p.UsingMap) return null;
        var stick = p.Bindings[Gesture.Hover];
        double strength = p.Drive.StickPercent;
        return Samples.Where(s => s.Stick == stick && s.Speed is >= 1 and <= 100 &&
            s.Zoom is >= 1 and <= 100 && s.Aim?.Usable(p) == true)
            .MinBy(s => Math.Pow((s.Zoom - p.CurrentDial.Percent) / 50d, 2) +
                Math.Pow(Math.Log2(s.Speed / strength), 2));
    }

    // The slider selects a screen speed at the first calibration zoom. Find
    // the constant deflection producing that same speed at the current zoom.
    // Search all segments because noisy measurements need not be monotonic.
    public CameraDrive Plan(Control stick, int zoom, int slider, int baseMs)
    {
        zoom = Math.Clamp(zoom, 1, 100);
        slider = Math.Clamp(slider, 1, 100);
        int reference = Samples.FirstOrDefault(s => s.Stick == stick)?.Zoom ?? 1;
        var target = Lookup(stick, reference, slider, baseMs);
        var active = rates![zoom, slider];
        if (Math.Abs(active.UnitsPerSecond - target.UnitsPerSecond) < 1e-9)
            return new(slider, active, false);

        var best = new CameraDrive(slider, active, true);
        double error = Math.Abs(active.UnitsPerSecond - target.UnitsPerSecond);
        for (int i = 1; i <= 100; i++)
        {
            var a = rates[zoom, i];
            double miss = Math.Abs(target.UnitsPerSecond - a.UnitsPerSecond);
            if (miss < error)
            {
                best = new(i, a, miss > 1e-9);
                error = miss;
            }
            if (i == 100) break;
            var b = rates[zoom, i + 1];
            if (a.UnitsPerSecond == b.UnitsPerSecond) continue;
            double t = (target.UnitsPerSecond - a.UnitsPerSecond) / (b.UnitsPerSecond - a.UnitsPerSecond);
            if (t <= 0 || t >= 1) continue;
            if (!best.Limited && Math.Abs(i + t - slider) >= Math.Abs(best.StickPercent - slider)) continue;
            var source = a.Source == RateSource.Model ? RateSource.Model :
                a.Source == RateSource.Projected || b.Source == RateSource.Projected
                    ? RateSource.Projected : RateSource.Interpolated;
            best = new(i + t, new(target.UnitsPerSecond, source), false);
            error = 0;
        }
        return best;
    }

    public CameraRate Lookup(Control stick, int zoom, int speed, int baseMs)
    {
        var current = (stick, Math.Max(1, baseMs), Math.Clamp(ZoomRatioPercent, 25, 400));
        if (rates == null || key != current)
        {
            key = current;
            rates = Build();
        }
        return rates[Math.Clamp(zoom, 1, 100), Math.Clamp(speed, 1, 100)];
    }

    CameraRate[,] Build()
    {
        var table = new CameraRate[101, 101];
        var rows = Samples.Where(s => s.Stick == key.Stick && s.Zoom is >= 1 and <= 100 &&
            s.Speed is >= 1 and <= 100 && double.IsFinite(s.UnitsPerSecond) && s.UnitsPerSecond > 0)
            .GroupBy(s => s.Speed).OrderBy(g => g.Key).ToArray();
        // Full-stick edge time sets the baseline. Interpolate the logarithm
        // of the ratio to that baseline, preserving positive rates and exact
        // anchors. A single measured speed projects proportionally to others.
        double Baseline(int z, int s) => 1000.0 / key.BaseMs * s / 100 *
            Math.Pow(key.Ratio / 100.0, (z - 1) / 99.0);
        foreach (var row in rows)
        {
            var points = row.OrderBy(s => s.Zoom).ToArray();
            int i = 0;
            for (int z = 1; z <= 100; z++)
            {
                while (i + 1 < points.Length && points[i + 1].Zoom <= z) i++;
                var a = points[i];
                var b = points[Math.Min(i + 1, points.Length - 1)];
                if (a.Zoom == z) table[z, row.Key] = new(a.UnitsPerSecond, RateSource.Measured);
                else if (z < a.Zoom || a.Zoom == b.Zoom)
                    table[z, row.Key] = new(a.UnitsPerSecond * Baseline(z, row.Key) / Baseline(a.Zoom, row.Key), RateSource.Projected);
                else
                    table[z, row.Key] = new(a.UnitsPerSecond * Math.Pow(b.UnitsPerSecond / a.UnitsPerSecond,
                        (z - a.Zoom) / (double)(b.Zoom - a.Zoom)), RateSource.Interpolated);
            }
        }
        for (int s = 1; s <= 100; s++)
        {
            int low = rows.LastOrDefault(r => r.Key <= s)?.Key ?? 0;
            int high = rows.FirstOrDefault(r => r.Key >= s)?.Key ?? 0;
            if (low == s) continue;
            for (int z = 1; z <= 100; z++)
            {
                if (rows.Length == 0) table[z, s] = new(Baseline(z, s), RateSource.Model);
                else if (low == 0 || high == 0)
                {
                    int nearest = Math.Max(low, high);
                    table[z, s] = new(table[z, nearest].UnitsPerSecond * s / nearest, RateSource.Projected);
                }
                else
                {
                    var a = table[z, low];
                    var b = table[z, high];
                    double weight = Math.Log((double)s / low) / Math.Log((double)high / low);
                    var source = a.Source == RateSource.Projected || b.Source == RateSource.Projected
                        ? RateSource.Projected : RateSource.Interpolated;
                    table[z, s] = new(a.UnitsPerSecond * Math.Pow(b.UnitsPerSecond / a.UnitsPerSecond, weight), source);
                }
            }
        }
        return table;
    }
}
