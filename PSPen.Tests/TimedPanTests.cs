using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class TimedPanTests
{
    static SpatialSample Point(Vector2 p) => new(p, new Vector2[27], .94f, 0, 1, 1)
        { PlaneTravel = 18, Gradient = .00105f };

    [Theory]
    [InlineData(.34f, 1)]
    [InlineData(.35f, 41)]
    [InlineData(.72f, 50)]
    [InlineData(.985f, 100)]
    public void FullScheduleExistsBeforeAnyImages(float pitch, int zoom)
    {
        for (int i = 0; i < 36; i++)
        {
            var tap = Vector2.Transform(new Vector2(510, 0), Matrix3x2.CreateRotation(i * MathF.PI / 18));
            var plan = new TimedPan(tap, pitch, zoom, 200, new());
            Assert.InRange(plan.Stick.Length(), .08f, .227f);
            Assert.InRange(plan.HoldMs, 31, TimedPan.MaxHold - 1);
            // Independently integrate the ground command then project to screen.
            var v = SolResponse.Velocity(plan.Stick, pitch, zoom) * new Vector2(1, pitch);
            var end = new PlaneWarp(LiveGeometry.Gradient(pitch), -v * ((plan.HoldMs + 7) / 1000f)).Apply(tap);
            Assert.InRange(end.Length(), 0, .8f);
        }
    }

    [Fact]
    public void NoVideoStillHasTimedNeutralAndUpButCannotVerify()
    {
        var map = new Calibration { Width = 2960, Height = 1848 };
        map.Place(Control.LeftStick, new(400, 1400));
        map.SetRadius(Control.LeftStick, new(588, 1400));
        var events = new List<Touch>();
        var controller = new Controller(map, events.Add);
        var plan = new TimedPan(new(302, -398), .35f, 41, 200, new());
        Assert.True(plan.HoldMs > 320);
        controller.Pulse(Control.LeftStick, plan.Stick, plan.HoldMs, duration => plan.Release(1040 + duration, duration),
            () => plan.HoldMs, plan.Start);
        Assert.Equal(new[] { Phase.Down, Phase.Move, Phase.Move, Phase.Up }, events.Select(e => e.Phase));
        Assert.Equal(Controller.SettleMs, events[1].Delay);
        events[1].Dispatched!(1040);
        Assert.Equal(1040, plan.Started);
        Assert.Equal(plan.InitialMs, events[2].UpdatedDelay!());
        Assert.Equal(events[0].Position, events[2].Position);
        Assert.Equal(events[0].Position, events[3].Position);
        events[3].Completed!();
        Assert.True(plan.Released);
        Assert.Equal(PanResult.Waiting, plan.Result);
    }

    [Fact]
    public void BadFeaturesAndStallsCannotEndOrRestartAPulse()
    {
        var plan = new TimedPan(new(650, -191), .35f, 41, 200, new());
        plan.Start(0);
        for (int t = 0; t < plan.InitialMs; t += 160)
        {
            var point = Point(plan.Origin);
            plan.Observe(t % 320 == 0 ? point with { BackgroundOnly = true } : point, t, 4);
        }
        Assert.Equal(plan.InitialMs, plan.HoldMs);
        Assert.Equal(0, plan.Measurements);
        plan.Release(plan.HoldMs, plan.HoldMs);
        for (int i = 0; i < 10; i++) plan.Observe(Point(plan.Origin), plan.HoldMs + 170 + i * 16, 5);
        Assert.Equal(PanResult.Unverified, plan.Result);
    }

    [Theory]
    [InlineData(.68f)]
    [InlineData(1.38f)]
    public void CorrectsSpeedWhileHeldAndLearnsOnlyFromVerifiedLanding(float ratio)
    {
        var memory = new TravelMemory();
        var plan = new TimedPan(new(600, 0), .35f, 41, 200, memory);
        var v = SolResponse.Velocity(plan.Stick, plan.Pitch, plan.Zoom).X * ratio * .001f;
        plan.Start(0);
        for (int t = 16; t < plan.HoldMs; t += 16)
            plan.Observe(Point(new(600 - Math.Max(0, t - 70) * v, 0)), t, 7);
        Assert.True(plan.Revisions > 0);
        Assert.Equal(0, memory.Samples);
        int held = plan.HoldMs;
        float residual = 600 - (held + 7) * v;
        Assert.InRange(Math.Abs(residual), 0, 8);
        plan.Release(held, held);
        for (int t = 160; t <= 320; t += 16)
            plan.Observe(Point(new(residual, 0)), held + t, 6);
        Assert.Equal(PanResult.Aligned, plan.Result);
        Assert.Equal(1, memory.Samples);
        var restored = TravelMemory.Decode(memory.Encode());
        var next = new TimedPan(plan.Origin, plan.Pitch, plan.Zoom, 200, restored);
        // The speed limiter may reduce deflection instead of shortening a hold.
        float Miss(TimedPan p) => Math.Abs(600 - SolResponse.Velocity(p.Stick, p.Pitch, p.Zoom).X *
            ratio * .001f * (p.InitialMs + 7));
        Assert.True(Miss(next) < Miss(plan));
        Assert.Equal(1, restored.Estimate(plan.Origin, .96f, plan.Zoom));
        Assert.True(Math.Abs(ratio - restored.Estimate(plan.Origin, .35f, 50)) < Math.Abs(ratio - 1));
    }

    [Fact]
    public void CorrectionsRequireVerifiedProgressAndStopAfterThreePasses()
    {
        for (int pass = 1; pass <= 3; pass++)
        {
            var plan = new TimedPan(new(260, 0), .35f, 20, 200, new(), pass);
            plan.Start(0);
            for (int t = 32; t < 240; t += 16)
                plan.Observe(Point(plan.Predict(t)), t, 7);
            Assert.True(plan.Measurements >= 2);
            plan.Release(plan.HoldMs, plan.HoldMs);
            for (int t = 160; t <= 320; t += 16)
                plan.Observe(Point(new(35, 0)), plan.HoldMs + t, 5);
            Assert.Equal(pass == 3 ? PanResult.Unverified : PanResult.Correct, plan.Result);
        }
    }

    [Fact]
    public void AModelEndpointOrSingleArcCannotAuthorizeASelection()
    {
        var plan = new TimedPan(new(500, 0), .35f, 41, 200, new());
        plan.Start(0);
        for (int t = 16; t < plan.HoldMs; t += 16) plan.Observe(Point(plan.Predict(t)), t, 5);
        plan.Release(plan.HoldMs, plan.HoldMs);
        for (int t = 160; t < 800; t += 16)
            plan.Observe(Point(default) with { Orbit = true }, plan.HoldMs + t, 6);
        Assert.Equal(PanResult.Waiting, plan.Result);
    }

    [Fact]
    public void RetargetCanExpireACommandAndLateFramesCannotRearmIt()
    {
        var plan = new TimedPan(new(500, 0), .35f, 41, 200, new());
        plan.Start(0);
        plan.Cancel();
        for (int t = 16; t <= 1200; t += 16) plan.Observe(Point(new(500 - t * .45f, 0)), t, 5);
        Assert.Equal(0, plan.HoldMs);
        Assert.Equal(0, plan.Measurements);
    }
}
