using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class MapMotionTests
{
    const int Width = 320, Height = 200;
    static byte[] Stars(int seed, float scale = 1, int dx = 0, int dy = 0)
    {
        var image = new byte[Width * Height];
        var random = new Random(seed);
        for (int j = 2; j < 8; j++)
        for (int i = 2; i < 10; i++)
        {
            int x = (int)Math.Round((i * Width / 12 + 11 - Width / 2) * scale) + Width / 2 + dx;
            int y = (int)Math.Round((j * Height / 10 + 9 - Height / 2) * scale) + Height / 2 + dy;
            for (int b = -3; b <= 3; b++)
            for (int a = -3; a <= 3; a++)
                image[x + a + (y + b) * Width] = (byte)random.Next(240);
        }
        return image;
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(32, -24, 1)]
    [InlineData(-7, 5, 1.18f)]
    [InlineData(0, 0, .85f)]
    public void RecoversMotionAndScaleWithOutliers(int dx, int dy, float scale)
    {
        var next = Stars(1, scale, dx, dy);
        Array.Clear(next, 0, Width * 32);
        var result = MapMotion.Compare(Stars(1), next, Width, Height);
        Assert.NotNull(result);
        // Integer star centers round independently on the two axes.
        Assert.InRange(Vector2.Distance(new(dx, dy), result.Value.Shift), 0, MathF.Sqrt(.5f));
        Assert.InRange(Math.Abs(scale - result.Value.Scale), 0, .01f);
    }

    [Fact]
    public void TapPanUsesFrameDisplacementInsteadOfAssumingTheCommandSucceeded()
    {
        var profile = Profile.Assignments();
        profile.MapSpeed = 10;
        var pan = new TapPan(new Vector2(48, -32) * (2f / Width), true);
        var before = Stars(71);
        var midway = Stars(71, 1, -30, 20);
        var end = Stars(71, 1, -48, 32);
        pan.Plan(profile);
        pan.UpdateHold(MapMotion.Compare(before, midway, Width, Height)!.Value, Width, 300);
        Assert.False(pan.Centered);
        Assert.False(pan.WithinReticle);
        pan.Observe(MapMotion.Compare(midway, end, Width, Height)!.Value, Width);
        Assert.True(pan.Centered);
    }

    [Theory]
    [InlineData(-25, 16)]
    [InlineData(28, -5)]
    [InlineData(0, -30)]
    public void PanUsesOneReferenceDespiteBlurAndFixedGameOverlays(int dx, int dy)
    {
        var start = Stars(1);
        var after = Stars(1, 1, dx, dy);
        var hud = Stars(3);
        for (int i = 0; i < start.Length; i++)
        {
            if (i % Width < Width * .79 && i / Width < Height * .76) continue;
            start[i] = after[i] = hud[i];
        }
        var reference = new PanReference(start);
        Assert.False(reference.Settled(reference.Measure(start, Width), 130));
        Assert.False(reference.Settled(reference.Measure(new byte[start.Length], Width), 500));
        var sample = reference.Measure(after, Width);
        Assert.NotNull(sample);
        Assert.InRange(Vector2.Distance(new(dx, dy), sample.Value.Shift), 0, .001f);
        Assert.False(reference.Settled(sample, 900));
        Assert.True(reference.Settled(reference.Measure(after, Width), 1300));
        Assert.Null(reference.Measure(Stars(23), Width));
    }

    [Fact]
    public void SlowCameraCanFallOutsideThePredictedSearchAfterZoom()
    {
        var reference = new PanReference(Stars(42));
        var sample = reference.Measure(Stars(42, 1, -6, 3), Width, new(-.8f, .4f));
        Assert.NotNull(sample);
        Assert.InRange(Vector2.Distance(new(-6, 3), sample.Value.Shift), 0, .001f);
    }

    [Fact]
    public void PredictionOvershootDoesNotLeaveABlindGapBetweenSearchWindows()
    {
        var before = Stars(17);
        var after = new byte[before.Length];
        for (int y = 0; y < Height; y++)
            Array.Copy(before, y * Width, after, y * Width + 85, Width - 85);
        var reference = new PanReference(before, new(-1, 0));
        var sample = reference.Measure(after, Width, new(1.1f, 0));
        Assert.NotNull(sample);
        Assert.Equal(85, sample.Value.Shift.X, 3);
        Assert.False(reference.Settled(sample, 420));
        Assert.True(reference.Settled(reference.Measure(after, Width, new(1.1f, 0)), 800));
    }

    [Fact]
    public void MovingObjectsOutvoteStationaryTutorialTextWhenPanning()
    {
        var start = Stars(3);
        var end = Stars(3, 1, -8, 6);
        // Most features are fixed. A narrow band of stars still follows
        // the intended camera line, spread across the map.
        Array.Copy(start, Width * 70, end, Width * 70, start.Length - Width * 70);
        var sample = new PanReference(start, new(.4f, -.3f)).Measure(end, Width);
        Assert.NotNull(sample);
        Assert.InRange(Vector2.Distance(new(-8, 6), sample.Value.Shift), 0, .001f);
    }

    [Fact]
    public void TiltedMapFavorsMotionAtTheTappedDepth()
    {
        var start = Stars(11);
        var end = new byte[start.Length];
        for (int y = 0; y < Height; y++)
        {
            int dx = y < Height / 2 ? 18 : 22;
            Array.Copy(start, y * Width, end, y * Width + dx, Width - dx);
        }
        var far = new PanReference(start, new(0, -.3f)).Measure(end, Width);
        var near = new PanReference(start, new(0, .3f)).Measure(end, Width);
        Assert.NotNull(far);
        Assert.NotNull(near);
        Assert.InRange(far.Value.Shift.X, 17.99f, 19.5f);
        Assert.InRange(near.Value.Shift.X, 20.5f, 22.01f);
        var grid = new PerspectiveGrid();
        Assert.True(grid.Observe(50, near.Value));
        Assert.True(grid.DurationFactor(50, new(.5f, .2f)) > grid.DurationFactor(50, new(.5f, .8f)));
    }

    [Fact]
    public void RejectsBlankUnrelatedAndResizedFrames()
    {
        var baseline = Stars(1);
        Assert.Null(MapMotion.Compare(baseline, new byte[baseline.Length], Width, Height));
        Assert.Null(MapMotion.Compare(baseline, Stars(23), Width, Height));
        Assert.Null(MapMotion.Compare(baseline, [], Width, Height));
    }

    [Fact]
    public void RelativeScaleCorrectsZoomAndOnlyTheActiveTriggerTiming()
    {
        var p = Profile.Assignments();
        p.Dial.SetEstimate(p.Zoom, 60);
        Assert.True(p.Camera.LearnScale(p, 50, Math.Exp(.2)));
        p.Dial.SetEstimate(p.Zoom, 70);
        Assert.False(p.Camera.LearnScale(p, 60, .90));
        Assert.True(p.Camera.LearnScale(p, 60, Math.Exp(.16)));
        Assert.Equal(68, p.Dial.Percent);
        Assert.Equal(18, p.Zoom.Level);
        Assert.True(p.Dial.InMs > 3000);
        Assert.Equal(3000, p.Dial.OutMs);
    }

    [Fact]
    public void QualifiedObservationsRefineStartupAndSurviveRestart()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var p = profiles.Active;
        p.OfflineMap = false;
        var dir = Vector2.UnitX;
        Assert.False(CameraStats.LearnPan(p, dir, -dir, 500));
        Assert.False(CameraStats.LearnPan(p, dir, dir * .01f, 500));
        Assert.True(CameraStats.LearnPan(p, dir, dir * .25f, 300));
        Assert.True(CameraStats.LearnPan(p, dir, dir * .5f, 550));
        p.Camera.ObserveLatency(100);
        p.Camera.ObserveLatency(200);
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(150, saved.Camera.LatencyMs);
        Assert.Equal(50, saved.Camera.JitterMs);
        Assert.Equal(50, saved.TravelFit!.StartupMs);
        Assert.Equal(450, saved.SnapDuration(.4f));
        saved.Zoom.Step(Control.L2);
        Assert.Null(saved.TravelFit);
    }
}
