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
if (state is not { } view) { Console.WriteLine("null"); return; }
var pulse=view.Plan(target);
Console.WriteLine(JsonSerializer.Serialize(new {camera=view.Camera.ToString(),view.Pitch,view.Confidence,view.Radius,
    x=view.Star.X,y=view.Star.Y,ms=pulse?.Duration,sx=pulse?.Stick.X,sy=pulse?.Stick.Y}));
