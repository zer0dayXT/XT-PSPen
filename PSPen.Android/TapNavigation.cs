using Android.Graphics;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    const int TapWidth = 480;
    readonly MapTaps taps = new();
    PanResponse response = new();
    AccuracyReport scores = new();
    PerspectiveExperiment? experiment;
    PerspectiveMode experimentMode;
    Button? experimentButton;

    void FinishTrial(PanOutcome outcome, float error = 0, bool hit = false)
    {
        if (experiment?.Finish(outcome, error, hit) is not { } trial) return;
        Storage.SaveAccuracy(this, scores);
        if (experimentButton != null) experimentButton.Text = ExperimentLabel;
        string result = outcome == PanOutcome.Settled ? $"error={error:F1}px hit={hit}" : outcome.ToString();
        Android.Util.Log.Info("PSPen", $"P2 {trial.Name} {result} scored={trial.Scored} pairs={scores.Pairs} " +
            $"wins={scores.Perspective.Wins} hits={scores.Baseline.Hits}/{scores.Perspective.Hits}");
        if (scores.Pairs > 0 && trial.Scored)
            Android.Util.Log.Info("PSPen", $"P2 paired mean px 改善={scores.Baseline.ErrorPixels / scores.Pairs:F1} " +
                $"P2={scores.Perspective.ErrorPixels / scores.Pairs:F1} lost={scores.Baseline.Lost}/{scores.Perspective.Lost}");
    }

    string ExperimentLabel => experimentMode switch
    {
        PerspectiveMode.Compare => $"P2 · Compare {scores.Pairs}",
        PerspectiveMode.Perspective => "P2 only",
        _ => "改善"
    };

    void NextExperimentMode()
    {
        if (pan != null)
        {
            Toast.MakeText(this, "Wait for the camera to stop.", ToastLength.Short)!.Show();
            return;
        }
        experimentMode = experimentMode switch
        {
            PerspectiveMode.Compare => PerspectiveMode.Perspective,
            PerspectiveMode.Perspective => PerspectiveMode.Baseline,
            _ => PerspectiveMode.Compare
        };
        experiment?.ClearPairs();
        ShowBar();
        Toast.MakeText(this, $"{ExperimentLabel}   ·   {scores.Pairs} matched pairs", ToastLength.Short)!.Show();
    }
    int heldMs;
    TapPan? pan;
    Button? tapButton;
    bool tapActive, manualMap, menusOnly, tracking, stickBusy;
    PanReference? reference;
    int cursorFrames, missedFrames;
    long deflectedAt, releasedAt;
    long waitingSince;
    int cameraView, gradientSamples;
    float gradientTotal;
    bool rotatingView;

    void NewCameraView()
    {
        cameraView = Math.Max(cameraView, scores.Readings.LastOrDefault()?.View ?? 0) + 1;
        response = new();
        experiment = TapExperiment ? new(scores) : null;
        if (TapExperiment) Android.Util.Log.Info("PSPen", $"Camera view {cameraView} · fresh speed and perspective estimates");
    }

    void MeasurePerspective(MapMotion motion)
    {
        if (experiment != null && experiment.Grid.Observe(profile.Dial.Percent, motion, out float gradient))
        {
            gradientTotal += gradient;
            gradientSamples++;
        }
    }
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
        FinishTrial(PanOutcome.Interrupted);
        if (stickBusy) output.Cancel();
        stickBusy = false;
        waitingSince = 0;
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
        FinishTrial(PanOutcome.Interrupted);
        if (stickBusy && pan is { } prior)
        {
            prior.EndHold();
            output.RecheckTiming();
            Android.Util.Log.Info("PSPen", "New target · releasing previous stick at center");
        }
        stickBusy = false;
        waitingSince = 0;
        reference = null;
        tracking = !BlockedCapture;
        long panStarted = SystemClock.UptimeMillis();
        var current = pan = new TapPan((point - size / 2) / (size.X / 2), tracking);
        if (current.Centered) { Land(); return; }
        ui.PostDelayed(() => { if (pan == current) LostMap(); }, 20000);
        if (tracking && (previousFrame == null || panStarted - frameAt > 800))
        {
            // A previous landing can still be processing. Wait for a new
            // origin, never issue a command using that stale image.
            waitingSince = panStarted;
            Android.Util.Log.Info("PSPen", $"Waiting for fresh frame · age {panStarted - frameAt} ms");
            ui.PostDelayed(() => { if (pan == current && waitingSince != 0) LostMap(); }, 1500);
            return;
        }
        StartPan(current);
    }

    void SelectMapTarget()
    {
        if (!mapping || !tapActive || !Authorized || !RemoteFocused() || Frame != map.WindowFrame) return;
        if (!map.Ready(Control.Cross)) { StopWithMessage("Calibrate Cross to select."); return; }
        Android.Util.Log.Info("PSPen", "Map tap → Cross");
        controller!.Press(Control.Cross);
    }

    void StartPan(TapPan current)
    {
        if (!mapping || !tapActive || pan != current || !RemoteFocused() || !Authorized ||
            blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        waitingSince = 0;
        reference = tracking && previousFrame != null ? new PanReference(previousFrame, current.Remaining) : null;
        gradientTotal = 0;
        gradientSamples = 0;
        float factor = 1;
        bool comparing = false;
        if (tracking && experiment != null && profile.Rates.AimFor(profile) == null)
        {
            var size = new Vector2(game.Width(), game.Height());
            var offset = current.Remaining * (size.X / 2);
            var position = offset / size + new Vector2(.5f);
            factor = experiment.Begin(experimentMode, position, profile.Dial.Percent, offset.Length()).Applied;
            comparing = true;
        }
        var pulse = current.Plan(profile, response, factor);
        if (comparing)
        {
            var trial = experiment!.CheckDuration(current);
            Android.Util.Log.Info("PSPen", $"P2 {trial.Name} zoom={trial.Zoom} xy={trial.Position} " +
                $"factor={trial.Factor:F3} applied={factor:F3} scored={trial.Scored}");
        }
        deflectedAt = SystemClock.UptimeMillis() + Controller.SettleMs;
        releasedAt = long.MaxValue;
        stickBusy = true;
        // A periodic capture just after DOWN sees the old video frame.
        // Re-phase the pending scan to allow for stream latency and leave
        // time to retime a short pan. Never overlap a capture in progress.
        if (tracking && scanQueued && pulse.Duration >= 460)
        {
            scans.RemoveCallbacksAndMessages(null);
            ScheduleScan(310);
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
        reference = null;
        if (taps.Arrive()) SelectMapTarget();
    }

    void LostMap(bool stationary = false)
    {
        FinishTrial(PanOutcome.Lost);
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
        long age = SystemClock.UptimeMillis() - at;
        // Include comparison time in the interval between captures.
        ScheduleScan(pan == null ? 360 : (int)Math.Clamp(365 - age, 10, 365));
        if (cursor)
        {
            missedFrames = 0;
            cursorFrames = Math.Min(2, cursorFrames + 1);
        }
        else if (cursorFrames < 2 || ++missedFrames >= 3) cursorFrames = 0;
        UpdateTapMode();
        if (pan is not { } current || !tracking) return;
        if (waitingSince != 0)
        {
            if (at >= waitingSince && age <= 400 && (manualMap || cursor)) StartPan(current);
            return;
        }
        if (measured == null || measured != reference) return;
        Android.Util.Log.Info("PSPen", $"Pan frame video={VideoMs(at)}ms age={age}ms matches={motion?.Matches ?? 0} " +
            $"shift={motion?.Shift} cursor={cursor} held={stickBusy}");
        if (stickBusy || at < releasedAt + 120)
        {
            if (motion is not { } delta || previousFrame == null) return;
            if (stickBusy) MeasurePerspective(delta);
            // A stationary overlay may win one frame. Keep the last moving
            // reference so the next camera sample can recover the full shift.
            bool retimed = current.UpdateHold(delta, TapWidth, VideoMs(at));
            if (TapPan.AdvanceReference(delta))
                reference = new PanReference(previousFrame, current.Remaining);
            if (stickBusy && retimed)
            {
                output.RecheckTiming();
                Android.Util.Log.Info("PSPen", $"Pan timing updated to {current.HoldMs} ms · {delta.Matches} patches");
            }
            return;
        }
        long elapsed = at - releasedAt;
        if (elapsed > 3200) { LostMap(); return; }
        if (!manualMap && !cursor) return;
        if (!measured.Settled(motion, elapsed) || motion is not { } m) return;
        current.Observe(m, TapWidth);
        MeasurePerspective(m);
        var target = (current.Travel + current.Remaining) * (game.Width() / 2f);
        var travel = current.Travel * (game.Width() / 2f);
        var reading = new PanReading(cameraView, profile.Dial.Percent, profile.MapSpeed, heldMs, m.Matches,
            target.X, target.Y, travel.X, travel.Y, gradientSamples == 0 ? null : gradientTotal / gradientSamples);
        scores.Record(reading);
        if (m.Matches >= 7) current.LearnLanding(heldMs, m.Matches);
        Android.Util.Log.Info("PSPen", $"Camera sample view={cameraView} zoom={reading.Zoom} stick={reading.Stick} " +
            $"elapsed={heldMs}ms speed={reading.Speed:F1}px/s gradient={reading.Gradient?.ToString("F3") ?? "unknown"} " +
            $"error={reading.Error:F1}px rateFactors={response.For(profile, target)}");
        if (profile.Rates.AimFor(profile) != null) Storage.SaveAccuracy(this, scores);
        FinishTrial(PanOutcome.Settled, current.Remaining.Length() * game.Width() / 2, current.WithinReticle);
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
