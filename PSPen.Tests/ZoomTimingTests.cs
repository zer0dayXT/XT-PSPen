using PSPen.Core;

namespace PSPen.Tests;

public class ZoomTimingTests
{
    static Profile Preset()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        profiles.UpgradeZoomTiming(true);
        profiles.Active.ButtonZoom = true;
        profiles.Active.ZoomPerCircle = 25; // Retain the four-turn touch calibration test.
        return profiles.Active;
    }

    [Theory]
    [InlineData(1, 16)]
    [InlineData(1, 32)]
    [InlineData(1, 55)]
    [InlineData(-1, 16)]
    [InlineData(-1, 32)]
    [InlineData(-1, 55)]
    public void FourCirclesCoverRangeAtDifferentDrawingSpeeds(int sign, int period)
    {
        var p = Preset();
        var dial = p.Dial;
        dial.SetEstimate(p.Zoom, sign > 0 ? 1 : 100);
        dial.Anchor();
        int last = -500, count = 0, clock = 0;
        var pen = new AssignmentGestures(p, e =>
        {
            if (e.End) return;
            dial.Request(p.ZoomSteps(e.ZoomDelta));
            int ms = ZoomHold.Pulse(dial, sign, clock - last);
            if (ms == 0) return;
            Assert.Equal(17, ms);
            dial.Delivered(p.Zoom, sign, ms);
            last = clock;
            count++;
        });
        for (int i = 0; i <= 240; i++)
        {
            clock = i * period;
            var angle = sign * i * MathF.Tau / 60;
            pen.Hover(new(250 + 70 * MathF.Cos(angle), 250 + 70 * MathF.Sin(angle)), clock, true, new(900, 600));
            if (i % 60 == 0)
            {
                double expected = (sign > 0 ? 1 : 100) + sign * i * 99d / 240;
                Assert.InRange(Math.Abs(dial.Estimated - expected), 0, 2.0);
            }
        }
        pen.Leave();
        pen.Advance(20000);
        Assert.Equal(sign > 0 ? 27 : 32, count);
        Assert.Equal(sign > 0 ? 100 : 1, dial.Percent);
    }

    [Fact]
    public void ReversalIgnoresUnsentMotionAndKeepsSubPulseRemainders()
    {
        var p = Preset();
        var dial = p.Dial;
        dial.SetEstimate(p.Zoom, 50);
        dial.Anchor();
        dial.Request(p.ZoomSteps(5));
        Assert.Equal(17, ZoomHold.Pulse(dial, 1, 100));
        dial.Delivered(p.Zoom, 1, 18);
        Assert.Equal(0, ZoomHold.Pulse(dial, 1, 100));
        dial.Anchor();
        dial.Request(p.ZoomSteps(-5));
        Assert.Equal(0, ZoomHold.Pulse(dial, -1, 20));
        Assert.Equal(17, ZoomHold.Pulse(dial, -1, 100));
        dial.Delivered(p.Zoom, -1, 18);
        Assert.InRange(dial.Estimated, 50, 51);
        Assert.Equal(0, ZoomHold.Pulse(dial, -1, 100));
    }

    [Fact]
    public void TabletQuarterSweepsReachBothEndsAndDoNotBuildEndpointDebt()
    {
        var p = Preset();
        void Sweep(int sign, int[] holds)
        {
            for (int i = 0; i < holds.Length; i++)
            {
                p.Dial.Anchor();
                p.Dial.Request(p.ZoomSteps(sign * 50));
                p.Dial.Delivered(p.Zoom, sign, holds[i]);
                double expected = (sign > 0 ? 1 : 100) + sign * Math.Min(i + 1, 4) * 24.75;
                Assert.InRange(Math.Abs(p.Dial.Estimated - expected), 0, 3);
            }
        }
        Sweep(1, [112,112,113,126,112]);
        Sweep(-1, [133,153,114,143,144]);
    }

    [Fact]
    public void MigrationPreservesIndependentCalibrationAndSavedPosition()
    {
        var bank = new Profiles { ZoomTimingRevision = 1 };
        bank.AddAssignments();
        bank.Active.Dial.InMs = 908;
        bank.Active.Dial.OutMs = 1300;
        Assert.True(bank.UpgradeZoomTiming(false));
        Assert.Equal(459, bank.Active.Dial.Range(1));
        Assert.Equal(1300, bank.Active.Dial.Range(-1));
        Assert.False(ZoomHold.Pulsed(bank.Active.Dial, -1));
        Assert.Equal(50, bank.Active.Dial.Percent);
    }

    [Fact]
    public void UpgradesPreviousEstimateOnceAndResumesFromMinimum()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        bank.ZoomTimingRevision = 1;
        p.Dial.InMs = p.Dial.OutMs = 908;
        p.Dial.Estimated = 70;
        p.ZoomPerCircle = 25;
        Assert.True(bank.UpgradeZoomTiming(true));
        Assert.Equal(1, p.Dial.Percent);
        Assert.Equal(1, p.Dial.Requested);
        p.Dial.Delivered(p.Zoom, 1, ZoomHold.ProInMs);
        Assert.Equal(100, p.Dial.Percent);
        // All 46 measured contacts, from the final 100% reading until the
        // player confirmed minimum and paused the tablet.
        int[] holds = [-17,-27,-25,-34,16,28,38,-15,-25,-33,-26,-34,-27,-36,-30,
            15,56,34,-21,-310,-30,-17,-25,-19,-27,-30,-29,-34,-46,-34,-27,-24,
            -25,23,28,33,24,19,-20,-34,-23,-14,-22,-29,-27,-26];
        Assert.Equal(-908, holds.Sum());
        foreach (var ms in holds) p.Dial.Delivered(p.Zoom, Math.Sign(ms), Math.Abs(ms));
        Assert.Equal(1, p.Dial.Percent);
        p.Dial.Anchor();
        p.Dial.Request(p.ZoomSteps(50));
        Assert.Equal(115, p.Dial.RemainingMs(1));
        p.Dial.Delivered(p.Zoom, 1, 115);
        Assert.Equal(26, p.Dial.Percent);
        p.Dial.InMs = 3000;
        var restored = Profiles.Decode(bank.Encode());
        Assert.False(restored.UpgradeZoomTiming(true));
        Assert.Equal(3000, restored.Active.Dial.InMs);
        Assert.Equal(26, restored.Active.Dial.Percent);
    }

    [Fact]
    public void CustomTimingsAndOtherProfilesArePreserved()
    {
        var bank = new Profiles();
        var unrelated = bank.Active;
        bank.AddAssignments();
        var custom = bank.Active;
        custom.Dial.InMs = 1155;
        custom.Dial.OutMs = 1357;
        bank.Items["copy"] = Profile.Assignments();
        bank.UpgradeZoomTiming(true);
        Assert.Equal(1155, custom.Dial.InMs);
        Assert.Equal(1357, custom.Dial.OutMs);
        Assert.Equal(50, custom.Dial.Percent);
        Assert.Equal(3000, unrelated.Dial.InMs);
        Assert.Equal(459, bank.Items["copy"].Dial.InMs);
        Assert.Equal(544, bank.Items["copy"].Dial.OutMs);
        Assert.Equal(50, bank.Items["copy"].Dial.Percent);
    }
}
