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
    // Keep the older builds' serialized profiles intact, including their extra settings.
    // Keep 0.25's calibration and profile untouched for Before Experiment.
    const string ProfileKey = "profiles.tap1";
    const string MapKey = "map.tap1";
    internal static Profiles LoadProfiles(Context context)
    {
        var prefs = Prefs(context);
        if (prefs.GetString(ProfileKey, null) is { } saved) return Profiles.Decode(saved);
        if (prefs.GetString("profiles.spen19", null) is { } previous)
        {
            var imported = Profiles.Decode(previous);
            SaveProfiles(context, imported);
            return imported;
        }
        var profiles = Profiles.Decode(prefs.GetString("profiles", null));
        profiles.AddAssignments();
        SaveProfiles(context, profiles);
        return profiles;
    }
    internal static void SaveProfiles(Context context, Profiles profiles) => Prefs(context).Edit()!
        .PutString(ProfileKey, profiles.Encode())!.Apply();
    internal static Calibration LoadMap(Context context)
    {
        var prefs = Prefs(context);
        var raw = prefs.GetString(MapKey, null) ?? prefs.GetString("map", "{}")!;
        Calibration saved;
        try { saved = JsonSerializer.Deserialize(raw, AppJson.Default.Calibration) ?? new(); }
        catch (JsonException) { return new(); }
        if (prefs.Contains("map.beforeTabletRepair") || saved.Targets.Count == 0 ||
            saved.SuspectTargets().Length == 0 || Preset(context, saved) is not { } repaired) return saved;

        prefs.Edit()!.PutString("map.beforeTabletRepair", raw)!
            .PutString(MapKey, JsonSerializer.Serialize(repaired, AppJson.Default.Calibration))!.Apply();
        Android.Util.Log.Info("PSPen", $"Repaired {saved.SuspectTargets().Length} targets using SM-X930 layout");
        return repaired;
    }

    internal static Calibration? Preset(Context context, Calibration map)
    {
        if (Build.Model != "SM-X930") return null;
        try
        {
            var version = context.PackageManager!.GetPackageInfo(PenService.Remote,
                Android.Content.PM.PackageManager.PackageInfoFlags.Of((Android.Content.PM.PackageInfoFlagsLong)0))?.VersionName;
            return version == "9.5.0" ? TabletLayout.Repair(map, context.Resources!.DisplayMetrics!.Density) : null;
        }
        catch (Android.Content.PM.PackageManager.NameNotFoundException) { return null; }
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
