using Android.Graphics;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    const int ScanWidth = 320;
    readonly Handler scans = new(Looper.MainLooper!);
    bool scanQueued;
    int epoch, scanFailures;
    byte[]? previousFrame;
    long frameAt;
    float recentProPitch;
    long proPitchAt;
    string scanStatus = "";
    Observation? observation;
    ViewDetector viewDetector = new();

    internal void ObserveView(MapView view, LiveCapture? source = null)
    {
        if (!mapping || source != live || !profile.UseAssignments || profile.Galaxy.Mode != MapView.Auto) return;
        var stable = viewDetector.Observe(view);
        if (stable == MapView.Auto || direction != 0 || analogTurn || heldTrigger != 0 || waitingForUp) return;
        bool galaxy = stable == MapView.Galaxy;
        if (galaxy == profile.GalaxyActive) return;
        CancelMapMove();
        reader?.Cancel();
        profile.Galaxy.LastGalaxy = galaxy;
        profile.CurrentDial.Anchor();
        previousFrame = null;
        observation = null;
        systemView = null;
        proPitchAt = 0;
        if (live != null)
        {
            live.Galaxy = galaxy;
            Interlocked.Exchange(ref live.LatestProbe, null);
            Interlocked.Exchange(ref live.TiltChanged, 1);
        }
        SaveZoom();
        Android.Util.Log.Info("PSPen", $"HUD view={stable} size={profile.Galaxy.Size} zoom={profile.CurrentDial.Percent}");
    }

    void CheckFrames()
    {
        if (mapping || !RemoteFocused()) return;
        using var window = Windows?.FirstOrDefault(w => w.IsFocused && w.DisplayId == 0);
        using var root = window?.GetRoot(0);
        if (window == null || root?.PackageName != Remote) return;
        try { TakeScreenshotOfWindow(window.Id, MainExecutor!, new ProbeCallback(this, window.Id, null)); }
        catch (Exception) { ReportProbe("Capture unavailable"); }
    }

    void ReportProbe(string message)
    {
        Android.Util.Log.Info("PSPen", $"Frame check · {message}");
        if (!mapping && Current == this && RemoteFocused())
            Toast.MakeText(this, message, ToastLength.Long)!.Show();
    }

    static byte[] ReadFrame(Android.Hardware.HardwareBuffer buffer, ColorSpace space, int width, out bool cursor,
        out SystemProjection? projection, out byte[]? detail, out bool fleet, out MapView hud, bool estimate, bool pro)
    {
        using var original = Bitmap.WrapHardwareBuffer(buffer, space)!;
        cursor = false;
        fleet = false;
        hud = MapView.Auto;
        if (width == TapWidth)
        {
            int side = Math.Clamp((int)Math.Round(original.Width * MapCursor.Crop / 2960d),
                1, Math.Min(original.Width, original.Height));
            using var crop = Bitmap.CreateBitmap(original, (original.Width - side) / 2,
                (original.Height - side) / 2, side, side);
            cursor = MapCursor.Reticle(Gray(crop, MapCursor.Crop, MapCursor.Crop));
        }
        int height = original.Height * width / original.Width;
        // A second filtering pass preserves thin orbit lines, stars and
        // text edges that would otherwise flicker with subpixel movement.
        bool tablet = original.Width == 2960 && original.Height == 1848;
        int sampleHeight = tablet ? 600 : 2 * height;
        // A single bilinear downscale from 2960 to 960 can skip the thin
        // Sol orbits entirely. Filter once before sampling the detector frame.
        using var filtered = estimate && pro && sampleHeight == 600 && original.Width == 2960
            ? Bitmap.CreateScaledBitmap(original, 1440, 900, true) : null;
        using var half = Bitmap.CreateScaledBitmap(filtered ?? original, tablet ? 960 : 2 * width, sampleHeight, true);
        projection = null;
        detail = null;
        if (half.Width == 960 && half.Height == 600)
        {
            using var rgb = half.Copy(Bitmap.Config.Argb8888!, false)!;
            var pixels = new int[960 * 600];
            rgb.GetPixels(pixels, 0, 960, 0, 0, 960, 600);
            fleet = FleetPanel.Visible(pixels);
            hud = ViewDetector.Read(pixels);
            if (estimate)
            {
                detail = SystemProjection.Gray(pixels);
                projection = SystemProjection.Detect(pixels, detail, pro);
            }
        }
        return Gray(half, width, height);
    }

    static byte[] Gray(Bitmap source, int width, int height)
    {
        using var small = Bitmap.CreateScaledBitmap(source, width, height, true);
        using var image = small.Copy(Bitmap.Config.Argb8888!, false)!;
        var pixels = new int[width * height];
        image.GetPixels(pixels, 0, width, 0, 0, width, height);
        var gray = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int rgb = pixels[i];
            gray[i] = (byte)((((rgb >> 16) & 255) + 2 * ((rgb >> 8) & 255) + (rgb & 255)) / 4);
        }
        return gray;
    }

    sealed class ProbeCallback(PenService owner, int id, byte[]? before) : Java.Lang.Object, ITakeScreenshotCallback
    {
        public void OnFailure(int code) => owner.ReportProbe(code == 6
            ? "Protected (6). Start PSPen and tap Map off for approximate movement."
            : $"Android capture error {code}");

        public async void OnSuccess(ScreenshotResult result)
        {
            using var buffer = result.HardwareBuffer;
            using var space = result.ColorSpace;
            try
            {
                bool pro = Storage.LoadProfiles(owner).Active.ProCamera;
                var (frame, motion, cursor) = await Task.Run(() =>
                {
                    var gray = ReadFrame(buffer, space, TapWidth, out bool visible, out var pose, out _, out _, out var hud, true, pro);
                    Android.Util.Log.Info("PSPen", $"HUD check view={hud}");
                    if (pose is { } p)
                        Android.Util.Log.Info("PSPen", $"System check · {p.Camera} · pitch ratio {p.Pitch:F2} · radius {p.Radius:F1} · reference {p.Star} · score {p.Confidence:F2}");
                    else if (pro) Android.Util.Log.Info("PSPen", "System check · PS5 Pro · no orbit detected · default pitch 0.76");
                    return (gray, before == null ? null : MapMotion.Compare(before, gray, TapWidth, gray.Length / TapWidth, mapPan: true), visible);
                });
                if (owner.mapping || Current != owner || !owner.RemoteFocused()) return;
                if (before == null)
                {
                    owner.ui.PostDelayed(() =>
                    {
                        if (owner.mapping || Current != owner || !owner.RemoteFocused()) return;
                        using var active = owner.Windows?.FirstOrDefault(w => w.IsFocused && w.DisplayId == 0);
                        if (active?.Id != id) return;
                        try { owner.TakeScreenshotOfWindow(id, owner.MainExecutor!, new ProbeCallback(owner, id, frame)); }
                        catch (Exception) { owner.ReportProbe("Capture unavailable"); }
                    }, 420);
                    return;
                }
                owner.ReportProbe($"PXPlay · {motion?.Matches ?? 0} matching patches · {(cursor ? "cursor visible" : "no cursor")} · contrast {frame.Max() - frame.Min()}");
            }
            catch (Exception ex) { owner.ReportProbe($"Frame check failed · {ex.GetType().Name}"); }
        }
    }

    sealed class Observation(long start, Vector2 target, double initialZoom)
    {
        public readonly long Start = start;
        public readonly Vector2 Target = target;
        public readonly double InitialZoom = initialZoom;
        public bool Zooming => Target == Vector2.Zero;
        public Vector2 Shift;
        public double Scale = 1;
        public long End, FirstMotion;
        public int HoldMs;
        public float Speed, Peak, Accel, Decel;
    }

    void StartScans()
    {
        StopScans();
        viewDetector = new();
        if (live != null) live.Galaxy = profile.GalaxyActive;
        if (!TapExperiment && (!profile.UseAssignments || (profile.UsingMap || !profile.AnalyzeMap) &&
            (profile.Galaxy.Mode != MapView.Auto || !profile.Dial.Enabled))) return;
        scanStatus = "Scanning";
        scanFailures = 0;
        ScheduleScan(0);
    }

    void StopScans()
    {
        epoch++;
        scans.RemoveCallbacksAndMessages(null);
        scanQueued = false;
        previousFrame = null;
        systemView = null;
        detailFrame = null;
        frameAt = 0;
        proPitchAt = 0;
        observation = null;
        scanStatus = "";
        StopMapTaps();
    }

    void ScheduleScan(int delay = 360)
    {
        int token = epoch;
        scanQueued = true;
        scans.PostDelayed(() =>
        {
            if (token != epoch || !mapping) return;
            scanQueued = false;
            using var window = Windows?.FirstOrDefault(w => w.IsFocused && w.DisplayId == 0);
            using var root = window?.GetRoot(0);
            if (window == null || root?.PackageName != Remote || !RemoteFocused()) { Close(); return; }
            try
            {
                TakeScreenshotOfWindow(window.Id, MainExecutor!, new FrameCallback(this, token));
            }
            catch (Exception) { ScanFailed(token, 2); }
        }, delay);
    }

    void ScanFailed(int token, int code)
    {
        if (epoch != token || !mapping) return;
        previousFrame = null;
        detailFrame = null;
        systemView = null;
        observation = null;
        if (TapExperiment) CancelMapMove();
        if (code is not (2 or 6) && ++scanFailures < 3) { ScheduleScan(600); return; }
        StopScans();
        scanStatus = code == 6 ? "Protected" : "No frames";
        Android.Util.Log.Info("PSPen", $"Camera analysis unavailable, Android code {code}");
        if (live != null)
        {
            live.End("PXPlay reticle check unavailable. Live mapping stopped.");
            return;
        }
        if (TapExperiment) UpdateTapMode();
        RefreshZoom();
    }

    sealed class FrameCallback(PenService owner, int token) : Java.Lang.Object, ITakeScreenshotCallback
    {
        public void OnFailure(int code) => owner.ScanFailed(token, code);

        public async void OnSuccess(ScreenshotResult result)
        {
            using var buffer = result.HardwareBuffer;
            using var space = result.ColorSpace;
            long at = result.Timestamp;
            if (owner.epoch != token || !owner.mapping) return;
            byte[]? before = owner.previousFrame;
            bool experiment = owner.TapExperiment;
            bool hudOnly = !experiment && (owner.profile.UsingMap || !owner.profile.AnalyzeMap);
            int width = experiment || hudOnly ? TapWidth : ScanWidth;
            var measured = experiment && at > owner.deflectedAt + 100 ? owner.reference : null;
            var move = owner.cameraMove;
            bool settling = move != null && !owner.stickBusy && at - owner.releasedAt >= 500;
            var expected = measured != null && owner.pan is { } current
                ? current.ExpectedShift(owner.VideoMs(at)) : Vector2.Zero;
            try
            {
                bool estimate = experiment && (owner.live != null || owner.profile.MapSpeed == 40);
                var (frame, motion, cursor, view, detail, landing, fleet, hud) = await Task.Run(() =>
                {
                    var gray = ReadFrame(buffer, space, width, out bool visible, out var pose, out var fine, out bool ship, out var detected, estimate, owner.profile.ProCamera);
                    int height = gray.Length / width;
                    var motion = move != null ? null : experiment ? measured?.Measure(gray, width, expected)
                        : before == null ? null : MapMotion.Compare(before, gray, width, height);
                    var result = settling && fine != null ? move?.Measure(fine, pose) : null;
                    return (gray, motion, visible, pose, fine, result, ship, detected);
                });
                owner.ui.Post(() =>
                {
                    if (owner.epoch != token || !owner.mapping) return;
                    owner.ObserveView(hud);
                    if (hudOnly) { owner.ScheduleScan(480); return; }
                    owner.previousFrame = frame;
                    owner.systemView = owner.profile.GalaxyActive ? null : view;
                    if (!owner.profile.GalaxyActive && view is { Camera: CameraProfile.Sol, Supported: true, Radius: > 0 } observed)
                    {
                        owner.recentProPitch = observed.Pitch;
                        owner.proPitchAt = at;
                        if (owner.live is { OnMap: true } capture)
                            Interlocked.Exchange(ref capture.LatestProbe, new LiveCapture.Probe(observed.Pitch, at));
                    }
                    owner.detailFrame = detail;
                    if (experiment && owner.live == null && owner.fleetVisible != fleet) owner.FleetChanged(fleet);
                    if (experiment) owner.TapFrame(at, measured, motion, cursor, move, landing);
                    else owner.ScanFrame(at, motion);
                });
            }
            catch (Exception) { owner.ui.Post(() => owner.ScanFailed(token, 1)); }
        }
    }

    void Watch(Vector2 target)
    {
        long now = SystemClock.UptimeMillis();
        observation = TapExperiment || previousFrame == null || now - frameAt > 800 ? null :
            new Observation(now, target, profile.CurrentDial.Estimated);
    }

    void FinishWatch(int heldMs)
    {
        if (observation is not { } o) return;
        o.End = SystemClock.UptimeMillis();
        o.HoldMs = heldMs;
    }

    void ScanFrame(long at, MapMotion? motion)
    {
        scanFailures = 0;
        long dt = at - frameAt;
        frameAt = at;
        ScheduleScan();
        if (motion is not { } m || dt is <= 0 or > 900)
        {
            observation = null;
            scanStatus = "No track";
            RefreshZoom();
            return;
        }
        float speed = m.Shift.Length() * game.Width() / ScanWidth * 1000 / dt;
        scanStatus = speed > 1 ? $"{speed:F0} px/s" : "Tracking";
        if (observation is not { } o || at <= o.Start) { RefreshZoom(); return; }
        float acceleration = (speed - o.Speed) * 1000 / dt;
        o.Peak = Math.Max(o.Peak, speed);
        o.Accel = Math.Max(o.Accel, acceleration);
        o.Decel = Math.Max(o.Decel, -acceleration);
        o.Speed = speed;
        o.Shift = o.Shift * m.Scale + m.Shift;
        o.Scale *= m.Scale;
        bool moving = o.Zooming ? Math.Abs(m.Scale - 1) > .005 : m.Shift.Length() > .7f;
        if (moving && o.FirstMotion == 0) o.FirstMotion = at;
        scanStatus = o.Zooming ? $"×{o.Scale:F2}" : $"{speed:F0} px/s";
        RefreshZoom();
        if (o.End == 0 || at < o.End + 300) return;
        if (at > o.End + 1800) { observation = null; return; }
        if (moving || o.FirstMotion == 0) return;
        observation = null;
        var stats = profile.CurrentCamera;
        if (o.Zooming)
        {
            if (o.Shift.Length() > 10 || !stats.LearnScale(profile, o.InitialZoom, o.Scale)) return;
        }
        else
        {
            if (Math.Abs(o.Scale - 1) > .025) return;
            var pan = -o.Shift * (2f / ScanWidth);
            if (!CameraStats.LearnPan(profile, o.Target, pan, o.HoldMs)) return;
            reader?.Measured();
            stats.Displacement = pan.Length() * game.Width() / 2;
            stats.PeakSpeed = o.Peak;
            stats.Acceleration = o.Accel;
            stats.Deceleration = o.Decel;
        }
        stats.ObserveLatency(o.FirstMotion - o.Start);
        SaveZoom();
        Android.Util.Log.Info("PSPen", $"Map scale {o.Scale:F3}, displacement {o.Shift.Length() * game.Width() / ScanWidth:F1} px, " +
            $"peak {o.Peak:F0} px/s, acceleration +{o.Accel:F0}/-{o.Decel:F0} px/s², first motion {stats.LatencyMs:F0} ± {stats.JitterMs:F0} ms");
    }
}
