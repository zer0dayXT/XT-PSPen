using Android.Graphics;
using Android.Views;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    TouchOutput? stickCheck;
    void EndStickCheck()
    {
        stickCheck?.Cancel();
        stickCheck = null;
    }

    // A read-only overlay. No clicks reach the game and no settings are changed.
    void CheckLayout()
    {
        EndStickCheck();
        Remove(ref bar);
        Remove(ref calibrator);
        var panel = new FrameLayout(this) { Clickable = true };
        panel.AddView(new TargetsView(this, map, Density), new FrameLayout.LayoutParams(-1, -1));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.AddView(Tool("Match each dot to its button   ↕", () => { promptLow = !promptLow; CheckLayout(); }));
        row.AddView(Tool("Calibrate", () => { EndStickCheck(); StartCalibration(); }));
        var active = Storage.LoadProfiles(this).Active;
        if (active.UseAssignments && Calibration.IsStick(active.Bindings[Gesture.Hover]) &&
            map.Ready(active.Bindings[Gesture.Hover]))
            AddStickCheck(row, panel, active);
        row.AddView(Tool("Done", () => { Remove(ref calibrator); ShowBar(); }));
        panel.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
            { TopMargin = (int)(map.Height * (promptLow ? .72 : .42)) });
        calibrator = panel;
        wm.AddView(panel, Layout(-1, -1));
    }

    // Measure delivery on this consuming overlay, at the same coordinates
    // and strength as the game. This measures the stick, not camera travel.
    void AddStickCheck(LinearLayout row, FrameLayout panel, Profile active)
    {
        var key = active.Bindings[Gesture.Hover];
        var center = map.Position(key);
        Vector2 expected = default;
        long began = 0;
        float observed = 0;
        var result = new TextView(this) { TextSize = 15, Gravity = GravityFlags.Center };
        result.SetTextColor(Color.White);
        result.SetBackgroundColor(Color.Argb(245, 11, 19, 33));
        result.SetPadding(D(12), D(8), D(12), D(8));
        panel.AddView(result, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
            { TopMargin = D(58) });
        result.Visibility = ViewStates.Gone;
        panel.Touch += (_, a) =>
        {
            a.Handled = true;
            if (stickCheck == null || a.Event is not { } e) return;
            var delta = new Vector2(e.RawX, e.RawY) - center;
            if (e.ActionMasked == MotionEventActions.Move && delta.Length() > .1f && began == 0)
            {
                observed = delta.Length();
                began = e.EventTime;
                Android.Util.Log.Info("PSPen", $"Stick pad expected {expected.X:F3},{expected.Y:F3} received {delta.X:F3},{delta.Y:F3}");
            }
            if (began != 0 && delta.Length() <= .1f && e.ActionMasked is MotionEventActions.Move or MotionEventActions.Up)
            {
                string readout = $"Map {active.MapSpeed}% · stick {observed:F2} px · held {e.EventTime - began} ms";
                Android.Util.Log.Info("PSPen", readout);
                result.Text = readout;
                began = 0;
            }
        };
        row.AddView(Tool("Test stick", () =>
        {
            if (stickCheck != null || !Authorized || calibrator != panel || !RemoteFocused()) return;
            var test = stickCheck = new TouchOutput(message => { EndStickCheck(); result.Text = message; });
            result.Visibility = ViewStates.Visible;
            result.Text = "Checking stick delivery…";
            var controller = new Controller(map, test.Send);
            void Run(Vector2 vector, int duration)
            {
                if (stickCheck != test || calibrator != panel || !panel.IsShown || !RemoteFocused() ||
                    !Authorized || Frame != map.WindowFrame) { EndStickCheck(); return; }
                var strength = active.Analog(vector, true);
                expected = map.Deflect(key, strength) - center;
                began = 0;
                controller.Pulse(key, strength, duration, _ =>
                {
                    if (duration == 320)
                        ui.PostDelayed(() => { if (stickCheck == test) Run(new(300, -400), 640); }, 140);
                    else ui.PostDelayed(() => { if (stickCheck == test) EndStickCheck(); }, 100);
                });
            }
            ui.PostDelayed(() => { if (stickCheck == test) Run(new(60, 0), 320); }, 150);
        }));
    }

    sealed class TargetsView(PenService service, Calibration saved, float dp) : View(service)
    {
        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            int[] offset = new int[2];
            GetLocationOnScreen(offset);
            using var paint = new Paint(PaintFlags.AntiAlias)
            {
                TextSize = 13 * dp, TextAlign = Paint.Align.Center, StrokeWidth = 2 * dp
            };
            foreach (var key in saved.Targets.Keys)
            {
                var point = saved.Position(key);
                float x = point.X - offset[0], y = point.Y - offset[1];
                var label = key.ToString();
                var half = paint.MeasureText(label) / 2 + 5 * dp;
                var cx = Math.Clamp(x, half, Math.Max(half, Width - half));
                var cy = y < 36 * dp ? y + 22 * dp : y - 22 * dp;
                paint.Color = Color.Argb(220, 11, 19, 33);
                canvas.DrawRoundRect(cx - half, cy - 10 * dp, cx + half, cy + 10 * dp, 5 * dp, 5 * dp, paint);
                canvas.DrawCircle(x, y, 6 * dp, paint);
                paint.Color = Color.Rgb(103, 229, 193);
                canvas.DrawText(label, cx, cy + 4 * dp, paint);
                canvas.DrawCircle(x, y, 4 * dp, paint);
                if (saved.Radii.TryGetValue(key, out float radius))
                {
                    paint.SetStyle(Paint.Style.Stroke!);
                    canvas.DrawCircle(x, y, radius * saved.Height, paint);
                    paint.SetStyle(Paint.Style.Fill!);
                }
            }
        }
    }
}
