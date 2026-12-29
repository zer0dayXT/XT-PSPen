using System.Numerics;
using PSPen.Core;

namespace PSPen.Tests;

public class LiveLearningTests
{
    [Fact]
    public void LearnsInBothDirectionsAndForgetsStaleEvidence()
    {
        var model = new LiveLearning();
        int cell = LiveLearning.Context(new(850, 120), .35f, 35);
        int other = LiveLearning.Context(new(850, 120), .95f, 88);
        int reverse = LiveLearning.Context(new(-850, -120), .35f, 35);
        Assert.Equal(.5f, model.PlaneWeight(cell));
        for (int i = 0; i < 50; i++) model.Observe(cell, 8, 2, 6);
        Assert.InRange(model.PlaneWeight(cell), .85f, .95f);
        Assert.True(model.PlaneWeight(other) < model.PlaneWeight(cell));
        Assert.Equal(.5f, model.PlaneWeight(reverse));
        var loaded = LiveLearning.Decode(model.Encode());
        Assert.Equal(model.Samples, loaded.Samples);
        Assert.Equal(model.PlaneWeight(cell), loaded.PlaneWeight(cell));
        for (int i = 0; i < 120; i++) loaded.Observe(cell, 1, 7, 6);
        Assert.InRange(loaded.PlaneWeight(cell), .05f, .15f);
    }

    [Fact]
    public void NoiseAndDamagedStorageDoNotPoisonLearning()
    {
        var model = LiveLearning.Decode("corrupt");
        model.Observe(10, float.NaN, 1, 1);
        model.Observe(10, 4, 5, .15f);
        model.Observe(10, 99, 2, 4);
        Assert.Equal(0, model.Samples);
        Assert.Equal(.5f, model.PlaneWeight(10));
        Assert.Equal(0, LiveLearning.Decode(model.Encode()[..20]).Samples);
    }

    static SpatialSample Sample(float x, float confidence = 1) =>
        new(new(x, 0), new Vector2[25], confidence, 0, 1, 1) { Gradient = .00032f };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SteeringScoresRealFutureFramesAndOnlyLearnsFromTrustedOnes(bool trusted)
    {
        var model = new LiveLearning();
        var servo = new SpatialServo(.76f, 200, model, 30);
        for (int i = -2; i < 25; i++)
        {
            var p = Sample(580 - Math.Max(0, i) * 9) with { PoseUncertain = !trusted };
            var drive = servo.Update(p, 32 + 16 * i, 6);
            Assert.Equal(i < 0 ? DrivePhase.Acquire : DrivePhase.Steer, drive.Phase);
            if (i == 9)
            {
                Assert.True(servo.UsingPlaneSpeed);
                Assert.InRange(drive.Stop.X, servo.Geometry5Stop.X, servo.Geometry4Stop.X);
            }
        }
        Assert.True(servo.ForecastPairs >= 2);
        Assert.True(servo.Geometry6Error < servo.Geometry4Error);
        Assert.Equal(trusted, model.Samples > 0);
        Assert.Equal(trusted, servo.PlaneWeight > .5f);
    }

    [Fact]
    public void SlowsBeforeLosingSupportAndGraduallyRestoresCruise()
    {
        var servo = new SpatialServo(.76f, 200);
        Guidance At(int i, float conf = 1) =>
            servo.Update(Sample(590 - Math.Max(0, i) * 4, conf), 32 + 16 * i, 10);
        At(-2);
        At(-1);
        float fast = At(0).Stick.Length();
        Assert.True(fast > .2f);
        Assert.InRange(At(1, .6f).Stick.Length(), .10f, .121f);
        for (int i = 2; i <= 12; i++) Assert.True(At(i).Stick.Length() <= .141f);
        for (int i = 13; i < 30; i++) At(i);
        Assert.InRange(At(30).Stick.Length(), .21f, fast + .001f);
        Assert.Equal(Vector2.Zero, At(31, .2f).Stick);
    }

    [Fact]
    public void LongTripsAndLargerRingScaleStartConservatively()
    {
        foreach (var target in new[] { Sample(910), Sample(550) with { RelativeScale = 1.8f } })
        {
            var servo = new SpatialServo(.76f, 200);
            servo.Update(target, 0, 5);
            servo.Update(target, 16, 5);
            Assert.InRange(servo.Update(target, 32, 5).Stick.Length(), .13f, .141f);
        }
    }

    [Fact]
    public void ConflictingPitchRequiresSustainedConfirmation()
    {
        var pitch = new LivePitch();
        pitch.Observe(.35f, 0);
        pitch.Observe(.35f, 100);
        pitch.Observe(.99f, 200);
        pitch.Observe(.99f, 290);
        Assert.Equal(.35f, pitch.Recent(300));
        Assert.True(pitch.Uncertain(300));
        pitch.Observe(.99f, 500);
        Assert.Equal(.99f, pitch.Recent(500));
        pitch.TiltChanged();
        Assert.Null(pitch.Recent(510));
    }

    [Fact]
    public void ReidentifiesSeparateSystemsAcrossMapVisitsAtDifferentZooms()
    {
        OrbitLibrary cache = new();
        OrbitScale Visit(float[] radii)
        {
            var visit = new OrbitScale(cache);
            visit.Observe(radii, 0);
            Assert.Equal(0, visit.Recent(10));
            visit.Observe(radii, 240);
            return visit;
        }
        float[] first = [160, 300, 490, 670];
        var a = Visit(first);
        Assert.False(a.Recognized);
        Assert.Equal(1, a.Recent(300));
        first[0] = 900;
        Assert.False(Visit([200, 425, 515, 980]).Recognized);
        var again = Visit([320, 600, 980, 1340]);
        Assert.True(again.Recognized);
        Assert.Equal(2, again.Recent(400));
        Assert.Equal(2, cache.Count);
        again.InvalidateView();
        Assert.Equal(0, again.Recent(500));
        var partial = Visit([240, 450, 735]);
        Assert.Equal(1.5f, partial.Recent(300));
        Assert.Equal(0, partial.Recent(31_000));
        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void RecordedSolRingsRemainComparableAtOppositeTiltLimits()
    {
        // Numeric samples from clips 104609 (5.00/7.01 s) and 104919
        // (4.00/7.01 s). Present them as two independent observations per view.
        var known = new OrbitLibrary();
        var first = new OrbitScale(known);
        first.Observe([184, 248, 392, 440, 495.6f, 552, 886.7f], 0);
        first.Observe([391.4f, 440, 488, 551.6f, 888], 240);
        Assert.Equal(1, first.Recent(250));
        var second = new OrbitScale(known);
        second.Observe([184, 232, 376, 424, 472, 521.7f, 856], 0);
        second.Observe([184, 232, 376, 424, 472, 520, 853.1f], 240);
        Assert.True(second.Recognized);
        Assert.InRange(second.Recent(250), .93f, 1.07f);
        Assert.Equal(1, known.Count);
    }

    [Fact]
    public void AmbiguousThreeRingSubsetCannotChooseBetweenTwoSystems()
    {
        OrbitLibrary cache = new();
        OrbitScale Visit(float[] radii)
        {
            var visit = new OrbitScale(cache);
            visit.Observe(radii, 0);
            visit.Observe(radii, 240);
            return visit;
        }
        Visit([180, 400, 640, 920]);
        Visit([180, 400, 640, 1200]);
        Assert.Equal(2, cache.Count);
        Assert.Equal(0, Visit([180, 400, 640]).Recent(300));
        Assert.Equal(0, Visit([180, 400]).Recent(300));
    }
}
