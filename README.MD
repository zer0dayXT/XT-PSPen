# PSPen

PSPen maps S Pen gestures to a temporary Android gamepad and PXPlay’s on-screen controls for Stellaris on PS5. PXPlay handles the console connection. This branch targets PXPlay on Android (`psplay.grill.com`).

## Tap to move

### PSPen Geometry 12 · 0.62-geometry12

Geometry 11 is preserved at `geometry-11`. Geometry 12 updates the same Android package. Sharpshooter remains a separate installation. Use one mapper at a time.

On the PS5 Pro profile, **Pad · Smooth** means both native sticks and analog zoom are active. Tap to aim or hover to pan. For the right stick, hold the tip still on the glass for 180 ms, then drag without the button. The camera reaches its configured limit at 32 dp by default. Camera strokes stay on the stick until lift, even if you draw a circle. For time controls, hold the S Pen button and draw a circle. Keep the PXPlay controller visible for the other buttons. To compare with Geometry 10, disable **Edit mappings → Stick response → Native analog sticks**, save and restart mapping. Smooth zoom stays independent.

Geometry 12 keeps Geometry 11’s [measured response for each axis](camera_lab/geometry11/README.md) and a slower final approach. The Geometry 7 visual tracker still confirms arrival. Geometry 8 and 9 predictions run in [shadow mode](camera_lab/geometry10/README.md) for comparison. They cannot extend a hold or confirm a selection.

On PS5 Pro, wait for **Smooth** on the active toolbar. Start drawing immediately on the glass without pressing the button. Draw clockwise to zoom in or counterclockwise to zoom out. Use circles at least 1.5 cm in diameter. Turn faster for more trigger pressure. At 50% per circle, try two steady turns in each direction. Lifting the pen or stopping rotation discards unsent movement. Very slow turns can feel uneven near the game's trigger threshold.

PSPen creates a [temporary analog gamepad](camera_lab/geometry10/analog.md) through Shizuku and removes it when you pause. The laptop can be disconnected while Shizuku is running. If the gamepad is unavailable, the toolbar shows **Zoom** and PSPen uses the [touch preset](camera_lab/geometry10/zoom.md). To use that preset manually, clear **Edit mappings → Zoom → Smooth zoom with analog triggers**. The R2 and L2 timing sliders apply only to touch zoom.

**Galaxy zoom** uses [five measured ranges](camera_lab/geometry12/README.md). **Auto** distinguishes the system and galaxy HUD and remembers each zoom estimate. Check the toolbar for **Galaxy Medium** or **System**. Set your galaxy size once in **Edit mappings → Galaxy zoom**, or while paused in galaxy view tap **Tune zoom → Size** to cycle through presets. If the HUD is hidden or detection is wrong, set **View** manually. Use **Galaxy trigger time** to fine-tune travel. Increase it for more zoom per turn.

The dial estimates zoom from delivered input. After using a controller or changing systems, pause PSPen and use **Tune zoom → At minimum** or **At maximum** when you can see that limit. **Pro timing** restores both calibrated times without changing the displayed position.

1. In full-screen PXPlay outside DeX, use the PSPen layout and **PS5 Pro**. Tap **Live 2.0×**, share **A single app → PXPlay** and wait for **Map auto**. Live no longer requires a particular standard map speed.
2. With the ship panel closed, tap anywhere on the map to center that location. Tap near the original point again within the selection window to queue Cross. Keep zoom and tilt steady during travel. If tracking stops, PSPen releases the stick and drops the queued selection.
3. Hover off-center for 1.5 s to pan. Holding still keeps the camera moving. Lift out of hover range to stop, then tap within two seconds for X. This shortcut applies after an actual hover pan. A tap outside the window aims as usual. Hover waits during a tap move.
4. With a civilian ship or military fleet command panel open, look for **Fleet ✓** and **Map auto**. Tap once to center a destination. The ship waits for a separate command. If the reticle is visible but undetected, tap **Auto · menus** for **Map lock**. Use **Map off** for direct menu buttons. If the HUD scale or language prevents detection, tap **Fleet auto** to force **Fleet on**, again for **Fleet off**, then again for automatic detection.
5. **Ⅱ Live** stops mapping and sharing. Change settings in **Edit mappings**, save and resume.

#### Ship and fleet controls

| S Pen action on the map | Result |
|---|---|
| Tap once | Aim the camera only. A different destination replaces the first. |
| Wait for **Tap for X**, then tap the original spot or the center | Press Cross (X) once. The confirmation window lasts two seconds by default after arrival. |
| Hold still for at least 460 ms and lift | Press Square on release. During travel this queues Square until the camera arrives. |
| Double tap anywhere on the map within 240 ms | Cancel travel and queued commands and send Circle to exit. |

