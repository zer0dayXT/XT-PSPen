using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSPen.Core;

public enum Gesture { Tap, Hold, DoubleTap, SideTap, Drag, SideDrag, SwipeUp, SwipeDown, SwipeLeft, SwipeRight }

public sealed class Profile
{
    public Dictionary<Gesture, Control> Bindings { get; set; } = new()
    {
        [Gesture.Tap] = Control.Cross, [Gesture.Hold] = Control.Circle,
        [Gesture.DoubleTap] = Control.Square, [Gesture.SideTap] = Control.Triangle,
        [Gesture.Drag] = Control.LeftStick, [Gesture.SideDrag] = Control.RightStick,
        [Gesture.SwipeUp] = Control.Up, [Gesture.SwipeDown] = Control.Down,
        [Gesture.SwipeLeft] = Control.Left, [Gesture.SwipeRight] = Control.Right
    };
    public Control[] Shortcuts { get; set; } = [Control.L1, Control.R1, Control.L2, Control.R2,
        Control.L3, Control.R3, Control.Options, Control.Touchpad];
    public int Sensitivity { get; set; } = 100;
    public int DeadZone { get; set; } = 10;
    public int Travel { get; set; } = 90;
    public int SwipeWidth { get; set; } = 96;
    public bool ShowSwipeZones { get; set; } = true;
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }

    public bool InSwipeZone(Vector2 p, Vector2 size) =>
        p.X <= SwipeWidth || p.Y <= SwipeWidth || p.X >= size.X - SwipeWidth || p.Y >= size.Y - SwipeWidth;

    public Vector2 Analog(Vector2 dp)
    {
        float length = dp.Length();
        if (length <= DeadZone) return Vector2.Zero;
        float gain = Math.Clamp((length - DeadZone) * Sensitivity / (100f * Math.Max(1, Travel - DeadZone)), 0, 1);
        return new Vector2(InvertX ? -dp.X : dp.X, InvertY ? -dp.Y : dp.Y) * (gain / length);
    }
}

public sealed class Profiles
{
    public string Selected { get; set; } = "Stellaris";
    public Dictionary<string, Profile> Items { get; set; } = new() { ["Stellaris"] = new() };
    [JsonIgnore] public Profile Active => Items[Selected];
    public string Encode() => JsonSerializer.Serialize(this, ProfileJson.Default.Profiles);
    public static Profiles Decode(string? data)
    {
        if (string.IsNullOrEmpty(data)) return new();
        try
        {
            var result = JsonSerializer.Deserialize(data, ProfileJson.Default.Profiles);
            if (result?.Items?.ContainsKey(result.Selected ?? "") != true ||
                result.Items.Values.Any(p => p?.Shortcuts?.Length != 8 || p.Bindings == null ||
                    !Enum.GetValues<Gesture>().All(p.Bindings.ContainsKey))) return new();
            return result;
        }
        catch (JsonException) { return new(); }
    }
}

[JsonSerializable(typeof(Profiles))]
internal partial class ProfileJson : JsonSerializerContext { }

public record struct Signal(Gesture Gesture, Control Control, Vector2? Deflection = null, bool End = false, bool Cancel = false);

// Positions and edge distances are in dp, times use Android's monotonic clock.
public sealed class Gestures(Profile profile, Action<Signal> emit)
{
    const int HoldMs = 460, DoubleMs = 240;
    const float Slop = 8, SwipeDistance = 20;
    bool down, side, edge, consumed, swiping;
    long began, pendingUntil;
    Vector2 origin, previous;
    Gesture? drag;

    public bool NeedsTimer => pendingUntil != 0 || (down && !consumed && drag == null && !side && !swiping);
    void Fire(Gesture gesture) => emit(new(gesture, profile.Bindings[gesture]));

    void FlushTap()
    {
        if (pendingUntil == 0) return;
        pendingUntil = 0;
        Fire(Gesture.Tap);
    }

    public void Advance(long now)
    {
        if (now >= pendingUntil) FlushTap();
        if (down && !consumed && !side && !swiping && drag == null && now - began >= HoldMs && profile.Bindings[Gesture.Hold] != Control.Off)
        {
            FlushTap();
            consumed = true;
            Fire(Gesture.Hold);
        }
    }

    public void Begin(Vector2 p, long now, bool button, Vector2 size)
    {
        if (down) Cancel();
        Advance(now);
        if (button || Vector2.Distance(previous, p) > 28) FlushTap();
        origin = p;
        began = now;
        side = button;
        consumed = false;
        down = true;
        swiping = false;
        edge = profile.InSwipeZone(p, size);
    }

    public void Move(Vector2 p, long now, bool button)
    {
        if (!down || consumed) return;
        if (drag == null) side |= button;
        var delta = p - origin;
        if (drag == null)
        {
            // Stick tuning must not change the D-pad threshold. Once the pen has
            // left tap slop, an incomplete swipe cannot become Cross or Hold.
            bool useEdge = edge && !side;
            if (delta.Length() < (useEdge ? Slop : Math.Max(Slop, profile.DeadZone))) { Advance(now); return; }
            FlushTap();
            if (useEdge)
            {
                swiping = true;
                if (delta.Length() < SwipeDistance) return;
                consumed = true;
                Fire(Math.Abs(delta.X) > Math.Abs(delta.Y)
                    ? (delta.X < 0 ? Gesture.SwipeLeft : Gesture.SwipeRight)
                    : (delta.Y < 0 ? Gesture.SwipeUp : Gesture.SwipeDown));
                return;
            }
            drag = side ? Gesture.SideDrag : Gesture.Drag;
            if (!Calibration.IsStick(profile.Bindings[drag.Value]))
            {
                consumed = true;
                Fire(drag.Value);
                drag = null;
                return;
            }
        }
        emit(new(drag.Value, profile.Bindings[drag.Value], profile.Analog(delta)));
    }

    public void Finish(Vector2 p, long now, bool button)
    {
        if (!down) return;
        if (drag == null) Move(p, now, button);
        down = false;
        if (drag is { } g)
        {
            emit(new(g, profile.Bindings[g], End: true));
            drag = null;
        }
        else if (!consumed && !swiping)
        {
            if (side) Fire(Gesture.SideTap);
            else if (pendingUntil != 0)
            {
                pendingUntil = 0;
                Fire(Gesture.DoubleTap);
            }
            else if (profile.Bindings[Gesture.DoubleTap] == Control.Off) Fire(Gesture.Tap);
            else { pendingUntil = now + DoubleMs; previous = p; }
        }
    }

    public void Cancel()
    {
        if (drag is { } g) emit(new(g, profile.Bindings[g], End: true, Cancel: true));
        down = false;
        pendingUntil = 0;
        drag = null;
    }
}
