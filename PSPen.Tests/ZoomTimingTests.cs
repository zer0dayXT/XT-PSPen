using PSPen.Core;

namespace PSPen.Tests;

public class ZoomTimingTests
{
    [Fact]
    public void ReplaysConfirmedSweepAndResumesFromMinimum()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        p.Dial.Estimated = 70;
        Assert.True(bank.UpgradeZoomTiming(true));
        Assert.Equal(1, p.Dial.Percent);
        Assert.Equal(1, p.Dial.Requested);
        p.Dial.Delivered(p.Zoom, 1, 908);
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
        Assert.Equal(227, p.Dial.RemainingMs(1));
        p.Dial.Delivered(p.Zoom, 1, 227);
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
        Assert.Equal(908, bank.Items["copy"].Dial.InMs);
        Assert.Equal(50, bank.Items["copy"].Dial.Percent);
    }
}
