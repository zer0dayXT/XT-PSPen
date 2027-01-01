using Android.App;
using Android.Content;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.Views;
using PSPen.Core;

namespace PSPen.Droid;

[Activity(Exported = false, ExcludeFromRecents = true, Theme = "@android:style/Theme.Translucent.NoTitleBar")]
public sealed class CaptureConsent : Activity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if (state != null) return;
        var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
        Toast.MakeText(this, "Share just PXPlay. Pausing PSPen stops sharing.", ToastLength.Long)!.Show();
        StartActivityForResult(manager.CreateScreenCaptureIntent(), 1);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == 1 && resultCode == Result.Ok && data != null)
        {
            var service = new Intent(this, typeof(LiveCapture));
            service.PutExtra("consent", data);
            StartForegroundService(service);
        }
        Finish();
    }
}

[Service(Exported = false, ForegroundServiceType = Android.Content.PM.ForegroundService.TypeMediaProjection)]
public sealed class LiveCapture : Service, ImageReader.IOnImageAvailableListener
{
    const int W = DetailFrame.Width, H = DetailFrame.Height;
    MediaProjection? projection;
    VirtualDisplay? display;
    ImageReader? reader;
    HandlerThread? thread;
    readonly Handler main = new(Looper.MainLooper!);
    readonly DetailFrame[] history = Enumerable.Range(0, 5).Select(_ => new DetailFrame()).ToArray();
    readonly long[] stamps = new long[5];
    byte[] pixels = [];
    int slot, frames, fps;
    int observations, late;
    long ageTotal;
    long window;
    volatile bool running, closing;
    internal volatile LiveJourney? Journey;
    internal volatile bool OnMap;
    internal volatile bool Galaxy;
    internal int TiltChanged;
    internal int ZoomChanged;
    int shadowMilliPoints;
    volatile float shadowSlope;
    internal void ZoomDelivered(double previous, Profile profile)
    {
        if (profile.GalaxyActive) return;
        shadowSlope = (float)profile.Camera.LogScalePerPoint;
        Interlocked.Add(ref shadowMilliPoints, (int)Math.Round((profile.CurrentDial.Estimated - previous) * 1000));
    }
    readonly OrbitLibrary shadowSystems = new();
    LivePitch? shadowPitch;
    long zoomChangedAt = -10000;
    long lastMap;
    internal static readonly OrbitLibrary Systems = new();
    LivePitch? pitch;
    internal sealed record Probe(float Ratio, long At);
    internal Probe? LatestProbe;
    internal long PenDown;
    readonly DetailFrame pressed = new();
    long pinned;
    bool fleet;
    int fleetFrames;

    void CheckFleet(ReadOnlySpan<byte> rgba, int stride)
    {
        bool seen = FleetPanel.Visible(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(rgba),
            stride / 4, W / SpatialTracker.Width, rgba: true);
        if (seen == fleet) { fleetFrames = 0; return; }
        if (++fleetFrames < (seen ? 2 : 5)) return;
        fleetFrames = 0;
        fleet = seen;
        main.Post(() => PenService.Current?.LiveFleet(this, seen));
    }

    sealed class CaptureState(LiveCapture owner) : MediaProjection.Callback
    {
        public override void OnStop() => owner.End("Sharing ended");
        public override void OnCapturedContentResize(int width, int height)
        {
            if (Math.Abs(width - 2960) > 4 || Math.Abs(height - 1848) > 4)
                owner.End($"Expected full-screen PXPlay, received {width} × {height}");
        }
        public override void OnCapturedContentVisibilityChanged(bool isVisible)
        {
            if (!isVisible && owner.running) owner.End("PXPlay is hidden");
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;
    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            const string channel = "pspen.video";
            var nm = (NotificationManager)GetSystemService(NotificationService)!;
            nm.CreateNotificationChannel(new NotificationChannel(channel, "Live map tracking", NotificationImportance.Low));
            var stop = PendingIntent.GetService(this, 75, new Intent(this, typeof(LiveCapture)).SetAction("stop"),
                PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            if (intent?.Action == "stop") { End(); return StartCommandResult.NotSticky; }
            var note = new Notification.Builder(this, channel).SetSmallIcon(Resource.Drawable.pen)!
                .SetContentTitle("PSPen Geometry 12 · Live map tracking")!.SetContentText("Frames stay in memory. Tap to stop.")!
                .SetOngoing(true)!.SetContentIntent(stop)!.Build();
            StartForeground(75, note, Android.Content.PM.ForegroundService.TypeMediaProjection);
#pragma warning disable CA1422
            using var token = intent?.GetParcelableExtra("consent") as Intent;
#pragma warning restore CA1422
            if (token == null || projection != null) throw new InvalidOperationException("Request fresh sharing consent.");
            var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
            projection = manager.GetMediaProjection((int)Result.Ok, token) ?? throw new InvalidOperationException();
            projection.RegisterCallback(new CaptureState(this), main);
            thread = new HandlerThread("PSPen flow");
            thread.Start();
            reader = ImageReader.NewInstance(W, H, (Android.Graphics.ImageFormatType)Android.Graphics.Format.Rgba8888, 3)!;
            reader.SetOnImageAvailableListener(this, new Handler(thread.Looper!));
            display = projection.CreateVirtualDisplay("PSPen map", W, H, (int)Resources!.DisplayMetrics!.DensityDpi,
                (DisplayFlags)VirtualDisplayFlags.AutoMirror, reader.Surface, null, null) ?? throw new InvalidOperationException();
            // Samsung animates the app bounds while returning from consent.
            main.PostDelayed(() => Attach(0), 1000);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("PSPen", ex.ToString());
            End("Could not start sharing. Choose PXPlay in full-screen landscape.");
        }
        return StartCommandResult.NotSticky;
    }

