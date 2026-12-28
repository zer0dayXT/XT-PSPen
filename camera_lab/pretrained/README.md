# XFeat and ALIKE-T against Sharpshooter

## What ran on the tablet

The replay app has its own package, `com.zer0dayxt.pspen.lab`. The .NET 11 release build links the same `PSPen.Core` sources as tag `Sharpshooter` at `f57f2d7`. It runs the production `SpatialTracker.Observe` path including the built-in orbit fallback. The probe has no screen capture or input injection permissions. Its test receiver requires Android's DUMP permission. ADB supplies model weights and frames over a temporary local reverse socket. No pretrained weights are included in Git or the APK.

The device was a physical Samsung SM-X930 with MediaTek MT6991, Android 17 and a 2960 × 1848 display, running PXPlay in landscape on the paused PS5 Pro Sol map. The original controller remained paused. The laptop issued calibrated left-stick pulses, collected H.264 frames at 1280 × 800 and prepared the same 960 × 600 RGBA clip for each method. Video, reference screenshots, intermediate tensors and the Perfetto trace stayed in memory. All correspondence estimation, matching, perspective fitting and tracker timing ran on the tablet. Only numeric summaries and per-frame metrics were retained.

Each neural method takes a 640 × 384 crop at (96, 88) in tracker coordinates inside most of the production field. The methods share the HUD exclusion mask and final plane-fit code. They independently match their first image to the current image. No method receives another tracker's features, predicted motion, held-out displacement or stick command. The source tap remains a coordinate on the map plane. Up to 500 descriptors are paired by mutual nearest cosine similarity above 0.7. Moving consensus seeds the perspective-aware fit. The validity gate requires at least seven supporting points and confidence of 0.48. This compares two specific sparse tracking implementations. It does not characterize all resolutions, matching algorithms or parameter choices.

