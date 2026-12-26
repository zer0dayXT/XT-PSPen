# Test 2 · PXPlay system camera

The app starts from the 改善 tag. The Test 1 checkpoint is the annotated tag test-1 on codex/pspen-camera-lab. Test 2 uses separate measurements.

## What worked on the SM-X930

Stellaris Console Edition on PS5, PXPlay 9.0.0, Android 17, full-screen tablet mode. The game build number was unavailable on the paused system screen. The target was the luminous disc of Arrakis. The game remained paused. Only camera controls were used in-game. No orders or save operations were issued. All 124 recorded stick and trigger commands released. Four endpoints lacked a reliable locked star and cursor. The camera ended close to Arrakis at the last test zoom and pitch.

| Prediction set | Positions | Median before correction | Maximum before correction | Median after corrections | Maximum after corrections |
|---|---:|---:|---:|---:|---:|
| Initial, E and G | 14 | 9.25 px | 51.09 px | 6.46 px | 11.97 px |
| Refined direction, H and J | 7 | 5.76 px | 9.02 px | 5.76 px | 9.02 px |
| Final held-out combination J, included above | 6 | 4.48 px | 9.02 px | 4.48 px | 9.02 px |

H was an intermediate check in the same pose as G before the short-pulse update. J used the shipping curve. Initial tests used three additional contacts. All six J tests finished on the first pulse at measured starting distances of 43–223 display pixels. Their individual errors were 1.84, 1.09, 8.94, 9.02, 1.27 and 7.11 px. The positions differ between sets, so these numbers cannot establish a controlled improvement. Sample sizes are small. Error is Euclidean distance in tablet pixels. The profile only has direct evidence for this star, sensitivity and system. Planet elevation, other stellar colors, system size, camera boundaries, Galaxy Map and very distant taps remain unverified.

The validation runner calls the same C# detector and planner as Android. A separate full-resolution OpenCV circle fit supplies the simulated tap coordinate and grades the landed position. The Android screen capture check at the final position found 82 matching patches, a visible reticle, an orbit ratio of 0.57 on both frames, and center-adjusted radii of 68.2 and 68.3. The second estimated center was (+7.56,+0.72) while the laptop later saw (+6.90,−0.90). Subpixel estimates do not imply subpixel accuracy. The live automated moves used ADB. The physical S Pen, normal touch delivery through Shizuku and automatic follow-up as one complete gameplay path still need the player's check.

![Camera measurements](response.png)

## Geometry and timing

Android and S Pen positions use the whole 2960 × 1848 display. Video spans Y=91 through 1755. The reticle is at (1480,924). Subtract that origin and keep positive Y down. The left stick center is (682,1620). Each test uses 75.20 px deflection on a 188 px calibrated radius. Angles start right and increase clockwise.

On the consuming layout panel, PSPen logged Shizuku receipt of (+75.200,0) for 321 ms and (+45.120,−60.160) for 642 ms against requests of 320 and 640 ms. The ADB preflight measured the Android guide lines for eight left-stick and two right-stick headings. The worst vector discrepancy was 1.17 px at integer raster resolution. Axis-aligned tests had zero reported cross-axis drift. The separate timing preflight showed 5–16 ms additional delay. Each subsequent pulse uses the actual Android input dispatcher event ages for the two moves or trigger edges. Across the 124 commands median absolute deviation from requested duration was 2 ms and the maximum was 10 ms. Android cannot verify the precise sampling instant on PS5.

At A, rightward holds of 222, 419 and 617 ms produced 31.5, 102.3 and 213.3 px. Longer holds include acceleration. Motion remains visible after release and tails off over several frames. Median first observed displacement above 3 px was 418 ms from the host call on 48 traces. This includes ADB setup, neutral dwell, game processing, streaming and video sampling. The traces cannot separate physical inertia from smoothing or transport delay. The lookup uses total settled travel so these effects are already included. The app waits at least 500 ms after release and requires two consistent residuals before deciding on a correction.

At A a 420 ms vertical hold moved 75.4 px. A 216 ms downward right-stick input changed the apparent tilt. At B the equivalent vertical pulse gave 46.7 px, while horizontal travel remained near 100 px. R2 increased the observed radius from 58.3 to 69.0 px at C. The next horizontal holds moved 96.7 and 96.5 px. L2 reduced apparent scale. Apparent size depends on the object and its depth. The actual absolute zoom and pitch in degrees are unavailable. The 1–100% toolbar estimate is excluded from pose identification.

