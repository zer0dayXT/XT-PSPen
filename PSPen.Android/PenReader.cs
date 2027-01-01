using Android.Views;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

internal sealed class PenReader(Profile profile, System.Action<Signal> emit, Profiles profiles, System.Action? learned = null)
{
    static float MinimumCircle(Profiles profiles)
    {
        var metrics = Android.Content.Res.Resources.System!.DisplayMetrics!;
        return profiles.CircleDiameterDp((metrics.Xdpi + metrics.Ydpi) / 2, metrics.Density);
    }

    readonly IPenGestures recognizer = GamePresets.Recognizer(profile, emit, learned, learned == null ? null :
        message => Android.Util.Log.Info("PSPen", message), MinimumCircle(profiles));
    readonly Handler timer = new(Looper.MainLooper!);
    bool ticking;
    long lastButtonAt = -1000;
    public bool KeepTapFrame(Vector2 point, long now) =>
        recognizer is AssignmentGestures pen && pen.KeepTapFrame(point, now);
    public bool HasHover { get; } = profile.UseAssignments && Calibration.IsStick(profile.Bindings[Gesture.Hover]);
    public bool SnapEnabled => HasHover && profile.SnapMs > 0;
    public bool UsesButtonInAir => SnapEnabled || (profile.UseAssignments && profile.Dial.Enabled);
    public bool PointToPan { get; } = profile.PointToPan;
    public void WaitForStick() => (recognizer as AssignmentGestures)?.WaitForStick();
    public void SetMapTap(System.Action<Vector2, Vector2, long>? tap, System.Action<Vector2, Vector2, long>? twice = null)
    {
        if (recognizer is AssignmentGestures pen)
        {
            pen.MapTap = tap;
            pen.MapDoubleTap = twice;
        }
    }
    public void ConfigureMapHover(Func<bool> allowed)
    {
        if (recognizer is AssignmentGestures pen) pen.AllowMapHover = allowed;
    }
    public void SetFleet(bool enabled)
    {
        if (recognizer is AssignmentGestures pen) pen.SetFleet(enabled);
    }
    public void SetFleetTap(System.Action<Vector2, Vector2, long>? tap)
    {
        if (recognizer is AssignmentGestures pen) pen.FleetTap = tap;
    }
    public void Measured() => (recognizer as AssignmentGestures)?.Measured();
    public void StickReleased(int sentMs) =>
        (recognizer as AssignmentGestures)?.StickReleased(SystemClock.UptimeMillis(), sentMs);

    public void Read(MotionEvent e, Vector2 p, Vector2 size)
    {
        bool side = (e.ButtonState & MotionEventButtonState.StylusPrimary) != 0;
        if (profile.UseAssignments)
        {
            // Samsung can omit the modifier on DOWN between a held-button
            // hover exit and the first MOVE. Never carry it past a release.
            if (e.ActionMasked == MotionEventActions.ButtonRelease ||
                (!side && e.ActionMasked is MotionEventActions.HoverMove or MotionEventActions.HoverEnter))
                lastButtonAt = -1000;
            else if (side || e.ActionMasked == MotionEventActions.ButtonPress) lastButtonAt = e.EventTime;
            else if (e.ActionMasked == MotionEventActions.Down && e.EventTime - lastButtonAt is >= 0 and <= 80)
                side = true;
        }
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down: recognizer.Begin(p, e.EventTime, side, size); break;
            case MotionEventActions.Move:
                // Include batched points so fast circles keep their direction.
                if (profile.UseAssignments && e.HistorySize > 0)
                {
                    float density = Android.Content.Res.Resources.System!.DisplayMetrics!.Density;
                    var offset = p - new Vector2(e.GetX(), e.GetY()) / density;
                    for (int i = 0; i < e.HistorySize; i++)
                        recognizer.Move(offset + new Vector2(e.GetHistoricalX(i), e.GetHistoricalY(i)) / density,
                            e.GetHistoricalEventTime(i), side);
                }
                recognizer.Move(p, e.EventTime, side);
                break;
            case MotionEventActions.HoverEnter:
                recognizer.ProximityChanged();
                goto case MotionEventActions.HoverMove;
            case MotionEventActions.HoverMove: recognizer.Hover(p, e.EventTime, side, size); break;
            case MotionEventActions.ButtonPress:
            case MotionEventActions.ButtonRelease:
                recognizer.Hover(p, e.EventTime, e.ActionMasked == MotionEventActions.ButtonPress, size);
                break;
            case MotionEventActions.HoverExit:
                if (recognizer is AssignmentGestures gestures) gestures.HoverExit(e.EventTime);
                else recognizer.ProximityChanged();
                break;
            case MotionEventActions.Up: recognizer.Finish(p, e.EventTime, side); break;
            case MotionEventActions.Cancel: Cancel(); break;
        }
        if (!ticking && recognizer.NeedsTimer) Tick();
    }

    public void Leave() => recognizer.Leave();

    void Tick()
    {
        recognizer.Advance(SystemClock.UptimeMillis());
        ticking = recognizer.NeedsTimer;
        if (ticking) timer.PostDelayed(Tick, 16);
    }

    public void Cancel()
    {
        lastButtonAt = -1000;
        timer.RemoveCallbacksAndMessages(null);
        ticking = false;
        recognizer.Cancel();
    }
}
