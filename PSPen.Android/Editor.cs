using Android.Content;
using Android.Graphics;
using Android.Views;
using PSPen.Core;
using Rikka.Shizuku;
using LP = Android.Widget.LinearLayout.LayoutParams;
using System.Numerics;

namespace PSPen.Droid;

public partial class MainActivity
{
    void Slider(LinearLayout card, string name, int min, int max, int step, int value,
        Action<int> set, Func<int,string>? format = null)
    {
        format ??= Percent;
        var key = Row(card, 32);
        key.AddView(Text(name, 16), new LP(0, -2, 1));
        var readout = Text(format(value), 16, Accent, true);
        key.AddView(readout);
        var tint = Android.Content.Res.ColorStateList.ValueOf(Accent);
        var slider = new SeekBar(this) {
            Max = (max - min) / step,
            Progress = (Math.Clamp(value, min, max) - min) / step,
            ThumbTintList = tint, ProgressTintList = tint,
            ProgressBackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(C("#354861")),
            ContentDescription = name
        };
        slider.SetPadding(D(10), 0, D(10), 0);
        slider.ProgressChanged += (_, e) =>
        {
            if (!e.FromUser) return;
            int n = min + e.Progress * step;
            set(n);
            readout.Text = format(n);
            Save();
        };
        card.AddView(slider, new LP(-1, D(44)) { BottomMargin = D(6) });
    }

    void Toggle(LinearLayout parent, string title, bool value, Action<bool> update, bool redraw = false)
    {
        var row = Row(parent, 54);
        row.AddView(Text(title), new LP(0, -2, 1));
        var toggle = new Switch(this) { Checked = value, ContentDescription = title };
        void Paint(bool on)
        {
            toggle.ThumbTintList = Android.Content.Res.ColorStateList.ValueOf(on ? Accent : Muted);
            toggle.TrackTintList = Android.Content.Res.ColorStateList.ValueOf(on ?
                Color.Argb(112, Accent.R, Accent.G, Accent.B) : C("#37465B"));
        }
        Paint(value);
        toggle.CheckedChange += (_, e) =>
        {
            Paint(e.IsChecked);
            update(e.IsChecked);
            Save();
            if (redraw) Go(page);
        };
        row.AddView(toggle);
        row.Click += (_, _) => toggle.Toggle();
    }

    void LiveSlider(LinearLayout card) =>
        Slider(card, "Live tracking speed", 50, 350, 10, P.LiveSpeedPercent, v => P.LiveSpeedPercent = v, Factor);
    void HoverSlider(LinearLayout card) =>
        Slider(card, "Hover speed", 0, 100, 1, P.MapHoverSpeed, v => P.MapHoverSpeed = v,
            v => v == 0 ? "Off" : Percent(v));
    void CameraSlider(LinearLayout card) =>
        Slider(card, "Camera sensitivity", 25, 300, 5, P.CameraSensitivity, v => P.CameraSensitivity = v);
    void ZoomSlider(LinearLayout card) =>
        Slider(card, "Zoom per circle", 5, 100, 1, P.ZoomPerCircle, v => P.ZoomPerCircle = v);
    void SwipeSlider(LinearLayout card) =>
        Slider(card, "Swipe distance", 8, 60, 1, P.SwipeDp, v => P.SwipeDp = v, Dp);

