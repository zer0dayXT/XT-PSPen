# Camera accuracy experiments

Each numbered experiment starts from the annotated **改善** tag, PSPen 0.35 at `a0d653d`. The user confirmed zoom and game speed on that build. Record gameplay results before choosing another branch or combining changes.

| Experiment | Branch | Gameplay result |
|---|---|---|
| 02 · Perspective grid | `codex/pspen-02-perspective` | No demonstrated improvement. 0.38-p2 exposed excessive vertical correction before a separate control freeze. |
| 01 · Track the tapped object | Pending | Untested |
| 03 · Learn 36 directions | Pending | Untested |
| 04 · Predict release time | Pending | Untested |
| 05 · Higher-resolution crops | Pending | Untested |
| 06 · Persistent calibration | Pending | Untested |

## Experiment 02

**Question** – Does accounting for screen position reduce first-move error at the same zoom and stick setting?

**Comparison** – A new pair starts with a randomly chosen mode. The next comparable tap uses the other mode. Both use the same camera tracker and ordinary 0.35 speed feedback. Only the initial duration factor changes. No additional moves are sent. Short taps below 50 px, changes below 0.5%, manual aim overrides, untracked moves and forced modes are excluded. Candidates must be in the same upper, middle or lower region, within 0.2 normalized screen units of each other and within a distance ratio of 1.25. Zoom must match. Zoom gestures, mode changes and pauses clear incomplete pairs.

**Measurements** – Use the first settled landing for each tap. Compare mean pixel error and mean error divided by requested distance for complete pairs. Count reticle hits using the unchanged 0.35 threshold (about 22 px at 2960 px wide). Lost tracking and interruptions are counted separately for each approach. Confirmed stationary moves count as misses. Screen motion is a proxy for target position. Confirm actual object selection manually and check that loss rates are comparable before declaring improvement.

**Data** – The tablet stores the report under `accuracy.02.perspective`. From 0.38-p2 it includes the last 120 numerical landing measurements. The grid and pending pairs stay in memory. Use the results screen or the `P2` lines from `adb logcat -s PSPen:I`. Reset clears both the totals and the camera readings. Record the totals below before resetting. Avoid mixing dissimilar sessions without noting changes in view, stick settings or zoom.

| Build and view | Pairs | Mean error px, 改善 / P2 | Relative error, 改善 / P2 | Hits, 改善 / P2 | Lost, 改善 / P2 | User assessment |
|---|---:|---|---|---|---|---|
| 0.36-p2 (`24674ff`), system view, estimated zoom 22%, stick 20% | 1 recorded, 0 informative | 642.5 / 691.4 | 99.5% / 93.3% | 0 / 0 | 0 / 0 | User confirmed the camera barely moved. Unplayable. |

### First tablet test · 2026-12-25, 22:06–22:08 CET

The tablet sent 10 pan commands. Six settled, all outside the reticle. Four were interrupted before a settled measurement (two per arm). The first three were uncorrected warmups and also missed. The app recorded no lost trials, although four subsequent tap attempts logged tracking loss before starting a new pan. All recorded pans used the same estimated zoom. This run cannot establish accuracy across zoom levels.

The only matched pair targeted the upper right. The P2 tap requested 741 px and the tracker measured about 56 px of travel. The baseline tap requested 645 px and measured about 4 px. The app counted a relative-error win for P2 because its target was farther away. Both initial holds reached the 6,500 ms limit. The P2 factor of 1.091 could not lengthen the already capped plan. Frame feedback ended the holds after 3,428 ms and 2,266 ms respectively. The user independently confirmed very little movement.

After the run, PXPlay still had focus, both stick views were present and Android reported no active touch. This check cannot establish what the game received during a pan.

Treat this pair as inconclusive. Before a repeat, check whether a direct finger drag on the PXPlay stick moves the camera normally at the same location and zoom. Exclude taps where the baseline and corrected plans round or clamp to the same duration. Keep the 0.35 tag intact.

Synthetic tests verify that the grid lengthens holds for slower regions and shortens them for faster regions, maintains stick strength and heading, and stays neutral on uniform or unreliable motion. These checks do not establish gameplay accuracy.

### Fixed stick check · 0.37-p2

Both comparison modes now keep the slider's stick radius across all zoom estimates. The SM-X930 test overlay received 37.60 px horizontally for 321 ms and 37.60 px diagonally for 640 ms at 20%. Android reported no remaining touch. The test overlay consumed both moves. Gameplay accuracy remains unverified. Keep these results separate from the 0.36-p2 trial.

### Gameplay · 0.37-p2 (`e98b28f`) · 2026-12-25, 22:16 CET

Seven move taps produced five holds, all at 20% (37.60 px dispatched) and estimated zoom 22%. Three settled with zero hits. Two more taps interrupted the remaining landing checks and failed to start new pans with fresh frames. No zoom commands, applied perspective corrections or new matched pairs were logged. The single pair displayed in the app came from the earlier build.

| Target | Requested distance | Hold | Estimated travel | Travel per hold second | Estimated miss |
|---|---:|---:|---:|---:|---:|
| Up | 444 px | 600 ms | 19 px | 32 px/s | 425 px |
| Up | 431 px | 589 ms | 26 px | 44 px/s | 405 px |
| Left and down | 424 px | 3,923 ms | 356 px | 91 px/s | 81 px |

