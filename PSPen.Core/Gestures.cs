using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSPen.Core;

public enum Gesture
{
    Tap, Hold, DoubleTap, SideTap, Drag, SideDrag, SwipeUp, SwipeDown, SwipeLeft, SwipeRight,
    TripleTap, SideDoubleTap, Clockwise, Counterclockwise, SideClockwise, SideSwipeUp, SideSwipeDown,
    SideSwipeLeft, SideSwipeRight, Hover, ZoomTurn, LongHold
}

public enum GameTheme { Andromeda, Infrared, Midnight }

public sealed class Profile
{
    public GameTheme Theme { get; set; }
    public bool AutoStart { get; set; } = true;
    public bool ShowTracking { get; set; }
    public int CornerHoldMs { get; set; } = 550;
    public int PressMs { get; set; } = 400;
    public int LongPressMs { get; set; } = 1000;
    public int TapGapMs { get; set; } = 240;
    public int ButtonGapMs { get; set; } = 350;
    public int FlickMs { get; set; } = 260;
    public int SwipeDp { get; set; } = 14;
    public int ButtonMs { get; set; } = 55;
    public int TriangleTapMs { get; set; } = 100;
    [JsonIgnore] public int ShortHold => Math.Clamp(PressMs, 200, 800);
    [JsonIgnore] public int LongHold => Math.Clamp(LongPressMs, ShortHold + 100, 2500);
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
    public int MapSpeed { get; set; }
    public int LiveSpeedPercent { get; set; } = 250;
    public bool NativeSticks { get; set; } = true;
    public int MapHoverSpeed { get; set; } = 14;
    public int RightStickPercent { get; set; } = 65;
    public int ZoomPerCircle { get; set; } = 50;
    public bool ButtonZoom { get; set; }
    [JsonIgnore] public bool PlainZoom => Dial.Enabled && !ButtonZoom;
    public int CameraHoldMs { get; set; } = 180;
    public int CameraTravelDp { get; set; } = 32;
    public int CameraDeadDp { get; set; } = 5;
    public int HoverCrossMs { get; set; } = 2000;
    public int CameraSensitivity { get; set; } = 100;
    public bool HoldToTurn { get; set; } = true;
    public int? CircleMm { get; set; }
    public GalaxySettings Galaxy { get; set; } = new();
    [JsonIgnore] public bool GalaxyActive => UseAssignments && Galaxy.Active;
    [JsonIgnore] public ZoomDial CurrentDial => GalaxyActive ? Galaxy.Dial : Dial;
    [JsonIgnore] public SnapZoom CurrentZoom
    {
        get => GalaxyActive ? Galaxy.Zoom : Zoom;
        set { if (GalaxyActive) Galaxy.Zoom = value; else Zoom = value; }
    }
    [JsonIgnore] public CameraMap CurrentRates
    {
        get => GalaxyActive ? Galaxy.Rates : Rates;
        set { if (GalaxyActive) Galaxy.Rates = value; else Rates = value; }
    }
    [JsonIgnore] public CameraStats CurrentCamera
    {
        get => GalaxyActive ? Galaxy.Camera : Camera;
        set { if (GalaxyActive) Galaxy.Camera = value; else Camera = value; }
    }
    [JsonIgnore] public ZoomScale ZoomScale => GalaxyActive ? Galaxy.Scale : ZoomScale.System;
    [JsonIgnore] public GameKind Game => UseAssignments ? GameKind.Stellaris : GameKind.Standard;

    public double ZoomSteps(int steps) => steps * Math.Clamp(ZoomPerCircle, 5, 100) / 50d;
    public Vector2 CameraDrag(Vector2 input) => input * (Math.Clamp(RightStickPercent, 15, 100) / 100f);

    public Vector2 CameraAxis(Vector2 delta)
    {
        float distance = delta.Length();
        int dead = Math.Clamp(CameraDeadDp, 2, 20);
        if (distance <= dead) return default;
        float gain = (distance - dead) * Math.Clamp(CameraSensitivity, 25, 300) /
            (100f * Math.Max(1, CameraTravelDp - dead));
        return new Vector2(InvertX ? -delta.X : delta.X, InvertY ? -delta.Y : delta.Y) *
            (Math.Min(1, gain) / distance);
    }

