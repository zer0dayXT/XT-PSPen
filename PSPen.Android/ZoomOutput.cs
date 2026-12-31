using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    readonly Handler zoomTimer = new(Looper.MainLooper!);
    int direction, heldTrigger, pendingTurn;
    long triggerStarted, lastTurn;
    bool waitingForUp;

    void Turn(Signal signal)
    {
        if (signal.End)
        {
            direction = pendingTurn = 0;
            ReleaseTrigger();
            if (mapping)
            {
                FinishWatch(0);
                if (!waitingForUp) FinishZoom();
            }
            return;
        }
        if (!mapping || !profile.Dial.Enabled || !map.Ready(signal.Control)) return;
        int sign = Math.Sign(signal.ZoomDelta);
        if (direction == 0 || direction != sign)
        {
            if (!RemoteFocused()) { Close(); return; }
            // The camera can change even with a saturated zoom readout.
            response = new();
            Watch(System.Numerics.Vector2.Zero);
            if (heldTrigger != 0) ReleaseTrigger();
            direction = sign;
            pendingTurn = 0;
            profile.Dial.Anchor();
        }
        lastTurn = SystemClock.UptimeMillis();
        if (waitingForUp) { pendingTurn += signal.ZoomDelta; return; }
        profile.Dial.Request(profile.ZoomSteps(signal.ZoomDelta));
        DriveZoom();
        RefreshZoom();
    }

    void FinishZoom()
    {
        profile.Dial.Anchor();
        SaveZoom();
    }

    void RefreshZoom()
    {
        if (zoomLabel != null) zoomLabel.Text = ZoomText();
    }

    void DriveZoom()
    {
        if (!mapping || direction == 0 || waitingForUp || blockedOutput) return;
        long now = SystemClock.UptimeMillis();
        int ms = ZoomHold.Delay(profile.Dial, direction, heldTrigger == 0 ? 0 : now - triggerStarted);
        if (ms == 0) { ReleaseTrigger(); return; }
        if (live is { } capture) Interlocked.Exchange(ref capture.ZoomChanged, 1);
        if (heldTrigger == 0)
        {
            var trigger = direction > 0 ? Control.R2 : Control.L2;
            controller!.Release();
            heldTrigger = direction;
            triggerStarted = now;
            SendToGame(new(Phase.Down, map.Position(trigger)));
        }
        zoomTimer.RemoveCallbacksAndMessages(null);
        zoomTimer.PostDelayed(ReleaseTrigger, ms);
    }

    void ReleaseTrigger()
    {
        zoomTimer.RemoveCallbacksAndMessages(null);
        if (heldTrigger == 0) return;
        int sign = heldTrigger;
        heldTrigger = 0;
        if (live is { } capture) Interlocked.Exchange(ref capture.ZoomChanged, 1);
        waitingForUp = true;
        var owner = reader;
        int elapsed = 0;
        SendToGame(new(Phase.Up, map.Position(sign > 0 ? Control.R2 : Control.L2),
            Completed: () =>
            {
                if (!mapping || reader != owner) return;
                waitingForUp = false;
                double previousZoom = profile.Dial.Estimated;
                profile.Dial.Delivered(profile.Zoom, sign, elapsed);
                live?.ZoomDelivered(previousZoom, profile);
                Android.Util.Log.Info("PSPen", $"Zoom {(sign > 0 ? "R2" : "L2")} sent {elapsed} ms, {ZoomText()}");
                if (direction == 0) { FinishZoom(); return; }
                // A reversal can arrive before Android confirms the old UP.
                // Anchor the new arc to the actual delivery, not a stale estimate.
                if (pendingTurn != 0)
                {
                    if (direction != sign) profile.Dial.Anchor();
                    profile.Dial.Request(profile.ZoomSteps(pendingTurn));
                    pendingTurn = 0;
                    if (SystemClock.UptimeMillis() - lastTurn < ZoomHold.IdleMs) DriveZoom();
                }
                RefreshZoom();
            }, Elapsed: ms => elapsed = ms));
    }

    void StopZoom()
    {
        zoomTimer.RemoveCallbacksAndMessages(null);
        heldTrigger = direction = pendingTurn = 0;
        waitingForUp = false;
    }

    readonly Handler rangeTimer = new(Looper.MainLooper!);
    bool measuringRange;

    void CancelRange()
    {
        rangeTimer.RemoveCallbacksAndMessages(null);
        if (measuringRange) output.Cancel();
        measuringRange = false;
    }

    // Explicit, one-time endpoint calibration also works on secure surfaces.
    // The trigger is held only between Start and Stop, with a hard timeout.
    void TuneZoom()
    {
        if (!Authorized || !RemoteFocused() || !map.Ready(Control.R2) || !map.Ready(Control.L2))
        {
            Toast.MakeText(this, "Check Shizuku and calibrate L2 and R2 first.", ToastLength.Long)!.Show();
            return;
        }
        var profiles = Storage.LoadProfiles(this);
        var p = profiles.Active;
        var dial = p.Dial;
        Remove(ref bar);
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        calibrator = row;
        var lp = Layout(-2, -2);
        lp.Y = D(55);
        wm.AddView(row, lp);

        void Done()
        {
            CancelRange();
            Remove(ref calibrator);
            ShowBar();
        }
        void Anchor(int value)
        {
            dial.SetEstimate(p.Zoom, value);
            dial.Requested = value;
            Storage.SaveProfiles(this, profiles);
        }
        void Menu()
        {
            row.RemoveAllViews();
            row.AddView(Tool("At minimum · 1%", () => { Anchor(1); Menu(); }));
            row.AddView(Tool("At maximum · 100%", () => { Anchor(100); Menu(); }));
            if (dial.Percent is 1 or 100)
            {
                bool inward = dial.Percent == 1;
                row.AddView(Tool(inward ? "Start R2 from min" : "Start L2 from max", () => Start(inward)));
            }
            row.AddView(Tool($"Done · {dial.Percent}%", Done));
        }
        void Start(bool inward)
        {
            if (!RemoteFocused() || !Authorized || Frame != map.WindowFrame) { Close(); return; }
            var point = map.Position(inward ? Control.R2 : Control.L2);
            row.RemoveAllViews();
            row.AddView(Tool(inward ? "Stop at maximum" : "Stop at minimum", () =>
            {
                if (!measuringRange) return;
                rangeTimer.RemoveCallbacksAndMessages(null);
                row.RemoveAllViews();
                int ms = 0;
                SendToGame(new(Phase.Up, point, Completed: () =>
                {
                    if (calibrator != row) return;
                    measuringRange = false;
                    if (ms is >= 500 and <= 15000)
                    {
                        if (inward) dial.InMs = ms;
                        else dial.OutMs = ms;
                        p.Camera.LogScalePerPoint = 0;
                        Anchor(inward ? 100 : 1);
                        Toast.MakeText(this, $"Saved {ms / 1000f:F2} s", ToastLength.Short)!.Show();
                    }
                    else Toast.MakeText(this, "Range too short. Check the starting point.", ToastLength.Short)!.Show();
                    Menu();
                }, Elapsed: elapsed => ms = elapsed));
            }));
            row.AddView(Tool("Cancel", Done));
            blockedOutput = false;
            measuringRange = true;
            SendToGame(new(Phase.Down, point));
            rangeTimer.PostDelayed(Done, 15000);
        }
        Menu();
    }
}
