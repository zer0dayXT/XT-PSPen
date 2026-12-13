using Android.Graphics;

namespace PSPen.Droid;

[Activity(Name = "com.zer0dayxt.pspen.MainActivity", MainLauncher = true, Exported = true)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var title = new TextView(this) { Text = "PSPen   /   Stellaris", TextSize = 32, Gravity = Android.Views.GravityFlags.Center };
        title.SetTextColor(Color.ParseColor("#61E4C0"));
        title.SetBackgroundColor(Color.ParseColor("#0B1321"));
        SetContentView(title);
    }
}
