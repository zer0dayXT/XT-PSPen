# Geometry 3 paired tablet measurements

## Result

On the Samsung SM-X930, the new tracking path processed a frame about 35% faster at the median. The replay shows no clear improvement in spatial accuracy. The error differences are small and the mean and worst error increased slightly. No new learning model was active.

| [Tablet replay](tablet.csv) | Geometry 2 | Geometry 3 |
|---|---:|---:|
| Input in pixels | 960 × 600 | 1920 × 1200 |
| Median frame preparation | 2.64 ms | 1.23 ms |
| Median total CPU path, elapsed | 4.93 ms | 3.21 ms |
| 95th percentile | 15.08 ms | 9.99 ms |
| Slowest frame | 37.20 ms | 11.75 ms |
| Under 16.67 ms | 286 / 294 | 294 / 294 |
| Reference endpoints within 10 display pixels | 13 / 13 | 13 / 13 |
| Median endpoint error | 1.40 px | 1.29 px |
| Mean endpoint error | 2.48 px | 2.51 px |
| Worst endpoint error | 7.50 px | 7.61 px |

### What this measures

The Android benchmark loads both C# trackers into the same ARM64 process. It reads the Geometry 2 tracker from tag `geometry-2` and uses the current Geometry 3 core. It does not open a controller or send game inputs.

The source is the steep Uranus sequence from the supplied PS5 Pro 3840 × 2160 recording ending in `085437.webm`. The two builds receive the same 13 short overlapping windows from [the earlier comparison](../geometry2/equal-pitch.csv), starting pitch 0.35. The host measures the planet center from its limb in the two original endpoint frames and hides the entire path from both trackers. This tests how a point can be carried using its surroundings. The reference itself has fitting and sampling uncertainty. Both resolutions start from the same 1920 × 1200 render. The lower resolution uses a second area filter, so compare builds within this experiment.

Each window gets one warm-up per tracker. Timed runs alternate G3/G2 and G2/G3. There are 147 frame positions across windows and 294 timed samples per build. Count each window only once for accuracy. Endpoint sign and distance use display pixels relative to the center of the 2960 × 1848 tablet. The evaluator requires confidence of at least 0.48 and seven supporting features.

The stopwatch includes frame preparation, masking, tracker setup on the first frame and motion estimation. Geometry 2 includes a memory copy to approximate its managed input buffer. Geometry 3 reads in place, checks for a ship panel and refines well-supported tracks at higher resolution. It accepted fine matches on 230 of 294 frames. The refined result feeds steering and display while the coarse keyframe path keeps its original correspondence search. The benchmark excludes decoding, USB transfer, projection, UI scheduling, game input and camera braking. All frame data stays in memory.

### Live check

During the first 0.48 gameplay session, the tablet confirmed direct 1920 × 1200 buffers and automatic civilian panel detection. The seven one-second reports with tracking active at the reporting instant ranged from 55 to 60 FPS with a median of 57. The preceding Geometry 2 session had a median of 58 in 169 such reports. These are different runs. There were 342 timed observations across all reports in the 0.48 session. Mean age from the frame timestamp to completed analysis was about 8.3 ms and one exceeded 16 ms. This excludes main-thread dispatch and streaming delay. The capture rate still varies.

For logged steering updates on the main thread, median frame age was 14 ms in Geometry 2 and 15 ms in Geometry 3. The 95th percentiles were 29 and 20 ms respectively. The samples differ in size (1,155 and 55), scene and input. Faster replay processing does not establish lower live median latency.

Three steep map moves stopped with no progress and a fourth lost map mode. None demonstrated a verified game landing. In 0.48 a ship tap pressed Cross at the existing reticle. In 0.49 PSPen waits 240 ms for a possible double tap and then tracks the original point like a map tap. A ship destination requires a confirmed landing and an active selection. Live masks the command panel. This needs a separate gameplay test.

## Reproduce

From the repository root, use .NET 11 with the Android workload, a connected ARM64 tablet, adb on PATH, Python with PyAV, OpenCV and NumPy, and the original recording under `PS5/`. Set `ANDROID_SERIAL` if more than one device is attached. The replay app has its own temporary package. Run these commands in PowerShell.

```powershell
$dir = "artifacts/geometry3/base"
New-Item -ItemType Directory -Force $dir | Out-Null
foreach ($f in "LiveGeometry","SpatialTracker","OrbitFlow") {
    git show "geometry-2:PSPen.Core/$f.cs" |
        ForEach-Object { $_.Replace("namespace PSPen.Core;", "namespace GeometryTwo;") } |
        Set-Content -Encoding utf8 "$dir/$f.cs"
    if ($LASTEXITCODE) { throw "Cannot extract Geometry 2" }
}
dotnet build camera_lab/GeometryBench -c Release
if ($LASTEXITCODE) { throw "Build failed" }
adb install -r --no-incremental camera_lab/GeometryBench/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen.geometrybench-Signed.apk
if ($LASTEXITCODE) { throw "Install failed" }
try {
    python camera_lab/geometry3_bench.py | Set-Content -Encoding ascii artifacts/geometry3/replay.csv
    if ($LASTEXITCODE) { throw "Replay failed" }
} finally {
    adb uninstall com.zer0dayxt.pspen.geometrybench
}
```

The optional `--hud` check reads a single screenshot into memory with PXPlay focused. Use only with the player's approval. For gameplay wait for **Map auto** and **Fleet ✓**. From 0.50, look for `Fleet tap Move`, `Live tap` and `Map arrived` without automatic Cross. Only a separate confirmation at the original point or the center should send X. A cancelled order should never send Cross. A quick double tap should log only Circle.