    public void AdjustSpeed(bool increase)
    {
        if (!UseAssignments)
        {
            Sensitivity = Math.Clamp(Sensitivity + (increase ? 5 : -5), 25, 250);
            return;
        }
        // Stop at the boundary when coming down from the coarse range.
        if (increase) MapSpeed = Math.Min(100, MapSpeed + (MapSpeed < 25 ? 1 : 5));
        else MapSpeed = MapSpeed <= 25 ? Math.Max(1, MapSpeed - 1) : Math.Max(25, MapSpeed - 5);
    }
    public int DeadZone { get; set; } = 10;
    public int Travel { get; set; } = 90;
    public int HoverDelayMs { get; set; } = 1500;
    public int TriangleHoldMs { get; set; } = Controller.SpeedMs;
    public bool TapToMove { get; set; } = true;
    public bool ProCamera { get; set; } = true;
    public int SelectWindowMs { get; set; } = 2000;
    public int SelectRadiusDp { get; set; } = 24;
    public int SnapMs { get; set; } = 600;
    public SnapZoom Zoom { get; set; } = new();
    public ZoomDial Dial { get; set; } = new();
    public bool OfflineMap { get; set; } = true;
    public CameraMap Rates { get; set; } = new();
    [JsonIgnore] public bool UsingMap => UseAssignments && OfflineMap;
    [JsonIgnore] public CameraDrive Drive => CurrentRates.Plan(Bindings[Gesture.Hover], CurrentDial.Percent, MapSpeed,
        SnapMs > 0 ? SnapMs : 600);
    [JsonIgnore] public CameraRate Rate => Drive.Rate;
    [JsonIgnore] public CameraRate CalibrationRate => CurrentRates.Lookup(Bindings[Gesture.Hover], CurrentDial.Percent, MapSpeed, SnapMs);
    public bool AnalyzeMap { get; set; } = true;
    public CameraStats Camera { get; set; } = new();
    [JsonPropertyName("TravelFit"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SnapTravel? OldFit { get; set; }
    [JsonIgnore] public SnapTravel? TravelFit { get => CurrentZoom.Current(this); set => CurrentZoom.Store(this, value); }
    [JsonIgnore] public bool Tuned => SnapMs > 0 && (UsingMap ? CalibrationRate.Source == RateSource.Measured : TravelFit != null);
    public int SnapDuration(float distance) => UsingMap ? Rate.Duration(distance) : CurrentZoom.Duration(this, distance);
    internal int ManualDuration(float distance) =>
        Math.Clamp((int)MathF.Round(SnapMs * distance), SnapTravel.MinimumMs, SnapTravel.LimitMs);
    public bool PointToPan { get; set; } = true;
    public bool PanOnlyWhileMoving { get; set; }
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }
    public bool UseAssignments { get; set; }
    [JsonIgnore] public IEnumerable<Gesture> Inputs => Enum.GetValues<Gesture>()
        .Where(g => UseAssignments ? g is not (Gesture.Drag or Gesture.ZoomTurn) : g <= Gesture.SwipeRight);

    public static Profile Assignments() => new()
    {
        UseAssignments = true,
        CircleMm = 15,
        MapSpeed = 100,
        Bindings = new()
        {
            [Gesture.Tap] = Control.Cross, [Gesture.DoubleTap] = Control.Circle,
            [Gesture.Hold] = Control.Square, [Gesture.LongHold] = Control.R3, [Gesture.TripleTap] = Control.R3,
            [Gesture.Counterclockwise] = Control.Triangle, [Gesture.Clockwise] = Control.HoldTriangle,
            [Gesture.SideSwipeLeft] = Control.L1, [Gesture.SideSwipeRight] = Control.R1,
            [Gesture.SideSwipeDown] = Control.L2, [Gesture.SideSwipeUp] = Control.R2,
            [Gesture.SideTap] = Control.L3, [Gesture.SideDoubleTap] = Control.Options,
            [Gesture.Hover] = Control.LeftStick, [Gesture.SideDrag] = Control.RightStick,
            [Gesture.SwipeUp] = Control.Up, [Gesture.SwipeDown] = Control.Down,
            [Gesture.SwipeLeft] = Control.Left, [Gesture.SwipeRight] = Control.Right,
            [Gesture.SideClockwise] = Control.Touchpad
        }
    };

    public Vector2 Analog(Vector2 dp, bool constantSpeed = false, bool calibrating = false, bool mapHover = false)
    {
        float length = dp.Length();
        if (length <= DeadZone) return Vector2.Zero;
        float gain = mapHover ? Math.Clamp(MapHoverSpeed, 0, 100) / 100f :
            constantSpeed ? (UsingMap && !calibrating ? (float)Drive.StickPercent : MapSpeed) / 100f :
            Math.Clamp((length - DeadZone) * Sensitivity / (100f * Math.Max(1, Travel - DeadZone)), 0, 1);
        return new Vector2(InvertX ? -dp.X : dp.X, InvertY ? -dp.Y : dp.Y) * (gain / length);
    }
}

public sealed class Profiles
{
    // Fallback for profiles saved before circle diameter became profile-specific.
    public int CircleDiameterMm { get; set; } = 10;
    public int CircleRevision { get; set; }
    public int ZoomTimingRevision { get; set; }
    public int InputRevision { get; set; }

