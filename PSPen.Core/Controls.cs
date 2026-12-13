using System.Numerics;

namespace PSPen.Core;

public enum Control
{
    Off, Cross, Circle, Square, Triangle, LeftStick, RightStick, Up, Down, Left, Right,
    L1, R1, L2, R2, L3, R3, Options, Touchpad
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
        _ => key
    };
    public bool Ready(Control key) => Targets.ContainsKey(Center(key)) && (!IsStick(key) || Radii.ContainsKey(key));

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
public record struct Touch(Phase Phase, Vector2 Position, int Delay = 0);

public sealed class Controller(Calibration map, Action<Touch> send)
{
    Control held;
    Vector2 last;
    void Emit(Phase phase, Vector2 p, int delay = 0) => send(new(phase, last = p, delay));

    public static bool CanHold(Control key) =>
        key is not (Control.Off or Control.Touchpad or Control.L3 or Control.R3) && !Calibration.IsStick(key);

    public void Apply(Signal signal)
    {
        if (signal.End) Release(signal.Cancel);
        else if (signal.Deflection is { } v) Drag(signal.Control, v);
        else if (signal.Sustain) Hold(signal.Control);
        else Press(signal.Control, signal.PulseMs);
    }

    public void Press(Control key, int durationMs = 55)
    {
        if (held != Control.Off || !map.Ready(key) || Calibration.IsStick(key)) return;
        var point = map.Position(key);
        Emit(Phase.Down, point);
        Emit(Phase.Up, point, CanHold(key) ? Math.Clamp(durationMs, 55, 2500) : 55);
        if (key is Control.L3 or Control.R3 or Control.Touchpad)
        {
            Emit(Phase.Down, point, 60);
            Emit(Phase.Up, point, 55);
        }
    }

    public void Hold(Control key)
    {
        if (held != Control.Off || !CanHold(key) || !map.Ready(key)) return;
        held = key;
        Emit(Phase.Down, map.Position(key));
    }

    public void Drag(Control key, Vector2 direction)
    {
        if (!Calibration.IsStick(key) || !map.Ready(key)) return;
        if (held != key)
        {
            Release();
            held = key;
            Emit(Phase.Down, map.Position(key));
        }
        Emit(Phase.Move, map.Deflect(key, direction));
    }

    public void Release(bool cancel = false)
    {
        if (held == Control.Off) return;
        if (!cancel && Calibration.IsStick(held)) Emit(Phase.Move, map.Position(held));
        Emit(cancel ? Phase.Cancel : Phase.Up, last);
        held = Control.Off;
    }
}
