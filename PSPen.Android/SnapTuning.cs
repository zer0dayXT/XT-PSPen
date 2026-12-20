using Android.Graphics;
using Android.Views;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    Controller? tuningStick;

    void EndTuning()
    {
        if (tuningStick == null) return;
        tuningStick.Release(true);
        tuningStick = null;
        output.Cancel();
    }

    void TuneSnap()
    {
        var profiles = Storage.LoadProfiles(this);
        var p = profiles.Active;
        var key = p.Bindings[Gesture.Hover];
        if (!Authorized || !map.Ready(key))
        {
            Toast.MakeText(this, !Authorized ? "Authorize Shizuku first." : $"Calibrate {key} first.", ToastLength.Long)!.Show();
            return;
        }
        Remove(ref bar);
        int[] lengths = [120, 320, 800, 1600];
        int length = 1;
        int sentMs = 0;
        Vector2? start = null;
        SnapTravel? result = null;

        void Finish()
        {
            EndTuning();
            Remove(ref calibrator);
            ShowBar();
        }

        void Restart(int index)
        {
            length = index;
            result = null;
            start = null;
            Prompt($"1/2   Tap a star near center. One {lengths[length]} ms pan at {p.MapSpeed}%.");
        }

        void Prompt(string message)
        {
            Android.Util.Log.Info("PSPen", $"Tune snap · {message}");
            Remove(ref calibrator);
            var panel = new FrameLayout(this) { Clickable = true };
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            var label = Tool(message, () => { });
            label.Clickable = false;
            row.AddView(label);
            if (result != null)
                row.AddView(Tool("Save", () =>
                {
                    if (p.UsingMap) p.Rates.Record(p.Dial.Percent, result);
                    else p.TravelFit = result;
                    Storage.SaveProfiles(this, profiles);
                    var saved = Storage.LoadProfiles(this).Active;
                    if (!saved.Tuned || (p.UsingMap ? saved.CalibrationRate != p.CalibrationRate : saved.TravelFit != result))
                    {
                        Toast.MakeText(this, "Couldn't verify the measurement. Retry or cancel.", ToastLength.Long)!.Show();
                        return;
                    }
                    Android.Util.Log.Info("PSPen", $"Snap saved at {p.MapSpeed}%, {p.SnapDuration(1)} ms to edge");
                    Toast.MakeText(this, $"Snap saved at zoom ≈{p.Dial.Percent}%, speed {p.MapSpeed}%. Press ▶ PSPen.", ToastLength.Short)!.Show();
                    Finish();
                }));
            if (start != null) row.AddView(Tool("Retry", () => Restart(length)));
            if (length > 0) row.AddView(Tool("Shorter test", () => Restart(length - 1)));
            if (length < lengths.Length - 1) row.AddView(Tool("Longer test", () => Restart(length + 1)));
            row.AddView(Tool("Cancel", Finish));
            panel.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
                { TopMargin = game.Top + D(52) });
            panel.Touch += (_, a) =>
            {
                a.Handled = true;
                if (result != null || calibrator != panel || a.Event?.ActionMasked != MotionEventActions.Up) return;
                var location = new Vector2(a.Event.RawX, a.Event.RawY);
                if (!game.Contains((int)location.X, (int)location.Y) || location.Y < game.Top + D(108)) return;
                if (!RemoteFocused() || !Authorized) { Close(); return; }
                int duration = start.HasValue ? sentMs : lengths[length];
                if (start is { } before)
                {
                    result = SnapTravel.Measure(p, before, location, game.Width(), duration);
                    float pixels = Vector2.Distance(before, location);
                    Android.Util.Log.Info("PSPen", $"Snap sample {pixels:F0} px over {duration} ms at {p.MapSpeed}%");
                    if (result == null)
                        Prompt($"Shift too small ({pixels:F0} px). Try a longer test or raise map speed.");
                    else
                        Prompt($"Zoom ≈{p.Dial.Percent}%   ·   {pixels:F0} px in {duration} ms   ·   {pixels * 1000 / duration:F0} px/s");
                    return;
                }
                start = location;
                Pan(duration);
            };
            calibrator = panel;
            wm.AddView(panel, Layout(-1, -1));
        }

        void Pan(int duration)
        {
            // Only a narrow strip may intercept touches during the measurement.
            // The stick must land on Remote Play, never the calibration panel.
            Remove(ref calibrator);
            var strip = Tool("Panning…   Tap to cancel", Finish);
            var lp = Layout(-2, -2);
            lp.Y = game.Top + D(52);
            calibrator = strip;
            wm.AddView(strip, lp);
            ui.PostDelayed(() =>
            {
                if (calibrator != strip) return;
                if (!RemoteFocused() || !Authorized || map.WindowFrame != Frame) { Close(); return; }
                blockedOutput = false;
                tuningStick = new Controller(map, SendToGame);
                // Measure the raw slider position, independent of any previous
                // compensation. Recording a compensated input would bias the table.
                var test = p.Analog(new Vector2(100, 0), true, calibrating: true);
                var offset = map.Deflect(key, test) - map.Position(key);
                Android.Util.Log.Info("PSPen", $"Testing {key} {offset.Length():F2} px from neutral at {p.MapSpeed}% for {duration} ms");
                tuningStick.Pulse(key, test, duration, elapsed =>
                {
                    if (calibrator != strip) return;
                    sentMs = elapsed;
                    tuningStick = null;
                    ui.PostDelayed(() =>
                    {
                        if (calibrator == strip)
                            Prompt("2/2   Tap the same star at its new position.");
                    }, 650);
                });
            }, 180);
        }

        Restart(length);
    }
}
