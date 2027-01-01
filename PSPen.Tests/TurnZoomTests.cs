using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class TurnZoomTests
{
    // The optional button-zoom layout still accepts circles in hover.
    static Profile ButtonLayout()
    {
        var p = Profile.Assignments();
        p.ButtonZoom = true;
        return p;
    }
    static readonly Vector2 Screen = new(1040, 780);
    static Vector2 Point(int i, int direction = 1) =>
        new Vector2(220, 220) + new Vector2(62 * MathF.Cos(i * MathF.Tau / 60),
            direction * 58 * MathF.Sin(i * MathF.Tau / 60));

    [Theory]
    [InlineData(true, 1, 15)]
    [InlineData(false, 1, 30)]
    [InlineData(true, -1, 20)]
    [InlineData(false, -1, 50)]
    [InlineData(true, 1, 65)]
    public void OneRevolutionDuringContactOrHoverIs50Points(bool contact, int sign, int period)
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(ButtonLayout(), events.Add);
        if (contact) pen.Begin(Point(0), 0, true, Screen);
        else pen.Hover(Point(0), 0, true, Screen);
        for (int i = 1; i <= 60; i++)
        {
            if (contact) pen.Move(Point(i, sign), i * period, true);
            else pen.Hover(Point(i, sign), i * period, true, Screen);
            pen.Advance(i * period);
        }
        Assert.Equal(50 * sign, events.Sum(e => e.ZoomDelta));
        if (contact) pen.Finish(Point(60, sign), period * 60 + 1, false);
        else pen.Hover(Point(60, sign), period * 60 + 1, false, Screen);
        pen.Advance(10000);
        Assert.All(events, e => Assert.Equal(Gesture.ZoomTurn, e.Gesture));
        Assert.True(events[^1].End);
        Assert.False(pen.NeedsTimer);
    }

    [Fact]
    public void PhysicalThresholdIsGlobalAndPersistsAcrossProfiles()
    {
        var profiles = Profiles.Decode("{}");
        Assert.Equal(10, profiles.CircleDiameterMm);
        Assert.InRange(profiles.CircleDiameterDp(239.46f, 1.75f) * 1.75f, 94, 95);
        profiles.AddAssignments();
        profiles.CircleDiameterMm = 23;
        profiles.Selected = "Stellaris";
        Assert.Equal(23, Profiles.Decode(profiles.Encode()).CircleDiameterMm);
    }

    [Fact]
    public void OnlyTheOldDefaultMigratesAndTheSliderCanStillBeSetToFifteen()
    {
        var profiles = Profiles.Decode("""{"CircleDiameterMm":15}""");
        Assert.Equal(10, profiles.CircleDiameterMm);
        profiles.CircleDiameterMm = 15;
        profiles.Active.TriangleHoldMs = 550;
        var saved = Profiles.Decode(profiles.Encode());
        Assert.Equal(15, saved.CircleDiameterMm);
        Assert.Equal(550, saved.Active.TriangleHoldMs);
        Assert.Equal(17, Profiles.Decode("""{"CircleDiameterMm":17}""").CircleDiameterMm);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void SharedDiameterBlocksSmallLoopsWithoutFallbackAndAllowsLargerOnes(int sign)
    {
        var profiles = new Profiles();
        float min = profiles.CircleDiameterDp(239.46f, 1.75f);
        foreach (bool hover in new[] { false, true })
        foreach (bool button in new[] { false, true })
        foreach (bool dial in new[] { false, true })
        foreach (float diameter in new[] { min * .45f, min - 1, min, min + 5 })
        {
            if (hover && (!button || !dial)) continue;
            var profile = ButtonLayout();
            profile.Dial.Enabled = dial;
            List<Signal> events = [];
            var pen = new AssignmentGestures(profile, events.Add, circleDiameterDp: min);
            Vector2 At(int i) => new Vector2(220, 220) + diameter / 2 *
                new Vector2(MathF.Cos(i * MathF.Tau / 60), sign * MathF.Sin(i * MathF.Tau / 60));
            if (!hover) pen.Begin(At(0), 0, button, Screen);
            for (int i = 0; i <= 60; i++)
                if (hover) pen.Hover(At(i), 6 * i, true, Screen);
                else pen.Move(At(i), 6 * i, button);
            if (hover) pen.Hover(At(60), 361, false, Screen);
            else pen.Finish(At(60), 361, false);
            pen.Advance(1000);
            if (diameter < min || button && !dial && sign < 0) Assert.Empty(events);
            else if (button && dial) Assert.Equal(sign * 50, events.Sum(e => e.ZoomDelta));
            else Assert.Equal(button ? Control.Touchpad : sign > 0 ? Control.HoldTriangle : Control.Triangle,
                Assert.Single(events).Control);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void PartialAndMultipleTurnsFollowTheArc(int sign)
    {
        int points = 0;
        var pen = new AssignmentGestures(ButtonLayout(), e => points += e.ZoomDelta);
        for (int i = 0; i <= 120; i++)
        {
            var a = i * MathF.Tau / 60;
            var tip = new Vector2(240, 240) + 60 * new Vector2(MathF.Cos(a), sign * MathF.Sin(a));
            pen.Hover(tip, i * 18, true, Screen);
            if (i >= 15) Assert.InRange(Math.Abs(sign * points - i * 50f / 60), 0, .501f);
        }
    }

    [Fact]
    public void FullCircleUsesHalfTheMeasuredRangeEvenWithAnUnevenStartingEstimate()
    {
        foreach (int sign in new[] { -1, 1 })
        {
            var profile = ButtonLayout();
            var dial = profile.Dial;
            dial.Estimated = sign > 0 ? 13.42 : 86.58;
            dial.InMs = 2634;
            dial.OutMs = 4258;
            dial.Anchor();
            var pen = new AssignmentGestures(profile, signal => dial.Request(signal.ZoomDelta));
            for (int i = 0; i <= 60; i++) pen.Hover(Point(i, sign), i * 50, true, Screen);
            Assert.Equal(dial.Range(sign) / 2, dial.RemainingMs(sign));
        }
    }

    [Fact]
    public void PreviewCanReverseImmediatelyAtEitherDisplayedEndpoint()
    {
        var dial = new ZoomDial();
        dial.Request(100, preview: true);
        dial.Request(-10, preview: true);
        Assert.Equal(90, dial.Requested);
        dial.Request(-150, preview: true);
        dial.Request(10, preview: true);
        Assert.Equal(11, dial.Requested);
    }

    [Fact]
    public void IdleThenReversalAndReleaseStopWithoutFiringTapOrStick()
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(ButtonLayout(), events.Add);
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
        var pen = new AssignmentGestures(ButtonLayout(), events.Add);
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
        dial.InMs = 4000;
        dial.OutMs = 2000;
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
        Assert.Equal(4000, saved.Dial.InMs);
    }
}
