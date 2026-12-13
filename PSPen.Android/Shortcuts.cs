using Android.Graphics;
using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    readonly Dictionary<Button, Control> shortcutKeys = [];
    Button? heldShortcut;

    static string ShortcutLabel(Control key) => key switch
    {
        Control.L2 => "− Zoom",
        Control.R2 => "+ Zoom",
        Control.L1 => "‹ Tab",
        Control.R1 => "Tab ›",
        Control.L3 => "Focus",
        Control.R3 => "Map",
        Control.Touchpad => "Touchpad",
        Control.Options => "Menu",
        _ => key.ToString()
    };

    Button GameButton(Control key, string title, bool time = false, bool speed = false)
    {
        void Pulse(int duration)
        {
            if (!mapping) return;
            ShowFeedback(key, key == Control.Triangle ? (duration > 300 ? "△ Hold" : "△ Tap") : key.ToString());
            Dispatch(new(Gesture.Tap, key, PulseMs: duration));
        }

        var button = Tool(title, () => Pulse(speed ? profile.TimeHoldMs : 55));
        button.ContentDescription = title + " · " + key;
        if (time || speed)
        {
            button.SetBackgroundColor(Color.ParseColor(speed ? "#F025685E" : "#F062E1BE"));
            if (time) button.SetTextColor(Color.ParseColor("#091C26"));
        }
        if (!map.Ready(key))
        {
            button.SetBackgroundColor(Color.ParseColor("#EA172537"));
            button.SetTextColor(Color.ParseColor("#91A1B3"));
        }

        if (!speed && Controller.CanHold(key))
        {
            // Accessibility owns S Pen events, so the pen can drive a live
            // down/up pair. A finger still belongs to Android until it lifts.
            shortcutKeys[button] = key;
            button.Touch += (_, a) =>
            {
                a.Handled = true;
                var e = a.Event!;
                switch (e.ActionMasked)
                {
                    case MotionEventActions.Down:
                        button.Pressed = true;
                        break;
                    case MotionEventActions.Up:
                        button.Pressed = false;
                        if (e.GetX() < 0 || e.GetY() < 0 || e.GetX() >= button.Width || e.GetY() >= button.Height) return;
                        var duration = e.EventTime - e.DownTime;
                        Pulse(duration < 360 ? 55 : key == Control.Triangle ? profile.TimeHoldMs : (int)Math.Min(2000, duration));
                        break;
                    case MotionEventActions.Cancel:
                        button.Pressed = false;
                        break;
                }
            };
        }
        return button;
    }

    void ReleaseShortcut(bool cancel)
    {
        if (heldShortcut == null) return;
        var button = heldShortcut;
        heldShortcut = null;
        button.Pressed = false;
        Dispatch(new(Gesture.Hold, shortcutKeys[button], End: true, Cancel: cancel, Sustain: true));
    }
}
