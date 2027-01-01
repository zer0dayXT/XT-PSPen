using Android.Graphics;
using Android.Views;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    // A read-only overlay. No clicks reach the game and no settings are changed.
    void CheckLayout()
    {
        Remove(ref bar);
        Remove(ref calibrator);
        var panel = new FrameLayout(this) { Clickable = true };
        panel.AddView(new TargetsView(this, map, Density), new FrameLayout.LayoutParams(-1, -1));
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.AddView(Tool("Match each dot to its button   ↕", () => { promptLow = !promptLow; CheckLayout(); }));
        row.AddView(Tool("Calibrate", StartCalibration));
        row.AddView(Tool("Done", () => { Remove(ref calibrator); ShowBar(); }));
        panel.AddView(row, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
            { TopMargin = (int)(map.Height * (promptLow ? .72 : .42)) });
        calibrator = panel;
        wm.AddView(panel, Layout(-1, -1));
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
