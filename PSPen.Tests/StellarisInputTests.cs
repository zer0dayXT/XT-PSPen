using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class StellarisInputTests
{
    static readonly Vector2 Size = new(1600, 1000), Tip = new(780, 300);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, false)]
    [InlineData(-1, true)]
    [InlineData(1, true)]
    public void PhysicalThresholdAndDirections(int sign, bool button)
    {
        var bank = new Profiles();
        bank.AddGame("Sol", GameKind.Stellaris);
        float min = bank.CircleDiameterDp(239.46f, 1.75f);
        Assert.InRange(min * 1.75f, 141, 142);
        foreach (float diameter in new[] { min - 1, min, min + 40 })
        {
            List<Signal> output = [];
            var pen = new AssignmentGestures(bank.Active, output.Add, circleDiameterDp: min);
            Vector2 Point(int i) => Tip + diameter / 2 * new Vector2(
                MathF.Cos(i * MathF.Tau / 60), sign * MathF.Sin(i * MathF.Tau / 60));
            pen.Begin(Point(0), 0, button, Size);
            for (int i = 1; i <= 60; i++) pen.Move(Point(i), 20 * i, button);
            pen.Finish(Point(60), 1205, false);
            pen.Advance(2000);
            if (diameter < min) Assert.Empty(output);
            else if (button)
                Assert.Equal(sign > 0 ? Control.HoldTriangle : Control.Triangle, Assert.Single(output).Control);
            else
            {
                Assert.Equal(sign * 50, output.Sum(s => s.ZoomDelta));
                Assert.All(output, s => Assert.Equal(Gesture.ZoomTurn, s.Gesture));
                Assert.True(output.Last().End);
            }
        }
    }

    [Theory]
    [InlineData(12, 3)]
    [InlineData(40, 2)]
    [InlineData(60, 3)]
    [InlineData(92, 3)]
    public void EachClockwiseRevolutionGivesOnePress(int samples, int turns)
    {
        List<Signal> output = [];
        var pen = new AssignmentGestures(Profile.Assignments(), output.Add);
        Vector2 Point(int i) => Tip + 70 * new Vector2(MathF.Cos(i * MathF.Tau / samples), MathF.Sin(i * MathF.Tau / samples));
        pen.Begin(Point(0), 0, true, Size);
        int n = turns * samples + samples / 8;
        for (int i = 1; i <= n; i++) pen.Move(Point(i), 19 * i, true);
        pen.Finish(Point(n), 19 * n + 4, false);
        Assert.Equal(turns, output.Count);
        Assert.All(output, s => Assert.Equal(Control.HoldTriangle, s.Control));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ButtonDoubleAndBareTripleNeverSendAnOrder(bool fleet)
    {
        List<Signal> output = [];
        var pen = new AssignmentGestures(Profile.Assignments(), output.Add)
        {
            MapTap = (_, _, _) => Assert.Fail(),
            MapDoubleTap = (_, _, _) => Assert.Fail(),
            FleetTap = (_, _, _) => Assert.Fail(),
        };
        pen.SetFleet(fleet);
        pen.Begin(Tip, 0, true, Size);
        pen.Finish(Tip, 40, true);
        pen.HoverExit(45);
        pen.Advance(341);
        pen.Begin(Tip + Vector2.One, 350, false, Size);
        pen.Hover(Tip, 355, true, Size); // BUTTON_PRESS after DOWN
        pen.Finish(Tip, 390, false);
        Assert.Equal(Control.Options, Assert.Single(output).Control);
        output.Clear();
        for (int i = 0; i < 3; i++)
        {
            pen.Begin(Tip, 1000 + i * 155, false, Size);
            pen.Finish(Tip, 1050 + i * 155, false);
            pen.Advance(1100 + i * 155);
        }
        pen.Advance(2000);
        Assert.Equal(Control.R3, Assert.Single(output).Control);
    }

    [Fact]
    public void DoubleUsesOriginalMapFrameAndCancelDropsPendingTap()
    {
        int count = 0;
        var pen = new AssignmentGestures(Profile.Assignments(), _ => Assert.Fail())
        {
            MapTap = (_, _, _) => Assert.Fail(),
            MapDoubleTap = (point, size, time) =>
            {
                Assert.Equal(Tip, point);
                Assert.Equal(100, time);
                count++;
            }
        };
        pen.Begin(Tip, 100, false, Size);
        pen.Finish(Tip, 160, false);
        Assert.True(pen.KeepTapFrame(Tip, 200));
        pen.Begin(Tip + Vector2.One, 220, false, Size);
        pen.Finish(Tip, 260, false);
        pen.Advance(499);
        Assert.Equal(0, count);
        pen.Advance(500);
        Assert.Equal(1, count);
        pen.Begin(Tip, 800, false, Size);
        pen.Finish(Tip, 840, false);
        pen.Cancel();
        pen.Advance(2000);
        Assert.Equal(1, count);
    }

    [Fact]
    public void UpgradeKeepsCameraSettingsAndOnlyChangesBindingsOnce()
    {
        var bank = new Profiles { InputRevision = 1 };
        bank.AddAssignments();
        bank.Active.Bindings[Gesture.TripleTap] = Control.Options;
        bank.Active.Bindings[Gesture.SideDoubleTap] = Control.R3;
        bank.Active.CircleMm = 10;
        bank.Active.CameraSensitivity = 162;
        bank.Active.PanOnlyWhileMoving = true;
        Assert.True(bank.UpgradeControls());
        Assert.Equal(15, bank.Active.CircleMm);
        Assert.Equal(Control.R3, bank.Active.Bindings[Gesture.TripleTap]);
        Assert.Equal(Control.Options, bank.Active.Bindings[Gesture.SideDoubleTap]);
        Assert.Equal(162, bank.Active.CameraSensitivity);
        Assert.False(bank.Active.PanOnlyWhileMoving);
        bank.Active.CircleMm = 18;
        var restored = Profiles.Decode(bank.Encode());
        Assert.False(restored.UpgradeControls());
        Assert.Equal(18, restored.Active.CircleMm);
    }
}
