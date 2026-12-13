using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Views.Accessibility;
using Rikka.Shizuku;

namespace PSPen.Droid;

[Service(Name = "com.zer0dayxt.pspen.PenService", Label = "PSPen",
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE", Exported = true)]
[IntentFilter(["android.accessibilityservice.AccessibilityService"])]
[MetaData("android.accessibilityservice", Resource = "@xml/pen_service")]
public class PenService : AccessibilityService
{
    internal const string Remote = "com.playstation.remoteplay";
    internal static PenService? Current { get; private set; }

    internal static bool Connected
    {
        get { try { return ShizukuClient.PingBinder(); } catch { return false; } }
    }

    internal static bool Authorized
    {
        get { try { return Connected && ShizukuClient.CheckSelfPermission() == 0; } catch { return false; } }
    }

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Current = this;
    }

    public override void OnDestroy()
    {
        Current = null;
        base.OnDestroy();
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e) { }
    public override void OnInterrupt() { }
}

