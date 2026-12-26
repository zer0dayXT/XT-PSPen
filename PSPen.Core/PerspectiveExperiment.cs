using System.Numerics;

namespace PSPen.Core;

public enum PerspectiveMode { Compare, Perspective, Baseline }
public enum PanOutcome { Settled, Lost, Interrupted }

public sealed class AccuracyTotals
{
    public int Attempts { get; set; }
    public int Lost { get; set; }
    public int Interrupted { get; set; }
    public int Hits { get; set; }
    public int Wins { get; set; }
    public double ErrorPixels { get; set; }
    public double RelativeError { get; set; }

    internal void Add(Landing result, Landing other)
    {
        ErrorPixels += result.Error;
        RelativeError += result.Fraction;
        if (result.Hit) Hits++;
        if (result.Fraction < other.Fraction) Wins++;
    }
}

// Keep a bounded, numeric history of settled moves. Images, pending pairs
// and the learned controller state never enter the saved report.
public sealed class AccuracyReport
{
    public int Warmups { get; set; }
    public int Pairs { get; set; }
    public AccuracyTotals Baseline { get; set; } = new();
    public AccuracyTotals Perspective { get; set; } = new();
    public List<PanReading> Readings { get; set; } = [];
    public void Record(PanReading reading)
    {
        Readings.Add(reading);
        if (Readings.Count > 120) Readings.RemoveRange(0, Readings.Count - 120);
    }
}

public sealed record PanReading(int View, int Zoom, int Stick, int HeldMs, int Matches,
    float TargetX, float TargetY, float TravelX, float TravelY, float? Gradient)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public float Speed => MathF.Sqrt(TravelX * TravelX + TravelY * TravelY) * 1000 / Math.Max(1, HeldMs);
    [System.Text.Json.Serialization.JsonIgnore]
    public float Error => Vector2.Distance(new(TargetX, TargetY), new(TravelX, TravelY));
}

internal readonly record struct Landing(float Error, float Fraction, bool Hit);
public readonly record struct PanTrial(Vector2 Position, int Zoom, float Distance, float Factor,
    bool Corrected, bool Scored)
{
    public float Applied => Corrected ? Factor : 1;
    public string Name => Corrected ? "P2" : "改善";
}

public sealed class PerspectiveExperiment(AccuracyReport report)
{
    public PerspectiveGrid Grid { get; } = new();
    readonly List<(PanTrial Trial, Landing Result)> pending = [];
    PanTrial? active;
    int pairIndex = -1;

    public void ClearPairs() => pending.Clear();

    public PanTrial CheckDuration(TapPan pan)
    {
        var trial = active ?? throw new InvalidOperationException("No active trial.");
        if (trial.Scored && pan.DurationAt(1) == pan.DurationAt(trial.Factor))
        {
            trial = trial with { Scored = false };
            active = trial;
            report.Warmups++;
        }
        return trial;
    }

    static int Row(float y) => y < .38f ? 0 : y > .62f ? 2 : 1;

    public PanTrial Begin(PerspectiveMode mode, Vector2 position, int zoom, float distancePx)
    {
        if (active.HasValue) throw new InvalidOperationException("Finish the previous trial first.");
        float factor = Grid.DurationFactor(zoom, position);
        bool eligible = distancePx >= 50 && Math.Abs(factor - 1) >= .005f;
        bool score = mode == PerspectiveMode.Compare && eligible;
        pairIndex = -1;
        bool corrected = mode == PerspectiveMode.Perspective && eligible;
        if (score)
        {
            // Randomize the first of a pair. Only a subsequent comparable
            // tap can complete it. No extra stick commands are generated.
            pairIndex = pending.FindLastIndex(item =>
                item.Trial.Zoom == zoom && Row(item.Trial.Position.Y) == Row(position.Y) &&
                Vector2.DistanceSquared(item.Trial.Position, position) <= .2f * .2f &&
                Math.Max(item.Trial.Distance, distancePx) <= 1.25f * Math.Min(item.Trial.Distance, distancePx));
            corrected = pairIndex < 0 ? Random.Shared.Next(2) == 1 : !pending[pairIndex].Trial.Corrected;
        }
        else if (mode == PerspectiveMode.Compare) report.Warmups++;
        var trial = new PanTrial(position, zoom, distancePx, factor, corrected, score);
        active = trial;
        return trial;
    }

    public PanTrial? Finish(PanOutcome outcome, float errorPx = 0, bool hit = false)
    {
        if (active is not { } trial) return null;
        active = null;
        if (!trial.Scored) return trial;
        var totals = trial.Corrected ? report.Perspective : report.Baseline;
        totals.Attempts++;
        if (outcome != PanOutcome.Settled)
        {
            if (outcome == PanOutcome.Lost) totals.Lost++;
            else totals.Interrupted++;
            return trial;
        }
        var current = new Landing(errorPx, errorPx / trial.Distance, hit);
        if (pairIndex < 0)
        {
            if (pending.Count == 40) pending.RemoveAt(0);
            pending.Add((trial, current));
        }
        else
        {
            var other = pending[pairIndex].Result;
            pending.RemoveAt(pairIndex);
            totals.Add(current, other);
            (trial.Corrected ? report.Baseline : report.Perspective).Add(other, current);
            report.Pairs++;
        }
        return trial;
    }
}
