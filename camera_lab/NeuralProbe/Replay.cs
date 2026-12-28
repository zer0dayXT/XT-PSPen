using Android.Net;
using PSPen.Core;
using System.Diagnostics;
using System.Numerics;
using System.Text;

namespace NeuralProbe;

internal static class Replay
{
    static double Ms(long t) => Stopwatch.GetElapsedTime(t).TotalMilliseconds;

    internal static void Run(string mode)
    {
        bool sparse = mode.StartsWith("sparse-", StringComparison.Ordinal);
        if (sparse) mode = mode[7..];
        if (mode is not ("mdla" or "neuron" or "reference")) throw new ArgumentException("Driver");
        var device = Accelerator.Devices().Single(d => d.Name.Contains(mode, StringComparison.Ordinal));
        using var socket = new LocalSocket();
        socket.Connect(new LocalSocketAddress("pspen.lab.replay", LocalSocketAddress.Namespace.Abstract));
        socket.SoTimeout = 8000;
        using var reader = new BinaryReader(socket.InputStream!);
        using var writer = new StreamWriter(socket.OutputStream!, new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            if (reader.ReadInt32() != 0x36505350) throw new InvalidDataException("Replay signature");
            using var net = new PatchNet(device, reader, sparse);
            var count = reader.ReadInt32();
            var tap = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            float pitch = reader.ReadSingle();
            if (count is < 2 or > 120 || !(tap.Length() < 2000) || !(pitch >= .32f && pitch <= .94f))
                throw new InvalidDataException("Invalid replay dimensions");
            const int size = SpatialTracker.Width * SpatialTracker.Height;
            var frame = new byte[size];
            var detail = new byte[size];
            var lines = new byte[size];
            var rgba = new byte[size*4];
            var pixels = new int[size];
            reader.BaseStream.ReadExactly(rgba);
            for (int j = 0; j < pixels.Length; j++)
                pixels[j] = rgba[j*4]<<16 | rgba[j*4+1]<<8 | rgba[j*4+2];
            SpatialTracker? original = null, learned = null;
            OrbitFlow? orbit = null, assisted = null;
            byte[] firstRaw = [], firstDetail = [];
            for (int i = 0; i < count; i++)
            {
                reader.BaseStream.ReadExactly(frame);
                long t = Stopwatch.GetTimestamp();
                net.Predict(frame, detail, lines);
                double netMs = Ms(t);
                if (i == 0)
                {
                    if (count == 2) { firstRaw = frame.ToArray(); firstDetail = detail.ToArray(); }
                    // Query projection separately from the identical RGB star
                    // and two alternative sources of ridge evidence.
                    var plain = SystemProjection.Detect(pixels, frame, true);
                    var enhanced = SystemProjection.Detect(pixels, lines, true);
                    writer.WriteLine($"pose,{plain?.Pitch ?? 0},{plain?.Radius ?? 0},{enhanced?.Pitch ?? 0},{enhanced?.Radius ?? 0}");
                }
                t = Stopwatch.GetTimestamp();
                original ??= new(frame,tap,pitch);
                var raw = original.Observe(frame);
                double rawMs = Ms(t);
                t = Stopwatch.GetTimestamp();
                learned ??= new(detail,tap,pitch);
                var neural = learned.Observe(detail);
                double aiMs = Ms(t);
                t = Stopwatch.GetTimestamp();
                orbit ??= new(frame,tap,original.Gradient);
                var arc = orbit.Measure(frame,raw.Keys);
                double arcMs = Ms(t);
                t = Stopwatch.GetTimestamp();
                assisted ??= new(lines,tap,original.Gradient);
                var line = assisted.Measure(lines,raw.Keys);
                double aidedMs = Ms(t);
                var fused = Fusion.Combine(raw,neural,line ?? arc,(int)Math.Ceiling(netMs+aiMs+rawMs+arcMs+aidedMs));
                static string Print(SpatialSample? s) => s == null ? "nan,nan,0,0,0" :
                    $"{s.Target.X:F3},{s.Target.Y:F3},{s.Confidence:F3},{s.Features.Length},{(s.Orbit ? 1 : 0)}";
                writer.WriteLine($"frame,{i},{rawMs:F3},{arcMs:F3},{netMs:F3},{net.HardwareMs:F3},{net.Calls},{aiMs:F3},{aidedMs:F3},"+
                    $"{Print(raw)},{Print(arc)},{Print(neural)},{Print(line)},{Print(fused)}");
                if (count == 2 && i == 1)
                {
                    float k = SystemProjection.Gradient(pitch);
                    t = Stopwatch.GetTimestamp();
                    var a = Relocalizer.Estimate(firstRaw,frame,tap,k);
                    double firstMs = Ms(t);
                    t = Stopwatch.GetTimestamp();
                    var b = Relocalizer.Estimate(firstDetail,detail,tap,k);
                    double secondMs = Ms(t);
                    writer.WriteLine($"relocalize,{firstMs:F3},{secondMs:F3},{Print(a)},{Print(b)}");
                }
            }
            writer.WriteLine("done");
        }
        catch (Exception ex)
        {
            writer.WriteLine("error,"+ex.Message);
            throw;
        }
    }
}
