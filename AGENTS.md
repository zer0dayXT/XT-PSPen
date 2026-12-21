# PSPen development notes

- Work in native C# with .NET 11 for Android. Use the connected physical Samsung SM-X930 for Android checks. The user tests gameplay. Build and install commands are in [README.MD](README.MD).
- The PXPlay port is on `codex/pspen-pxplay`. Push completed milestones to origin. The `before-experiment` tag marks the earlier Sony build. Keep APKs, SDK paths, signing material and screenshots out of Git.
- The working configuration was PXPlay 9.0.0, Android 17, full-screen landscape at 2960 × 1848 and 280 dpi, outside Samsung DeX. DeX showed the menu but an empty controller even with Auto hide buttons off. Keep the PSPen layout selected. The Standard template alone lacks the added Options and touchpad targets.
- Check the stream with `adb shell dumpsys activity psplay.grill.com/com.grill.psplay.RemoteActivity`. Look for a populated `gamepadRootView` and the video surface. The video starts at Y=91 but controller positions are relative to the whole display. Never reuse Sony targets or camera measurements.
- Use `adb logcat -s PSPen:I` for the controller count, active mode, requested and delivered timing, measured motion and estimated residual error. **Check frames** on the paused toolbar tests window capture without sending game input. A stationary match count alone does not demonstrate a successful move.
- Keep frames in memory. The small gray center reticle can disappear in the downsampled frame. Verify both empty space and the highlighted gold reticle over an object. Map movement is opposite to the observed translation of the stars.
- Pause mapping before replacing the APK so the stick is released and the Samsung Air command preference can be restored. Preserve the existing signing identity and install with `-r` to retain settings.
