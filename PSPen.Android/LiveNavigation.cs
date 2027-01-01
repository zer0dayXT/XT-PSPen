using Android.Content;
using System.Numerics;
using PSPen.Core;

namespace PSPen.Droid;

internal sealed class LiveJourney(Vector2 tap, long time, float pitch, bool fallback, int speed,
    LiveLearning learning, int zoom, TravelMemory memory, bool nativeSticks)
{
    internal readonly Vector2 Tap = tap;
    internal readonly long TapTime = time;
    internal readonly float Pitch = pitch;
    internal readonly bool DefaultPitch = fallback;
    internal readonly SpatialServo Servo = new(pitch, speed, learning, zoom, modelFirst: true, nativeSticks: nativeSticks);
    internal ShadowNavigation? Shadow = new(pitch, speed, learning, zoom, memory);
    internal SpatialTracker? Tracker; // only the capture thread touches the keyframes
    internal long Last = SystemClock.UptimeMillis(), LastLog;
    internal Vector2 Stick;
}

public partial class PenService
{
    LiveCapture? live;
    LiveLearning liveLearning = new();
    TravelMemory shadowMemory = new();
    LiveLearning galaxyLearning = new();
    TravelMemory galaxyShadow = new();
    LiveLearning ActiveLearning => profile.GalaxyActive ? galaxyLearning : liveLearning;
    int savedShadow;
    int savedSamples;

    void SaveLearning()
    {
        if (savedShadow != shadowMemory.Samples)
        {
            Storage.SaveShadow(this, shadowMemory);
            savedShadow = shadowMemory.Samples;
        }
        if (savedSamples == liveLearning.Samples) return;
        Storage.SaveLearning(this, liveLearning);
        savedSamples = liveLearning.Samples;
    }

    internal void ResetLearning()
    {
        Pause();
        liveLearning = new();
        savedSamples = 0;
        Storage.SaveLearning(this, liveLearning);
        shadowMemory = new();
        savedShadow = 0;
        Storage.SaveShadow(this, shadowMemory);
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
        if (live != null || !RemoteFocused()) return;
        profile = Storage.LoadProfiles(this).Active;
        if (!Authorized || !HasLiveLayout())
        {
            Toast.MakeText(this, "Live needs Shizuku, the PSPen layout and the standard left stick axes.", ToastLength.Long)!.Show();
            return;
        }
        StartActivity(new Intent(this, typeof(CaptureConsent)).AddFlags(ActivityFlags.NewTask));
    }

    internal bool StartLive(LiveCapture source)
    {
        if (Current != this || live != null || !streamReady || hidden || calibrator != null || !RemoteFocused() || !Authorized) return false;
        profile = Storage.LoadProfiles(this).Active;
        if (!HasLiveLayout()) return false;
        if (mapping) Pause();
        toolsOpen = false;
        liveLearning = Storage.LoadLearning(this);
        shadowMemory = Storage.LoadShadow(this);
        // Galaxy tracking must never train the persistent system-view model.
        galaxyLearning = new();
        galaxyShadow = new();
        savedShadow = shadowMemory.Samples;
        savedSamples = liveLearning.Samples;
        Android.Util.Log.Info("PSPen", $"Live hybrid loaded {savedSamples} observations active=G7 shadow=G8+G9 learned={savedShadow}");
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
        if (live?.Journey is not { } target) return;
        live.Journey = null;
        if (target.Stick != default) controller?.Release();
        if (target.Shadow is { } shadow) Android.Util.Log.Info("PSPen", shadow.Summary());
        SaveLearning();
        (pointer as HoverPointer)?.ShowTracking(null);
    }

    void StartJourney(Vector2 tap, long at)
    {
        if (live == null || BlockedCapture || blockedOutput || !HasLiveLayout())
        {
            CancelMapMove();
            Toast.MakeText(this, "Live tracking unavailable. Pause and share PXPlay again.", ToastLength.Short)!.Show();
            return;
        }
        var (pitch, source) = systemView is { Supported: true } view ? (view.Pitch, "orbit fit") :
            proPitchAt > 0 && at - proPitchAt < 5000 ? (recentProPitch, "recent") : (SystemProjection.ProDefault.Pitch, "default");
        long down = Interlocked.Exchange(ref live.PenDown, 0);
        var target = new LiveJourney(tap, down > 0 && at - down is >= 0 and < 550 ? down : at,
            pitch, source == "default", profile.LiveSpeedPercent, ActiveLearning, profile.CurrentDial.Percent,
            profile.GalaxyActive ? galaxyShadow : shadowMemory, NativeSticksActive);
        tracking = true;
        pan = new TapPan(tap / 1480, true);
        live.Journey = target;
        Android.Util.Log.Info("PSPen", $"Live tap {tap}, pitch {pitch:F2} ({source}) zoomEstimate={profile.CurrentDial.Percent} nativeSticks={NativeSticksActive}");
        void Watchdog()
        {
            if (live?.Journey != target) return;
            if (SystemClock.UptimeMillis() - target.Last > SpatialServo.GapLimit) FailLive(target, "Video stalled");
            else ui.PostDelayed(Watchdog, 32);
        }
        ui.PostDelayed(Watchdog, 32);
    }

