using Android.Content;
using Android.Graphics;
using Android.Views;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

// The display-only overlay and the diagnostic pad share the same local coordinates.
internal sealed class HoverPointer(Context context) : View(context)
{
    bool visible;
    float x, y;
    readonly int[] location = new int[2];
    SpatialSample? sample;
    Guidance drive;
    int fps;

    internal void ShowTracking(SpatialSample? next, Guidance instruction = default, int rate = 0)
    {
        sample = next;
        drive = instruction;
        fps = rate;
        PostInvalidateOnAnimation();
    }

    void Diagnostic(Canvas canvas, SpatialSample s)
    {
        var mid = new Vector2(Width, Height) / 2;
        var goal = mid + s.Target;
        var stop = mid + drive.Stop;
        using var paint = new Paint(PaintFlags.AntiAlias) { StrokeWidth = 3, Color = Color.Argb(160, 0, 228, 218) };
        foreach (var feature in s.Features)
            canvas.DrawCircle(mid.X + feature.X, mid.Y + feature.Y, 3, paint);
        canvas.DrawLine(mid.X, mid.Y, goal.X, goal.Y, paint);
        paint.SetStyle(Paint.Style.Stroke!);
        paint.Color = Color.Rgb(41, 255, 201);
        canvas.DrawCircle(goal.X, goal.Y, 23, paint);
        paint.Color = Color.Rgb(255, 185, 69);
        canvas.DrawLine(goal.X, goal.Y, stop.X, stop.Y, paint);
        canvas.DrawCircle(stop.X, stop.Y, 11, paint);
        paint.SetStyle(Paint.Style.Fill!);
        paint.Color = Color.Argb(212, 9, 23, 33);
        canvas.DrawRoundRect(mid.X - 490, 166, mid.X + 490, 228, 12, 12, paint);
        paint.Color = Color.White;
        paint.TextSize = 30;
        paint.TextAlign = Paint.Align.Center;
        string status = drive.Reason == "Model" ? "Model" : drive.Phase.ToString();
        canvas.DrawText($"{status}    {s.Target.Length():F1} px    {s.Confidence:P0} confidence    {s.Features.Length} {(s.Orbit ? "arc pts" : "refs")}    {fps} fps    {drive.Velocity.Length():F0} px/s",
            mid.X, 207, paint);
    }

    public void ShowRing(bool show, MotionEvent? pen = null)
    {
        if (show)
        {
            float nextX = Width / 2f, nextY = Height / 2f;
            if (pen != null)
            {
                GetLocationOnScreen(location);
                nextX = pen.RawX - location[0];
                nextY = pen.RawY - location[1];
            }
            if (visible && nextX == x && nextY == y) return;
            x = nextX;
            y = nextY;
        }
        else if (!visible) return;
        visible = show;
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (sample != null) Diagnostic(canvas, sample);
        if (!visible) return;

        float dp = Resources!.DisplayMetrics!.Density;
        using var paint = new Paint(PaintFlags.AntiAlias)
        {
            Color = Color.Argb(210, 8, 17, 26),
            StrokeWidth = 3.5f * dp
        };
        paint.SetStyle(Paint.Style.Stroke!);
        canvas.DrawCircle(x, y, 6 * dp, paint);
        paint.Color = Color.Rgb(103, 229, 193);
        paint.StrokeWidth = 1.5f * dp;
        canvas.DrawCircle(x, y, 6 * dp, paint);
    }
}
