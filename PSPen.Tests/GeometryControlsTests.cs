using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class GeometryControlsTests
{
    static readonly Vector2 Screen = new(1000, 600), Tip = new(780, 300);

    [Fact]
    public void ShipFirstTapAimsOnlyThenWaitsForAnExplicitConfirmation()
    {
        var taps = new MapTaps();
        var profile = Profile.Assignments();
        List<Signal> output = [];
        List<TapAction> actions = [];
        var pen = new AssignmentGestures(profile, output.Add)
        {
            MapTap = (_, _, _) => Assert.Fail(),
            FleetTap = (point, size, at) =>
            {
                Assert.Equal(Screen, size);
                if (actions.Count == 0) { Assert.Equal(Tip, point); Assert.Equal(1000, at); }
                actions.Add(taps.Tap(profile, point, at, size / 2));
            }
        };
        pen.SetFleet(true);
        pen.Begin(Tip, 1000, false, Screen);
        pen.Finish(Tip + new Vector2(3, -1), 1050, false);
        pen.Hover(Tip / 2, 1120, false, Screen);
        pen.Advance(1289);
        Assert.False(taps.Moving);
        pen.Advance(1290);
        Assert.True(taps.FleetTarget && taps.Moving);
        Assert.False(taps.PendingCross);
        Assert.Empty(output);
        Assert.Equal(Control.Off, taps.Complete(true, 5, 4000));
        Assert.Equal(TapAction.Move, Assert.Single(actions));

        // Use the time of contact, even if the remaining wait for a
        // double tap crosses the end of the confirmation window.
        pen.Begin(Screen / 2, 6000, false, Screen);
        pen.Finish(Screen / 2, 6040, false);
        pen.Advance(6279);
        Assert.Single(actions);
        pen.Advance(6280);
        Assert.Equal(new[] { TapAction.Move, TapAction.Select }, actions);
        Assert.False(taps.FleetTarget);
        Assert.Empty(output);
    }

    [Fact]
    public void ShipDoubleTapHoldAndDeselectDoNotLaunchMovement()
    {
        List<Signal> output = [];
        var pen = new AssignmentGestures(Profile.Assignments(), output.Add)
        {
            FleetTap = (_, _, _) => Assert.Fail()
        };
        pen.SetFleet(true);
        pen.Begin(Tip, 100, false, Screen);
        pen.Finish(Tip, 140, false);
        pen.Begin(Tip, 330, false, Screen);
        pen.MapTap = null;
        pen.Advance(390);
        pen.Finish(Tip, 420, false);
        pen.Begin(Tip, 750, false, Screen);
        pen.Advance(1210);
        pen.Finish(Tip, 1300, false);
        pen.Begin(Tip, 1600, false, Screen);
        pen.Finish(Tip, 1610, false);
        pen.SetFleet(false);
        pen.Advance(2000);
        Assert.Equal(new[] { Control.Circle, Control.Square }, output.Select(s => s.Control));
    }

    [Fact]
    public void ShipRetargetReplacesUnissuedOrder()
    {
        var taps = new MapTaps();
        int orders = 0;
        var pen = new AssignmentGestures(Profile.Assignments(), _ => Assert.Fail())
        {
            FleetTap = (p, size, at) =>
            {
                Assert.Equal(Tip / 2, p);
                orders++;
                taps.Tap(Profile.Assignments(), p, at, size / 2);
            }
        };
        pen.SetFleet(true);
        pen.Begin(Tip, 100, false, Screen);
        pen.Finish(Tip, 140, false);
        pen.Begin(Tip / 2, 300, false, Screen);
        pen.Finish(Tip / 2, 350, false);
        pen.Advance(591);
        Assert.Equal(1, orders);
        Assert.Equal(Control.Off, taps.Complete(true, 0, 1000));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 0f)]
    [InlineData(true, 12f)]
    [InlineData(true, float.NaN)]
    public void ShipRejectsUnverifiedLandings(bool selected, float? error)
    {
        var p = Profile.Assignments();
        var taps = new MapTaps();
        taps.Tap(p, Tip, 0, Screen / 2);
        Assert.Equal(TapAction.Queued, taps.Tap(p, Tip, 500, Screen / 2));
        Assert.Equal(Control.Off, taps.Complete(selected, error, 1000));
        Assert.False(taps.Moving || taps.PendingCross || taps.FleetTarget);
        Assert.Equal(TapAction.Move, taps.Tap(p, Tip, 1200, Screen / 2));
    }

    [Fact]
    public void ShipConfirmationQueuesOnceAndFarOrExpiredTapAimsAgain()
    {
        var p = Profile.Assignments();
        p.SelectRadiusDp = 12;
        p.SelectWindowMs = 900;
        var taps = new MapTaps();
        var center = Screen / 2;
        Assert.Equal(TapAction.Move, taps.Tap(p, Tip, 0, center));
        Assert.Equal(TapAction.Queued, taps.Tap(p, Tip + new Vector2(12, 0), 500, center));
        Assert.True(taps.PendingCross);
        Assert.Equal(Control.Cross, taps.Complete(true, 5, 1100));
        Assert.Equal(Control.Off, taps.Complete(true, 5, 1150));
        Assert.Equal(TapAction.Move, taps.Tap(p, Tip, 1300, center));
        Assert.Equal(Control.Off, taps.Complete(true, 4, 1700));
        Assert.Equal(TapAction.Move, taps.Tap(p, Tip + new Vector2(13, 0), 2200, center));
        Assert.Equal(Control.Off, taps.Complete(true, 6, 2500));
        Assert.Equal(TapAction.Move, taps.Tap(p, center, 3401, center));
        Assert.Equal(Control.Off, taps.Complete(true, 0, 3500));
        Assert.Equal(TapAction.Select, taps.Tap(p, center, 3900, center));
    }

    [Fact]
    public void FleetHoldWaitsForArrivalAndCanBeCancelled()
    {
        var p = Profile.Assignments();
        var taps = new MapTaps();
        Assert.False(taps.QueueFleetHold());
        taps.Tap(p, Tip, 0, Screen / 2);
        Assert.True(taps.QueueFleetHold());
        Assert.True(taps.Moving);
        Assert.Equal(Control.Square, taps.Complete(true, 2, 1000));
        Assert.False(taps.QueueFleetHold());
        taps.Tap(p, Tip, 1500, Screen / 2);
        Assert.True(taps.QueueFleetHold());
        taps.Cancel();
        Assert.Equal(Control.Off, taps.Complete(true, 0, 2000));
    }

    [Fact]
    public void DoubleTapAnywhereWinsOverQueuedCrossEvenWhenCameraArrivesBetweenTaps()
    {
        var p = Profile.Assignments();
        var taps = new MapTaps();
        taps.Tap(p, Tip, 0, Screen / 2);
        taps.Tap(p, Tip, 500, Screen / 2);
        Assert.True(taps.PendingCross);
        var output = new List<Signal>();
        var pen = new AssignmentGestures(p, output.Add) { FleetTap = (_, _, _) => Assert.Fail() };
        pen.SetFleet(true);
        Vector2 other = new(97, 234);
        taps.BeginFleetGesture();
        pen.Begin(other, 900, false, Screen);
        pen.Finish(other, 930, false);
        Assert.Equal(Control.Off, taps.Complete(true, 1, 960));
        pen.Begin(other, 1080, false, Screen);
        pen.Finish(other, 1110, false);
        pen.Advance(1550);
        Assert.Equal(Control.Circle, Assert.Single(output).Control);
    }

    [Fact]
    public void CommandPanelIsExcludedFromMotionFit()
    {
        var gray = new byte[SpatialTracker.Width * SpatialTracker.Height];
        Array.Fill(gray, (byte)71);
        FleetPanel.Mask(gray);
        Assert.Equal(0, gray[288 * SpatialTracker.Width + 258]);
        Assert.Equal(71, gray[300 * SpatialTracker.Width + 480]);
        Assert.Equal(71, gray[110 * SpatialTracker.Width + 250]);
    }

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
        p.HoverCrossMs = 0; // Exercise tap-to-move on contact with the X shortcut off.
        p.PanOnlyWhileMoving = true;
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
        pen.Advance(960);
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
        Assert.Equal(250, p.LiveSpeedPercent);
        Assert.Equal(14, p.MapHoverSpeed);
        Assert.Equal(.65f, p.CameraDrag(Vector2.UnitX).Length(), 4);
        Assert.Equal(50d, p.ZoomSteps(50));
        Assert.Equal(-50d, p.ZoomSteps(-50));
        Assert.False(FleetPanel.Visible(new int[960 * 600]));
    }
}
