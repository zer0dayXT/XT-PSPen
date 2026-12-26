using System.Numerics;
using System.Text.Json;
using PSPen.Core;
var pixels=new int[960*600];
Console.OpenStandardInput().ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
var state=SystemProjection.Detect(pixels);
if (state is not { } view) { Console.WriteLine("null"); return; }
var target=new Vector2(float.Parse(args[0])-1480,float.Parse(args[1])-924);
var pulse=view.Plan(target);
Console.WriteLine(JsonSerializer.Serialize(new {view.Pitch,view.Confidence,view.Radius,
    x=view.Star.X,y=view.Star.Y,ms=pulse?.Duration,sx=pulse?.Stick.X,sy=pulse?.Stick.Y}));
