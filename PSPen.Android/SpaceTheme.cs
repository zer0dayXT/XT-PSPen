using Android.Content;
using Android.Graphics;
using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

internal sealed record SpaceTheme(string Name, int Image, string Accent, string Shade, string Description)
{
    internal static SpaceTheme For(GameTheme key) => key switch
    {
        GameTheme.Infrared => new("Infrared", Resource.Drawable.infrared, "#FFB292", "#24191F", "Spitzer · infrared"),
        GameTheme.Midnight => new("Midnight", 0, "#B8B8FF", "#17192D", "Quiet, image-free backdrop"),
        _ => new("Andromeda", Resource.Drawable.andromeda, "#8ADFFF", "#102235", "GALEX · ultraviolet")
    };
}

// Draw the unmodified NASA mosaics across the header. The left fade keeps
// the game title readable regardless of screen width and system font scale.
internal sealed class Sky : View
{
    readonly Android.Graphics.Drawables.Drawable? art;
    readonly Color tint;
    readonly bool preview;
    public Sky(Context context, SpaceTheme theme, bool preview = false) : base(context)
    {
        if (theme.Image != 0) art = context.GetDrawable(theme.Image);
        this.preview = preview;
        tint = Color.ParseColor(theme.Shade);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        int w = Width, h = Height;
        if (w == 0 || h == 0) return;
        using var paint = new Paint(PaintFlags.AntiAlias);
        var ink = Color.ParseColor("#080F1D");
        canvas.DrawColor(ink);
        if (art != null)
        {
            float scale = Math.Max((preview ? 1f : .91f) * w / art.IntrinsicWidth, (float)h / art.IntrinsicHeight);
            int sw = (int)(art.IntrinsicWidth * scale), sh = (int)(art.IntrinsicHeight * scale);
            int left = (int)(w * (preview ? .5f : .70f)) - sw / 2;
            int top = (int)(h * (preview ? .5f : .43f)) - sh / 2;
            art.SetBounds(left, top, left + sw, top + sh);
            art.Draw(canvas);
        }
        else
        {
            using var glow = new RadialGradient(w * .77f, h * .30f, w * .73f,
                Color.ParseColor("#343663"), tint, Shader.TileMode.Clamp!);
            paint.SetShader(glow);
            canvas.DrawRect(0, 0, w, h, paint);
        }
        if (preview) return;
        using var fade = new LinearGradient(0, 0, w * .65f, 0,
            new int[] { ink.ToArgb(), ink.ToArgb(), Color.Argb(160, 8, 15, 29).ToArgb(), Color.Transparent.ToArgb() },
            new float[] { 0, .35f, .65f, 1 }, Shader.TileMode.Clamp!);
        paint.SetShader(fade);
        canvas.DrawRect(0, 0, w, h, paint);
        using var bottom = new LinearGradient(0, h * .48f, 0, h, Color.Transparent, ink, Shader.TileMode.Clamp!);
        paint.SetShader(bottom);
        canvas.DrawRect(0, 0, w, h, paint);
    }
}

internal enum Symbol { Orbit, Home, Movement, Pen, Clock, Theme, Setup, Chevron, Launch, Arrow, Profile, Corner, Check, Plus }

internal sealed class Glyph(Context context, Symbol symbol, Color color) : View(context)
{
    protected override void OnDraw(Canvas c)
    {
        base.OnDraw(c);
        c.Save();
        c.Scale(Width / 24f, Height / 24f);
        using var p = new Paint(PaintFlags.AntiAlias)
        {
            Color = color, StrokeWidth = 1.65f, StrokeCap = Paint.Cap.Round!, StrokeJoin = Paint.Join.Round!
        };
        p.SetStyle(Paint.Style.Stroke!);
        void L(float x, float y, float a, float b) => c.DrawLine(x, y, a, b, p);
        void Ring(float x, float y, float r) => c.DrawCircle(x, y, r, p);
        void Dot(float x, float y, float r)
        {
            p.SetStyle(Paint.Style.Fill!);
            Ring(x, y, r);
            p.SetStyle(Paint.Style.Stroke!);
        }
        switch (symbol)
        {
            case Symbol.Orbit:
                c.Rotate(-33,12,12);
                c.DrawOval(1,8,23,16,p);
                Ring(12,12,7);
                Dot(12,12,3);
                Dot(20,6,1.3f);
                break;
            case Symbol.Home:
                for (int i = 0; i < 4; i++)
                {
                    int x = i % 2 * 11 + 3, y = i / 2 * 11 + 3;
                    c.DrawRoundRect(x,y,x+7,y+7,2,2,p);
                }
                break;
            case Symbol.Movement:
                Ring(12,12,7.5f); Dot(12,12,2);
                L(12,2,12,6); L(12,18,12,22); L(2,12,6,12); L(18,12,22,12);
                break;
            case Symbol.Pen:
                L(3,21,5,14); L(5,14,16,3); L(16,3,21,8); L(21,8,10,19);
                L(10,19,3,21); L(13,6,18,11); L(5,14,10,19);
                break;
            case Symbol.Clock:
                Ring(12,12,9); L(12,7,12,12); L(12,12,16,14);
                break;
            case Symbol.Theme:
                Ring(12,12,9); Ring(12,12,4); Dot(5,6,2.1f); Dot(15,15,1.5f);
                break;
            case Symbol.Setup:
                for (int i=0;i<3;i++)
                {
                    int y=i*7+5, x=i==1 ? 16 : 8;
                    L(3,y,x-2,y); L(x+2,y,21,y); Ring(x,y,2.1f);
                }
                break;
            case Symbol.Chevron: L(7,10,12,15); L(12,15,17,10); break;
            case Symbol.Launch: L(6,18,18,6); L(7,6,18,6); L(18,6,18,17); break;
            case Symbol.Arrow: L(9,6,15,12); L(15,12,9,18); break;
            case Symbol.Profile: Ring(12,8,4); c.DrawArc(4,14,20,26,180,180,false,p); break;
            case Symbol.Corner:
                L(4,14,4,4); L(4,4,14,4); Ring(11,11,3); L(14,14,20,20); break;
            case Symbol.Check: L(4,12,10,18); L(10,18,20,6); break;
            case Symbol.Plus: L(12,4,12,20); L(4,12,20,12); break;
        }
        c.Restore();
    }
}
