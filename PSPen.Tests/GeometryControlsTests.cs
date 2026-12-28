using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class GeometryControlsTests
{
    static readonly Vector2 Screen = new(1000, 600), Tip = new(780, 300);

    [Fact]
    public void FleetWaitsBeforeCrossAndDistinguishesHoldFromDoubleTap()
    {
        List<Signal> output = [];
        var profile = Profile.Assignments();
        profile.Bindings[Gesture.Tap] = Control.Options;
        var pen = new AssignmentGestures(profile, output.Add) { MapTap = (_, _, _) => Assert.Fail() };
        pen.SetFleet(true);
        void Tap(long time)
        {
            pen.Begin(Tip, time, false, Screen);
            pen.Finish(Tip, time + 50, false);
        }
        Tap(0);
        pen.Advance(289);
        Assert.Empty(output);
        pen.Advance(290);
        Assert.Equal(Control.Cross, Assert.Single(output).Control);
        output.Clear();
        Tap(500);
        Tap(680);
        pen.Advance(1500);
        Assert.Equal(Control.Circle, Assert.Single(output).Control);
        output.Clear();
        pen.Begin(Tip, 1800, false, Screen);
        pen.Advance(2260);
        pen.Finish(Tip, 2350, false);
        Assert.Equal(Control.Square, Assert.Single(output).Control);
        output.Clear();
        Tap(3000);
        pen.SetFleet(false);
        pen.Advance(4000);
        Assert.Empty(output);
    }

    [Fact]
    public void HoverWaitsForJourneyAndResetsDelayBeforePanning()
    {
        List<Signal> output = [];
        var p = Profile.Assignments();
        p.HoverDelayMs = 100;
        p.MapHoverSpeed = 17;
        bool busy = true;
        var pen = new AssignmentGestures(p, output.Add)
        {
            MapTap = (_, _, _) => busy = true, AllowMapHover = () => !busy
        };
        pen.Hover(Tip, 0, false, Screen);
        pen.Hover(Tip + new Vector2(32, 0), 300, false, Screen);
        busy = false;
        pen.Hover(Tip, 500, false, Screen);
        pen.Hover(Tip + new Vector2(32, 0), 550, false, Screen);
        Assert.Empty(output);
        pen.Hover(Tip, 630, false, Screen);
        Assert.Equal(.17f, Assert.Single(output).Deflection!.Value.Length(), 4);
        pen.Begin(Tip, 680, false, Screen);
        Assert.True(output.Last().End);
        pen.Finish(Tip, 720, false);
        Assert.True(busy);
        pen.Hover(Tip, 1000, false, Screen);
        Assert.Equal(2, output.Count);
    }

    [Fact]
    public void CruiseDoublesQuadraticSpeedButPreservesBraking()
    {
        float Power(int speed, int x)
        {
            var servo = new SpatialServo(.76f, speed);
            var sample = new SpatialSample(new(x, 0), new Vector2[30], 1, 0, 1, 1);
            for (int i = 0; i < 4; i++) servo.Update(sample, i * 16, 0);
            return servo.Update(sample, 64, 0).Stick.LengthSquared();
        }
        Assert.Equal(2 * Power(100, 550), Power(200, 550), 5);
        Assert.Equal(Power(100, 40), Power(200, 40));
    }

    [Fact]
    public void SpeedControlsAreSeparateAndPersist()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.MapSpeed = 80;
        var p = Profiles.Decode(bank.Encode()).Active;
        Assert.Equal(200, p.LiveSpeedPercent);
        Assert.Equal(14, p.MapHoverSpeed);
        Assert.Equal(.65f, p.CameraDrag(Vector2.UnitX).Length(), 4);
        Assert.Equal(25d, p.ZoomSteps(50));
        Assert.Equal(-25d, p.ZoomSteps(-50));
        Assert.False(FleetPanel.Visible(new int[960 * 600]));
    }
}
