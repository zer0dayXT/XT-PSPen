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
    int cursorFrames;
    long panStarted, releasedAt;
    bool TapExperiment => profile.UsingMap && profile.TapToMove &&
        Calibration.IsStick(profile.Bindings[Gesture.Hover]) && map.Ready(profile.Bindings[Gesture.Hover]);
    bool BlockedCapture => scanStatus is "Protected" or "No frames";

    void StopMapTaps()
    {
        CancelMapMove();
        reader?.SetMapTap(null);
        tapActive = manualMap = menusOnly = tracking = false;
        cursorFrames = 0;
    }

    void CancelMapMove()
    {
        if (stickBusy) output.Cancel();
        stickBusy = false;
        pan = null;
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
            Toast.MakeText(this, "Approximate map taps. Tap Map ≈ again before using menus.", ToastLength.Long)!.Show();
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
        tapButton.Text = manualMap ? "Map ≈" : active ? "Map auto" :
            menusOnly || BlockedCapture ? "Map off" : "Auto · menus";
        tapButton.SetTextColor(active ? Color.Rgb(103, 229, 193) : Color.White);
    }

    void OnMapTap(Vector2 point, Vector2 size, long at)
    {
        if (!mapping || !tapActive || !RemoteFocused() || !Authorized || Frame != map.WindowFrame)
        { CancelMapMove(); return; }
        var action = taps.Tap(profile, point, at);
        Android.Util.Log.Info("PSPen", $"Map tap {action}, {(manualMap ? "approximate" : "visual")}");
        if (action == TapAction.Queued) return;
        if (action == TapAction.Select) { SelectMapTarget(); return; }
        if (stickBusy) output.Cancel();
        stickBusy = false;
        tracking = !manualMap;
        panStarted = SystemClock.UptimeMillis();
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
        var pulse = current.Next(profile);
        stickBusy = true;
        Android.Util.Log.Info("PSPen", $"Map move {current.Steps}, {pulse.Duration} ms at {pulse.Stick.Length():P1}");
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
        pan = null;
        if (taps.Arrive()) SelectMapTarget();
    }

    void LostMap()
    {
        CancelMapMove();
        Toast.MakeText(this, "Tracking lost. Movement stopped.", ToastLength.Short)!.Show();
    }

    void TapFrame(long at, MapMotion? motion, bool cursor)
    {
        scanFailures = 0;
        frameAt = at;
        scanStatus = cursor ? "Cursor" : "No cursor";
        ScheduleScan();
        cursorFrames = cursor ? Math.Min(2, cursorFrames + 1) : 0;
        UpdateTapMode();
        if (pan is not { } current || !tracking || at < panStarted) return;
        if (motion is not { } m || Math.Abs(m.Scale - 1) > .05f) { LostMap(); return; }
        current.Observe(m, TapWidth);
        if (stickBusy || at < releasedAt + 350 || m.Shift.Length() > .5f) return;
        if (current.Centered) { Land(); return; }
        if (!current.Refine()) { LostMap(); return; }
        MoveMap(current);
    }
}
