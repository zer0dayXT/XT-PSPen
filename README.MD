# PSPen

PSPen turns the S Pen into a controller for PXPlay on Android. The Stellaris profile adds map navigation, camera rotation, zoom and game time controls. A standard gamepad profile is available for other games. PXPlay handles the console connection.

## Start playing

1. Start Shizuku on the tablet. In **PSPen → Setup**, authorize Shizuku and enable **Accessibility → Installed apps → PSPen**. Enable **Notifications** for a stop action outside the game.
2. Use tablet mode outside Samsung DeX. In PXPlay, enable **Show on-screen gamepad layout** and **Show trigger buttons**, disable **Auto hide buttons**, then choose the **PSPen** controller layout with Options and the touchpad.
3. Open a full-screen landscape PXPlay stream. Standard mapping starts automatically when the stream has focus and the controller layout is available. You can turn this off in **Setup → Start with the PXPlay stream**.
4. **Hold the S Pen still on the glass in the top-left 2 × 2 cm for 550 ms** to reveal the toolbar. Use **Hide** to dismiss it. While mapping, it also disappears after nine seconds of inactivity. Change the hold time in **Setup → Hold to reveal**.
5. For high-resolution tracking, choose **Live** and share **A single app → PXPlay**. Android requires [consent for each capture session](https://developer.android.com/media/grow/media-projection#user_consent). **Pause Live** ends sharing. **Resume** uses standard mapping.

PSPen keeps frames in memory. It stores settings, controller targets and numeric calibration data on the tablet. USB can be disconnected while Shizuku is running.

## Stellaris controls

| S Pen action | Default result |
|---|---|
| Tap a point on the map | Move the camera toward that point |
| Tap near the same point again within 2 s | Request Cross (X) |
| Hold for 400 ms and release before 1 s | Square on release |
| Hold for 1 s | R3 once, without Square |
| Hold still for 180 ms, then drag | Rotate the camera with the right stick |
| Start a short straight swipe immediately | D-pad in the direction of the swipe |
| Button + quick flick left or right | L1 or R1 |
| Button + tap or double tap | L3 or Options |
| Triple tap | R3 |
| Hover off-center for 1.5 s | Pan continuously, even with a stationary pen |
| Lift out of hover range after panning, then tap within 2 s | Cross (X) |
| Draw clockwise or counterclockwise | Zoom in or out, 50% per full circle |
| Button + clockwise circle | One Triangle speed hold per full turn |
| Button + counterclockwise circle | Tap Triangle to pause or resume |

Start circles immediately on the glass. The minimum diameter is 1.5 cm. Holding still first and then dragging gives the stroke to the camera until lift. Faster rotation requests more trigger pressure.

**Map auto** uses the center reticle to decide when to aim. **Auto · menus** uses ordinary button mappings. Use **Map lock** only when a map has focus and its reticle went undetected. **Map off** restores direct buttons. When **Fleet ✓** appears, the first tap aims. A separate tap near the destination or center confirms X. Hold for Square or double tap to cancel with Circle. A lost track cancels pending confirmations.

## Adjust the controls

Settings save automatically. Tap the profile name to select, create or duplicate a profile.

- **Overview** has quick adjustments for Live tracking, hover, camera sensitivity and zoom.
- **Movement** separates standard speed, Live speed, hover and camera rotation. Live defaults to 2.5× and allows 0.5×–3.5×. Higher settings raise the speed limit on longer, confidently tracked moves. Braking and confidence limits still apply. Enable **Show Live tracking details** to inspect the target and tracking overlay.
- **Pen gestures** adjusts both hold thresholds, multi-tap windows, button durations and assignments. **Swipes → Swipe distance** defaults to 14 dp (about 25 pixels at 280 dpi) and allows 8–60 dp. Use **Try pen gestures** to test without sending game input. Disable triple tap under **Button assignments** for faster single map taps.
- **Zoom & time** adjusts circle size, zoom per turn, Triangle timing and galaxy size. System and galaxy zoom have separate estimates. If a physical controller changes the zoom, pause PSPen at a known limit and choose **Zoom limits** to correct the estimate.
- **Appearance** saves Andromeda, Infrared or Midnight separately for each profile. The galaxy images are NASA/JPL-Caltech’s [GALEX ultraviolet mosaic](https://www.jpl.nasa.gov/images/pia15416-andromeda/) and [Spitzer infrared mosaic](https://www.jpl.nasa.gov/images/pia26276-the-infrared-face-of-the-andromeda-galaxy/).
- **Setup** manages permissions, automatic start, native analog sticks, the hidden toolbar and profile defaults. Resetting a profile keeps the PXPlay controller layout.

## Troubleshooting

- If the toolbar never appears, check full-screen landscape, Accessibility and Shizuku. Samsung can leave Accessibility enabled but disconnected after an update. Toggle PSPen off and back on under **Installed apps**. Restart Shizuku after reboot.
- If gestures register on the test pad but miss the game buttons, reveal the toolbar, pause and choose **Controller layout**. Compare the dots and rings with PXPlay’s visible buttons and sticks. Choose **Calibrate** if needed. Mark each button center and both stick travel limits. **Skip** keeps an existing target. **Save** commits the updated layout. Rotation or a change to the window bounds can invalidate the saved positions.
- **Pad · Smooth** indicates native stick and trigger support. If the temporary Shizuku gamepad cannot start, PSPen can use PXPlay touch targets. Avoid simultaneous finger gestures on active simulated touches. Pause before using PXPlay directly.
- While mapping uses the pen button, PSPen temporarily suspends Samsung’s **Open Air command with Pen button** shortcut. Pause or leave the stream to restore the previous setting. After an unexpected shutdown, restore Shizuku access and reopen PSPen. The system setting is under **Advanced features → S Pen → Air command**.
- A stationary background or motion at a system boundary can obscure travel. Keep tilt and zoom steady during each tap move. The displayed zoom and final alignment error are estimates.

## Development

Use .NET 11, the Android workload, Android SDK 37 and JDK 21. The development tablet is an Android 17 Samsung SM-X930 with PXPlay 9.0.0 at 2960 × 1848 and 280 dpi. Use a physical device. Pause mapping before replacing the APK.

```powershell
dotnet test PSPen.Tests -c Release
dotnet build PSPen.Android -c Release
adb devices -l
adb -s <tablet-serial> install --no-incremental -r PSPen.Android/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen.geometry-Signed.apk
adb -s <tablet-serial> logcat -s PSPen:I
```

The app label is PSPen. The Android package and signing identity stay the same as Geometry 12 so upgrades retain profiles and controller calibration. Keep APKs, signing keys, SDK paths, recordings and screenshots out of Git.

**PSPen.Core** contains gesture recognition, game presets, tracking and the movement model. **PSPen.Android** contains the native C# views, Accessibility service, gamepad and video capture. **PSPen.Shizuku** generates C# bindings for the published Shizuku libraries.

See the [Geometry 12 guide and version history](https://github.com/zer0dayXT/XT-PSPen/blob/geometry-12/README.MD), [tracking model](camera_lab/geometry7/README.md), [shadow comparisons](camera_lab/geometry10/README.md), [analog calibration](camera_lab/geometry11/README.md) and [galaxy zoom measurements](camera_lab/geometry12/README.md).