You can also queue X during travel by tapping the same spot or the center again after the double-tap delay and within the selection window. The toolbar shows the queued button. A new pen contact withdraws a queued command before the next gesture is recognized. If tracking fails, PSPen drops the command. Use **Edit mappings → Map taps → Second tap for Cross** and **Distance from first tap** to change the window and radius. Ordinary map taps without a ship selected keep their original timing.

| Setting | Default | Effect |
|---|---|---|
| Map taps → Live tap speed | 2.0× | Targets twice the cruising speed on long, well-tracked moves. Braking and final corrections retain their precision limits. |
| Map taps → Hover speed on map | 14% | Sets independent stick strength. Set to 0 to disable map hover. |
| Map taps → Tap for X after leaving hover | 2 s | Set to 0 to disable the shortcut. |
| Camera → Camera hold | 180 ms | Wait this long before dragging to steer. |
| Camera → Camera sensitivity | 100% | Changes how quickly a short drag reaches the stick limit. |
| Camera → Camera dead zone / Camera full travel | 5 / 32 dp | Sets where the right stick starts and reaches the limit at 100% sensitivity. |
| Camera → Right stick limit | 65% | Limits camera rotation. Triple tap clicks R3. |
| Zoom → Zoom per full circle | 50% | Draw clockwise to zoom in or counterclockwise to zoom out without the button. |

Live reads 1920 × 1200 frames in RAM and refines feature positions around the tapped point. The [paired tablet benchmark](camera_lab/geometry3/README.md) measures tracking time and error independently of stick response.

Geometry 7 uses a [camera model](camera_lab/geometry7/README.md) to predict travel before the first movement appears. Live estimates direction, speed and time to release on the map plane. It adjusts those estimates as the video arrives. If the view is uncertain, it uses the previous visual prediction. It releases the stick if tracking fails. Only settled video can confirm arrival.

The Geometry 6 video correction still blends the Geometry 4 and 5 predictions. It compares them with later frames and adjusts their weights by direction, tilt and estimated zoom. The tablet saves numeric learning summaries between sessions. **Edit mappings → Map taps → Reset Live learning** clears them and the orbit cache without changing your controls. The speed slider sets the cruise request. Live reduces it on long starts, fast projected movement, low-confidence frames and recovery.

You can start at any zoom. When several orbits are visible, hold the camera steady for about a second. PSPen can recognize [orbit patterns](camera_lab/geometry6/README.md) after a system change while the app process stays alive. It uses relative scale as a speed precaution. The on-screen zoom readout is an estimate based on trigger commands. If too few rings are visible, motion tracking continues.

Try horizontal, vertical and diagonal moves in both directions. Leave room to pan and wait for each move to finish. Include empty space, identifiable landmarks, and a view where the central star is off screen. Repeat after changing tilt and zoom.

## Earlier builds

### PSPen Geometry 2 · 0.47-geometry2

This is an in-place update of Geometry 1. The original source is tagged `geometry-1` and the separate Sharpshooter installation is unchanged. Use **Live** with **Map 40%**, **PS5 Pro** and the PSPen layout in full-screen PXPlay. Share **A single app → PXPlay** and wait for **Map auto**. The regular **▶ Geometry 2** control starts standard mode.

Try a normal view first, then tilt steeply, change zoom and tap high on the map with room to travel. During a move, hold the camera angle and zoom steady. If the screen loses the reference, the stick returns to neutral. Geometry 2 can resume after the map is visible and stable again. If recovery times out, the move and any queued selection are cancelled. See [measurements and test notes](camera_lab/geometry2/README.md).

### PSPen Geometry · 0.46-geometry

This branch installs **PSPen Geometry** alongside **Sharpshooter**. Each has its own settings and permissions. Pause the current mapper, then use only one PSPen service at a time under **Accessibility → Installed apps**. Open **PSPen Geometry**, authorize Shizuku, allow notifications and enable **PSPen Geometry** in Accessibility. To return to Sharpshooter, pause Geometry and switch the services back.

In full-screen PXPlay outside DeX, use the PSPen controller layout. Check **Map 40%** and **PS5 Pro**, then tap **Live** and share **A single app → PXPlay**. Wait for **Map auto** with the reticle visible. **▶ Geometry** runs the standard mode referred to as **▶ PSPen** below.

Live now estimates tilt from incomplete orbits when there is enough evidence, follows moving map features in preference to stationary stars, and projects braking motion onto the tilted plane. The orbit fallback can also handle horizontal and diagonal movement. A sky-only view may stop the move. Try a target over empty space with visible orbit lines nearby, then compare upper and lower targets at different zoom levels. Keep zoom and tilt fixed during each move. See the [video measurements and limits](camera_lab/geometry/README.md).

