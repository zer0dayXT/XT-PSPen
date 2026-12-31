using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class ZoomContinuityTests
{
    static SpatialSample Point(float x, int n = 30) => new(new(x, 0), new Vector2[n], .93f, 0, 1, 1)
        { ZoomCarry = true, RelativeScale = .65f, Gradient = .00105f, MeasuredPitch = .34f, PlaneTravel = 11 };

    static (SpatialServo Servo, Guidance Last) Moving()
    {
        var servo = new SpatialServo(.34f, 100, estimatedZoom: 17, modelFirst: true, shadowRecovery: true);
        Guidance last = default;
        for (int t = 0; t <= 320; t += 16)
            last = servo.Update(Point(550 - .4f * Math.Max(0, t - 112)), t, 7);
        Assert.NotNull(servo.Hint);
        Assert.Equal(DrivePhase.Steer, last.Phase);
        return (servo, last);
    }

    [Fact]
    public void OneInterruptedMoveUsesSameCommandAndHasAFixedDeadline()
    {
        var (servo, last) = Moving();
        var hint = servo.Hint!;
        var missing = Point(0, 0) with { Confidence = 0 };
        for (int t = 336; t <= 1200; t += 16)
        {
            var drive = servo.Update(missing, t, 7);
            Assert.NotEqual(DrivePhase.Aligned, drive.Phase);
            if (t + 7 < hint.At + hint.HoldMs)
            {
                Assert.True(servo.Predicting);
                Assert.Equal(last.Stick, drive.Stick);
                Assert.InRange(drive.Stop.X, 250, 467);
            }
            else Assert.Equal(Vector2.Zero, drive.Stick);
        }
        Assert.Equal(1, servo.Bridges);
        Assert.Null(hint.Predict(1200));
    }

    [Fact]
    public void DeadlineReleasesEvenWhenTheNextFrameIsLate()
    {
        var (servo, _) = Moving();
        var hint = servo.Hint!;
        long deadline = hint.At + hint.HoldMs;
        for (int t = 336; t + 7 < deadline; t += 16) servo.Update(Point(0, 0), t, 7);
        Assert.False(servo.ExpirePrediction(hint, deadline - 1));
        Assert.False(servo.ExpirePrediction(hint with { }, deadline));
        Assert.True(servo.ExpirePrediction(hint, deadline));
        Assert.False(servo.ExpirePrediction(hint, deadline + 1));
        var after = servo.Update(Point(0, 0), deadline + 5, 5);
        Assert.Equal(DrivePhase.Recover, after.Phase);
        Assert.Equal(Vector2.Zero, after.Stick);
    }

    [Fact]
    public void CanRelockAfterAnOcclusionAndNeverBlindlySelects()
    {
        var (servo, _) = Moving();
        for (int t = 336; t <= 448; t += 16)
            servo.Update(Point(0, 0), t, 7);
        var expected = servo.Hint!.Predict(464)!.Value;
        var again = servo.Update(Point(expected.X + 2), 464, 7);
        Assert.Equal(DrivePhase.Steer, again.Phase);
        Assert.False(servo.Predicting);
        Assert.Equal(Vector2.Zero, servo.Update(Point(0, 0), 480, 7).Stick);
    }

    [Fact]
    public void FirstArcJumpStopsForConfirmationOnZoomCarryOnly()
    {
        foreach (bool carry in new[] { false, true })
        {
            var servo = new SpatialServo(.34f, modelFirst: true, shadowRecovery: true);
            for (int t = 0; t <= 144; t += 16) servo.Update(Point(624) with { ZoomCarry = carry }, t, 7);
            var jump = servo.Update(Point(576) with { Orbit = true, ZoomCarry = carry }, 160, 7);
            Assert.Equal(carry ? DrivePhase.Recover : DrivePhase.Lost, jump.Phase);
            Assert.Equal(Vector2.Zero, jump.Stick);
        }
    }

    [Fact]
    public void NoExtensionOnStallSkyMenuUncertainPoseOrUnmeasuredLaunch()
    {
        foreach (var sample in new[] { Point(0, 0) with { WaitingForMap = true },
            Point(0, 0) with { BackgroundOnly = true }, Point(0, 0) with { PoseUncertain = true },
            Point(0, 0) with { ZoomCarry = false } })
            Assert.Equal(Vector2.Zero, Moving().Servo.Update(sample, 336, 6).Stick);
        Assert.Equal(DrivePhase.Lost, Moving().Servo.Update(Point(0, 0), 480, 7).Phase);
        var servo = new SpatialServo(.34f, modelFirst: true, shadowRecovery: true);
        for (int t = 0; t <= 144; t += 16) servo.Update(Point(400), t, 7);
        Assert.Equal(Vector2.Zero, servo.Update(Point(0, 0), 160, 7).Stick);
    }

    [Theory]
    [InlineData(11, .80f, 52.3f, true)]
    [InlineData(13, .93f, 11, true)]
    [InlineData(11, .80f, .5f, false)]
    [InlineData(9, .92f, 25, false)]
    public void SparseReacquisitionNeedsStableMovingEvidence(int count, float confidence, float travel, bool resume)
    {
        var servo = new SpatialServo(.34f, modelFirst: true, shadowRecovery: true);
        for (int t = 0; t <= 144; t += 16) servo.Update(Point(400), t, 7);
        var weak = servo.Update(Point(400, 0), 160, 7);
        Assert.Equal(DrivePhase.Recover, weak.Phase);
        var recovered = Point(380, count) with { Confidence = confidence, PlaneTravel = travel };
        for (int t = 176; t <= 368; t += 16)
            Assert.Equal(Vector2.Zero, servo.Update(recovered, t, 7).Stick);
        var after = servo.Update(recovered, 384, 7);
        Assert.Equal(resume, after.Phase == DrivePhase.Steer);
        Assert.Equal(resume ? 1 : 0, servo.SparseRecoveries);
    }

    [Fact]
    public void StationaryEdgeStopsWithNoRepeat()
    {
        var servo = new SpatialServo(.34f, modelFirst: true, shadowRecovery: true);
        Guidance last = default;
        for (int t = 0; t <= 800; t += 16) last = servo.Update(Point(400), t, 6);
        Assert.Equal("No progress", last.Reason);
        Assert.Equal(Vector2.Zero, last.Stick);
        Assert.Equal(0, servo.Bridges);
    }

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
    public void CloseViewWithoutRingsNeedsConfirmedTiltAndRecentDeliveredZoom()
    {
        var pose = new LivePitch();
        pose.ZoomDelivered(200, 15, 0);
        Assert.False(pose.CarryZoom(550));
        pose.Observe(.34f, 600);
        pose.Observe(.34f, 700);
        Assert.True(pose.CarryZoom(710));
        Assert.Equal(0, pose.Scale.Recent(710));
        pose.TiltChanged();
        pose.Observe(.85f, 720);
        pose.Observe(.85f, 820);
        Assert.False(pose.CarryZoom(830));
        pose.ZoomDelivered(840, -5, 0);
        Assert.False(pose.CarryZoom(900));
        Assert.True(pose.CarryZoom(1200));
        Assert.False(pose.CarryZoom(32000));
    }

    [Fact]
    public void ConfirmedRingsSwitchBackToStandardNavigation()
    {
        var pose = Measured();
        pose.ZoomDelivered(300, 20, 0);
        Assert.True(pose.CarryZoom(700));
        pose.Scale.Observe([320, 600, 980, 1340], 710);
        pose.Scale.Observe([320, 600, 980, 1340], 960);
        Assert.False(pose.CarryZoom(980));
        Assert.Equal(2, pose.Scale.Recent(980), 4);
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
