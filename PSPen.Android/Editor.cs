using Android.Graphics;
using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class MainActivity
{
    TextView selected = null!, recognized = null!;
    PenReader? preview;

    void ProfileCard(LinearLayout parent)
    {
        var card = Card(parent);
        selected = Label(card, "", 21, White, true);
        Label(card, "Maximize Remote Play in landscape. Show the controller and tap Calibrate. Start with Cross, then tap the left stick’s center and rim. Tap Done and ▶ PSPen.", 15, Subtle);
        Label(card, "Tap Pause to give the pen back to Remote Play. Use × to hide the toolbar until you switch apps.", 15, Subtle);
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
        selected.Text = profiles.Selected + "    /    " + Storage.LoadMap(this).Targets.Count + " calibrated targets";
        preview?.Cancel();
        preview = new PenReader(profiles.Active, signal =>
        {
            var action = signal.End ? "released" : signal.Deflection is { } v ? $"X {v.X:F2}   Y {v.Y:F2}" : "";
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
        Label(form, "Gestures", 20, Mint, true);
        Label(form, "Swipes begin within 48 dp of an edge. Set DoubleTap to Off for immediate single taps.", 14, Subtle);
        foreach (var g in Enum.GetValues<Gesture>())
            Binding(g.ToString(), p.Bindings[g], g is Gesture.Drag or Gesture.SideDrag, c => p.Bindings[g] = c);
        Label(form, "Stick response", 20, Mint, true);
        void Slider(string name, int min, int max, int value, Action<int> update)
        {
            var text = Label(form, $"{name}   {value}");
            var slider = new SeekBar(this) { Max = max - min, Progress = value - min };
            slider.ProgressChanged += (_, e) => { text.Text = $"{name}   {e.Progress + min}"; update(e.Progress + min); };
            form.AddView(slider, new LinearLayout.LayoutParams(-1, D(48)));
        }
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
        for (int i = 0; i < p.Shortcuts.Length; i++)
        {
            var slot = i;
            Binding($"Slot {i + 1}", p.Shortcuts[i], false, c => p.Shortcuts[slot] = c);
        }
        ActionButton(form, "Restore Stellaris defaults", () =>
        {
            profiles.Items[profiles.Selected] = new();
            dialog.Dismiss();
            Edit(profiles);
        });
        dialog.Show();
    }
}
