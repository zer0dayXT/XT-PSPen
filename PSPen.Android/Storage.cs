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
    const string ProfileKey = "profiles.spen19";
    internal static Profiles LoadProfiles(Context context)
    {
        var prefs = Prefs(context);
        if (prefs.GetString(ProfileKey, null) is { } saved) return Profiles.Decode(saved);
        var profiles = Profiles.Decode(prefs.GetString("profiles", null));
        profiles.AddAssignments();
        SaveProfiles(context, profiles);
        return profiles;
    }
    internal static void SaveProfiles(Context context, Profiles profiles) => Prefs(context).Edit()!
        .PutString(ProfileKey, profiles.Encode())!.Apply();
    internal static Calibration LoadMap(Context context)
    {
        try { return JsonSerializer.Deserialize(Prefs(context).GetString("map", "{}")!, AppJson.Default.Calibration) ?? new(); }
        catch (JsonException) { return new(); }
    }
    internal static void SaveMap(Context context, Calibration map) => Prefs(context).Edit()!
        .PutString("map", JsonSerializer.Serialize(map, AppJson.Default.Calibration))!.Apply();
}