### Test 6 · upward movement

Tap **Live** between **+** and **PS5 Pro** on the paused toolbar. Share PXPlay and wait for **Map auto**. Use **▶ PSPen** for the standard controls.

For taps more than 300 display pixels above the center, Live can now follow a dim moving orbit when the surrounding stars stay fixed. The overlay displays **arc pts** while using this reference. A single curve measures travel along the commanded direction. It cannot independently establish sideways error. A featureless view, a curve running along the pan or a disappearing orbit can still stop the move. Try including another orbit or a planet in the view.

Test 6 also updates the estimated camera tilt from observed motion and refreshes the reference when nearby features move farther than the target. Long upward moves include a correction measured on the [tilted Sol map](camera_lab/test6/README.md). Near the edge of a system the camera may stop before the target reaches the reticle. The lower part of the screen keeps the Test 5 point tracker. The original build is tagged `test-5`.

### Test 5 · live tracking on PS5 Pro

1. Use the PSPen layout in PXPlay in full-screen landscape. Start on a system map with the central reticle visible. Use the existing **Map 40%** and **PS5 Pro** settings on the paused toolbar.
2. Tap **Live** and share **A single app → PXPlay**. Wait for **Map auto**. If the reticle is hidden by a tutorial, use **Map lock** only while the map has focus. Switch to **Map off** before navigating menus.
3. Tap the map once with the S Pen. The green ring follows the point under the tip, even over empty space. Cyan dots represent reference features. The line leads to the center and the amber circle predicts where the target would stop if the stick were released. The display shows remaining pixels, tracking confidence, feature count, frame rate and speed.
4. A second tap near the **original** tap in the selection window queues Cross. A farther tap replaces the target. An interrupted or uncertain move drops the queued selection. If tracking stops, wait for the camera to settle and tap the intended location again.
5. Tap **Ⅱ Live** to stop mapping and sharing. **▶ PSPen** starts the previous Test 4 controls without live capture.

Live mode varies the stick between 8% and 16% for precision. The 40% setting remains the profile selector. Video stays on the tablet in memory. The tracker estimates perspective from moving features, so it does not depend on the displayed zoom percentage. Keep the camera angle and zoom steady during each move. Zoom gestures cancel the move.

The [Sol results and limitations](camera_lab/test5/README.md) include the initial failed runs, recovery behavior and a separate estimate of landing error. The model assumes a system plane. It cannot resolve the depth of a floating ship or infer a plane without enough visible structure.

### Standard mode

**Test 4 · 0.43-test4** sends one continuous stick hold per move. Use **Map 40%**, the existing PXPlay layout and full-screen landscape on the SM-X930. **PS5 Pro** is the default camera timing. Tap that label on the paused toolbar to switch to the original **PS5** profile. The switch is saved and only appears at 40% in tap-to-move mode. It changes PSPen timing and leaves the PXPlay connection alone.

The planner estimates the time to accelerate, travel at steady speed and stop. It keeps direction and strength fixed. Screenshots check the landing and never trigger a second hold. If the move misses, tap the object at its new position. The measured profiles cover Arrakis on PS5 and Sol on PS5 Pro. When the Pro camera cannot see the Sun and orbits it reuses a reliable tilt for up to five seconds, then assumes the measured 0.76 orbit ratio. In that case only a direct match near the tap can confirm a queued selection.

**Check frames** logs a **System check**. During play look for **Acceleration pan**, **Straight pan** and **Single landing** in PSPen logcat. **Standard pan** uses the earlier timing method.

See the [acceleration curves and tests](camera_lab/test4/README.md), [Test 3 checkpoint experiment](camera_lab/test3/README.md) and [Test 2 calibration](camera_lab/README.md).

1. Use **Stellaris** with **Use offline camera map** and **Tap to move on the map** enabled. In the full-screen PXPlay session, press **▶ PSPen**. Wait for **Map auto**.
2. Tap a point on the map once with the S Pen. PSPen holds the stick at one angle and strength until release. Tap near the **original screen position** within two seconds for Cross. While moving, extra taps there within that window keep one selection queued for arrival. A farther or later tap cancels the queued selection and releases the stick at center before the next move.
3. Set **Edit mappings → Map taps → Second tap for Cross** to 0.1–5 seconds and **Distance from first tap** to 4–80 dp. The defaults are 2 seconds and 24 dp. Pause and resume mapping after editing.
4. **Auto · menus** means the centered reticle has not been detected. Ordinary menu gestures and hover panning are available. If the reticle is visible and detection misses it, press **Auto · menus** for **Map lock** to keep using screenshots. Tap the active mode for **Map off** before navigating menus. Pause and resume to reset the override.

