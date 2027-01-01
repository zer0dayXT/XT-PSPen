namespace PSPen.Core;

public enum GameKind { Standard, Stellaris }

// A game chooses a recognizer and a fresh set of defaults. No camera data or
// bindings are shared with other profiles, even when their presets match.
public static class GamePresets
{
    public static Profile Create(GameKind game)
    {
        if (game == GameKind.Standard) return new Profile { TapToMove = false, OfflineMap = false };
        if (game != GameKind.Stellaris) throw new ArgumentOutOfRangeException(nameof(game));
        var p = Profile.Assignments();
        p.Dial.InMs = ZoomHold.ProInMs;
        p.Dial.OutMs = ZoomHold.ProOutMs;
        p.CircleMm = 10;
        return p;
    }

    public static IPenGestures Recognizer(Profile p, Action<Signal> emit, Action? learned,
        Action<string>? trace, float diameter) => p.Game switch
    {
        GameKind.Stellaris => new AssignmentGestures(p, emit, learned, trace, diameter),
        GameKind.Standard => new Gestures(p, emit),
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };
}
