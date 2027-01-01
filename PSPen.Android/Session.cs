using Android.Content;
using Android.Graphics.Drawables;

namespace PSPen.Droid;

[BroadcastReceiver(Exported = false)]
public sealed class StopReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent) => PenService.Current?.StopSession();
}

public partial class PenService
{
    NotificationManager? Notifications => GetSystemService(NotificationService) as NotificationManager;

    internal void StopSession()
    {
        hidden = true;
        Close();
    }

    void ShowNotification()
    {
        var manager = Notifications;
        if (manager == null || !manager.AreNotificationsEnabled())
        {
            Toast.MakeText(this, "Notifications off. Tap Pause to stop mapping.", ToastLength.Short)!.Show();
            return;
        }
        const string channel = "pspen.session";
        manager.CreateNotificationChannel(new NotificationChannel(channel, "Active pen mapping", NotificationImportance.Low));
        var stop = PendingIntent.GetBroadcast(this, 71, new Intent(this, typeof(StopReceiver)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var action = new Notification.Action.Builder(Icon.CreateWithResource(this, Resource.Drawable.pen), "Stop mapping", stop).Build();
        var note = new Notification.Builder(this, channel)
            .SetSmallIcon(Resource.Drawable.pen)!
            .SetContentTitle("PSPen Geometry 12 is mapping S Pen input")!
            .SetContentText("Tap to stop mapping in PXPlay.")!
            .SetOngoing(true)!.SetContentIntent(stop)!.AddAction(action)!.Build();
        manager.Notify(71, note);
    }
}
