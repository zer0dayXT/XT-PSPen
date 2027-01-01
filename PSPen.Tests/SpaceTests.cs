using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class SpaceTests
{
    static readonly Vector2 Tip = new(450, 300), Size = new(1600, 1000);

    [Theory]
    [InlineData(14, 14, false, Control.Right)]
    [InlineData(14, 14, true, Control.R1)]
    [InlineData(8, 8, false, Control.Right)]
    [InlineData(28, 14, false, Control.Off)]
    [InlineData(28, 28, false, Control.Right)]
    public void ShortFlicksHonorMinimumEvenWithOnePixelFinalStep(int threshold, int distance, bool side, Control key)
    {
        var profile = Profile.Assignments();
        profile.SwipeDp = threshold;
        List<Signal> output = [];
        var pen = new AssignmentGestures(profile, output.Add);
        pen.Begin(Tip, 0, side, Size);
        pen.Move(Tip + new Vector2(distance - 1, 0), 55, side);
        pen.Finish(Tip + new Vector2(distance, 0), 71, side);
        pen.Advance(1000);
        if (key == Control.Off) Assert.Empty(output);
        else Assert.Equal(key, Assert.Single(output).Control);
    }

    [Theory]
    [InlineData(399, Control.Cross)]
    [InlineData(400, Control.Square)]
    [InlineData(999, Control.Square)]
    [InlineData(1000, Control.R3)]
    [InlineData(2400, Control.R3)]
    public void ExclusiveHold(long duration, Control button)
    {
        List<Signal> output = [];
        var pen = new AssignmentGestures(Profile.Assignments(), output.Add);
        pen.Begin(Tip, 0, false, Size);
        pen.Advance(Math.Min(duration, 400));
        Assert.Empty(output);
        pen.Advance(duration);
        if (duration >= 1000) Assert.Equal(Control.R3, Assert.Single(output).Control);
        pen.Finish(Tip, duration, false);
        pen.Advance(3000);
        Assert.Equal(button, Assert.Single(output).Control);
    }

    [Fact]
    public void ThresholdsAreConfigurableAndDragWinsBeforeDeadline()
    {
        List<Signal> actions = [];
        var profile = Profile.Assignments();
        profile.PressMs = 300;
        profile.LongPressMs = 700;
        var pen = new AssignmentGestures(profile, actions.Add);
        pen.Begin(Tip, 0, false, Size);
        pen.Finish(Tip, 320, false);
        pen.Begin(Tip, 1000, false, Size);
        pen.Finish(Tip, 1700, false);
        pen.Begin(Tip, 2000, false, Size);
        pen.Move(Tip + new Vector2(32, 0), 2450, false);
        pen.Advance(2900);
        pen.Finish(Tip, 3000, false);
        Assert.Equal([Control.Square, Control.R3, Control.RightStick, Control.RightStick], actions.Select(s => s.Control));
        Assert.True(actions[^1].End);
        pen.Begin(Tip, 4000, false, Size);
        pen.Cancel();
        pen.Advance(5000);
        Assert.Equal(4, actions.Count);
    }

    [Fact]
    public void CornerIsPhysicalCancellableAndRevealsOnlyOnce()
    {
        int n = CornerHold.Pixels(239.46f, 1.75f);
        Assert.Equal(189, n);
        var corner = new CornerHold();
        Assert.False(corner.Begin(new(n, 100), n, n, 0, 550));
        Assert.True(corner.Begin(new(100, 100), n, n, 0, 550));
        Assert.False(corner.Reveal(549));
        Assert.True(corner.Reveal(550));
        Assert.False(corner.Reveal(650));
        corner.Begin(new(50, 100), n, n, 0, 550);
        corner.Move(new(100, 100), n, n);
        Assert.False(corner.Reveal(551));
        corner.Begin(new(10, 10), n, n, 0, 550);
        corner.Cancel();
        Assert.False(corner.Reveal(600));
    }

    [Fact]
    public void BoostOnlyChangesWellTrackedCruise()
    {
        static float Travel(int speed, int x, float confidence = 1)
        {
            var servo = new SpatialServo(.76f, speed);
            var sample = new SpatialSample(new(x, 0), new Vector2[30], confidence, 0, 1, 1);
            for (int i = 0; i < 10; i++) servo.Update(sample, i * 16, 0);
            return servo.Update(sample, 160, 0).Stick.Length();
        }
        Assert.True(Travel(350, 550) > Travel(200, 550));
        Assert.Equal(Travel(200, 50), Travel(350, 50));
        Assert.Equal(Travel(200, 550, .7f), Travel(350, 550, .7f));
    }

    [Fact]
    public void GalleryMigrationPreservesUserSettings()
    {
        var bank = new Profiles { InputRevision = 2 };
        bank.AddAssignments();
        bank.Active.Bindings.Remove(Gesture.LongHold);
        bank.Active.CameraSensitivity = 165;
        bank.Active.LiveSpeedPercent = 200;
        var upgraded = Profiles.Decode(bank.Encode());
        Assert.True(upgraded.UpgradeControls());
        Assert.Equal(165, upgraded.Active.CameraSensitivity);
        Assert.Equal(250, upgraded.Active.LiveSpeedPercent);
        Assert.Equal(Control.R3, upgraded.Active.Bindings[Gesture.LongHold]);
        upgraded.Active.Theme = GameTheme.Infrared;
        upgraded.AddGame("Another", GameKind.Standard);
        var saved = Profiles.Decode(upgraded.Encode());
        Assert.Equal(GameTheme.Andromeda, saved.Active.Theme);
        Assert.Contains(saved.Items.Values, p => p.Theme == GameTheme.Infrared);
    }
}
