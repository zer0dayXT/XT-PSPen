# Geometry 10 · shadow comparisons

Geometry 10 descends from Geometry 7 at `062ed9b`. Geometry 9 is saved at `5d2089b`. There is no Timed only output path. Live uses the Geometry 7 tracker, stick decisions and selection gates.

## Zoom reference for 0.57, superseded in 0.58

See the [PS5b analysis and physical pulse tests](zoom.md) for the current calibration. The following records the original baseline.

The player confirmed the fully zoomed-out PS5 Pro view while Geometry 9 still reported 70%. Between the last 100% reading and pause, the 46 recorded contacts totaled 1,222 ms L2 and 314 ms R2. The net 908 ms explains a drop of roughly 30 points with the former 3,000 ms range. The 100% starting value came from the dial. Reversals, endpoint saturation, trigger latency and any missed commands add uncertainty. This measures delivered contact time, not optical magnification. Zoom in uses the same provisional range until a reverse sweep is measured.

On first upgrade, replace each default 3,000 ms range on Pro assignment profiles, clear the old scale slope and synchronize the active migrated profile with the confirmed minimum. Keep custom ranges. Later launches retain the saved position. At the default sensitivity a complete circle requests 227 ms. An interrupted gesture can deliver less. Check both endpoints in the game and compare the delivered R2 and L2 times separately. Changing zoom outside PSPen can desynchronize the estimate.

## Reading the comparison

Use `adb logcat -s PSPen:I`. Start **Live 2.0×** and share PXPlay only. Look for `active=G7 shadow=G8+G9`. Compare taps toward the same recognizable landmarks before and after a zoom, at moderate and steep tilt. Keep room to travel. Record actual misses separately from video estimates.

- Geometry 8 reuses the measured rings and motion samples with its own orbit library, zoom projection and a private copy of the servo learning state. `zoomCarry`, `scale`, `bridges` and `sparse` describe projected scale and recovery proposals. A zero scale means unknown. `g8HintPx` scores short projected positions against later strong frames up to the first different command. After `diverged=True` the proposed path is unobservable. No predicted point enters live feature matching.
- Geometry 9 proposes a fixed first stick and duration in `g9Stick` and `g9PlanMs`. The actual Geometry 7 path changes deflection. Its first pass duration `g7HoldMs` is measured on the decision clock. Comparing those durations cannot establish the hypothetical landing.
- For a paired check, replay the actual Geometry 7 command changes through the Geometry 9 speed prior and partial-stick rise and coast model. Compare both predicted release endpoints with the same settled visual point. `g7BrakePx` and `g9BrakePx` report mean prediction errors in display pixels. Weight by `brakePairs` across taps. Missing evidence is `na`. These scores depend on the tracker and cannot establish absolute tap accuracy.
- Save speed ratios only for a clean, visually aligned first pass with sufficient displacement and direction agreement. The separate `geometry10.shadow.speed.v1` table starts empty. It excludes Geometry 9 data indexed by the old dial. Reset Live learning clears both tables. Frames stay in memory.

## Verification

357 tests passed, including command equality at three poses, independent replay through a lost reference, rejection of interrupted settling, persisted speed memory and the 46-contact zoom replay. The Release build installed on the SM-X930 with 16 PXPlay controls, Zoom ≈1%, inMs=908 and outMs=908. Gameplay accuracy and the reverse sweep remain for the player to check.
