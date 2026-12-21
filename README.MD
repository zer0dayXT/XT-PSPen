# PSPen

PSPen maps S Pen gestures to the on-screen controls in Sony’s Android PS Remote Play app. The included profile is for Stellaris on PS5. PSPen does not connect to your console or sign in to PlayStation.

## Tap to move experiment · 0.26

The **Before Experiment** tag `before-experiment` points to 0.25 at `2f2c0c2`. This branch imports that version’s settings and writes to separate profile and controller layout keys. To return to the original behavior within 0.26, turn off **Tap to move on the map** under **Edit mappings** and save.

1. Start **▶ PSPen** with the S Pen 19 profile, **Use offline camera map** enabled, and a calibrated hover stick and Cross.
2. With the Stellaris map visible, check the toolbar. **Map auto** means PSPen detected a centered crosshair in successive frames. **Auto · menus** uses ordinary gestures. If capture is protected, press **Map off** to turn on **Map ≈** for approximate movement using your saved calibration. Press **Map ≈** again before navigating menus. The manual override resets on pause.
3. Tap once to move. Tap near the **original screen position** within two seconds for one Cross press. If the pan is still running, PSPen queues Cross until it finishes. A distant or late tap replaces the target. Cross is discarded if tracking fails or the move is interrupted.
4. Under **Edit mappings → Map taps**, adjust **Second tap for Cross** from 0.1 to 5 seconds and **Distance from first tap** from 4 to 80 dp (default 24 dp). The map controls replace plain taps, multi-taps and hover panning only while active. Other gestures remain available.

During automatic tracking PSPen requests the focused Remote Play window via Android Accessibility. Grayscale frames stay in RAM. It looks for bright, opposing strokes around the center and estimates map displacement and scale from matching image patches. It corrects the remaining distance after each short pan, stopping on tracking loss or time and movement limits. Detection is experimental. It can miss a cursor or mistake a similar shape for one. The paused toolbar’s **Check frames** requests one frame without moving the map.