    void Home(LinearLayout body, LinearLayout content)
    {
        var banner = new FrameLayout(this);
        banner.AddView(new Sky(this, ThemeStyle), new FrameLayout.LayoutParams(-1,-1));
        var header = Stack();
        header.SetGravity(GravityFlags.CenterVertical);
        header.SetPadding(D(Margin), D(Sidebar ? 44 : 8), D(Margin), D(14));
        Label(header, "ACTIVE PROFILE", 12, Accent, true).LetterSpacing = .19f;
        var title = Label(header, bank.Selected, Wide ? 56 : 40, White, true, 6);
        title.SetSingleLine();
        title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        Label(header, P.AutoStart ? "Automatic start in PXPlay" : "Manual start in PXPlay", 17, C("#CFDBED"), top: 4);
        Gap(header, 17);
        bool ready = lastStatus == "Ready for PXPlay";
        ButtonRow(header, ready ? "Open PXPlay" : "Finish setup", () =>
        {
            if (ready) Launch(PenService.Remote);
            else Go(Symbol.Setup);
        }, ready ? Symbol.Launch : Symbol.Arrow, true);
        banner.AddView(header, new FrameLayout.LayoutParams(-1,-1));
        body.AddView(banner, new LP(-1, D(Wide ? 355 : 300)));
        var (left, right) = Columns(content);
        var quick = Card(left, "Quick adjustments", Symbol.Setup);
        if (P.UseAssignments)
        {
            LiveSlider(quick);
            HoverSlider(quick);
            CameraSlider(quick);
            ZoomSlider(quick);
        }
        else
        {
            Slider(quick, "Stick sensitivity", 25, 250, 5, P.Sensitivity, v => P.Sensitivity = v);
            SwipeSlider(quick);
            Slider(quick, "Press duration", 200, 800, 25, P.PressMs, v => P.PressMs = v, Ms);
        }
        Line(quick);
        Link(quick, "All movement settings", "", () => Go(Symbol.Movement));

        var guide = Card(right, "Pen controls", Symbol.Pen);
        void Guide(string name, string command)
        {
            var row = Row(guide, 46);
            row.AddView(Text(name, 16, Muted), new LP(0,-2,1));
            row.AddView(Text(command, 16, White, true));
        }
        if (P.UseAssignments)
        {
            Guide("Tap on map", P.TapToMove ? "Aim" : P.Bindings[Gesture.Tap].ToString());
            Guide($"Hold {Ms(P.ShortHold)} and lift", P.Bindings[Gesture.Hold].ToString());
            Guide($"Hold {Seconds(P.LongHold)}", P.Bindings[Gesture.LongHold].ToString());
            Guide("Hold, then drag", "Rotate camera");
            Guide("Button + double tap", P.Bindings[Gesture.SideDoubleTap].ToString());
            Guide(P.PlainZoom ? "Draw a circle" : "Button + circle", "Zoom");
            Guide(P.PlainZoom ? "Button + circle" : "Draw a circle", "Game time");
        }
        else
            foreach (var g in P.Inputs.Take(6)) Guide(NameOf(g), P.Bindings[g].ToString());
        Line(guide);
        Link(guide, "Edit pen gestures", "", () => Go(Symbol.Pen));

        var tip = Row(content, -1);
        tip.SetPadding(D(6),D(10),D(6),D(12));
        Icon(tip, Symbol.Corner, Accent, 25, 16);
        tip.AddView(Text($"Hold the S Pen in the top-left 2 cm of the game for {Ms(P.CornerHoldMs)} to reveal the toolbar. Choose Live and share only PXPlay for video tracking.", 15, Muted), new LP(0,-2,1));
    }

