using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Rikka.Shizuku;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

[Activity(Name = "com.zer0dayxt.pspen.geometry.MainActivity", MainLauncher = true, Exported = true)]
public partial class MainActivity : Activity
{
    static readonly Color Ink = Color.ParseColor("#0B1321"), Panel = Color.ParseColor("#152337"),
        Mint = Color.ParseColor("#67E5C1"), Subtle = Color.ParseColor("#ADC1D9"), White = Color.White;
    LinearLayout body = null!;
    TextView status = null!, telemetry = null!;
    readonly Handler ui = new(Looper.MainLooper!);
    TouchOutput? probe;
    int D(float dp) => (int)(dp * Resources!.DisplayMetrics!.Density + .5f);

    LinearLayout Stack(bool row = false) => new(this) { Orientation = row ? Orientation.Horizontal : Orientation.Vertical };
    GradientDrawable Shape(Color fill, int radius = 16)
    {
        var shape = new GradientDrawable();
        shape.SetColor(fill);
        shape.SetCornerRadius(D(radius));
        return shape;
    }

    TextView Label(LinearLayout parent, string text, int size = 16, Color? color = null, bool bold = false)
    {
        var label = new TextView(this) { Text = text, TextSize = size };
        label.SetTextColor(color ?? White);
        if (bold) label.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        label.SetPadding(0, D(5), 0, D(7));
        parent.AddView(label);
        return label;
    }

    LinearLayout Card(LinearLayout parent)
    {
        var card = Stack();
        card.Background = Shape(Panel);
        card.SetPadding(D(22), D(16), D(22), D(20));
        parent.AddView(card, new LinearLayout.LayoutParams(-1, -2) { BottomMargin = D(16) });
        return card;
    }