On the SM-X930 with Sony Remote Play, Android returned [secure window error 6](https://developer.android.com/reference/android/accessibilityservice/AccessibilityService#ERROR_TAKE_SCREENSHOT_SECURE_WINDOW). PSPen stops requesting frames for that session. **Map ≈** cannot see the cursor, measure progress or verify the landing. Zoom and speed can affect accuracy.

## First session

1. Start Shizuku on the tablet. In PSPen, tap **Authorize Shizuku**, approve the prompt, then enable **Accessibility → Installed apps → PSPen**. Allow notifications for the stop action.
2. In **Pen diagnostics**, draw with the S Pen and check that the correct gesture appears. Scroll until the test pad is visible and tap **Test touch delivery**. Expect one down, movement, one up and zero cancels. If a cancel appears, retry with your hands and the pen away from the screen for a second.
3. Open Remote Play, connect to the PS5 and use **full-screen landscape**. In Samsung DeX, maximize the app. Keep the on-screen controller visible using Remote Play’s settings. See [Sony’s guide](https://remoteplay.dl.playstation.net/remoteplay/lang/en/ps5_mobile.html).
4. On the Samsung SM-X930 with Remote Play 9.5.0 at 2960 × 1848 and 280 dpi, PSPen has a built-in controller layout. It fills an empty full-screen layout and repairs overlapping targets once, keeping the previous layout in private preferences. On other layouts, tap **Calibrate** on the floating bar. Tap the **Cross** center, the **left stick** center, then its outer rim. You can **Save** this minimal setup or continue to the remaining controls. **Skip** keeps an existing setting. Tap the prompt to move it. Use the same process for the right stick. L3 and R3 share the stick centers. Only use Options with the matching Remote Play panel visible.
5. Press **▶ PSPen**. Check Cross with a tap in a safe menu. With **Stellaris · S Pen 19**, wait for the hover delay (1.5 seconds by default), then move the hovering pen to pan. Hold still to stop.
6. **Pause** returns the S Pen to Remote Play. In S Pen 19, **−** and **+** change **Map** speed by one percentage point below 25% and five points above it. In the original profile they adjust stick sensitivity. Press **▶ PSPen** to resume. **↕** moves the bar. **×** hides it until the next app switch. Tap the notification to stop. Changing apps, rotating or locking the device suspends mapping.

## Stellaris · S Pen 19

The app selects this profile once on first launch after updating. **Switch profile** lets you return to **Stellaris**, the original Sunday layout. Both use the same calibration. The 19 assignments use 16 targets, including both stick centers and rims. Triangle and held Triangle share one target. You can gesture anywhere outside the toolbar. PSPen translates each gesture into touches on the virtual controller.

| S Pen action | PS5 control | Stellaris action |
| --- | --- | --- |
| Tap | Cross | Select or confirm |
| Double tap | Circle | Cancel or back |
| Long press (460 ms) | Square | Contextual shortcut |
| Draw a counterclockwise circle ↺ | Triangle | Play, pause or reset a menu value |
| Draw a clockwise circle ↻ | Hold Triangle (1.2 s) | Change speed |
| Button + swipe left | L1 | Previous tab |
| Button + swipe right | R1 | Next tab |
| Button + counterclockwise turn ↺ | Timed L2 | Zoom out |
| Button + clockwise turn ↻ | Timed R2 | Zoom in |
| Button + tap | L3 | Focus camera |
| Button + double tap | R3 | Toggle map |
| Hover off-center for 1.5 seconds | Left stick | Pan toward the pen at a fixed speed |
| Button + sustained drag | Right stick | Rotate camera or modify values |
| Swipe up | D-pad up | Resources or navigate up |
| Swipe down | D-pad down | Alerts and time or navigate down |
| Swipe left | D-pad left | Empire management or navigate left |
| Swipe right | D-pad right | Outliner or navigate right |
| Touchpad shortcut | Touchpad click | Cycle homeworlds |
| Triple tap | Options | Pause menu |

- **Button** means the S Pen side button. Hold it before touching down and through the gesture. Tap repeatedly near the same spot within 240 ms between taps. PSPen waits for the next tap before sending a single or double tap.
- **Pan toward pen while hovering** is enabled by default. The mint ring follows the pen tip over the game and diagnostic pad. It never intercepts touches. Stellaris keeps its own crosshairs in the middle. Move the hovering pen after the delay to pan toward the tip. Hold still for 160 ms, lift or return to the center to stop. Tap to select at the crosshairs. The center stop area has a radius of at least 8 dp and grows with the dead zone.
- The paused toolbar shows the current mode. Tap **Pan on move** to switch to **Pan continuously** or tap again to switch back. The same choice is available under **Edit mappings → Stick response → Pan only while moving the pen**. It defaults to on for new and existing profiles.
- To restore the original hover behavior, turn off **Edit mappings → Stick response → Pan toward pen while hovering** and tap **Save**. The ring stays centered and moving the pen pans relative to its starting point. Holding still for 160 ms stops panning in this mode.
- **Edit mappings → Stick response → Map speed** sets the target speed for hover and snap from 1% to 100%. At a given zoom, moving the pen farther past the dead zone or changing direction keeps the same stick strength. Farther snaps hold the stick longer. Try 10% for slower movement. If the game ignores small inputs, raise the setting one point at a time. **Drag sensitivity** and **Full travel** adjust button drags independently.
- Swipe anywhere in the game view. With the button held, flick left or right at least 26 dp within 260 ms for L1/R1. Hold a straight drag past 260 ms (480 ms vertically) to use the right stick, then steer freely. Lift to release.
- **Click the button in the air** to interrupt ordinary panning and aim at the point where you pressed it. Release in the air. Once confirmed, the pan finishes even if the pen leaves hover range. Touch down to interrupt it. The stick returns to center and releases, then the full hover delay begins. Tap to select at the crosshairs. Ordinary panning requires fresh movement after the delay, even in continuous mode.
- Draw one continuous loop on the glass, at least 16 dp across, then lift. A small gap or overshoot is fine. Use ↺ for a 100 ms Triangle tap and ↻ for a 1.2 s hold. Start curving immediately when using the button so the gesture stays distinct from a drag.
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

### Zoom with the S Pen

Hold the side button and trace a circle in hover or on the glass. Start curving immediately. Clockwise zooms in and counterclockwise zooms out. One revolution requests 25 percentage points, clamped to 1–100%. The first distinct arc establishes the center. After that each 14.4° changes the request by one point. Reverse to change direction. Release the button or stop turning for 120 ms to stop input. A stationary hover press longer than 460 ms cancels the snap.

The toolbar might show **Zoom ≈54% → 57%**. The first number estimates zoom from the trigger time delivered. The second is your request. The starting estimate for a new profile is 50%. **Zoom strength per circle** defaults to a 120 ms trigger budget per full turn, subject to the configured endpoint timings. PSPen groups steps into short pulses of 32–48 ms spaced at least 150 ms apart. A fast turn can fall short. Releasing stops the command and drops any remaining movement. To restore the original trigger shortcuts, zoom swipes and button + ↻ touchpad binding, disable **Hold the button and circle to zoom** in Edit mappings.

#### Set the zoom range once

1. Pause PSPen and use Remote Play to zoom all the way out. Tap **Tune zoom → At minimum · 1%**.
2. Tap **Start R2 from min**. This sends a real trigger hold. When the game reaches maximum zoom, tap **Stop at maximum**.
3. Tap **Start L2 from max**, then **Stop at minimum** when the game reaches the other end. Tap **Done**. Each hold has a 15-second timeout.
4. If the estimate drifts, return to a known endpoint and mark it again. Edit mappings also allows direct adjustment of the estimated zoom and each trigger time. Timing includes your reaction time and can vary with the game.

### Optional legacy map analysis

With the offline map disabled and **Analyze Remote Play map movement** enabled, the legacy tracker requests the focused Remote Play window through Android's window screenshot API during mapping. It compares reduced grayscale frames in memory and saves numeric measurements locally. No image is saved or transmitted. **Protected** means [Android denied access to secure content](https://developer.android.com/reference/android/accessibilityservice/AccessibilityService#ERROR_TAKE_SCREENSHOT_SECURE_WINDOW). PSPen stops requesting frames for that session. **No frames** covers other access failures. **No track** means there are too few matching features to use the image.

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
2. **Before pressing Start test**, use a finger on Remote Play’s left stick to position a distinctive star near the middle, away from map edges. Keep the zoom fixed. PSPen suggests a duration based on the speed slider and the estimated response at this zoom.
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

- **Repair** appears if saved centers overlap. Follow its shorter list to redo the affected targets, including nearby positions if several targets are clustered. **Skip** keeps an individual target. Check the dots and stick rings at the end, then press **Save**. Both calibration modes edit a temporary copy. **Cancel** or leaving Remote Play discards unsaved changes.
- Sensitivity, dead zone and travel apply only to stick movement. After saving, return to full-screen Remote Play and press **▶ PSPen**. If the diagnostic pad shows **Tap → Cross** but the game ignores taps, **Pause** and choose **Check layout** with Remote Play’s controls visible. Compare the mint dots with the actual button centers and the rings with stick travel. This view swallows touches without editing the layout. Press **Done** to return, or choose **Calibrate** to correct shifted targets. Use **Skip** for targets that already match.
- PSPen handles one simulated contact at a time. Avoid mixing finger presses and active drags. A short hold produces one button press. L3, R3 and the touchpad click use double taps. Grey shortcuts need calibration.
- On Samsung, with snap enabled, PSPen temporarily suspends **Open Air command with Pen button** while the PSPen diagnostics window has focus or mapping is running in Remote Play. This is a tablet setting. PSPen restores it on pause or exit and leaves a previously disabled shortcut alone. If PSPen or Shizuku stops unexpectedly, restore Shizuku access, reopen PSPen, then return Home to finish restoring the setting. To check manually, look under **Settings → Advanced features → S Pen → Air command**.
- If the toolbar is missing, verify full-screen landscape and the connections in PSPen. After an APK update, Samsung may leave Accessibility enabled but disconnected. Toggle PSPen off and back on under Installed apps. Restart Shizuku after reboot. USB is only needed for development or when you choose USB startup.
- If the controller moves or changes, recalibrate. Display rotation, size and window bounds are checked before reusing a layout. Canceling a partly calibrated stick keeps the previous setting.
- Pen capture needs Android 14 or newer. Touch delivery uses [Shizuku](https://github.com/RikkaApps/Shizuku-API) to send Android input service motion commands. This is system-dependent. If Shizuku dies during a drag, the final cancel may not reach Android. Touch the screen or leave Remote Play to clear the contact before restarting.
- Accessibility checks window focus, bounds and root package to limit capture to Remote Play. The app does not record screen images, inspect game text or transmit profiles. Calibration and profiles are stored in private app preferences.

## Development

The Git tag `it-can-be-better` marks **It can be better**, the 0.13 baseline at `7da648d`. The signed APK is kept locally in `artifacts/PSPen-0.13-arm64.apk`.

Use the .NET 11 SDK, Android workload, Android SDK 37 and JDK 21. The physical development target is a Samsung SM-X930 with Android 17 and PS Remote Play 9.5.0. No emulator is required.

```powershell
dotnet test PSPen.Tests
dotnet build PSPen.Android -c Release
adb devices -l
adb -s <tablet-serial> install --no-incremental -r PSPen.Android/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen-Signed.apk
```

The build produces a locally signed ARM64 APK. Keep the same signing key for updates. APKs, signing keys and SDK paths are excluded from Git. The app uses C# and native Android views. PSPen.Core contains the gesture engine and controller model. PSPen.Shizuku generates C# bindings for the published Shizuku libraries.
