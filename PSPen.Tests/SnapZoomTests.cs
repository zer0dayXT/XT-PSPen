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
        p.OfflineMap = false;
        p.MapSpeed = 10;
        p.OldFit = new(10, Control.LeftStick, 0, 0, shift / 1480f, 320);
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(usable, saved.Tuned);
        Assert.Null(saved.OldFit);
        Assert.Equal(usable ? 499 : SnapTravel.LimitMs, saved.SnapDuration(1));
        Assert.Equal(usable, SnapTravel.Measure(saved, Vector2.Zero, new(shift, 0), 2960, 320) != null);
    }

    [Fact]
    public void InterpolatesAcrossZoomAndRestoresEachSpeedAfterRestart()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        p.OfflineMap = false;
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
        Assert.Equal(400, p.SnapDuration(.5f));
        Assert.False(p.Tuned);
        p.TravelFit = new(15, Control.LeftStick, 0, 0, .5f, 120);
        Assert.Equal(120, p.SnapDuration(.5f));
        p.MapSpeed = 10;
        Assert.Equal(400, p.SnapDuration(.5f));
        p.Bindings[Gesture.Hover] = Control.RightStick;
        Assert.False(p.Tuned);
        Assert.Equal(600, p.SnapDuration(.5f));
    }

    [Fact]
    public void CorrectionOnTheOtherSideOfCenterShortensTheNextMove()
    {
        var p = Profile.Assignments();
        p.OfflineMap = false;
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
    [InlineData(-.1f, 0, 5001)]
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
        p.OfflineMap = false;
        var feedback = new SnapFeedback();
        p.Zoom.Enabled = false;
        p.Zoom.Step(Control.R2);
        Assert.Equal(0, p.Zoom.Level);
        feedback.Completed(new(.5f, 0), 300, 0);
        Assert.False(feedback.Correct(p, new(.3f, 0), 500));
        p.Zoom.Enabled = true;
        feedback.Completed(new(.5f, 0), 300, 0);
        Assert.True(feedback.Correct(p, new(.3f, 0), 500));
        Assert.Equal(592, p.SnapDuration(.5f));
        Assert.Equal(900, p.SnapDuration(1.5f));
    }

    [Fact]
    public void LoggedPulseRatiosCanTeachSmallAlignedShortfallsWithoutManualCalibration()
    {
        // The device log had only timings, so model same-axis clicks using
        // the prior 600 ms edge setting and recorded intervals.
        var p = Profile.Assignments();
        p.OfflineMap = false;
        p.MapSpeed = 10;
        p.HoverDelayMs = 1000;
        List<Signal> events = [];
        List<string> traces = [];
        int learned = 0;
        var reader = new AssignmentGestures(p, events.Add, () => learned++, traces.Add);
        var size = new Vector2(1200, 800);
        void Snap(int distance, int time)
        {
            var target = size / 2 + new Vector2(distance, 0);
            reader.Hover(target, time - 60, true, size);
            reader.Hover(target, time, false, size);
            reader.WaitForStick();
            reader.StickReleased(time + events[^1].SnapMs);
        }
        Snap(226, 100);
        Snap(200, 4101);
        Snap(161, 6717);
        Assert.Equal(2, learned);
        // The first two corrections imply 65 pixels in 1252 ms.
        Assert.Equal([452, 800, 3101], events.Where(e => e.SnapMs > 0).Select(e => e.SnapMs));
        Assert.Contains("learned shortfall", traces[^1]);
        Assert.True(p.Tuned);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, -1)]
    [InlineData(-.6f, .8f)]
    public void SameStarAtTabletScaleUsesFullDistanceAndActualPulseTimes(float x, float y)
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var p = profiles.Active;
        p.OfflineMap = false;
        p.MapSpeed = 10;
        p.Zoom.Level = 3;
        var direction = new Vector2(x, y);
        var screen = new Vector2(2960, 1848);
        List<Signal> events = [];
        var reader = new AssignmentGestures(p, events.Add);
        Signal Click(float distance, long time)
        {
            var point = screen / 2 + direction * distance;
            reader.Hover(point / 1.75f, time, true, screen / 1.75f);
            reader.Hover(point / 1.75f, time + 40, false, screen / 1.75f);
            reader.WaitForStick();
            return events[^1];
        }
        // Model the sequence from the tablet log, assuming the same landmark.
        Assert.Equal(251, Click(310, 0).SnapMs);
        reader.StickReleased(340, 252);
        Assert.Equal(389, Click(240, 1500).SnapMs);
        reader.StickReleased(2000, 391);
        var third = Click(150, 3000);
        Assert.Equal(603, third.SnapMs);
        Assert.True(Vector2.Distance(direction * .1f, third.Deflection!.Value) < .00001f);
        reader.StickReleased(3700, 603);
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.True(saved.TravelFit!.ConfirmedRate);
        Assert.Equal(1206, saved.SnapDuration(300f / 1480));
        Assert.Equal(2411, saved.SnapDuration(600f / 1480));
        Assert.Equal(5948, saved.SnapDuration(1));
        Assert.Equal(SnapTravel.ConfirmedLimitMs, saved.SnapDuration(1.2f));
        saved.Zoom.Step(Control.L2);
        Assert.True(saved.SnapDuration(1) <= SnapTravel.LimitMs);

        var longMove = Click(600, 10000);
        Assert.Equal(2411, longMove.SnapMs);
        reader.Begin(screen / 2, 10200, false, screen);
        Assert.True(events[^1].End);
        Assert.False(reader.WaitingForStick);
    }

    [Fact]
    public void ParallelPanAndConflictingRatesCannotEnableLongPulses()
    {
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        feedback.Completed(new(.4f, 0), 500, 0);
        feedback.ObservePan(Vector2.UnitX);
        Assert.False(feedback.Correct(p, new(.3f, 0), 500));
        feedback.Completed(new(.3f, 0), 500, 1100);
        Assert.True(feedback.Correct(p, new(.2f, 0), 1600));
        Assert.False(p.TravelFit!.ConfirmedRate);
        feedback.Completed(new(.2f, 0), 500, 2200);
        feedback.Correct(p, new(.16f, 0), 2700);
        Assert.False(p.TravelFit.ConfirmedRate);
    }

    [Fact]
    public void MotionAwayFromTheSnapStillClearsFeedback()
    {
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        feedback.Completed(new(.4f, 0), 200, 0);
        feedback.ObservePan(Vector2.UnitY);
        Assert.False(feedback.Correct(p, new(.35f, 0), 1200));
        Assert.Equal("pan changed direction", feedback.Status);
    }
}
