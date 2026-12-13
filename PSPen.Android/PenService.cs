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
    View? bar, calibrator;
    bool mapping, scheduled, radius;
    int index;
    float Density => Resources!.DisplayMetrics!.Density;
    int D(int dp) => (int)(dp * Density);
    int Rotation => (int)(Display?.Rotation ?? 0);
    static readonly Control[] steps = [Control.Cross, Control.LeftStick, Control.Circle, Control.RightStick, Control.Square, Control.Triangle,
        Control.Up, Control.Down, Control.Left, Control.Right, Control.L1, Control.R1, Control.L2, Control.R2, Control.Options, Control.Touchpad];

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Current = this;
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
                if (!RemoteFocused()) { Close(); return; }
                var bounds = wm.MaximumWindowMetrics.Bounds;
                if (bar == null)
                {
                    map = Storage.LoadMap(this);
                    if (!map.Matches(bounds.Width(), bounds.Height(), Rotation))
                        map = new Calibration { Width = bounds.Width(), Height = bounds.Height(), Rotation = Rotation };
                    ShowBar();
                }
                else if (!map.Matches(bounds.Width(), bounds.Height(), Rotation)) Close();
                else if (mapping && !Authorized) StopWithMessage("Shizuku disconnected.");
            }
            catch (Exception ex) { Android.Util.Log.Error("PSPen", ex.ToString()); Close(); }
        });
    }

    bool RemoteFocused()
    {
        if (GetSystemService(KeyguardService) is KeyguardManager { IsKeyguardLocked: true }) return false;
        using var window = Windows?.FirstOrDefault(w => w.IsFocused);
        if (window == null || window.DisplayId != 0) return false;
        using var root = window.GetRoot(0);
        if (root?.PackageName != Remote) return false;
        using var frame = new Rect();
        window.GetBoundsInScreen(frame);
        var bounds = wm.MaximumWindowMetrics.Bounds;
        return bounds.Width() > bounds.Height() && frame.Width() >= bounds.Width() * .95
            && frame.Height() >= bounds.Height() * .90;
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
        if (mapping) Pause();
        Remove(ref calibrator);
        Remove(ref bar);
    }

    void Remove(ref View? v)
    {
        if (v == null) return;
        if (v.IsAttachedToWindow) wm.RemoveViewImmediate(v);
        v = null;
    }

    void Pause()
    {
        mapping = false;
        reader?.Cancel();
        reader = null;
        controller?.Release(true);
        controller = null;
        output.Cancel();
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
            controller = new Controller(map, output.Send);
            profile = Storage.LoadProfiles(this).Active;
            reader = new PenReader(profile, Dispatch);
            Capture(true);
            mapping = true;
        }
        ShowBar();
    }

    WindowManagerLayoutParams Layout(int width, int height) => new(width, height,
        WindowManagerTypes.AccessibilityOverlay, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal |
        WindowManagerFlags.LayoutInScreen, Format.Translucent)
    {
        Gravity = GravityFlags.Top | GravityFlags.CenterHorizontal,
        FitInsetsTypes = 0,
        LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Always
    };

    Button Tool(string name, System.Action action)
    {
        var button = new Button(this) { Text = name, TextSize = 14 };
        button.SetAllCaps(false);
        button.SetTextColor(Color.White);
        button.SetBackgroundColor(Color.ParseColor("#EA17304A"));
        button.Click += (_, _) => action();
        return button;
    }

    void ShowBar()
    {
        Remove(ref bar);
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.AddView(Tool(mapping ? "Ⅱ  Pause" : "▶  PSPen", Toggle));
        if (!mapping) row.AddView(Tool("Calibrate", StartCalibration));
        bar = row;
        var lp = Layout(-2, -2);
        lp.Y = D(28);
        wm.AddView(row, lp);
    }

    void StartCalibration()
    {
        index = 0;
        radius = false;
        ShowCalibration();
    }

    void ShowCalibration()
    {
        Remove(ref bar);
        Remove(ref calibrator);
        if (index >= steps.Length) { ShowBar(); return; }
        var key = steps[index];
        var canvas = new FrameLayout(this);
        canvas.SetBackgroundColor(Color.Argb(28, 0, 0, 0));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var prompt = radius ? $"Tap outer edge of {key}" : $"Tap {key} center";
        row.AddView(Tool($"{index + 1}/{steps.Length}   {prompt}", () => { }));
        row.AddView(Tool("Skip", () => { index++; radius = false; ShowCalibration(); }));
        row.AddView(Tool("Back", () => { if (!radius) index = Math.Max(0, index - 1); radius = false; ShowCalibration(); }));
        row.AddView(Tool("Done", () => { Remove(ref calibrator); ShowBar(); }));
        canvas.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal) { TopMargin = D(32) });
        canvas.Touch += (_, a) =>
        {
            a.Handled = true;
            if (a.Event?.ActionMasked != MotionEventActions.Up) return;
            var point = new Vector2(a.Event.RawX, a.Event.RawY);
            if (radius)
            {
                if (!map.SetRadius(key, point)) { Toast.MakeText(this, "Tap closer to the stick rim.", ToastLength.Short)!.Show(); return; }
                radius = false;
            }
            else
            {
                map.Place(key, point);
                if (Calibration.IsStick(key)) { map.Radii.Remove(key); radius = true; ShowCalibration(); return; }
            }
            Storage.SaveMap(this, map);
            index++;
            ShowCalibration();
        };
        calibrator = canvas;
        wm.AddView(canvas, Layout(-1, -1));
    }

    Profile profile = new();
    PenReader? reader;
    Control missing;

    void Dispatch(Signal signal)
    {
        if (signal.End) { controller?.Release(signal.Cancel); missing = Control.Off; return; }
        if (!mapping || signal.Control == Control.Off) return;
        if (!map.Ready(signal.Control))
        {
            if (missing != signal.Control)
                Toast.MakeText(this, $"Calibrate {signal.Control} first.", ToastLength.Short)!.Show();
            missing = signal.Deflection == null ? Control.Off : signal.Control;
            return;
        }
        if (signal.Deflection is { } v) controller?.Drag(signal.Control, v);
        else controller?.Press(signal.Control);
    }

    public override void OnMotionEvent(MotionEvent? e)
    {
        if (e == null || !mapping || e.GetToolType(0) != MotionEventToolType.Stylus) return;
        var p = new Vector2(e.RawX, e.RawY);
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
                    { child.PerformClick(); return; }
                }
            }
        }
        reader?.Read(e, p / Density, new Vector2(map.Width, map.Height) / Density);
    }
}
