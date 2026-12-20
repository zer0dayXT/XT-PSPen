using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Views.Accessibility;
using Android.Views;
using Android.Runtime;
using Android.Graphics;
using PSPen.Core;
using System.Numerics;
using Rikka.Shizuku;

namespace PSPen.Droid;

[Service(Name = "com.zer0dayxt.pspen.PenService", Label = "PSPen",
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE", Exported = true)]
[IntentFilter(["android.accessibilityservice.AccessibilityService"])]
[MetaData("android.accessibilityservice", Resource = "@xml/pen_service")]
public partial class PenService : AccessibilityService
{
    internal const string Remote = "com.playstation.remoteplay";
    internal static PenService? Current { get; private set; }

    internal static bool Connected
    {
        get { try { return ShizukuClient.PingBinder(); } catch { return false; } }
    }

    internal static bool Authorized
    {
        get { try { return Connected && ShizukuClient.CheckSelfPermission() == 0; } catch { return false; } }
    }

    readonly Handler ui = new(Looper.MainLooper!);
    IWindowManager wm = null!;
    TouchOutput output = null!;
    Calibration map = new();
    Controller? controller;
    View? bar, calibrator, pointer;
    bool mapping, scheduled, radius, needsFullscreen, hidden, dockBottom, promptLow, blockedOutput;
    readonly Rect game = new();
    string Frame => $"{game.Left},{game.Top},{game.Right},{game.Bottom}";
    readonly Handler monitor = new(Looper.MainLooper!);
    Vector2 pendingCenter;
    int index;
    float Density => Resources!.DisplayMetrics!.Density;
    int D(int dp) => (int)(dp * Density);
    int Rotation => (int)((GetSystemService(DisplayService) as Android.Hardware.Display.DisplayManager)?.GetDisplay(0)?.Rotation ?? 0);
    static readonly Control[] steps = [Control.Cross, Control.LeftStick, Control.Circle, Control.RightStick, Control.Square, Control.Triangle,
        Control.Up, Control.Down, Control.Left, Control.Right, Control.L1, Control.R1, Control.L2, Control.R2, Control.Options, Control.Touchpad];

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Current = this;
        AirCommand.Mapping(false);
        wm = GetSystemService(WindowService)!.JavaCast<IWindowManager>()!;
        output = new TouchOutput(StopWithMessage);
        Schedule();
    }

    public override void OnDestroy()
    {
        Current = null;
        Close();
        ui.RemoveCallbacksAndMessages(null);
        base.OnDestroy();
    }

    public override bool OnUnbind(Intent? intent)
    {
        Close();
        Current = null;
        ui.RemoveCallbacksAndMessages(null);
        return base.OnUnbind(intent);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e) => Schedule();
    public override void OnInterrupt() => Close();

    public override void OnConfigurationChanged(Android.Content.Res.Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        Close();
        Schedule();
    }

    void Schedule()
    {
        if (scheduled || Current != this) return;
        scheduled = true;
        ui.Post(() =>
        {
            scheduled = false;
            if (Current != this) return;
            try
            {
                monitor.RemoveCallbacksAndMessages(null);
                if (!RemoteFocused()) { hidden = false; Close(); return; }
                if (hidden) return;
                monitor.PostDelayed(Schedule, 500);
                var bounds = wm.MaximumWindowMetrics.Bounds;
                if (bar == null && calibrator == null)
                {
                    map = Storage.LoadMap(this);
                    if (!map.Matches(bounds.Width(), bounds.Height(), Rotation, Frame))
                        map = new Calibration { Width = bounds.Width(), Height = bounds.Height(), Rotation = Rotation, WindowFrame = Frame };
                    if (map.Targets.Count == 0 && Storage.Preset(this, map) is { } preset)
                    {
                        map = preset;
                        if (Storage.LoadMap(this).Targets.Count == 0) Storage.SaveMap(this, map);
                    }
                    ShowBar();
                }
                else if (!map.Matches(bounds.Width(), bounds.Height(), Rotation, Frame)) { Close(); Schedule(); }
                else if ((mapping || measuringRange) && !Authorized) StopWithMessage("Shizuku disconnected.");
            }
            catch (Exception ex) { Android.Util.Log.Error("PSPen", ex.ToString()); Close(); }
        });
    }

    bool RemoteFocused()
    {
        if (GetSystemService(PowerService) is PowerManager { IsInteractive: false }) return false;
        if (GetSystemService(KeyguardService) is KeyguardManager { IsKeyguardLocked: true }) return false;
        using var window = Windows?.FirstOrDefault(w => w.IsFocused);
        if (window == null || window.DisplayId != 0) return false;
        using var root = window.GetRoot(0);
        if (root?.PackageName != Remote) { needsFullscreen = false; return false; }
        window.GetBoundsInScreen(game);
        var bounds = wm.MaximumWindowMetrics.Bounds;
        bool fits = bounds.Width() > bounds.Height() && game.Width() >= bounds.Width() * .95
            && game.Height() >= bounds.Height() * .90;
        if (!fits && !needsFullscreen)
            Toast.MakeText(this, "PSPen needs full-screen landscape. Maximize PS Remote Play.", ToastLength.Long)!.Show();
        needsFullscreen = !fits;
        return fits;
    }

    void Capture(bool on)
    {
        var info = ServiceInfo;
        if (info == null) return;
        info.MotionEventSources = on ? InputSourceType.Stylus : 0;
        SetServiceInfo(info);
    }

    void Close()
    {
        monitor.RemoveCallbacksAndMessages(null);
        EndTuning();
        CancelRange();
        if (mapping) Pause();
        Remove(ref calibrator);
        Remove(ref bar);
    }

    void Remove(ref View? v)
    {
        if (v == null) return;
        try { wm.RemoveViewImmediate(v); }
        catch (Java.Lang.IllegalArgumentException) { /* already detached */ }
        v = null;
    }

    void Pause()
    {
        mapping = false;
        StopScans();
        StopZoom();
        AirCommand.Mapping(false);
        Remove(ref pointer);
        reader?.Cancel();
        reader = null;
        controller?.Release(true);
        controller = null;
        output.Cancel();
        Notifications?.Cancel(71);
        Capture(false);
    }

    void StopWithMessage(string message)
    {
        Close();
        Toast.MakeText(this, message, ToastLength.Long)!.Show();
    }

    void Toggle()
    {
        if (mapping) Pause();
        else
        {
            if (!RemoteFocused()) { Close(); return; }
            if (!Authorized) { StopWithMessage("Authorize PSPen in Shizuku first."); return; }
            if (map.Targets.Count == 0) { StartCalibration(); return; }
            blockedOutput = false;
            controller = new Controller(map, SendToGame);
            session = Storage.LoadProfiles(this);
            profile = session.Active;
            reader = new PenReader(profile, Dispatch, SaveZoom);
            Android.Util.Log.Info("PSPen", $"Start {Frame}, rotation {Rotation}, {map.Targets.Count} targets, " +
                $"tap={profile.Bindings[Gesture.Tap]}, map speed={profile.MapSpeed}, sensitivity={profile.Sensitivity}, dead zone={profile.DeadZone}, travel={profile.Travel}");
            Capture(true);
            mapping = true;
            StartScans();
            AirCommand.Mapping(reader.UsesButtonInAir);
            if (reader.HasHover)
            {
                var lp = Layout(game.Width(), game.Height());
                lp.Title = "PSPen hover pointer";
                lp.Flags |= WindowManagerFlags.NotTouchable;
                lp.Gravity = GravityFlags.Left | GravityFlags.Top;
                lp.X = game.Left;
                lp.Y = game.Top;
                pointer = new HoverPointer(this);
                wm.AddView(pointer, lp);
            }
            ShowNotification();
        }
        ShowBar();
    }

    void SendToGame(Touch sample)
    {
        if (blockedOutput) return;
        if (sample.Phase == Phase.Down)
        {
            var x = (int)sample.Position.X;
            var y = (int)sample.Position.Y;
            int[] xy = new int[2];
            bar?.GetLocationOnScreen(xy);
            bool blocked = bar != null && x >= xy[0] && x < xy[0] + bar.Width && y >= xy[1] && y < xy[1] + bar.Height;
            if (blocked || !game.Contains(x, y) || Frame != map.WindowFrame)
            {
                blockedOutput = true;
                ui.Post(() =>
                {
                    if (mapping) Toggle();
                    Toast.MakeText(this, blocked ? "Move the toolbar with ↕ before starting." : "Check the window size and recalibrate.", ToastLength.Long)!.Show();
                });
                return;
            }
        }
        output.Send(sample);
    }

    WindowManagerLayoutParams Layout(int width, int height) => new(width, height,
        WindowManagerTypes.AccessibilityOverlay, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal |
        WindowManagerFlags.LayoutInScreen, Format.Translucent)
    {
        Gravity = GravityFlags.Top | GravityFlags.CenterHorizontal,
        Title = "PSPen controls",
        FitInsetsTypes = 0,
        LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Always
    };

    Button Tool(string name, System.Action action)
    {
        var button = new Button(this) { Text = name, TextSize = 14 };
        button.SetMinWidth(D(52));
        button.SetMinimumWidth(D(52));
        button.SetPadding(D(12), D(4), D(12), D(4));
        button.SetAllCaps(false);
        button.SetTextColor(Color.White);
        button.SetBackgroundColor(Color.ParseColor("#EA17304A"));
        button.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { Android.Util.Log.Error("PSPen", ex.ToString()); StopWithMessage("Reopen Remote Play to reconnect PSPen."); }
        };
        return button;
    }

    void ShowBar()
    {
        Remove(ref bar);
        zoomLabel = null;
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.AddView(Tool(mapping ? "Ⅱ  Pause" : "▶  PSPen", Toggle));
        row.AddView(Tool("↕", () => { dockBottom = !dockBottom; ShowBar(); }));
        if (!mapping)
        {
            static string SpeedLabel(Profile p) => p.UseAssignments ? $"Map {p.MapSpeed}%" : $"Stick {p.Sensitivity}%";
            var active = Storage.LoadProfiles(this).Active;
            var sensitivity = Tool(SpeedLabel(active), () => { });
            sensitivity.Clickable = false;
            void Adjust(bool increase)
            {
                Storage.AdjustSpeed(this, increase);
                ShowBar();
            }
            row.AddView(Tool("−", () => Adjust(false)));
            row.AddView(sensitivity);
            row.AddView(Tool("+", () => Adjust(true)));
            if (active.UseAssignments && active.PointToPan && Calibration.IsStick(active.Bindings[Gesture.Hover]))
                row.AddView(Tool(active.PanOnlyWhileMoving ? "Pan on move" : "Pan continuously", () =>
                {
                    var bank = Storage.LoadProfiles(this);
                    bank.Active.PanOnlyWhileMoving = !bank.Active.PanOnlyWhileMoving;
                    Storage.SaveProfiles(this, bank);
                    ShowBar();
                }));
            if (active.UseAssignments && active.SnapMs > 0 && Calibration.IsStick(active.Bindings[Gesture.Hover]))
                row.AddView(Tool(active.Tuned ? $"Snap ✓ {active.MapSpeed}%" : "Tune snap", TuneSnap));
            if (active.UseAssignments && active.Dial.Enabled)
                row.AddView(Tool("Tune zoom", TuneZoom));
            var suspects = map.SuspectTargets();
            if (suspects.Length > 0) row.AddView(Tool($"Repair {suspects.Length}", () =>
                BeginCalibration(steps.Where(suspects.Contains).ToArray())));
            row.AddView(Tool("Calibrate", StartCalibration));
            if (map.Targets.Count != 0) row.AddView(Tool("Check layout", CheckLayout));
            row.AddView(Tool("×", StopSession));
        }
        else
        {
            if (reader?.UsesButtonInAir == true || scanStatus != "")
            {
                zoomLabel = Tool(ZoomText(), () => { });
                zoomLabel.Clickable = false;
                row.AddView(zoomLabel);
            }
            foreach (var key in profile.Shortcuts.Where(k => k != Control.Off))
            {
                if (profile.UseAssignments && profile.Dial.Enabled && key is Control.L2 or Control.R2) continue;
                var button = Tool(key.ToString(), () =>
                {
                    if (RemoteFocused())
                    {
                        reader?.Cancel();
                        Dispatch(new(Gesture.Tap, key));
                    }
                    else Close();
                });
                if (!map.Ready(key)) button.SetTextColor(Color.ParseColor("#91A1B3"));
                row.AddView(button);
            }
        }
        bar = row;
        var lp = Layout(-2, -2);
        lp.Y = dockBottom ? game.Bottom - D(104) : Math.Max(D(42), game.Top + D(8));
        wm.AddView(row, lp);
    }

    Calibration draft = new();
    Control[] prompts = [];

    void StartCalibration() => BeginCalibration(steps);

    void BeginCalibration(Control[] targets)
    {
        draft = map.Copy();
        prompts = targets;
        index = 0;
        radius = false;
        ShowCalibration();
    }

    void ShowCalibration()
    {
        Remove(ref bar);
        Remove(ref calibrator);
        var complete = index >= prompts.Length;
        var key = complete ? Control.Off : prompts[index];
        var canvas = new FrameLayout(this);
        canvas.SetBackgroundColor(Color.Argb(28, 0, 0, 0));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var prompt = radius ? $"Tap outer edge of {key}" : $"Tap {key} center";
        var title = complete ? "Review targets" : $"{index + 1}/{prompts.Length}   {prompt}";
        if (complete) canvas.AddView(new TargetsView(this, draft, Density), new FrameLayout.LayoutParams(-1, -1));
        row.AddView(Tool($"{title}    ↕", () => { promptLow = !promptLow; ShowCalibration(); }));
        if (!complete) row.AddView(Tool("Skip", () => { index++; radius = false; ShowCalibration(); }));
        row.AddView(Tool("Back", () => { if (!radius) index = Math.Max(0, index - 1); radius = false; ShowCalibration(); }));
        row.AddView(Tool("Cancel", () => { Remove(ref calibrator); ShowBar(); }));
        row.AddView(Tool("Save", () =>
        {
            if (draft.Targets.Count == 0) return;
            Storage.SaveMap(this, draft);
            map = draft;
            Remove(ref calibrator);
            ShowBar();
        }));
        canvas.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
            { TopMargin = (int)(map.Height * (promptLow ? .72 : .42)) });
        canvas.Touch += (_, a) =>
        {
            a.Handled = true;
            if (complete || a.Event?.ActionMasked != MotionEventActions.Up) return;
            var point = new Vector2(a.Event.RawX, a.Event.RawY);
            if (!game.Contains((int)point.X, (int)point.Y)) return;
            if (radius)
            {
                if (Vector2.Distance(pendingCenter, point) / map.Height is < .01f or > .3f)
                { Toast.MakeText(this, "Tap the stick rim.", ToastLength.Short)!.Show(); return; }
                draft.Place(key, pendingCenter);
                draft.SetRadius(key, point);
                radius = false;
            }
            else
            {
                if (draft.Overlaps(key, point))
                {
                    Toast.MakeText(this, "Overlaps another target. Tap the button center again.", ToastLength.Short)!.Show();
                    return;
                }
                if (Calibration.IsStick(key)) { pendingCenter = point; radius = true; ShowCalibration(); return; }
                draft.Place(key, point);
            }
            index++;
            ShowCalibration();
        };
        calibrator = canvas;
        wm.AddView(canvas, Layout(-1, -1));
    }

    Profiles session = new();
    Profile profile = new();
    Button? zoomLabel;
    string ZoomText()
    {
        if (profile.UsingMap)
        {
            var cell = profile.Rate;
            string goal = profile.Dial.Requested == profile.Dial.Percent ? "" : $" → {profile.Dial.Requested}%";
            return $"Zoom ≈{profile.Dial.Percent}%{goal}  ·  {cell.Source} {cell.PixelsPerSecond(game.Width()):F0} px/s";
        }
        string rate = profile.TravelFit is { ConfirmedRate: true, FarMs: > 0 } fit
            ? $"≈{game.Width() * 500f / fit.FarMs:F0} px/s"
            : profile.Tuned ? "✓" : "~";
        var dial = profile.Dial;
        if (!dial.Enabled) return $"Zoom {profile.Zoom.Level:+0;-0;0} {rate}  {scanStatus}";
        double current = dial.Estimated;
        if (heldTrigger != 0)
            current += heldTrigger * (SystemClock.UptimeMillis() - triggerStarted) * 99.0 / dial.CommandRange(heldTrigger);
        int shown = (int)Math.Clamp(Math.Round(current), 1, 100);
        string request = dial.Requested != shown ? $" → {dial.Requested}%" : "";
        return $"Zoom ≈{shown}%{request}  {rate}  {scanStatus}";
    }
    void SaveZoom()
    {
        if (!mapping) return;
        Storage.SaveProfiles(this, session);
        if (zoomLabel != null) zoomLabel.Text = ZoomText();
        Android.Util.Log.Info("PSPen", $"{ZoomText()}, edge command {profile.SnapDuration(1)} ms at {profile.MapSpeed}%");
    }
    PenReader? reader;
    bool pulsing;
    Control missing;

    void Dispatch(Signal signal)
    {
        if (signal.Gesture == Gesture.ZoomTurn) { Turn(signal); return; }
        if (signal.End)
        {
            if (pulsing) { pulsing = false; observation = null; output.Cancel(); }
            controller?.Release(signal.Cancel);
            missing = Control.Off;
            return;
        }
        if (!mapping || signal.Control == Control.Off) return;
        observation = null;
        if ((signal.Deflection == null || signal.SnapMs > 0) && !RemoteFocused()) { Close(); return; }
        if (!map.Ready(signal.Control))
        {
            if (missing != signal.Control)
                Toast.MakeText(this, $"Calibrate {Calibration.Center(signal.Control)} first.", ToastLength.Short)!.Show();
            missing = signal.Deflection == null ? Control.Off : signal.Control;
            return;
        }
        if (signal.Deflection is { } v)
        {
            if (signal.SnapMs > 0)
            {
                Android.Util.Log.Info("PSPen", $"Snap {signal.SnapMs} ms at {profile.MapSpeed}%, {ZoomText()}");
                pulsing = true;
                Watch(Vector2.Normalize(v * new Vector2(profile.InvertX ? -1 : 1, profile.InvertY ? -1 : 1)));
                reader!.WaitForStick();
                controller!.Pulse(signal.Control, v, signal.SnapMs, sentMs =>
                {
                    pulsing = false;
                    FinishWatch(sentMs);
                    reader?.StickReleased(sentMs);
                });
            }
            else controller?.Drag(signal.Control, v);
        }
        else
        {
            if (signal.Gesture is Gesture.Clockwise or Gesture.Counterclockwise or Gesture.SideClockwise or
                Gesture.SideSwipeUp or Gesture.SideSwipeDown or Gesture.SwipeUp or Gesture.SwipeDown ||
                signal.Control is Control.L2 or Control.R2)
                Android.Util.Log.Info("PSPen", $"{signal.Gesture} -> {signal.Control}");
            if (signal.Control is Control.L2 or Control.R2 && reader?.SnapEnabled == true && (profile.UsingMap || profile.Zoom.Enabled))
            {
                var owner = reader;
                controller?.Press(signal.Control, () =>
                {
                    if (reader != owner || !mapping) return;
                    if (profile.UsingMap)
                    {
                        profile.Dial.Delivered(profile.Zoom, signal.Control == Control.R2 ? 1 : -1, 55);
                        profile.Dial.Requested = profile.Dial.Percent;
                    }
                    else profile.Zoom.Step(signal.Control);
                    SaveZoom();
                });
            }
            else controller?.Press(signal.Control);
        }
    }

    public override void OnMotionEvent(MotionEvent? e)
    {
        if (e == null || !mapping || e.GetToolType(0) != MotionEventToolType.Stylus) return;
        var p = new Vector2(e.RawX, e.RawY);
        bool hover = e.ActionMasked is MotionEventActions.HoverEnter or MotionEventActions.HoverMove;
        if (hover || e.ActionMasked is MotionEventActions.ButtonPress or MotionEventActions.ButtonRelease)
        {
            if (!profile.UseAssignments) return;
            if (!game.Contains((int)p.X, (int)p.Y))
            {
                (pointer as HoverPointer)?.ShowRing(false);
                reader?.Leave();
                return;
            }
            if (bar != null)
            {
                int[] pos = new int[2];
                bar.GetLocationOnScreen(pos);
                if (p.X >= pos[0] && p.X < pos[0] + bar.Width && p.Y >= pos[1] && p.Y < pos[1] + bar.Height)
                {
                    (pointer as HoverPointer)?.ShowRing(false);
                    reader?.Leave();
                    return;
                }
            }
        }
        (pointer as HoverPointer)?.ShowRing(hover, profile.PointToPan ? e : null);
        if (e.ActionMasked == MotionEventActions.Down)
        {
            if (!RemoteFocused()) { Close(); return; }
            if (bar is LinearLayout row)
            {
                for (int i = 0; i < row.ChildCount; i++)
                {
                    var child = row.GetChildAt(i)!;
                    int[] xy = new int[2];
                    child.GetLocationOnScreen(xy);
                    if (p.X >= xy[0] && p.X < xy[0] + child.Width && p.Y >= xy[1] && p.Y < xy[1] + child.Height)
                    { reader?.Cancel(); child.PerformClick(); return; }
                }
            }
        }
        reader?.Read(e, (p - new Vector2(game.Left, game.Top)) / Density, new Vector2(game.Width(), game.Height()) / Density);
    }
}
