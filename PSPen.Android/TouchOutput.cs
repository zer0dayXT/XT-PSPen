using System.Numerics;
using System.Globalization;
using PSPen.Core;
using Rikka.Shizuku;

namespace PSPen.Droid;

// One consumer keeps each contact ordered and drops obsolete motion samples.
internal sealed class TouchOutput(Action<string> failure)
{
    readonly LinkedList<Touch> queue = new();
    readonly Handler ui = new(Looper.MainLooper!);
    bool running;
    long lastSentAt, downAt;
    Phase lastPhase;
    int generation;
    Vector2? active;
    ShizukuBinderWrapper? input;
    internal ZoomPad? Pad { get; set; }
    internal GameKind Game { get; set; }

    public void Send(Touch sample)
    {
        lock (queue)
        {
            if (sample is { Phase: Phase.Move, Delay: 0 } &&
                queue.Last?.Value is { Phase: Phase.Move, Delay: 0 } previous && sample.Axis == previous.Axis)
                queue.RemoveLast();
            queue.AddLast(sample);
            if (running) return;
            running = true;
            _ = Task.Run(Drain);
        }
    }

    public void Cancel()
    {
        lock (queue)
        {
            generation++;
            queue.Clear();
            Pad?.Stick(default);
            Monitor.PulseAll(queue);
            if (running || active != null) Send(new(Phase.Cancel, default));
        }
    }

    // Wake the neutral-return timer without injecting a move, lifting the
    // contact, or restarting the clock. Other commands keep their own delays.
    public void RecheckTiming()
    {
        lock (queue) Monitor.PulseAll(queue);
    }

    void Drain()
    {
        while (true)
        {
            Touch next;
            int version;
            lock (queue)
            {
                if (queue.First == null) { running = false; return; }
                version = generation;
                next = queue.First.Value;
                queue.RemoveFirst();
                if (next.MinimumGap > 0 && lastPhase == Phase.Up)
                    next.Delay = (int)Math.Max(0, next.MinimumGap - (SystemClock.UptimeMillis() - lastSentAt));
                if (next.Delay > 0)
                {
                    // A one-frame zoom contact includes the DOWN binder call.
                    // Keep the existing dwell semantics for all other buttons.
                    long start = next.TimeFromDown ? downAt :
                        next.Phase == Phase.Move ? lastSentAt : SystemClock.UptimeMillis();
                    while (version == generation)
                    {
                        if (next.UpdatedDelay != null) next.Delay = next.UpdatedDelay();
                        long remaining = start + next.Delay - SystemClock.UptimeMillis();
                        if (remaining <= 0) break;
                        Monitor.Wait(queue, (int)remaining);
                    }
                }
                if (version != generation) continue;
                // During the initial neutral dwell a hover may change direction
                // or stop altogether. Never send the obsolete first deflection.
                if (lastPhase == Phase.Down && next is { Phase: Phase.Move, Delay: Controller.SettleMs, Axis: Control.Off } &&
                    (queue.First?.Value is { Phase: Phase.Move or Phase.Cancel, Delay: 0 } ||
                     queue.First?.Value.UpdatedDelay?.Invoke() == 0))
                    continue;
            }
            try
            {
                if (next.Phase == Phase.Cancel)
                {
                    if (active == null) continue;
                    next.Position = active.Value;
                }
                if (next.Phase == Phase.Down) active = next.Position;
                long sentAt = SystemClock.UptimeMillis();
                if (next.Axis != Control.Off)
                {
                    lock (queue)
                    {
                        if (version != generation) continue;
                        if (Pad is not { Ready: true } pad)
                        {
                            if (next.Deflection == default) continue;
                            throw new IOException("Gamepad unavailable");
                        }
                        pad.Stick(StickAxes.From(next.Axis, next.Deflection, Game));
                    }
                }
                else Deliver(next);
                if (next.Phase == Phase.Down) downAt = sentAt;
                if (next.Phase == Phase.Up) next.Elapsed?.Invoke((int)(sentAt - downAt));
                active = next.Axis != Control.Off || next.Phase is Phase.Up or Phase.Cancel ? null : next.Position;
                if (next.Phase == Phase.Move && lastPhase == Phase.Move &&
                    (next.Delay > 0 || next.UpdatedDelay != null))
                {
                    next.Elapsed?.Invoke((int)(sentAt - lastSentAt));
                    Android.Util.Log.Info("PSPen", $"Stick requested {next.Delay} ms, sent {sentAt - lastSentAt} ms");
                }
                // Binder setup can consume much of the neutral dwell. Count
                // that dwell from the confirmed down, but keep both movement
                // timestamps at dispatch so the pulse duration stays accurate.
                lastSentAt = next.Phase == Phase.Down ? SystemClock.UptimeMillis() : sentAt;
                lastPhase = next.Phase;
                if (next.Completed is { } completed)
                    ui.Post(() =>
                    {
                        if (version == Volatile.Read(ref generation)) completed();
                    });
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("PSPen", ex.ToString());
                Pad?.Stick(default);
                if (active.HasValue)
                    try { Deliver(new(Phase.Cancel, active.Value)); } catch { /* binder lost */ }
                input = null;
                active = null;
                lock (queue) { queue.Clear(); running = false; }
                ui.Post(() => failure("Controller delivery failed. Check Shizuku and retry."));
                return;
            }
        }
    }

    // Same fixed input command as "cmd input touchscreen motionevent", without a
    // shell process per sample. No arbitrary commands or text come from the UI.
    void Deliver(Touch touch)
    {
        input ??= new ShizukuBinderWrapper(SystemServiceHelper.GetSystemService("input")
            ?? throw new InvalidOperationException("Input service unavailable"));
        BinderCommand.Run(input, ["touchscreen", "-d", "0", "motionevent", touch.Phase.ToString().ToUpperInvariant(),
            touch.Position.X.ToString("0.###", CultureInfo.InvariantCulture),
            touch.Position.Y.ToString("0.###", CultureInfo.InvariantCulture)]);
    }
}

internal static class BinderCommand
{
    internal static void Run(ShizukuBinderWrapper service, string[] arguments, ParcelFileDescriptor? stdout = null)
    {
        const int shellCommand = 0x5F434D44; // IBinder.SHELL_COMMAND_TRANSACTION
        using var data = Parcel.Obtain();
        using var reply = Parcel.Obtain();
        using var file = new Java.IO.File("/dev/null");
        using var sink = ParcelFileDescriptor.Open(file, ParcelFileMode.ReadWrite)!;
        data.WriteFileDescriptor(sink.FileDescriptor!);
        data.WriteFileDescriptor((stdout ?? sink).FileDescriptor!);
        data.WriteFileDescriptor(sink.FileDescriptor!);
        data.WriteStringArray(arguments);
        data.WriteStrongBinder(null); // no ShellCallback
        using var result = new CommandResult();
        result.WriteToParcel(data, 0);
        if (!service.Transact(shellCommand, data, reply, 0)) throw new InvalidOperationException("Service unavailable");
        reply.ReadException();
        result.Check();
    }

    sealed class CommandResult() : ResultReceiver(null)
    {
        readonly TaskCompletionSource<int> completion = new();
        protected override void OnReceiveResult(int code, Bundle? extras) => completion.TrySetResult(code);
        public void Check()
        {
            if (!completion.Task.Wait(1200) || completion.Task.Result != 0)
                throw new InvalidOperationException("Android rejected the command");
        }
    }
}
