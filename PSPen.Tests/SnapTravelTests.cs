using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SnapTravelTests
{
    [Theory]
    [InlineData(2960)]
    [InlineData(1280)]
    public void ThreeTapsEstimateTravelAndStartupAtAnyResolution(int width)
    {
        var a = new Vector2(width * .50f, 400);
        var b = new Vector2(width * .425f, 402);
        var c = new Vector2(width * .60f, 397);
        float first = SnapTravel.Measure(a, b, width, 1);
        float second = SnapTravel.Measure(b, c, width, -1);
        var fit = SnapTravel.Fit(Profile.Assignments(), first, second)!;
        Assert.Equal(160, fit.Duration(.15f));
        Assert.Equal(320, fit.Duration(.35f));
        Assert.Equal(240, fit.Duration(.25f));
        Assert.Equal(840, fit.Duration(1));
        Assert.Equal(80, fit.Duration(.05f));
    }

    [Fact]
    public void FastAndSlowMapsAdaptTheReturnPulseAndLimitLongMoves()
    {
        var profile = Profile.Assignments();
        var fast = SnapTravel.Fit(profile, .6f, .3f)!;
        Assert.Equal(80, fast.Duration(.3f));
        Assert.Equal(160, fast.Duration(.6f));
        var slow = SnapTravel.Fit(profile, .03f, .08f)!;
        Assert.Equal(480, slow.Duration(.08f));
        Assert.Equal(SnapTravel.LimitMs, slow.Duration(1.2f));
    }

    [Fact]
    public void RejectsWrongDirectionUnrelatedStarsAndStationaryMap()
    {
        var a = new Vector2(500, 300);
        Assert.Equal(0, SnapTravel.Measure(a, a, 1000, 1));
        Assert.Equal(0, SnapTravel.Measure(a, new(600, 300), 1000, 1));
        Assert.Equal(0, SnapTravel.Measure(a, new(400, 180), 1000, 1));
        Assert.Null(SnapTravel.Fit(Profile.Assignments(), .2f, .21f));
        Assert.Null(SnapTravel.Fit(Profile.Assignments(), .2f, 0));
    }

    [Fact]
    public void MeasurementOnlyAppliesToTheSavedSpeedAndStick()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.MapSpeed = 10;
        bank.Active.TravelFit = SnapTravel.Fit(bank.Active, .15f, .35f);
        var saved = Profiles.Decode(bank.Encode()).Active;
        Assert.True(saved.Tuned);
        Assert.Equal(840, saved.SnapDuration(1));
        saved.AdjustSpeed(true);
        Assert.False(saved.Tuned);
        Assert.Equal(600, saved.SnapDuration(1));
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
        profile.TravelFit = SnapTravel.Fit(profile, .15f, .35f);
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
}
