using System.Numerics;
using PSPen.Core;
using Rikka.Shizuku;

namespace PSPen.Droid;

// One consumer keeps each contact ordered and drops obsolete motion samples.
internal sealed class TouchOutput(Action<string> failure)
{
    readonly LinkedList<Touch> queue = new();
    readonly Handler ui = new(Looper.MainLooper!);
    bool running;
    int generation;
    Vector2? active;
    ShizukuBinderWrapper? input;

    public void Send(Touch sample)
    {
        lock (queue)
        {
            if (sample.Phase == Phase.Move && queue.Last?.Value.Phase == Phase.Move)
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
            Monitor.PulseAll(queue);
            if (running || active != null) Send(new(Phase.Cancel, default));
        }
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
                if (next.Delay > 0) Monitor.Wait(queue, next.Delay);
                if (version != generation) continue;
            }
            try
            {
                if (next.Phase == Phase.Cancel)
                {
                    if (active == null) continue;
                    next.Position = active.Value;
                }
                if (next.Phase == Phase.Down) active = next.Position;
                Deliver(next);
                active = next.Phase is Phase.Up or Phase.Cancel ? null : next.Position;
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("PSPen", ex.ToString());
                if (active.HasValue)
                    try { Deliver(new(Phase.Cancel, active.Value)); } catch { /* binder lost */ }
                input = null;
                active = null;
                lock (queue) { queue.Clear(); running = false; }
                ui.Post(() => failure("Touch delivery failed. Check Shizuku and retry."));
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
            ((int)touch.Position.X).ToString(), ((int)touch.Position.Y).ToString()]);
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