    void Movement(LinearLayout content)
    {
        var (left, right) = Columns(content);
        if (!P.UseAssignments)
        {
            var sticks = Card(left, "Stick response", Symbol.Movement);
            Slider(sticks, "Sensitivity", 25, 250, 5, P.Sensitivity, v => P.Sensitivity = v);
            Slider(sticks, "Dead zone", 0, 32, 1, P.DeadZone, v => P.DeadZone = v, Dp);
            Slider(sticks, "Full travel", 40, 240, 1, P.Travel, v => P.Travel = v, Dp);
            Toggle(sticks, "Invert horizontal axis", P.InvertX, v => P.InvertX = v);
            Toggle(sticks, "Invert vertical axis", P.InvertY, v => P.InvertY = v);
            Toggle(sticks, "Native analog sticks", P.NativeSticks, v => P.NativeSticks = v);
            return;
        }
        var map = Card(left, "Tap to move", Symbol.Movement,
            "Live speeds up on clear, long routes and slows for the final approach. Standard controls start without screen sharing.");
        Toggle(map, "Tap to aim on the map", P.TapToMove, v => P.TapToMove = v);
        LiveSlider(map);
        Slider(map, "Standard map speed", 1, 100, 1, P.MapSpeed, v => P.MapSpeed = v);
        Slider(map, "Second tap for X", 100, 5000, 100, P.SelectWindowMs, v => P.SelectWindowMs = v, Seconds);
        Slider(map, "Selection radius", 4, 80, 1, P.SelectRadiusDp, v => P.SelectRadiusDp = v, Dp);
        Toggle(map, "Show Live tracking details", P.ShowTracking, v => P.ShowTracking = v);

        var hover = Card(right, "Hover pan", Symbol.Corner,
            "Hover away from the center to keep moving. Lift to stop, then tap for X.");
        HoverSlider(hover);
        Slider(hover, "Start delay", 0, 5000, 100, P.HoverDelayMs, v => P.HoverDelayMs = v, Seconds);
        Slider(hover, "Tap for X after lifting", 0, 5000, 100, P.HoverCrossMs, v => P.HoverCrossMs = v, v => v == 0 ? "Off" : Seconds(v));
        Slider(hover, "Center dead zone", 8, 48, 1, Math.Max(8,P.DeadZone), v => P.DeadZone = v, Dp);

        var turn = Card(right, "Camera rotation", Symbol.Orbit, "Hold the tip still, then drag without the button.");
        CameraSlider(turn);
        Slider(turn, "Rotation speed limit", 15, 100, 1, P.RightStickPercent, v => P.RightStickPercent = v);
        Slider(turn, "Hold before dragging", 80, 600, 20, P.CameraHoldMs, v => P.CameraHoldMs = v, Ms);
        Slider(turn, "Camera dead zone", 2, 12, 1, P.CameraDeadDp, v => P.CameraDeadDp = v, Dp);
        Slider(turn, "Full travel", 14, 100, 1, P.CameraTravelDp, v => P.CameraTravelDp = v, Dp);
    }

    void GesturesPage(LinearLayout content)
    {
        var (left, right) = Columns(content);
        var hold = Card(left, "Press & release", Symbol.Pen, P.UseAssignments ?
            "Release after the first threshold for Square. Continue holding for R3. A drag takes over if you move first." : null);
        Slider(hold, P.UseAssignments ? "Square press" : "Hold duration", 200, 800, 25, P.ShortHold, v => P.PressMs = v, Ms);
        if (P.UseAssignments)
            Slider(hold, "R3 hold", 900, 2500, 50, P.LongHold, v => P.LongPressMs = v, Ms);
        Slider(hold, "Time between taps", 100, 500, 10, P.TapGapMs, v => P.TapGapMs = v, Ms);
        if (P.UseAssignments)
            Slider(hold, "Button + double tap window", 150, 600, 10, P.ButtonGapMs, v => P.ButtonGapMs = v, Ms);
        Slider(hold, "Gamepad button duration", 35, 180, 5, P.ButtonMs, v => P.ButtonMs = v, Ms);
        Label(hold, "A shorter tap window reduces the wait before a single tap. Disable triple tap under button assignments for immediate map taps.", 14, Muted);

        var swipe = Card(right, "Swipes", Symbol.Movement, P.UseAssignments ?
            "Swipe anywhere for the D-pad. Hold the button and flick left or right for L1 or R1." :
            "Start near an edge for D-pad swipes.");
        SwipeSlider(swipe);
        if (P.UseAssignments)
            Slider(swipe, "Button flick time limit", 150, 500, 10, P.FlickMs, v => P.FlickMs = v, Ms);
        var bindings = Card(right, "Controller", Symbol.Setup);
        Link(bindings, "Button assignments", "Edit", () => EditBindings(false));
        Link(bindings, "Toolbar shortcuts", "Edit", () => EditBindings(true));
        Link(bindings, "Try pen gestures", "Test pad", Preview);
    }