* [XFeat](https://github.com/verlab/accelerated_features/tree/e92685f57f8318b18725c5c8c0bd28c7fe188d9a) uses the pretrained sparse inference path. The graph includes its scale fusion, reliability and 65-channel keypoint heads. The first unfolded 1 × 1 operation is an equivalent stride-8 convolution. C# handles instance normalization, softmax, 5 × 5 suppression at 0.05, reliability ranking, bicubic descriptor sampling and matching. The optional fine matcher is unused.
* [ALIKE-T](https://github.com/Shiaoming/ALIKE/tree/4e61fc77e75fb1cb3e7447d0a21f854cc61a0d32) runs its four residual and convolutional stages and scale projections. The final linear 1 × 1 head commutes with bilinear resizing. C# projects one score channel at each scale, interpolates, sums and applies the sigmoid. It computes the 64 descriptor channels only at integer peaks after 5 × 5 suppression with a 0.001 floor. This avoids materializing a full-resolution 65-channel tensor. The optional subpixel detector is off.

### Hardware evidence

[The NNAPI graph](../NeuralProbe/FeatureGraph.cs) checked every operation on a single explicitly selected driver and compiled only for that device. The paired trials used `mtk-mdla_shim` with relaxed float precision. [Sample checks](parity.csv) compared 1,024 values per returned tensor from the tablet with the pinned PyTorch models on the same paused map frame. The largest relative L2 error among the tensors was 0.2423% for XFeat and 0.0933% for ALIKE-T. The CPU reference stayed below 0.0003%. The alternate `mtk-neuron_shim` returned the same sampled errors. These checks cover model conversion through the graph outputs. The downstream C# matchers are evaluated through measured tracking errors.

[Perfetto interrupt counts](interrupts.csv) on the same image, with 5.2 seconds per interval, independently support hardware dispatch. Each MDLA series produced 10 `apu_ipi` interrupts for 8 inferences and 26 for 24 inferences. Idle, Sharpshooter and both CPU reference intervals had zero. The [stationary timings](stationary.csv) also show hardware durations returned by the driver. Vendor per-core command tracepoints were unavailable. The combination of driver selection, hardware timing, workload scaling and negative controls supports actual MediaTek accelerator use for the neural graphs. It cannot provide a utilization percentage, individual core assignments or an energy measurement.

### Reading the results

The [camera reference](references.csv) is the blue planet centroid measured independently on full-resolution screenshots before and after each camera pulse. The full path was hidden behind a single stationary rectangle throughout the clip. This prevents a tracker from using the reference as a landmark. The input dispatcher measured actual hold time at the [verified 16% deflection](../test5/precision.csv). The methods rotated order between clips. Each comparison reused the same RAM frames, target and pitch parameter.

* `sol` uses arbitrary targets at horizontal offsets up to 460 px and vertical offsets up to 380 px. Projected reference endpoints use the prior wide-view Sol gradient 0.000393 and axis ratio 0.766. A fresh centered-ring fit failed the quality gate. Changing the assumed gradient by ±0.00005 changed predicted endpoints by up to 5.56 px. Small differences in this sweep are inconclusive.
* `direct` uses the original coordinate of the hidden planet as the target and its measured final coordinate as ground truth. The reference calculation needs no gradient. The trackers still use the same wide-view pitch estimate. This sweep avoids extrapolating across the field but is confined to the region traversed by that planet. Compression, temporal sampling, centroid segmentation and subpixel rounding still contribute to the measured error.
* `rings` uses [generated frames](../geometry_check.py) at four pitches with known empty coordinates, partial orbit arcs, a stationary background and two blank frames. These are stress tests, separate from gameplay measurements.

The [raw numeric timings](samples.csv) start with a complete RGBA frame in tablet RAM. They include masking, preprocessing, any NNAPI call, descriptor processing, matching and the geometric estimate. They exclude capture, USB transport, graph compilation, the initial frame of each clip, logging and any camera response. The hardware column is a subset of the network wall time, which is a subset of the tracker total. Replay did not drop frames on deadline. These numbers measure processing cost and tracker displacement error after pans. Measuring final S Pen landing accuracy and braking latency would require a live closed-loop trial.

## Reproduction

Use an isolated Python environment and [these dependencies](requirements.txt). Obtain the four upstream files under `artifacts/keysbench` with the exact names below. Review the pinned upstream code before running parity checks, which load the two model definitions. The [exporter](../pretrained_export.py) and [parity tool](../key_replay.py) check SHA-256 digests before loading. Run from the repository root with `ADB` and `ANDROID_SERIAL` pointing to the verified tablet and `PSPEN_LAB_DATA` set to a fresh ignored directory. The lab records append-only CSV rows.

```powershell
$xf = "https://raw.githubusercontent.com/verlab/accelerated_features/e92685f57f8318b18725c5c8c0bd28c7fe188d9a"
$al = "https://raw.githubusercontent.com/Shiaoming/ALIKE/4e61fc77e75fb1cb3e7447d0a21f854cc61a0d32"
New-Item -ItemType Directory -Force artifacts/keysbench
Invoke-WebRequest "$xf/modules/model.py" -OutFile artifacts/keysbench/model.py
Invoke-WebRequest "$xf/weights/xfeat.pt" -OutFile artifacts/keysbench/xfeat.pt
Invoke-WebRequest "$al/alnet.py" -OutFile artifacts/keysbench/alnet.py
Invoke-WebRequest "$al/models/alike-t.pth" -OutFile artifacts/keysbench/alike-t.pth
python camera_lab/pretrained_export.py
dotnet build camera_lab/NeuralProbe -c Release
adb install --no-incremental -r camera_lab/NeuralProbe/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen.lab-Signed.apk
python camera_lab/key_replay.py
python camera_lab/key_trace.py
python camera_lab/key_trials.py
```

The first two tablet checks require a paused map, visible reticle and paused PSPen. Neither sends game inputs. The plain trials command generates its own frames.

Only use `--pan` for authorized real camera moves. Verify the controller layout, map focus, paused game, paused PSPen, unobstructed reference, room to pan and a matching preflight `precision.csv` in the output directory first. Stay in the calibrated wide Sol view. Stop if the scene or layout changes.

```powershell
python camera_lab/key_trials.py --pan 225 45 315 135 0 180 270 90
python camera_lab/key_trials.py --direct --pan 0 180 270 90 225 45 315 135
python camera_lab/key_report.py $env:PSPEN_LAB_DATA
```

Run `python camera_lab/key_report.py` without an argument to validate and summarize the committed measurements offline.
