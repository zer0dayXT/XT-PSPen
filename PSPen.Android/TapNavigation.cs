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
    SystemProjection? systemView;
    byte[]? detailFrame;
    Checkpoint? checkpoint;
    long journeyStarted;
    TapPan? waitingForFrame;
    Vector2? priorResidual;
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
        checkpoint = null;
        waitingForFrame = null;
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
        checkpoint = null;
        waitingForFrame = null;
        reference = null;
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
        journeyStarted = panStarted;
        // A new tap must never consume the last still frame from a moving
        // camera. Queue it once and let the next capture establish the origin.
        if (tracking && (interrupting || previousFrame == null || panStarted - frameAt > 700))
        {
            waitingForFrame = current;
            ui.PostDelayed(() => { if (waitingForFrame == current) LostMap(); }, 1800);
            return;
        }
        BeginPan(current);
    }

    void BeginPan(TapPan current)
    {
        waitingForFrame = null;
        bool calibrated = tracking && profile.MapSpeed == 40 &&
            !profile.InvertX && !profile.InvertY && profile.Bindings[Gesture.Hover] == Control.LeftStick &&
            map.Width == 2960 && map.Height == 1848 &&
            Math.Abs(map.Radii[Control.LeftStick] * map.Height - 188) < 1 &&
            profile.Rates.AimFor(profile) == null && Math.Abs(profile.Drive.StickPercent - 40) < .01;
        var leg = calibrated ? Checkpoint.Create(current.Remaining * 1480, detailFrame, systemView) : null;
        if (leg == null && tracking)
            Android.Util.Log.Info("PSPen", $"Standard pan · calibrated={calibrated} · pose={systemView?.Pitch:F2} · detail={detailFrame?.Length}");
        StartPan(current, leg);
    }

    void SelectMapTarget()
    {
        if (!mapping || !tapActive || !Authorized || !RemoteFocused() || Frame != map.WindowFrame) return;
        if (!map.Ready(Control.Cross)) { StopWithMessage("Calibrate Cross to select."); return; }
        Android.Util.Log.Info("PSPen", "Map tap → Cross");
        controller!.Press(Control.Cross);
    }

    void StartPan(TapPan current, Checkpoint? leg)
    {
        if (!mapping || !tapActive || pan != current || !RemoteFocused() || !Authorized ||
            blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        reference = tracking && previousFrame != null ? new PanReference(previousFrame, current.Remaining) : null;
        ui.PostDelayed(() => { if (pan == current) LostMap(); }, 20000);
        checkpoint = leg;
        priorResidual = null;
        var pulse = current.Plan(profile, response, leg?.Pulse);
        if (leg != null)
            Android.Util.Log.Info("PSPen", $"Checkpoint {leg.Number} · pitch={leg.View?.Pitch:F2} · radius={leg.View?.Radius:F1} · patches={leg.Patch.Usable} · expected residual {leg.Expected} px");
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

    void Land(float? measuredError = null)
    {
        if (tracking) Android.Util.Log.Info("PSPen", $"Map arrived · estimated error {measuredError ?? pan?.Remaining.Length() * game.Width() / 2:F1} px");
        pan = null;
        checkpoint = null;
        waitingForFrame = null;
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

    void TapFrame(long at, PanReference? measured, MapMotion? motion, bool cursor, Checkpoint? sampledLeg, Landing? landing)
    {
        scanFailures = 0;
        frameAt = at;
        scanStatus = cursor ? "Cursor" : "No cursor";
        // Count processing time toward the interval. Keep captures serialized
        // and leave Android's screenshot rate limiter enough room.
        int age = (int)Math.Clamp(SystemClock.UptimeMillis() - at, 0, 340);
        ScheduleScan(checkpoint == null ? 360 : 360 - age);
        if (cursor)
        {
            missedFrames = 0;
            cursorFrames = Math.Min(2, cursorFrames + 1);
        }
        else if (cursorFrames < 2 || ++missedFrames >= 3) cursorFrames = 0;
        UpdateTapMode();
        if (pan is not { } current || !tracking) return;
        if (waitingForFrame == current)
        {
            if (at >= journeyStarted + 200 && (manualMap || cursor)) BeginPan(current);
            return;
        }
        if (measured == null || measured != reference || sampledLeg != checkpoint) return;
        if (checkpoint is { } leg)
        {
            if (stickBusy || at - releasedAt < 500) return;
            if (at - releasedAt > 3200 || at - journeyStarted > 30000) { LostMap(); return; }
            if ((!manualMap && !cursor) || landing is not { } sample)
            { priorResidual = null; return; }
            var last = priorResidual;
            var residual = sample.Residual;
            priorResidual = residual;
            if (last == null || Vector2.Distance(last.Value, residual) > 4) return;
            float errorPx = residual.Length();
            Android.Util.Log.Info("PSPen", $"Checkpoint {leg.Number} landing · local={sample.Local} · residual {residual} px · error {errorPx:F1}");
            if (errorPx <= 11) { Land(errorPx); return; }
            if (leg.CanContinue(residual) && Checkpoint.Create(residual, detailFrame, systemView, leg.Number + 1) is { } next)
            {
                var continuation = pan = new TapPan(residual / 1480, true);
                StartPan(continuation, next);
                return;
            }
            LostMap(Vector2.Distance(leg.Target, residual) < 3);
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
        // Global translation alone gave a false arrival on an 831 px tap.
        // Do not execute queued Cross on a long move without a local reference.
        if (current.WithinReticle)
        {
            if (current.Travel.Length() * game.Width() / 2 > 312)
            {
                Android.Util.Log.Info("PSPen", "Unverified long landing · queued selection cleared");
                CancelMapMove();
            }
            else Land();
            return;
        }
        if (current.Travel.Length() < .003f) { LostMap(true); return; }
        // The standard planner has no local reference for another contact.
        float error = current.Remaining.Length() * game.Width() / 2;
        Android.Util.Log.Info("PSPen", $"Pan ended outside reticle · estimated error {error:F1} px");
        CancelMapMove();
        Toast.MakeText(this, "Outside the reticle. Tap again to aim.", ToastLength.Short)!.Show();
    }
}