    void ZoomPage(LinearLayout content)
    {
        var (left, right) = Columns(content);
        var dial = Card(left, "Circle zoom", Symbol.Orbit,
            "Draw clockwise to zoom in and counterclockwise to zoom out. Move faster for more trigger pressure.");
        ZoomSlider(dial);
        Slider(dial, "Minimum circle diameter", 0, 60, 1, P.CircleMm ?? 15, v => P.CircleMm = v,
            v => v == 0 ? "Off" : $"{v / 10f:0.0} cm");
        Toggle(dial, "Smooth analog zoom", P.Dial.Smooth, v => P.Dial.Smooth = v);
        Slider(dial, "System zoom estimate", 1, 100, 1, P.Dial.Percent, v =>
        {
            P.Dial.SetEstimate(P.Zoom, v);
            P.Dial.Anchor();
        });
        var time = Card(left, "Game time", Symbol.Clock,
            "Hold the S Pen button and draw clockwise for one speed step per turn, or counterclockwise to pause or resume.");
        Slider(time, "Speed change hold", 300, 1200, 25, P.TriangleHoldMs, v => P.TriangleHoldMs = v, Ms);
        Slider(time, "Pause or resume press", 50, 220, 5, P.TriangleTapMs, v => P.TriangleTapMs = v, Ms);

        var galaxy = Card(right, "Galaxy map", Symbol.Theme, "Auto switches between your galaxy and system zoom estimates. Choose the galaxy size once per profile.");
        var g = P.Galaxy;
        Link(galaxy, "Map detection", g.Mode.ToString(), () =>
            Choose("Map detection", Enum.GetNames<MapView>(), value => { g.Mode = Enum.Parse<MapView>(value); Save(); Render(); }));
        Link(galaxy, "Galaxy size", g.Size.ToString(), () =>
            Choose("Galaxy size", Enum.GetNames<GalaxySize>(), value =>
            {
                g.Size = Enum.Parse<GalaxySize>(value);
                g.RestoreTiming();
                Save();
                Render();
            }));
        Line(galaxy);
        Slider(galaxy, "Galaxy trigger time", 50, 180, 1, g.TimingPercent, v => { g.TimingPercent = v; g.RestoreTiming(); });
        Slider(galaxy, "Galaxy zoom estimate", 1, 100, 1, g.Dial.Percent, v => { g.Dial.SetEstimate(g.Zoom, v); g.Dial.Anchor(); });
        Label(galaxy, "Increase trigger time if a circle covers too little of the zoom range. Reset the estimate at either end using Zoom limits while paused.", 14, Muted);
    }

    void Appearance(LinearLayout content)
    {
        Label(content, "Choose a theme for " + bank.Selected + ".", 17, Muted);
        Gap(content, 22);
        var list = Stack(Wide);
        content.AddView(list);
        foreach (var key in Enum.GetValues<GameTheme>())
        {
            var theme = SpaceTheme.For(key);
            bool active = P.Theme == key;
            var panel = Stack();
            panel.Background = Shape(C("#111D30"), 18, active ? Accent : Edge);
            panel.SetPadding(D(5),D(5),D(5),D(14));
            list.AddView(panel, Wide ? new LP(0,-2,1) { RightMargin = D(12) } : new LP(-1, -2) { BottomMargin = D(18) });
            var sky = new Sky(this, theme, true) { Background = Shape(Ink, 14), ClipToOutline = true };
            panel.AddView(sky, new LP(-1, D(192)));
            var caption = Row(panel, 54);
            caption.SetPadding(D(15),0,D(8),0);
            caption.AddView(Text(theme.Name, 19, White, true), new LP(0,-2,1));
            if (active) Icon(caption, Symbol.Check, Accent, 22, 6);
            Label(panel, theme.Description, 14, Muted).SetPadding(D(15),0,0,D(8));
            Interactive(panel, () => { P.Theme = key; Save(); Render(); }, theme.Name + (active ? ", active" : ""));
        }
        Label(content, "Andromeda galaxy imagery courtesy of NASA/JPL-Caltech.", 14, Muted, top: 22);
        ButtonRow(content, "Return to overview", () => Go(Symbol.Home), Symbol.Arrow, true);
    }

