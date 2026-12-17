using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PSPen.Droid;

// The same open ring marks the center of the Remote Play frame and the preview pad.
// Pen coordinates are used only for gestures. The ring never follows the tip.
internal sealed class HoverPointer(Context context) : View(context)
{
    bool visible;

    public void ShowRing(bool show)
    {
        if (visible == show) return;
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
        canvas.DrawCircle(Width / 2f, Height / 2f, 6 * dp, paint);
        paint.Color = Color.Rgb(103, 229, 193);
        paint.StrokeWidth = 1.5f * dp;
        canvas.DrawCircle(Width / 2f, Height / 2f, 6 * dp, paint);
    }
}
