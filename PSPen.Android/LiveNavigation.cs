using Android.Content;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

internal sealed class LiveJourney(Vector2 tap, long time, float pitch, bool fallback, int speed,
    TravelMemory memory, int zoom)
{
    internal readonly Vector2 Tap = tap;
    internal readonly long TapTime = time;
    internal readonly float Pitch = pitch;
    internal readonly bool DefaultPitch = fallback;
    internal TimedPan Plan = new(tap, pitch, zoom, speed, memory);
    internal bool NoOrigin; // only the capture thread touches this flag
    internal SpatialTracker? Tracker; // only the capture thread touches the keyframes
    internal volatile PanHint? Hint;
    internal long LastLog;
    internal readonly long Began = SystemClock.UptimeMillis();
}

public partial class PenService
{
    LiveCapture? live;
    LiveJourney? timedJourney;
    bool timedOnly;
    TravelMemory travel = new();
    int savedSamples;

    void SaveLearning()
    {
        if (savedSamples == travel.Samples) return;
        Storage.SaveTravel(this, travel);
        savedSamples = travel.Samples;
    }

    internal void ResetLearning()
    {
        Pause();
        travel = new();
        savedSamples = 0;
        Storage.SaveLearning(this, new());
        Storage.SaveTravel(this, travel);
    }
    internal void LiveFleet(LiveCapture source, bool visible)
    {
        if (mapping && live == source) FleetChanged(visible);
    }
    bool HasLiveLayout() => map.Width == 2960 && map.Height == 1848 && map.Ready(Control.LeftStick)
        && Math.Abs(map.Radii[Control.LeftStick] * map.Height - 188) < 1 && !profile.InvertX && !profile.InvertY
        && profile.Bindings[Gesture.Hover] == Control.LeftStick && profile.UseAssignments &&
        profile.ProCamera && TapExperiment;

    void RequestLive()
    {
        if (mapping || !RemoteFocused()) return;
        profile = Storage.LoadProfiles(this).Active;
        if (!Authorized || !HasLiveLayout())
        {
            Toast.MakeText(this, "Live needs Shizuku, the PSPen layout and the standard left stick axes.", ToastLength.Long)!.Show();
            return;
        }
        StartActivity(new Intent(this, typeof(CaptureConsent)).AddFlags(ActivityFlags.NewTask));
    }

    void StartTimed()
    {
        if (mapping || !RemoteFocused()) return;
        profile = Storage.LoadProfiles(this).Active;
        if (!Authorized || !HasLiveLayout())
        {
            Toast.MakeText(this, "Timed mode needs Shizuku and the PS5 Pro stick layout.", ToastLength.Short)!.Show();
            return;
        }
        travel = Storage.LoadTravel(this);
        savedSamples = travel.Samples;
        timedOnly = true;
        Toggle();
        if (!mapping) timedOnly = false;
    }

    internal bool StartLive(LiveCapture source)
    {
        if (Current != this || mapping || bar == null || !RemoteFocused() || !Authorized) return false;
        profile = Storage.LoadProfiles(this).Active;
        if (!HasLiveLayout()) return false;
        travel = Storage.LoadTravel(this);
        savedSamples = travel.Samples;
        Android.Util.Log.Info("PSPen", $"Live timed model loaded {savedSamples} observations");
        live = source;
        Toggle();
        if (!mapping) live = null;
        return mapping;
    }

    internal void LiveEnded(LiveCapture source)
    {
        if (source != live) return;
        live = null;
        if (!mapping) return;
        Pause();
        Schedule();
        if (RemoteFocused()) ShowBar();
        else Close();
    }

    void ReleaseLive()
    {
        if (timedJourney is not { } target) return;
        timedJourney = null;
        if (live != null) live.Journey = null;
        if (!target.Plan.Released)
        {
            // The output queue owns both neutral and UP. Wake it immediately,
            // including when the replacement tap arrives in the neutral dwell.
            target.Plan.Cancel();
            output.RecheckTiming();
        }
        SaveLearning();
        (pointer as HoverPointer)?.ShowTracking(null);
    }

    void StartJourney(Vector2 tap, long at)
    {
        if (live == null && !timedOnly || blockedOutput || !HasLiveLayout())
        {
            CancelMapMove();
            return;
        }
        long now = SystemClock.UptimeMillis();
        var (pitch, source) = live?.NavigationPose is { } pose && now - pose.At is >= 0 and < 1500
            ? (pose.Ratio, "history") : systemView is { Supported: true } view ? (view.Pitch, "orbit fit") :
            proPitchAt > 0 && now - proPitchAt < 5000 ? (recentProPitch, "recent") : (SystemProjection.ProDefault.Pitch, "default");
        long down = live == null ? 0 : Interlocked.Exchange(ref live.PenDown, 0);
        var target = new LiveJourney(tap, down > 0 && at - down is >= 0 and < 550 ? down : at,
            pitch, source == "default", profile.LiveSpeedPercent, travel, profile.Dial.Percent);
        tracking = true;
        pan = new TapPan(tap / 1480, true);
        timedJourney = target;
        if (live != null) live.Journey = target;
        Android.Util.Log.Info("PSPen", $"Live tap {tap}, pitch {pitch:F2} ({source}) zoomEstimate={profile.Dial.Percent}");
        RunPass(target);
    }