    public bool UpgradeControls()
    {
        if (InputRevision >= 3) return false;
        bool updateCircles = InputRevision < 2;
        bool firstUpgrade = InputRevision == 0;
        InputRevision = 3;
        foreach (var p in Items.Values.Where(p => p.Game == GameKind.Stellaris))
        {
            p.Bindings[Gesture.LongHold] = Control.R3;
            p.Bindings[Gesture.Hold] = Control.Square;
            if (p.LiveSpeedPercent == 200) p.LiveSpeedPercent = 250;
            p.PointToPan = true;
            p.PanOnlyWhileMoving = false;
            p.HoldToTurn = true;
            if (!updateCircles) continue;
            p.CircleMm = 15;
            p.ButtonZoom = false;
            p.Dial.Enabled = true;
            p.Bindings[Gesture.TripleTap] = Control.R3;
            p.Bindings[Gesture.SideDoubleTap] = Control.Options;
            p.Bindings[Gesture.Clockwise] = Control.HoldTriangle;
            p.Bindings[Gesture.Counterclockwise] = Control.Triangle;
            if (!firstUpgrade) continue;
            p.ZoomPerCircle = 50;
        }
        const string oldName = "Stellaris · S Pen 19";
        if (Items.TryGetValue(oldName, out var game) && game.UseAssignments &&
            Items.TryGetValue("Stellaris", out var classic) && !classic.UseAssignments)
        {
            string key = "Classic controls";
            for (int i = 2; Items.ContainsKey(key); i++) key = $"Classic controls ({i})";
            Items[key] = classic;
            Items["Stellaris"] = game;
            Items.Remove(oldName);
            if (Selected == "Stellaris") Selected = key;
            else if (Selected == oldName) Selected = "Stellaris";
        }
        return true;
    }

    public bool AddGame(string name, GameKind game)
    {
        name = name.Trim();
        if (name.Length is 0 or > 32 || Items.ContainsKey(name)) return false;
        Items.Add(name, GamePresets.Create(game));
        Selected = name;
        return true;
    }

