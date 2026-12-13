using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Rikka.Shizuku;

namespace PSPen.Droid;

[Activity(Name = "com.zer0dayxt.pspen.MainActivity", MainLauncher = true, Exported = true)]
public partial class MainActivity : Activity
{
    static readonly Color Ink = Color.ParseColor("#0B1321"), Panel = Color.ParseColor("#152337"),
        Mint = Color.ParseColor("#67E5C1"), Subtle = Color.ParseColor("#ADC1D9"), White = Color.White;
    LinearLayout body = null!;
    TextView status = null!, telemetry = null!;
    readonly Handler ui = new(Looper.MainLooper!);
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
        body.SetPadding(D(48), D(46), D(48), D(58));
        scroll.AddView(body);
        SetContentView(scroll);
        Label(body, "PSPen", 36, White, true);
        Label(body, "STELLARIS    /    PS REMOTE PLAY", 13, Mint, true);
        var setup = Card(body);
        Label(setup, "Connections", 22, White, true);
        status = Label(setup, "", 16, Subtle);
        var row = Stack(true);
        setup.AddView(row);
        ActionButton(row, "Authorize Shizuku", () =>
        {
            if (!PenService.Connected || ShizukuClient.ShouldShowRequestPermissionRationale())
                Launch("moe.shizuku.privileged.api");
            else if (!PenService.Authorized) ShizukuClient.RequestPermission(42);
            else Toast.MakeText(this, "Already authorized", ToastLength.Short)!.Show();
        });
        ActionButton(row, "Accessibility settings", () => StartActivity(new Intent(Android.Provider.Settings.ActionAccessibilitySettings)));
        ActionButton(row, "Notifications", () => RequestPermissions([Android.Manifest.Permission.PostNotifications], 1));
        ActionButton(row, "Open Remote Play", () => Launch(PenService.Remote), true);
        var diagnostics = Card(body);
        Label(diagnostics, "Pen diagnostics", 22, White, true);
        telemetry = Label(diagnostics, "Draw here with the S Pen. This test stays inside PSPen.", 16, Subtle);
        var pad = new View(this) { Background = Shape(Ink) };
        pad.Touch += (_, args) =>
        {
            var e = args.Event!;
            telemetry.Text = $"{e.GetToolType(0)}   •   {e.ActionMasked}      X {e.RawX:F0}   Y {e.RawY:F0}      Pressure {e.GetPressure(0):F2}      Button {e.ButtonState}";
            args.Handled = true;
            pad.Parent?.RequestDisallowInterceptTouchEvent(true);
        };
        diagnostics.AddView(pad, new LinearLayout.LayoutParams(-1, D(248)));
    }

    void Launch(string package)
    {
        if (PackageManager!.GetLaunchIntentForPackage(package) is { } intent) StartActivity(intent);
        else Toast.MakeText(this, "App unavailable", ToastLength.Short)!.Show();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Refresh();
    }

    protected override void OnPause()
    {
        ui.RemoveCallbacksAndMessages(null);
        base.OnPause();
    }

    void Refresh()
    {
        var bridge = PenService.Authorized ? "ready" : PenService.Connected ? "authorization needed" : "start server in Shizuku";
        var service = PenService.Current == null ? "enable PSPen in Installed apps" : "ready";
        var notify = CheckSelfPermission(Android.Manifest.Permission.PostNotifications) == Android.Content.PM.Permission.Granted;
        status.Text = $"Shizuku  ·  {bridge}        Accessibility  ·  {service}        Notifications  ·  {(notify ? "on" : "off")}";
        ui.PostDelayed(Refresh, 1000);
    }
}
