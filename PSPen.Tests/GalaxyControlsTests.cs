using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class GalaxyControlsTests
{
    static readonly Vector2 Size = new(1600, 1000), Tip = new(900, 400);

    [Theory]
    [InlineData(1, 200)]
    [InlineData(-1, 700)]
    public void CameraOwnsEvenALargeLoopAfterRest(int sign, int wait)
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        pen.Begin(Tip, 0, false, Size);
        pen.Advance(wait);
        Assert.Empty(events);
        for (int i = 0; i <= 50; i++)
        {
            float a = sign * i * MathF.Tau / 50;
            pen.Move(Tip + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 60, wait + i * 16, false);
        }
        pen.Finish(Tip, wait + 900, false);
        Assert.Equal(52, events.Count);
        Assert.All(events, e => Assert.Equal(Control.RightStick, e.Control));
        Assert.True(events[^1].End);
        Assert.False(pen.NeedsTimer);
    }

    [Fact]
    public void ShortCameraThrowAndStationarySquareAreExclusive()
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        pen.Begin(Tip, 0, false, Size);
        pen.Move(Tip + new Vector2(32, 0), 180, false);
        Assert.Equal(Vector2.UnitX, Assert.Single(events).Deflection);
        pen.Move(Tip, 400, false);
        Assert.Equal(Vector2.Zero, events[^1].Deflection);
        pen.Cancel();
        Assert.True(events[^1].Cancel);
        events.Clear();
        pen.Begin(Tip, 1000, false, Size);
        pen.Advance(1700);
        pen.Finish(Tip, 1800, false);
        Assert.Equal(Control.Square, Assert.Single(events).Control);
        events.Clear();
        pen.Begin(Tip, 2000, true, Size);
        pen.Move(Tip + new Vector2(50, 0), 2600, true);
        pen.Finish(Tip, 2820, false);
        Assert.Empty(events);
    }

    [Theory]
    [InlineData(1, Control.HoldTriangle)]
    [InlineData(-1, Control.Triangle)]
    public void ButtonCirclesControlTime(int sign, Control button)
    {
        List<Signal> events = [];
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add);
        Vector2 At(int i) => Tip + new Vector2(MathF.Cos(i * MathF.Tau / 50), sign * MathF.Sin(i * MathF.Tau / 50)) * 48;
        pen.Begin(At(0), 0, true, Size);
        for (int i = 1; i <= 50; i++) pen.Move(At(i), i * 20, true);
        pen.Finish(At(50), 1020, false);
        Assert.Equal(button, Assert.Single(events).Control);
    }

    [Theory]
    [InlineData(1999, true)]
    [InlineData(2001, false)]
    public void StillHoverHoldsAndLiftOpensOneSelectionWindow(int elapsed, bool selects)
    {
        List<Signal> events = [];
        int moves = 0;
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add)
        {
            MapTap = (_, _, _) => moves++,
            AllowMapHover = () => true
        };
        pen.Hover(Tip, 0, false, Size);
        pen.Advance(1499);
        Assert.Empty(events);
        pen.Advance(1500);
        pen.Advance(6400);
        Assert.Equal(Control.LeftStick, Assert.Single(events).Control);
        pen.HoverExit(6500);
        Assert.True(events.Last().End);
        pen.ProximityChanged();
        pen.Begin(Tip, 6500 + elapsed, false, Size);
        pen.Finish(Tip, 6560 + elapsed, false);
        pen.Advance(6800 + elapsed);
        Assert.Equal(selects ? 1 : 0, events.Count(e => e.Control == Control.Cross));
        Assert.Equal(selects ? 0 : 1, moves);
        pen.Begin(Tip, 9000, false, Size);
        pen.Finish(Tip, 9050, false);
        pen.Advance(9290);
        Assert.Equal(selects ? 1 : 2, moves);
    }

    [Fact]
    public void ReenteringHoverToSelectKeepsStickNeutralAndDoesNotExtendTheWindow()
    {
        List<Signal> events = [];
        int moves = 0;
        var pen = new AssignmentGestures(Profile.Assignments(), events.Add)
        {
            MapTap = (_, _, _) => moves++,
            AllowMapHover = () => true
        };
        pen.Hover(Tip, 0, false, Size);
        pen.Advance(1500);
        pen.HoverExit(1700);
        pen.Hover(Tip, 1750, false, Size);
        pen.Advance(3500);
        Assert.Equal(2, events.Count);
        Assert.True(events[^1].End);
        pen.HoverExit(3550);
        pen.Begin(Tip, 3701, false, Size);
        pen.Finish(Tip, 3720, false);
        pen.Advance(3960);
        Assert.Equal(1, moves);
        Assert.DoesNotContain(events, e => e.Control == Control.Cross);
    }

    [Fact]
    public void GalaxyCalibrationDoesNotChangeTheSystemCameraMap()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        var p = bank.Active;
        p.CurrentRates.Samples.Add(new(Control.LeftStick, 50, 100, 1));
        p.CurrentCamera.LogScalePerPoint = .01;
        p.Galaxy.LastGalaxy = true;
        Assert.Empty(p.CurrentRates.Samples);
        p.CurrentRates.Samples.Add(new(Control.LeftStick, 50, 100, 3));
        p.CurrentCamera.LogScalePerPoint = .02;
        p = Profiles.Decode(bank.Encode()).Active;
        Assert.Equal(3, p.CalibrationRate.UnitsPerSecond);
        Assert.Equal(.02, p.CurrentCamera.LogScalePerPoint);
        p.Galaxy.LastGalaxy = false;
        Assert.Equal(1, p.CalibrationRate.UnitsPerSecond);
        Assert.Equal(.01, p.CurrentCamera.LogScalePerPoint);
    }

    [Fact]
    public void StandardGamepadUsesPlainAxesAndNoStellarisGestures()
    {
        var p = GamePresets.Create(GameKind.Standard);
        Assert.IsType<Gestures>(GamePresets.Recognizer(p, _ => { }, null, null, 64));
        var delta = new Vector2(.2f, -.3f);
        var raw = StickAxes.From(Control.LeftStick, delta, p.Game);
        Assert.Equal(new StickAxes(6553, -9830, 0, 0), raw);
        Assert.NotEqual(raw, StickAxes.From(Control.LeftStick, delta, GameKind.Stellaris));
    }

    [Fact]
    public void LiveHudReadsPaddedRgbaRowsAtDoubleResolution()
    {
        const int stride = 1984;
        var frame = new int[stride * 1200];
        for (int y = 1102; y < 1124; y++) Array.Fill(frame, 0xb0ac11, stride * y + 1440, 28);
        Assert.Equal(MapView.System, ViewDetector.Read(frame, stride, 2, rgba: true));
        Assert.Equal(MapView.Auto, ViewDetector.Read(frame, stride, 2, rgba: false));
        Assert.Equal(MapView.Auto, ViewDetector.Read(frame.AsSpan(0, 750), stride, 2, rgba: true));
    }

    [Fact]
    public void GalaxyAndSystemHaveIndependentPersistentZoom()
    {
        var bank = new Profiles();
        bank.AddAssignments();
        bank.Active.PanOnlyWhileMoving = true;
        bank.Active.ZoomPerCircle = 25;
        bank.UpgradeControls();
        Assert.Equal("Stellaris", bank.Selected);
        var p = bank.Active;
        Assert.False(p.PanOnlyWhileMoving);
        Assert.Equal(50, p.ZoomPerCircle);
        p.Dial.SetEstimate(p.Zoom, 73);
        p.Galaxy.LastGalaxy = true;
        p.CurrentDial.SetEstimate(p.CurrentZoom, 12);
        p.ZoomPerCircle = 30;
        var saved = Profiles.Decode(bank.Encode());
        Assert.False(saved.UpgradeControls());
        Assert.Equal(30, saved.Active.ZoomPerCircle);
        Assert.Equal(12, saved.Active.CurrentDial.Percent);
        saved.Active.Galaxy.Mode = MapView.System;
        Assert.Equal(73, saved.Active.CurrentDial.Percent);
        Assert.True(saved.AddGame("Another game", GameKind.Standard));
        Assert.False(saved.Active.UsingMap);
        Assert.False(saved.AddGame("Stellaris", GameKind.Standard));
        Assert.True(saved.AddGame("Another empire", GameKind.Stellaris));
        Assert.Equal(50, saved.Active.Dial.Percent);
        Assert.NotSame(saved.Items["Stellaris"].Galaxy, saved.Active.Galaxy);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TwoTurnsCoverEachGalaxyRange(int sign)
    {
        double last = 0;
        foreach (var size in Enum.GetValues<GalaxySize>())
        {
            var p = Profile.Assignments();
            p.Galaxy.Mode = MapView.Galaxy;
            p.Galaxy.Size = size;
            var scale = p.ZoomScale;
            Assert.True(scale.Factor(sign) > last);
            last = scale.Factor(sign);
            var axis = new AnalogZoom();
            int steps = 0;
            for (int now = 0; now <= 3200; now += 16)
            {
                int next = now / 32;
                if (next >= 10 && next > steps)
                {
                    axis.Turn(p.ZoomSteps(sign * (next - steps)), now, scale);
                    steps = next;
                }
                axis.Tick(now);
                if (now == 1600) Assert.InRange(sign * axis.Travel, .465, .52);
            }
            axis.Stop(3216);
            Assert.InRange(sign * axis.Travel, .965, 1.02);
            Assert.Equal(0, axis.Level);
        }
    }

    [Fact]
    public void HudUsesTwoConsistentSamplesAndRejectsAnEmptyOrObscuredHud()
    {
        var image = new int[960 * 600];
        var detector = new ViewDetector();
        Assert.Equal(MapView.Auto, ViewDetector.Read(image));
        for (int y = 551; y < 562; y++)
        {
            Array.Fill(image, 0x004496, 960 * y + 764, 14);
            Array.Fill(image, 0xdddddd, 960 * y + 791, 26);
        }
        Assert.Equal(MapView.Auto, detector.Observe(ViewDetector.Read(image)));
        Assert.Equal(MapView.Galaxy, detector.Observe(ViewDetector.Read(image)));
        Array.Clear(image);
        for (int y = 551; y < 562; y++) Array.Fill(image, 0x11acb0, 960 * y + 720, 14);
        Assert.Equal(MapView.Auto, detector.Observe(ViewDetector.Read(image)));
        Assert.Equal(MapView.System, detector.Observe(ViewDetector.Read(image)));
    }
}
