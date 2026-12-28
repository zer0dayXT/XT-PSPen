# Sharpshooter and the MediaTek NPU

**Keep Sharpshooter for gameplay.** The experimental network ran on the tablet's accelerator. It added latency without a repeatable reduction in endpoint error. All experiments live in a separate package, `com.zer0dayxt.pspen.lab`. It has no controller or screen capture permissions. The production Android and Core sources are unchanged from tag `Sharpshooter` at `f57f2d7`. The installed APK matched the archive with SHA-256 `DF0111C0264D6ED783A178CA548E0982E64E756CC99D32347B0E6025F7CD20DF`.

## Verification on the SM-X930

The tablet reported Android API 37 and MediaTek MT6991. The [C# probe](../NeuralProbe/Accelerator.cs) checks operation support, explicitly selects one device and requests hardware timings. This excludes Android's automatic CPU fallback when selecting an accelerator. [Android NNAPI device selection](https://developer.android.com/ndk/guides/neuralnetworks)

The Android execution plan reported successful compilation on `mtk-mdla_shim` and `mtk-neuron_shim`. The vendor service logged NeuronAdapter 8.1.6. Both are type 4 accelerators. The DSP rejected the dense network. The CPU control used only `nnapi-reference`. The fully connected layers accept float input with relaxed precision. In the initial deterministic two-layer check, the maximum absolute difference from a C# reference on the first output row was 0.00000713 or less.

[Perfetto interrupt counts](interrupts.csv) give an independent hardware check. The same real map frame was held in RAM for the series. Only the driver and number of passes changed. The 36-call Neuron test also recorded 38 APU interrupts.

| Sparse network calls | MDLA hardware time in ms | MDLA apu_ipi interrupts | CPU apu_ipi interrupts |
| ---: | ---: | ---: | ---: |
| 12 | 16.66 | 14 | 0 |
| 36 | 25.20 | 38 | 0 |
| 72 | 39.60 | 74 | 0 |

Both idle controls recorded zero. The initial 4.2 s recording caught only 69 interrupts for 72 calls. The table uses the 8.5 s repeat for that pair. The counts are system-wide and include overhead. They track the load closely but cannot establish a percentage of NPU capacity, utilization of individual cores, or energy use. Private MDLA counters were unavailable. The table's hardware time excludes preprocessing, transfers, queueing, feature matching and steering. The CPU driver returned no hardware time.

NNAPI is deprecated. Google lists the MT6991 for LiteRT CompiledModel with MediaTek NeuroPilot, including on-device compilation. That is a candidate for a future runtime port. Only the NNAPI drivers were benchmarked here. [Android API status](https://developer.android.com/ndk/reference/group/neural-networks) · [LiteRT MediaTek support](https://developers.google.com/edge/litert/next/mediatek)

## What was measured

PXPlay was foreground on the physical tablet at 2960 × 1848 outside DeX. PSPen and Sol were paused. Each camera pan used a previously verified 16% left-stick vector, with actual hold duration measured on the Android input dispatcher. No game buttons were pressed. The USB host decoded 1280 × 800 video in RAM, resized to 960 × 600, and sent identical frames back to each on-device tracker. No frames were written to disk.

The target is a fixed coordinate on the map plane. An independently measured blue planet supplies displacement at a different location. A stationary rectangular mask hides that planet's entire path from all trackers. The reference transforms the original coordinate into the plane, adds the planet's movement, then projects back. This measures **tracking error after a pan**. No experiment here measures closed-loop S Pen landing accuracy, full streaming latency or battery life.

The [near view](near.csv) used the illuminated limb of Neptune and the steep-view calibration. The [wide view](wide.csv) used the isolated blue planet's centroid. The wide-view gradient of 0.000393 and axis ratio of 0.766 came from 49 inlying segments of a dashed ring with Sol near center. The fitted radius was about 660 display pixels. The fit assumes a centered star. An offset, tilted object or label changes the result. It cannot provide an absolute zoom percentage. The `k_sensitivity` column shows how much the inferred endpoint changes when the gradient varies by ±0.00005. It reached 6.4 px in the first wide sweep. Small differences between methods should be treated cautiously.

## Paired replay results

Each [matched run](matched.csv) used the same eight directions and 323 frames for three alternatives. Times below are medians across the eight per-pan medians. Error uses the final estimate of each pan in full display pixels. The timer excludes USB transport, initial model compilation, the first frame and the separate start-frame pose fit. Fusion times sum component times and exclude the small cost of blending and logging.

| Method | Endpoints available | Median error | Mean error | Worst error | Processing ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Sharpshooter video with existing fallback | 8/8 | 4.71 | 5.02 | 11.17 | 2.06 |
| Raw orbit alone | 3/8 | 1.17 | 4.32 | 10.70 | — |
| Sparse MDLA-assisted feature matching | 8/8 | 5.05 | 5.04 | 10.88 | 3.63 |
| Sparse MDLA-assisted orbit alone | 3/8 | 1.18 | 4.34 | 10.74 | — |
| Sparse MDLA fusion | 8/8 | 4.80 | 5.02 | 11.07 | 6.31 |
| Sparse CPU fusion | 8/8 | 4.80 | 5.02 | 11.06 | 7.85 |
| Dense MDLA fusion | 8/8 | 4.68 | 5.08 | 11.37 | 13.69 |

Orbit-only errors exclude five abstentions. A single arc constrains displacement along the given pan and cannot certify sideways alignment. Those three supported cases are easier than the whole set. The sparse network made one inference per frame. Dense inference typically needed four. The sparse MDLA fusion median of per-pan 95th percentiles was 15.02 ms versus 12.06 ms on CPU. The median gain does not guarantee steadier frame times. Each clip ran sparse MDLA first, then sparse CPU and dense MDLA. Warm-up, temperature and frequency changes were uncontrolled.

The earlier wide sweep also contained 323 frames. Its mean error was 5.50 px for the original tracker and 5.55 px for dense MDLA fusion. A single close upward pan improved from 0.84 to 0.76 px, well inside the 1.76 px gradient sensitivity. The sparse fusion won four of eight comparisons on the matched sweep.

## How the models work

- [Patch training](../train_patches.py) used 64,000 generated 8 × 8 patches with noise, crossings, faint ridges, partial gaps and point features. A 64 → 64 → 48 → 32 network outputs two 4 × 4 maps for restored detail and orbit evidence. Training reached the 90-epoch cap. On 6,000 separately generated patches the orbit threshold gave 63.6% precision, 71.3% recall and 33.0% recall inside gaps. These are synthetic metrics. A predicted arc is too uncertain to authorize movement.
- [Sparse processing](../NeuralProbe/PatchNet.cs) selects at most one patch in each of 1,024 tiles, preserving the existing strong landmarks. The dense variant reconstructs image detail across the map. Both reuse Sharpshooter's feature matching, inverse projection and original keyframe correction on the response maps. This is neural image processing followed by geometric matching. There is no object selection or learned end-to-end optical flow.
- [Fusion](../NeuralProbe/Fusion.cs) requires a valid original estimate, agreement, sufficient support and fresh data. The neural estimate contributes at most 33%. A contradictory orbit can veto a change. The neural layer cannot restart a lost move, promote confidence or change the original tap to a feature.
- [Synthetic checks](synthetic.csv) varied pitch, scale and contrast with partial rings and two blank frames per clip. All methods rejected the two blank frames and recovered support on the first subsequent frame. Both pose estimators returned the same four pitch and radius values. Overlaid banners obscured the real Sol disc and neither estimator gave a reliable automatic pose on the wide camera trials. The replays therefore used a measured pitch seed. There is no demonstrated gain in automatic pose or zoom estimation.
- [Two-frame relocalization](relocalization.csv) uses the original and final images only. [The matcher](../NeuralProbe/Relocalizer.cs) votes for a common displacement in the projected plane, rejects competing peaks, and verifies unique correspondences. Both raw and learned maps rejected identical frames, blackouts and a rotated scene. Learned features increased the real horizontal support counts from 41 and 43 to 63 and 65. Errors improved on two of four actual pans, with neural preprocessing costing 31–35 ms per pair. This experimental result never drives the stick.
- [Braking fit](braking.json) uses the ten synchronized [planet traces](../test5/motion.csv) and [stick edges](../test5/edges.csv) from Sol. The model learns a regularized residual over 77 ms of travel from deflection, direction, progress, duration, observed speed and acceleration up to release. Each opposite pair was held out together. Mean absolute coast error increased from 5.14 to 6.70 px. The 77 ms prior had already been estimated on these traces, so this is a screening comparison. Keep the existing timing until independent data supports changing it.

## Repeating the work

Run from the repository root with .NET 11 Android, ADB, and an isolated Python environment containing [the lab dependencies](requirements.txt). Set `ANDROID_SERIAL` to the verified SM-X930, `ADB` to the platform tool if needed, and `PSPEN_LAB_DATA` to a new ignored output directory. The controller does not need rebuilding.

```powershell
dotnet test PSPen.Tests -c Release
dotnet build camera_lab/NeuralProbe -c Release
adb install --no-incremental -r camera_lab/NeuralProbe/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen.lab-Signed.apk
python camera_lab/train_patches.py artifacts/patches.bin
python camera_lab/train_braking.py
python camera_lab/geometry_check.py
python camera_lab/check_relocalization.py
python camera_lab/neural_report.py
```

The following checks need the focused, paused map and paused PSPen. They use RAM frames and do not send game inputs.

```powershell
python camera_lab/ai_replay.py --drivers sparse-mdla sparse-reference mdla
python camera_lab/trace_accelerator.py idle sparse-mdla/12 sparse-reference/12 sparse-mdla/36 sparse-reference/36 sparse-mdla/72 sparse-reference/72 sparse-neuron/36 idle
```

Only use `--pan` with authorization for real camera moves. First verify input geometry and release on the consuming preflight surface, with a matching `precision.csv` in the output directory. Confirm a paused wide view, map focus, an identifiable blue planet away from the reticle, and a centered Sol reference when measuring geometry. Check the fit with `python camera_lab/geometry_check.py --centered`. The paired command was `python camera_lab/ai_replay.py --wide --pan 225 45 315 135 0 180 270 90 --drivers sparse-mdla sparse-reference mdla`. Do not reuse the wide calibration for other views. Missing or ambiguous references should end the run.
