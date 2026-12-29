using System.Globalization;
using System.Numerics;
using PSPen.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = args.Length == 1 ? args[0] : "artifacts/sweeps";
var tracks = File.ReadLines(Path.Combine(root, "observations.csv")).Skip(1)
    .Select(line => line.Split(','))
    .GroupBy(row => (Clip: row[0], Pass: int.Parse(row[1]), Track: int.Parse(row[2])));
var errors = new List<Forecast>();
foreach (var track in tracks)
{
    var a = track.Select(v => new Sample(int.Parse(v[3]), double.Parse(v[4]),
        float.Parse(v[5]), float.Parse(v[6]))).ToArray();
    // Three 3-frame velocity samples and a future 5-frame check, using
    // real timestamps. Preserve duplicate decoded frames. Never bridge a gap.
    for (int i = 9; i + 5 < a.Length; i++)
    {
        if (a[i+5].Frame - a[i-9].Frame != 14 || Math.Abs(a[i].Y - a[i-3].Y) <= 3) continue;
        float V(int n) => (a[n].Y - a[n-3].Y) / (float)(a[n].Time - a[n-3].Time);
        float speed = float.Lerp(float.Lerp(V(i-6), V(i-3), .72f), V(i), .72f);
        float dt = (float)(a[i+5].Time - a[i].Time);
        var point = new Vector2(0, a[i].Y);
        var step = new Vector2(0, speed * dt);
        float k = a[i].K;
        float Error(Vector2 travel) => Math.Abs(a[i+5].Y - LiveGeometry.Predict(point, travel, k).Y);
        var forecast = new VerticalForecast();
        for (int j = i - 9; j <= i; j += 3)
            forecast.Observe((long)Math.Round(a[j].Time * 1000), a[j].Y, a[j].K, speed);
        float planeSpeed = forecast.Speed ?? speed;
        var proposed = new Vector2(0, planeSpeed * dt);
        bool approach = speed * point.Y < 0 && Math.Abs(speed) <= 850;
        errors.Add(new(track.Key.Clip, track.Key.Pass, proposed != step, approach, Error(step), Error(proposed)));
    }
}

Console.WriteLine("clip,pass,subset,samples,median_old,median_new,mean_old,mean_new,p90_old,p90_new,improved,worse");
foreach (var group in errors.GroupBy(v => (v.Clip, v.Pass)))
    Summarize(group.Key.Clip, group.Key.Pass, group);
foreach (var clip in errors.GroupBy(v => v.Clip))
    Summarize(clip.Key, 0, clip);

void Summarize(string clip, int pass, IEnumerable<Forecast> rows)
{
    foreach (var subset in new[] { "all", "adjusted", "slow_approach" })
    {
        var series = rows.Where(r => subset switch
        {
            "adjusted" => r.Adjusted,
            "slow_approach" => r.SlowApproach,
            _ => true
        }).ToArray();
        if (series.Length == 0) continue;
        var old = series.Select(x => x.Old).Order().ToArray();
        var current = series.Select(x => x.New).Order().ToArray();
        string line = $"{clip},{pass},{subset},{series.Length}," +
            $"{Percentile(old,.5):F3},{Percentile(current,.5):F3},{old.Average():F3},{current.Average():F3}," +
            $"{Percentile(old,.9):F3},{Percentile(current,.9):F3}," +
            $"{series.Count(r => r.New < r.Old)},{series.Count(r => r.New > r.Old)}";
        Console.WriteLine(line);
    }
}

static double Percentile(float[] sorted, double p)
{
    double pos = p * (sorted.Length - 1);
    int index = (int)pos;
    return double.Lerp(sorted[index], sorted[(int)Math.Ceiling(pos)], pos - index);
}

readonly record struct Sample(int Frame, double Time, float Y, float K);
readonly record struct Forecast(string Clip, int Pass, bool Adjusted, bool SlowApproach, float Old, float New);
