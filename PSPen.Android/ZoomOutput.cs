using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    readonly Handler zoomTimer = new(Looper.MainLooper!);
    int direction, heldTrigger;
    long triggerStarted;
    bool waitingForUp;

    // At most one trigger contact is in flight. Subsequent samples change
    // its deadline instead of adding a queue of taps that outlives the turn.
    void Turn(Signal signal)
    {
        if (signal.End)
        {
            direction = 0;
            ReleaseTrigger();
            if (mapping)
            {
                FinishWatch(0);
                if (!waitingForUp) SaveZoom();
            }
            return;
        }
        if (!mapping || !profile.Dial.Enabled || !map.Ready(signal.Control)) return;
        int sign = Math.Sign(signal.ZoomDelta);
        if (direction == 0 || direction != sign)
        {
            if (!RemoteFocused()) { Close(); return; }
            Watch(System.Numerics.Vector2.Zero);
            if (heldTrigger != 0) ReleaseTrigger();
            direction = sign;
            // Never chase an unfinished turn in the opposite direction.
            if ((profile.Dial.Requested - profile.Dial.Percent) * sign < 0)
                profile.Dial.Requested = profile.Dial.Percent;
        }
        profile.Dial.Request(signal.ZoomDelta);
        RefreshZoom();
        DriveZoom();
    }

    void RefreshZoom()
    {
        if (zoomLabel != null) zoomLabel.Text = ZoomText();
    }

    void DriveZoom()
    {
        zoomTimer.RemoveCallbacksAndMessages(null);
        if (!mapping || direction == 0 || waitingForUp) return;
        int ms = profile.Dial.RemainingMs(direction);
        if (heldTrigger == 0)
        {
            if (ms < 14 || blockedOutput) return;
            var trigger = direction > 0 ? Control.R2 : Control.L2;
            controller!.Release();
            heldTrigger = direction;
            triggerStarted = SystemClock.UptimeMillis();
            SendToGame(new(Phase.Down, map.Position(trigger)));
        }
        long remaining = triggerStarted + ms - SystemClock.UptimeMillis();
        if (remaining <= 0) ReleaseTrigger();
        else zoomTimer.PostDelayed(ReleaseTrigger, remaining);
    }

    void ReleaseTrigger()
    {
        zoomTimer.RemoveCallbacksAndMessages(null);
        if (heldTrigger == 0) return;
        int sign = heldTrigger;
        heldTrigger = 0;
        waitingForUp = true;
        var owner = reader;
        int elapsed = 0;
        SendToGame(new(Phase.Up, map.Position(sign > 0 ? Control.R2 : Control.L2),
            Completed: () =>
            {
                if (!mapping || reader != owner) return;
                waitingForUp = false;
                profile.Dial.Delivered(profile.Zoom, sign, elapsed);
                RefreshZoom();
                if (direction == 0) SaveZoom();
                else DriveZoom();
            }, Elapsed: ms => elapsed = ms));
    }

    void StopZoom()
    {
        zoomTimer.RemoveCallbacksAndMessages(null);
        heldTrigger = direction = 0;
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
