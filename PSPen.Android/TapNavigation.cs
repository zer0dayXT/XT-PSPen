using Android.Graphics;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    const int TapWidth = 480;
    readonly MapTaps taps = new();
    PanResponse response = new();
    int heldMs;
    TapPan? pan;
    Button? tapButton;
    bool tapActive, manualMap, menusOnly, tracking, stickBusy;
    PanReference? reference;
    SystemProjection? systemView, origin;
    Vector2? priorResidual;
    bool corrected;
    int cursorFrames, missedFrames;
    long deflectedAt, releasedAt;
    // The streamed view lags the stick command. Use the approximate frame age
    // for timing, never to declare arrival.
    int VideoMs(long at) => (int)Math.Max(0, Math.Min(at - 90, releasedAt) - deflectedAt);
    bool TapExperiment => profile.UsingMap && profile.TapToMove &&
        Calibration.IsStick(profile.Bindings[Gesture.Hover]) && map.Ready(profile.Bindings[Gesture.Hover]);
    bool BlockedCapture => scanStatus is "Protected" or "No frames";

    void StopMapTaps()
    {
        CancelMapMove();
        response = new();
        reader?.SetMapTap(null);
        tapActive = manualMap = menusOnly = tracking = false;
        cursorFrames = missedFrames = 0;
    }

    void CancelMapMove()
    {
        origin = null;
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
        bool interrupting = pan != null;
        if (stickBusy && pan is { } prior)
        {
            prior.EndHold();
            output.RecheckTiming();
            Android.Util.Log.Info("PSPen", "New target · releasing previous stick at center");
        }
        stickBusy = false;
        tracking = !BlockedCapture;
        long panStarted = SystemClock.UptimeMillis();
        var current = pan = new TapPan((point - size / 2) / (size.X / 2), tracking);
        if (current.Centered) { Land(); return; }
        if (tracking && (previousFrame == null || panStarted - frameAt > 800))
        { LostMap(); return; }
        corrected = false;
        bool calibrated = tracking && !interrupting && profile.MapSpeed == 40 &&
            !profile.InvertX && !profile.InvertY && profile.Bindings[Gesture.Hover] == Control.LeftStick &&
            map.Width == 2960 && map.Height == 1848 &&
            Math.Abs(map.Radii[Control.LeftStick] * map.Height - 188) < 1 &&
            profile.Rates.AimFor(profile) == null && Math.Abs(profile.Drive.StickPercent - 40) < .01;
        StartPan(current, calibrated ? systemView : null);
    }

    void SelectMapTarget()
    {
        if (!mapping || !tapActive || !Authorized || !RemoteFocused() || Frame != map.WindowFrame) return;
        if (!map.Ready(Control.Cross)) { StopWithMessage("Calibrate Cross to select."); return; }
        Android.Util.Log.Info("PSPen", "Map tap → Cross");
        controller!.Press(Control.Cross);
    }

    void StartPan(TapPan current, SystemProjection? projection)
    {
        if (!mapping || !tapActive || pan != current || !RemoteFocused() || !Authorized ||
            blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        reference = tracking && previousFrame != null ? new PanReference(previousFrame, current.Remaining) : null;
        ui.PostDelayed(() => { if (pan == current) LostMap(); }, 20000);
        var measured = projection?.Plan(current.Remaining * 1480);
        origin = measured.HasValue ? projection : null;
        priorResidual = null;
        var pulse = current.Plan(profile, response, measured);
        if (origin is { } pose)
            Android.Util.Log.Info("PSPen", $"System pan · pitch ratio {pose.Pitch:F2} · radius {pose.Radius:F1} · correction {corrected}");
        deflectedAt = SystemClock.UptimeMillis() + Controller.SettleMs;
        releasedAt = long.MaxValue;
        stickBusy = true;
        // A periodic capture just after DOWN sees the old video frame.
        // Re-phase the pending scan to allow for stream latency and leave
        // time to retime a short pan. Never overlap a capture in progress.
        if (tracking && scanQueued && pulse.Duration >= 460)
        {
            scans.RemoveCallbacksAndMessages(null);
            ScheduleScan(375);
        }
        Android.Util.Log.Info("PSPen", $"Straight pan {pulse.Duration} ms at {pulse.Stick.Length():P1}, target {current.Remaining * game.Width() / 2} px");
        controller!.Pulse(profile.Bindings[Gesture.Hover], pulse.Stick, pulse.Duration, elapsed =>
        {
            if (pan != current) return;
            heldMs = elapsed;
            stickBusy = false;
            releasedAt = SystemClock.UptimeMillis();
            if (!tracking) Land();
        }, () => current.HoldMs);
    }

    void Land()
    {
        if (tracking) Android.Util.Log.Info("PSPen", $"Map arrived · estimated error {pan?.Remaining.Length() * game.Width() / 2:F1} px");
        pan = null;
        origin = null;
        reference = null;
        if (taps.Arrive()) SelectMapTarget();
    }

    void LostMap(bool stationary = false)
    {
        Android.Util.Log.Info("PSPen", stationary ? "Map stopped · no displacement" : "Map stopped · tracking lost");
        CancelMapMove();
        Toast.MakeText(this, stationary ? "Map stayed still. Pause PSPen, then drag the left stick back toward the system with a finger."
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
        if (pan is not { } current || !tracking || measured == null || measured != reference) return;
        if (origin is { } start)
        {
            if (stickBusy || at < releasedAt + 500) return;
            if (at > releasedAt + 2700) { LostMap(); return; }
            if ((!manualMap && !cursor) || systemView is not { } end ||
                start.Remaining(current.Remaining * 1480, end) is not { } residual)
            { priorResidual = null; return; }
            var last = priorResidual;
            priorResidual = residual;
            if (last == null || Vector2.Distance(last.Value, residual) > 4) return;
            float errorPx = residual.Length();
            float initial = current.Remaining.Length() * 1480;
            Android.Util.Log.Info("PSPen", $"System landing · estimated residual {residual} px");
            if (errorPx <= 11) { Land(); return; }
            if (!corrected && errorPx < Math.Min(65, initial * .65f) && end.Plan(residual).HasValue)
            {
                corrected = true;
                var trim = pan = new TapPan(residual / 1480, true);
                StartPan(trim, end);
                return;
            }
            if (errorPx <= 18 && errorPx < initial * .65f) Land();
            else LostMap(Vector2.Distance(start.Star, end.Star) < 3);
            return;
        }
        if (stickBusy || at < releasedAt + 120)
        {
            if (motion is not { } delta || previousFrame == null) return;
            // A stationary overlay may win one frame. Keep the last moving
            // reference so the next camera sample can recover the full shift.
            bool retimed = current.UpdateHold(delta, TapWidth, VideoMs(at));
            if (delta.Shift.LengthSquared() >= .5f)
                reference = new PanReference(previousFrame, current.Remaining);
            if (stickBusy && retimed)
            {
                output.RecheckTiming();
                Android.Util.Log.Info("PSPen", $"Pan timing updated to {current.HoldMs} ms · {delta.Matches} patches");
            }
            return;
        }
        long elapsed = at - releasedAt;
        if (elapsed > 2400) { LostMap(); return; }
        if (!manualMap && !cursor) return;
        if (!measured.Settled(motion, elapsed) || motion is not { } m) return;
        current.Observe(m, TapWidth);
        if (m.Matches >= 7) current.LearnLanding(heldMs);
        Android.Util.Log.Info("PSPen", $"Camera travel {current.Travel * game.Width() / 2} px · {m.Matches} patches");
        if (current.WithinReticle) { Land(); return; }
        if (current.Travel.Length() < .003f) { LostMap(true); return; }
        // Never start a second contact or reverse the stick. Keep an
        // unconfirmed landing from selecting an unintended object.
        float error = current.Remaining.Length() * game.Width() / 2;
        Android.Util.Log.Info("PSPen", $"Pan ended outside reticle · estimated error {error:F1} px");
        CancelMapMove();
        Toast.MakeText(this, "Outside the reticle. Tap again to aim.", ToastLength.Short)!.Show();
    }
}
