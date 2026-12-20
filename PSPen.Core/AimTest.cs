using System.Numerics;

namespace PSPen.Core;

// Each accepted end point doubles as the next start. Reverse the last pan
// to bring the star back toward the center instead of pushing it off-screen.
public sealed class AimTest(Profile profile, int width)
{
    readonly AimReading[] readings = new AimReading[3];
    int length = SnapTravel.SuggestedTest(profile);
    Vector2? start;

    public int Round { get; private set; }
    public int Tap => Result == null ? Round + (start.HasValue ? 2 : 1) : 4;
    public bool HasStart => start.HasValue;
    public int Duration => SnapTravel.TestDurations[length];
    public Vector2 Direction => AimReading.Direction(Round) * (Round == 2 ? -1 : 1);
    public AimReading? LastReading => Round == 0 ? null : readings[Round - 1];
    public DirectionalAim? Result { get; private set; }
    public SnapTravel Horizontal => Result != null ? readings[0].Travel : throw new InvalidOperationException();

    public void NewStar()
    {
        start = null;
        length = SnapTravel.SuggestedTest(profile);
    }

    // Return a pan only in response to a tap. Never auto-repeat a command
    // when the game is idle or a different landmark was tapped by mistake.
    public AimStep Mark(Vector2 point, int sentMs)
    {
        if (Result != null) return AimStep.Complete;
        if (start is not { } before)
        {
            start = point;
            return AimStep.Pan;
        }
        if (Vector2.Distance(before, point) < width * SnapTravel.MinTravel / 2)
        {
            if (length + 1 == SnapTravel.TestDurations.Length) return AimStep.TooShort;
            length++;
            start = point;
            return AimStep.LongerPan;
        }
        var reading = Round == 2
            ? AimReading.Measure(profile, Round, point, before, width, sentMs)
            : AimReading.Measure(profile, Round, before, point, width, sentMs);
        if (reading is not { } valid) return AimStep.CheckStar;
        if (Round == 2)
        {
            Result = DirectionalAim.Fit(profile, readings[0], readings[1], valid);
            if (Result == null) return AimStep.CheckStar;
        }
        readings[Round++] = valid;
        start = point;
        length = SnapTravel.SuggestedTest(profile);
        return Result == null ? AimStep.Pan : AimStep.Complete;
    }
}

public enum AimStep { Pan, LongerPan, CheckStar, TooShort, Complete }
