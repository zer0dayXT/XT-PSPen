using Android.Views;
using Android.Graphics;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    bool streamReady, toolsOpen, autoPending;
    readonly CornerHold corner = new();
    readonly Handler cornerTimer = new(Looper.MainLooper!);
    readonly Handler toolTimer = new(Looper.MainLooper!);
    View? handle;
    int cornerWidth, cornerHeight;

    void ConfigureCorner()
    {
        var metrics = Resources!.DisplayMetrics!;
        cornerWidth = CornerHold.Pixels(metrics.Xdpi, Density);
        cornerHeight = CornerHold.Pixels(metrics.Ydpi, Density);
        Android.Util.Log.Info("PSPen", $"Corner {cornerWidth}x{cornerHeight}px hold={profile.CornerHoldMs}ms auto={profile.AutoStart}");
    }

    void ClearCorner()
    {
        cornerTimer.RemoveCallbacksAndMessages(null);
        toolTimer.RemoveCallbacksAndMessages(null);
        corner.Cancel();
        Remove(ref handle);
    }

    void Standby()
    {
        // While mapping, Accessibility handles the full pen area. Keep the
        // finger handle clear of the L2 touch target at (153,153).
        var zone = new View(this) { Clickable = true };
        int w = mapping ? cornerWidth * 2 / 5 : cornerWidth;
        int h = mapping ? cornerHeight * 2 / 5 : cornerHeight;
        var lp = Layout(w, h);
        lp.Title = "PSPen corner";
        lp.Gravity = GravityFlags.Top | GravityFlags.Left;
        zone.Touch += (_, a) =>
        {
            a.Handled = true;
            if (a.Event is not { } e || handle != zone) return;
            CornerInput(e, new(e.RawX, e.RawY));
        };
        handle = zone;
        wm.AddView(zone, lp);
    }

    bool CornerInput(MotionEvent e, Vector2 p)
    {
        if (e.ActionMasked == MotionEventActions.Down)
        {
            cornerTimer.RemoveCallbacksAndMessages(null);
            if (!corner.Begin(p, cornerWidth, cornerHeight, e.EventTime, profile.CornerHoldMs))
                return false;
            reader?.Cancel();
            CancelMapMove();
            (pointer as HoverPointer)?.ShowRing(false);
            cornerTimer.PostDelayed(() =>
            {
                if (!streamReady || calibrator != null || !corner.Reveal(SystemClock.UptimeMillis()) ||
                    !RemoteFocused()) return;
                toolsOpen = !toolsOpen;
                Android.Util.Log.Info("PSPen", $"Corner hold · toolbar={toolsOpen}");
                ShowBar();
            }, Math.Clamp(profile.CornerHoldMs, 250, 1500));
            return true;
        }
        if (corner.Active)
        {
            if (e.ActionMasked == MotionEventActions.Move) corner.Move(p, cornerWidth, cornerHeight);
            if (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel)
            {
                corner.Cancel();
                cornerTimer.RemoveCallbacksAndMessages(null);
            }
            return true;
        }
        // Hovering on the way to the handle must not pan the map.
        if (p.X < cornerWidth && p.Y < cornerHeight &&
            e.ActionMasked is MotionEventActions.HoverMove or MotionEventActions.HoverEnter)
        {
            reader?.Leave();
            (pointer as HoverPointer)?.ShowRing(false);
            return true;
        }
        return false;
    }

    void HideTools()
    {
        toolsOpen = false;
        ShowBar();
    }

    void RefreshTimeout()
    {
        toolTimer.RemoveCallbacksAndMessages(null);
        if (!toolsOpen || !mapping) return;
        toolTimer.PostDelayed(() =>
        {
            if (streamReady && mapping && toolsOpen && calibrator == null && bar != null) HideTools();
        }, 9000);
    }

    void OpenSettings()
    {
        if (mapping) Pause();
        StartActivity(new Android.Content.Intent(this, typeof(MainActivity))
            .AddFlags(Android.Content.ActivityFlags.NewTask | Android.Content.ActivityFlags.ClearTop));
    }
}