**Check frames** on the paused toolbar compares two PXPlay screenshots without moving the map. A contrast value alone cannot verify tracking. Check for matching patches and a visible cursor. If Android refuses capture, **Map off** can explicitly enable **Map ≈** for timing-only control.

If the map stays still, press **Ⅱ Pause**, drag PXPlay’s left stick with a finger toward the middle of the star system and release. A camera at the map boundary can stop responding in one direction. If the map moves, press **▶ PSPen** to resume. If even a full drag in several directions has no effect, check whether PXPlay is still streaming and the game has a menu open.

### Standard planner

Other speeds, saved aim calibrations and taps without a recognized view use the standard planner. PSPen checks a detailed center crop for the reticle and compares grayscale frames in RAM. The vector from the reticle to the pen determines the desired camera direction. A saved aim calibration takes priority. Otherwise the visual tracker uses the measured horizontal, vertical and diagonal response in the Sol system to choose a single stick angle and hold time. The speed slider sets the deflection. Frame comparisons during a pan may adjust the release time without steering or starting another contact. When estimated travel exceeds 312 px, global tracking alone cannot confirm a queued Cross, so PSPen drops it.

After release, two consistent frames confirm the landing. If the estimate is outside the reticle or tracking is lost, PSPen drops any queued Cross and leaves the camera still. Tap the target again to reposition. Consistent movement toward the target can extend the original hold up to 6.5 seconds. When the measured speed differs sharply from the prediction, a clear landing can adjust timing in all directions. Pausing or turning the zoom dial clears these session adjustments. Streaming delay, sparse maps, moving objects, camera limits and zoom changes can affect accuracy. The estimate measures map translation and cannot verify which object the game selected.

The **Before Experiment** tag `before-experiment` points to 0.25 at `2f2c0c2`. PXPlay has separate controller and profile preferences. Gesture settings are imported once. Controller positions and camera measurements are specific to PXPlay.

## First session

1. Start Shizuku on the tablet. In PSPen, tap **Authorize Shizuku**, approve the prompt, then enable **Accessibility → Installed apps → PSPen**. Allow notifications for the stop action.
2. In **Pen diagnostics**, draw with the S Pen and check that the correct gesture appears. Scroll until the test pad is visible and tap **Test touch delivery**. Expect one down, movement, one up and zero cancels. If a cancel appears, retry with your hands and the pen away from the screen for a second.
3. Use **tablet mode outside Samsung DeX**. In PXPlay, enable **Show on-screen gamepad layout** and **Show trigger buttons** and turn off **Auto hide buttons**. Under **Onscreen layout**, select the **PSPen** Remote Play layout as default. Connect to the PS5 in full-screen landscape. On the SM-X930 the gamepad was empty in DeX even with the template selected.
4. At 2960 × 1848 and 280 dpi, an empty layout gets the preset for PXPlay 9.0.0’s Standard landscape template with Options added at (2595, 693) and touchpad at (1500, 1580). **Check layout** shows the target positions. With a different layout, choose **Calibrate**. Mark the Cross center, left stick center and outer rim, then **Save** or continue. Use **Skip** to keep existing targets. L3 and R3 share stick centers.
5. On the map, use **Check frames** and follow the tap instructions above. Geometry supports hover panning alongside map taps. Move the pen after the hover delay and hold still to stop in **Pan on move** mode.
6. **Pause** returns the S Pen to PXPlay. In Stellaris, **−** and **+** change **Map** speed by one percentage point below 25% and five points above it. In the original profile they adjust stick sensitivity. Press **▶ PSPen** to resume. **↕** moves the bar. **×** hides it until the next app switch. Tap the notification to stop. Changing apps, rotating or locking the device suspends mapping.

## Stellaris profile

For precise stops, open **PXPlay → App Settings → Main analog stick**. Choose **Touch**, enable **Auto return to center** and **High accuracy**, and disable **Slowly return to center**. Leave both touch axes enabled. In **Touch**, leave **Toggle touch mode** off for momentary button presses. If the stick moves on screen but the map stays still, pause PSPen and try the virtual stick with a finger. If that also fails, reconnect PXPlay with console rest mode unchecked.

**Stellaris** carries forward the S Pen 19 layout. The earlier basic profile is now **Classic controls**. **New game profile** creates independent settings from **Stellaris** or **Standard gamepad**. The standard preset uses direct stick axes, button mappings and edge swipes. **Save as…** copies your current preferences. All profiles use the PXPlay controller layout.

