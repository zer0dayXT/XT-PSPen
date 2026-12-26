# Test 4 · one continuous hold

The priority for 0.43 is **Sol on PS5 Pro**. The comparison recordings are from **Arrakis on PS5**. System, save, scene and console differ, so this experiment cannot attribute the difference to console hardware. The paused toolbar lets the player choose the dataset. PSPen does not read console identity from PXPlay.

![Measured axial travel during a hold](ramp.png)

## What the Pro recordings show

The SM-X930 streamed 1280 × 800 AVC frames over USB into RAM. The decoder kept every frame, with a median interval equivalent to 59 fps on Pro. The median effective sampling rate per Pro trace was 57 fps including gaps. The two rates describe video capture, not unique PS5 renders. The 38 Pro clips and 20 earlier PS5 clips produced 5,520 numeric samples. Video and screenshots were discarded after measurement. The visible stick edge and the star's movement were measured in the same stream.

The three longer horizontal Pro runs at wide zoom reached an estimated 3,635–3,958 plane px/s in 127–159 ms. The two closer horizontal tests at about 205 ms moved 527 and 545 display pixels. At 137 ms, the closer tests moved 304 and 299 px. After changing tilt, 138 and 139 ms moved 317 and 312 px. Vertical motion changed with projection. The camera appeared to move about 180 px at 117 ms in the first close view and 231 px at 123 ms in the more top-down view.

These observations support trying a shared Pro acceleration across the sampled zooms and pitches. They do not establish a universal physical constant. Short recordings often contain fewer than ten moving samples before the speed limit. Separate acceleration and speed estimates are unstable on these, especially with a missed frame. The wide Sol data also include measurements from moving fleet emblems while the Sun was obscured. Labels can rearrange. They are excluded from the app's landing check. Near Sol the independent OpenCV detector fits the bright stellar rim.

## Timing calculation

The input is a single 40% hold at a fixed heading. The planner converts the target offset into system-plane coordinates using the [Test 2 perspective fit](../README.md). It uses the stick angle calibration and estimates the direction-dependent speed from the length of the squared stick components. The Pro curve uses 27,500 plane px/s² and 3,800 plane px/s along an axis. The fitted scaling is specific to the tablet layout.

For acceleration a and limiting speed v the ramp ends after v/a seconds at distance v²/(2a). A target inside the ramp takes sqrt(2d/a) seconds. Beyond the ramp, time is d/v + v/(2a). A small empirical release adjustment accounts for continued visible travel. At Pro speed even 10 ms can change axial travel by about 38 px. USB timestamps, compression, input sampling and stream latency limit precision. The data cannot separate camera inertia from smoothing and video delay. Adding the entire visible delay to the hold would double count much of it.

The original PS5 measurements remain separate. Earlier axial acceleration estimates at two Arrakis tilts had medians near 978 and 977 plane px/s². The new steep-angle recordings gave about 820 and a steady axial speed around 570 plane px/s. Short moves retain the earlier endpoint corrections where measured.

## Pro validation

The laptop sent the C# prediction through ADB and measured the settled Sun against (1480, 924) on the 2960 × 1848 display. This bypasses S Pen recognition and Shizuku delivery. Each row has one hold. No automatic retries or Cross inputs were sent.

| Run | Start px | Sent ms | Miss px | Observation |
|---|---:|---:|---:|---|
| V1 | 97 | 75 | 15.5 | Closer zoom |
| V2 | 368 | 218 | 76.0 | Orbit lost, default ratio 0.76 at actual ratio near 0.90 |
| V3 | 400 | 159 | 29.8 | Detected ratio 0.90 |
| V4 | 239 | 133 | 27.1 | Detected ratio 0.91 |
| V5 | 351 | 153 | 35.0 | Shorter oblique hold, undershot |
| V6 | 272 | 118 | 3.3 | Shorter oblique hold |
| V7 | 276 | 140 | 18.8 | Final two-stage image filtering |

V1, V3 and V4 informed an adjustment of up to 8 ms for close oblique moves. V5–V7 are fresh targets. The small sample and different positions do not prove improvement. The final app uses a 1440 × 900 intermediate image before the 960 × 600 detector because single-pass scaling lost thin orbits. It keeps a valid pitch for five seconds if the disc disappears, never reusing an old center. The final Android frame check measured a 0.90 ratio twice and detected the reticle. Empty space, small planets, short moves near the 65 ms minimum, occlusions, galaxy view and other systems remain uncertain.

Earlier wide-view checks at Uranus and Saturn missed by roughly 60 and 45 px. Neptune and Sol were highlighted after timing adjustments, without independent center errors. The last four wide-view rows in landings.csv describe fleet references, not alignment errors for those objects.

## Data and reproduction

The [inputs](inputs.csv), [traces](timelines.csv) and [landings](landings.csv) join by ID. All 77 contacts released, with an absolute hold timing discrepancy up to 7 ms. Eight had no reliable endpoint. The trace arrays contain host-relative milliseconds, X, Y, radius, support, neutral rim score and deflected rim score. The Sol rows with radius zero track fleet labels. SolNear and SolTilt track the disc. See [fits](fits.csv) and [individual validation errors](validation.csv).

Run `python camera_lab/acceleration.py` with the lab requirements to regenerate the graph and fits offline. The script joins the historical and current data and fits a robust ramp with a free onset. The chart includes tracking noise and an isolated false match. Blank speed and rise values indicate insufficient steady travel. The old clips lack a stick timestamp. Their onset estimates are less precise.

For new camera commands follow the [physical tablet preflight](../README.md) with a fresh output directory. This run reused that verified layout and timing preflight. Confirm a paused Sol map with the reticle visible and PSPen paused. Build the Release Replay project. The following examples send real camera inputs and require an unobscured Sun in the close view.

```powershell
python camera_lab/sol.py SolNear --probe '[[140,0],[140,180]]'
python camera_lab/sol.py SolNear --validate new-position
```

The previous checkpoint implementation and its original lab runner remain on codex/pspen-test-3.
