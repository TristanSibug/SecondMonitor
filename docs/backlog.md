# Backlog

## Pending checks

- [ ] **Q01 · Android behavior.** Portrait orientation works on the tested tablet. The remaining checks cover the reconnect notice, lock and unlock, and returning to video without stale input.
- [ ] **Q03 · Recovery after Windows sleep.** On v1.6.1 the tablet stayed on “Waiting for Windows PC” for over four minutes after wake, even after stopping and starting the stream. Retest the ADB and GPU recovery changes with USB connected. Confirm that video and touch return on the same display without restarting either app or reconnecting the cable.
- [ ] **Q06 · Test the next Android update in place.** Keep this reminder in every backlog review until the test passes. Leave v1.2 installed. When the next signed APK is ready, run Setup and select **Install or update the tablet app over USB**. Verify the new version, saved settings, video and touch without uninstalling. See the [upgrade checks](app-acceptance.md#q06--apk-and-distribution).

## Later verification

- **Q02 · Compatibility across versions.** Keep running automated protocol and codec tests. Leave the four combinations of old and new Windows and Android apps for a future automated or assisted test.
- **Q08 · Hardware coverage.** Check other Android devices, Windows versions, GPUs and display layouts as hardware becomes available.
- **Q10 · Reproducible builds and Windows signing.** Keep the automated build checks. Windows code signing remains deferred.

## Features with no planned work

- **F01 · Wireless streaming** with secure pairing and reconnection over local Wi-Fi.
- **F02 · Multiple simultaneous tablets** with independent displays and input.
- **F05 · HEVC / H.265** with H.264 fallback for older hardware.
- **F06 · AV1** encoding and decoding on supported devices.

## Closed checks

- **Q07 · Website review** is complete.
- **Q04 · Extended streaming test**, **Q05 · Manual Windows test matrix** and **Q09 · Formal benchmarks** are out of scope.

The [acceptance guide](app-acceptance.md) retains the test procedures for reference.