When map taps are inactive the table below applies. You can gesture anywhere outside the toolbar.

| S Pen action | PS5 control | Stellaris action |
| --- | --- | --- |
| Tap | Cross | Select or confirm |
| Double tap | Circle | Cancel or back |
| Hold still for 460 ms, then lift | Square | Contextual shortcut |
| Button + counterclockwise circle ↺ | Triangle | Play, pause or reset a menu value |
| Button + clockwise circle ↻ | Hold Triangle (600 ms by default) | One speed command per revolution |
| Button + swipe left | L1 | Previous tab |
| Button + swipe right | R1 | Next tab |
| Counterclockwise circle ↺ | L2 | Zoom out |
| Clockwise circle ↻ | R2 | Zoom in |
| Button + tap | L3 | Focus camera |
| Button + double tap | Options | Pause menu |
| Hover off-center for 1.5 seconds | Left stick | Pan toward the pen at a fixed speed |
| Hold still for 180 ms, then drag | Right stick | Rotate camera or modify values |
| Swipe up | D-pad up | Resources or navigate up |
| Swipe down | D-pad down | Alerts and time or navigate down |
| Swipe left | D-pad left | Empire management or navigate left |
| Swipe right | D-pad right | Outliner or navigate right |
| Touchpad shortcut | Touchpad click | Cycle homeworlds |
| Triple tap | R3 | Toggle map |

- **Button** means the S Pen side button. Hold it before touching down and through the gesture. Hold the button across both taps for Options, with up to 350 ms between taps. For R3, tap the same spot three times without the button, with up to 240 ms between taps. PSPen waits 240 ms to distinguish a triple tap before moving, selecting or exiting fleet commands. Set **Triple tap → Off** for immediate map taps.
- **Pan toward pen while hovering** is enabled by default. The mint ring follows the pen tip over the game and diagnostic pad. It never intercepts touches. Stellaris keeps its own crosshairs in the middle. After the delay the camera pans toward the tip, even while the pen is stationary. Lift or return to the center to stop. The center stop area has a radius of at least 8 dp and grows with the dead zone.
- The paused toolbar shows the current mode. Tap **Pan on move** to switch to **Pan continuously** or tap again to switch back. The same choice is available under **Edit mappings → Stick response → Pan only while moving the pen**. It defaults to off for Stellaris.
- To restore the original hover behavior, turn off **Edit mappings → Stick response → Pan toward pen while hovering** and tap **Save**. The ring stays centered and moving the pen pans relative to its starting point. Holding still for 160 ms stops panning in this mode.
- **Edit mappings → Map taps → Standard map speed** controls the standard planner and legacy hover snaps. Use **Hover speed on map** while map taps or Fleet commands are active. Moving the pen farther beyond the dead zone keeps the same stick strength. **Drag sensitivity** and **Full travel** adjust button drags independently.
- Swipe anywhere in the game view. With the button held, flick left or right at least 26 dp within 260 ms for L1/R1. To restore the old button drag, disable **Hold tip still, then drag without a button**.
- With map taps inactive, **click the button in the air** to interrupt ordinary panning and aim at the point where you pressed it. Release in the air. Once confirmed, the pan finishes even if the pen leaves hover range. Touch down to interrupt it. The stick returns to center and releases, then the full hover delay begins. Tap to select at the crosshairs. Ordinary panning requires fresh movement after the delay, even in continuous mode.
- Draw one continuous loop on the glass, at least 1 cm across by default, then lift. A small gap or overshoot is fine. Use ↺ for a 100 ms Triangle tap and ↻ for one speed hold. In **Edit mappings → Circles → Triangle speed hold**, reduce the duration by 50 ms if a turn skips a speed. Increase it if it pauses instead. Start curving immediately when using the button so the gesture stays distinct from a drag.
- **Edit mappings → Stick response → Hover delay** sets the wait per profile from immediate to 5 seconds in 0.1-second steps. Tap **Save**. The default is 1.5 seconds. Panning begins using the current pen position when the delay expires. Returning to center keeps the pen ready to pan again. Lifting out of range, touching down, pressing the side button or entering the toolbar resets the delay.

### Offline camera map

The S Pen profile defaults to **Use offline camera map**. When map taps are inactive, briefly click the side button in hover to send a timed, fixed-strength pan toward the tip. The offline grid never trains on ordinary clicks. It ignores earlier timing samples and inferred corrections.

**Explore camera map** previews 100 zoom levels × 100 map speeds without sending input or editing your profile. The slider selects a target screen speed at the first saved zoom for that stick, or at minimum zoom if there are no measurements. At the current estimated zoom, PSPen finds the stick strength predicted to maintain that speed. **Limited** means the closest available strength in the 1–100% range falls short of or exceeds the target. PSPen divides distance from the center by the predicted speed at the chosen strength. Hold times are limited to 17–6500 ms. Touch down to interrupt movement.

