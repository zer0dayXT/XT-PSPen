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
        ActionButton(card, "Accuracy results   ·   02 Perspective", ShowAccuracy);
        ActionButton(card, "Explore camera map", ShowCameraMap);
    }

    void ShowAccuracy()
    {
        var report = Storage.LoadAccuracy(this);
        var scroll = new ScrollView(this);
        var panel = Stack();
        panel.SetPadding(D(20), D(8), D(20), D(20));
        scroll.AddView(panel);
        int n = report.Pairs;
        Label(panel, n == 0 ? "Waiting for similar taps" : $"{n} matched pairs", 21, Mint, true);
        Label(panel, "Use P2 · Compare on the map. At one zoom, tap several objects above and below center. Repeat similar distances and let each move finish.", 15, White);
        Label(panel, "Matched taps share a screen area, similar distance and zoom. Lower error is better. A hit means the tracker estimated a landing within the reticle.", 14, Subtle);
        void Result(string title, AccuracyTotals totals)
        {
            Label(panel, title, 18, Mint, true);
            if (n > 0)
                Label(panel, $"Mean error  {totals.ErrorPixels / n:F1} px   ·   {totals.RelativeError / n:P1} of distance\n" +
                    $"Hits  {totals.Hits}/{n}   ·   Lower relative error  {totals.Wins}/{n}", 16);
            Label(panel, $"Trials  {totals.Attempts}   ·   Lost  {totals.Lost}   ·   Interrupted  {totals.Interrupted}", 14, Subtle);
        }
        Result("改善   ·   Baseline", report.Baseline);
        Result("02   ·   Perspective", report.Perspective);
        Label(panel, $"{report.Warmups} taps without a usable correction. Only completed pairs count toward error and hits. Confirm actual object selection in Stellaris.", 14, Subtle);
        if (report.Readings.Count > 0)
        {
            Label(panel, "Recent camera measurements", 18, Mint, true);
            Label(panel, "Newest first. Speed is estimated travel per second of stick input. A new view starts on resume, camera rotation or a map switch. A positive gradient means faster movement lower on the screen.", 14, Subtle);
            foreach (var r in report.Readings.TakeLast(12).Reverse())
                Label(panel, $"View {r.View}   ·   Zoom ≈{r.Zoom}%   ·   Stick {r.Stick}%   ·   {r.HeldMs} ms\n" +
                    $"Target ({r.TargetX:F0}, {r.TargetY:F0})   ·   Travel ({r.TravelX:F0}, {r.TravelY:F0}) px\n" +
                    $"{r.Speed:F0} px/s   ·   Error {r.Error:F0} px   ·   Gradient {r.Gradient?.ToString("F2") ?? "—"}", 14);
        }
        new AlertDialog.Builder(this)!.SetTitle("Camera accuracy")!.SetView(scroll)!
            .SetPositiveButton("Done", (_, _) => { })!
            .SetNeutralButton("Reset results", (_, _) =>
                new AlertDialog.Builder(this)!.SetTitle("Clear perspective results?")!
                    .SetMessage("This clears experiment 02 comparison totals and camera measurements.")!
                    .SetPositiveButton("Clear", (_, _) => Storage.SaveAccuracy(this, new()))!
                    .SetNegativeButton("Cancel", (_, _) => { })!.Show())!.Show();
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
        int zoom = p.Dial.Percent, speed = p.MapSpeed, pixels = width / 4;
        Label(body, $"{stick}   ·   {p.Rates.Samples.Count(s => s.Stick == stick)} measured cells of 10,000", 16, Mint);
        Label(body, "Preview only. Model values assume proportional stick response. Use Tune snap to add a landmark measurement.", 14, Subtle);
        var readout = Label(body, "", 18, White, true);
        void RefreshRate()
        {
            var rate = p.Rates.Lookup(stick, zoom, speed, p.SnapMs);
            double distance = pixels * 2.0 / width;
            string limit = rate.Milliseconds(distance) > SnapTravel.ConfirmedLimitMs ? " (limited)" : "";
            readout.Text = p.SnapMs == 0 ? "Snap is off" :
                $"{rate.Source}   ·   {rate.PixelsPerSecond(width):N0} px/s   ·   Stick {speed}%\n{pixels} px in {rate.Duration(distance)} ms{limit}";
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
        var speed = profiles.Active.UseAssignments ? $"Map {profiles.Active.MapSpeed}%" : $"Stick {profiles.Active.Sensitivity}%";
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
                profiles.Active.Zoom.Enabled ? "Snap adapts to L2/R2 zoom and quick corrections. " :
                profiles.Active.Tuned ? "Snap tuned for this speed. " : "Use Tune snap on the paused toolbar. ") : "";
        instructions.Text = profiles.Active.UseAssignments
            ? $"Hover for {profiles.Active.HoverDelayMs / 1000.0:F1} s. {hover} Swipe anywhere for the D-pad.\n" +
              snap + (profiles.Active.Dial.Enabled
                ? "Hold the button and circle ↻ to zoom in or ↺ to zoom out. One turn requests 50%. Touchpad is on the toolbar.\n"
                : "Button + flick up/down for R2/L2. Button + ↻ for the touchpad.\n") +
              "Button + flick left/right for L1/R1 or drag for the right stick. Draw ↺ to pause or resume, ↻ for speed."
            : "Drag to pan. Start swipes within 48 dp of an edge. See Edit mappings for all bindings.";
        if (profiles.Active.UsingMap && profiles.Active.TapToMove)
            instructions.Text = $"Map auto or Map lock   ·   Tap to move. Tap near the original spot within {profiles.Active.SelectWindowMs / 1000f:F1} s for Cross. Switch to Map off for menus and hover controls.\n" + instructions.Text;
        preview?.Cancel();
        preview = new PenReader(profiles.Active, signal =>
        {
            if (signal.Gesture == Gesture.ZoomTurn)
            {
                profiles.Active.Dial.Request(signal.ZoomDelta, preview: true);
                recognized.Text = $"Zoom request {profiles.Active.Dial.Requested}%   {(signal.End ? "stopped" : signal.Control)}";
                return;
            }
            var action = signal.End ? "released" : signal.SnapMs > 0 ? $"Snap {signal.SnapMs} ms" :
                signal.Deflection is { } v ? $"X {v.X:F2}   Y {v.Y:F2}" : "";
            recognized.Text = $"{NameOf(signal.Gesture)}   →   {signal.Control}   {action}";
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

    static string NameOf(Gesture g) => g switch
    {
        Gesture.Clockwise => "↻ Clockwise circle",
        Gesture.Counterclockwise => "↺ Counterclockwise circle",
        Gesture.SideClockwise => "Button + ↻ clockwise circle",
        Gesture.SideDoubleTap => "Button + double tap",
        Gesture.SideTap => "Button + tap",
        Gesture.SideDrag => "Button + drag",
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
        var dialog = new AlertDialog.Builder(this)!.SetTitle(profiles.Selected)!.SetView(scroll)!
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
                        fresh.CircleDiameterMm = profiles.CircleDiameterMm;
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
            ? "Button means the S Pen side button. Tap again within 240 ms. Long press for 460 ms. Triangle taps for 100 ms. Adjust HoldTriangle under Circles."
            : "Swipes begin within 48 dp of an edge. Disable double tap for immediate single taps.", 14, Subtle);
        foreach (var g in p.Inputs)
            Binding(NameOf(g), p.Bindings[g], g is Gesture.Drag or Gesture.SideDrag, c => p.Bindings[g] = c, g == Gesture.Hover);
        Label(form, "Stick response", 20, Mint, true);
        Label(form, p.UseAssignments
            ? "Map speed fixes the stick distance for taps, hover and snap at every zoom. Farther targets need longer holds. Drag sensitivity and full travel affect button drags only."
            : "These sliders affect only stick movement. Save, return to PXPlay and press ▶ PSPen to resume.", 14, Subtle);
        void Slider(string name, int min, int max, int value, Action<int> update, Func<int, string>? display = null)
        {
            string Caption(int n) => $"{name}   {display?.Invoke(n) ?? n.ToString()}";
            var text = Label(form, Caption(value));
            var slider = new SeekBar(this) { Max = max - min, Progress = value - min };
            slider.ProgressChanged += (_, e) => { text.Text = Caption(e.Progress + min); update(e.Progress + min); };
            form.AddView(slider, new LinearLayout.LayoutParams(-1, D(48)));
        }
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
            var point = new CheckBox(this) { Text = "Pan toward pen while hovering", Checked = p.PointToPan };
            point.CheckedChange += (_, e) => p.PointToPan = e.IsChecked;
            form.AddView(point);
            var motion = new CheckBox(this) { Text = "Pan only while moving the pen", Checked = p.PanOnlyWhileMoving, Enabled = p.PointToPan };
            motion.CheckedChange += (_, e) => p.PanOnlyWhileMoving = e.IsChecked;
            point.CheckedChange += (_, e) => motion.Enabled = e.IsChecked;
            form.AddView(motion);
            Label(form, "Turn off the second option for continuous panning. Turn off the first to pan relative to where the pen started.", 14, Subtle);
            Slider("Map speed", 1, 100, p.MapSpeed, v => p.MapSpeed = v, v => $"{v}%");
            Slider("Hover delay", 0, 50, p.HoverDelayMs / 100, v => p.HoverDelayMs = v * 100,
                v => v == 0 ? "Immediate" : $"{v / 10.0:F1} s");
            Label(form, "Circles", 20, Mint, true);
            Slider("Circle dead zone", 0, 60, profiles.CircleDiameterMm, v => profiles.CircleDiameterMm = v,
                v => v == 0 ? "Off" : $"{v / 10f:F1} cm");
            Label(form, "Minimum diameter for both directions across all profiles. Applies to time controls, touchpad and button zoom, including hover.", 14, Subtle);
            Slider("Triangle speed hold", 6, 24, p.TriangleHoldMs / 50, v => p.TriangleHoldMs = v * 50,
                v => $"{v * 50} ms");
            Label(form, "One hold per clockwise circle. Shorten it if speed skips a step. Lengthen it if the game pauses instead.", 14, Subtle);
            Label(form, "Zoom", 20, Mint, true);
            var rotate = new CheckBox(this) { Text = "Hold the button and circle to zoom", Checked = p.Dial.Enabled };
            rotate.CheckedChange += (_, e) => p.Dial.Enabled = e.IsChecked;
            form.AddView(rotate);
            Label(form, "Replaces L2/R2 swipes, trigger shortcuts and button + ↻. Turn off to restore them. Set the current zoom estimate and the time each trigger takes to cover the full range.", 14, Subtle);
            Slider("Zoom estimate", 1, 100, p.Dial.Percent, v =>
            {
                p.Dial.Requested = v;
                p.Dial.SetEstimate(p.Zoom, v);
            }, v => $"{v}%");
            Slider("R2 · zoom in", 5, 150, p.Dial.InMs / 100, v => p.Dial.InMs = v * 100, v => $"{v / 10f:F1} s");
            Slider("L2 · zoom out", 5, 150, p.Dial.OutMs / 100, v => p.Dial.OutMs = v * 100, v => $"{v / 10f:F1} s");
            Label(form, "Half turn · 25% of the range     Full turn · 50%\nUse Tune zoom in PXPlay to measure both trigger times. Turn more slowly if the estimate trails your request.", 14, Subtle);
            Label(form, "Camera timing", 20, Mint, true);
            var offline = new CheckBox(this) { Text = "Use offline camera map", Checked = p.OfflineMap };
            form.AddView(offline);
            Label(form, "Uses saved Tune snap entries and estimates other cells. Map taps can use screen feedback without saving frames. Normal clicks never train the grid.", 14, Subtle);
            Slider("Relative speed at maximum zoom", 5, 80, p.Rates.ZoomRatioPercent / 5,
                v => p.Rates.ZoomRatioPercent = v * 5, v => $"{v * 5}% of minimum zoom");
            ActionButton(form, "Clear offline measurements", () =>
            {
                p.Rates = new CameraMap { ZoomRatioPercent = p.Rates.ZoomRatioPercent };
                Toast.MakeText(this, "Save to clear offline measurements.", ToastLength.Short)!.Show();
            });
            var analyze = new CheckBox(this) { Text = "Analyze PXPlay map movement", Checked = p.AnalyzeMap, Enabled = !p.OfflineMap };
            analyze.CheckedChange += (_, e) => p.AnalyzeMap = e.IsChecked;
            form.AddView(analyze);
            Label(form, "Compares frames only while mapping. Frames stay in memory. Protected windows use timing estimates only.", 14, Subtle);
            var stats = p.Camera;
            if (stats.Samples > 0)
                Label(form, $"Last pan {stats.Displacement:F0} px · peak {stats.PeakSpeed:F0} px/s · +{stats.Acceleration:F0}/−{stats.Deceleration:F0} px/s²\n" +
                    $"First visible response {stats.LatencyMs:F0} ms · jitter {stats.JitterMs:F0} ms · {stats.Samples} samples", 14, Mint);
            var adaptive = new CheckBox(this) { Text = "Legacy zoom and click learning", Checked = p.Zoom.Enabled, Enabled = !p.OfflineMap };
            offline.CheckedChange += (_, e) =>
            {
                p.OfflineMap = e.IsChecked;
                analyze.Enabled = adaptive.Enabled = !e.IsChecked;
            };
            adaptive.CheckedChange += (_, e) => p.Zoom.Enabled = e.IsChecked;
            form.AddView(adaptive);
            Label(form, "Legacy mode can mistake two different stars for one correction. Use the offline map for independent clicks.", 14, Subtle);
            ActionButton(form, "Reset zoom estimates", () =>
            {
                p.Zoom = new SnapZoom { Enabled = adaptive.Checked };
                p.Camera = new();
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
        ActionButton(form, "Restore Stellaris defaults", () =>
        {
            profiles.Items[profiles.Selected] = p.UseAssignments ? Profile.Assignments() : new();
            dialog.Dismiss();
            Edit(profiles);
        });
        dialog.Show();
    }
}
