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
        Assert.Equal(.1f, p.Analog(Vector2.UnitX * 100, true).Length(), 5);
        Assert.Equal(750, p.SnapDuration(.25f));
        p.SnapMs = 800;
        Assert.Equal(1000, p.SnapDuration(.25f));
    }

    [Fact]
    public void SavedRatesChangeTimingWithoutOverridingTheSlider()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var p = profiles.Active;
        p.MapSpeed = 20;
        p.Rates.Record(30, new(20, Control.LeftStick, 0, 0, .25f, 500));
        p.Rates.Record(90, new(20, Control.LeftStick, 0, 0, .50f, 500));
        p = Profiles.Decode(profiles.Encode()).Active;
        foreach (var zoom in new[] { 30, 45, 60, 75, 90 })
        {
            p.Dial.SetEstimate(p.Zoom, zoom);
            double scale = Math.Pow(2, (zoom - 30) / 60d);
            Assert.Equal(500 * scale, p.Rate.PixelsPerSecond(2000), 5);
            Assert.Equal((int)Math.Round(200 / scale), p.SnapDuration(.10f));
            Assert.Equal((int)Math.Round(1000 / scale), p.SnapDuration(.50f));
            Assert.Equal(.2f, p.Analog(new(50, 0), true).Length(), 5);
            Assert.Equal(.2f, p.Analog(new(300, -400), true).Length(), 5);
        }
        p.MapSpeed = 40;
        Assert.Equal(.4f, p.Analog(new(100, 0), true).X, 5);
        Assert.Equal(250, p.SnapDuration(.50f));
    }

    [Fact]
    public void SlowMeasurementsLengthenThePanWithoutIncreasingDeflection()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 80;
        p.Rates.Record(10, new(80, Control.LeftStick, 0, 0, .50f, 500));
        p.Rates.Record(70, new(80, Control.LeftStick, 0, 0, .20f, 500));
        p.Dial.SetEstimate(p.Zoom, 70);
        var pulse = new TapPan(new(.5f, 0), true).Plan(p);
        Assert.Equal(.8f, pulse.Stick.Length(), 5);
        Assert.Equal(1250, pulse.Duration);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TabletPanKeepsOnePhysicalRadiusAtEveryZoom(bool visual)
    {
        var p = Profile.Assignments();
        p.MapSpeed = 20;
        p.Rates.ZoomRatioPercent = 200;
        var map = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        List<Touch> touches = [];
        var controller = new Controller(map, touches.Add);
        int Duration() => new TapPan(new(.5f, 0), visual).Plan(p).Duration;
        p.Dial.SetEstimate(p.Zoom, 1);
        int initial = Duration();
        for (int zoom = 1; zoom <= 100; zoom++)
        {
            p.Dial.SetEstimate(p.Zoom, zoom);
            foreach (var target in new Vector2[] { new(.06f, 0), new(-.8f, 0), new(0, .45f), new(.38f, -.34f) })
            foreach (float factor in new[] { .88f, 1f, 1.12f })
            {
                touches.Clear();
                var pulse = new TapPan(target, visual).Plan(p, perspective: factor);
                controller.Pulse(Control.LeftStick, pulse.Stick, pulse.Duration, _ => { });
                Assert.Equal(4, touches.Count);
                Assert.Equal(37.6f, Vector2.Distance(touches[0].Position, touches[1].Position), 3);
                Assert.Equal(touches[0].Position, touches[2].Position);
                Assert.Equal(touches[0].Position, touches[3].Position);
            }
        }
        Assert.InRange(Math.Abs(2 * Duration() - initial), 0, 1);
    }

    [Fact]
    public void HoverStartsLikeSnapAndOnlySettlesOnFirstMove()
    {
        var saved = TabletLayout.Repair(new Calibration
            { Width = 2960, Height = 1848, Rotation = 1, WindowFrame = "0,0,2960,1848" }, 1.75f)!;
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        List<Touch> touches = [];
        var controller = new Controller(saved, touches.Add);
        controller.Drag(Control.LeftStick, p.Analog(new(60, 0), true), true);
        controller.Drag(Control.LeftStick, p.Analog(new(300, -400), true), true);
        controller.Release();
        Assert.Equal([0, Controller.SettleMs, 0, 0, 0], touches.Select(t => t.Delay));
        var center = saved.Position(Control.LeftStick);
        Assert.Equal(18.8f, Vector2.Distance(center, touches[1].Position), 3);
        Assert.Equal(18.8f, Vector2.Distance(center, touches[2].Position), 3);
        Assert.Equal(center, touches[^1].Position);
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
    public void EstimatedEndpointStillAllowsMoreRotationButNeverRepeatsWithoutInput(int start, int sign, int end)
    {
        var dial = new ZoomDial { Requested = start, Estimated = start };
        var zoom = new SnapZoom();
        dial.Request(sign * 8);
        int sent = ZoomHold.Delay(dial, sign, 0);
        dial.Delivered(zoom, sign, sent);
        Assert.Equal(end, dial.Percent);
        Assert.Equal(240 - sent, dial.RemainingMs(sign));
        dial.Delivered(zoom, sign, 240 - sent);
        Assert.Equal(0, ZoomHold.Delay(dial, sign, 0));
        dial.Anchor();
        dial.Request(sign * 50);
        Assert.Equal(1500, dial.RemainingMs(sign));
        dial.Delivered(zoom, sign, 1500);
        Assert.Equal(0, dial.RemainingMs(sign));
        Assert.Equal(end, dial.Percent);
        dial.Anchor();
        dial.Request(-sign * 10);
        Assert.Equal(300, dial.RemainingMs(-sign));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void OneTurnExtendsTheSamePressOnlyWhileMoving(int sign)
    {
        int start = sign > 0 ? 20 : 80;
        var dial = new ZoomDial { Requested = start, Estimated = start, InMs = 2000, OutMs = 4000 };
        var zoom = new SnapZoom();
        int msPerPoint = sign > 0 ? 20 : 40;
        dial.Request(sign * 10);
        Assert.Equal(120, ZoomHold.Delay(dial, sign, 0));
        for (int i = 11; i <= 50; i++)
        {
            dial.Request(sign);
            Assert.Equal(msPerPoint, ZoomHold.Delay(dial, sign, (i - 1) * msPerPoint));
        }
        Assert.Equal(0, ZoomHold.Delay(dial, sign, 50 * msPerPoint));
        dial.Delivered(zoom, sign, 50 * msPerPoint);
        Assert.Equal(start + sign * 50, dial.Percent);
        Assert.Equal(0, ZoomHold.Delay(dial, sign, 0));
    }
}
