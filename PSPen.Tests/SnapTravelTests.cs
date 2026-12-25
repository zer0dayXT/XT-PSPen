using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SnapTravelTests
{
    [Theory]
    [InlineData(1, 1600)]
    [InlineData(10, 800)]
    [InlineData(25, 320)]
    [InlineData(100, 120)]
    public void GuidedTestSelectsDurationForSlider(int speed, int expected)
    {
        var profile = Profile.Assignments();
        profile.MapSpeed = speed;
        Assert.Equal(expected, SnapTravel.TestDurations[SnapTravel.SuggestedTest(profile)]);
        Assert.Equal(119, SnapTravel.MinimumPixels(2960));
    }

    [Fact]
    public void GuidedTestPredictsMovementFromRawStickAtCurrentZoom()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        p.Rates.Record(10, new(10, Control.LeftStick, 0, 0, .1f, 500));
        p.Rates.Record(90, new(10, Control.LeftStick, 0, 0, .5f, 500));
        p.Dial.SetEstimate(p.Zoom, 10);
        Assert.Equal(800, p.SnapDuration(.16f));
        p.Dial.SetEstimate(p.Zoom, 90);
        Assert.Equal(120, SnapTravel.TestDurations[SnapTravel.SuggestedTest(p)]);
        Assert.Equal(160, p.SnapDuration(.16f));
    }

    [Theory]
    [InlineData(2960)]
    [InlineData(1280)]
    public void TwoTapsMeasurePixelsPerMillisecondAtAnyResolution(int width)
    {
        var a = new Vector2(width * .50f, 400);
        var b = a + new Vector2(-120, 90);
        var fit = SnapTravel.Measure(Profile.Assignments(), a, b, width, 320)!;
        Assert.Equal(320, fit.Duration(150f / (width / 2)));
        Assert.Equal(160, fit.Duration(75f / (width / 2)));
        Assert.Equal(640, fit.Duration(300f / (width / 2)));
        Assert.Equal(32, fit.Duration(15f / (width / 2)));
    }

    [Fact]
    public void ShortMovementsRemainDistinctAndLongMovesAreBounded()
    {
        var profile = Profile.Assignments();
        Assert.Equal(30, profile.SnapDuration(.05f));
        Assert.Equal(60, profile.SnapDuration(.10f));
        var slow = SnapTravel.Measure(profile, Vector2.Zero, new(160, 0), 2960, 320)!;
        Assert.Equal(SnapTravel.LimitMs, slow.Duration(1.2f));
    }

    [Fact]
    public void RejectsTinySamplesButAcceptsDiagonalTravel()
    {
        var a = new Vector2(500, 300);
        var profile = Profile.Assignments();
        Assert.Null(SnapTravel.Measure(profile, a, a, 2960, 320));
        Assert.Null(SnapTravel.Measure(profile, a, a + Vector2.One, 2960, 320));
        Assert.Null(SnapTravel.Measure(profile, a, new(510, 300), 2960, 320));
        Assert.NotNull(SnapTravel.Measure(profile, a, new(400, 180), 2960, 320));
    }

    [Fact]
    public void MeasurementOnlyAppliesToTheSavedSpeedAndStick()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.MapSpeed = 10;
        bank.Active.OfflineMap = false;
        bank.Active.TravelFit = SnapTravel.Measure(bank.Active, Vector2.Zero, new(400, 0), 2100, 320);
        var saved = Profiles.Decode(bank.Encode()).Active;
        Assert.True(saved.Tuned);
        Assert.Equal(840, saved.SnapDuration(1));
        saved.AdjustSpeed(true);
        Assert.False(saved.Tuned);
        Assert.Equal(SnapTravel.LimitMs, saved.SnapDuration(1));
        saved.AdjustSpeed(false);
        Assert.True(saved.Tuned);
        saved.Bindings[Gesture.Hover] = Control.RightStick;
        Assert.False(saved.Tuned);
    }

    [Fact]
    public void ClickCompletesMeasuredTravelAfterLeavingProximityAndStillAllowsCancellation()
    {
        var profile = Profile.Assignments();
        profile.MapSpeed = 10;
        profile.OfflineMap = false;
        profile.TravelFit = new(10, Control.LeftStick, .15f, 160, .35f, 320);
        var events = new List<Signal>();
        IPenGestures reader = new AssignmentGestures(profile, events.Add);
        var size = new Vector2(800, 600);
        reader.Hover(new(460, 380), 0, true, size);
        reader.Hover(Vector2.Zero, 50, false, size);
        Assert.Equal(240, Assert.Single(events).SnapMs);
        Assert.Equal(.06f, events[0].Deflection!.Value.X, 5);
        Assert.Equal(.08f, events[0].Deflection!.Value.Y, 5);
        reader.ProximityChanged();
        reader.Advance(289);
        Assert.Single(events);
        reader.Advance(290);
        Assert.True(events[1].End);
        reader.Hover(Vector2.Zero, 350, true, size);
        reader.Hover(Vector2.Zero, 370, false, size);
        reader.Cancel();
        Assert.True(events[3].End && events[3].Cancel);
        Assert.False(reader.NeedsTimer);
    }

    [Fact]
    public void DeliveryCompletionStartsCooldownEvenIfUiDeadlineWasMissed()
    {
        var profile = Profile.Assignments();
        profile.HoverDelayMs = 1000;
        List<Signal> events = [];
        var reader = new AssignmentGestures(profile, events.Add);
        var size = new Vector2(800, 600);
        reader.Hover(Vector2.Zero, 0, true, size);
        reader.Hover(Vector2.Zero, 10, false, size);
        reader.WaitForStick();
        Assert.False(reader.NeedsTimer);
        reader.Advance(1000);
        reader.Hover(size, 1010, false, size);
        Assert.Single(events);
        reader.StickReleased(1020);
        Assert.True(events[1].End);
        reader.Hover(Vector2.Zero, 2019, false, size);
        Assert.Equal(2, events.Count);
        reader.Hover(size, 2020, false, size);
        Assert.Equal(3, events.Count);
    }

    [Fact]
    public void PulsesHoldBetweenDeflectionAndNeutralAndCompleteOnUp()
    {
        var map = new Calibration { Width = 1000, Height = 800 };
        var center = new Vector2(250, 400);
        map.Place(Control.LeftStick, center);
        map.SetRadius(Control.LeftStick, center + new Vector2(100, 0));
        List<Touch> touches = [];
        int sent = 0;
        new Controller(map, touches.Add).Pulse(Control.LeftStick, new(.1f, 0), 40, elapsed => sent = elapsed);
        Assert.Equal([Phase.Down, Phase.Move, Phase.Move, Phase.Up], touches.Select(t => t.Phase));
        Assert.Equal([0, Controller.SettleMs, 40, 0], touches.Select(t => t.Delay));
        Assert.Equal(center + new Vector2(10, 0), touches[1].Position);
        Assert.Equal(center, touches[2].Position);
        touches[2].Elapsed!(43);
        Assert.Equal(0, sent);
        touches[3].Completed!();
        Assert.Equal(43, sent);
    }
}
