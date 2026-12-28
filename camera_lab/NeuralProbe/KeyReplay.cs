using Android.Net;
using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using PSPen.Core;
using static NeuralProbe.Accelerator.FeatureGraph;

namespace NeuralProbe;

internal static class KeyReplay
{
    static void Prepare(Accelerator.FeatureGraph net, byte[] rgba)
    {
        float[] dst = net.Input;
        double sum = 0, sq = 0;
        int j = 0;
        for (int y=Y;y<Y+H;y++)
            for (int x=X;x<X+W;x++)
            {
                int i = (y*SpatialTracker.Width+x)*4;
                if (net.XFeat)
                {
                    float v = (rgba[i]+rgba[i+1]+rgba[i+2])/765f;
                    sum += v;
                    sq += v*v;
                    dst[j++] = v;
                }
                else for (int c=0;c<3;c++) dst[j++] = rgba[i+c]/255f;
            }
        if (!net.XFeat) return;
        float mean = (float)(sum/j);
        float scale = (float)(1/Math.Sqrt(sq/j-(sum/j)*(sum/j)+1e-5));
        for (int i=0;i<j;i++) dst[i] = (dst[i]-mean)*scale;
    }

    internal static void Run(string mode)
    {
        var parts = mode.Split('-');
        if (parts.Length != 2 || parts[0] is not ("xfeat" or "alike" or "sharp") ||
            parts[1] is not ("mdla" or "neuron" or "reference")) throw new ArgumentException("Model / driver");
        using var socket = new LocalSocket();
        socket.Connect(new LocalSocketAddress("pspen.lab.replay", LocalSocketAddress.Namespace.Abstract));
        socket.SoTimeout = 15000;
        using var reader = new BinaryReader(socket.InputStream!);
        using var writer = new StreamWriter(socket.OutputStream!, new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            bool compressed = reader.ReadInt32() switch
            {
                0x37505350 => false,
                0x38505350 => true,
                _ => throw new InvalidDataException("Replay signature")
            };
            int count = reader.ReadInt32();
            var tap = new Vector2(reader.ReadSingle(),reader.ReadSingle());
            float pitch = reader.ReadSingle();
            bool repeat = reader.ReadBoolean(), verify = reader.ReadBoolean();
            if (count is < 1 or > 120 || !(tap.Length()<2000) || !(pitch >= .32f && pitch <= .94f))
                throw new InvalidDataException("Invalid dimensions");
            var device = Accelerator.Devices().Single(d => d.Name.Contains(parts[1],StringComparison.Ordinal));
            using var net = parts[0]=="sharp" ? null : new Accelerator.FeatureGraph(device,reader,parts[0]=="xfeat");
            writer.WriteLine("ready,"+(net == null ? "cpu" : device.Name));
            var rgba = new byte[SpatialTracker.Width*SpatialTracker.Height*4];
            var gray = new byte[rgba.Length/4];
            SpatialTracker? baseline = null;
            var matcher = net == null ? null : new KeyMatcher(net,tap,pitch);
            for (int i=0;i<count;i++)
            {
                if (i==0 || !repeat)
                {
                    if (compressed)
                    {
                        int size = reader.ReadInt32();
                        if (size<=0 || size>rgba.Length+4096) throw new InvalidDataException("Compressed frame size");
                        using var data = new MemoryStream(reader.ReadBytes(size),false);
                        using var unpack = new ZLibStream(data,CompressionMode.Decompress);
                        unpack.ReadExactly(rgba);
                        if (unpack.ReadByte()!=-1) throw new InvalidDataException("Frame overflow");
                    }
                    else reader.BaseStream.ReadExactly(rgba);
                }
                double hw = 0, wall = 0;
                float[][]? samples = null;
                long start = Stopwatch.GetTimestamp();
                SpatialTracker.Gray(rgba,SpatialTracker.Width*4,gray);
                SpatialSample s;
                if (net == null)
                {
                    baseline ??= new(gray,tap,pitch);
                    s = baseline.Observe(gray);
                }
                else
                {
                    Prepare(net,rgba);
                    long t = Stopwatch.GetTimestamp();
                    hw = net.Compute();
                    wall = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    // XFeat's score and descriptor normalization reuses these buffers.
                    if (verify && i==0)
                        samples = net.Results.Select(a => Enumerable.Range(0,1024).Select(k=>a[k*65537%a.Length]).ToArray()).ToArray();
                    s = matcher!.Observe(gray);
                }
                double total = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                writer.WriteLine($"frame,{i},{total:F4},{wall:F4},{hw:F4},{s.Target.X:F3},{s.Target.Y:F3},{s.Confidence:F4},{s.Features.Length},{matcher?.Count ?? baseline!.Count}");
                if (samples!=null)
                    foreach (var a in samples) writer.WriteLine("samples,"+string.Join(",",a));
            }
            writer.WriteLine("done");
        }
        catch (Exception ex) { writer.WriteLine("error,"+ex.Message); throw; }
    }
}
