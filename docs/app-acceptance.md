# App acceptance checks

The local release builder packages Android 1.2 (code 3). The Windows CI
compatibility installer uses the checksum-pinned 1.1 (code 2).
The 1.2 source reconstructs observable 1.1 behavior
from the published package and extends the older checked-in implementation.
The exact 1.1 source was unavailable. Preserve existing installations when testing.
Use a separate test device or emulator for a development build with a different
signing identity. Never silently remove an installed APK to force an upgrade.

## Development build checks

- With the older APK 1.1, verify normal video without an update warning. Enabling
  audio should produce an explanatory log entry and keep video running.
- With both new builds, play a stereo clip. Verify opt-in, mute, delay,
  change of Windows playback device, Stop, USB reconnection and tablet sleep.
  Check that old audio does not replay and the PC volume stays unchanged.
- Check Android size overrides in both orientations. Auto-match must skip the
  primary monitor, detached displays and unsupported orientations. Changing
  the resolution manually should stick until the next connection.
- Reset calibration at one resolution, then verify another resolution retains
  its correction. Inspect, rename and reset an offline profile, cancel a
  deletion and verify that deleting it leaves its calibration in place.
- Export settings, change a value, import and confirm the value is restored.
  Cancel a second import. A truncated file must be rejected without changes.
- Change displays or disconnect the tablet while a benchmark recommendation
  is open. Verify accepting a stale result leaves preferences unchanged.
- Filter, copy and clear activity entries. On encoder failure, verify **Use CPU**
  unlocks only when stopped and selects Standard capture with libx264.

## Using the new controls

- **Tablet and tools → Choose tablet** remembers a specific authorized tablet.
  Automatic selection needs exactly one authorized device. Connect two devices,
  switch the selection while stopped and confirm the other device never receives
  the stream. USB changes wake detection. A slower poll covers missed events.
- **Start when saved tablet connects** requires a matching device profile and
  secondary display. Stop and reconnect the cable to test it. Ensure the tablet
  is detected as disconnected before reconnecting.
- Under **Advanced settings → Streaming**, enable **Live performance dashboard**
  before starting. Check that the chart clears on Stop and that tablet FPS and
  skipped frames disappear when tablet reports expire. Open **Tablet and tools >
  Tests and diagnostics > Stream details**. GPU capture should explain why it
  cannot report separate timings. On Standard capture, **Encode + I/O** includes
  the FFmpeg pipes and buffering. Compare PC misses per sample with tablet skips
  per decoder report separately.
  With adaptive bitrate on, induce sustained congestion.
  Confirm the new rate appears in the log while the same USB socket and input
  stream remain active. Watch for a brief pause and verify clean video afterwards.
- Compare **Streaming benchmark** while stopped with **Test live stream (15 s)**
  while streaming. The first compares encoders using synthetic content. The
  second samples the current setup. Disconnect halfway and check that partial
  results are discarded. A legacy APK should show PC results with no decoder
  acknowledgments. With a new APK, check median and p95 for acknowledged frames.
- Start video with input enabled. Select **Calibrate touch**, tap the five targets
  and confirm the proposed correction. Check **Test Windows touch** at each edge
  after restarting. Cancel with Esc and try inconsistent taps. Both should keep
  the previous correction. Verify independence across devices and resolutions.
- Check stylus hover, pressure in a Windows Ink app, lift and hover exit. Confirm
  finger swipes and pinch still work. Disable pressure or use a legacy host to
  exercise ordinary touch fallback. Cancel a stroke and disconnect mid-drag.
- **Forward tablet keyboard to PC** sends printable BMP text to the focused app
  only when both ends opt in. Use trusted devices. Display only blocks all input.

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
Annex B data, touch, mouse fallback and the signed -1 goodbye. Verify the new APK defaults to ordinary stylus touch when a legacy host ignores
its greeting. On the new pair, verify pressure and hover, then disable pressure
and verify touch again. Keep keyboard forwarding off except during its test.

### Q03 — Recovery

The Java runner simulates 1,000 input sessions. The .NET runner checks 100
resume cycles and retry limits. Also unplug and reconnect a real tablet 20 times
during drags, kill the test encoder mid-stream, and disconnect or resize the
selected monitor. Exercise two monitors of equal resolution. Fail on the wrong
desktop, stuck button, duplicate process, unexplained stream freeze or stale tap.

While streaming, put Windows to sleep with the cable connected. Unlock the PC
and confirm that video and touch return on the original display without a
manual restart. Repeat with **Pause at Windows display timeout** on and off.
Stop while the app is restoring the display and verify that it stays stopped.
If the tablet stays on “Waiting for Windows PC”, record when the Activity log
first shows the ADB server change (if any), “Tablet detected”, “Tablet connected”
and the first decoder report. If detection stalls, compare `adb devices` with
`adb -P 15037 devices` only when the log says the alternate server is in use.
Check whether the same tablet appears as `device` on either port.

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

The Windows test builds Setup with a temporary key in a disposable checkout.
It checks that the release builder rejects the wrong certificate and packages
a non-debuggable APK when the certificate matches. The test APK stays on the
runner. The downloadable CI compatibility build uses Android 1.1.

Build the release locally with `build-installer.bat`. Confirm the matching
folder under `installer\output` contains the installer, portable EXE and
signed APK. For Windows 1.6.2, look in `v1.6.2`. Run `tests/release-files.ps1`
to check patch folders and rollback with temporary files. To check a candidate
independently, run
`python3 .github/scripts/check-app-release.py --tools "$ANDROID_HOME/build-tools/36.0.0" candidate.apk`.
The check requires the published certificate and rejects a debuggable APK.

For the [pending upgrade test](backlog.md), leave Android 1.2 installed and
record a tablet setting such as the display mode. Install the next signed
version through Setup over USB. Check the installed version with **Identify
tablet**, then verify the setting, video and touch. Record both versions and
the result. Reinstalling the same version does not exercise a version upgrade.

### Q07 — Website

Open the home, setup and downloads pages at 320, 390, 768 and 1280 CSS pixels.
Check for horizontal scrolling in both themes. Use the keyboard to skip to
content, switch themes, navigate feature tabs, open all four screenshots,
expand FAQ entries and follow the setup guide links. Reload and navigate
between pages to check the theme preference. Repeat with reduced motion.

Compare the three download links, file sizes and version labels with the
latest GitHub release. Run `.github/scripts/sync-website-downloads.py` with
the release JSON and check that an up-to-date page stays unchanged.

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
