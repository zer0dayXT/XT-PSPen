using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class AimTestTests
{
    readonly Profile profile = Profile.Assignments();
    readonly Vector2 center = new(1480, 924);

    public AimTestTests() => profile.MapSpeed = 10;

    [Fact]
    public void FourTapsCompleteAllDirectionsAndReverseTheLastPan()
    {
        var test = new AimTest(profile, 2960);
        Assert.Equal(1, test.Tap);
        Assert.Equal(AimStep.Pan, test.Mark(center, 0));
        Vector2[] commands = [Vector2.UnitX, Vector2.UnitY, -Vector2.Normalize(Vector2.One)];
        var star = center;
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(i + 2, test.Tap);
            Assert.Equal(commands[i], test.Direction);
            Assert.Null(test.Result);
            star -= commands[i] * 240;
            Assert.Equal(i == 2 ? AimStep.Complete : AimStep.Pan, test.Mark(star, 800));
        }
        Assert.NotNull(test.Result);
        Assert.True(Vector2.Distance(Vector2.One, test.Result.Correct(Vector2.One)) < .00001f);
        Assert.Equal(800, test.Horizontal.FarMs);
        Assert.Equal(3, test.Round);
        Assert.Equal(AimStep.Complete, test.Mark(star, 800));
    }

    [Fact]
    public void MissesRetryOnlyTheCurrentPan()
    {
        var test = new AimTest(profile, 2960);
        test.Mark(center, 0);
        var first = center - new Vector2(2, 0);
        Assert.Equal(AimStep.LongerPan, test.Mark(first, 801));
        Assert.Equal(1600, test.Duration);
        var second = first - new Vector2(480, 0);
        Assert.Equal(AimStep.Pan, test.Mark(second, 1600));
        Assert.Equal(800, test.Duration);
        var third = second - new Vector2(0, 6);
        Assert.Equal(AimStep.LongerPan, test.Mark(third, 800));
        Assert.Equal(AimStep.TooShort, test.Mark(third, 1600));
        Assert.Equal(1, test.Round);
        test.NewStar();
        Assert.False(test.HasStart);
        Assert.Equal(1, test.Round);
        Assert.Equal(AimStep.Pan, test.Mark(center, 0));
        Assert.Equal(Vector2.UnitY, test.Direction);
        Assert.Equal(AimStep.CheckStar, test.Mark(center + new Vector2(0, 240), 800));
        Assert.Equal(1, test.Round);
        Assert.Null(test.Result);
        var moved = center - new Vector2(0, 240);
        Assert.Equal(AimStep.Pan, test.Mark(moved, 800));
        Assert.Equal(AimStep.Complete, test.Mark(moved + new Vector2(170, 170), 800));
        Assert.Equal(1600, test.Horizontal.FarMs);
    }
}
