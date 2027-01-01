using System.Numerics;

namespace PSPen.Core;

public enum Control
{
    Off, Cross, Circle, Square, Triangle, LeftStick, RightStick, Up, Down, Left, Right,
    L1, R1, L2, R2, L3, R3, Options, Touchpad, HoldTriangle
}

public readonly record struct PointF(float X, float Y)
{
    public Vector2 Vector() => new(X, Y);
}

public sealed class Calibration
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int Rotation { get; set; }
    public string WindowFrame { get; set; } = "";
    public Dictionary<Control, PointF> Targets { get; set; } = [];
    public Dictionary<Control, float> Radii { get; set; } = [];

    public bool Matches(int width, int height, int rotation, string frame = "")
        => Width == width && Height == height && Rotation == rotation && WindowFrame == frame && width > height && height > 0;

    public static bool IsStick(Control key) => key is Control.LeftStick or Control.RightStick;
    public static Control Center(Control key) => key switch
    {
        Control.L3 => Control.LeftStick,
        Control.R3 => Control.RightStick,
        Control.HoldTriangle => Control.Triangle,
        _ => key
    };
    public bool Ready(Control key) => Targets.ContainsKey(Center(key)) && (!IsStick(key) || Radii.ContainsKey(key));

    public Calibration Copy() => new()
    {
        Width = Width, Height = Height, Rotation = Rotation, WindowFrame = WindowFrame,
        Targets = new(Targets), Radii = new(Radii)
    };

    public bool Overlaps(Control key, Vector2 p) =>
        Targets.Keys.Any(other => other != key && Vector2.Distance(Position(other), p) < Height * .02f);

    // Repeated taps on a window control can place several targets almost
    // on top of each other. Include nearby misses only in a suggested repair.
    public Control[] SuspectTargets()
    {
        var cluster = Targets.Keys.Where(k => Overlaps(k, Position(k))).ToArray();
        return Targets.Keys.Where(k => cluster.Contains(k) || (cluster.Length >= 4 &&
            cluster.Any(other => Vector2.Distance(Position(k), Position(other)) < Height * .1f))).ToArray();
    }

    public void Place(Control key, Vector2 position) => Targets[key] = new(position.X / Width, position.Y / Height);
    public Vector2 Position(Control key) => Targets[Center(key)].Vector() * new Vector2(Width, Height);
    public bool SetRadius(Control key, Vector2 edge)
    {
        float radius = Vector2.Distance(Position(key), edge);
        if (radius < Height * .01f || radius > Height * .3f) return false;
        Radii[key] = radius / Height;
        return true;
    }

    public Vector2 Deflect(Control key, Vector2 direction) =>
        Vector2.Clamp(Position(key) + direction * (Radii[key] * Height),
            Vector2.Zero, new Vector2(Width - 1, Height - 1));
}

public enum Phase { Down, Move, Up, Cancel }
public record struct Touch(Phase Phase, Vector2 Position, int Delay = 0, Action? Completed = null,
    Action<int>? Elapsed = null, Func<int>? UpdatedDelay = null, bool TimeFromDown = false,
    Control Axis = Control.Off, Vector2 Deflection = default, int MinimumGap = 0);

public sealed class Controller(Calibration map, Action<Touch> send, Func<bool>? nativeSticks = null, Profile? settings = null)
{
    public const int SpeedMs = 600;
    public const int TriangleTapMs = 100;
    Control held;
    Control axis;
    Vector2 last;
    void Emit(Phase phase, Vector2 p, int delay = 0) => send(new(phase, last = p, delay));

    public void Press(Control key, Action? completed = null, int speedMs = SpeedMs, Action<int>? elapsed = null)
    {
        if (!map.Ready(key) || Calibration.IsStick(key)) return;
        // A button (including a finger shortcut during hover) takes priority.
        // Finish the simulated stick contact before starting the button.
        Release();
        var point = map.Position(key);
        // Even back-to-back circles must leave a visible neutral interval.
        if (key is Control.HoldTriangle or Control.Triangle)
            send(new(Phase.Down, last = point, MinimumGap: 85));
        else Emit(Phase.Down, point);
        send(new(Phase.Up, point, key switch
        {
            Control.HoldTriangle => Math.Clamp(speedMs, 300, 1200),
            Control.Triangle => Math.Clamp(settings?.TriangleTapMs ?? TriangleTapMs, 50, 220),
            Control.L3 or Control.R3 or Control.Touchpad or Control.L2 or Control.R2 => 55,
            _ => Math.Clamp(settings?.ButtonMs ?? 55, 35, 180)
        }, completed, elapsed));
        if (key is Control.L3 or Control.R3 or Control.Touchpad)
        {
            Emit(Phase.Down, point, 60);
            Emit(Phase.Up, point, 55);
        }
    }

    public void Drag(Control key, Vector2 direction, bool settle = false)
    {
        if (!Calibration.IsStick(key) || !map.Ready(key)) return;
        bool first = held != key;
        if (first)
        {
            Release();
            held = key;
            axis = nativeSticks?.Invoke() == true ? key : Control.Off;
            if (axis == Control.Off) Emit(Phase.Down, map.Position(key));
        }
        if (axis != Control.Off) send(new(Phase.Move, default, Axis: axis, Deflection: direction));
        else Emit(Phase.Move, map.Deflect(key, direction), first && settle ? SettleMs : 0);
    }

    // Let Android establish the neutral contact before deflecting. Immediate
    // movement was extrapolated to 150% on the SM-X930. This neutral dwell
    // is separate from the requested time at full deflection.
    public const int SettleMs = 40;
    public void Pulse(Control key, Vector2 direction, int duration, Action<int> completed,
        Func<int>? updatedDuration = null)
    {
        if (!Calibration.IsStick(key) || !map.Ready(key) || duration <= 0)
            throw new ArgumentException("A timed pan requires a calibrated stick and positive duration.");
        Release();
        if (nativeSticks?.Invoke() == true)
        {
            int measured = duration;
            send(new(Phase.Move, default, Axis: key, Deflection: direction));
            send(new(Phase.Move, default, duration, () => completed(measured),
                ms => measured = ms, updatedDuration, Axis: key));
            return;
        }
        var center = map.Position(key);
        Emit(Phase.Down, center);
        Emit(Phase.Move, map.Deflect(key, direction), SettleMs);
        int elapsed = duration;
        send(new(Phase.Move, center, duration, Elapsed: ms => elapsed = ms, UpdatedDelay: updatedDuration));
        send(new(Phase.Up, center, Completed: () => completed(elapsed)));
    }

    public void Release(bool cancel = false)
    {
        if (held == Control.Off) return;
        if (axis != Control.Off)
        {
            send(new(Phase.Up, default, Axis: axis));
            axis = held = Control.Off;
            return;
        }
        if (!cancel) Emit(Phase.Move, map.Position(held));
        Emit(cancel ? Phase.Cancel : Phase.Up, last);
        held = Control.Off;
    }
}
