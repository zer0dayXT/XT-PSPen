using Android.Graphics;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    const int TapWidth = 480;
    readonly MapTaps taps = new();
    TapPan? pan;
    Button? tapButton;
    bool tapActive, manualMap, menusOnly, tracking, stickBusy;
    PanReference? reference;
    int cursorFrames, missedFrames;
    long releasedAt;
    bool TapExperiment => profile.UsingMap && profile.TapToMove &&
        Calibration.IsStick(profile.Bindings[Gesture.Hover]) && map.Ready(profile.Bindings[Gesture.Hover]);
    bool BlockedCapture => scanStatus is "Protected" or "No frames";

    void StopMapTaps()
    {
        CancelMapMove();
        reader?.SetMapTap(null);
        tapActive = manualMap = menusOnly = tracking = false;
        cursorFrames = missedFrames = 0;
    }

    void CancelMapMove()
    {
        if (stickBusy) output.Cancel();
        stickBusy = false;
        pan = null;
        reference = null;
        taps.Cancel();
    }

    void SwitchTapMode()
    {
        if (!RemoteFocused()) { Close(); return; }
        if (tapActive) { menusOnly = true; manualMap = false; }
        else
        {
            menusOnly = false;
            manualMap = BlockedCapture || cursorFrames < 2;
        }
        UpdateTapMode();
        if (manualMap)
            Toast.MakeText(this, BlockedCapture ? "Approximate map taps. Switch off before using menus."
                : "Visual tracking locked on. Switch off before using menus.", ToastLength.Long)!.Show();
    }

    void UpdateTapMode()
    {
        bool active = manualMap || (!menusOnly && cursorFrames >= 2 && !BlockedCapture);
        if (active != tapActive)
        {
            CancelMapMove();
            reader?.Cancel();
            tapActive = active;
            reader?.SetMapTap(active ? OnMapTap : null);
            Android.Util.Log.Info("PSPen", $"Tap navigation active={active} manual={manualMap}");
        }
        if (tapButton == null) return;
        tapButton.Text = manualMap ? (BlockedCapture ? "Map ≈" : "Map lock") : active ? "Map auto" :
            menusOnly || BlockedCapture ? "Map off" : "Auto · menus";
        tapButton.SetTextColor(active ? Color.Rgb(103, 229, 193) : Color.White);
    }

    void OnMapTap(Vector2 point, Vector2 size, long at)
    {
        if (!mapping || !tapActive || !RemoteFocused() || !Authorized || Frame != map.WindowFrame)
        { CancelMapMove(); return; }
        var action = taps.Tap(profile, point, at);
        Android.Util.Log.Info("PSPen", $"Map tap {action}, {(BlockedCapture ? "approximate" : "visual")}");
        if (action == TapAction.Queued) return;
        if (action == TapAction.Select) { SelectMapTarget(); return; }
        if (stickBusy) output.Cancel();
        stickBusy = false;
        tracking = !BlockedCapture;
        long panStarted = SystemClock.UptimeMillis();
        var current = pan = new TapPan((point - size / 2) / (size.X / 2), tracking);
        if (current.Centered) { Land(); return; }
        if (tracking && (previousFrame == null || panStarted - frameAt > 800))
        { LostMap(); return; }
        ui.PostDelayed(() => { if (pan == current) LostMap(); }, 20000);
        MoveMap(current);
    }

    void SelectMapTarget()
    {
        if (!mapping || !tapActive || !Authorized || !RemoteFocused() || Frame != map.WindowFrame) return;
        if (!map.Ready(Control.Cross)) { StopWithMessage("Calibrate Cross to select."); return; }
        Android.Util.Log.Info("PSPen", "Map tap → Cross");
        controller!.Press(Control.Cross);
    }

    void MoveMap(TapPan current)
    {
        if (!mapping || !tapActive || pan != current || !RemoteFocused() || !Authorized ||
            blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        reference = tracking && previousFrame != null ? new PanReference(previousFrame, current.Remaining) : null;
        var pulse = current.Next(profile);
        stickBusy = true;
        Android.Util.Log.Info("PSPen", $"Map move {current.Steps}, {pulse.Duration} ms at {pulse.Stick.Length():P1}, remaining {current.Remaining * game.Width() / 2} px");
        controller!.Pulse(profile.Bindings[Gesture.Hover], pulse.Stick, pulse.Duration, _ =>
        {
            if (pan != current) return;
            stickBusy = false;
            releasedAt = SystemClock.UptimeMillis();
            if (!tracking) Land();
        });
    }

    void Land()
    {
        if (tracking) Android.Util.Log.Info("PSPen", $"Map arrived · {pan?.Steps} pulses · estimated error {pan?.Remaining.Length() * game.Width() / 2:F1} px");
        pan = null;
        reference = null;
        if (taps.Arrive()) SelectMapTarget();
    }

    void LostMap(bool stationary = false)
    {
        Android.Util.Log.Info("PSPen", $"Map stopped · tracking lost after {pan?.Steps} pulses");
        CancelMapMove();
        Toast.MakeText(this, stationary ? "Map stayed still. Pause and check PXPlay’s left stick with a finger."
            : "Tracking lost. Movement stopped.", ToastLength.Short)!.Show();
    }

    void TapFrame(long at, PanReference? measured, MapMotion? motion, bool cursor)
    {
        scanFailures = 0;
        frameAt = at;
        scanStatus = cursor ? "Cursor" : "No cursor";
        ScheduleScan();
        if (cursor)
        {
            missedFrames = 0;
            cursorFrames = Math.Min(2, cursorFrames + 1);
        }
        else if (cursorFrames < 2 || ++missedFrames >= 3) cursorFrames = 0;
        UpdateTapMode();
        if (pan is not { } current || !tracking || stickBusy || measured == null || measured != reference) return;
        long elapsed = at - releasedAt;
        if (elapsed > 2400) { LostMap(); return; }
        if (!manualMap && !cursor) return;
        if (!measured.Settled(motion, elapsed) || motion is not { } m) return;
        current.Observe(m, TapWidth);
        Android.Util.Log.Info("PSPen", $"Map shift {m.Shift * game.Width() / TapWidth} px · {m.Matches} patches");
        if (current.Centered) { Land(); return; }
        if (!current.Refine()) { LostMap(m.Shift.Length() < .72f); return; }
        MoveMap(current);
    }
}
