using Android.Views;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

internal sealed class PenReader(Profile profile, System.Action<Signal> emit)
{
    readonly Gestures recognizer = new(profile, emit);
    readonly Handler timer = new(Looper.MainLooper!);
    bool ticking;

    public void Read(MotionEvent e, Vector2 p, Vector2 size)
    {
        bool side = (e.ButtonState & MotionEventButtonState.StylusPrimary) != 0;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down: recognizer.Begin(p, e.EventTime, side, size); break;
            case MotionEventActions.Move: recognizer.Move(p, e.EventTime, side); break;
            case MotionEventActions.Up: recognizer.Finish(p, e.EventTime, side); break;
            case MotionEventActions.Cancel: Cancel(); break;
        }
        if (!ticking && recognizer.NeedsTimer) Tick();
    }

    void Tick()
    {
        recognizer.Advance(SystemClock.UptimeMillis());
        ticking = recognizer.NeedsTimer;
        if (ticking) timer.PostDelayed(Tick, 16);
    }

    public void Cancel()
    {
        timer.RemoveCallbacksAndMessages(null);
        ticking = false;
        recognizer.Cancel();
    }
}
