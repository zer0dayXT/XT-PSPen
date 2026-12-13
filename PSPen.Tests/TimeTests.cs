using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class TimeTests
{
    static readonly Vector2 center = new(450, 300), screen = new(1000, 600), triangle = new(870, 340);
    readonly List<Touch> touches = [];
    readonly Profile layout = Profile.StellarisTouch();
    readonly Controller pad;
    readonly Gestures pen;

    public TimeTests()
    {
        var map = new Calibration { Width = 1000, Height = 600 };
        map.Place(Control.Triangle, triangle);
        map.Place(Control.Cross, new(880, 480));
        map.Place(Control.Circle, new(950, 410));
        map.Place(Control.Square, new(800, 410));
        pad = new Controller(map, touches.Add);
        pen = new Gestures(layout, pad.Apply);
    }

    [Fact]
    public void MigrationPreservesOriginalAndRunsOnlyOnce()
    {
        var bank = new Profiles();
        bank.Active.Travel = 143;
        bank.Active.Bindings[Gesture.Tap] = Control.L2;
        bank.Active.Shortcuts[0] = Control.Circle;
        var original = bank.Active;
        Assert.True(bank.AddTouchLayout());
        Assert.Equal(143, bank.Active.Travel);
        Assert.True(bank.Active.PenAndTouch);
        Assert.Equal(Control.Cross, bank.Active.Bindings[Gesture.Tap]);
        Assert.Equal(Control.Circle, original.Shortcuts[0]);
        Assert.Equal(Control.L2, original.Bindings[Gesture.Tap]);
        Assert.Equal(Enum.GetValues<Control>().Except([Control.Off]).Order(),
            bank.Active.Shortcuts.Concat(bank.Active.Bindings.Values).Distinct().Order());
        bank.Selected = "Stellaris";
        var restored = Profiles.Decode(bank.Encode());
        Assert.False(restored.AddTouchLayout());
        Assert.Equal(2, restored.Items.Count);
        Assert.Equal("Stellaris", restored.Selected);
    }

    [Theory]
    [InlineData(55)]
    [InlineData(950)]
    [InlineData(1350)]
    public void ToolbarTimingUsesOnePressOfTheSameButton(int duration)
    {
        pad.Apply(new(Gesture.Tap, Control.Triangle, PulseMs: duration));
        Assert.Equal([Phase.Down, Phase.Up], touches.Select(t => t.Phase));
        Assert.Equal(duration, touches[1].Delay);
        Assert.All(touches, t => Assert.Equal(triangle, t.Position));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PenHoldStaysDownUntilReleaseOrCancel(bool cancel)
    {
        pen.Begin(center, 100, false, screen);
        pen.Advance(459);
        Assert.Empty(touches);
        pen.Advance(460);
        pen.Advance(1150);
        pen.Move(center + new Vector2(30, 0), 1200, false);
        Assert.Equal(Phase.Down, Assert.Single(touches).Phase);
        if (cancel) pen.Cancel();
        else pen.Finish(center, 1600, false);
        pen.Cancel();
        pen.Advance(2000);
        Assert.Equal([Phase.Down, cancel ? Phase.Cancel : Phase.Up], touches.Select(t => t.Phase));
        Assert.All(touches, t => Assert.Equal(triangle, t.Position));
    }

    [Fact]
    public void OldTriangleBindingAlsoHolds()
    {
        layout.PenAndTouch = false;
        pen.Begin(center, 0, false, screen);
        pen.Advance(459);
        Assert.Empty(touches);
        pen.Advance(460);
        Assert.Equal(Phase.Down, Assert.Single(touches).Phase);
        pen.Finish(center, 1500, false);
        Assert.Equal(Phase.Up, touches.Last().Phase);
    }

    [Fact]
    public void TimeHoldCannotBeInterruptedByAnotherPress()
    {
        pad.Hold(Control.Triangle);
        pad.Press(Control.Square);
        pad.Hold(Control.Cross);
        pad.Release();
        Assert.Equal(2, touches.Count);
        Assert.All(touches, t => Assert.Equal(triangle, t.Position));
    }

    [Fact]
    public void DoubleTapAndSideTapSendOnlyBackAndShortcut()
    {
        foreach (long time in new long[] { 0, 120, 600 })
        {
            pen.Begin(center, time, time == 600, screen);
            pen.Finish(center, time + 40, time == 600);
        }
        pen.Advance(2000);
        Assert.Equal([new Vector2(950, 410), new Vector2(800, 410)],
            touches.Where(t => t.Phase == Phase.Down).Select(t => t.Position));
    }
}