    void RunPass(LiveJourney target)
    {
        if (timedJourney != target) return;
        if (!mapping || !tapActive || blockedOutput || Frame != map.WindowFrame ||
            !RemoteFocused() || !Authorized) { CancelMapMove(); return; }
        var plan = target.Plan;
        target.Hint = null;
        Android.Util.Log.Info("PSPen", $"Live plan nav=timed pass={plan.Pass} target={plan.Origin} stick={plan.Stick} planMs={plan.InitialMs} gain={plan.Gain:F2} pitch={plan.Pitch:F2} zoom={plan.Zoom}");
        void Released(int ms)
        {
            if (timedJourney != target || target.Plan != plan) return;
            plan.Release(SystemClock.UptimeMillis(), ms);
            target.Hint = null;
            Android.Util.Log.Info("PSPen", $"Live neutral pass={plan.Pass} heldMs={ms} requestedMs={plan.HoldMs} revisions={plan.Revisions} observations={plan.Measurements}");
            if (timedOnly) { Unverified(); return; }
            ui.PostDelayed(() =>
            {
                if (timedJourney == target && target.Plan == plan) Unverified();
            }, 850);
        }
        if (plan.InitialMs == 0)
        {
            plan.Start(SystemClock.UptimeMillis());
            Released(0);
            return;
        }
        controller!.Pulse(Control.LeftStick, plan.Stick, plan.InitialMs, Released, () => plan.HoldMs, plan.Start);
    }

    void Unverified()
    {
        Android.Util.Log.Info("PSPen", $"Live timed finish · unverified · dropped={taps.Pending}");
        if (taps.Pending != Control.Off)
            Toast.MakeText(this, "Position unverified. Queued command cleared.", ToastLength.Short)!.Show();
        CancelMapMove();
    }

    internal void UpdateLive(LiveJourney target, SpatialSample sample, long at, int fps)
    {
        if (live?.Journey != target) return;
        if (!mapping || !tapActive || blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        long now = SystemClock.UptimeMillis();
        int age = (int)(now - at);
        var plan = target.Plan;
        int previous = plan.HoldMs;
        plan.Observe(sample, at, age);
        if (previous != plan.HoldMs) output.RecheckTiming();
        if (plan.SearchHint(sample, at) is { } hint) target.Hint = hint;
        var phase = plan.Result == PanResult.Aligned ? DrivePhase.Aligned :
            plan.Released ? DrivePhase.Settle : DrivePhase.Steer;
        bool measured = sample.Reliable && !sample.WaitingForMap && !sample.BackgroundOnly &&
            sample.Confidence >= .75f && sample.Features.Length >= 10 && !sample.PoseUncertain;
        var predicted = plan.Predict(at);
        var projected = sample with { Target = predicted, Features = [], Confidence = 0 };
        var drive = new Guidance(phase, plan.Released ? default : plan.Stick, plan.Stop,
            plan.Released ? default : (plan.Predict(at + 16) - predicted) * 62.5f, measured ? "" : "Model");
        if (at - target.LastLog >= 250 || plan.Result != PanResult.Waiting)
        {
            target.LastLog = at;
            Android.Util.Log.Info("PSPen", $"Live {phase} {sample.Target} stop {drive.Stop} v={drive.Velocity} stick={drive.Stick} nav=timed pass={plan.Pass} predicted={predicted} visual={measured} matches={sample.Features.Length} confidence={sample.Confidence:F2} age={age} fps={fps} reference={(sample.Orbit ? "arc" : "points")} k={sample.Gradient:F6} pitch={plan.Pitch:F2} fine={sample.FineMatches} zoomCarry={sample.ZoomCarry} ringScale={sample.RelativeScale:F2} holdMs={plan.HoldMs} revisions={plan.Revisions} observations={plan.Measurements} learned={travel.Samples}");
        }
        var overlay = pointer as HoverPointer;
        overlay?.ShowTracking(measured ? sample : projected, drive, fps);
        switch (plan.Result)
        {
            case PanResult.Aligned:
                timedJourney = null;
                live.Journey = null;
                SaveLearning();
                Land(plan.Error);
                ui.PostDelayed(() => { if (live?.Journey == null) overlay?.ShowTracking(null); }, 800);
                break;
            case PanResult.Correct when now - target.Began < TimedPan.MaxHold:
                target.Plan = new(sample.Target, plan.Pitch, plan.Zoom, profile.LiveSpeedPercent, travel, plan.Pass + 1);
                RunPass(target);
                break;
            case PanResult.Correct:
            case PanResult.Unverified:
                Unverified();
                break;
        }
    }
}
