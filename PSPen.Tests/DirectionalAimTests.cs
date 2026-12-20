using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class DirectionalAimTests
{
    static readonly Vector2 H = new(400, 40);
    static readonly Vector2 V = new(-30, 300);
    static readonly Vector2 D = H * .56f + V * .8f;
    static readonly Vector2 Size = new(2000, 1400);

    static AimReading Read(Profile p, int round, Vector2 velocity, int ms = 800)
    {
        var start = Size / 2;
        var end = start - velocity * (ms / 1000f);
        return Assert.IsType<AimReading>(AimReading.Measure(p, round, start, end, (int)Size.X, ms));
    }

    static DirectionalAim Calibrate(Profile p)
    {
        var h = Read(p, 0, H);
        var v = Read(p, 1, V, 500);
        var d = Read(p, 2, D, 900);
        var fit = DirectionalAim.Fit(p, h, v, d);
        Assert.NotNull(fit);
        p.Rates.Record(p.Dial.Percent, h.Travel, fit);
        return fit;
    }

    static Signal Snap(Profile p, Vector2 target)
    {
        List<Signal> events = [];
        var reader = new AssignmentGestures(p, events.Add, () => Assert.Fail("Unexpected save"));
        reader.Hover(Size / 2 + target, 0, true, Size);
        reader.Hover(Size / 2 + target, 40, false, Size);
        return Assert.Single(events, e => e.SnapMs > 0);
    }

    [Fact]
    public void CorrectsAllThreeMeasuredVectorsAndTheirOppositesAfterReload()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.MapSpeed = 10;
        var fit = Calibrate(bank.Active);
        var p = Profiles.Decode(bank.Encode()).Active;
        Assert.Equal(fit, p.Rates.AimFor(p)?.Aim);
        Vector2[] measured = [H, V, D];
        for (int i = 0; i < measured.Length; i++)
        foreach (int sign in new[] { -1, 1 })
        {
            var snap = Snap(p, measured[i] * sign);
            Assert.Equal(1000, snap.SnapMs);
            Assert.True(Vector2.Distance(snap.Deflection!.Value, AimReading.Direction(i) * (.1f * sign)) < .00001f);
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    public void InvertsIntermediateAnglesWithoutChangingStickStrength(int x, int y)
    {
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        Calibrate(p);
        // A 45 degree response for 0.6 s plus 0.4 s along either axis.
        var diagonal = H * (.56f * x) + V * (.8f * y);
        foreach (bool horizontal in new[] { false, true })
        {
            var command = Vector2.Normalize(new Vector2(x, y)) * .6f +
                (horizontal ? Vector2.UnitX * x : Vector2.UnitY * y) * .4f;
            var target = diagonal * .6f + (horizontal ? H * x : V * y) * .4f;
            var snap = Snap(p, target);
            Assert.Equal((int)MathF.Round(command.Length() * 1000), snap.SnapMs);
            Assert.True(Vector2.Distance(snap.Deflection!.Value, Vector2.Normalize(command) * .1f) < .00001f);
        }
    }

    [Fact]
    public void CorrectsSidewaysMotionAndRespectsHoldLimits()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        Calibrate(p);
        var right = Snap(p, new(400, 0));
        Assert.True(right.Deflection!.Value.Y < 0);
        Assert.Equal(.1f, right.Deflection.Value.Length(), 5);
        p.MapSpeed = 1;
        Assert.Equal(SnapTravel.ConfirmedLimitMs, Snap(p, new(800, 0)).SnapMs);
    }

    [Fact]
    public void KeepsAimOnSpeedUpdateAndIsolatesStickAndAxisSettings()
    {
        var p = Profile.Assignments();
        p.MapSpeed = 10;
        var fit = Calibrate(p);
        p.Rates.Record(p.Dial.Percent, Read(p, 0, H * 2).Travel);
        Assert.Equal(500, Snap(p, H).SnapMs);
        p.Dial.SetEstimate(p.Zoom, 75);
        p.MapSpeed = 20;
        Assert.Equal(fit, p.Rates.AimFor(p)?.Aim);
        p.InvertX = true;
        Assert.Null(p.Rates.AimFor(p));
        p.InvertX = false;
        p.Bindings[Gesture.Hover] = Control.RightStick;
        Assert.Null(p.Rates.AimFor(p));
        p.Bindings[Gesture.Hover] = Control.LeftStick;
        p.OfflineMap = false;
        Assert.Null(p.Rates.AimFor(p));
    }

    [Fact]
    public void RejectsWrongStarsTinyShiftsAndInconsistentResponses()
    {
        var p = Profile.Assignments();
        var start = Size / 2;
        foreach (var shift in new[] { new Vector2(30, 0), H, -V })
            Assert.Null(AimReading.Measure(p, 0, start, start + shift, 2000, 800));
        var h = Read(p, 0, H);
        var v = Read(p, 1, V);
        Assert.Null(DirectionalAim.Fit(p, h, v, Read(p, 2, D * 4, 300)));
        Assert.Null(DirectionalAim.Fit(p, h, h, v));
        Assert.Empty(p.Rates.Samples);
    }
}
