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
    Button? fleetButton;
    bool fleetVisible, fleetCommands, fleetGestureInTransit;
    long confirmUntil;
    int fleetMode;

    internal void FleetChanged(bool visible)
    {
        fleetVisible = visible;
        bool next = fleetMode == 1 || (fleetMode == 0 && visible);
        if (next != fleetCommands)
        {
            CancelMapMove();
            fleetCommands = next;
            reader?.SetFleet(next);
            Android.Util.Log.Info("PSPen", $"Fleet commands={next} detected={visible} mode={fleetMode}");
        }
        ShowFleetState();
    }

    void ShowFleetState()
    {
        if (fleetButton == null) return;
        var mode = fleetMode switch
        {
            1 => "Fleet on",
            2 => "Fleet off",
            _ => fleetCommands ? "Fleet ✓" : "Fleet auto"
        };
        if (fleetCommands && taps.FleetTarget)
        {
            if (taps.Pending == Control.Square) mode += " · □ queued";
            else if (taps.PendingCross) mode += " · X queued";
            else if (!taps.Moving && SystemClock.UptimeMillis() <= confirmUntil) mode += " · Tap for X";
        }
        fleetButton.Text = mode;
        fleetButton.SetTextColor(fleetCommands ? Color.Rgb(103, 229, 193) : Color.White);
    }

    void CycleFleet()
    {
        fleetMode = (fleetMode + 1) % 3;
        FleetChanged(fleetVisible);
    }
    PanReference? reference;
    SystemProjection? systemView;
    byte[]? detailFrame;
    CameraMove? cameraMove;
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
        reader?.SetFleet(false);
        fleetVisible = fleetCommands = false;
        fleetMode = 0;
        tapActive = manualMap = menusOnly = tracking = false;
        cursorFrames = missedFrames = 0;
    }

    void CancelMapMove()
    {
        bool fleet = taps.FleetTarget;
        if (fleet && taps.Pending != Control.Off)
            Android.Util.Log.Info("PSPen", $"Fleet cancelled before {taps.Pending}");
        ReleaseLive();
        cameraMove = null;
        waitingForFrame = null;
        if (stickBusy) output.Cancel();
        stickBusy = false;
        pan = null;
        reference = null;
        taps.Cancel();
        if (fleet) ShowFleetState();
    }

    void SwitchTapMode()
    {
        if (!RemoteFocused()) { Close(); return; }
        reader?.Cancel();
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
        reader?.SetFleetTap(menusOnly ? null : OnFleetTap);
        if (active != tapActive)
        {
            CancelMapMove();
            // A reticle can blink while a ship panel stays open. Do not
            // erase a hold or the first half of a fleet double tap.
            if (!fleetCommands) reader?.Cancel();
            tapActive = active;
            if (live != null) live.OnMap = active;
            reader?.SetMapTap(active ? OnMapTap : null, active ? OnMapDoubleTap : null);
            Android.Util.Log.Info("PSPen", $"Tap navigation active={active} manual={manualMap}");
        }
        if (tapButton == null) return;
        tapButton.Text = manualMap ? (BlockedCapture ? "Map ≈" : "Map lock") : active ? "Map auto" :
            menusOnly || BlockedCapture ? "Map off" : "Auto · menus";
        tapButton.SetTextColor(active ? Color.Rgb(103, 229, 193) : Color.White);
    }

    void OnFleetTap(Vector2 point, Vector2 size, long at)
    {
        if (!mapping || !fleetCommands || menusOnly || !RemoteFocused()) return;
        if (fleetGestureInTransit && !taps.FleetTarget) return;
        if (!tapActive || BlockedCapture)
        {
            Android.Util.Log.Info("PSPen", "Fleet tap skipped · no visual map");
            Toast.MakeText(this, BlockedCapture ? "Share PXPlay to target a ship."
                : "No reticle. If the map has focus, tap Auto · menus for Map lock.", ToastLength.Short)!.Show();
            return;
        }
        Navigate(point, size, at, true);
    }

    void OnMapTap(Vector2 point, Vector2 size, long at) => Navigate(point, size, at, false);
    void OnMapDoubleTap(Vector2 point, Vector2 size, long at) => Navigate(point, size, at, false, confirm: true);

    void Navigate(Vector2 point, Vector2 size, long at, bool fleet, bool confirm = false)
    {
        if (!mapping || fleet != fleetCommands || !tapActive || !RemoteFocused() || !Authorized || Frame != map.WindowFrame)
        { CancelMapMove(); return; }
        var action = taps.Tap(profile, point, at, fleet ? size / 2 : null);
        if (confirm && action == TapAction.Move) taps.Tap(profile, point, at);
        if (fleet) ShowFleetState();
        Android.Util.Log.Info("PSPen", fleet ? $"Fleet tap {action} · {taps.Pending}" :
            $"Map tap {action}, {(BlockedCapture ? "approximate" : "visual")}");
        if (action == TapAction.Queued) return;
        if (action == TapAction.Select) { SelectMapTarget(); return; }
        if (live!=null)
        {
            ReleaseLive();
            StartJourney((point-size/2)*Density,at);
            return;
        }
        bool interrupting = pan != null;
        cameraMove = null;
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
            profile.CurrentRates.AimFor(profile) == null && Math.Abs(profile.Drive.StickPercent - 40) < .01;
        var view = systemView;
        if (profile.ProCamera && view is not { Supported: true })
        {
            // Reuse only the tilt when the orbit is obscured. Never reuse
            // the star's old coordinates as the origin of a new contact.
            var fallback = SystemProjection.ProDefault;
            if (proPitchAt > 0 && frameAt - proPitchAt is >= 0 and < 5000)
                fallback = fallback with { Pitch = recentProPitch };
            view = fallback;
        }
        var move = calibrated ? CameraMove.Create(current.Remaining * 1480, detailFrame, view) : null;
        if (move == null && tracking)
            Android.Util.Log.Info("PSPen", $"Standard pan · calibrated={calibrated} · pose={systemView?.Pitch:F2} · detail={detailFrame?.Length}");
        StartPan(current, move);
    }

    void SelectMapTarget(Control key = Control.Cross)
    {
        if (!mapping || !tapActive || blockedOutput || !Authorized || !RemoteFocused() || Frame != map.WindowFrame) return;
        if (!map.Ready(key)) { StopWithMessage($"Calibrate {key} to select."); return; }
        string source = fleetCommands ? "Fleet order" : "Map tap";
        Android.Util.Log.Info("PSPen", $"{source} → {key}");
        controller!.Press(key, elapsed: ms => Android.Util.Log.Info("PSPen", $"{source} {key} sent {ms} ms"));
    }

    void StartPan(TapPan current, CameraMove? move)
    {
        if (!mapping || !tapActive || pan != current || !RemoteFocused() || !Authorized ||
            blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        reference = tracking && previousFrame != null ? new PanReference(previousFrame, current.Remaining) : null;
        ui.PostDelayed(() => { if (pan == current) LostMap(); }, 20000);
        cameraMove = move;
        priorResidual = null;
        var pulse = current.Plan(profile, response, move?.Pulse);
        if (move != null)
            Android.Util.Log.Info("PSPen", $"Acceleration pan · profile={move.View.Camera} · pitch={move.View.Pitch:F2} · radius={move.View.Radius:F1} · patches={move.Patch.Usable}");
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
        float? error = tracking ? measuredError ?? pan?.Remaining.Length() * game.Width() / 2 : null;
        if (tracking) Android.Util.Log.Info("PSPen", $"Map arrived · estimated error {error:F1} px");
        pan = null;
        cameraMove = null;
        waitingForFrame = null;
        reference = null;
        long now = SystemClock.UptimeMillis();
        var command = taps.Complete(fleetCommands, error, now);
        if (taps.FleetTarget)
        {
            int window = Math.Clamp(profile.SelectWindowMs, 100, 5000);
            confirmUntil = now + window;
            ui.PostDelayed(ShowFleetState, window + 1);
        }
        if (fleetCommands) ShowFleetState();
        if (command != Control.Off) SelectMapTarget(command);
    }

    void LostMap(bool stationary = false)
    {
        Android.Util.Log.Info("PSPen", stationary ? "Map stopped · no displacement" : "Map stopped · tracking lost");
        CancelMapMove();
        Toast.MakeText(this, stationary ? "Map stayed still. Pause PSPen, then drag the left stick back toward the system with a finger."
            : "Tracking lost. Movement stopped.", ToastLength.Short)!.Show();
    }

    void TapFrame(long at, PanReference? measured, MapMotion? motion, bool cursor, CameraMove? sampledMove, Landing? landing)
    {
        scanFailures = 0;
        frameAt = at;
        scanStatus = cursor ? "Cursor" : "No cursor";
        // Count processing time toward the interval. Keep captures serialized
        // and leave Android's screenshot rate limiter enough room.
        int age = (int)Math.Clamp(SystemClock.UptimeMillis() - at, 0, 340);
        ScheduleScan(cameraMove == null ? 360 : 360 - age);
        if (cursor)
        {
            missedFrames = 0;
            cursorFrames = Math.Min(2, cursorFrames + 1);
        }
        else if (cursorFrames < 2 || ++missedFrames >= 3) cursorFrames = 0;
        UpdateTapMode();
        if (live!=null || pan is not { } current || !tracking) return;
        if (waitingForFrame == current)
        {
            if (at >= journeyStarted + 200 && (manualMap || cursor)) BeginPan(current);
            return;
        }
        if (measured == null || measured != reference || sampledMove != cameraMove) return;
        if (cameraMove is { } move)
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
            Android.Util.Log.Info("PSPen", $"Single landing · local={sample.Local} · residual {residual} px · error {errorPx:F1}");
            if (errorPx <= 11) { Land(errorPx); return; }
            // A missed landing clears any pending Cross. Never start another hold.
            CancelMapMove();
            Toast.MakeText(this, "Outside the reticle. Tap again to aim.", ToastLength.Short)!.Show();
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