    // Revision 1 used net time across reversals. The tablet sweeps show
    // different gains in each direction and a dependence on contact length.
    public bool UpgradeZoomTiming(bool startAtMinimum)
    {
        if (ZoomTimingRevision >= 2) return false;
        int previous = ZoomTimingRevision;
        ZoomTimingRevision = 2;
        bool Replace(int ms) => previous == 0 ? ms == 3000 : ms == 908;
        foreach (var p in Items.Values.Where(p => p.UseAssignments && p.ProCamera))
        {
            var dial = p.Dial;
            if (!Replace(dial.InMs) && !Replace(dial.OutMs)) continue;
            if (Replace(dial.InMs)) dial.InMs = ZoomHold.ProInMs;
            if (Replace(dial.OutMs)) dial.OutMs = ZoomHold.ProOutMs;
            p.Camera.LogScalePerPoint = 0;
            if (startAtMinimum && p == Active) dial.SetEstimate(p.Zoom, 1);
            dial.Anchor();
        }
        return true;
    }
    public float CircleDiameterDp(float dpi, float density) =>
        Math.Clamp(Active.CircleMm ?? CircleDiameterMm, 0, 60) / 25.4f *
        (dpi > 0 && density > 0 ? dpi / density : 160);
    public string Selected { get; set; } = "Stellaris";
    public Dictionary<string, Profile> Items { get; set; } = new() { ["Stellaris"] = new() };
    [JsonIgnore] public Profile Active => Items[Selected];
    public void AddAssignments()
    {
        const string name = "Stellaris · S Pen 19";
        if (Items.Values.Any(p => p.UseAssignments)) return;
        var key = name;
        for (int i = 2; Items.ContainsKey(key); i++) key = $"{name} ({i})";
        Items.Add(key, Profile.Assignments());
        Selected = key;
    }
    public string Encode()
    {
        CircleRevision = 1;
        return JsonSerializer.Serialize(this, ProfileJson.Default.Profiles);
    }
    public static Profiles Decode(string? data)
    {
        if (string.IsNullOrEmpty(data)) return new();
        try
        {
            var result = JsonSerializer.Deserialize(data, ProfileJson.Default.Profiles);
            // Fill the added key before validating old saved dictionaries.
            if (result?.Items != null)
                foreach (var p in result.Items.Values)
                    if (p?.UseAssignments == true) p.Bindings?.TryAdd(Gesture.LongHold, Control.R3);
            if (result?.Items?.ContainsKey(result.Selected ?? "") != true ||
                result.Items.Values.Any(p => p?.Shortcuts?.Length != 8 || p.Bindings == null ||
                    !p.Inputs.All(p.Bindings.ContainsKey))) return new();
            // Until v0.9 the same setting controlled both sticks. Zero was never
            // a valid speed, so a missing field can inherit the old setting once.
            foreach (var profile in result.Items.Values.Where(p => p.UseAssignments))
            {
                profile.MapSpeed = Math.Clamp(profile.MapSpeed == 0 ? profile.Sensitivity : profile.MapSpeed, 1, 100);
                if (profile.OldFit is { } old)
                {
                    if (old.Reliable) profile.Zoom.Samples.Add(new(0, old));
                    profile.OldFit = null;
                }
            }
            // Replace the previous 15 mm default once, keeping custom sizes
            // and allowing the user to select 15 mm again after upgrading.
            if (result.CircleRevision == 0 && result.CircleDiameterMm == 15) result.CircleDiameterMm = 10;
            result.CircleRevision = 1;
            return result;
        }
        catch (JsonException) { return new(); }
    }
}

[JsonSerializable(typeof(Profiles))]
internal partial class ProfileJson : JsonSerializerContext { }

public record struct Signal(Gesture Gesture, Control Control, Vector2? Deflection = null, bool End = false,
    bool Cancel = false, int SnapMs = 0, int ZoomDelta = 0);

// Positions and edge distances are in dp, times use Android's monotonic clock.
public interface IPenGestures
{
    bool NeedsTimer { get; }
    void Advance(long now);
    void Begin(Vector2 p, long now, bool button, Vector2 size);
    void Move(Vector2 p, long now, bool button);
    void Finish(Vector2 p, long now, bool button);
    void Hover(Vector2 p, long now, bool button, Vector2 size) { }
    void Leave() { }
    void ProximityChanged() => Leave();
    void Cancel();
}

public sealed class Gestures(Profile profile, Action<Signal> emit) : IPenGestures
{
    int HoldMs => profile.ShortHold;
    int DoubleMs => Math.Clamp(profile.TapGapMs, 100, 500);
    bool down, side, edge, consumed;
    long began, pendingUntil;
    Vector2 origin, previous;
    Gesture? drag;

    public bool NeedsTimer => pendingUntil != 0 || (down && !consumed && drag == null && !side);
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
        if (down && !consumed && !side && drag == null && now - began >= HoldMs && profile.Bindings[Gesture.Hold] != Control.Off)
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
        edge = p.X < 48 || p.Y < 48 || p.X > size.X - 48 || p.Y > size.Y - 48;
    }

    public void Move(Vector2 p, long now, bool button)
    {
        if (!down || consumed) return;
        if (drag == null) side |= button;
        var delta = p - origin;
        if (drag == null)
        {
            if (delta.Length() < (edge && !side ? Math.Clamp(profile.SwipeDp, 8, 60) : Math.Max(8, profile.DeadZone))) { Advance(now); return; }
            FlushTap();
            if (edge && !side)
            {
                if (delta.Length() < Math.Clamp(profile.SwipeDp, 8, 60)) return;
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
        else if (!consumed)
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
