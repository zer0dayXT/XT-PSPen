using System.Numerics;

namespace PSPen.Core;

// Android view bounds from the SM-X930 at 280 dpi, Remote Play 9.5.0.
// The 2960 x 1665 game surface starts at display Y=92. Coordinates below
// already include that inset and the rotation of the two button groups.
public static class TabletLayout
{
    static readonly Dictionary<Control, Vector2> Centers = new()
    {
        [Control.Cross] = new(2759, 1147), [Control.Circle] = new(2882, 1023),
        [Control.Square] = new(2635, 1023), [Control.Triangle] = new(2759, 900),
        [Control.Up] = new(195, 911), [Control.Down] = new(195, 1133),
        [Control.Left] = new(84, 1022), [Control.Right] = new(306, 1022),
        [Control.L1] = new(290, 723), [Control.R1] = new(2670, 722),
        [Control.L2] = new(149, 615), [Control.R2] = new(2811, 615),
        [Control.Options] = new(1641, 1715), [Control.Touchpad] = new(1480, 266),
        // The two floating sticks start at the middle of their input areas.
        [Control.LeftStick] = new(740, 1258), [Control.RightStick] = new(2220, 1258)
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
            // The outer stick ring has a measured diameter of 315 pixels.
            if (Calibration.IsStick(key)) result.SetRadius(key, p + new Vector2(157.5f, 0));
        }
        return result.SuspectTargets().Length == 0 ? result : null;
    }
}
