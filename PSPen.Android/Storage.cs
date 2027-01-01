using Android.Content;
using System.Text.Json;
using System.Text.Json.Serialization;
using PSPen.Core;
namespace PSPen.Droid;

[JsonSerializable(typeof(Calibration))]
internal partial class AppJson : JsonSerializerContext { }

internal static class Storage
{
    static ISharedPreferences Prefs(Context context) => context.GetSharedPreferences("controls", FileCreationMode.Private)!;
    const string ProfileKey = "profiles.pxplay";
    const string MapKey = "map.pxplay";
    const string LearningKey = "geometry6.predictor.v1";
    const string ShadowKey = "geometry10.shadow.speed.v1";
    internal static TravelMemory LoadShadow(Context context) =>
        TravelMemory.Decode(Prefs(context).GetString(ShadowKey, null));
    internal static void SaveShadow(Context context, TravelMemory memory) =>
        Prefs(context).Edit()!.PutString(ShadowKey, memory.Encode())!.Apply();
    internal static LiveLearning LoadLearning(Context context) =>
        LiveLearning.Decode(Prefs(context).GetString(LearningKey, null));
    internal static void SaveLearning(Context context, LiveLearning learning) =>
        Prefs(context).Edit()!.PutString(LearningKey, learning.Encode())!.Apply();
    internal static Profiles LoadProfiles(Context context)
    {
        var prefs = Prefs(context);
        if (prefs.GetString(ProfileKey, null) is { } saved)
        {
            var existing = Profiles.Decode(saved);
            if (existing.UpgradeZoomTiming(startAtMinimum: true) | existing.UpgradeControls()) SaveProfiles(context, existing);
            return existing;
        }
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
            if (p.UseAssignments) { p.MapSpeed = 40; p.ProCamera = true; }
        }
        profiles.UpgradeZoomTiming(startAtMinimum: false);
        profiles.UpgradeControls();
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