    void Setup(LinearLayout content)
    {
        var (left, right) = Columns(content);
        var connectionCard = Card(left, "Connections", Symbol.Setup, "PSPen uses the PXPlay controller layout and your S Pen. Keep the stream full-screen in landscape outside DeX.");
        Link(connectionCard, "Accessibility", PenService.Current == null ? "Enable PSPen" : "Enabled",
            () => StartActivity(new Intent(Android.Provider.Settings.ActionAccessibilitySettings)));
        Link(connectionCard, "Shizuku", PenService.Authorized ? "Authorized" : PenService.Connected ? "Authorize" : "Start server", () =>
        {
            if (!PenService.Connected || ShizukuClient.ShouldShowRequestPermissionRationale() || PenService.Authorized)
                Launch("moe.shizuku.privileged.api");
            else ShizukuClient.RequestPermission(42);
        });
        bool notify = CheckSelfPermission(Android.Manifest.Permission.PostNotifications) == Android.Content.PM.Permission.Granted;
        Link(connectionCard, "Notifications", notify ? "Enabled" : "Enable", () =>
        {
            if (!notify && ShouldShowRequestPermissionRationale(Android.Manifest.Permission.PostNotifications))
                RequestPermissions([Android.Manifest.Permission.PostNotifications], 1);
            else StartActivity(new Intent(Android.Provider.Settings.ActionAppNotificationSettings)
                .PutExtra(Android.Provider.Settings.ExtraAppPackage, PackageName));
        });
        Line(connectionCard);
        Toggle(connectionCard, "Start with the PXPlay stream", P.AutoStart, v => P.AutoStart = v);
        Toggle(connectionCard, "Native analog sticks", P.NativeSticks, v => P.NativeSticks = v);
        ButtonRow(connectionCard, "Open PXPlay", () => Launch(PenService.Remote), Symbol.Launch, true);

        var tools = Card(right, "Hidden toolbar", Symbol.Corner, "Hold the pen in the top-left 2 cm of the screen to show the toolbar. Pause to check the controller layout. Use the notification to stop mapping.");
        Slider(tools, "Hold to reveal", 250, 1500, 50, P.CornerHoldMs, v => P.CornerHoldMs = v, Ms);
        if (P.UseAssignments)
            Label(tools, "For Live tracking, choose Live and share only PXPlay. Frames stay in memory. Pausing ends sharing.", 14, Muted);
        var profiles = Card(right, "Game profile", Symbol.Profile);
        Link(profiles, "Change or create", bank.Selected, ProfilesMenu);
        Link(profiles, "Restore profile defaults", "Reset", () =>
            new AlertDialog.Builder(this)!.SetTitle("Reset " + bank.Selected + "?")!
                .SetMessage("Reset controls and appearance for this profile. The PXPlay layout stays saved.")!
                .SetNegativeButton("Cancel", (_, _) => { })!.SetPositiveButton("Reset", (_, _) =>
                {
                    bank.Items[bank.Selected] = GamePresets.Create(P.Game);
                    Save();
                    Render();
                })!.Show());
        Label(profiles, "Changes save automatically on this tablet.", 14, Muted, top: 10);
    }

