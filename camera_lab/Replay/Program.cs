using System.Numerics;
using System.Text.Json;
using PSPen.Core;
var input = Console.OpenStandardInput();
(byte[] gray, SystemProjection? pose) Read()
{
    var pixels = new int[960 * 600];
    input.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
    return (SystemProjection.Gray(pixels), SystemProjection.Detect(pixels));
}
var (image, state) = Read();
var target = new Vector2(float.Parse(args[0])-1480, float.Parse(args[1])-924);
if (args.Length > 2)
{
    var leg = Checkpoint.Create(target, image, state, int.Parse(args[2]));
    if (leg == null) { Console.WriteLine("null"); return; }
    Landing? landing = null;
    if (args.Length > 3)
    {
        var next = Read();
        landing = leg.Measure(next.gray, next.pose);
    }
    Console.WriteLine(JsonSerializer.Serialize(new {pitch=state?.Pitch, radius=state?.Radius,
        sx=leg.Pulse.Stick.X,sy=leg.Pulse.Stick.Y,ms=leg.Pulse.Duration,
        ex=leg.Expected.X,ey=leg.Expected.Y,rx=landing?.Residual.X,ry=landing?.Residual.Y,
        local=landing?.Local,more=landing is { } l && leg.CanContinue(l.Residual)}));
    return;
}
if (state is not { } view) { Console.WriteLine("null"); return; }
var pulse=view.Plan(target);
Console.WriteLine(JsonSerializer.Serialize(new {view.Pitch,view.Confidence,view.Radius,
    x=view.Star.X,y=view.Star.Y,ms=pulse?.Duration,sx=pulse?.Stick.X,sy=pulse?.Stick.Y}));
