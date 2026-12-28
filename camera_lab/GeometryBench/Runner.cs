using Android.Content;
using Android.Net;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using PSPen.Core;

namespace PSPen.Replay;

[BroadcastReceiver(Name = "com.zer0dayxt.pspen.geometrybench.Runner", Exported = true, Permission = "android.permission.DUMP")]
public sealed class Runner : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        var pending = GoAsync();
        Task.Run(() =>
        {
            try { Run(); }
            catch (Exception ex) { Android.Util.Log.Error("GeometryBench", ex.ToString()); }
            finally { pending?.Finish(); }
        });
    }

    static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var socket = new LocalSocket();
        socket.Connect(new LocalSocketAddress("pspen.geometry3.replay", LocalSocketAddress.Namespace.Abstract));
        socket.SoTimeout = 7000;
        using var data = new ZLibStream(socket.InputStream!, CompressionMode.Decompress);
        using var reader = new BinaryReader(data);
        using var w = new StreamWriter(socket.OutputStream!, new UTF8Encoding(false)) { AutoFlush = true };
        int n = reader.ReadInt32();
        Vector2 tap = new(reader.ReadSingle(), reader.ReadSingle());
        float pitch = reader.ReadSingle();
        if (n is < 1 or > 16 || !(tap.Length() < 1800) || !(pitch >= .32f && pitch <= .99f))
            throw new InvalidDataException();
        const int area = 960 * 600;
        var frames = new (byte[] low, byte[] high)[n];
        for (int i = 0; i < n; i++)
        {
            frames[i] = (new byte[area*4], new byte[area*16]);
            data.ReadExactly(frames[i].low);
            data.ReadExactly(frames[i].high);
        }
        var original = new byte[area];
        var detail = new DetailFrame();
        var copy = new byte[4*area];
        // First pass for both is warm-up. Alternate the order throughout.
        for (int pass = 0; pass < 6; pass++)
        {
            bool g3 = pass is 1 or 2 or 5;
            SpatialTracker? tracker = null;
            GeometryTwo.SpatialTracker? old = null;
            for (int i = 0; i < n; i++)
            {
                var (low, high) = frames[i];
                long start = Stopwatch.GetTimestamp();
                double grayMs;
                float confidence;
                int support, fine = 0;
                bool fleet = false;
                Vector2 target;
                if (g3)
                {
                    fleet = FleetPanel.Visible(MemoryMarshal.Cast<byte, int>(high), 1920, 2, true);
                    detail.Read(high, 1920*4);
                    grayMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    tracker ??= new(detail.Gray, tap, pitch, fine: detail.Fine);
                    var sample = tracker.Observe(detail.Gray, detail.Fine);
                    confidence = sample.Confidence;
                    support = sample.Features.Length;
                    fine = sample.FineMatches;
                    target = sample.Target;
                }
                else
                {
                    low.CopyTo(copy, 0);
                    GeometryTwo.SpatialTracker.Gray(copy, 960*4, original);
                    grayMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    old ??= new(original, tap, pitch);
                    var sample = old.Observe(original);
                    confidence = sample.Confidence;
                    support = sample.Features.Length;
                    target = sample.Target;
                }
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (pass >= 2)
                    w.WriteLine($"{pass/2},{(g3 ? "G3" : "G2")},{i},{grayMs:F3},{elapsed:F3},{target.X:F3},{target.Y:F3},{confidence:F3},{support},{fine},{(fleet ? 1 : 0)}");
            }
        }
        w.WriteLine("end");
    }
}
