using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SnapZoomTests
{
    [Theory]
    [InlineData(9, false)]
    [InlineData(84, false)]
    [InlineData(950, true)]
    public void MigratesOnlyUsableTabletSamples(int shift, bool usable)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var p = profiles.Active;
        p.MapSpeed = 10;
        p.OldFit = new(10, Control.LeftStick, 0, 0, shift / 1480f, 320);
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(usable, saved.Tuned);
        Assert.Null(saved.OldFit);
        Assert.Equal(usable ? 499 : 600, saved.SnapDuration(1));
        Assert.Equal(usable, SnapTravel.Measure(saved, Vector2.Zero, new(shift, 0), 2960, 320) != null);
    }

    [Fact]
    public void InterpolatesAcrossZoomAndRestoresEachSpeedAfterRestart()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        p.MapSpeed = 10;
        p.TravelFit = new(10, Control.LeftStick, 0, 0, .5f, 400);
        p.Zoom.Step(Control.R2);
        p.Zoom.Step(Control.R2);
        p.TravelFit = new(10, Control.LeftStick, 0, 0, .5f, 100);
        p.Zoom.Step(Control.R2);
        Assert.Equal(80, p.SnapDuration(.5f));
        p.Zoom.Step(Control.L2);
        p.Zoom.Step(Control.L2);
        p = Profiles.Decode(bank.Encode()).Active;
        Assert.Equal(1, p.Zoom.Level);
        Assert.Equal(200, p.SnapDuration(.5f));
        p.Zoom.Step(Control.L2);
        Assert.Equal(400, p.SnapDuration(.5f));
        p.MapSpeed = 15;
        Assert.Equal(300, p.SnapDuration(.5f));
        p.TravelFit = new(15, Control.LeftStick, 0, 0, .5f, 120);
        Assert.Equal(120, p.SnapDuration(.5f));
        p.MapSpeed = 10;
        Assert.Equal(400, p.SnapDuration(.5f));
        p.Bindings[Gesture.Hover] = Control.RightStick;
        Assert.False(p.Tuned);
        Assert.Equal(300, p.SnapDuration(.5f));
    }

    [Fact]
    public void CorrectionOnTheOtherSideOfCenterShortensTheNextMove()
    {
        var p = Profile.Assignments();
        var events = new List<Signal>();
        int saves = 0;
        var pen = new AssignmentGestures(p, events.Add, () => saves++);
        var size = new Vector2(800, 600);
        var first = new Vector2(600, 300);
        pen.Hover(first, 0, true, size);
        pen.Hover(first, 50, false, size);
        Assert.Equal(300, events[0].SnapMs);
        pen.WaitForStick();
        pen.StickReleased(365);
        var second = new Vector2(350, 300);
        pen.Hover(second, 700, true, size);
        pen.Hover(second, 750, false, size);
        Assert.Equal(1, saves);
        Assert.True(p.Tuned);
        Assert.Equal(63, events[^1].SnapMs);
        Assert.Equal(252, p.SnapDuration(.5f));
    }

    [Theory]
    [InlineData(0, .3f, 500)]
    [InlineData(.48f, 0, 500)]
    [InlineData(-.1f, 0, 80)]
    [InlineData(-.1f, 0, 3000)]
    [InlineData(-1, 0, 500)]
    public void UnrelatedPointsAndMistimedClicksDoNotRetrain(float x, float y, int elapsed)
    {
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        feedback.Completed(new(.5f, 0), 300, 250);
        Assert.False(feedback.Correct(p, new(x, y), 250 + elapsed));
        Assert.False(p.Tuned);
    }

    [Fact]
    public void CanDisableLearningAndNeverApplyAnUnboundedCorrection()
    {
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        p.Zoom.Enabled = false;
        p.Zoom.Step(Control.R2);
        Assert.Equal(0, p.Zoom.Level);
        feedback.Completed(new(.5f, 0), 300, 0);
        Assert.False(feedback.Correct(p, new(.3f, 0), 500));
        p.Zoom.Enabled = true;
        feedback.Completed(new(.5f, 0), 300, 0);
        Assert.True(feedback.Correct(p, new(.3f, 0), 500));
        Assert.Equal(375, p.SnapDuration(.5f));
        Assert.Equal(900, p.SnapDuration(1.5f));
    }
}
