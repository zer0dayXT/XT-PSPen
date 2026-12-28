using Android.Content;
using System.Diagnostics;
using System.Globalization;
namespace NeuralProbe;

[BroadcastReceiver(Name = "com.zer0dayxt.pspen.lab.Runner", Exported = true, Permission = "android.permission.DUMP")]
public sealed class Runner : BroadcastReceiver
{
    string mode = "";
    public override void OnReceive(Context? context, Intent? intent)
    {
        mode = intent?.GetStringExtra("mode") ?? "";
        var pending = GoAsync();
        Task.Run(() =>
        {
            try { Run(); }
            catch (Exception ex) { Note(ex.ToString()); }
            finally { Note("Finished"); pending?.Finish(); }
        });
    }

    void Note(string line)
    {
        Android.Util.Log.Info("PSPenLab", line);
    }

    void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (mode.StartsWith("keys-", StringComparison.Ordinal))
        {
            KeyReplay.Run(mode[5..]);
            return;
        }
        if (mode.StartsWith("frames-", StringComparison.Ordinal))
        {
            Replay.Run(mode[7..]);
            return;
        }
        foreach (var device in Accelerator.Devices())
        {
            Note($"{device.Name} type={device.Type} level={device.Level}");
            if (mode.Length > 0 && !device.Name.Contains(mode, StringComparison.Ordinal)) continue;
            try { Bench(device); }
            catch (Exception ex) { Note(ex.Message); }
        }
    }

    void Bench(Accelerator.Device device)
    {
        const int rows = 1024, width = 64, hidden = 32, outputs = 16;
        var random = new Random(4);
        float[] Data(int n) => Enumerable.Range(0,n).Select(_ => random.NextSingle() * .2f - .1f).ToArray();
        var input = Data(rows * width);
        var w1 = Data(hidden * width);
        var w2 = Data(outputs * hidden);
        var output = new float[rows * outputs];
        using var net = new Accelerator(device, rows, width, (w1, new float[hidden]), (w2, new float[outputs]));
        var hw = new List<double>();
        var wall = new List<double>();
        for (int i = -5; i < (mode.Length > 0 ? 500 : 50); i++)
        {
            long t = Stopwatch.GetTimestamp();
            double elapsed = net.Run(input, output);
            if (i < 0) continue;
            wall.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
            hw.Add(elapsed);
        }
        float error = 0;
        for (int i = 0; i < outputs; i++)
        {
            float expected = 0;
            for (int j = 0; j < hidden; j++)
            {
                float sum = 0;
                for (int k = 0; k < width; k++) sum += w1[j * width + k] * input[k];
                expected += Math.Max(0, sum) * w2[i * hidden + j];
            }
            error = Math.Max(error, Math.Abs(expected - output[i]));
        }
        wall.Sort(); hw.Sort();
        Note($"{device.Name} N={wall.Count} median={wall[wall.Count/2]:F4} p95={wall[wall.Count*95/100]:F4} hardware={hw[hw.Count/2]:F4} max_error={error:G4}");
    }
}
