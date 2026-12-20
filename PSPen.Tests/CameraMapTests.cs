using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class CameraMapTests
{
    [Fact]
    public void WholeGridIsUsableWithoutPretendingThereAreMeasurements()
    {
        var p = Profile.Assignments();
        Assert.True(p.UsingMap);
        Assert.Empty(p.Rates.Samples);
        for (int zoom = 1; zoom <= 100; zoom++)
        for (int speed = 1; speed <= 100; speed++)
        {
            var rate = p.Rates.Lookup(Control.LeftStick, zoom, speed, 600);
            Assert.Equal(RateSource.Model, rate.Source);
            Assert.Equal(1480 * speed / 60.0, rate.PixelsPerSecond(2960), 5);
            Assert.InRange(rate.Duration(1.2), SnapTravel.MinimumMs, SnapTravel.ConfirmedLimitMs);
        }
        p.MapSpeed = 10;
        Assert.Equal(1500, p.SnapDuration(.25f));
        p.Rates.ZoomRatioPercent = 200;
        p.Dial.SetEstimate(p.Zoom, 100);
        Assert.Equal(750, p.SnapDuration(.25f));
        p.SnapMs = 800;
        Assert.Equal(1000, p.SnapDuration(.25f));
    }

    [Fact]
    public void NewLandmarksInterpolateOnBothAxesAndPersistSeparatelyPerStick()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var map = profiles.Active.Rates;
        CameraRate Cell(int z, int s) => map.Lookup(Control.LeftStick, z, s, 600);
        Assert.Equal(RateSource.Model, Cell(10, 10).Source);
        map.Record(10, new(10, Control.LeftStick, 0, 0, .125f, 500));
        map.Record(90, new(10, Control.LeftStick, 0, 0, .5f, 500));
        map.Record(10, new(40, Control.LeftStick, 0, 0, .5f, 500));
        map.Record(90, new(40, Control.LeftStick, 0, 0, 2, 500));
        Assert.Equal(RateSource.Measured, Cell(10, 10).Source);
        Assert.Equal(RateSource.Interpolated, Cell(50, 20).Source);
        Assert.Equal(500, Cell(50, 20).Duration(.5));
        Assert.Equal(RateSource.Projected, Cell(95, 80).Source);
        Assert.Equal(RateSource.Model, map.Lookup(Control.RightStick, 10, 10, 600).Source);
        map.Record(10, new(10, Control.LeftStick, 0, 0, .25f, 500));
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(4, saved.Rates.Samples.Count);
        saved.Dial.SetEstimate(saved.Zoom, 10);
        saved.MapSpeed = 10;
        Assert.True(saved.Tuned);
        Assert.Equal(1000, saved.SnapDuration(.5f));
    }

    [Fact]
    public void IndependentClicksNeverTrainOrUseLegacyEstimates()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        p.TravelFit = new(10, Control.LeftStick, 0, 0, 1, 200) { Aim = new(12, 0, 0) };
        List<Signal> events = [];
        var reader = new AssignmentGestures(p, events.Add, () => Assert.Fail("Unexpected save"));
        var size = new Vector2(1000, 800);
        void Snap(int pixels, int time)
        {
            var point = size / 2 + new Vector2(pixels, 0);
            reader.Hover(point, time, true, size);
            reader.Hover(point, time + 40, false, size);
            reader.WaitForStick();
            Assert.Equal(12 * pixels, events[^1].SnapMs);
            Assert.Equal(new Vector2(.1f, 0), events[^1].Deflection);
            reader.StickReleased(time + 100 + 12 * pixels);
        }
        Snap(250, 0);
        Snap(150, 3600);
        Snap(60, 6200);
        Assert.Empty(p.Rates.Samples);
        Assert.False(p.Tuned);
    }

    [Theory]
    [InlineData(3, -1, 1)]
    [InlineData(98, 1, 100)]
    public void CanReachAnEndpointWithoutRepeatingAtTheLimit(int start, int sign, int end)
    {
        var dial = new ZoomDial { Requested = start, Estimated = start };
        var zoom = new SnapZoom();
        var pulses = new ZoomPulses();
        dial.Request(sign * 8);
        dial.Delivered(zoom, sign, pulses.Next(dial, sign, 0));
        Assert.Equal(end, dial.Percent);
        Assert.Equal(0, pulses.Next(dial, sign, 500));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void OneTurnCannotQueueOrExtendTriggerHolds(int sign)
    {
        var dial = new ZoomDial();
        var zoom = new SnapZoom();
        var pulses = new ZoomPulses();
        int total = 0;
        for (int i = 1; i <= 25; i++)
        {
            dial.Request(sign);
            int ms = pulses.Next(dial, sign, i * 40);
            if (ms == 0) continue;
            Assert.InRange(ms, 32, 48);
            Assert.Equal(0, pulses.Next(dial, sign, i * 40 + 90));
            total += ms;
            dial.Delivered(zoom, sign, ms);
        }
        Assert.InRange(total, 90, 120);
        Assert.Equal(50 + sign * 25, dial.Requested);
    }
}