To check input delivery, pause PSPen and open **Check layout → Test stick**. The layout overlay receives two moves at your current strength, first horizontal for 320 ms and then diagonal for 640 ms. It reports the received offset in pixels and the hold time. These readings describe the virtual stick. Measuring camera travel requires a visible landmark.

- **Model** means the grid has no measurements for this stick. At minimum zoom, full deflection covers half the display width in **Base snap duration** (default 600 ms). The initial model assumes proportional stick response and equal screen speed at every zoom. **Relative speed at maximum zoom** changes the ratio between the two zoom extremes, with geometric interpolation between them.
- **Measured** uses a new landmark measurement you explicitly saved with **Tune snap** at this estimated zoom and speed. Saving again replaces only this cell.
- **Interpolated** uses the surrounding measurements, interpolating log speed against zoom and log stick deflection.
- **Projected** uses the nearest measured boundary and extends it with the model's ratios. Each controller stick has separate data. The profile stores the measurements and regenerates the grid locally. **Clear offline measurements** takes effect on Save.

These are timing predictions. The model cannot determine the game’s actual zoom, camera acceleration, dead zone or landing position from controller commands alone. A percentage change made outside PSPen can put the estimate out of sync.

### Circle dead zone and zoom · 0.35

**Edit mappings → Circles → Circle dead zone** sets the minimum diameter for this profile. Adjust it from Off to 6.0 cm in 0.1 cm steps and tap **Save**. The default 1.5 cm is about 141 pixels across on the SM-X930. It applies to both directions, including time controls, circle zoom and the optional touchpad gesture. Off keeps basic shape and noise checks. The stick dead zone is independent.

Draw on the glass without the button. Hold the button while circling to change game time instead. **Use previous layout** restores button zoom and unmodified time circles. Clockwise zooms in and counterclockwise zooms out. The first distinct arc establishes the center and estimated diameter. Its angle counts toward the request. A full turn requests **50%** of the calibrated range by default. Adjust **Zoom per full circle** from 5% to 50% to taste. The 1–100% estimate can drift, so continued rotation still sends trigger input at either displayed limit. Reverse to change direction.

The toolbar might show **Zoom ≈54% → 57%**. The first number estimates zoom from the trigger time delivered. The second is your request. Continued rotation extends a trigger press while more time is needed. The separate per-circle time cap from 0.33 no longer applies. **Tune zoom** sets the full range in each direction. Lift the tip or stop rotating for 120 ms to stop input. A fast turn can outrun the game. With a three-second range, allow about two seconds per full circle including initial recognition. PSPen discards unfinished movement on release. To restore the original trigger shortcuts, zoom swipes and button + ↻ touchpad binding, disable **Circle to zoom** in Edit mappings.

#### Set the zoom range once

1. Pause PSPen and use PXPlay to zoom all the way out. Tap **Tune zoom → At minimum · 1%**.
2. Tap **Start R2 from min**. This sends a real trigger hold. When the game reaches maximum zoom, tap **Stop at maximum**.
3. Tap **Start L2 from max**, then **Stop at minimum** when the game reaches the other end. Tap **Done**. Each hold has a 15-second timeout.
4. If the estimate drifts, return to a known endpoint and mark it again. Edit mappings also allows direct adjustment of the estimated zoom and each trigger time. Timing includes your reaction time and can vary with the game.

### Optional legacy map analysis

With the offline map disabled and **Analyze PXPlay map movement** enabled, the legacy tracker requests the focused PXPlay window through Android's window screenshot API during mapping. It compares reduced grayscale frames in memory and saves numeric measurements locally. No image is saved or transmitted. **Protected** means [Android denied access to secure content](https://developer.android.com/reference/android/accessibilityservice/AccessibilityService#ERROR_TAKE_SCREENSHOT_SECURE_WINDOW). PSPen stops requesting frames for that session. **No frames** covers other access failures. **No track** means there are too few matching features to use the image.

Where frames are available, the tracker estimates a common map translation and relative scale from high-contrast patches. Consistent observations refine subsequent snap duration, direction and trigger timings. Edit mappings shows the last accepted pan's displacement, peak speed and acceleration/deceleration, plus first visible response time and its variation. Samples are spaced at least 360 ms apart. Short motions can occur between samples, so latency is approximate and speed and acceleration are interval averages. The zoom percentage is always an estimate. A screen scale change alone cannot establish the game's absolute zoom.

### Legacy automatic snap estimates

