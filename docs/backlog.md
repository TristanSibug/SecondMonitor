# Backlog

## Release checks and build tools

- [ ] **Q06 · Test an Android update in place.** Include this reminder in every backlog review until the test passes. Leave v1.2 installed on the tablet. When the next signed APK is ready, run Setup, choose **Install or update the tablet app over USB** and confirm the new version opens, keeps the tablet settings and streams without an uninstall. See the [upgrade checks](app-acceptance.md#q06--apk-and-distribution).
- [ ] **Group the three release files by Windows version.** Have the builder create a folder such as `installer\output\v1.6\` for the installer, portable EXE and standalone APK. Keep earlier versions in their own folders.
- [ ] **Keep one build script at the repository root.** Keep `build-installer.bat` as the single entry point for all three files. Retire `build-exe.bat`, `build-single-file.bat` and `build-apk.bat` and update the build instructions and automated checks that use them.

## Deferred work

- **F01 · Wireless streaming** and **F05 · HEVC / H.265** have a [separate shortlist](next-week.md).
- **Q07 · Website review** stays on hold until requested. See the [website checks](app-acceptance.md#q07--website-deferred).

## Low priority

- **F06 · AV1** — revisit when more target tablets support low-latency hardware decoding.

## Longer term

- **F02 · Multiple simultaneous tablets** — give each tablet its own display, stream and input routing.
