using Android.Content;
using Rikka.Shizuku;

namespace PSPen.Droid;

// Samsung exposes a user setting, so borrow it only for the active pen session.
// Serialize start/stop across the activity and accessibility service, including
// a pause that arrives while the first settings transaction is still running.
internal static class AirCommand
{
    const string Key = "air_cmd_with_pen_button", Restore = "restore_air_command";
    static readonly Handler ui = new(Looper.MainLooper!);
    static Task pending = Task.CompletedTask;
    static bool mapping, preview;
    static int revision;

    internal static void Mapping(bool active)
    {
        mapping = active;
        Update();
    }

    internal static void Preview(bool active)
    {
        if (preview == active) return;
        preview = active;
        Update();
    }

    // Called on the main thread. A cold service start also recovers a pending
    // restore after process death or a Shizuku restart.
    static void Update()
    {
        if (!string.Equals(Build.Manufacturer, "samsung", StringComparison.OrdinalIgnoreCase)) return;
        int token = Interlocked.Increment(ref revision);
        bool active = mapping || preview;
        pending = pending.ContinueWith(_ =>
        {
            if (token != Volatile.Read(ref revision)) return;
            try
            {
                var prefs = Android.App.Application.Context.GetSharedPreferences("controls", FileCreationMode.Private)!;
                bool owned = prefs.GetBoolean(Restore, false);
                if (!active && !owned) return;
                if (!PenService.Authorized) { Retry(token); return; }
                using var settings = new ShizukuBinderWrapper(SystemServiceHelper.GetSystemService("settings")
                    ?? throw new InvalidOperationException("Settings service unavailable"));
                string current = Read(settings);
                if (active && current != "1") return;
                if (current is not ("1" or "0")) { Retry(token); return; }
                if (active && !owned && !prefs.Edit()!.PutBoolean(Restore, true)!.Commit()) return;
                string value = active ? "0" : "1";
                if (current != value)
                {
                    if (token != Volatile.Read(ref revision)) return;
                    BinderCommand.Run(settings, ["put", "--user", "current", "system", Key, value]);
                    if (Read(settings) != value) throw new InvalidOperationException("Air command setting unchanged");
                    Android.Util.Log.Info("PSPen", active ? "Air command shortcut suspended" : "Air command shortcut restored");
                }
                if (!active) prefs.Edit()!.Remove(Restore)!.Commit();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn("PSPen", $"Air command shortcut unavailable: {ex.Message}");
                Retry(token);
            }
        }, TaskScheduler.Default);
    }

    static void Retry(int token) => ui.PostDelayed(() => { if (token == revision) Update(); }, 5000);

    static string Read(ShizukuBinderWrapper settings)
    {
        using var file = Java.IO.File.CreateTempFile("air-", ".tmp", Android.App.Application.Context.CacheDir);
        try
        {
            using (var output = ParcelFileDescriptor.Open(file, ParcelFileMode.WriteOnly)!)
                BinderCommand.Run(settings, ["get", "--user", "current", "system", Key], output);
            return System.IO.File.ReadAllText(file.AbsolutePath!).Trim();
        }
        finally { file.Delete(); }
    }
}
