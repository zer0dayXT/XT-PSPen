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
        Label(card, "Maximize Remote Play in landscape. Show the controller and tap Calibrate. Start with Cross, then tap the left stick’s center and rim. Tap Done and ▶ PSPen.", 15, Subtle);
        instructions = Label(card, "", 15, Subtle);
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
        pad.SetZone(profiles.Active.SwipeWidth);
        selected.Text = profiles.Selected + "    /    " + Storage.LoadMap(this).Targets.Count + " calibrated targets";
        var active = profiles.Active;
        var keys = active.Bindings;
        instructions.Text = $"Tap → {keys[Gesture.Tap]}     Double tap → {keys[Gesture.DoubleTap]}     Side tap → {keys[Gesture.SideTap]}\n" +
            $"Hold → {keys[Gesture.Hold]}     Drag → {keys[Gesture.Drag]}     Side drag → {keys[Gesture.SideDrag]}\n" +
            (active.PenAndTouch
                ? $"Tap △ Play/Pause or △ Speed ({active.TimeHoldMs} ms) with a finger or pen. Pause pen suspends mapping."
                : "Tap a shortcut next to Pause pen. Swipe in a green edge band for the D-pad.");
        preview?.Cancel();
        preview = new PenReader(profiles.Active, signal =>
        {
            var action = signal.End ? "released" : signal.Sustain ? "held" : signal.Deflection is { } v ? $"X {v.X:F2}   Y {v.Y:F2}" : "";
            recognized.Text = $"{signal.Gesture}   →   {signal.Control}   {action}";
        });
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

        void Binding(string label, Control current, bool sticks, Action<Control> update)
        {
            Button? btn = null;
            btn = ActionButton(form, $"{label}     →     {current}", () =>
            {
                string[] choices = Enum.GetValues<Control>().Where(c => sticks || !Calibration.IsStick(c))
                    .Select(c => c.ToString()).ToArray();
                Choose(label, choices, choice =>
                {
                    btn!.Text = $"{label}     →     {choice}";
                    update(Enum.Parse<Control>(choice));
                });
            });
        }
        Label(form, "Game time", 20, Mint, true);
        var touch = new CheckBox(this) { Text = "S Pen + touch toolbar", Checked = p.PenAndTouch };
        touch.CheckedChange += (_, e) => p.PenAndTouch = e.IsChecked;
        form.AddView(touch);
        Label(form, "Play/Pause sends a short Triangle press. Speed sends a long press. Increase its duration if Speed pauses the game.", 14, Subtle);
        Slider("Speed hold (ms)", 500, 2000, p.TimeHoldMs, v => p.TimeHoldMs = v);
        Label(form, "Gestures", 20, Mint, true);
        Label(form, "Set DoubleTap to Off for immediate single taps.", 14, Subtle);
        foreach (var g in Enum.GetValues<Gesture>())
            Binding(g.ToString(), p.Bindings[g], g is Gesture.Drag or Gesture.SideDrag, c => p.Bindings[g] = c);
        void Slider(string name, int min, int max, int value, Action<int> update)
        {
            var text = Label(form, $"{name}   {value}");
            var slider = new SeekBar(this) { Max = max - min, Progress = value - min };
            slider.ProgressChanged += (_, e) => { text.Text = $"{name}   {e.Progress + min}"; update(e.Progress + min); };
            form.AddView(slider, new LinearLayout.LayoutParams(-1, D(48)));
        }
        Label(form, "D-pad swipes", 20, Mint, true);
        Label(form, "Start in any green band. Swipe in the direction you want, with the pen button released. Calibrate all four D-pad directions in Remote Play.", 14, Subtle);
        Slider("Edge width (dp)", 32, 144, p.SwipeWidth, v => p.SwipeWidth = v);
        var guides = new CheckBox(this) { Text = "Show green bands in Remote Play", Checked = p.ShowSwipeZones };
        guides.CheckedChange += (_, e) => p.ShowSwipeZones = e.IsChecked;
        form.AddView(guides);
        Label(form, "Stick response", 20, Mint, true);
        Slider("Sensitivity (%)", 25, 250, p.Sensitivity, v => p.Sensitivity = v);
        Slider("Dead zone (dp)", 0, 32, p.DeadZone, v => p.DeadZone = v);
        Slider("Full travel (dp)", 40, 240, p.Travel, v => p.Travel = v);
        var x = new CheckBox(this) { Text = "Invert horizontal axis", Checked = p.InvertX };
        var y = new CheckBox(this) { Text = "Invert vertical axis", Checked = p.InvertY };
        x.CheckedChange += (_, e) => p.InvertX = e.IsChecked;
        y.CheckedChange += (_, e) => p.InvertY = e.IsChecked;
        form.AddView(x);
        form.AddView(y);
        Label(form, "Floating shortcuts", 20, Mint, true);
        Label(form, "Choose up to eight toolbar buttons here. Save, then tap ▶ PSPen in Remote Play. Tap a button beside Pause to press it. Gray buttons need calibration. Off hides a slot.", 14, Subtle);
        for (int i = 0; i < p.Shortcuts.Length; i++)
        {
            var slot = i;
            Binding($"Slot {i + 1}", p.Shortcuts[i], false, c => p.Shortcuts[slot] = c);
        }
        ActionButton(form, "Restore Stellaris defaults", () =>
        {
            profiles.Items[profiles.Selected] = p.PenAndTouch ? Profile.StellarisTouch() : new();
            dialog.Dismiss();
            Edit(profiles);
        });
        dialog.Show();
    }
}
