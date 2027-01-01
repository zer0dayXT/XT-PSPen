using Android.Graphics;
using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class MainActivity
{
    TextView selected = null!, recognized = null!, instructions = null!;
    PenReader? preview;

    void ProfileCard(LinearLayout parent)
    {
        var card = Card(parent);
        selected = Label(card, "", 21, White, true);
        instructions = Label(card, "", 16, Mint);
        Label(card, "Maximize PXPlay in landscape with the controller visible. Tap ▶ PSPen and use gestures anywhere outside the toolbar. Pause and tap − or + to adjust map movement.", 15, Subtle);
        Label(card, "Pause returns the pen to PXPlay. Use Check layout to compare saved targets with the visible controls. Use × to hide the toolbar until you switch apps.", 15, Subtle);
        var row = Stack(true);
        card.AddView(row);
        ActionButton(row, "Switch profile", () =>
        {
            var profiles = Storage.LoadProfiles(this);
            var names = profiles.Items.Keys.ToArray();
            Choose("Active profile", names, name =>
            {
                profiles.Selected = name;
                Save(profiles);
            });
        });
        ActionButton(row, "Edit mappings", () => Edit(Storage.LoadProfiles(this)), true);
        ActionButton(card, "New game profile", () =>
            Choose("Choose game rules", ["Stellaris", "Standard gamepad"], choice =>
            {
                var name = new EditText(this) { Hint = "Game or profile name" };
                name.SetSingleLine();
                new AlertDialog.Builder(this)!.SetTitle(choice)!.SetView(name)!
                    .SetPositiveButton("Create", (_, _) =>
                    {
                        var bank = Storage.LoadProfiles(this);
                        var game = choice == "Stellaris" ? GameKind.Stellaris : GameKind.Standard;
                        if (!bank.AddGame(name.Text ?? "", game))
                        {
                            Toast.MakeText(this, "Use a unique name of 1–32 characters.", ToastLength.Long)!.Show();
                            return;
                        }
                        Save(bank);
                        Edit(bank);
                    })!.SetNegativeButton("Cancel", (_, _) => { })!.Show();
            }));
        ActionButton(card, "Explore camera map", ShowCameraMap);
    }

    void ShowCameraMap()
    {
        var p = Storage.LoadProfiles(this).Active;
        if (!p.UseAssignments || !Calibration.IsStick(p.Bindings[Gesture.Hover]))
        {
            Toast.MakeText(this, "Select a profile with hover mapped to a stick.", ToastLength.Short)!.Show();
            return;
        }
        var body = Stack();
        body.SetPadding(D(24), D(8), D(24), D(22));
        var scroll = new ScrollView(this);
        scroll.AddView(body);
        int width = Storage.LoadMap(this).Width;
        if (width <= 0) width = Resources!.DisplayMetrics!.WidthPixels;
        var stick = p.Bindings[Gesture.Hover];
        int zoom = p.CurrentDial.Percent, speed = p.MapSpeed, pixels = width / 4;
        Label(body, $"{stick}   ·   {p.CurrentRates.Samples.Count(s => s.Stick == stick)} measured cells of 10,000", 16, Mint);
        Label(body, "Preview only. Model values assume proportional stick response. Use Tune snap to add a landmark measurement.", 14, Subtle);
        var readout = Label(body, "", 18, White, true);
        void RefreshRate()
        {
            var drive = p.CurrentRates.Plan(stick, zoom, speed, p.SnapMs);
            var rate = drive.Rate;
            double distance = pixels * 2.0 / width;
            string limit = rate.Milliseconds(distance) > SnapTravel.ConfirmedLimitMs ? " (limited)" : "";
            readout.Text = p.SnapMs == 0 ? "Snap is off" :
                $"{(drive.Limited ? "Limited" : rate.Source.ToString())}   ·   {rate.PixelsPerSecond(width):N0} px/s   ·   Stick {drive.StickPercent:F1}%\n{pixels} px in {rate.Duration(distance)} ms{limit}";
        }
        void Scale(string name, string unit, int max, int value, Action<int> set)
        {
            var caption = Label(body, $"{name}   {value}{unit}");
            var slider = new SeekBar(this) { Max = max - 1, Progress = value - 1 };
            slider.ProgressChanged += (_, e) =>
            {
                caption.Text = $"{name}   {e.Progress + 1}{unit}";
                set(e.Progress + 1);
                RefreshRate();
            };
            body.AddView(slider, new LinearLayout.LayoutParams(-1, D(48)));
        }
        Scale("Zoom", "%", 100, zoom, v => zoom = v);
        Scale("Map speed", "%", 100, speed, v => speed = v);
        Scale("Distance from center", " px", width * 3 / 5, pixels, v => pixels = v);
        RefreshRate();
        new AlertDialog.Builder(this)!.SetTitle("Offline camera map")!.SetView(scroll)!
            .SetPositiveButton("Done", (_, _) => { })!.Show();
    }

    void LoadPreview()
    {
        var profiles = Storage.LoadProfiles(this);
        var map = Storage.LoadMap(this);
        int suspects = map.SuspectTargets().Length;
        var speed = profiles.Active.UseAssignments ? $"Live {profiles.Active.LiveSpeedPercent/100f:F1}×    /    Hover {profiles.Active.MapHoverSpeed}%" : $"Stick {profiles.Active.Sensitivity}%";
        selected.Text = profiles.Selected + "    /    " + map.Targets.Count + " saved targets    /    " + speed +
            (suspects > 0 ? $"\nOverlapping targets. Tap Repair {suspects} in PXPlay." : "");
        var hover = profiles.Active.PointToPan
            ? profiles.Active.PanOnlyWhileMoving
                ? "Move the pen to pan toward it. Hold still to aim."
                : "Keep hovering to pan toward the pen. Lift or return to center to stop."
            : "Move to pan. The ring marks the center. Stop moving or lift away to stop.";
        string snap = profiles.Active.UseAssignments && profiles.Active.SnapMs > 0 && Calibration.IsStick(profiles.Active.Bindings[Gesture.Hover])
            ? "Click in the air for one pan. Hold still, then tap to select at the crosshairs. " +
              (profiles.Active.UsingMap ? "Offline camera map active. " :
                profiles.Active.CurrentZoom.Enabled ? "Snap adapts to L2/R2 zoom and quick corrections. " :
                profiles.Active.Tuned ? "Snap tuned for this speed. " : "Use Tune snap on the paused toolbar. ") : "";
        if (profiles.Active.UsingMap && profiles.Active.TapToMove)
            snap = "Fleet ✓ or Fleet on · Tap to aim. Tap the same spot or the center again for X. Hold for Square. A quick double tap anywhere exits with Circle.\n";
        instructions.Text = profiles.Active.UseAssignments
            ? $"Hover for {profiles.Active.HoverDelayMs / 1000.0:F1} s. {hover} Swipe anywhere for the D-pad.\n" +
              snap + (profiles.Active.Dial.Enabled
                ? (profiles.Active.ButtonZoom ? "Hold the button and draw" : "Draw") +
                    $" ↻ to zoom in or ↺ to zoom out. One turn requests {profiles.Active.ZoomPerCircle}%. Touchpad is on the toolbar.\n"
                : "Button + flick up/down for R2/L2. Button + ↻ for the touchpad.\n") +
              (profiles.Active.HoldToTurn
                ? $"Hold still {profiles.Active.CameraHoldMs} ms, then drag for the right stick. Lift after a stationary long press for Square. "
                : "Button + drag for the right stick. ") +
              (profiles.Active.PlainZoom ? "Button + ↻ for speed, button + ↺ to pause or resume. " : "Start a circle immediately for Triangle. ") +
              $"Button + double tap for Options. Triple tap for R3. After hover panning, lift and tap within {profiles.Active.HoverCrossMs / 1000f:F1} s for X."
            : "Drag to pan. Start swipes within 48 dp of an edge. See Edit mappings for all bindings.";
        if (profiles.Active.UsingMap && profiles.Active.TapToMove)
            instructions.Text = $"Map auto or Map lock   ·   Tap to move. Tap near the original spot within {profiles.Active.SelectWindowMs / 1000f:F1} s for Cross. Switch to Map off for menus.\n" + instructions.Text;
        preview?.Cancel();
        preview = new PenReader(profiles.Active, signal =>
        {
            if (signal.Gesture == Gesture.ZoomTurn)
            {
                profiles.Active.CurrentDial.Request(profiles.Active.ZoomSteps(signal.ZoomDelta), preview: true);
                recognized.Text = $"Zoom request {profiles.Active.CurrentDial.Requested}%   {(signal.End ? "stopped" : signal.Control)}";
                return;
            }
            var action = signal.End ? "released" : signal.SnapMs > 0 ? $"Snap {signal.SnapMs} ms" :
                signal.Deflection is { } v ? $"X {v.X:F2}   Y {v.Y:F2}" : "";
            recognized.Text = $"{NameOf(signal.Gesture, profiles.Active)}   →   {signal.Control}   {action}";
        }, profiles);
        AirCommand.Preview(HasWindowFocus && preview.UsesButtonInAir);
    }

    void Save(Profiles profiles)
    {
        Storage.SaveProfiles(this, profiles);
        LoadPreview();
    }

    void Choose(string title, string[] choices, Action<string> select)
    {
        new AlertDialog.Builder(this)!.SetTitle(title)!.SetItems(choices, (_, e) => select(choices[e.Which]))!
            .SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }

    static string NameOf(Gesture g, Profile p) => g switch
    {
        Gesture.Clockwise => p.PlainZoom ? "Button + ↻ clockwise circle" : "↻ Clockwise circle",
        Gesture.Counterclockwise => p.PlainZoom ? "Button + ↺ counterclockwise circle" : "↺ Counterclockwise circle",
        Gesture.SideClockwise => "Button + ↻ clockwise circle",
        Gesture.SideDoubleTap => "Button + double tap",
        Gesture.SideTap => "Button + tap",
        Gesture.SideDrag => p.UseAssignments && p.HoldToTurn ? "Hold, then drag" : "Button + drag",
        Gesture.DoubleTap => "Double tap",
        Gesture.TripleTap => "Triple tap",
        Gesture.Hold => "Long press",
        _ => g.ToString().Replace("SideSwipe", "Button + swipe ").Replace("Swipe", "Swipe ")
    };

    void Edit(Profiles profiles)
    {
        var p = profiles.Active;
        var scroll = new ScrollView(this);
        var form = Stack();
        form.SetPadding(D(20), D(8), D(20), D(32));
        scroll.AddView(form);
        var dialog = new AlertDialog.Builder(this)!.SetTitle($"{profiles.Selected} · {p.Game} rules")!.SetView(scroll)!
            .SetPositiveButton("Save", (_, _) => Save(profiles))!
            .SetNegativeButton("Cancel", (_, _) => { })!
            .SetNeutralButton("Save as…", (_, _) =>
            {
                var name = new EditText(this) { Hint = "New profile name" };
                name.SetSingleLine();
                new AlertDialog.Builder(this)!.SetTitle("Save a copy")!.SetView(name)!
                    .SetPositiveButton("Create", (_, _) =>
                    {
                        var key = name.Text?.Trim() ?? "";
                        if (key.Length is 0 or > 32 || profiles.Items.ContainsKey(key))
                        {
                            Toast.MakeText(this, "Use a unique name of 1–32 characters.", ToastLength.Long)!.Show();
                            Edit(profiles);
                            return;
                        }
                        var fresh = Storage.LoadProfiles(this);
                        fresh.Items[key] = p;
                        fresh.Selected = key;
                        Save(fresh);
                    })!.SetNegativeButton("Cancel", (_, _) => Edit(profiles))!.Show();
            })!.Create()!;

        void Binding(string label, Control current, bool sticks, Action<Control> update, bool onlyStick = false)
        {
            Button? btn = null;
            btn = ActionButton(form, $"{label}     →     {current}", () =>
            {
                string[] choices = Enum.GetValues<Control>().Where(c => onlyStick
                        ? c == Control.Off || Calibration.IsStick(c) : sticks || !Calibration.IsStick(c))
                    .Select(c => c.ToString()).ToArray();
                Choose(label, choices, choice =>
                {
                    btn!.Text = $"{label}     →     {choice}";
                    update(Enum.Parse<Control>(choice));
                });
            });
        }
        Label(form, "Gestures", 20, Mint, true);
        Label(form, p.UseAssignments
            ? "Tap again within 240 ms, or 350 ms with the S Pen button held. Triple tap waits 240 ms before sending a single map tap. Set Triple tap to Off for immediate map taps."
            : "Swipes begin within 48 dp of an edge. Disable double tap for immediate single taps.", 14, Subtle);
        foreach (var g in p.Inputs.Where(g => !p.Dial.Enabled || g != Gesture.SideClockwise))
            Binding(NameOf(g,p), p.Bindings[g], g is Gesture.Drag or Gesture.SideDrag, c => p.Bindings[g] = c,
                g == Gesture.Hover || p.UseAssignments && g == Gesture.SideDrag);
        Label(form, "Stick response", 20, Mint, true);
        Label(form, p.UseAssignments
            ? "Live tap speed controls long moves. Hover speed is independent. Standard mode uses the offline map. Pause and resume mapping after editing."
            : "These sliders affect only stick movement. Save, return to PXPlay and press ▶ PSPen to resume.", 14, Subtle);
        void Slider(string name, int min, int max, int value, Action<int> update, Func<int, string>? display = null)
        {
            string Caption(int n) => $"{name}   {display?.Invoke(n) ?? n.ToString()}";
            var text = Label(form, Caption(value));
            var slider = new SeekBar(this) { Max = max - min, Progress = value - min };
            slider.ProgressChanged += (_, e) => { text.Text = Caption(e.Progress + min); update(e.Progress + min); };
            form.AddView(slider, new LinearLayout.LayoutParams(-1, D(48)));
        }
        var sticks = new CheckBox(this) { Text = "Native analog sticks", Checked = p.NativeSticks };
        sticks.CheckedChange += (_, e) => p.NativeSticks = e.IsChecked;
        form.AddView(sticks);
        if (p.UseAssignments)
        {
            Label(form, "Map taps", 20, Mint, true);
            var taps = new CheckBox(this) { Text = "Tap to move on the map", Checked = p.TapToMove };
            taps.CheckedChange += (_, e) => p.TapToMove = e.IsChecked;
            form.AddView(taps);
            Label(form, "Uses the offline camera map and PXPlay frames in memory. Tap Auto · menus to lock visual tracking if the cursor is missed. Switch off before using menus. Map ≈ means timing only when Android blocks capture.", 14, Subtle);
            Slider("Second tap for Cross", 1, 50, p.SelectWindowMs / 100, v => p.SelectWindowMs = v * 100,
                v => $"{v / 10f:F1} s");
            Slider("Distance from first tap", 4, 80, p.SelectRadiusDp, v => p.SelectRadiusDp = v, v => $"{v} dp");
            Label(form, "With a fleet selected, the X window restarts on arrival. Two taps within 240 ms exit instead. A hold during travel queues Square for arrival.", 14, Subtle);
            var point = new CheckBox(this) { Text = "Pan toward pen while hovering", Checked = p.PointToPan };
            point.CheckedChange += (_, e) => p.PointToPan = e.IsChecked;
            form.AddView(point);
            var motion = new CheckBox(this) { Text = "Pan only while moving the pen", Checked = p.PanOnlyWhileMoving, Enabled = p.PointToPan };
            motion.CheckedChange += (_, e) => p.PanOnlyWhileMoving = e.IsChecked;
            point.CheckedChange += (_, e) => motion.Enabled = e.IsChecked;
            form.AddView(motion);
            Label(form, "Turn off the second option for continuous panning. Turn off the first to pan relative to where the pen started.", 14, Subtle);
            Label(form, "Pad on the toolbar means both sticks use the Shizuku gamepad. Turn this off to use Geometry 10 touch sticks. Smooth zoom is independent.", 14, Subtle);
            Slider("Live tap speed", 5, 20, p.LiveSpeedPercent / 10, v => p.LiveSpeedPercent = v * 10, v => $"{v / 10f:F1}×");
            Label(form, "Live slows down when tracking weakens. It learns which prediction works best on this tablet. Only numeric summaries are saved.", 14, Subtle);
            ActionButton(form, "Reset Live learning", () =>
                new AlertDialog.Builder(this)!.SetTitle("Reset Live learning?")!
                    .SetMessage("Remove learned prediction weights and remembered orbit patterns for all profiles. Your controls and calibration will stay the same.")!
                    .SetNegativeButton("Cancel", (_, _) => { })!
                    .SetPositiveButton("Reset", (_, _) =>
                    {
                        if (PenService.Current is { } service) service.ResetLearning();
                        else
                        {
                            Storage.SaveLearning(this, new());
                            Storage.SaveShadow(this, new());
                        }
                        LiveCapture.Systems.Clear();
                        Toast.MakeText(this, "Live learning reset", ToastLength.Short)!.Show();
                    })!.Show());
            Slider("Hover speed on map", 0, 100, p.MapHoverSpeed, v => p.MapHoverSpeed = v, v => v == 0 ? "Off" : $"{v}% stick");
            Slider("Tap for X after leaving hover", 0, 50, p.HoverCrossMs / 100, v => p.HoverCrossMs = v * 100,
                v => v == 0 ? "Off" : $"{v / 10f:F1} s");
            Label(form, "Camera · right stick", 20, Mint, true);
            var hold = new CheckBox(this) { Text = "Hold tip still, then drag without a button", Checked = p.HoldToTurn };
            hold.CheckedChange += (_, e) => p.HoldToTurn = e.IsChecked;
            form.AddView(hold);
            Label(form, "Keep the tip still to arm the camera. Once dragging, loops stay on the stick. A stationary long press sends Square on release. Turn this off for button + drag.", 14, Subtle);
            Slider("Camera hold", 4, 30, p.CameraHoldMs / 20, v => p.CameraHoldMs = v * 20, v => $"{v * 20} ms");
            Slider("Camera sensitivity", 25, 300, p.CameraSensitivity, v => p.CameraSensitivity = v, v => $"{v}%");
            Slider("Camera dead zone", 2, 12, p.CameraDeadDp, v => p.CameraDeadDp = v, v => $"{v} dp");
            Slider("Camera full travel", 14, 100, p.CameraTravelDp, v => p.CameraTravelDp = v, v => $"{v} dp");
            Slider("Right stick limit", 15, 100, p.RightStickPercent, v => p.RightStickPercent = v, v => $"{v}%");
            Slider("Standard map speed", 1, 100, p.MapSpeed, v => p.MapSpeed = v, v => $"{v}%");
            Slider("Hover delay", 0, 50, p.HoverDelayMs / 100, v => p.HoverDelayMs = v * 100,
                v => v == 0 ? "Immediate" : $"{v / 10.0:F1} s");
            Label(form, "Circles", 20, Mint, true);
            Slider("Circle dead zone", 0, 60, p.CircleMm ?? profiles.CircleDiameterMm, v => p.CircleMm = v,
                v => v == 0 ? "Off" : $"{v / 10f:F1} cm");
            Label(form, "Minimum diameter for both directions in this profile. Applies to time controls, touchpad and button zoom, including hover.", 14, Subtle);
            Slider("Triangle speed hold", 6, 24, p.TriangleHoldMs / 50, v => p.TriangleHoldMs = v * 50,
                v => $"{v * 50} ms");
            Label(form, "One hold per clockwise circle. Shorten it if speed skips a step. Lengthen it if the game pauses instead.", 14, Subtle);
            Label(form, "Zoom", 20, Mint, true);
            var rotate = new CheckBox(this) { Text = "Circle to zoom", Checked = p.Dial.Enabled };
            var modifier = new CheckBox(this) { Text = "Use previous layout · button for zoom, bare circles for time", Checked = p.ButtonZoom, Enabled = p.Dial.Enabled };
            rotate.CheckedChange += (_, e) => p.Dial.Enabled = modifier.Enabled = e.IsChecked;
            modifier.CheckedChange += (_, e) => p.ButtonZoom = e.IsChecked;
            form.AddView(rotate);
            form.AddView(modifier);
            var smooth = new CheckBox(this) { Text = "Smooth zoom with analog triggers", Checked = p.Dial.Smooth };
            smooth.CheckedChange += (_, e) => p.Dial.Smooth = e.IsChecked;
            form.AddView(smooth);
            Label(form, "Draw immediately on the glass to zoom. Hold the S Pen button and draw ↻ to change speed or ↺ to pause or resume. Disable circle zoom for trigger swipes and the touchpad circle.", 14, Subtle);
            Slider("System zoom estimate", 1, 100, p.Dial.Percent, v =>
            {
                p.Dial.Requested = v;
                p.Dial.SetEstimate(p.Zoom, v);
            }, v => $"{v}%");
            Slider("R2 · zoom in", ZoomHold.MinRange, 15000, p.Dial.InMs, v => p.Dial.InMs = v, v => $"{v} ms");
            Slider("L2 · zoom out", ZoomHold.MinRange, 15000, p.Dial.OutMs, v => p.Dial.OutMs = v, v => $"{v} ms");
            Slider("Zoom per full circle", 5, 50, p.ZoomPerCircle, v => p.ZoomPerCircle = v, v => $"{v}%");
            Label(form, "Galaxy zoom", 20, Mint, true);
            var galaxy = p.Galaxy;
            Slider("View", 0, 2, (int)galaxy.Mode, v => galaxy.Mode = (MapView)v, v => ((MapView)v).ToString());
            Slider("Galaxy size", 0, 4, (int)galaxy.Size, v =>
            {
                galaxy.Size = (GalaxySize)v;
                galaxy.RestoreTiming();
            }, v => ((GalaxySize)v).ToString());
            Slider("Galaxy trigger time", 50, 180, galaxy.TimingPercent, v =>
            {
                galaxy.TimingPercent = v;
                galaxy.RestoreTiming();
            }, v => $"{v}%");
            Slider("Galaxy zoom estimate", 1, 100, galaxy.Dial.Percent, v =>
            {
                galaxy.Dial.SetEstimate(galaxy.Zoom, v);
                galaxy.Dial.Anchor();
            }, v => $"{v}%");
            Label(form, "Auto reads the empire or system HUD. Set the galaxy size once per profile. Increase trigger time if a circle covers too little of the galaxy zoom range.", 14, Subtle);
            Label(form, "Smooth uses a temporary Shizuku gamepad while mapping. Turn it off to use touch zoom. R2 and L2 times apply to touch zoom only. Use Tune zoom to sync the dial at either limit.", 14, Subtle);
            Label(form, "Camera timing", 20, Mint, true);
            var offline = new CheckBox(this) { Text = "Use offline camera map", Checked = p.OfflineMap };
            form.AddView(offline);
            Label(form, "Uses saved Tune snap entries and estimates other cells. Map taps can use screen feedback without saving frames. Normal clicks never train the grid.", 14, Subtle);
            Slider("Relative speed at maximum zoom", 5, 80, p.CurrentRates.ZoomRatioPercent / 5,
                v => p.CurrentRates.ZoomRatioPercent = v * 5, v => $"{v * 5}% of minimum zoom");
            ActionButton(form, "Clear offline measurements", () =>
            {
                p.CurrentRates = new CameraMap { ZoomRatioPercent = p.CurrentRates.ZoomRatioPercent };
                Toast.MakeText(this, "Save to clear offline measurements.", ToastLength.Short)!.Show();
            });
            var analyze = new CheckBox(this) { Text = "Analyze PXPlay map movement", Checked = p.AnalyzeMap, Enabled = !p.OfflineMap };
            analyze.CheckedChange += (_, e) => p.AnalyzeMap = e.IsChecked;
            form.AddView(analyze);
            Label(form, "Compares frames only while mapping. Frames stay in memory. Protected windows use timing estimates only.", 14, Subtle);
            var stats = p.CurrentCamera;
            if (stats.Samples > 0)
                Label(form, $"Last pan {stats.Displacement:F0} px · peak {stats.PeakSpeed:F0} px/s · +{stats.Acceleration:F0}/−{stats.Deceleration:F0} px/s²\n" +
                    $"First visible response {stats.LatencyMs:F0} ms · jitter {stats.JitterMs:F0} ms · {stats.Samples} samples", 14, Mint);
            var adaptive = new CheckBox(this) { Text = "Legacy zoom and click learning", Checked = p.CurrentZoom.Enabled, Enabled = !p.OfflineMap };
            offline.CheckedChange += (_, e) =>
            {
                p.OfflineMap = e.IsChecked;
                analyze.Enabled = adaptive.Enabled = !e.IsChecked;
            };
            adaptive.CheckedChange += (_, e) => p.CurrentZoom.Enabled = e.IsChecked;
            form.AddView(adaptive);
            Label(form, "Legacy mode can mistake two different stars for one correction. Use the offline map for independent clicks.", 14, Subtle);
            ActionButton(form, "Reset zoom estimates", () =>
            {
                p.CurrentZoom = new SnapZoom { Enabled = adaptive.Checked };
                p.CurrentCamera = new();
                Toast.MakeText(this, "Save to reset the zoom counter and measurements.", ToastLength.Short)!.Show();
            });
            Slider("Base snap duration", 0, 40, p.SnapMs / 50, v => { p.SnapMs = v * 50; if (!p.OfflineMap) p.TravelFit = null; },
                v => v == 0 ? "Off" : $"{v * 50} ms to side edge");
            Label(form, "Offline mode uses this as the full-stick time to pan from center to edge at minimum zoom before calibration. Raise it if you stop short or reduce it if you overshoot. Zero disables snaps.", 14, Subtle);
        }
        Slider(p.UseAssignments ? "Drag sensitivity (%)" : "Sensitivity (%)", 25, 250, p.Sensitivity, v => p.Sensitivity = v);
        Slider("Dead zone (dp)", 0, 32, p.DeadZone, v => p.DeadZone = v);
        Slider("Full travel (dp)", 40, 240, p.Travel, v => p.Travel = v);
        var x = new CheckBox(this) { Text = "Invert horizontal axis", Checked = p.InvertX };
        var y = new CheckBox(this) { Text = "Invert vertical axis", Checked = p.InvertY };
        x.CheckedChange += (_, e) => p.InvertX = e.IsChecked;
        y.CheckedChange += (_, e) => p.InvertY = e.IsChecked;
        form.AddView(x);
        form.AddView(y);
        Label(form, "Floating shortcuts", 20, Mint, true);
        for (int i = 0; i < p.Shortcuts.Length; i++)
        {
            var slot = i;
            Binding($"Slot {i + 1}", p.Shortcuts[i], false, c => p.Shortcuts[slot] = c);
        }
        ActionButton(form, $"Restore {p.Game} defaults", () =>
        {
            profiles.Items[profiles.Selected] = GamePresets.Create(p.Game);
            if (profiles.Active is { UseAssignments: true, ProCamera: true } restored)
            {
                restored.Dial.InMs = ZoomHold.ProInMs;
                restored.Dial.OutMs = ZoomHold.ProOutMs;
            }
            dialog.Dismiss();
            Edit(profiles);
        });
        dialog.Show();
    }
}
