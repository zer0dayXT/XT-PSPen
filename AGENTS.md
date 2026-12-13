# PSPen development notes

## Working agreement

- Use C# and native .NET for Android. The Shizuku project binds published Maven artifacts. Keep handwritten Java out of the app.
- Use the physical Samsung tablet over USB. No emulators. The user tests Stellaris manually. Do not send test input to a live PS5 session or interrupt active play. Use PSPen's diagnostic pad for synthetic input.
- Commit and push incremental milestones to the working branch. Verify the branch, upstream and working tree first. This work started on `codex/pspen`. Preserve user changes, calibration, profiles and signing identity. Keep APKs and machine-specific settings out of Git.
- Read `README.MD` for current controls. Keep it and the in-app help consistent with changes. Preserve all controller functions and provide a way to switch back to earlier profiles.

## Build and install on Windows

The verified setup uses PowerShell 7, .NET SDK 11.0.101, Android workload 37.2.31, Android SDK 37 and JDK 21. Android 14 is the minimum for the stylus capture API. The target tablet is a Samsung SM-X930 with Android 17 and ARM64. The SDK's adb.exe may be absent from PATH.

```powershell
git status -sb
dotnet workload list
dotnet test PSPen.Tests
dotnet build PSPen.Android -c Release
$adb = 'C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe'
$tablets = @(& $adb devices -l | Where-Object { $_ -match '^\S+\s+device\s+.*model:SM_X930\b' })
if ($tablets.Count -ne 1) { throw 'Check adb devices -l and identify the intended physical tablet.' }
$serial = ($tablets[0] -split '\s+')[0]
$apk = 'PSPen.Android/bin/Release/net11.0-android/android-arm64/com.zer0dayxt.pspen-Signed.apk'
& $adb -s $serial install --no-incremental -r $apk
Start-Sleep -Seconds 2
& $adb -s $serial shell am start -W -n com.zer0dayxt.pspen/.MainActivity
```

Select the serial from the device list directly when unambiguous. Check editor and gameplay state before updating. An update restarts the mapper. Avoid uninstalling or clearing data. The local Release APK uses the SDK's local signing identity. Do not use the obsolete RunAOTCompilation flag with .NET 11 CoreCLR. For a compile-only pass after restore, run `dotnet build PSPen.Android -t:Compile --no-restore`. Use a full build for device testing.

Verify the installed bytes with `Get-FileHash $apk` and compare against `adb -s <serial> shell sha256sum <base-apk-path>` using the path returned by `pm path com.zer0dayxt.pspen`. Put versioned handoff copies under ignored `artifacts/`.

## Input path and invariants

- `PenService` checks the focused window on display 0 and restricts interception to `com.playstation.remoteplay` in maximized landscape. It requests only the stylus source while mapping is active. The tablet reports separate pen and finger devices. Validate the pointer tool. Keep normal finger events routed to Remote Play.
- Samsung DeX can launch Remote Play in a small portrait or split window. Check the actual accessibility frame, especially when 16 calibration targets are saved but the overlay prompts for calibration. Calibration uses normalized display positions and a matching display size, rotation and window frame. Use DisplayManager for rotation. Reading Display directly on the accessibility service threw UnsupportedOperationException on this tablet.
- `PenReader` converts Android MotionEvents to `Gestures` in dp and monotonic milliseconds. `Controller` translates signals to calibrated screen pixels. Stick input starts at center, persists through motion and ends on lift or cancellation. Keep edge swipe thresholds independent of stick dead zone. Never fire a tap after an incomplete swipe.
- The user confirmed that a short Triangle press pauses or resumes Stellaris and a held Triangle changes speed. Pen hold recognition and output duration are separate. A 55 ms tap after a long pen press cannot change speed. Keep true DOWN/UP holds, timed Speed output, and cancellation distinct. L3, R3 and touchpad click use double taps. Do not turn those into single holds.
- `TouchOutput` serializes Shizuku Binder commands for touchscreen motionevent. Coalesce only adjacent MOVE samples. Interrupt pending delays on cancel. Android accessibility dispatchGesture can be cancelled by incoming pen events. Physical finger contacts can also interrupt a simulated touch. Keep finger toolbar output after lift. This design handles one simulated contact at a time.
- Stored profiles and calibration use source-generated JSON in private preferences. Keep persisted enum identifiers stable. Supply defaults and test migration before adding required bindings. Add new profiles once without overwriting existing names or reselecting them at every start.

## Troubleshooting and verification

```powershell
& $adb -s $serial shell ps -A | Select-String 'shizuku_server|pspen|remoteplay'
& $adb -s $serial shell dumpsys accessibility | Select-String 'Bound services:|Binding services:|A11yWindow.*PS Remote Play.*focused=true'
& $adb -s $serial shell dumpsys window | Select-String 'mCurrentFocus|Window #\d+ Window\{.*PSPen controls'
& $adb -s $serial shell dumpsys input | Select-String 'InputFilterEnabled|TouchStatesByDisplay' -Context 0,4
& $adb -s $serial logcat -v threadtime -T 1 | Select-String 'PSPen   :|Inject motion|ViewPostIme pointer|mCurrentMotionEventRaw|Inconsistent event|FATAL EXCEPTION'
```

- Shizuku manager running does not imply the server is running. Check for `shizuku_server`. The 13.6 manager shows its USB start command, which points at the current installation's lib/arm64/libshizuku.so. Package paths and PIDs change. Older start.sh instructions did not work here. Leave permission decisions to the user.
- Samsung sometimes leaves PSPen enabled but stuck under Binding services after APK replacement. Check Bound services and the in-app status. Restart the already-authorized PSPen service under Accessibility → Installed apps if needed. Avoid rewriting the system accessibility list or changing unrelated services.
- Test tap, hold and drag on the diagnostic pad with the pen and palm clear. Confirm one down and one up, no cancellation, and distinct short and long durations. Use the actual visible pad bounds for ADB stylus swipes. Never reuse absolute tap coordinates from another window or session.
- During user testing correlate Shizuku's current PID in InputDispatcher with Remote Play's current PID in ViewPostIme (0 down, 1 up, 3 cancel) and GestureDetector action 2 (move). Samsung may omit individual injected MOVE lines. A raw STYLUS entry while paused differs from a mapped virtual FINGER contact, observed as device −1. Check filter, focus and timestamps together. A stylus MOVE mismatch was observed when pausing, outside completed injected contacts.
- Controller delivery to the Android app does not prove a specific PS5 action. Report verified device observations and remaining gameplay checks separately. Keep logs scoped to the test and stop temporary monitors when the test ends.
