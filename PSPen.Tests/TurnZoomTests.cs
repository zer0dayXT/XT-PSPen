using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class TurnZoomTests
{
    static readonly Vector2 Screen = new(1040, 780);
    static Vector2 Point(int i, int direction = 1) =>
        new Vector2(220, 220) + new Vector2(42 * MathF.Cos(i * MathF.Tau / 60),
            direction * 38 * MathF.Sin(i * MathF.Tau / 60));

    [Theory]
    [InlineData(true, 1, 15)]
    [InlineData(false, 1, 30)]
    [InlineData(true, -1, 20)]
    [InlineData(false, -1, 50)]
    [InlineData(true, 1, 65)]
    public void OneRevolutionDuringContactOrHoverIs25Points(bool contact, int sign, int period)
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        if (contact) pen.Begin(Point(0), 0, true, Screen);
        else pen.Hover(Point(0), 0, true, Screen);
        for (int i = 1; i <= 60; i++)
        {
            if (contact) pen.Move(Point(i, sign), i * period, true);
            else pen.Hover(Point(i, sign), i * period, true, Screen);
            pen.Advance(i * period);
        }
        Assert.Equal(25 * sign, events.Sum(e => e.ZoomDelta));
        if (contact) pen.Finish(Point(60, sign), period * 60 + 1, false);
        else pen.Hover(Point(60, sign), period * 60 + 1, false, Screen);
        pen.Advance(10000);
        Assert.All(events, e => Assert.Equal(Gesture.ZoomTurn, e.Gesture));
        Assert.True(events[^1].End);
        Assert.False(pen.NeedsTimer);
    }

    [Fact]
    public void IdleThenReversalAndReleaseStopWithoutFiringTapOrStick()
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        pen.Begin(Point(0), 0, true, Screen);
        for (int i = 1; i <= 30; i++) pen.Move(Point(i), 20 * i, true);
        pen.Advance(730);
        Assert.True(events[^1].End);
        for (int i = 29; i >= 0; i--) pen.Move(Point(i), 1400 - 20 * i, true);
        Assert.Equal(Control.L2, events[^1].Control);
        pen.Hover(Point(0), 1410, false, Screen);
        Assert.True(events[^1].End);
        pen.Finish(Point(0), 1500, false);
        Assert.Equal(0, events.Sum(s => s.ZoomDelta));
        Assert.Equal(2, events.Count(s => s.End));
        Assert.All(events, e => Assert.Equal(Gesture.ZoomTurn, e.Gesture));
    }

    [Fact]
    public void StraightButtonSwipeAndLongAirHoldDoNotZoomOrSnap()
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        pen.Begin(Point(0), 0, true, Screen);
        for (int i = 1; i <= 20; i++) pen.Move(Point(0) + new Vector2(0, 4 * i), 10 * i, true);
        pen.Finish(Point(0) + new Vector2(0, 80), 220, false);
        pen.Hover(Point(0), 900, true, Screen);
        pen.Hover(Point(0), 1600, false, Screen);
        Assert.Empty(events);
    }

    [Fact]
    public void RangeTimingsAndDeliveredZoomSurviveProfileRoundTrip()
    {
        var profiles = new Profiles();
        profiles.AddAssignments();
        var p = profiles.Active;
        var dial = p.Dial;
        dial.MaxTurnMs = 1000;
        dial.InMs = 3960;
        dial.OutMs = 1980;
        dial.Request(25);
        Assert.Equal(1000, dial.RemainingMs(1));
        dial.Delivered(p.Zoom, 1, 800);
        Assert.Equal(70, dial.Percent);
        Assert.Equal(20, p.Zoom.Level);
        Assert.Equal(200, dial.RemainingMs(1));
        dial.Request(-25);
        Assert.Equal(400, dial.RemainingMs(-1));
        dial.Delivered(p.Zoom, -1, 400);
        Assert.Equal(0, p.Zoom.Level);
        dial.Request(-100);
        Assert.Equal(1, dial.Requested);
        dial.Request(200);
        var saved = Profiles.Decode(profiles.Encode()).Active;
        Assert.Equal(100, saved.Dial.Requested);
        Assert.Equal(50, saved.Dial.Percent);
        Assert.Equal(3960, saved.Dial.InMs);
    }
}
