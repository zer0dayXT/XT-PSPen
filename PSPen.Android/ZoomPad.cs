using Android.Runtime;
using Android.Views;
using PSPen.Core;
using Rikka.Shizuku;
using System.Text;

namespace PSPen.Droid;

// The shell process has a single fixed command and lives only for this mapping
// session. Nothing from a profile, file or UI is passed as a process argument.
internal sealed class ZoomPad
{
    const string Register = """
        {"id":1,"command":"register","name":"PSPen Zoom","vid":4802,"pid":2007,"bus":"usb","configuration":[{"type":"UI_SET_EVBIT","data":[1,3]},{"type":"UI_SET_KEYBIT","data":[304,305,307,308,310,311,314,315,318]},{"type":"UI_SET_ABSBIT","data":[0,1,2,5,9,10]}],"abs_info":[{"code":0,"info":{"minimum":-32767,"maximum":32767,"value":0,"flat":0,"fuzz":0,"resolution":0}},{"code":1,"info":{"minimum":-32767,"maximum":32767,"value":0,"flat":0,"fuzz":0,"resolution":0}},{"code":2,"info":{"minimum":-32767,"maximum":32767,"value":0,"flat":0,"fuzz":0,"resolution":0}},{"code":5,"info":{"minimum":-32767,"maximum":32767,"value":0,"flat":0,"fuzz":0,"resolution":0}},{"code":9,"info":{"minimum":0,"maximum":255,"value":0,"flat":0,"fuzz":0,"resolution":0}},{"code":10,"info":{"minimum":0,"maximum":255,"value":0,"flat":0,"fuzz":0,"resolution":0}}]}
        """;

    // Shizuku 13.1.5 ships this legacy process entry point without a public
    // generated binding. Bind that exact method, and fail closed if removed.
    static ShizukuRemoteProcess Launch()
    {
        using var type = Android.App.Application.Context.ClassLoader!.LoadClass("rikka.shizuku.Shizuku")
            ?? throw new InvalidOperationException("Missing Shizuku API");
        var args = JNIEnv.NewArray(new[] { "/system/bin/uinput", "-" });
        try
        {
            var method = JNIEnv.GetStaticMethodID(type.Handle, "newProcess",
                "([Ljava/lang/String;[Ljava/lang/String;Ljava/lang/String;)Lrikka/shizuku/ShizukuRemoteProcess;");
            var result = JNIEnv.CallStaticObjectMethod(type.Handle, method,
                new JValue(args), new JValue(IntPtr.Zero), new JValue(IntPtr.Zero));
            return Java.Lang.Object.GetObject<ShizukuRemoteProcess>(result, JniHandleOwnership.TransferLocalRef)
                ?? throw new InvalidOperationException("No Shizuku process");
        }
        finally
        {
            JNIEnv.DeleteLocalRef(args);
        }
    }

    static bool Attached()
    {
        foreach (int id in InputDevice.GetDeviceIds() ?? [])
        {
            using var dev = InputDevice.GetDevice(id);
            if (dev?.Name == "PSPen Zoom" && dev.VendorId == 4802 && dev.ProductId == 2007 &&
                dev.GetMotionRange(Axis.Ltrigger) != null && dev.GetMotionRange(Axis.Rtrigger) != null &&
                dev.GetMotionRange(Axis.X) != null && dev.GetMotionRange(Axis.Y) != null &&
                dev.GetMotionRange(Axis.Z) != null && dev.GetMotionRange(Axis.Rz) != null)
                return true;
        }
        return false;
    }

    readonly object gate = new();
    readonly AnalogZoom axis = new();
    StickAxes sticks;
    long r3Until;
    public bool ClickR3()
    {
        lock (gate)
        {
            if (!ready || closing) return false;
            r3Until = SystemClock.UptimeMillis() + 90;
            Monitor.Pulse(gate);
            return true;
        }
    }
    long lastHeartbeat;
    public void Heartbeat()
    {
        lock (gate) lastHeartbeat = SystemClock.UptimeMillis();
    }