The user confirmed very little movement on the two upward taps. Both estimates fell below the 26.64 px minimum for learning a large speed change at 2960 px width. The third hold was extended from 540 ms using frame feedback. The rates above include startup and stopping effects and cannot establish steady camera speed. Fixed stick travel was confirmed at dispatch. Targeting failed again before any perspective correction applied.

For the next trial the user chose a higher fixed speed. The paused toolbar was set to 40%. The SM-X930 test overlay received 75.20 px for both a horizontal hold (319 ms) and a diagonal hold (641 ms). The overlay consumed both touches and Android reported no remaining contact.

### Gameplay · 0.37-p2 · 2026-12-25, 22:18 CET

At 40% and estimated zoom 22%, the two dispatched holds both used 75.20 px. The first targeted 640 px for 438 ms. A nearby tap queued Cross, then another tap interrupted the landing check and tracking was lost. No Cross was sent. The second targeted 695 px for 561 ms and tracking timed out after release. Neither pan produced a measured displacement or landing error. Android reported no active touch afterward.

No zoom commands or perspective corrections were recorded in either gameplay run on this build. The 40% trial cannot establish a change in camera speed or accuracy. Diagnose the missing frame measurements before comparing perspective modes again.

### 0.38-p2 · 2026-12-26 · preflight

The two short upward readings from 0.37 now lengthen the next vertical hold in a replay test. The horizontal rate stays unchanged. Another test recovers an 85 px translation that fell in the gap between the old search windows. Equal baseline and adjusted durations are now excluded from scoring. The saved 0.36 pair remains in the historical total.

On the SM-X930, Check frames found the reticle and 81–82 matching patches in stationary PXPlay frames. With Shizuku running, Test stick received 75.20 px horizontally for 320 ms and diagonally for 641 ms. Android reported no remaining touch. Neither check sent game input. These checks do not measure gameplay accuracy.

### Gameplay · 0.38-p2 (`c31a895`) · 2026-12-26, 10:47–10:53 CET

The earlier 22% zoom segment in the tablet log contained four settled moves and two interrupted moves. Stick setting was 40%. The first upward pan traveled an estimated 44 px against a 522 px request in 368 ms. The model reduced its vertical speed multiplier to 0.0837 while leaving horizontal speed at 1. This changes both timing and heading. The next three measured paths deviated from their target headings by approximately 44°, 58° and 43°. Estimated misses for the four moves were 478, 645, 255 and 908 px. The next run should separate startup effects from steady travel and limit the effect of one short measurement on heading.

At estimated zoom 84%, two holds of 729 and 402 ms both dispatched 75.20 px. The tracker matched 102 and 105 patches with zero translation. The user confirmed the map stayed still. PXPlay recorded the down and up events for both pans and three subsequent trigger holds. The estimated zoom dial advanced despite the reported freeze. Exclude these commands from speed calibration. No new matched pair or controlled angle comparison was obtained.

The user reported that direct finger controls also failed with mapping paused. Android showed no stuck touch. PXPlay continued presenting frames. Reconnecting the right-hand Local Play registration started a new process and stream with the same 16 targets. The user still reported no response before resuming PSPen. Repeating the reconnect and finger test is unnecessary. The observations cannot distinguish a controller routing problem from an unresponsive game or console.

### Camera model and measurement plan

The latest PC release I could verify was 4.6.2. Paradox announced a 4.3-equivalent console update separately. [PC release listing](https://store.steampowered.com/app/281990/Stellaris/?l=english) · [Paradox release announcement](https://www.paradoxinteractive.com/media/press-releases/paradox-interactive/new-willpower-expansion-available-today-for-stellaris)

An [early PC developer diary](https://store.steampowered.com/oldnews/?appgroupname=Stellaris&appids=281990&enddate=1462086000&feed=steam_community_announcements&l=greek) illustrates a configurable camera field of view. I found no verified current console formula relating tilt, trigger time, stick deflection and pixel velocity. Even a known field of view would leave camera depth, input response and streaming delay unknown. No PC camera constants were imported.

Keep the stick at 40%. Start with two similar upward taps, then repeat horizontally and diagonally. Allow each landing to settle. Change one variable at a time. Repeat at a second zoom and then after a right-stick camera rotation. PSPen measures ordinary taps automatically. No manual star marking is required. Keep system and galaxy observations separate.

- Use the vector from the reticle to the pen as the target. For each matching frame pair, reverse the observed star translation and convert it to display pixels. The residual is the target vector minus accumulated travel. The reported speed is travel divided by actual stick hold time, including the effects of acceleration and coast.
- Estimate apparent tilt from patches moving together in different screen rows. Fit projected patch travel against normalized screen height. Divide its slope by the fitted center travel to get a dimensionless gradient. A gradient of 0.4 predicts about 0.9 times the center rate at quarter height and 1.1 times at three-quarter height. This example illustrates the calculation. The game does not report pitch in degrees. Poor vertical coverage leaves the gradient unknown.
- Use the estimated zoom band and the route across the perspective grid to adjust initial duration. Compare equivalent headings and distances at fixed zoom and view. A camera rotation, map toggle or resume starts a new view. An unobserved camera change made outside PSPen can invalidate these groupings.
- Check `Pan frame` for image age, cursor detection and patch votes. `Camera sample` gives the view, estimated zoom, slider, duration, effective speed, gradient, error and rate factors. Treat interrupted and lost moves separately. Verify estimated hits with the player. A passing stationary frame check alone cannot establish that the map was tracked correctly.