    static string NameOf(Gesture g) => g switch
    {
        Gesture.Hold => "Press and release", Gesture.LongHold => "Sustained press",
        Gesture.SideTap => "Button + tap", Gesture.DoubleTap => "Double tap",
        Gesture.TripleTap => "Triple tap", Gesture.SideDoubleTap => "Button + double tap",
        Gesture.Clockwise => "Button + clockwise", Gesture.Counterclockwise => "Button + counterclockwise",
        _ => g.ToString().Replace("SideSwipe", "Button + swipe ").Replace("Swipe", "Swipe ")
    };

    void EditBindings(bool shortcuts)
    {
        var scroll = new ScrollView(this);
        var list = Stack();
        list.SetPadding(D(24), D(6), D(24), D(12));
        scroll.AddView(list);
        var dialog = new AlertDialog.Builder(this)!.SetTitle(shortcuts ? "Toolbar shortcuts" : "Button assignments")!
            .SetView(scroll)!.SetPositiveButton("Done", (_, _) => Render())!.Create()!;
        void Bind(string title, Control key, Action<Control> change, bool stick = false)
        {
            var row = Row(list, 54);
            row.AddView(Text(title), new LP(0,-2,1));
            var value = Text(key.ToString(), 16, Accent);
            row.AddView(value);
            Icon(row, Symbol.Chevron, Muted, 20, 0);
            string[] choices = Enum.GetValues<Control>().Where(c => c == Control.Off || Calibration.IsStick(c) == stick)
                .Select(c => c.ToString()).ToArray();
            Interactive(row, () => Choose(title, choices, choice =>
            {
                value.Text = choice;
                change(Enum.Parse<Control>(choice));
                Save();
            }), title);
        }
        if (shortcuts)
        {
            for (int i = 0; i < P.Shortcuts.Length; i++)
            {
                int slot = i;
                Bind($"Slot {i + 1}", P.Shortcuts[i], c => P.Shortcuts[slot] = c);
            }
        }
        else
        {
            foreach (var g in P.Inputs)
            {
                if (P.UseAssignments && g is Gesture.SideClockwise or Gesture.SideSwipeUp or Gesture.SideSwipeDown or Gesture.SideDrag or Gesture.Hover) continue;
                Bind(NameOf(g), P.Bindings[g], c => P.Bindings[g] = c, g is Gesture.Drag or Gesture.SideDrag);
            }
        }
        dialog.Show();
    }

    void Preview()
    {
        var body = Stack();
        body.SetPadding(D(24),D(16),D(24),D(16));
        var label = Label(body, "Try the S Pen here. No input goes to the game.", 15, Accent);
        var pad = new View(this) { Background = Shape(C("#101A2C")) };
        float density = Resources!.DisplayMetrics!.Density;
        int steps = 0;
        var reader = preview = new PenReader(P, signal =>
        {
            if (signal.Gesture == Gesture.ZoomTurn)
            {
                steps += signal.ZoomDelta;
                label.Text = $"Zoom {P.ZoomSteps(steps):+0;-0;0}%";
                if (signal.End) steps = 0;
            }
            else label.Text = signal.End ? "Released" : $"{NameOf(signal.Gesture)}   →   {signal.Control}";
        }, bank);
        void Read(MotionEvent e)
        {
            if (e.GetToolType(0) == MotionEventToolType.Stylus)
                reader.Read(e, new Vector2(e.GetX(), e.GetY()) / density, new Vector2(pad.Width, pad.Height) / density);
        }
        pad.Touch += (_, a) => { a.Handled = true; if (a.Event != null) Read(a.Event); };
        pad.Hover += (_, a) => { if (a.Event != null) Read(a.Event); };
        body.AddView(pad, new LP(-1, D(270)) { TopMargin = D(16) });
        var dialog = new AlertDialog.Builder(this)!.SetTitle("Pen preview")!.SetView(body)!
            .SetPositiveButton("Done", (_, _) => { })!.Create()!;
        dialog.DismissEvent += (_, _) => { reader.Cancel(); preview = null; AirCommand.Preview(false); };
        dialog.Show();
    }
}
