#if PSPEN_STICK_TEST
using PSPen.Core;

namespace PSPen.Droid;

public partial class PenService
{
    bool benchTouch;
    int testIndex;
    void CompareSticks()
    {
        if (!tapActive || BlockedCapture || pan != null || stickBusy || fleetCommands ||
            output.Pad?.Ready != true || !RemoteFocused()) return;
        System.Numerics.Vector2[] targets = [new(154,0), new(0,122), new(104,88), new(42,-30), new(161,-46), new(0,54)];
        if (testIndex >= targets.Length * 4) return;
        int i = testIndex++;
        var aim = targets[i / 4] * (i % 2 == 0 ? 1 : -1);
        benchTouch = (i / 2 + i / 4) % 2 == 0;
        Android.Util.Log.Info("PSPen", $"Stick trial {i} native={NativeSticksActive} aim={aim}");
        if (live != null)
        {
            var size = new System.Numerics.Vector2(game.Width(), game.Height()) / Density;
            taps.Cancel();
            OnMapTap(size / 2 + aim / Density, size, SystemClock.UptimeMillis());
            return;
        }
        const int ms = 320;
        static float Axis(float pixels) => MathF.CopySign(MathF.Sqrt(Math.Abs(pixels) / (.320f * 21868)), pixels);
        stickBusy = true;
        controller!.Pulse(Control.LeftStick, new(Axis(aim.X), Axis(aim.Y)), ms, elapsed =>
        {
            stickBusy = false;
            Android.Util.Log.Info("PSPen", $"Stick trial complete {i} elapsed={elapsed}");
        });
    }
    bool NativeSticksActive => !benchTouch && output.Pad?.Ready == true;
}
#endif
