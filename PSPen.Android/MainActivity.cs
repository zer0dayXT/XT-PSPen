using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using PSPen.Core;
using Rikka.Shizuku;
using LP = Android.Widget.LinearLayout.LayoutParams;

namespace PSPen.Droid;

[Activity(Name = "com.zer0dayxt.pspen.geometry.MainActivity", MainLauncher = true, Exported = true)]
public partial class MainActivity : Activity
{
    static Color C(string value) => Color.ParseColor(value);
    static readonly Color Ink = C("#080F1D"), White = C("#F3F7FF"), Muted = C("#A5B6CE"), Edge = C("#26344B");
    readonly Handler ui = new(Looper.MainLooper!);
    Profiles bank = null!;
    Profile P => bank.Active;
    SpaceTheme ThemeStyle => SpaceTheme.For(P.Theme);
    Color Accent => C(ThemeStyle.Accent);
    int D(float dp) => (int)(dp * Resources!.DisplayMetrics!.Density + .5f);
    bool Wide => Resources!.Configuration!.ScreenWidthDp >= 1030;
    bool Sidebar => Resources!.Configuration!.ScreenWidthDp >= 800;
    int Margin => Wide ? 48 : 22;
    Symbol page = Symbol.Home;
    TextView? connection;
    PenReader? preview;
    bool resumed;
    string? lastStatus;
    static string Percent(int value) => $"{value}%";
    static string Ms(int value) => $"{value} ms";
    static string Dp(int value) => $"{value} dp";
    static string Seconds(int value) => $"{value / 1000f:0.##} s";
    static string Factor(int value) => $"{value / 100f:0.0#}×";

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if (state != null) page = (Symbol)state.GetInt("page");
    }

    protected override void OnSaveInstanceState(Bundle state)
    {
        state.PutInt("page", (int)page);
        base.OnSaveInstanceState(state);
    }

    protected override void OnResume()
    {
        base.OnResume();
        resumed = true;
        bank = Storage.LoadProfiles(this);
        Render();
        CheckConnection();
    }

    protected override void OnPause()
    {
        resumed = false;
        preview?.Cancel();
        AirCommand.Preview(false);
        ui.RemoveCallbacksAndMessages(null);
        base.OnPause();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        AirCommand.Preview(resumed && hasFocus && preview?.UsesButtonInAir == true);
    }

    void Save() => Storage.SaveProfiles(this, bank);
    void Message(string text) => Toast.MakeText(this, text, ToastLength.Short)!.Show();
    void Launch(string package)
    {
        if (PackageManager!.GetLaunchIntentForPackage(package) is { } intent) StartActivity(intent);
        else Message("This app is unavailable.");
    }

    string Status() => PenService.Current == null ? "Enable accessibility" :
        !PenService.Connected ? "Start Shizuku" : !PenService.Authorized ? "Authorize Shizuku" : "Ready for PXPlay";

    void CheckConnection()
    {
        if (!resumed) return;
        var current = Status();
        if (lastStatus != current && page == Symbol.Setup) Render();
        if (connection != null)
        {
            connection.Text = "●   " + current;
            connection.SetTextColor(current == "Ready for PXPlay" ? C("#79E3BA") : C("#FFCC8F"));
        }
        lastStatus = current;
        ui.PostDelayed(CheckConnection, 1800);
    }

    LinearLayout Stack(bool row = false) => new(this) { Orientation = row ? Orientation.Horizontal : Orientation.Vertical };
    GradientDrawable Shape(Color fill, int radius = 16, Color? stroke = null)
    {
        var shape = new GradientDrawable();
        shape.SetColor(fill);
        shape.SetCornerRadius(D(radius));
        if (stroke.HasValue) shape.SetStroke(D(1), stroke.Value);
        return shape;
    }

    TextView Text(string text, int size = 16, Color? color = null, bool bold = false)
    {
        var t = new TextView(this) { Text = text, TextSize = size, Gravity = GravityFlags.CenterVertical };
        t.SetTextColor(color ?? White);
        t.SetTypeface(Typeface.Create(bold ? "sans-serif-medium" : "sans-serif", TypefaceStyle.Normal), TypefaceStyle.Normal);
        return t;
    }

    TextView Label(LinearLayout parent, string text, int size = 16, Color? color = null, bool bold = false, int top = 0)
    {
        var t = Text(text, size, color, bold);
        parent.AddView(t, new LP(-1, -2) { TopMargin = D(top) });
        return t;
    }

    void Gap(LinearLayout parent, int size) => parent.AddView(new View(this), new LP(1, D(size)));
    void Line(LinearLayout parent)
    {
        var line = new View(this);
        line.SetBackgroundColor(Edge);
        parent.AddView(line, new LP(-1, D(1)) { TopMargin = D(6), BottomMargin = D(6) });
    }
    void Icon(LinearLayout row, Symbol symbol, Color color, int size = 22, int space = 12)
        => row.AddView(new Glyph(this, symbol, color), new LP(D(size), D(size)) { RightMargin = D(space) });

    void Interactive(View v, Action click, string description)
    {
        v.Clickable = v.Focusable = true;
        v.ContentDescription = description;
        v.Foreground = new RippleDrawable(Android.Content.Res.ColorStateList.ValueOf(Color.Argb(44, 160, 194, 240)),
            null, Shape(Color.White, 12));
        v.Click += (_, _) => click();
    }

    LinearLayout Row(LinearLayout parent, int height = 50)
    {
        var row = Stack(true);
        row.SetGravity(GravityFlags.CenterVertical);
        parent.AddView(row, new LP(-1, height < 0 ? -2 : D(height)));
        return row;
    }

    LinearLayout Card(LinearLayout parent, string title, Symbol symbol, string? note = null)
    {
        var card = Stack();
        card.Background = Shape(C("#111D30"), 20, Edge);
        card.SetPadding(D(24), D(18), D(24), D(22));
        parent.AddView(card, new LP(-1, -2) { BottomMargin = D(20) });
        var row = Row(card, 38);
        Icon(row, symbol, Accent);
        row.AddView(Text(title, 20, White, true), new LP(0, -2, 1));
        if (note != null) Label(card, note, 14, Muted, top: 6);
        Gap(card, 10);
        return card;
    }

    (LinearLayout Left, LinearLayout Right) Columns(LinearLayout parent)
    {
        var row = Stack(Wide);
        parent.AddView(row, new LP(-1, -2));
        var left = Stack();
        var right = Stack();
        row.AddView(left, Wide ? new LP(0, -2, 1) { RightMargin = D(10) } : new LP(-1, -2));
        row.AddView(right, Wide ? new LP(0, -2, 1) { LeftMargin = D(10) } : new LP(-1, -2));
        return (left, right);
    }

    void ButtonRow(LinearLayout parent, string name, Action click, Symbol? icon = null, bool primary = false)
    {
        var btn = Stack(true);
        btn.SetGravity(GravityFlags.Center);
        btn.SetPadding(D(20), 0, D(20), 0);
        btn.Background = Shape(primary ? Accent : C("#203049"), 13);
        btn.AddView(Text(name, 16, primary ? Ink : White, true));
        if (icon is { } symbol)
            btn.AddView(new Glyph(this, symbol, primary ? Ink : White), new LP(D(20), D(20)) { LeftMargin = D(15) });
        Interactive(btn, click, name);
        parent.AddView(btn, new LP(primary ? -2 : -1, D(50)) { TopMargin = D(12) });
    }

    void Link(LinearLayout parent, string title, string value, Action click)
    {
        var row = Row(parent, 52);
        row.AddView(Text(title, 16), new LP(0, -2, 1));
        var text = Text(value, 15, Accent, true);
        text.SetMaxWidth(D(190));
        row.AddView(text);
        Icon(row, Symbol.Arrow, Muted, 17, 0);
        Interactive(row, click, $"{title}, {value}");
    }

    void Choose(string title, string[] choices, Action<string> select)
    {
        new AlertDialog.Builder(this)!.SetTitle(title)!.SetItems(choices, (_, e) => select(choices[e.Which]))!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }

    (Symbol Icon, string Label)[] Pages() => P.UseAssignments ?
        [(Symbol.Home,"Overview"),(Symbol.Movement,"Movement"),(Symbol.Pen,"Pen gestures"),
         (Symbol.Clock,"Zoom & time"),(Symbol.Theme,"Appearance"),(Symbol.Setup,"Setup")] :
        [(Symbol.Home,"Overview"),(Symbol.Movement,"Movement"),(Symbol.Pen,"Pen gestures"),
         (Symbol.Theme,"Appearance"),(Symbol.Setup,"Setup")];

    void Go(Symbol where) { page = where; Render(); }

    void Render()
    {
        preview?.Cancel();
        preview = null;
        AirCommand.Preview(false);
        lastStatus = Status();
        connection = null;
        var root = Stack(Sidebar);
        root.SetBackgroundColor(Ink);
        if (Sidebar)
        {
            var rail = new ScrollView(this) { FillViewport = true, VerticalScrollBarEnabled = false };
            rail.SetBackgroundColor(C("#0C1626"));
            var nav = Stack();
            nav.SetPadding(D(18), D(52), D(18), D(52));
            rail.AddView(nav);
            root.AddView(rail, new LP(D(Wide ? 252 : 208), -1));
            var brand = Row(nav, 55);
            brand.SetPadding(D(11), 0, 0, 0);
            Icon(brand, Symbol.Orbit, Accent, 39, 10);
            brand.AddView(Text("PSPen", 26, White, true));
            Gap(nav, 30);
            var active = Row(nav, 58);
            active.SetPadding(D(14),0,D(14),0);
            active.Background = Shape(C("#141F34"), 13, Edge);
            Icon(active, Symbol.Profile, Muted, 20);
            var name = Text(bank.Selected, 16, White, true);
            name.SetSingleLine();
            name.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            active.AddView(name, new LP(0,-2,1));
            Icon(active, Symbol.Chevron, Muted, 19, 0);
            Interactive(active, ProfilesMenu, "Switch profile");
            Gap(nav, 32);
            foreach (var item in Pages())
            {
                var tab = Row(nav, 54);
                bool selected = page == item.Icon;
                if (selected) tab.Background = Shape(C(ThemeStyle.Shade), 13, Color.Argb(65, Accent.R, Accent.G, Accent.B));
                var fg = selected ? Accent : Muted;
                tab.SetPadding(D(16), 0, 0, 0);
                Icon(tab, item.Icon, fg, 22, 14);
                tab.AddView(Text(item.Label, 16, fg, selected));
                Interactive(tab, () => Go(item.Icon), item.Label);
                Gap(nav, 7);
            }
            nav.AddView(new View(this), new LP(-1, 0, 1));
            Gap(nav, 24);
            Line(nav);
            connection = Label(nav, "●   " + lastStatus, 14, lastStatus == "Ready for PXPlay" ? C("#79E3BA") : C("#FFCC8F"), true, 10);
            connection.SetPadding(D(12), D(10), 0, D(10));
            Interactive(connection, () => Go(Symbol.Setup), "Connections");
        }
        else
        {
            var nav = Row(root, 94);
            nav.SetPadding(D(18),D(28),D(18),0);
            Icon(nav, Symbol.Orbit, Accent, 29);
            var menu = Text("PSPen   ▾", 19, White, true);
            nav.AddView(menu, new LP(0, -1, 1));
            Interactive(menu, () => Choose("PSPen", Pages().Select(p => p.Label).ToArray(),
                label => Go(Pages().First(p => p.Label == label).Icon)), "Navigation");
            var profile = Text(bank.Selected + "   ▾", 16, Accent);
            nav.AddView(profile, new LP(-2,-1));
            Interactive(profile, ProfilesMenu, "Switch profile");
        }
        var scroller = new ScrollView(this) { FillViewport = true, VerticalScrollBarEnabled = false };
        var body = Stack();
        scroller.AddView(body);
        root.AddView(scroller, Sidebar ? new LP(0,-1,1) : new LP(-1,0,1));
        var content = Stack();
        content.SetPadding(D(Margin),0,D(Margin),D(64));
        if (page == Symbol.Home) Home(body, content);
        else
        {
            Gap(content, Sidebar ? 64 : 14);
            Label(content, bank.Selected.ToUpperInvariant(), 13, Accent, true).LetterSpacing = .15f;
            Label(content, Pages().First(p => p.Icon == page).Label, 34, White, true, 8);
            Gap(content, 28);
            switch (page)
            {
                case Symbol.Movement: Movement(content); break;
                case Symbol.Pen: GesturesPage(content); break;
                case Symbol.Clock: ZoomPage(content); break;
                case Symbol.Theme: Appearance(content); break;
                case Symbol.Setup: Setup(content); break;
            }
        }
        body.AddView(content);
        SetContentView(root);
    }

    void ProfilesMenu()
    {
        var keys = bank.Items.Keys.ToArray();
        Choose("Game profiles", [..keys, "＋  New profile", "＋  Duplicate current"], name =>
        {
            if (bank.Items.ContainsKey(name))
            {
                bank.Selected = name;
                Save();
                Go(Symbol.Home);
                return;
            }
            if (name.EndsWith("current")) NewProfile(P.Game, true);
            else Choose("Control layout", ["Stellaris", "Standard gamepad"],
                choice => NewProfile(choice == "Stellaris" ? GameKind.Stellaris : GameKind.Standard, false));
        });
    }

    void NewProfile(GameKind game, bool copy)
    {
        var name = new EditText(this) { Hint = "Game or profile name" };
        name.SetSingleLine();
        new AlertDialog.Builder(this)!.SetTitle(copy ? "Duplicate profile" : "New profile")!.SetView(name)!
            .SetPositiveButton("Create", (_, _) =>
            {
                var source = copy ? Profiles.Decode(bank.Encode()).Active : null;
                if (!bank.AddGame(name.Text ?? "", game))
                {
                    Message("Use a unique name of 1–32 characters.");
                    return;
                }
                if (source != null) bank.Items[bank.Selected] = source;
                Save();
                Go(Symbol.Home);
            })!.SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }
}
