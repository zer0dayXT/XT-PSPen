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
    View? bar, calibrator, guides;
    TextView? feedback;
    readonly Handler feedbackTimer = new(Looper.MainLooper!);
    bool dpadOnly;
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
                    ShowBar();
                }
                else if (!map.Matches(bounds.Width(), bounds.Height(), Rotation, Frame)) { Close(); Schedule(); }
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
        heldShortcut = null;
        shortcutKeys.Clear();
        Remove(ref guides);
        feedbackTimer.RemoveCallbacksAndMessages(null);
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
            if (map.Targets.Count == 0) { StartCalibration(false); return; }
            blockedOutput = false;
            controller = new Controller(map, SendToGame);
            profile = Storage.LoadProfiles(this).Active;
            reader = new PenReader(profile, Dispatch);
            Capture(true);
            mapping = true;
            if (profile.ShowSwipeZones)
            {
                var bands = new SwipeGuides(this);
                bands.SetZone(profile.SwipeWidth, game);
                var layout = Layout(-1, -1);
                layout.Title = "PSPen swipe guides";
                layout.Flags |= WindowManagerFlags.NotTouchable;
                guides = bands;
                wm.AddView(bands, layout);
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
        ReleaseShortcut(true);
        shortcutKeys.Clear();
        feedbackTimer.RemoveCallbacksAndMessages(null);
        feedback = null;
        Remove(ref bar);
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        if (mapping && profile.PenAndTouch)
        {
            row.AddView(GameButton(Control.Triangle, "△  Play/Pause", time: true));
            row.AddView(GameButton(Control.Triangle, "△  Speed", speed: true));
        }
        row.AddView(Tool(mapping ? "Pause pen" : "▶  PSPen", Toggle));
        row.AddView(Tool("↕", () => { dockBottom = !dockBottom; ShowBar(); }));
        if (!mapping)
        {
            row.AddView(Tool("Calibrate", () => StartCalibration(false)));
            row.AddView(Tool("D-pad setup", () => StartCalibration(true)));
            row.AddView(Tool("×", StopSession));
        }
        else
        {
            feedback = new TextView(this) { Text = "Shortcuts  ›", TextSize = 14, Gravity = GravityFlags.Center };
            feedback.SetTextColor(Color.ParseColor("#67E5C1"));
            feedback.SetBackgroundColor(Color.ParseColor("#EA0B1321"));
            row.AddView(feedback, new LinearLayout.LayoutParams(D(132), -1));
            foreach (var key in profile.Shortcuts.Where(k => k != Control.Off))
                row.AddView(GameButton(key, profile.PenAndTouch ? ShortcutLabel(key) : key.ToString()));
        }
        bar = row;
        var lp = Layout(-2, -2);
        lp.Y = dockBottom ? game.Bottom - D(104) : Math.Max(D(42), game.Top + D(8));
        wm.AddView(row, lp);
    }

    void ShowFeedback(Control control, string text)
    {
        if (feedback is not { } label) return;
        feedbackTimer.RemoveCallbacksAndMessages(null);
        label.Text = control == Control.Off ? "Off" : map.Ready(control) ? text : $"Set up {control}";
        feedbackTimer.PostDelayed(() => label.Text = "Shortcuts  ›", 1200);
    }

    void StartCalibration(bool onlyDpad)
    {
        dpadOnly = onlyDpad;
        index = dpadOnly ? Array.IndexOf(steps, Control.Up) : 0;
        radius = false;
        ShowCalibration();
    }

    void ShowCalibration()
    {
        Remove(ref bar);
        Remove(ref calibrator);
        int first = dpadOnly ? Array.IndexOf(steps, Control.Up) : 0;
        int end = dpadOnly ? Array.IndexOf(steps, Control.Right) + 1 : steps.Length;
        if (index >= end) { ShowBar(); return; }
        var key = steps[index];
        var canvas = new FrameLayout(this);
        canvas.SetBackgroundColor(Color.Argb(28, 0, 0, 0));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var prompt = key is Control.Left or Control.Right or Control.Up or Control.Down
            ? $"Tap D-pad {key}" : radius ? $"Tap outer edge of {key}" : $"Tap {key} center";
        row.AddView(Tool($"{index - first + 1}/{end - first}   {prompt}    ↕", () => { promptLow = !promptLow; ShowCalibration(); }));
        row.AddView(Tool("Skip", () => { index++; radius = false; ShowCalibration(); }));
        row.AddView(Tool("Back", () => { if (!radius) index = Math.Max(first, index - 1); radius = false; ShowCalibration(); }));
        row.AddView(Tool("Done", () => { Remove(ref calibrator); ShowBar(); }));
        canvas.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
            { TopMargin = (int)(map.Height * (promptLow ? .72 : .42)) });
        canvas.Touch += (_, a) =>
        {
            a.Handled = true;
            if (a.Event?.ActionMasked != MotionEventActions.Up) return;
            var point = new Vector2(a.Event.RawX, a.Event.RawY);
            if (!game.Contains((int)point.X, (int)point.Y)) return;
            if (radius)
            {
                if (Vector2.Distance(pendingCenter, point) / map.Height is < .01f or > .3f)
                { Toast.MakeText(this, "Tap the stick rim.", ToastLength.Short)!.Show(); return; }
                map.Place(key, pendingCenter);
                map.SetRadius(key, point);
                radius = false;
            }
            else
            {
                if (Calibration.IsStick(key)) { pendingCenter = point; radius = true; ShowCalibration(); return; }
                map.Place(key, point);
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
        if (signal.End)
        {
            controller?.Apply(signal);
            if (signal.Sustain) ShowFeedback(signal.Control, signal.Cancel ? "Cancelled" : "Released");
            missing = Control.Off;
            return;
        }
        if (!mapping) return;
        if (signal.Gesture is Gesture.SwipeUp or Gesture.SwipeDown or Gesture.SwipeLeft or Gesture.SwipeRight)
        {
            ShowFeedback(signal.Control, $"{signal.Gesture} → {signal.Control}");
            Android.Util.Log.Info("PSPen", $"{signal.Gesture} mapped to {signal.Control}, calibrated={map.Ready(signal.Control)}");
        }
        if (signal.Control == Control.Off) return;
        if (signal.Deflection == null && !RemoteFocused()) { Close(); return; }
        if (!map.Ready(signal.Control))
        {
            if (missing != signal.Control)
                Toast.MakeText(this, $"Calibrate {signal.Control} first.", ToastLength.Short)!.Show();
            missing = signal.Deflection == null ? Control.Off : signal.Control;
            return;
        }
        if (signal.Sustain) ShowFeedback(signal.Control, $"{signal.Control} down");
        controller?.Apply(signal);
    }

    public override void OnMotionEvent(MotionEvent? e)
    {
        if (e == null || !mapping) return;
        if (e.ActionMasked == MotionEventActions.Cancel)
        {
            ReleaseShortcut(true);
            reader?.Cancel();
            return;
        }
        if (e.GetToolType(0) != MotionEventToolType.Stylus) return;
        if (heldShortcut != null)
        {
            if (e.ActionMasked == MotionEventActions.Up) ReleaseShortcut(false);
            else if (e.ActionMasked == MotionEventActions.Down) ReleaseShortcut(true);
            else return;
            if (e.ActionMasked != MotionEventActions.Down) return;
        }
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
                    {
                        reader?.Cancel();
                        if (child is Button button && shortcutKeys.TryGetValue(button, out var key))
                        {
                            heldShortcut = button;
                            button.Pressed = true;
                            Dispatch(new(Gesture.Hold, key, Sustain: true));
                        }
                        else child.PerformClick();
                        return;
                    }
                }
            }
        }
        reader?.Read(e, (p - new Vector2(game.Left, game.Top)) / Density, new Vector2(game.Width(), game.Height()) / Density);
    }
}
