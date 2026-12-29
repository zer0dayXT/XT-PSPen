using System.Globalization;
using System.Numerics;
using PSPen.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--response"])
{
    Console.WriteLine("clip,ms,model_distance_px,model_speed_px_s,model_acceleration_px_s2");
    foreach (var (clip, pitch, zoom) in new[] { ("104609", .985f, 1), ("104811", .985f, 100),
        ("104919", .34f, 1), ("105953", .34f, 100) })
    {
        double cruise = SolResponse.Cruise(pitch, zoom) * pitch;
        double before = 0, speed = 0;
        for (int ms = 0; ms <= 300; ms++)
        {
            double distance = cruise * SolResponse.TravelMs(ms, 1) / 1000;
            double next = 1000 * (distance - before);
            Console.WriteLine($"{clip},{ms},{distance:F3},{next:F2},{1000*(next-speed):F1}");
            before = distance;
            speed = next;
        }
    }
    return;
}
bool servoReplay = args.Contains("--servo");
var root = args.FirstOrDefault(arg => arg != "--servo") ?? "artifacts/sweeps";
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
        if (servoReplay)
        {
            if (ReplayServo(track.Key.Clip, track.Key.Pass, a, i) is { } pair) errors.Add(pair);
            continue;
        }
        float V(int n) => (a[n].Y - a[n-3].Y) / (float)(a[n].Time - a[n-3].Time);
        float speed = float.Lerp(float.Lerp(V(i-6), V(i-3), .72f), V(i), .72f);
        float dt = (float)(a[i+5].Time - a[i].Time);
        var point = new Vector2(0, a[i].Y);
        var step = new Vector2(0, speed * dt);
        float k = a[i].K;
        float Error(Vector2 travel) => Math.Abs(a[i+5].Y - LiveGeometry.Predict(point, travel, k).Y);
        var forecast = new VerticalForecast();
        for (int j = i - 9; j <= i; j += 3)
            forecast.Observe(a[j].Ms, a[j].Y, a[j].K, speed);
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

// Exercise the actual Live timing, filter initialization and safety checks.
// Prime acquisition with two stationary frames. No stick output is applied.
// Pair the forecasts on the first possible plane update, before they can
// diverge in their steering decisions. This is not a release simulation.
static Forecast? ReplayServo(string clip, int pass, Sample[] rows, int end)
{
    var first = rows[end - 9];
    var future = rows[end + 5];
    int age = (int)(future.Ms - rows[end].Ms) - 77;
    if (age < 0 || first.Y * (rows[end].Y - first.Y) >= 0) return null;
    var servo = new SpatialServo(LiveGeometry.Pitch(first.K), 200);
    var features = new Vector2[25];
    SpatialSample Point(Sample s) => new(new(0, s.Y), features, .95f, 0, 1, 0) { Gradient = s.K };
    servo.Update(Point(first), first.Ms - 32, age);
    servo.Update(Point(first), first.Ms - 16, age);
    for (int j = end - 9; j < end; j++)
        if (servo.Update(Point(rows[j]), rows[j].Ms, age).Phase != DrivePhase.Steer) return null;
    var drive = servo.Update(Point(rows[end]), rows[end].Ms, age);
    if (drive.Phase is not (DrivePhase.Steer or DrivePhase.Settle)) return null;
    float speed = (rows[end].Y - first.Y) * 1000 / (rows[end].Ms - first.Ms);
    return new(clip, pass, servo.UsingPlaneSpeed, Math.Abs(speed) <= 850 && speed * rows[end].Y < 0,
        Math.Abs(future.Y - servo.BaselineStopY), Math.Abs(future.Y - drive.Stop.Y));
}

readonly record struct Sample(int Frame, double Time, float Y, float K)
{
    public long Ms => (long)Math.Round(Time * 1000);
}
readonly record struct Forecast(string Clip, int Pass, bool Adjusted, bool SlowApproach, float Old, float New);
