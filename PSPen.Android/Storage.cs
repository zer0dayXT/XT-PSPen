using Android.Content;
using System.Text.Json;
using System.Text.Json.Serialization;
using PSPen.Core;
namespace PSPen.Droid;

[JsonSerializable(typeof(Calibration))]
[JsonSerializable(typeof(AccuracyReport))]
internal partial class AppJson : JsonSerializerContext { }

internal static class Storage
{
    static ISharedPreferences Prefs(Context context) => context.GetSharedPreferences("controls", FileCreationMode.Private)!;
    const string ProfileKey = "profiles.pxplay";
    const string MapKey = "map.pxplay";
    const string AccuracyKey = "accuracy.02.perspective";
    internal static AccuracyReport LoadAccuracy(Context context)
    {
        var json = Prefs(context).GetString(AccuracyKey, null);
        if (json == null) return new();
        try { return JsonSerializer.Deserialize(json, AppJson.Default.AccuracyReport) ?? new(); }
        catch (JsonException) { return new(); }
    }
    internal static void SaveAccuracy(Context context, AccuracyReport report) => Prefs(context).Edit()!
        .PutString(AccuracyKey, JsonSerializer.Serialize(report, AppJson.Default.AccuracyReport))!.Apply();
    internal static Profiles LoadProfiles(Context context)
    {
        var prefs = Prefs(context);
        if (prefs.GetString(ProfileKey, null) is { } saved) return Profiles.Decode(saved);
        // Keep gesture bindings and sliders. Input positions, timing and
        // directional fits from a different controller do not transfer.
        var previous = prefs.GetString("profiles.tap1", null) ?? prefs.GetString("profiles.spen19", null);
        var profiles = Profiles.Decode(previous);
        profiles.AddAssignments();
        foreach (var p in profiles.Items.Values)
        {
            p.Rates = new();
            p.Camera = new();
            p.Zoom = new();
            p.Dial = new();
            p.TapToMove = p.OfflineMap = true;
        }
        SaveProfiles(context, profiles);
        return profiles;
    }
    internal static void SaveProfiles(Context context, Profiles profiles) => Prefs(context).Edit()!
        .PutString(ProfileKey, profiles.Encode())!.Apply();
    internal static Calibration LoadMap(Context context)
    {
        var prefs = Prefs(context);
        var raw = prefs.GetString(MapKey, null) ?? "{}";
        try { return JsonSerializer.Deserialize(raw, AppJson.Default.Calibration) ?? new(); }
        catch (JsonException) { return new(); }
    }

    internal static Profile AdjustSpeed(Context context, bool increase)
    {
        var bank = LoadProfiles(context);
        bank.Active.AdjustSpeed(increase);
        SaveProfiles(context, bank);
        return bank.Active;
    }
    internal static void SaveMap(Context context, Calibration map) => Prefs(context).Edit()!
        .PutString(MapKey, JsonSerializer.Serialize(map, AppJson.Default.Calibration))!.Apply();
}