With the offline map disabled, **Legacy zoom and click learning** enables the previous behavior.

- A check mark means PSPen has timing data for this step, map speed and stick. A tilde means it estimates travel from nearby steps or falls back to the manual duration. With circle zoom disabled the original relative L2/R2 counter returns.
- If a snap misses, point at the same star in its new position and click again within 5 seconds of the map stopping. Repeat if needed. A tap, ordinary hover pan or canceled snap breaks the sequence. Unrelated clicks can be mistaken for corrections.
- When two consecutive corrections suggest similar speeds, the toolbar shows an estimate in **px/s**. PSPen divides the total displacement between clicks by the combined stick time. On each new click it measures the straight-line distance from the center to the pen and divides by this speed. This works the same on both axes and diagonals. At 250 px/s, 300 pixels takes 1.2 seconds and 600 pixels takes 2.4 seconds. The limit for this estimate is 6.5 seconds. **Touch the screen to interrupt a move** or use Pause to stop mapping. A normal pen tap still selects.
- A correction past center suggests overshoot and shortens the next move. For a star landing beside the crosshairs, PSPen estimates the angle of the star’s movement between clicks. It adjusts aim for similar directions by up to 4° per observation and 12° overall. Ordinary hover panning keeps its original direction. The PSPen log distinguishes updates from unchanged estimates.
- At map speeds below 20%, adaptive mode gives untuned snaps up to twice the manual duration, capped at 900 ms. This leaves ordinary hover movement unchanged. Turn adaptation off to use the unscaled manual duration at an untuned step.
- PSPen saves estimates with the profile. It interpolates between known steps and limits predictions beyond them. **Edit mappings → Reset zoom estimates → Save** clears the counter and saved samples. Turning off adaptation stops tracking and learning.
- PSPen has no direct access to game coordinates. When tracking is unavailable only trigger timing and pen corrections inform the estimates. Direct controller or finger input, zoom limits, menus and switching maps can put the counter out of sync. Identical stick commands may also move the map differently due to camera acceleration or streaming latency.

### Guided snap direction test

Use **Tune aim** on the paused toolbar with **Use offline camera map** enabled. This measures both direction and speed. **Snap ✓** and **Tune snap** still open the shorter speed test below.

Tap a star near the center. Each time the map stops and the next prompt appears, tap that same star at its new position. It should move left, then up, then down and right. The fourth valid tap saves all three measurements automatically. Press **▶ PSPen** to resume. **Aim ✓** reopens the test.

If the star barely moves, tap it again. PSPen tries a longer pan when available. If you lose the star, **New star** lets you pick another one near the center while keeping completed directions. **Cancel** discards unfinished readings and leaves the saved calibration unchanged.

PSPen uses the horizontal measurement for the speed grid. It uses the two axis measurements to correct sideways drift and unequal speeds, then uses the diagonal measurement to adjust intermediate angles. Only snaps receive these direction and timing corrections. The stick stays at the strength selected by the speed model.

Opposite directions are estimated by reflection. When zoom or speed changes, the closest available calibration for this stick and axis inversion settings supplies the relative corrections. A new speed-only measurement retains these corrections. **Clear offline measurements** clears both speed and direction data on Save. Directional compensation depends on marking the same star accurately and cannot verify where the game stopped.

### Guided camera speed test

1. Open the galaxy map with the virtual controller visible. Close game menus and choose your usual zoom. Pause **PSPen** and tap **Tune snap** or **Snap ✓**.
2. **Before pressing Start test**, use a finger on PXPlay’s left stick to position a distinctive star near the middle, away from map edges. Keep the zoom fixed. PSPen suggests a duration based on the speed slider and the estimated response at this zoom.
3. Press **Start test**. Manual controls are now blocked. Tap the star once without the pen button and lift. PSPen moves the camera automatically. Watch the star until the map stops.
4. At **2 of 2**, tap the **same star in its new position**. The amber ring marks where it started. If the star stayed still, use **No movement**. If it left the screen, choose **Lost star**.
5. Check the two rings and measured speed. Press **Save speed** only if you marked the same star twice. Press **▶ PSPen** to resume and try snapping at this zoom.

Use **Longer** or **Shorter** during setup to adjust the pan. Samples must span at least 4% of screen width (119 pixels on the SM-X930). **Cancel** discards the measurement. The game map stays where the pan left it.

For a new measurement, PSPen divides the target's distance from the crosshairs by the measured speed. A star that travels 160 pixels in 320 ms gives a speed of 500 pixels per second, so a target 100 pixels away gets a 200 ms pan. In legacy mode a single manual measurement predicts up to three times its original test duration, limited to 17–900 ms. PSPen waits 40 ms at neutral after contact, then times the movement from deflection to neutral. **Test snap timing** on the diagnostic pad runs a 320 ms diagonal and a 40 ms horizontal movement locally. The PSPen log shows the requested and received diagonal offsets and the time between input commands.

