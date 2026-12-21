using System.Numerics;

namespace PSPen.Core;

// SM-X930, 280 dpi, PXPlay 9.0.0, Standard landscape template plus
// Options and touchpad in the PSPen layout. Controls use the whole display,
// including the letterbox margins outside the 2960 × 1665 video.
public static class TabletLayout
{
    static readonly Dictionary<Control, Vector2> Centers = new()
    {
        [Control.Cross] = new(2732, 1771), [Control.Circle] = new(2883, 1620),
        [Control.Square] = new(2582, 1620), [Control.Triangle] = new(2732, 1470),
        [Control.Up] = new(227, 1493), [Control.Down] = new(227, 1748),
        [Control.Left] = new(100, 1620), [Control.Right] = new(355, 1620),
        [Control.L1] = new(302, 302), [Control.R1] = new(2658, 302),
        [Control.L2] = new(153, 153), [Control.R2] = new(2807, 153),
        [Control.Options] = new(2595, 693), [Control.Touchpad] = new(1500, 1580),
        [Control.LeftStick] = new(682, 1620), [Control.RightStick] = new(2277, 1620)
    };

    // Preserve good targets and never infer coordinates for a different frame.
    public static Calibration? Repair(Calibration saved, float density)
    {
        if (density != 1.75f || saved.Rotation is not (1 or 3) ||
            !saved.Matches(2960, 1848, saved.Rotation, "0,0,2960,1848")) return null;

        var bad = saved.SuspectTargets();
        if (saved.Targets.Count > 0 && bad.Length == 0) return null;
        var result = saved.Copy();
        foreach (var (key, p) in Centers)
        {
            if (saved.Ready(key) && !bad.Contains(key)) continue;
            result.Place(key, p);
            // The outer stick ring has a measured diameter of 376 pixels.
            if (Calibration.IsStick(key)) result.SetRadius(key, p + new Vector2(188f, 0));
        }
        return result.SuspectTargets().Length == 0 ? result : null;
    }
}
