using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class ZoomContinuityTests
{
    static LivePitch Measured()
    {
        var pitch = new LivePitch();
        foreach (long at in new long[] { 0, 240 })
        {
            pitch.Observe(.35f, at);
            pitch.Scale.Observe([160, 300, 490, 670], at);
        }
        return pitch;
    }

    [Fact]
    public void TriggerTravelPreservesPitchAndDoesNotInventAVisualMatch()
    {
        var pose = Measured();
        pose.Scale.AdvanceZoom(300, 15, .35f, .02f);
        Assert.True(pose.Scale.Projected);
        Assert.False(pose.Scale.Recognized);
        Assert.Equal(.35f, pose.Recent(400));
        Assert.Equal(MathF.Exp(.3f), pose.Scale.Recent(400), 4);
        pose.Scale.AdvanceZoom(500, -15, .35f, .02f);
        Assert.Equal(1, pose.Scale.Recent(500), 4);
        pose.TiltChanged();
        Assert.Null(pose.Recent(510));
        Assert.Equal(0, pose.Scale.Recent(510));
        Assert.False(pose.Scale.Projected);
    }

    [Fact]
    public void TwoFreshFramesReplaceTheProjectedScale()
    {
        var scale = Measured().Scale;
        scale.AdvanceZoom(260, 3, .35f);
        scale.Observe([320, 600, 980, 1340], 500);
        Assert.True(scale.Projected);
        Assert.InRange(scale.Recent(510), 1.09f, 1.12f);
        scale.Observe([320, 600, 980, 1340], 740);
        Assert.False(scale.Projected);
        Assert.True(scale.Recognized);
        Assert.Equal(2, scale.Recent(750), 4);
    }

    [Fact]
    public void CommandsDoNotFabricateOrRefreshUnobservedGeometry()
    {
        var scale = new OrbitScale();
        scale.AdvanceZoom(100, 25, .35f);
        Assert.False(scale.Projected);
        Assert.Equal(0, scale.Recent(200));
        scale = Measured().Scale;
        scale.AdvanceZoom(28000, 99, .98f);
        Assert.InRange(scale.Recent(29000), 3.99f, 4.01f);
        scale.AdvanceZoom(31000, 4, .98f);
        Assert.False(scale.Projected);
        Assert.Equal(0, scale.Recent(31000));
    }
}