    public void Stick(StickAxes value)
    {
        lock (gate)
        {
            if (!ready || closing) return;
            sticks = value;
            Monitor.Pulse(gate);
        }
    }
    bool closing, ready, stop;
    public bool Ready { get { lock (gate) return ready && !closing; } }
    public double Travel { get { lock (gate) return axis.Travel; } }

    public void Start(Action<bool> status) => Task.Run(() => Run(status));

    public void Turn(double points, ZoomScale scale)
    {
        lock (gate)
        {
            if (!ready || closing) return;
            stop = false;
            axis.Turn(points, SystemClock.UptimeMillis(), scale);
            Monitor.Pulse(gate);
        }
    }

    public void Stop(bool dispose = false)
    {
        lock (gate)
        {
            closing |= dispose;
            stop = true;
            axis.Stop(SystemClock.UptimeMillis());
            Monitor.Pulse(gate);
        }
    }

    static void Write(Stream stream, string line)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    static void Report(Stream stream, int signed, StickAxes axes = default, bool r3 = false)
    {
        int right = Math.Max(0, signed), left = Math.Max(0, -signed);
        Write(stream, $$"""
            {"id":1,"command":"updateTimeBase"}
            {"id":1,"command":"inject","events":[3,0,{{axes.X}},3,1,{{axes.Y}},3,2,{{axes.Z}},3,5,{{axes.Rz}},3,9,{{right}},3,10,{{left}},1,318,{{(r3 ? 1 : 0)}},0,0,0]}
            """);
    }

    void Run(Action<bool> status)
    {
        try
        {
            using var process = Launch();
            using var stream = process.OutputStream ?? throw new IOException("Missing gamepad pipe");
            Write(stream, Register);
            for (int i = 0; i < 40 && !Attached(); i++)
            {
                lock (gate) if (closing) return;
                Thread.Sleep(50);
            }
            if (!Attached()) throw new IOException("Gamepad axes unavailable");
            Report(stream, 0);
            Heartbeat();
            lock (gate) ready = !closing;
            status(true);
            long next = 0;
            int sent = 0, peak = 0, changes = 0;
            StickAxes previous = default;
            bool r3Down = false;
            try
            {
                while (true)
                {
                    int level;
                    bool r3;
                    StickAxes current;
                    lock (gate)
                    {
                        if (closing) break;
                        long now = SystemClock.UptimeMillis();
                        if (sticks != default && now - lastHeartbeat > 400)
                            throw new IOException("Stick heartbeat expired");
                        current = sticks;
                        r3 = now < r3Until;
                        if (current == previous && r3 == r3Down && !stop && now < next)
                        {
                            Monitor.Wait(gate, (int)(next - now));
                            continue;
                        }
                        level = stop ? 0 : now < next ? sent : axis.Tick(now);
                        stop = false;
                        if (now >= next) next = now + 16;
                        if (level == 0 && sent == 0 && current == previous && !r3 && !r3Down)
                        {
                            Monitor.Wait(gate, current == default ? 500 : 50);
                            continue;
                        }
                    }
                    if (level == sent && current == previous && r3 == r3Down) continue;
                    Report(stream, level, current, r3);
                    if (r3Down != r3) Android.Util.Log.Info("PSPen", $"Native R3 down={r3}");
                    r3Down = r3;
                    if (previous != default && current == default)
                        Android.Util.Log.Info("PSPen", "Native sticks neutral");
                    previous = current;
                    if (level == sent) continue;
                    sent = level;
                    peak = Math.Max(peak, Math.Abs(sent));
                    changes++;
                    if (sent == 0)
                    {
                        Android.Util.Log.Info("PSPen", $"Analog neutral peak={peak} changes={changes}");
                        changes = peak = 0;
                    }
                }
            }
            finally
            {
                Report(stream, 0);
                // Give Android and PXPlay a frame to consume neutral before EOF.
                Thread.Sleep(40);
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("PSPen", $"Analog gamepad unavailable: {ex}");
            lock (gate) ready = false;
            status(false);
        }
        finally { lock (gate) ready = false; }
    }
}
