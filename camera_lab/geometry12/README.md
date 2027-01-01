# Geometry 12 · Galaxy zoom

The player confirmed that all five PS5c captures used full trigger pressure for the rapid zoom sweeps. The 88 usable sweeps fall into five distinct duration groups. Sorting by duration agrees with the relative density of stars in the wide shots. The size names below are inferred from that ordering. The HUD does not establish a size label.

| Inferred preset | Clip start | R2 runs | Median zoom in | L2 runs | Median zoom out |
|---|---|---:|---:|---:|---:|
| Tiny | 22:30:12 | 8 | 667 ms | 8 | 784 ms |
| Small | 22:31:56 | 8 | 767 ms | 9 | 900 ms |
| Medium | 22:28:01 | 8 | 850.5 ms | 8 | 1,001 ms |
| Large | 22:34:58 | 8 | 967 ms | 9 | 1,134 ms |
| Huge | 22:10:08 | 11 | 1,067 ms | 11 | 1,234 ms |

## Measurement

Run `python camera_lab/geometry12/galaxy.py PS5c artifacts/geo12` from the repository root with PyAV, NumPy and OpenCV installed. The clips remain local. The script holds decoded images in memory and writes numeric motion scores and [sweep intervals](sweeps.csv). Use `--reuse` to reprocess scores for unchanged clips. Direction +1 is R2. Direction −1 is L2.

The script samples alternate frames of the 3840 × 2160, 59.94 fps recordings. It reduces luma to 640 × 360, masks the interface and center, and follows up to 210 corners with pyramidal Lucas–Kanade flow. Projecting each displacement onto the radius from the pointer gives fractional expansion or contraction. Median motion and the proportion of features moving coherently distinguish zoom from stationary periods. Runs can bridge three missing samples. The script excludes truncated runs and short changes under 550 ms.

The sampling interval is about 33 ms. The CSV measures visible motion, including smoothing. It cannot provide trigger timestamps or isolate remote input latency. Avoid treating the reported milliseconds as single-millisecond accuracy.

## Application

- The system pressure curve comes from [PS5 Pro system tests](../geometry10/analog.md). For each direction we scale its time by the galaxy median divided by the [PS5b system sweep](../geometry10/zoom.md) of 485 ms inward or 726 ms outward. **Galaxy trigger time** multiplies that ratio. Partial-pressure galaxy behavior still needs gameplay validation. Touch fallback uses the same ratios on the original PXPlay touch timing.
- The previous system dial, galaxy dial, and their calibration grids are separate. A confirmed HUD transition cancels old movement and restores the corresponding estimate. Live keeps galaxy learning separate for the session. System learning remains persistent. The Stellaris profile stores the size preset. The initial setting is Medium and the first galaxy estimate is 50%.
- Two consistent HUD observations switch between the turquoise planet and empire crest with lettering. Ambiguous frames retain the last mode. During a zoom turn the active dial stays fixed. Display scale, localization or a covered HUD can affect recognition. **Edit mappings → Galaxy zoom → View** overrides detection. **Tune zoom → Size** cycles the presets when Galaxy is active.
- On the SM-X930 with PXPlay, a paused frame check returned Galaxy twice. In standard mapping the toolbar changed from the saved 75% system estimate to the 50% galaxy estimate. The final installed build reported native sticks, smooth triggers, Galaxy Medium and Map auto. Pausing restored Samsung Air command and removed the temporary gamepad. These checks sent no gameplay commands.
- Automated tests cover the two-turn requests in both directions for every size, separate profiles and camera measurements, padded RGBA input, hover selection and camera gesture ownership. The analog tests simulate the pressure model. Compare a steady two-turn sweep against both in-game limits to validate real travel. Releasing early or outrunning the maximum trigger pressure can shorten the delivered movement.
