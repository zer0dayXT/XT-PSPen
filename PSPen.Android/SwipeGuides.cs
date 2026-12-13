using Android.Content;
using Android.Graphics;
using Android.Views;

namespace PSPen.Droid;

// The preview draws in local coordinates. The overlay uses the Remote Play
// window bounds, which can differ from the display in Samsung DeX.
internal sealed class SwipeGuides(Context context) : View(context)
{
    readonly Paint tint = new() { Color = Color.Argb(23, 72, 230, 187) };
    readonly Paint line = new() { Color = Color.Argb(132, 103, 229, 193) };
    Rect? window;
    int widthDp;

    public void SetZone(int width, Rect? bounds = null)
    {
        widthDp = width;
        window = bounds;
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        float density = Resources!.DisplayMetrics!.Density;
        float left = window?.Left ?? 0, top = window?.Top ?? 0;
        float right = window?.Right ?? Width, bottom = window?.Bottom ?? Height;
        float w = Math.Min(widthDp * density, Math.Min(right - left, bottom - top) / 2);
        canvas.DrawRect(left, top, right, top + w, tint);
        canvas.DrawRect(left, bottom - w, right, bottom, tint);
        canvas.DrawRect(left, top + w, left + w, bottom - w, tint);
        canvas.DrawRect(right - w, top + w, right, bottom - w, tint);
        line.SetStyle(Paint.Style.Stroke);
        line.StrokeWidth = density;
        canvas.DrawRect(left + w, top + w, right - w, bottom - w, line);
    }
}
