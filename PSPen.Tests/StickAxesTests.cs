using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class StickAxesTests
{
    static Calibration Layout()
    {
        var c = new Calibration { Width = 2960, Height = 1848 };
        c.Place(Control.LeftStick, new(682, 1620));
        c.Place(Control.RightStick, new(2277, 1620));
        c.SetRadius(Control.LeftStick, new(870, 1620));
        c.SetRadius(Control.RightStick, new(2465, 1620));
        c.Place(Control.Cross, new(2700, 1440));
        return c;
    }

    [Fact]
    public void NativeDragsBypassContactAndNeutralizeBeforeButtons()
    {
        List<Touch> events = [];
        var pad = new Controller(Layout(), events.Add, () => true);
        pad.Drag(Control.LeftStick, Vector2.UnitX, true);
        pad.Drag(Control.RightStick, -Vector2.UnitY, true);
        pad.Press(Control.Cross);
        Assert.Equal(6, events.Count);
        Assert.Equal(Control.LeftStick, events[0].Axis);
        Assert.Equal(0, events[0].Delay);
        Assert.Equal(default, events[1].Deflection);
        Assert.Equal(Phase.Up, events[1].Phase);
        Assert.Equal(Control.RightStick, events[2].Axis);
        Assert.Equal(Phase.Up, events[3].Phase);
        Assert.Equal(Control.Off, events[4].Axis);
        Assert.Equal(Phase.Down, events[4].Phase);
    }

    [Fact]
    public void AttachDuringDragKeepsOriginalContactUntilLift()
    {
        List<Touch> events = [];
        bool ready = false;
        var pad = new Controller(Layout(), events.Add, () => ready);
        pad.Drag(Control.LeftStick, Vector2.UnitX, true);
        ready = true;
        pad.Drag(Control.LeftStick, Vector2.UnitY);
        pad.Release();
        Assert.All(events, e => Assert.Equal(Control.Off, e.Axis));
        Assert.Equal(Controller.SettleMs, events[1].Delay);
        events.Clear();
        pad.Drag(Control.LeftStick, -Vector2.UnitY);
        pad.Release(true);
        Assert.Equal(2, events.Count);
        Assert.Equal(Control.LeftStick, events[1].Axis);
        Assert.Equal(default, events[1].Deflection);
    }

    [Fact]
    public void NativePulseHasAdjustableNeutralDeadlineAndOneCompletion()
    {
        List<Touch> events = [];
        int result = 0, deadline = 320;
        new Controller(Layout(), events.Add, () => true).Pulse(Control.LeftStick, new(.16f, 0), deadline,
            ms => result = ms, () => deadline);
        Assert.Equal(2, events.Count);
        Assert.Equal(0, events[0].Delay);
        Assert.Equal(320, events[1].Delay);
        Assert.Equal(default, events[1].Deflection);
        deadline = 155;
        Assert.Equal(155, events[1].UpdatedDelay!());
        events[1].Elapsed!(156);
        events[1].Completed!();
        Assert.Equal(156, result);
    }

    [Fact]
    public void RightStickPreservesDirectionAndLimitAndNeverDrivesLeft()
    {
        var pad = StickAxes.From(Control.RightStick, new(.3f, -.4f));
        Assert.Equal(new StickAxes(0,0,9830,-13107), pad);
        Assert.Equal(default, StickAxes.From(Control.LeftStick, default));
        Assert.Equal(default, StickAxes.From(Control.LeftStick, new(float.NaN, 1)));
        Assert.Equal(default, StickAxes.From(Control.RightStick, new(1, float.PositiveInfinity)));
    }

    [Theory]
    [InlineData(.056f, 68.5f)]
    [InlineData(.08f, 140)]
    [InlineData(.16f, 559)]
    [InlineData(.2f, 873)]
    public void ReproducesFittedPanSpeedInEitherDirection(float power, float speed)
    {
        foreach (int d in new[] { -1, 1 })
        {
            var pad = StickAxes.From(Control.LeftStick, new(power * d, 0));
            Assert.True(Math.Abs(pad.X) > .107f * 32767);
            Assert.Equal(0, pad.Y | pad.Z | pad.Rz);
            Assert.InRange(d * pad.BeltVelocity().X, speed-1, speed+1);
        }
    }

    [Fact]
    public void FineSteeringWorksAtEveryAngleAndDoesNotInventSuppressedTravel()
    {
        for (int i = 0; i < 360; i++)
        {
            Vector2 v = Vector2.Transform(Vector2.UnitX, Matrix3x2.CreateRotation(i*MathF.PI/180)) * StickAxes.Fine;
            var pad = StickAxes.From(Control.LeftStick, v);
            Assert.True(Vector2.Dot(pad.BeltVelocity(), v) > 0);
            Assert.Equal(0, pad.Z | pad.Rz);
            Assert.Equal(pad.Y == 0, StickAxes.Velocity(v, .6f, 45).Y == 0);
        }
    }

    [Fact]
    public void SwitchingToTouchKeepsSmoothZoom()
    {
        var set = new Profiles();
        set.AddAssignments();
        Assert.True(set.Active.NativeSticks);
        set.Active.NativeSticks = false;
        var saved = Profiles.Decode(set.Encode()).Active;
        Assert.False(saved.NativeSticks);
        Assert.True(saved.Dial.Smooth);
    }
}
