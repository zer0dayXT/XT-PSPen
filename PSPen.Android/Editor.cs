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
        Label(card, "Maximize Remote Play in landscape with the controller visible. Tap ▶ PSPen and use gestures anywhere outside the toolbar. Pause and tap − or + to adjust map movement.", 15, Subtle);
        Label(card, "Pause returns the pen to Remote Play. Use Check layout to compare saved targets with the visible controls. Use × to hide the toolbar until you switch apps.", 15, Subtle);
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
    }

    void LoadPreview()
    {
        var profiles = Storage.LoadProfiles(this);
        var map = Storage.LoadMap(this);
        int suspects = map.SuspectTargets().Length;
        var speed = profiles.Active.UseAssignments ? $"Map {profiles.Active.MapSpeed}%" : $"Stick {profiles.Active.Sensitivity}%";
        selected.Text = profiles.Selected + "    /    " + map.Targets.Count + " saved targets    /    " + speed +
            (suspects > 0 ? $"\nOverlapping targets. Tap Repair {suspects} in Remote Play." : "");
        var hover = profiles.Active.PointToPan
            ? profiles.Active.PanOnlyWhileMoving
                ? "Move the pen to pan toward it. Hold still to aim."
                : "Keep hovering to pan toward the pen. Lift or return to center to stop."
            : "Move to pan. The ring marks the center. Stop moving or lift away to stop.";
        string snap = profiles.Active.UseAssignments && profiles.Active.SnapMs > 0 && Calibration.IsStick(profiles.Active.Bindings[Gesture.Hover])
            ? "Click in the air for one pan. Hold still, then tap to select at the crosshairs. " +
              (profiles.Active.Zoom.Enabled ? "Snap adapts to L2/R2 zoom and quick corrections. " :
                profiles.Active.Tuned ? "Snap tuned for this speed. " : "Use Tune snap on the paused toolbar. ") : "";
        instructions.Text = profiles.Active.UseAssignments
            ? $"Hover for {profiles.Active.HoverDelayMs / 1000.0:F1} s. {hover} Swipe anywhere for the D-pad.\n" +
              snap + (profiles.Active.Dial.Enabled
                ? "Hold the button and circle ↻ to zoom in or ↺ to zoom out. One turn requests 25%. Touchpad is on the toolbar.\n"
                : "Button + flick up/down for R2/L2. Button + ↻ for the touchpad.\n") +
              "Button + flick left/right for L1/R1 or drag for the right stick. Draw ↺ to pause or resume, ↻ for speed."
            : "Drag to pan. Start swipes within 48 dp of an edge. See Edit mappings for all bindings.";
        preview?.Cancel();
        preview = new PenReader(profiles.Active, signal =>
        {
            if (signal.Gesture == Gesture.ZoomTurn)
            {
                profiles.Active.Dial.Request(signal.ZoomDelta);
                recognized.Text = $"Zoom request {profiles.Active.Dial.Requested}%   {(signal.End ? "stopped" : signal.Control)}";
                return;
            }
            var action = signal.End ? "released" : signal.SnapMs > 0 ? $"Snap {signal.SnapMs} ms" :
                signal.Deflection is { } v ? $"X {v.X:F2}   Y {v.Y:F2}" : "";
            recognized.Text = $"{NameOf(signal.Gesture)}   →   {signal.Control}   {action}";
        });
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
            ? "Button means the S Pen side button. Tap again within 240 ms. Long press for 460 ms. Triangle taps for 100 ms. HoldTriangle presses for 1.2 s."
            : "Swipes begin within 48 dp of an edge. Disable double tap for immediate single taps.", 14, Subtle);
        foreach (var g in p.Inputs)
            Binding(NameOf(g), p.Bindings[g], g is Gesture.Drag or Gesture.SideDrag, c => p.Bindings[g] = c, g == Gesture.Hover);
        Label(form, "Stick response", 20, Mint, true);
        Label(form, p.UseAssignments
            ? "Map speed controls hover panning. If the camera stops moving at a low setting, raise it one point at a time. Drag sensitivity and full travel affect button drags only."
            : "These sliders affect only stick movement. Save, return to Remote Play and press ▶ PSPen to resume.", 14, Subtle);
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
            var analyze = new CheckBox(this) { Text = "Analyze Remote Play map movement", Checked = p.AnalyzeMap };
            analyze.CheckedChange += (_, e) => p.AnalyzeMap = e.IsChecked;
            form.AddView(analyze);
            Label(form, "Compares frames only while mapping. Frames stay in memory. Protected windows use timing estimates only.", 14, Subtle);
            var stats = p.Camera;
            if (stats.Samples > 0)
                Label(form, $"Last pan {stats.Displacement:F0} px · peak {stats.PeakSpeed:F0} px/s · +{stats.Acceleration:F0}/−{stats.Deceleration:F0} px/s²\n" +
                    $"First visible response {stats.LatencyMs:F0} ms · jitter {stats.JitterMs:F0} ms · {stats.Samples} samples", 14, Mint);
            var adaptive = new CheckBox(this) { Text = "Adapt snaps to zoom", Checked = p.Zoom.Enabled };
            adaptive.CheckedChange += (_, e) => p.Zoom.Enabled = e.IsChecked;
            form.AddView(adaptive);
            Label(form, "Use PSPen’s L2 and R2 to zoom. If a snap misses, click the same star again within five seconds. Two consistent corrections show the estimated speed in px/s and allow longer moves. Touch down to stop.", 14, Subtle);
            ActionButton(form, "Reset zoom estimates", () =>
            {
                p.Zoom = new SnapZoom { Enabled = adaptive.Checked };
                p.Camera = new();
                Toast.MakeText(this, "Save to reset the zoom counter and measurements.", ToastLength.Short)!.Show();
            });
            Slider("Manual snap duration", 0, 40, p.SnapMs / 50, v => { p.SnapMs = v * 50; p.TravelFit = null; },
                v => v == 0 ? "Off" : $"{v * 50} ms to side edge");
            Label(form, "Use Tune snap on the paused toolbar to measure how far the map moves at your zoom and speed. Moving this slider replaces the measurement. Increase it if you stop short or reduce it if you overshoot.", 14, Subtle);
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