    Button ActionButton(LinearLayout parent, string text, Action run, bool primary = false)
    {
        var button = new Button(this) { Text = text, TextSize = 15, Background = Shape(primary ? Mint : Color.ParseColor("#263D58"), 12) };
        button.SetAllCaps(false);
        button.SetTextColor(primary ? Ink : White);
        button.SetPadding(D(16), 0, D(16), 0);
        button.Click += (_, _) => run();
        var lp = parent.Orientation == Orientation.Horizontal ? new LinearLayout.LayoutParams(0, D(50), 1) : new LinearLayout.LayoutParams(-1, D(50));
        lp.TopMargin = D(8);
        lp.RightMargin = D(8);
        parent.AddView(button, lp);
        return button;
    }

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var scroll = new ScrollView(this) { FillViewport = true };
        scroll.SetBackgroundColor(Ink);
        body = Stack();
        bool wide = Resources!.Configuration!.ScreenWidthDp >= 1200;
        int margin = D(wide ? 64 : 24);
        body.SetPadding(margin, D(46), margin, D(58));
        scroll.AddView(body);
        SetContentView(scroll);
        Label(body, "S PEN    /    PXPLAY", 13, Mint, true);
        Label(body, "PSPen Geometry 12", 36, White, true).SetPadding(0, 0, 0, D(22));
        var columns = Stack(wide);
        var primary = Stack();
        var secondary = Stack();
        body.AddView(columns);
        columns.AddView(primary, wide ? new LinearLayout.LayoutParams(0, -2, 1) { RightMargin = D(20) } : new LinearLayout.LayoutParams(-1, -2));
        columns.AddView(secondary, wide ? new LinearLayout.LayoutParams(0, -2, 1) : new LinearLayout.LayoutParams(-1, -2));
        var setup = Card(primary);
        Label(setup, "Connections", 22, White, true);
        Label(setup, "Use one controller at a time. In Accessibility, turn off PSPen and enable PSPen Geometry 12. In PXPlay, tap Live and share PXPlay only.", 16, Mint);
        status = Label(setup, "", 16, Subtle);
        var row = Stack(Resources.Configuration.ScreenWidthDp >= 570);
        setup.AddView(row);
        ActionButton(row, "Authorize Shizuku", () =>
        {
            if (!PenService.Connected || ShizukuClient.ShouldShowRequestPermissionRationale())
                Launch("moe.shizuku.privileged.api");
            else if (!PenService.Authorized) ShizukuClient.RequestPermission(42);
            else Toast.MakeText(this, "Already authorized", ToastLength.Short)!.Show();
        });
        ActionButton(row, "Accessibility", () => StartActivity(new Intent(Android.Provider.Settings.ActionAccessibilitySettings)));
        ActionButton(row, "Notifications", () => RequestPermissions([Android.Manifest.Permission.PostNotifications], 1));
        ActionButton(setup, "Open PXPlay", () => Launch(PenService.Remote), true);
        ProfileCard(primary);
        var diagnostics = Card(secondary);
        Label(diagnostics, "Pen diagnostics", 22, White, true);
        telemetry = Label(diagnostics, "Draw here with the S Pen. This test stays inside PSPen.", 16, Subtle);
        recognized = Label(diagnostics, "Gesture preview", 16, Mint);
        var pad = new HoverPointer(this) { Background = Shape(Ink) };
        int downs = 0, moves = 0, ups = 0, cancels = 0;
        Vector2? testOffset = null;
        Vector2 testOrigin = default;
        var counts = Label(diagnostics, "No test contacts yet", 14, Mint);
        ActionButton(diagnostics, "Test touch delivery", () =>
        {
            if (!PenService.Authorized || !HasWindowFocus)
            {
                counts.Text = "Authorize Shizuku to run this test.";
                return;
            }
            var visible = new Rect();
            if (!pad.GetLocalVisibleRect(visible) || visible.Height() < D(30))
            {
                counts.Text = "Scroll until the test area is visible.";
                return;
            }
            int[] xy = new int[2];
            pad.GetLocationOnScreen(xy);
            downs = moves = ups = cancels = 0;
            probe?.Cancel();
            var test = probe = new TouchOutput(message => counts.Text = message);
            testOffset = null;
            var point = new Vector2(xy[0] + visible.CenterX(), xy[1] + visible.CenterY());
            test.Send(new(Phase.Down, point));
            for (int i = 1; i <= 4; i++)
                ui.PostDelayed(() => { if (probe == test) test.Send(new(Phase.Move, point += new Vector2(D(12), 0))); }, i * 120);
            ui.PostDelayed(() => { if (probe == test) test.Send(new(Phase.Up, point)); }, 670);
        });
        void Preview(MotionEvent e)
        {
            if (e.GetToolType(0) == MotionEventToolType.Stylus)
            {
                pad.ShowRing(preview?.HasHover == true &&
                    e.ActionMasked is MotionEventActions.HoverEnter or MotionEventActions.HoverMove,
                    preview?.PointToPan == true ? e : null);
                var density = Resources!.DisplayMetrics!.Density;
                preview?.Read(e, new Vector2(e.GetX(), e.GetY()) / density, new Vector2(pad.Width, pad.Height) / density);
            }
            telemetry.Text = $"{e.GetToolType(0)}   •   {e.ActionMasked}      X {e.RawX:F0}   Y {e.RawY:F0}      Pressure {e.GetPressure(0):F2}      Button {e.ButtonState}";
        }
        pad.Hover += (_, args) =>
        {
            if (args.Event?.GetToolType(0) != MotionEventToolType.Stylus) return;
            Preview(args.Event);
            args.Handled = true;
        };
        pad.GenericMotion += (_, args) =>
        {
            if (args.Event?.GetToolType(0) != MotionEventToolType.Stylus ||
                args.Event.ActionMasked is not (MotionEventActions.ButtonPress or MotionEventActions.ButtonRelease)) return;
            Preview(args.Event);
            args.Handled = true;
        };
        pad.Touch += (_, args) =>
        {
            var e = args.Event!;
            Preview(e);
            if (testOffset is { } expected && e.ActionMasked == MotionEventActions.Move)
            {
                var observed = new Vector2(e.RawX, e.RawY) - testOrigin;
                if (observed.Length() > 1)
                {
                    Android.Util.Log.Info("PSPen", $"Pad diagonal expected {expected.X:F3},{expected.Y:F3} received {observed.X:F3},{observed.Y:F3}");
                    testOffset = null;
                }
            }
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down: downs++; break;
                case MotionEventActions.Move: moves++; break;
                case MotionEventActions.Up: ups++; break;
                case MotionEventActions.Cancel: cancels++; break;
            }
            counts.Text = $"Down {downs}    Move {moves}    Up {ups}    Cancel {cancels}";
            args.Handled = true;
            pad.Parent?.RequestDisallowInterceptTouchEvent(true);
        };
        diagnostics.AddView(pad, new LinearLayout.LayoutParams(-1, D(248)));
        ActionButton(diagnostics, "Test snap timing", () =>
        {
            var visible = new Rect();
            if (!PenService.Authorized || !HasWindowFocus || !pad.GetLocalVisibleRect(visible) ||
                visible.Width() < D(100) || visible.Height() < D(30))
            {
                counts.Text = "Check Shizuku and scroll until the pad is visible.";
                return;
            }
            int[] xy = new int[2];
            pad.GetLocationOnScreen(xy);
            var center = new Vector2(xy[0] + visible.CenterX(), xy[1] + visible.CenterY());
            var map = new Calibration { Width = Resources!.DisplayMetrics!.WidthPixels, Height = Resources.DisplayMetrics.HeightPixels };
            map.Place(Control.LeftStick, center);
            if (!map.SetRadius(Control.LeftStick, center + new Vector2(visible.Width() / 4, 0))) return;
            downs = moves = ups = cancels = 0;
            probe?.Cancel();
            var test = probe = new TouchOutput(message => counts.Text = message);
            var stick = new Controller(map, test.Send);
            testOrigin = center;
            testOffset = new Vector2(12.375f, -9.625f);
            var diagonal = testOffset.Value / (map.Radii[Control.LeftStick] * map.Height);
            stick.Pulse(Control.LeftStick, diagonal, 320, _ =>
            {
                testOffset = null;
                if (probe == test && HasWindowFocus) stick.Pulse(Control.LeftStick, -Vector2.UnitX, 40, _ => { });
            });
        });
    }

    void Launch(string package)
    {
        if (PackageManager!.GetLaunchIntentForPackage(package) is { } intent) StartActivity(intent);
        else Toast.MakeText(this, "App unavailable", ToastLength.Short)!.Show();
    }

    protected override void OnResume()
    {
        base.OnResume();
        LoadPreview();
        Refresh();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        AirCommand.Preview(hasFocus && preview?.UsesButtonInAir == true);
    }

    protected override void OnPause()
    {
        AirCommand.Preview(false);
        probe?.Cancel();
        preview?.Cancel();
        probe = null;
        ui.RemoveCallbacksAndMessages(null);
        base.OnPause();
    }

    void Refresh()
    {
        var bridge = PenService.Authorized ? "ready" : PenService.Connected ? "authorization needed" : "start server in Shizuku";
        var service = PenService.Current == null ? "turn PSPen on or restart it in Installed apps" : "ready";
        var notify = CheckSelfPermission(Android.Manifest.Permission.PostNotifications) == Android.Content.PM.Permission.Granted;
        status.Text = $"Shizuku  ·  {bridge}\nAccessibility  ·  {service}\nNotifications  ·  {(notify ? "on" : "off")}";
        ui.PostDelayed(Refresh, 1000);
    }
}