    void Attach(int n)
    {
        if (closing) return;
        if (PenService.Current?.StartLive(this) == true)
        {
            window = SystemClock.UptimeMillis();
            running = true;
        }
        else if (n < 50) main.PostDelayed(() => Attach(n + 1), 200);
        else End("Return to the PXPlay stream before starting Live.");
    }

    public unsafe void OnImageAvailable(ImageReader? source)
    {
        if (closing) return;
        Android.Media.Image? image = null;
        bool released = false;
        try
        {
            image = source!.AcquireLatestImage();
            if (image == null || !running || closing) return;
            long now = SystemClock.UptimeMillis();
            long age = (Java.Lang.JavaSystem.NanoTime() - image.Timestamp) / 1000000;
            long at = now - Math.Max(0, age);
            if (at <= stamps[slot] || age > 100) return;
            using var plane = image.GetPlanes()![0];
            using var buffer = plane.Buffer!;
            if (plane.PixelStride != 4 || image.Width != W || image.Height != H) throw new InvalidOperationException("Unexpected pixel layout");
            int size = plane.RowStride * (H - 1) + W * 4;
            int stride = plane.RowStride;
            if (stride < W * 4 || buffer.Remaining() < size) throw new InvalidOperationException("Incomplete image plane");
            var address = buffer.GetDirectBufferAddress();
            ReadOnlySpan<byte> rgba;
            if (address != IntPtr.Zero)
                rgba = new ReadOnlySpan<byte>((void*)(address + buffer.Position()), size);
            else
            {
                if (pixels.Length != size) pixels = new byte[size];
                buffer.Get(pixels, 0, size);
                rgba = pixels;
            }
            CheckFleet(rgba, stride);
            if (frames % 6 == 0)
            {
                var hud = ViewDetector.Read(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(rgba),
                    stride / 4, W / SpatialTracker.Width, rgba: true);
                main.Post(() => PenService.Current?.ObserveView(hud, this));
            }
            slot = (slot + 1) % history.Length;
            var current = history[slot];
            current.Read(rgba, stride);
            if (fleet) FleetPanel.Mask(current.Gray);
            // Return the producer buffer before correspondence search.
            image.Close();
            released = true;
            stamps[slot] = at;
            frames++;
            if (now - window >= 1000)
            {
                fps = (int)Math.Round(1000d * frames / (now - window));
                Android.Util.Log.Info("PSPen", $"Live video {fps} fps, age {age} ms, tracking={Journey != null} capture={W}x{H} tracked={observations} meanReadyMs={(observations == 0 ? 0 : (double)ageTotal/observations):F1} over16ms={late}");
                observations = late = 0;
                ageTotal = 0;
                frames = 0; window = now;
            }
            long down = Interlocked.Read(ref PenDown);
            if (down > 0 && down != pinned && Math.Abs(at - down) < 85)
            {
                int nearest = Array.IndexOf(stamps, stamps.MinBy(t => Math.Abs(t - down)));
                history[nearest].CopyTo(pressed);
                pinned = down;
            }
            // Brief reticle occlusions should not erase a good measurement.
            // A deliberate right-stick tilt invalidates the old view immediately.
            if (Galaxy || at - lastMap > 1600) pitch = shadowPitch = null;
            if (Interlocked.Exchange(ref TiltChanged, 0) != 0)
            {
                pitch?.TiltChanged();
                shadowPitch?.TiltChanged();
            }
            float zoomPoints = Interlocked.Exchange(ref shadowMilliPoints, 0) / 1000f;
            shadowPitch?.ZoomDelivered(at, zoomPoints, shadowSlope);
            if (Interlocked.Exchange(ref ZoomChanged, 0) != 0)
            {
                pitch?.Scale.InvalidateView();
                zoomChangedAt = at;
            }
            if (OnMap && !Galaxy)
            {
                lastMap = at;
                pitch ??= new LivePitch(Systems);
                shadowPitch ??= new LivePitch(shadowSystems);
                if (Interlocked.Exchange(ref LatestProbe, null) is { } probe && at - probe.At is >= -100 and < 500)
                {
                    pitch.Observe(probe.Ratio, at);
                    shadowPitch.Observe(probe.Ratio, at);
                }
            }
            if (Journey is not { } target)
            {
                if (OnMap && !Galaxy && at - zoomChangedAt >= 180) pitch?.ObserveIdle(current.Gray, at, shadowPitch);
                return;
            }
            if (target.Tracker == null)
            {
                // Pick the buffered frame closest to the pen event, including
                // when the user interrupts a previous pan before it settles.
                int best = slot;
                for (int i = 0; i < history.Length; i++)
                    if (Math.Abs(stamps[i] - target.TapTime) < Math.Abs(stamps[best] - target.TapTime)) best = i;
                if (pinned != target.TapTime && Math.Abs(stamps[best] - target.TapTime) > 85)
                {
                    main.Post(() => PenService.Current?.FailLive(target, "No recent tap frame"));
                    return;
                }
                var recent = Galaxy ? null : pitch?.Recent(at);
                var origin = pinned == target.TapTime ? pressed : history[best];
                target.Tracker = new SpatialTracker(origin.Gray, target.Tap, target.Pitch, recent, origin.Fine);
                if (!Galaxy && (target.Tracker.OrbitPitch ?? target.Tracker.ArcPitch) is { } measured)
                {
                    pitch?.Observe(measured, at);
                    shadowPitch?.Observe(measured, at);
                }
                string seed = target.Tracker.SeedConflict ? "stabilized" : target.Tracker.OrbitPitch != null ? "rings" :
                    target.Tracker.ArcPitch != null ? "arcs" :
                    recent != null ? "history" : target.DefaultPitch ? "default" : "probe";
                Android.Util.Log.Info("PSPen", $"Geometry 12 origin · {target.Tracker.Count} points · k={target.Tracker.Gradient:F6} seed={seed} capture={W}x{H} direct={address != IntPtr.Zero} patterns={Systems.Count} matched={pitch?.Scale.Recognized} scale={pitch?.Scale.Recent(at):F2}");
            }
            var sample = target.Tracker.Observe(current.Gray, current.Fine);
            pitch?.ObserveMotion(sample, at);
            shadowPitch?.ObserveMotion(sample, at);
            sample = sample with
            {
                RelativeScale = pitch?.Scale.Recent(at) ?? 0,
                PoseUncertain = sample.PoseUncertain || at - zoomChangedAt < 300 ||
                    pitch?.Recent(at) != null && pitch.Uncertain(at)
            };
            long ready = SystemClock.UptimeMillis() - at;
            observations++;
            ageTotal += ready;
            if (ready > 16) late++;
            int rate = fps;
            bool carry = shadowPitch?.CarryZoom(at) == true && at - zoomChangedAt >= 300;
            float scale = shadowPitch?.Scale.Recent(at) ?? 0;
            main.Post(() => PenService.Current?.UpdateLive(target, sample, at, rate, carry, scale));
        }
        catch (Exception ex)
        {
            if (closing) return;
            Android.Util.Log.Error("PSPen", ex.ToString());
            main.Post(() => End("Video capture failed"));
        }
        finally
        {
            // Disposing the managed peer alone does not return the buffer.
            if (!released) image?.Close();
            image?.Dispose();
        }
    }

    internal void End(string? message = null)
    {
        if (closing) return;
        closing = true;
        running = false;
        Journey = null;
        PenService.Current?.LiveEnded(this);
        if (message != null)
        {
            Android.Util.Log.Info("PSPen", message);
            Toast.MakeText(this, message, ToastLength.Long)!.Show();
        }
        StopSelf();
    }

    public override void OnDestroy()
    {
        closing = true;
        Journey = null;
        PenService.Current?.LiveEnded(this);
        display?.Release();
        projection?.Stop();
        reader?.SetOnImageAvailableListener(null, null);
        var source = reader;
        if (thread?.Looper is { } looper)
        {
            new Handler(looper).Post(() => { source?.Close(); foreach (var f in history) f.Clear(); Array.Clear(pixels); pressed.Clear(); });
            thread.QuitSafely();
        }
        else source?.Close();
        base.OnDestroy();
    }
}
