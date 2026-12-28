using System.Numerics;
using PSPen.Core;
using System.Diagnostics;
using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var tap = new Vector2(float.Parse(args[0]), float.Parse(args[1]));
float pitch = float.Parse(args[2]);
// Optional experiment. Two earlier matching readings, then a 15 second
// gap with no visible star to provide the current tilt.
var history = new LivePitch();
if (args.Length == 4)
{
    float earlier = float.Parse(args[3]);
    history.Observe(earlier, 0);
    history.Observe(earlier, 240);
}
using var input = Console.OpenStandardInput();
byte[] bytes = new byte[960 * 600 * 4], gray = new byte[960*600];
SpatialTracker? tracker = null;

while (input.ReadByte() == 1)
{
    input.ReadExactly(bytes);
    long start = Stopwatch.GetTimestamp();
    SpatialTracker.Gray(bytes, 960*4, gray);
    tracker ??= new(gray, tap, pitch, history.Recent(15_240));
    var s = tracker.Observe(gray);
    var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    Console.WriteLine($"{s.Target.X:F2},{s.Target.Y:F2},{s.Confidence:F3},{s.Features.Length},{s.Scatter:F2},{s.Keys},{ms:F2},{tracker.Count},{s.Gradient:F6},{(s.Orbit ? 1 : 0)},{s.PlaneTravel:F1}");
}