**Edit mappings → Stick response → Base snap duration** adjusts the fallback time to the side edge (default 600 ms, zero disables snaps). In legacy mode changing the slider removes the measurement at the current step, speed and stick.

## Original Stellaris defaults

| Gesture | Output |
| --- | --- |
| Tap | Cross |
| Hold for 460 ms | Circle once |
| Double tap | Square |
| Hold the S Pen button while tapping | Triangle |
| Drag from the interior | Left stick |
| Hold the S Pen button while starting a drag | Right stick |
| Swipe from within 48 dp of an edge | D-pad in swipe direction |
| Toolbar shortcuts | L1, R1, L2, R2, L3, R3, Options, touchpad click |

**Edit mappings** lets you disable any binding with **Off**, tune sensitivity, dead zone, travel and axis inversion, edit eight shortcut slots and restore defaults. Save changes to the current profile or use **Save as** to make a copy. In the original profile, disable double tap to remove the 240 ms single-tap delay. Calibration belongs to the controller layout and is shared by all profiles.

## Practical limits

- **Repair** appears if saved centers overlap. Follow its shorter list to redo the affected targets, including nearby positions if several targets are clustered. **Skip** keeps an individual target. Check the dots and stick rings at the end, then press **Save**. Both calibration modes edit a temporary copy. **Cancel** or leaving PXPlay discards unsaved changes.
- Sensitivity, dead zone and travel apply only to stick movement. After saving, return to full-screen PXPlay and press **▶ PSPen**. If the diagnostic pad shows **Tap → Cross** but the game ignores taps, **Pause** and choose **Check layout** with PXPlay’s controls visible. Compare the mint dots with the actual button centers and the rings with stick travel. This view swallows touches without editing the layout. Press **Done** to return, or choose **Calibrate** to correct shifted targets. Use **Skip** for targets that already match.
- PSPen handles one simulated contact at a time. Avoid mixing finger presses and active drags. A short hold produces one button press. R3 uses a native right-stick click when the gamepad is available. The touch fallback for R3, L3 and the touchpad uses double taps. Grey shortcuts need calibration.
- On Samsung, with snap enabled, PSPen temporarily suspends **Open Air command with Pen button** while the PSPen diagnostics window has focus or mapping is running in PXPlay. This is a tablet setting. PSPen restores it on pause or exit and leaves a previously disabled shortcut alone. If PSPen or Shizuku stops unexpectedly, restore Shizuku access, reopen PSPen, then return Home to finish restoring the setting. To check manually, look under **Settings → Advanced features → S Pen → Air command**.
- If the toolbar is missing, verify full-screen landscape and the connections in PSPen. After an APK update, Samsung may leave Accessibility enabled but disconnected. Toggle PSPen off and back on under Installed apps. Restart Shizuku after reboot. USB is only needed for development or when you choose USB startup.
- If the controller moves or changes, recalibrate. Display rotation, size and window bounds are checked before reusing a layout. Canceling a partly calibrated stick keeps the previous setting.
- Pen capture needs Android 14 or newer. Touch delivery uses [Shizuku](https://github.com/RikkaApps/Shizuku-API) to send Android input service motion commands. This is system-dependent. If Shizuku dies during a drag, the final cancel may not reach Android. Touch the screen or leave PXPlay to clear the contact before restarting.
- Accessibility checks window focus, bounds and root package to limit capture to PXPlay. The app does not record screen images, inspect game text or transmit profiles. Calibration and profiles are stored in private app preferences.

## Development

The Git tag `it-can-be-better` marks **It can be better**, the 0.13 baseline at `7da648d`. The signed APK is kept locally in `artifacts/PSPen-0.13-arm64.apk`.

Use the .NET 11 SDK, Android workload, Android SDK 37 and JDK 21. The physical development target is a Samsung SM-X930 with Android 17 and PXPlay 9.0.0. No emulator is required.

```powershell
dotnet test PSPen.Tests
dotnet build PSPen.Android -c Release
adb devices -l
adb -s <tablet-serial> install --no-incremental -r PSPen.Android/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen.geometry-Signed.apk
```

The build produces a locally signed ARM64 APK. Keep the same signing key for updates. APKs, signing keys and SDK paths are excluded from Git. The app uses C# and native Android views. PSPen.Core contains the gesture engine and controller model. PSPen.Shizuku generates C# bindings for the published Shizuku libraries.
