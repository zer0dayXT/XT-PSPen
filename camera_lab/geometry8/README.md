# Geometry 8 · after zoom

The Geometry 7 session produced 14 consecutive first-pass arrivals, then six stops at steep tilt after zooming. Mean estimated error on arrivals was 4.22 display pixels. During the six failures there was no current ring match. Three lost their references, two stayed in recovery with 11 or 13 stable points and one jumped to an orbit. This is a correlation. Losing the scale alone does not explain the failures. The prior version used scale only for a speed precaution.

## View continuity

The image reader accumulates signed delivered trigger time in calibrated zoom points, including travel beyond a saturated readout. A new measured ring pattern still requires two consistent observations. Until then a recent scale can be propagated from the original measurement. For a change of z points the estimated scale ratio is exp(z × slope), bounded to 0.25–4. A calibrated log slope takes precedence. The fallback interpolates a full-range ratio from approximately 25 to 52 as pitch rises. These endpoint priors combine the [Sol timing slopes](../sweeps/README.md) with the observed center speeds divided by pitch. The intervening zoom curve is an estimate. It is not a measured optical scale. The projected radius never enters the ring library or extends the original measurement lifetime.

Scale limits launch speed on a large magnification. [The camera model](../geometry7/README.md) continues to use the zoom dial and measured tilt for speed. It adapts to actual movement on each pan. Without visible orbits a confirmed tilt can still permit the same recovery path. Changing tilt clears the old prediction. Ordinary tracking resumes when a fresh scale is established. The additional recovery logic is limited to 0.3–30 seconds after a delivered zoom with a current tilt and no conflicting pose.

## Control during a gap

- After a measured speed update, the current stick and camera gain forecast motion on the projected plane. This can seed a second image search if point or arc matching fails. An image match must independently support the displacement.
- A brief visual loss during steady travel can retain the unchanged command for up to 320 ms from the last trusted observation. The budget is shortened by the estimated release deadline less 20 ms and by a local travel estimate of 160 px. These caps are engineering choices. A timer releases the stick independently of new frames. No more than two such continuations are allowed per tap.
- A video stall, map ambiguity, invalidated pose or lack of measured motion prevents that continuation. No image-only selection is generated from estimated travel. The existing stable arrival and player confirmation rules remain in force. At a stationary edge the no-progress check ends the move.
- After release, six stable observations with 10–13 supported points, confidence at least 0.78 and at least 7 px of plane translation can restart a move outside the arrival tolerance. An abrupt arc change under 105 px can trigger a neutral wait for confirmation instead of an immediate failure.

## Compare with Geometry 7

Use PS5 Pro and Live. Start with a visible orbit pattern, then repeat steep upward, horizontal and diagonal moves after zooming out and in. Allow room in the system. Compare actual landings with the reticle, especially after any predicted interval. Record arrivals and failures separately. The app estimates residuals using its own tracking.

Check zoomCarry, predicting, bridges, sparse and relocks in PSPen logs. A zero scale with zoomCarry true means a tilt was available without a current radius. A nonzero carried scale is provisional. The model can predict travel but cannot observe a boundary, a delayed input or an incorrect zoom estimate during a gap.
