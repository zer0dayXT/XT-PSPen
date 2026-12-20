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
        int step = 0;
        float first = 0;
        Vector2 previous = default;
        SnapTravel? result = null;

        void Finish()
        {
            EndTuning();
            Remove(ref calibrator);
            ShowBar();
        }

        void Prompt(string message, bool retry = false)
        {
            Remove(ref calibrator);
            var panel = new FrameLayout(this) { Clickable = true };
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            var label = Tool(message, () => { });
            label.Clickable = false;
            row.AddView(label);
            if (retry || result != null) row.AddView(Tool("Retry", TuneSnap));
            row.AddView(Tool("Cancel", Finish));
            if (result != null)
                row.AddView(Tool("Save", () =>
                {
                    p.TravelFit = result;
                    Storage.SaveProfiles(this, profiles);
                    Finish();
                }));
            panel.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
                { TopMargin = game.Top + D(52) });
            panel.Touch += (_, a) =>
            {
                a.Handled = true;
                if (retry || result != null || calibrator != panel || a.Event?.ActionMasked != MotionEventActions.Up) return;
                var location = new Vector2(a.Event.RawX, a.Event.RawY);
                if (!game.Contains((int)location.X, (int)location.Y) || location.Y < game.Top + D(108)) return;
                if (!RemoteFocused() || !Authorized) { Close(); return; }
                if (step > 0)
                {
                    float shift = SnapTravel.Measure(previous, location, game.Width(), step == 1 ? 1 : -1);
                    if (shift == 0) { Prompt("Too little travel or wrong direction. Check map speed and retry.", true); return; }
                    if (step == 2)
                    {
                        result = SnapTravel.Fit(p, first, shift);
                        if (result == null) Prompt("Inconsistent distances. Try again with the same star.", true);
                        else Prompt($"Map {p.MapSpeed}%    ·    Estimated center to edge {result.Duration(1)} ms");
                        return;
                    }
                    first = shift;
                }
                previous = location;
                int duration = step == 0 ? SnapTravel.FirstMs : SnapTravel.ReturnMs(first);
                int sign = step == 0 ? 1 : -1;
                step++;
                Pan(duration, sign);
            };
            calibrator = panel;
            wm.AddView(panel, Layout(-1, -1));
        }

        void Pan(int duration, int direction)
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
                tuningStick.Drag(key, p.Analog(new Vector2(direction * 100, 0), true));
                ui.PostDelayed(() =>
                {
                    if (calibrator != strip) return;
                    tuningStick?.Release();
                    tuningStick = null;
                    ui.PostDelayed(() =>
                    {
                        if (calibrator == strip)
                            Prompt(step == 1 ? "2/3   Tap the same star. The map will pan back."
                                : "3/3   Tap the same star once more.");
                    }, 650);
                }, duration);
            }, 180);
        }

        Prompt("1/3   Tap a star near the center. The map will pan right.");
    }
}
