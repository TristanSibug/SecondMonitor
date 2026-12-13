# App acceptance checks

The development APK is 1.2 (code 3). The Windows installer still packages the
checksum-pinned 1.1 (code 2). The 1.2 source reconstructs observable 1.1 behavior
from the published package and extends the older checked-in implementation.
The exact 1.1 source was unavailable. Preserve existing installations when testing.
Use a separate test device or emulator for a development build with a different
signing identity. Never silently remove an installed APK to force an upgrade.

## Using the new controls

- **Tablet and tools** reads one authorized ADB device. Identify shows the device
  model, OS, physical dimensions and app version. Match selects a supported
  landscape mode on a secondary display. Inspect the selection before applying it.
- Save and load device profiles explicitly. The optional saved-tablet trigger
  requires a matching secondary monitor identity. After pressing Stop, disconnect
  until the next poll before reconnecting. Profiles do not enable keyboard text.
- Under **Advanced settings**, fallback and adaptive bitrate start disabled.
  Fallback retries Standard capture and CPU encoding for the current run.
  Adaptive bitrate uses time blocked writing to USB as a congestion signal.
  Changing the bitrate restarts FFmpeg and reconnects the tablet, which can cause
  a visible interruption. The original bitrate is the upper limit.
- Check **Show FPS number** for PC throughput. Missed slots count overdue Standard
  capture opportunities. Decoder skips are reported separately on the tablet.
- Press Android Back to open the tablet menu. Display controls scaling, brightness
  and offsets. Test touch shows mapped video coordinates locally and suppresses
  forwarding until Back. Stylus-only mode ignores fingers. Pressure maps to a
  Windows touch contact, and hover moves the cursor. This does not emulate a native pen device. During streaming, use **Tablet and tools → Test Windows touch** for a one-minute target on the streamed display.
- External keyboard forwarding is limited to printable BMP text and requires
  opt-in on both ends. It types in the focused Windows app. Use only with trusted
  devices. Display only disables input. Leave pressure disabled on legacy PCs.

## Test matrix

### Q01 — Android

Run `bash android/tests/run.sh` with a JDK on PATH. Verify delayed notices,
grace periods, invalid frame sizes, bounded queues and closure. Then run
`cd android && bash gradlew assembleDebug`. On Android, confirm a startup
hint after five seconds, no full-page reconnect UI, a small top-center notice
after three seconds of connection loss, and no labels after decoded video
returns. Verify the default ten-second reconnect and seventy-second startup
deadlines separately from Keep waiting. Pause, rotate, lock and unlock while
receiving frames. Confirm one active decoder and no stale input.

### Q02 — Wire compatibility

Run `dotnet run --project tests -c Release -- --ffmpeg`. Exercise both encoder
header modes and verify the first frame arrives before EOF. Pair released and
candidate PC builds with released and candidate APKs in all four combinations.
Use defaults for mixed versions. Verify big-endian dimensions, size-prefixed
Annex B data, touch, mouse fallback and the signed -1 goodbye. Enable pressure
and keyboard text only for the new pair. Verify legacy touch after disabling both.

### Q03 — Recovery

The Java runner simulates 1,000 input sessions. The .NET runner checks 100
resume cycles and retry limits. Also unplug and reconnect a real tablet 20 times
during drags, kill the test encoder mid-stream, and disconnect or resize the
selected monitor. Exercise two monitors of equal resolution. Fail on the wrong
desktop, stuck button, duplicate process, unexplained stream freeze or stale tap.

### Q04 — Soak

Stream moving content for four hours at 1080p60. At five-minute intervals record
PC and FFmpeg private bytes, CPU, handles and threads, along with Android PSS
from `adb shell dumpsys meminfo com.example.secondmonitor`. Include sleep and
wake once per hour. Investigate persistent post-warmup growth, increasing delay,
an unplanned disconnect or resources left after Stop. Repeat with GPU capture.

### Q05 — Windows

Run the .NET tests and publish win-x64. Use the Windows workflow to compile Inno
Setup. On a clean Windows VM, install, run Check setup, start, minimize, activate
a second instance, restart from the tray, stop, upgrade and uninstall. Verify
startup preferences, settings backup and saved monitor identity. Check the UI at
100%, 150% and 200% scaling in both themes and with keyboard-only navigation.

### Q06 — APK and distribution

CI builds the debug APK and validates package, version and signature. Use
`python3 .github/scripts/check-app-release.py --tools "$ANDROID_HOME/build-tools/36.0.0" candidate.apk`
on a signed release build. The default gate requires the published certificate
and rejects a debuggable replacement. Verify an in-place upgrade on a test
device containing 1.1 and retain its settings. A development signature is
allowed only in the separate development check. Existing Windows CI still
downloads the original APK. Switch packaging only after the upgrade test.

### Q07 — Website, deferred

In a later website task, open the three pages at 320, 390 and 1280 CSS pixels.
Check themed navigation, keyboard focus, anchors and download asset metadata
against the published release. No website checks are part of these app changes.

### Q08 — Hardware

Record exact models, OS versions, drivers, cable and modes for every result.
Include Windows 10 and 11, Android 5.0 and a recent Android device, Intel,
AMD and NVIDIA, and both physical and virtual displays. Test negative origins,
mixed DPI, same-resolution monitors, portrait, Fit, Fill and Stretch. Check
corners and center against a target, two-finger pinch and cancellation. Record
unsupported combinations separately from failures.

### Q09 — Benchmarks

Use identical hardware, content, resolution, frame rate and bitrate for old and
new builds. After warm-up, run three 60-second trials. Record median and p95
time to first frame, PC capture-to-send time, actual FPS, bitrate, missed slots,
decoder skips and CPU. Film both screens and a shared clock with a high-speed
camera for end-to-end delay. PC timing alone omits decoding and display latency.

### Q10 — Reproducibility

Follow the build commands on a clean checkout with .NET 10, FFmpeg, ffprobe,
JDK 25, Android platform 37.0 and Build Tools 36. Compare the documented stream
format with the framing tests. Check that the Windows installer version agrees
with the project and the signed APK matches its declared version and signer.
Check the final source status for unintended generated files. For Windows
distribution, sign the final executable before packaging and sign the installer
after compilation using a trusted certificate. Verify both with Windows
Authenticode tools. The current workflow produces unsigned Windows artifacts.
