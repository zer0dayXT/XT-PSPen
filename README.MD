# PSPen

PSPen maps S Pen gestures to the on-screen controls in Sony’s Android PS Remote Play app. The included profile is for Stellaris on PS5. PSPen does not connect to your console or sign in to PlayStation. A tap presses the mapped controller button regardless of where you tap. It does not aim a cursor at the tapped object.

## First session

1. Start Shizuku on the tablet. In PSPen, tap **Authorize Shizuku**, approve the prompt, then enable **Accessibility → Installed apps → PSPen**. Allow notifications for the stop action.
2. In **Pen diagnostics**, draw with the S Pen and check that the correct gesture appears. Scroll until the test pad is visible and tap **Test drag**. Expect one down, movement, one up and zero cancels. **Test △ tap** and **Test △ hold** send short and long touches to the pad. If a cancel appears, retry with your hands and the pen away from the screen for a second.
3. Open Remote Play, connect to the PS5 and use **full-screen landscape**. In Samsung DeX, maximize the app. Keep the on-screen controller visible using Remote Play’s settings. See [Sony’s guide](https://remoteplay.dl.playstation.net/remoteplay/lang/en/ps5_mobile.html).
4. Tap **Calibrate** on the floating bar. Tap the **Cross** center, the **left stick** center, then its outer rim. **Done** saves this minimal setup. Each completed target is saved immediately. **Skip** keeps an existing setting. Tap the prompt to move it. Use the same process for the other controls, including the right stick. L3 and R3 share the stick centers. Only use Options with the matching Remote Play panel visible.
5. Press **▶ PSPen**. Test a tap and hold a drag away from the screen edges. Lifting the pen should stop movement. Check that Cross does what you expect in a safe menu before playing.
6. **Pause pen** returns the S Pen to Remote Play. **↕** moves the bar. **×** hides it until the next app switch. Tap the notification to stop. Changing apps, rotating or locking the device suspends mapping.

## Stellaris · S Pen + touch

Version 0.3 adds and selects this profile once. **Switch profile** returns to the previous Stellaris profile. Both use the same calibration. Keep the S Pen on the map and use a finger for time, tabs or zoom. You can also use the pen on the toolbar and your finger directly on Remote Play’s native controller.

**Time controls** use the calibrated Triangle button. Tap **△ Play/Pause** once to pause or resume the simulation. Tap **△ Speed** once for a 950 ms Triangle hold. If Stellaris treats it as a tap, increase **Edit mappings → Speed hold**. Follow the in-game prompts to select a speed. **Pause pen** stops only the mapper.

| Gesture | Output |
| --- | --- |
| Tap | Cross |
| Hold still for 360 ms and keep the pen down | Triangle down until lift. Lift just after recognition for a tap, or keep holding for speed |
| Double tap | Circle / back |
| Hold the S Pen button while tapping | Square / shortcut |
| Drag from the interior | Left stick |
| Hold the S Pen button while starting a drag | Right stick |
| Swipe from a green edge band | D-pad in swipe direction |
| − Zoom / + Zoom | L2 / R2 |
| ‹ Tab / Tab › | L1 / R1 |
| Focus / Map | L3 / R3 |
| Touchpad / Menu | Touchpad click / Options |

**Edit mappings** lets you disable any binding with **Off**, tune sensitivity, dead zone, travel and axis inversion, edit eight shortcut slots and restore defaults. Save changes to the current profile or use **Save as** to make a copy. Turn DoubleTap off to remove the single-tap delay (200 ms in S Pen + touch, 240 ms in classic). Calibration belongs to the controller layout and is shared by all profiles.

## Swipes and floating shortcuts

1. In Remote Play, tap **Pause pen → D-pad setup**. With the virtual controller visible, tap the four D-pad buttons as prompted (Up, Down, Left, Right). These settings are shared with regular calibration.
2. Tap **▶ PSPen**. Put the pen down inside a green band without holding its side button. Move at least 20 dp in the desired direction. For example, start in the left band at mid-height and swipe up for D-pad Up. Each stroke sends one press. Starting in the middle moves the stick. The label next to **↕** briefly shows what was recognized.
3. Use **PSPen → Edit mappings → D-pad swipes** to change the band width (96 dp by default) or hide the guides. The diagnostics pad always shows the bands for practice.
4. With **Pause pen** visible in Remote Play, tap a shortcut such as **‹ Tab** on the floating bar. **↕** moves the bar. Gray shortcuts need **Pause pen → Calibrate**. Skip other controls to keep them unchanged. Use **Edit mappings → Floating shortcuts** to assign the slots and save. **Off** hides a slot.

## Practical limits

- PSPen handles one simulated contact at a time. Lift the pen before using a finger. S Pen presses on ordinary toolbar buttons last until lift. Finger shortcuts send their press after lift to avoid conflicting with the physical touch. Use the native controller for continuous finger presses. L3, R3 and touchpad clicks use double taps.
- Check **Pen diagnostics** if the side button is intercepted by Samsung Air Command. You can remap the ordinary drag to the right stick or use a different gesture for Triangle.
- If the toolbar is missing, verify full-screen landscape and the connections in PSPen. After an APK update, Samsung may leave Accessibility enabled but disconnected. Toggle PSPen off and back on under Installed apps. Restart Shizuku after reboot. USB is only needed for development or when you choose USB startup.
- If the controller moves or changes, recalibrate. Display rotation, size and window bounds are checked before reusing a layout. Canceling a partly calibrated stick keeps the previous setting.
- Pen capture needs Android 14 or newer. Touch delivery uses [Shizuku](https://github.com/RikkaApps/Shizuku-API) to send Android input service motion commands. This is system-dependent. If Shizuku dies during a drag, the final cancel may not reach Android. Touch the screen or leave Remote Play to clear the contact before restarting.
- Accessibility checks window focus, bounds and root package to limit capture to Remote Play. The app does not record screen images, inspect game text or transmit profiles. Calibration and profiles are stored in private app preferences.

## Development

Use the .NET 11 SDK, Android workload, Android SDK 37 and JDK 21. The physical development target is a Samsung SM-X930 with Android 17 and PS Remote Play 9.5.0. No emulator is required.

```powershell
dotnet test PSPen.Tests
dotnet build PSPen.Android -c Release
adb devices -l
adb -s <tablet-serial> install --no-incremental -r PSPen.Android/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen-Signed.apk
```

The build produces a locally signed ARM64 APK. Keep the same signing key for updates. APKs, signing keys and SDK paths are excluded from Git. The app uses C# and native Android views. PSPen.Core contains the gesture engine and controller model. PSPen.Shizuku generates C# bindings for the published Shizuku libraries.
