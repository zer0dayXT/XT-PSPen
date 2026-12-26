using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class PerspectiveTests
{
    static MapMotion Tilted(float slope = .55f, float lateral = 0, float speed = 20)
    {
        List<PatchTravel> samples = [];
        for (int i = 1; i <= 4; i++)
        for (int j = 1; j <= 4; j++)
        {
            var p = new Vector2(i, j) / 5;
            float scale = 1 + slope * (p.Y - .5f) + lateral * (p.X - .5f);
            samples.Add(new(p, new(-speed * scale, 0)));
        }
        return new MapMotion(new(-speed, 0), 1, samples.Count) { Patches = samples.ToArray() };
    }

    static PerspectiveExperiment Learned(AccuracyReport scores)
    {
        var experiment = new PerspectiveExperiment(scores);
        for (int i = 0; i < 6; i++) Assert.True(experiment.Grid.Observe(35, Tilted()));
        return experiment;
    }

    [Fact]
    public void TiltGivesMoreTimeToDistantRowsAndLessToForegroundAtThisZoomOnly()
    {
        var grid = Learned(new()).Grid;
        var far = new Vector2(.5f, .12f);
        var near = new Vector2(.5f, .88f);
        Assert.InRange(grid.DurationFactor(35, far), 1.02f, 1.12f);
        Assert.InRange(grid.DurationFactor(35, near), .88f, .98f);
        Assert.InRange(grid.DurationFactor(35, new(.5f)), .995f, 1.005f);
        Assert.Equal(1, grid.DurationFactor(45, far));
        Assert.Equal(grid.DurationFactor(35, far), grid.DurationFactor(39, far));
        Assert.InRange(Math.Abs(grid.DurationFactor(35, new(.5f, .2499f)) -
            grid.DurationFactor(35, new(.5f, .2501f))), 0, .001f);
    }

    [Fact]
    public void PositionAndRelativeRateMatterEvenWithDifferentFrameTimes()
    {
        var a = new PerspectiveGrid();
        var b = new PerspectiveGrid();
        for (int i = 0; i < 3; i++)
        {
            a.Observe(1, Tilted(0, .55f));
            b.Observe(1, Tilted(0, .55f, 40));
        }
        Assert.True(a.DurationFactor(1, new(.1f, .5f)) > a.DurationFactor(1, new(.9f, .5f)));
        Assert.Equal(a.DurationFactor(1, new(.1f, .5f)), b.DurationFactor(1, new(.1f, .5f)), 5);
    }

    [Fact]
    public void UniformSparseStaticAndIncoherentScenesStayNeutral()
    {
        var grid = new PerspectiveGrid();
        Assert.False(grid.Observe(50, new(Vector2.Zero, 1, 200)));
        Assert.False(grid.Observe(50, Tilted(speed: 1)));
        Assert.False(grid.Observe(50, Tilted() with { Scale = 1.12f }));
        Assert.False(grid.Observe(50, Tilted() with { Shift = new(0, 20) }));
        Assert.False(grid.Observe(50, Tilted() with { Patches = Tilted().Patches![..6] }));
        Assert.False(grid.Observe(50, Tilted() with { Patches = Tilted().Patches!
            .Select(p => p with { Position = new(.3f, .2f) }).ToArray() }));
        Assert.True(grid.Observe(50, Tilted(0)));
        Assert.Equal(1, grid.DurationFactor(50, new(.25f, .7f)));
    }

    [Fact]
    public void SameStickAndTargetOnlyDurationChangesAndBaseRateDoesNotLearnCorrectionTwice()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 20;
        var target = new Vector2(.23f, -.3f);
        var unchanged = new TapPan(target, true).Plan(p);
        var response = new PanResponse();
        var pan = new TapPan(target, true);
        var adjusted = pan.Plan(p, response, 1.1f);
        Assert.Equal(unchanged.Stick, adjusted.Stick);
        Assert.Equal(target, pan.Remaining);
        Assert.InRange(Math.Abs(unchanged.Duration * 1.1 - adjusted.Duration), 0, 1.1);
        pan.Observe(new(-target * (240f * adjusted.Duration / unchanged.Duration), 1, 22), 480);
        pan.LearnLanding(adjusted.Duration);
        Assert.InRange(Vector2.Distance(Vector2.One, response.For(p, target)), 0, .002f);
        Assert.Equal(new TapPan(target, false).Plan(p), new TapPan(target, false).Plan(p, null, 1.1f));
    }

    [Fact]
    public void ReadingsRetainMeasuredGradientAndDistanceButNoFrameData()
    {
        Assert.True(new PerspectiveGrid().Observe(22, Tilted(), out var gradient));
        Assert.Equal(.55f, gradient, 4);
        var report = new AccuracyReport();
        for (int i = 1; i <= 122; i++)
            report.Record(new(i, 22, 40, 500, 23, 33, 44, 30, 40, gradient));
        var copy = System.Text.Json.JsonSerializer.Deserialize<AccuracyReport>(
            System.Text.Json.JsonSerializer.Serialize(report))!;
        Assert.Equal(120, copy.Readings.Count);
        Assert.Equal(3, copy.Readings[0].View);
        Assert.Equal(100, copy.Readings[^1].Speed);
        Assert.Equal(5, copy.Readings[^1].Error);
        Assert.Equal(gradient, copy.Readings[^1].Gradient);
    }

    [Fact]
    public void MatchedPairsIgnoreCorrectionWhenBothPlansReachTheHoldLimit()
    {
        var report = new AccuracyReport();
        var e = Learned(report);
        var p = Profile.Assignments();
        p.MapSpeed = 1;
        for (int i = 0; i < 2; i++)
        {
            var trial = e.Begin(PerspectiveMode.Compare, new(.5f, .15f), 35, 630);
            Assert.True(trial.Scored);
            var pan = new TapPan(new(0, -.43f), true);
            pan.Plan(p, perspective: trial.Applied);
            Assert.False(e.CheckDuration(pan).Scored);
            e.Finish(PanOutcome.Settled, 400);
        }
        Assert.Equal(0, report.Pairs);
    }

    [Fact]
    public void CompareUsesRealPairsOnlyAndSeparatesFailures()
    {
        var scores = new AccuracyReport();
        var e = Learned(scores);
        var top = new Vector2(.5f, .15f);
        var first = e.Begin(PerspectiveMode.Compare, top, 35, 500);
        Assert.True(first.Scored);
        e.Finish(PanOutcome.Settled, 40);
        Assert.Equal(0, scores.Pairs);
        e.Begin(PerspectiveMode.Compare, top, 35, 510);
        e.Finish(PanOutcome.Lost);
        Assert.Equal(1, scores.Perspective.Lost + scores.Baseline.Lost);
        var next = e.Begin(PerspectiveMode.Compare, top, 35, 510);
        Assert.NotEqual(first.Corrected, next.Corrected);
        Assert.Equal(1, first.Corrected ? next.Applied : first.Applied);
        e.Finish(PanOutcome.Settled, 12, true);
        Assert.Null(e.Finish(PanOutcome.Settled, 10, true));
        Assert.Equal(1, scores.Pairs);
        var winner = next.Corrected ? scores.Perspective : scores.Baseline;
        Assert.Equal(1, winner.Hits);
        Assert.Equal(1, winner.Wins);
        Assert.Equal(12, winner.ErrorPixels);
        Assert.Equal(12d / 510, winner.RelativeError, 6);
    }

    [Fact]
    public void NoPairAcrossRowsDistancesZoomOrOverrides()
    {
        var scores = new AccuracyReport();
        var e = Learned(scores);
        var top = new Vector2(.5f, .15f);
        void Run(Vector2 position, int zoom, float distance, PerspectiveMode mode = PerspectiveMode.Compare)
        {
            var arm = e.Begin(mode, position, zoom, distance);
            if (mode == PerspectiveMode.Perspective) Assert.True(arm.Corrected);
            if (mode == PerspectiveMode.Baseline) Assert.False(arm.Corrected);
            e.Finish(PanOutcome.Settled, 30);
        }
        Run(top, 35, 500);
        Run(new(.5f, .85f), 35, 500);
        Run(top, 35, 800);
        Run(top, 36, 500);
        Run(top, 35, 500, PerspectiveMode.Perspective);
        Run(top, 35, 500, PerspectiveMode.Baseline);
        Run(top, 80, 500);
        e.ClearPairs();
        Run(top, 35, 500);
        Assert.Equal(0, scores.Pairs);
        Assert.Equal(1, scores.Warmups);
        Assert.Equal(5, scores.Perspective.Attempts + scores.Baseline.Attempts);
    }
}
