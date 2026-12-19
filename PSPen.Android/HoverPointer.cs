using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PSPen.Droid;

// The display-only overlay and the diagnostic pad share the same local coordinates.
internal sealed class HoverPointer(Context context) : View(context)
{
    bool visible;
    float x, y;
    readonly int[] location = new int[2];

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