For an offset (x,y), the fitted local system plane uses

    k = 0.00031 + (0.76 − p) × 0.00135
    u = x / (1 + k y)
    v = y / (p (1 + k y))

The projection is an approximation supported by measurements. At A the star radius changed from 60.3 to 57.5 over −160 px vertically, while horizontal travel left the radius nearly unchanged. A vertical hold at C changed radius from 68.9 to 66.9 over −44.6 px. The ratios of apparent radius change to vertical travel and measured axis ratios informed the two endpoints of k. This makes the deprojected travel for the four 420 ms axial inputs at A agree within about one plane unit. Absolute world scale is unknown.

SystemProjection.Detect fits a warm disc in a 960 × 600 in-memory sample, then scores thin orbit lines across candidate flattenings. A high, isolated peak identifies p. The depth-adjusted star radius is a scale check for this measured range. E and G had ratios near 0.63 and 0.72, with radii about 69 and 59. J had a new combination of 0.56–0.57 and about 68. The measured change between B and C after removing perspective was small compared with timing variation. The planner pools those timings and rejects unsupported apparent scales. Other systems may have different physical stellar radii.

The inverse uses a piecewise lookup of plane distance against hold time, with an independent faster lower-left response. After deprojection, a stick 20° off an axis moved roughly 7° off that axis. Inputs 30° off moved about 18°. The inverse folds the measured angular table into each quadrant. This symmetry outside measured headings remains an approximation. All knots are in [SystemProjection.cs](../PSPen.Core/SystemProjection.cs). Short holds show substantial variation, especially around 130–220 ms. A weak axis may produce no visible travel. The app keeps deflection fixed, tracks displacement relative to the star and allows at most one trim when the pose remains consistent and the error has already decreased. It cancels uncertain pending selections.

## Repeat the experiment

Use .NET 11 and Python 3.12. Install requirements.txt in a local virtual environment. Set ADB to the adb executable if it is outside PATH and ANDROID_SERIAL to the physical tablet. The scripts keep all images in RAM. The committed data directory is read-only by convention. Fresh sessions default to ignored camera_lab/output. Set PSPEN_LAB_DATA to a new directory per run. Stop if the layout or screen geometry changes.

1. Run the offline commands from the repository root.

   ```powershell
   dotnet test PSPen.Tests
   dotnet build camera_lab/Replay -c Release
   python camera_lab/report.py
   ```

2. Open the paused Arrakis system with no menu, outside DeX. Keep PSPen paused. Verify the layout and open **Check layout**. Run **Test stick** for Shizuku and inspect PSPen logcat. Then run the command below. It checks the consuming overlay, temporarily enables Android pointer location and restores the previous value in a finally block. Leave the overlay open until it finishes.

   ```powershell
   python camera_lab/preflight.py
   ```

3. Close the layout panel with **Done**. Confirm that the central reticle, orange star and pause bars are visible. The first two commands below only inspect the image. The other commands move the camera. Each sweep pairs opposite directions and records the actual pose before each leg. A reverse pulse can drift. Discard missing or occluded landings, check the last input, and start a fresh labeled block from a visually verified pose. Never repeat an unverified motion blindly.

   ```powershell
   python camera_lab/orbits.py
   python camera_lab/validate.py new
   python camera_lab/sweep.py new '[[220,0],[420,90],[420,45],[420,135]]'
   python camera_lab/sweep.py temporal '[[420,0]]' --temporal
   python camera_lab/validate.py new --execute
   python camera_lab/checks.py reserved '[[315,505],[110,300]]'
   ```

4. Use measure from arrakis.py with control right and angle 90 or 270 for a previously checked tilt pulse, or R2 and L2 for zoom. Give each pose its own label. The actual command sequence is in inputs.csv. Recheck the apparent orbit ratio and radius before collecting each set. Use screenshots by default. Only enable temporal capture to study motion timing.
5. The report reads the archived data and reproduces the summary and figure. The training poses, knots and held-out labels are specific to this experiment. For a new environment, remeasure and update them before comparing predictions. Fit from train and refine rows only, then use fresh positions and a fresh camera pose for validation.

The data tables join by input ID. Inputs include UTC timestamps, stick fractions, requested and measured milliseconds and release status. Landings include observed start and end positions, fitted radius, ray support and residuals. Timelines contain millisecond offsets from the host call and the tracked coordinates, radius and support. Validation records the C# prediction and independent endpoint. A suffix of -correction identifies a follow-up pulse. A stationary sample in B was retained in the raw data and repeated. Four inputs with no confirmed endpoint are listed in results.json.
