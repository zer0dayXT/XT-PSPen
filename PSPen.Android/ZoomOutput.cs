using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    readonly Handler zoomTimer = new(Looper.MainLooper!);
    int direction, heldTrigger, pendingTurn;
    long triggerStarted, lastTurn;
    long lastPulse = -1000;
    int angularSteps, pulseCount, inTime, outTime;
    bool waitingForUp;
    ZoomPad? zoomPad;
    bool analogTurn;
    double observedTravel;

#if !PSPEN_STICK_TEST
    bool NativeSticksActive => output.Pad?.Ready == true;
#endif
    bool SmoothZoom => profile.Dial.Enabled && profile.Dial.Smooth && zoomPad?.Ready == true;

    void StartZoomPad()
    {
#if PSPEN_STICK_TEST
        benchTouch = false;
        testIndex = 0;
#endif
        if (!(profile.UseAssignments && profile.Dial.Enabled && profile.Dial.Smooth || profile.NativeSticks)) return;
        var pad = zoomPad = new ZoomPad();
        void KeepAlive()
        {
            if (pad != zoomPad || !mapping || !pad.Ready) return;
            pad.Heartbeat();
            ui.PostDelayed(KeepAlive, 100);
        }
        pad.Start(ok => ui.Post(() =>
        {
            if (pad != zoomPad || !mapping) return;
            Android.Util.Log.Info("PSPen", $"Smooth zoom ready={SmoothZoom} nativeSticks={ok && profile.NativeSticks}");
            if (!ok)
            {
                if (output.Pad == pad)
                {
                    StopWithMessage("Gamepad disconnected. Check Shizuku and restart PSPen.");
                    return;
                }
                if (analogTurn) EndAnalog();
                zoomPad = null;
                Toast.MakeText(this, "Gamepad unavailable. Using touch controls.", ToastLength.Short)!.Show();
            }
            else if (profile.NativeSticks)
            {
                output.Pad = pad;
                KeepAlive();
            }
            RefreshZoom();
        }));
    }

    void ReadAnalog()
    {
        if (zoomPad == null) return;
        double total = zoomPad.Travel;
        if (total == observedTravel) return;
        double before = profile.CurrentDial.Estimated;
        profile.CurrentDial.Travel(profile.CurrentZoom, total - observedTravel);
        observedTravel = total;
        live?.ZoomDelivered(before, profile);
    }

    void EndAnalog()
    {
        zoomPad?.Stop();
        ReadAnalog();
        analogTurn = false;
        direction = 0;
        FinishWatch(0);
        Android.Util.Log.Info("PSPen", $"Smooth turn steps={angularSteps} estimate={profile.CurrentDial.Percent}%");
        angularSteps = 0;
        profile.CurrentDial.Anchor();
        if (mapping) SaveZoom();
    }

    void Turn(Signal signal)
    {
        if (signal.End)
        {
            if (analogTurn) { EndAnalog(); return; }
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
        if (analogTurn) ReadAnalog();
        if (direction == 0 || direction != sign)
        {
            if (!RemoteFocused()) { Close(); return; }
            if (direction == 0 && !waitingForUp && SmoothZoom)
            {
                analogTurn = true;
                observedTravel = zoomPad!.Travel;
                controller?.Release();
            }
            // The camera can change even with a saturated zoom readout.
            response = new();
            Watch(System.Numerics.Vector2.Zero);
            if (heldTrigger != 0) ReleaseTrigger();
            direction = sign;
            pendingTurn = 0;
            profile.CurrentDial.Anchor();
        }
        lastTurn = SystemClock.UptimeMillis();
        angularSteps += signal.ZoomDelta;
        if (waitingForUp) { pendingTurn += signal.ZoomDelta; return; }
        profile.CurrentDial.Request(profile.ZoomSteps(signal.ZoomDelta));
        if (analogTurn)
        {
            if (live is { } capture) Interlocked.Exchange(ref capture.ZoomChanged, 1);
            zoomPad!.Turn(profile.ZoomSteps(signal.ZoomDelta), profile.ZoomScale);
        }
        else DriveZoom();
        RefreshZoom();
    }

    void FinishZoom()
    {
        Android.Util.Log.Info("PSPen", $"Zoom turn steps={angularSteps} contacts={pulseCount} R2ms={inTime} L2ms={outTime} estimate={profile.CurrentDial.Percent}%");
        angularSteps = pulseCount = inTime = outTime = 0;
        profile.CurrentDial.Anchor();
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
        if (ZoomHold.Pulsed(profile.CurrentDial, direction))
        {
            int duration = ZoomHold.Pulse(profile.CurrentDial, direction, now - lastPulse);
            if (duration == 0) return;
            lastPulse = now;
            controller!.Release();
            SendToGame(new(Phase.Down, map.Position(direction > 0 ? Control.R2 : Control.L2)));
            // Schedule UP immediately on the same worker as DOWN. At most
            // one bounded pulse can be in flight when rotation ends.
            if (!blockedOutput) SendZoomUp(direction, duration);
            return;
        }
        int ms = ZoomHold.Delay(profile.CurrentDial, direction, heldTrigger == 0 ? 0 : now - triggerStarted);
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
        SendZoomUp(sign, 0);
    }

    void SendZoomUp(int sign, int duration)
    {
        if (live is { } capture) Interlocked.Exchange(ref capture.ZoomChanged, 1);
        waitingForUp = true;
        var owner = reader;
        int elapsed = 0;
        SendToGame(new(Phase.Up, map.Position(sign > 0 ? Control.R2 : Control.L2), duration,
            Completed: () =>
            {
                if (!mapping || reader != owner) return;
                waitingForUp = false;
                pulseCount++;
                if (sign > 0) inTime += elapsed;
                else outTime += elapsed;
                double previousZoom = profile.CurrentDial.Estimated;
                profile.CurrentDial.Delivered(profile.CurrentZoom, sign, elapsed);
                live?.ZoomDelivered(previousZoom, profile);
                Android.Util.Log.Info("PSPen", $"Zoom {(sign > 0 ? "R2" : "L2")} sent {elapsed} ms, {ZoomText()}");
                if (direction == 0) { FinishZoom(); return; }
                // A reversal can arrive before Android confirms the old UP.
                // Anchor the new arc to the actual delivery, not a stale estimate.
                if (pendingTurn != 0)
                {
                    if (direction != sign) profile.CurrentDial.Anchor();
                    profile.CurrentDial.Request(profile.ZoomSteps(pendingTurn));
                    pendingTurn = 0;
                    if (SystemClock.UptimeMillis() - lastTurn < ZoomHold.IdleMs) DriveZoom();
                }
                RefreshZoom();
            }, Elapsed: ms => elapsed = ms, TimeFromDown: duration > 0));
    }

    void StopZoom()
    {
        if (analogTurn)
        {
            EndAnalog();
            Storage.SaveProfiles(this, session);
        }
        zoomPad?.Stop(dispose: true);
        output.Pad = null;
        zoomPad = null;
        zoomTimer.RemoveCallbacksAndMessages(null);
        heldTrigger = direction = pendingTurn = 0;
        lastPulse = -1000;
        angularSteps = pulseCount = inTime = outTime = 0;
        waitingForUp = false;
    }

    // Anchor the estimate only. No simulated trigger presses from setup.
    void TuneZoom()
    {
        if (!Authorized || !RemoteFocused() || !map.Ready(Control.R2) || !map.Ready(Control.L2))
        {
            Toast.MakeText(this, "Check Shizuku and calibrate L2 and R2 first.", ToastLength.Long)!.Show();
            return;
        }
        var profiles = Storage.LoadProfiles(this);
        var p = profiles.Active;
        var dial = p.CurrentDial;
        Remove(ref bar);
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        calibrator = row;
        var lp = Layout(-2, -2);
        lp.Y = D(55);
        wm.AddView(row, lp);

        void Done()
        {

            Remove(ref calibrator);
            ShowBar();
        }
        void Anchor(int value)
        {
            dial.SetEstimate(p.CurrentZoom, value);
            dial.Requested = value;
            Storage.SaveProfiles(this, profiles);
        }
        void Menu()
        {
            row.RemoveAllViews();
            if (p.GalaxyActive)
                row.AddView(Tool($"Size · {p.Galaxy.Size} ↻", () =>
                {
                    p.Galaxy.Size = (GalaxySize)(((int)p.Galaxy.Size + 1) % Enum.GetValues<GalaxySize>().Length);
                    p.Galaxy.RestoreTiming();
                    Storage.SaveProfiles(this, profiles);
                    Menu();
                }));
            row.AddView(Tool("At minimum · 1%", () => { Anchor(1); Menu(); }));
            row.AddView(Tool("At maximum · 100%", () => { Anchor(100); Menu(); }));
            row.AddView(Tool($"Done · {(p.GalaxyActive ? "Galaxy" : "System")} {dial.Percent}%", Done));
        }
        Menu();
    }
}