    internal void FailLive(LiveJourney target, string reason)
    {
        if (live?.Journey != target) return;
        Android.Util.Log.Info("PSPen", $"Live stopped · {reason}");
        CancelMapMove();
        Toast.MakeText(this, $"{reason}. Stopped.", ToastLength.Short)!.Show();
    }

    internal void UpdateLive(LiveJourney target, SpatialSample sample, long at, int fps, bool carry, float scale)
    {
        if (live?.Journey != target) return;
        if (!mapping || !tapActive || blockedOutput || Frame != map.WindowFrame) { CancelMapMove(); return; }
        var now = SystemClock.UptimeMillis();
        target.Last = at;
        var drive = target.Servo.Update(sample, at, (int)(now - at));
        bool changed = target.Stick != drive.Stick;
        if (changed || at - target.LastLog >= 250 || drive.Phase is DrivePhase.Lost or DrivePhase.Aligned)
        {
            target.LastLog = at;
            var servo = target.Servo;
            string model = servo.UsingPlaneSpeed
                ? $"hybrid weight5={servo.PlaneWeight:F2} g4Stop={servo.Geometry4Stop} g5Stop={servo.Geometry5Stop}" : "ema";
            string comparison = servo.ForecastPairs == 0 ? "" :
                $" pairs={servo.ForecastPairs} g4Mean={servo.Geometry4Error / servo.ForecastPairs:F2} g5Mean={servo.Geometry5Error / servo.ForecastPairs:F2} g6Mean={servo.Geometry6Error / servo.ForecastPairs:F2}";
            comparison += $" learned={ActiveLearning.Samples} limit={servo.SpeedLimit:F3} poseUncertain={sample.PoseUncertain} ringScale={sample.RelativeScale:F2}";
            if (servo.Plan is { } plan)
                comparison += $" nav={(plan.VideoFallback ? "video" : "model")} planMs={plan.InitialMs} leftMs={plan.RemainingMs} gain={plan.Gain:F2} updates={plan.Updates} innovationPx={plan.Innovation:F1}";
            Android.Util.Log.Info("PSPen", $"Live {drive.Phase} {sample.Target} stop {drive.Stop} v={drive.Velocity} stick={drive.Stick} matches={sample.Features.Length} confidence={sample.Confidence:F2} key={sample.Keys} age={now - at} fps={fps} reference={(sample.Orbit ? "arc" : "points")} k={sample.Gradient:F6} pitch={servo.ProjectedPitch:F2} plane={sample.PlaneTravel:F1} waiting={sample.WaitingForMap} arcCheck={sample.ArcConfirmed} fine={sample.FineMatches} speedModel={model} planeUpdates={servo.PlaneUpdates} relocks={servo.Relocalizations}{comparison}");
        }
        if (drive.Phase == DrivePhase.Lost) { FailLive(target, drive.Reason); return; }
        if (changed)
        {
            if (drive.Stick == default) controller!.Release();
            else
            {
                if (!RemoteFocused() || !Authorized) { Close(); return; }
                controller!.Drag(Control.LeftStick, drive.Stick, settle: true);
            }
            target.Stick = drive.Stick;
        }
        // Run only after the actual command, with the original frame age.
        // Replay failure must never interrupt a gesture or authorize a click.
        try
        {
            target.Shadow?.Observe(sample, at, (int)(now - at), drive, target.Servo.ProjectedPitch, carry, scale);
        }
        catch (Exception ex)
        {
            target.Shadow = null;
            Android.Util.Log.Warn("PSPen", $"Shadow disabled for this tap: {ex.Message}");
        }
        var overlay = pointer as HoverPointer;
        if (profile.ShowTracking) overlay?.ShowTracking(sample, drive, fps);
        if (drive.Phase == DrivePhase.Aligned)
        {
            live.Journey = null;
            if (target.Shadow is { } shadow) Android.Util.Log.Info("PSPen", shadow.Summary());
            SaveLearning();
            Land(sample.Target.Length());
            ui.PostDelayed(() => { if (live?.Journey == null) overlay?.ShowTracking(null); }, 800);
        }
    }
}
