using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SnapAimTests
{
    [Theory]
    [InlineData(0, 8)]
    [InlineData(45, -8)]
    [InlineData(90, 8)]
    [InlineData(135, -8)]
    [InlineData(225, 8)]
    [InlineData(315, -8)]
    public void RepeatedSameStarCorrectionsReduceAngularError(float heading, float error)
    {
        // Keep all three test clicks outside the center stop zone.
        var target = Rotate(Vector2.UnitX, heading) * .5f;
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        float miss = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            var aim = p.TravelFit?.Aim ?? default;
            var sent = aim.Apply(target);
            Assert.Equal(target.Length(), sent.Length(), 5);
            var residual = target - Rotate(sent, error);
            Assert.True(residual.Length() < miss);
            miss = residual.Length();
            feedback.Completed(target, 300, 0);
            Assert.True(feedback.Correct(p, residual, 700), feedback.Status);
            Assert.Contains("sideways", feedback.Status);
        }
        Assert.InRange(Math.Abs(p.TravelFit!.Aim.Degrees(target) + error), 0, 1);
        Assert.Equal(0f, p.TravelFit.Aim.Degrees(Rotate(target, 90)), 4);
    }

    static Vector2 Rotate(Vector2 v, float degrees) =>
        Vector2.Transform(v, Matrix3x2.CreateRotation(degrees * MathF.PI / 180));

    [Fact]
    public void SidewaysMissLearnsAndPersistsByZoomWithoutChangingManualPan()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        p.OfflineMap = false;
        p.MapSpeed = 10;
        p.PanOnlyWhileMoving = false;
        var feedback = new SnapFeedback();
        feedback.Completed(new(.4f, 0), 480, 0);
        Assert.True(feedback.Correct(p, new(0, .06f), 500));
        p = Profiles.Decode(bank.Encode()).Active;
        Assert.InRange(p.TravelFit!.Aim.Degrees(Vector2.UnitX), 3.9f, 4f);
        p.Zoom.Step(Control.R2);
        Assert.Null(p.TravelFit);
        p.Zoom.Step(Control.L2);
        var events = new List<Signal>();
        var pen = new AssignmentGestures(p, events.Add);
        var target = new Vector2(700, 300);
        var screen = new Vector2(1000, 600);
        pen.Hover(target, 0, false, screen);
        pen.Advance(1500);
        Assert.Equal(0, events[0].Deflection!.Value.Y);
        pen.Hover(target, 1600, true, screen);
        pen.Hover(target, 1660, false, screen);
        var stick = events[^1].Deflection!.Value;
        Assert.True(stick.X > 0 && stick.Y > 0);
        Assert.Equal(.1f, stick.Length(), 5);
        pen.Cancel();
        p.Zoom.Enabled = false;
        pen.Hover(target, 2000, true, screen);
        pen.Hover(target, 2060, false, screen);
        Assert.Equal(0, events[^1].Deflection!.Value.Y);
    }

    [Fact]
    public void InterveningPanAndUnrelatedTargetCannotSteer()
    {
        var p = Profile.Assignments();
        var feedback = new SnapFeedback();
        feedback.Completed(new(.4f, 0), 240, 0);
        feedback.ObservePan(Vector2.UnitX);
        Assert.False(feedback.Correct(p, new(0, .06f), 500));
        feedback.Completed(new(.4f, 0), 240, 700);
        Assert.False(feedback.Correct(p, new(0, .4f), 1100));
        Assert.Null(p.TravelFit);
    }

    [Fact]
    public void RepeatedObservationsCannotTurnMoreThanTwelveDegrees()
    {
        var aim = new SnapAim();
        for (int i = 0; i < 30; i++) aim = aim.Learn(Vector2.UnitX, 20);
        Assert.Equal(-12, aim.Degrees(Vector2.UnitX));
        Assert.Equal(0, aim.Degrees(Vector2.UnitY));
    }

    [Fact]
    public void SaturatedTimingDoesNotTurnEveryDistanceIntoTheSamePulse()
    {
        var p = Profile.Assignments();
        p.OfflineMap = false;
        p.TravelFit = new(p.MapSpeed, Control.LeftStick, 0, 0, 1, 15000);
        Assert.Equal(288, p.SnapDuration(.12f));
        Assert.Equal(624, p.SnapDuration(.26f));
        Assert.Equal(900, p.SnapDuration(.55f));
        var feedback = new SnapFeedback();
        feedback.Completed(new(.55f, 0), 900, 0);
        Assert.False(feedback.Correct(p, new(.42f, 0), 600));
        Assert.Contains("unchanged", feedback.Status);
        Assert.Equal(288, p.SnapDuration(.12f));
        Assert.Equal(624, p.SnapDuration(.26f));
    }
}
