using PSPen.Core;

namespace PSPen.Tests;

public class AnalogZoomTests
{
    [Theory]
    [InlineData(1, 600)]
    [InlineData(-1, 600)]
    [InlineData(1, 1000)]
    [InlineData(-1, 1000)]
    [InlineData(1, 1600)]
    [InlineData(-1, 1600)]
    [InlineData(1, 3000)]
    [InlineData(-1, 3000)]
    public void FourRotationsFollowThePenWithoutReleasingTheTrigger(int sign, int period)
    {
        var zoom = new AnalogZoom();
        int steps = 0;
        for (int t = 0; t <= 4 * period; t++)
        {
            int current = t * 50 / period;
            if (current >= 10 && current > steps)
            {
                zoom.Turn(sign * (current - steps) * .5, t);
                steps = current;
            }
            if (t % 16 == 0 && steps > 0) Assert.InRange(sign * zoom.Tick(t), 33, 120);
            if (t > 0 && t % period == 0)
                Assert.InRange(Math.Abs(zoom.Travel - sign * t * .25 / period), 0, .021);
        }
        Assert.Equal(0, zoom.Stop(4 * period));
        double end = zoom.Travel;
        Assert.InRange(sign * end, .98, 1.01);
        Assert.Equal(0, zoom.Tick(4 * period + 500));
        Assert.Equal(end, zoom.Travel);
    }

    [Fact]
    public void StopsOnIdleAndReversesOnlyOneAxis()
    {
        var zoom = new AnalogZoom();
        zoom.Turn(5, 0);
        Assert.InRange(zoom.Tick(0), 34, 120);
        zoom.Turn(-5, 16);
        Assert.InRange(zoom.Tick(16), -120, -34);
        Assert.Equal(0, zoom.Tick(136));
        Assert.Equal(0, zoom.Tick(152));
        Assert.Equal(0, zoom.Level);
    }

    [Fact]
    public void TabletCurveHasDirectionalRatesAndADeadBand()
    {
        Assert.Equal(0, AnalogZoom.Rate(33));
        Assert.Equal(0, AnalogZoom.Rate(-33));
        Assert.Equal(1d / 1.666, AnalogZoom.Rate(64), 5);
        Assert.Equal(-1d / 1.897, AnalogZoom.Rate(-64), 5);
        for (int n = -120; n < 120; n++) Assert.True(AnalogZoom.Rate(n) <= AnalogZoom.Rate(n + 1));
    }

    [Fact]
    public void ReversalFromALimitIsImmediateAndTouchFallbackPersists()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        Assert.True(p.Dial.Smooth);
        p.Dial.Smooth = false;
        p.Dial.Travel(p.Zoom, 1);
        p.Dial.Travel(p.Zoom, -.25);
        Assert.Equal(75, p.Dial.Percent);
        Assert.False(Profiles.Decode(bank.Encode()).Active.Dial.Smooth);
    }
}
