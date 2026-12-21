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
        var first = pan.Next(profile);
        pan.Observe(MapMotion.Compare(before, midway, Width, Height)!.Value, Width);
        Assert.False(pan.Centered);
        Assert.True(pan.Refine());
        var correction = pan.Next(profile);
        Assert.True(correction.Duration < first.Duration);
        pan.Observe(MapMotion.Compare(midway, end, Width, Height)!.Value, Width);
        Assert.True(pan.Centered);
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
