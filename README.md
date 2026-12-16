<p align="center"><img src="Logo.png" width="180"></p>
<h1 align="center">Second Monitor</h1>

<p align="center">
  <b>Turn your Android tablet into a real extended monitor and touchscreen for your Windows PC, over a USB cable, with low latency.</b>
</p>

<p align="center">
  <img alt="Android 5.0+" src="https://img.shields.io/badge/Android-5.0%2B-3DDC84?logo=android&logoColor=white">
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="Wired USB" src="https://img.shields.io/badge/link-USB%20(adb)-lightgrey">
</p>

<p align="center">
  Windows &middot; Android tablets &middot; C# + Java &middot; H.264 over USB
</p>

<p align="center">
  <a href="../../releases">Download</a> &middot;
  <a href="#install">Install</a> &middot;
  <a href="#use">Use</a> &middot;
  <a href="#how-it-works">How it works</a> &middot;
  <a href="#options">Options</a> &middot;
  <a href="#build-from-source">Build</a> &middot;
  <a href="#troubleshooting">Troubleshooting</a>
</p>

---

Use an Android tablet as a real **extended display** for a Windows PC over a **USB cable**.
The PC streams H.264 video to the tablet, and the tablet works as a real **touchscreen** (swipe to scroll, pinch, multi-finger).
No account, no subscription, no expiry.

<p align="center"><img src="UI.png" width="480" alt="Second Monitor v1.5.3 for Windows while streaming to a connected tablet"></p>

## How it works

```mermaid
flowchart LR
    subgraph PC["Windows PC"]
        VD["Virtual display<br/>(second monitor)"] --> CAP["Screen capture"]
        CAP --> ENC["ffmpeg encoder<br/>H.264 (CPU or GPU)"]
        INJ["Touch injection<br/>(multi-finger)"]
    end

    subgraph TAB["Android tablet"]
        DEC["MediaCodec<br/>H.264 decoder"] --> SURF["Full-screen<br/>surface"]
        SURF --> TCH["Touch events<br/>(every finger)"]
    end

    ENC -- "video over USB (adb reverse)" --> DEC
    TCH -- "touch events" --> INJ
    INJ -.-> VD
```

The PC streams the virtual monitor as H.264 video over the USB cable, and the tablet draws it with its
hardware decoder. Your finger touches travel back over the same cable and Windows treats them as a real
touchscreen.

## Features

- Wired, low-delay streaming (about 60-110 ms at 1280x800, 60 fps in testing)
- Works on old tablets: the tablet app supports **Android 5.0+** and uses the hardware decoder
- Real touchscreen input: Windows sees genuine touches, so swiping scrolls lists and pinching zooms.
  Can be switched to plain mouse mode (single finger = left click and drag)
- Connect the virtual monitor when you need it, and disconnect it when you are done.
  Disconnecting removes it from the active Windows desktop so windows no longer
  remain on an unused display
- Choose separately whether to reconnect the saved monitor and stream on launch
- Remember the monitor's resolution and desktop position across disconnects and
  app restarts
- A settings window: pick the monitor, resolution, encoder and frame rate. No command line
- Encoder choices: **CPU (libx264)**, AMD (AMF), Intel (QSV), NVIDIA (NVENC)
- Screen capture choices: **GPU capture** (ffmpeg `ddagrab`, recommended for the tested setup)
  or **Standard** (compatibility fallback)
- Optional automation: start with Windows, start streaming by itself, live in the system tray,
  and open the app on the tablet automatically when it is plugged in

## What you need

On the PC:
- **Windows 10 or 11, 64-bit**
- **Administrator permission** to install the PC app and virtual display driver
- **Internet access** for installing missing dependencies through winget (Windows App Installer)

The recommended setup executable offers to install the dependencies below automatically.
For a portable/manual installation, install them yourself:

- **.NET 10 Desktop Runtime** (the .NET 10 SDK includes it) - [link](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- **ffmpeg**, a recent [build](https://github.com/ffmpeg/ffmpeg) (6.0 or newer for GPU capture).
  Put `ffmpeg exe` next to `SecondMonitor.exe` or in your PATH
- **adb** (Android platform-tools) in your PATH -
[link](https://developer.android.com/tools/releases/platform-tools)
- A **virtual display driver** that adds a second monitor, for example
  [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver).

  **`winget install --id=VirtualDrivers.Virtual-Display-Driver -e`**

On the tablet:
- **USB debugging** turned on (Settings > About > tap Build number 7 times, then Developer options)
- Accept the PC's **Allow USB debugging?** prompt when connected
- For manual APK installation only: allow installs from unknown sources

## Install

Right-click the Second Monitor icon in the system tray. When a newer Windows
release is available, select **New update available** to open its download page.
Select **Exit** before running the installer or launching the new portable EXE.
The title bar shows the version you are running.

The tablet APK is unchanged in v1.5. If it is already installed on your tablet,
you do not need to reinstall it.

### Recommended: setup executable

Use **`SecondMonitorSetup-<version>.exe`** from the [Releases](../../releases) page
(`SecondMonitorSetup-1.5.exe` for v1.5). This is the all-in-one Windows installer
for most users: it includes the PC app, the existing tablet APK, and a USB installation helper.
You do not need to download the APK separately when using the installer.

1. Run the setup executable and approve the Windows administrator prompt.
2. Keep **Install missing required programs with winget** selected. Setup checks for
   .NET 10 Desktop Runtime, ffmpeg, adb, and the Virtual Display Driver, and offers to install
   what is missing. Follow any driver prompts and restart Windows if requested.
3. Connect the tablet with a USB data cable, enable USB debugging, and tap **Allow** on
   the tablet's **Allow USB debugging?** prompt (tick **Always allow**).
4. On Setup's final page, select **Install tablet app over USB** if the tablet is ready.
   You can also run **Install tablet app (USB)** from the Windows Start menu later.
5. Open **Second Monitor** from the Windows Start menu or the optional desktop shortcut.

Setup handles the PC files and can install the tablet APK over USB, but enabling USB debugging
and accepting the tablet's authorization prompt still require your input. If winget is unavailable
or a dependency installation fails, Setup lists what needs to be installed manually.

### Portable / manual installation

1. Install the PC dependencies listed under [What you need](#what-you-need).
2. Download the portable `SecondMonitor-<version>.exe` and tablet
   `SecondMonitor-<android-version>.apk` from [Releases](../../releases).
3. Install the APK on the tablet, allowing installs from unknown sources if needed.
4. Connect the USB cable and accept the USB debugging prompt. `adb devices` should list the tablet as `device`.

## Use

1. Open **Second Monitor** from the Windows Start menu or run the EXE from your portable folder.
2. Select your secondary monitor, an encoder and your other options.
3. If the monitor is disconnected, press **Connect monitor**. Its saved layout
   is restored, and streaming starts automatically once Windows makes it ready.
   If it is already connected, press **Start**.
4. Drag windows onto the extended display.
5. When you are done, press **Disconnect monitor** to stop streaming and remove
   the virtual monitor from the active Windows desktop.

While streaming, the program watches for the tablet. With **Open tablet app
automatically** enabled, it sets up the USB connection and opens the tablet app
when the tablet is connected and authorized.

### Stop or disconnect?

**Stop** ends streaming while keeping the virtual monitor active in Windows.
Windows and applications can still use that desktop space.

**Disconnect monitor** stops streaming first, then removes the selected secondary
display from the active desktop. Windows moves its windows onto the remaining
displays. In a two-monitor setup, they return to your main monitor. With multiple
remaining displays, Windows decides where to place them.

Disconnecting does not uninstall or disable the virtual display driver. The
monitor remains available in the selector so you can reconnect it later.

The primary display is protected, and other active displays keep their existing
configuration. Automatic tablet opening and closing still follow their checkboxes.

### Remembering your monitor layout

The program remembers each secondary monitor's last active resolution and desktop
position, including across app restarts.

Set the desired resolution and position in Windows Display settings while Second
Monitor is running. Subsequent reconnects restore that layout. You can also change
the selected secondary monitor's resolution using the app's resolution controls.

For a monitor with no saved layout yet, Connect uses its preferred resolution and
places it beside the rightmost display. If an older version already lost your
layout, set it once while v1.5 is running so it can remember it.

Your options are saved in `%APPDATA%\SecondMonitor\settings.txt`.
Monitor layouts are saved in `%APPDATA%\SecondMonitor\monitor-layouts.json`.
Settings from older versions beside the executable are still read when migrating.

If Windows refuses a saved layout after your desktop configuration changes, the
program reports the failure rather than changing your other displays.

### Checking your setup

Press **Check setup** to check ffmpeg, the selected encoder, adb authorization,
the selected monitor, and whether the tablet app is installed. Results appear
in the log.

If USB setup fails, the program retries automatically with a short, increasing
delay. You do not need to unplug the tablet just to retry.

If the selected monitor is moved or resized while streaming, the program
reconnects using its new dimensions. If that monitor disappears, it waits for
it to return.

### Recommended settings

- **Screen capture:** GPU capture
- **Video encoder:** CPU - libx264
- **Frame rate:** 60 FPS
- **Bitrate:** 8000 kbit/s

GPU capture uses the graphics card to capture the screen and includes the actual mouse cursor.
CPU/libx264 provides low-latency H.264 encoding. GPU capture and GPU encoding are separate
options: you can capture with the GPU while encoding with the CPU.

If GPU capture cannot find your monitor, produces a black screen, or fails to start,
switch to **Standard capture**.

Performance varies with the PC, graphics driver, and tablet. These settings are based on
the setup tested by the author.

### Automatic start

**Reconnect saved monitor on launch** restores a previously selected secondary
monitor when it is disconnected. Turn on **Stream on launch** to start video
once that monitor is ready. You can also leave reconnection off and stream only
when the display is already connected. Pressing **Connect monitor** manually
still connects and starts streaming.

Older settings files without a reconnect preference may show **Stream only
after reconnect**. This preserves automatic streaming only when restoring the
saved display on launch. Uncheck it to stop that behavior. Check **Stream on
launch** to start on every launch when the display is ready.

These settings provide additional automation:

1. **Run when Windows starts:** launch Second Monitor when you log in.
2. **Stream on launch** starts video when the selected display is ready.
3. **Start hidden in the tray:** keep the window hidden and show an icon near
   the clock. Double-click the icon to show the window, or right-click for Exit.
4. **Open tablet app automatically:** open the tablet app when the tablet is
   connected and authorized.

The virtual display driver must be installed, and the saved monitor must be
available to Windows. USB debugging must be enabled and authorized on the tablet.

If the tablet's screen is locked, the app may open behind the lock screen.
Unlock the tablet to see it.

## Options

### Quality presets

Select **Quality** while stopped. A preset tests capture and encoding locally with
FFmpeg. It tries GPU capture on the selected display, then Standard capture. If
no encoder passes, the video settings stay unchanged. Check the Activity log for
the selected encoder. The GPU test samples the current desktop mode. Test the
final resolution on the tablet before relying on it.

| Quality | Target resolution | FPS | Bitrate |
|---|---|---|---|
| Low latency | 1280 × 720 | 60 | 5 Mbps |
| Balanced | 1920 × 1080 | 60 | 12 Mbps |
| High quality | Tablet native landscape size | 60 | 25 Mbps |
| Custom | Current settings | User selection | User selection |

The app adjusts preset targets for the selected tablet's aspect ratio and picks
a supported secondary display mode. It keeps the current resolution on the
primary display or when High quality cannot identify an authorized tablet. Review the chosen mode before clicking **Apply** or **Start**.
High quality turns adaptive bitrate off. The other presets keep your preference.
Editing video settings switches to Custom. Choosing Custom alone leaves the current
values in place. Existing settings load as Custom until you pick a preset.

### Tablet audio in development builds

Build both apps from the same checkout. With streaming stopped, open **Advanced
settings → Tablet audio**, enable **Play PC audio on tablet**, then press
**Start**. This mirrors the entire default Windows playback mix, including
notifications. Your PC speakers stay active. Tablet volume starts at 80% and
doesn't change the Windows volume. If sound arrives before the picture, add
0–500 ms of delay. This control can only delay sound.

Audio is off by default. The bundled APK 1.1 and earlier development builds
continue to receive video without audio. The new APK advertises support at
connection time. The Windows app uses [NAudio](pc/NAudio-LICENSE.txt) for
WASAPI loopback. Stereo PCM uses about 1.54 Mbit/s of extra USB bandwidth.

### Tablet and tools

- **Choose tablet** remembers an authorized ADB serial. Automatic selection requires
  a single authorized device. Use **Save device profile** to keep video, input
  settings, audio and touch offsets for that device. **Start when saved tablet
  connects** checks the saved secondary display identity before applying the
  profile. **Manage profiles** lets you inspect, rename, reset or delete a
  profile even while the device is offline. Reset preserves its display pairing.
- **Match tablet resolution** suggests an available Windows mode using Android's
  active size and rotation. **Advanced settings → Display connection → Match
  resolution on connect** optionally applies the closest same-orientation mode
  once per connection on the selected secondary display. This can briefly
  interrupt a stream. Windows must already offer a suitable mode.
- **Export settings** saves a private `.smsettings` file including display and
  tablet identifiers. **Import settings** validates the file and prompts before
  replacing current preferences. Profiles, calibration, Windows startup
  registration and monitor layouts are separate.
- **Activity log** groups messages by time and severity. Select **Technical
  details** to see commands and timing output. **Copy log** copies visible
  entries, which may contain paths and device IDs. For sharing, use **Export
  diagnostics**. **Clear** clears the in-memory history. After an encoder
  failure, stop streaming and choose **Use CPU** to try Standard capture and
  libx264 on the next start.
- **Streaming benchmark** measures 120 synthetic frames per encoder, including
  startup time. Review the suggested encoder, display mode and FPS before applying.
  This local test excludes USB and tablet latency. It uses matching tablet reports
  from the last 30 seconds when available.
- **Test live stream (15 s)** runs during playback. Keep moving content on the
  streamed desktop. The report includes throughput, USB write time, CPU and
  memory for Windows and FFmpeg, missed capture slots and suggested FPS and
  bitrate. With the updated development APK it also reports decoder feedback
  and sampled frame acknowledgment times. These include the return trip.
  Standard capture starts timing at the screenshot. GPU capture starts at
  encoded output. Neither measurement includes physical screen scanout.
- Enable **Advanced settings → Streaming → Live performance dashboard** before
  starting a stream. Below the buttons, a chart compares the last 30 samples of
  PC output (blue) and tablet FPS (dashed teal). The panel suggests a change
  when it detects persistent congestion, slow capture, encoding delays or a
  tablet limit. Hover over any measurement for its meaning. Suggestions never
  change settings automatically.
- **Encode + I/O** measures from the completed screenshot to the encoded packet,
  including FFmpeg queues and pipe transfers. GPU capture handles both stages
  inside FFmpeg, so separate timings and missed capture slots are unavailable.
  A dash means no measurement. Tablet FPS and skips require recent decoder
  reports from the development APK. The 15-second test also works with the
  dashboard disabled.
- **Calibrate touch** works during a stream with input enabled. Tap the five
  circles on the tablet and confirm the proposed correction in Windows.
  Calibration is saved separately for each tablet and resolution. This corrects
  a consistent offset. For stretching, check video scaling first. Use
  **Test Windows touch** to verify the result. During playback, **Reset touch
  calibration** clears the offset for only this tablet and resolution.
- The development APK fits video by default. With **Use Windows touch gestures**
  enabled, the current PC and APK builds can forward a supported stylus as a
  Windows pen with pressure and hover on Windows 10 version 1809 or later.
  Older hosts receive touch and Windows falls back to touch if pen injection
  is unavailable. Ordinary finger input still supports multitouch.
- **Restore defaults** resets app preferences after confirmation. It keeps device
  profiles, monitor layouts and the Windows startup registration.

### Other controls

| Option | What it does |
|---|---|
| Monitor | Select the secondary display to stream. The list includes active displays and available disconnected monitor targets, with unused sources and duplicate entries filtered out. |
| Connect / Disconnect monitor | Connect restores the selected secondary monitor's saved layout and starts streaming. Disconnect stops streaming and removes that monitor from the active desktop. The primary display is protected. |
| Start / Stop | Start begins streaming from a connected monitor. Stop ends streaming while keeping the monitor active in Windows. |
| Monitor resolution | Changes the virtual monitor's resolution (Apply, or automatically on Start). It lists only modes the virtual display driver offers, up to 60 Hz. Never changes your main screen. |
| Video encoder | **CPU (libx264)** works everywhere and had the lowest delay. **AMD / Intel / NVIDIA** use the graphics card, which takes load off the CPU but may add delay. |
| Capture method | **GPU capture** is recommended for the tested setup and lets ffmpeg capture the screen with the graphics card. **Standard** takes screenshots in the program and is the compatibility fallback. |
| Frames per second | 60 is smoothest. 30 uses about half the work. |
| Bitrate | Video quality budget. 8000 kbit/s is plenty for 1280x800. |
| CPU encoder threads | Limits how many CPU threads libx264 may use, so a game keeps the rest. 0 = no limit. |
| GPU capture screen number | Which screen FFmpeg captures. Use -1 to match the Windows display name and position on the default GPU. |
| Lower priority | Windows gives a game the CPU first. The tablet video may stutter a little instead. |
| Live performance dashboard | Shows frame rate, throughput, USB write time, CPU, memory and available tablet feedback. |
| Adaptive bitrate (brief pause) | Restarts the encoder on sustained congestion or recovery. Video may pause while the USB connection stays open. |
| Open tablet app automatically | When the tablet is plugged in, opens the app on it using adb. If you rename the Android package, change `TabletAppComponent` in `StreamEngine.cs`. |
| Close tablet app when stopped | Closes the tablet app when you stop streaming, disconnect the monitor, or exit the program. |
| Use Windows touch gestures | Sends genuine touch input to Windows (swipe to scroll, pinch to zoom). Unticked, one finger acts as the mouse. If Windows refuses touch input, the program falls back to mouse mode by itself. |
| Forward tablet keyboard to PC | Sends printable external keyboard text to the focused Windows app when also enabled on Android. |
| Run when Windows starts | Adds the program to your Windows startup list (your user account only). |
| Stream on launch | Starts streaming once the selected display is ready. |
| Start hidden in the tray | Opens without a window, as an icon in the system tray. |
| Keep running in tray when closed | The X button hides the window instead of exiting. Use Exit in the tray menu to really quit. |

## Build from source

### Personal offline package for Windows x64

On an internet-connected build computer with .NET SDK 10, Python 3.10+ and
curl, run the following from the repository root. Check the [Android SDK
terms](https://developer.android.com/studio/terms) and the other vendors'
terms before fetching their packages.

```sh
python installer/offline/build.py --download
python installer/offline/build.py --verify installer/output/SecondMonitor-Offline-win-x64.zip
```

The builder publishes a standalone Windows app with .NET included. It verifies
pinned downloads of FFmpeg, platform-tools, Virtual Driver Control, the driver
files and the **released** Android 1.1 APK. The development APK uses a different
certificate and cannot upgrade existing installations. Cached downloads are
verified on every build. Omit `--download` to use existing cached files.

Copy the ZIP and its adjacent SHA-256 file to the offline PC. Compare the ZIP
hash against the trusted build copy before extracting. Run **Setup.cmd** in the
extracted folder for integrity checks and optional driver and tablet setup.
For later launches open **SecondMonitor.exe** directly. Keep the folder intact.
[Offline instructions](installer/offline/START-HERE.txt) cover manual driver
installation and manufacturer-specific USB drivers. Driver installation requires
administrator approval. Settings stay in the Windows user profile.

This is a local personal-use build. Review redistribution terms and source
obligations before sharing third-party binaries. The normal installer workflow
does not publish the offline package.

**PC program** (needs the .NET 10 SDK):

```
build-exe.bat           builds the app folder
build-single-file.bat   builds app-single\SecondMonitor-local.exe
```

`build-exe.bat` creates `app\SecondMonitor.exe` plus a few small files next to it (keep them
together, for example in a zip). Both builds require the .NET 10 Desktop Runtime.

**Testing a local Windows build**

1. Right-click Second Monitor in the Windows notification area and choose **Exit**.
   Closing the window can leave the old version running in the tray.
2. Run `build-exe.bat` or `build-single-file.bat` from the checkout. Both scripts
   restore missing packages, including NAudio for tablet audio, from NuGet.org.
   The first build requires internet access unless the packages are cached.
3. After a successful build, open `app\SecondMonitor.exe` or `app-single\SecondMonitor-local.exe`, respectively. Look for
   **Local build** and an eight-character build ID in the title, plus **Quality**
   and **Advanced settings** in the dashboard. If you have Start hidden enabled,
   double-click the tray icon.

If startup fails, check the error dialog and `%LOCALAPPDATA%\SecondMonitor\startup-error.txt`.
The local build does not replace an installed shortcut or an older numbered EXE.
The release workflow still produces `SecondMonitor-<version>.exe` for distribution.

**Windows setup executable** (Inno Setup 7, 64-bit edition recommended):

1. Run `build-exe.bat` to build the PC app into `app\`.
2. Copy the existing tablet APK to `installer\SecondMonitor.apk`.
3. Install [Inno Setup 7](https://jrsoftware.org/isinfo.php), then run `build-installer.bat`.
4. The result is `installer\output\SecondMonitorSetup-<version>.exe`.

The build script searches the standard Inno Setup 7 installation folders and PATH.
For a custom or portable compiler location, set `ISCC` to the full path of `ISCC.exe` first.
The installer script requires Inno Setup 7 or newer and builds a native x64 setup executable.
End users do not need Inno Setup installed.

**Tablet app on Windows** — Install Android Studio and use its SDK Manager to
install Android SDK Platform 37 and Build-Tools 36.0.0. Double-click
`build-apk.bat` in the repository root or run `.\build-apk.bat` in PowerShell.
The script checks for a full JDK with `javac.exe` and `jlink.exe` and prints the
APK path under `android\app\build\outputs\apk\debug\`. If Android Studio is in
a custom location, set `JAVA_HOME` to its `jbr` directory or a full JDK 21.
For a custom SDK location, set `ANDROID_HOME` to the SDK directory.

Alternatively, open the `android` folder in Android Studio and use **Build >
Generate App Bundles or APKs > Build APK(s)**. The debug APK uses your local
debug signing key. Android requires the same signing key to update an existing
installation without losing its data.

## Known limitations

Development checks and a Windows/tablet validation checklist are documented in
[docs/validation.md](docs/validation.md). Planning is separate in the
[next-week shortlist](docs/next-week.md) and [deferred ideas](docs/backlog.md).

- Programs that don't support touch only react to taps, not swipes. Windows that run as administrator ignore touch unless `SecondMonitor.exe` also runs as administrator.
- v1.5 updates only the PC program and works with the existing tablet APK. Releases that change the touch protocol may require matching PC and tablet versions.
- Both Standard and GPU capture show the Windows cursor in development builds.
- Windows only. The tablet needs a cable (USB debugging); there is no wireless mode.

## Troubleshooting

- **NU1100 for NAudio.Wasapi during a Windows build** — Pull the latest checkout,
  including `NuGet.Config` in the repository root. Run `dotnet nuget list source`
  there and check that `https://api.nuget.org/v3/index.json` is enabled and
  reachable. Run the build script again. Package restore happens before the
  EXE is written. The repository configuration applies only to this checkout.
- **The old buttons still appear after updating:** exit Second Monitor using
  its tray menu, then launch the updated executable. Opening another copy
  brings the existing instance forward instead of replacing it.
- **Windows remain on an unused virtual desktop after Stop:** Stop keeps the
  monitor active. Use **Disconnect monitor** to remove it from the active desktop.
- **The monitor reconnects with the wrong layout:** set its desired resolution
  and position in Windows Display settings while v1.5 is running, then disconnect
  and reconnect it.
- **Connecting the monitor fails:** read the Windows DisplayConfig error in the
  log. Confirm the monitor is available in Windows Display settings, press
  **Refresh**, and select the intended secondary display.
- **`Could not start ffmpeg`**: ffmpeg isn't installed or isn't found. Put `ffmpeg.exe` next to `SecondMonitor.exe` or in PATH.
- **`Could not run adb`**: Android platform-tools isn't in your PATH.
- **Could not open a local streaming port** — Check Windows network permissions and restart streaming. ADB maps tablet port 7777 to a Windows loopback port chosen for each run.
- **The tablet app doesn't open by itself**: check the log. The tablet must allow USB debugging for this PC, and the app must be installed.
- **Black tablet screen + `[ffmpeg]` errors in the log**: read the error. For a graphics-card encoder, try CPU (libx264). For GPU capture, try Standard.
- **The resolution you want isn't in the list**: the virtual display driver doesn't offer it. Add it to the driver's settings file (`vdd_settings.xml` for Virtual Display Driver) and reload the driver (disable and enable the adapter in Device Manager).
- **Touch lands in the wrong spot**: make sure you chose the virtual monitor.

## Tested on

Only one setup so far: a **Samsung Galaxy Tab S 10.5 LTE (Android 5.0.2)**, a Windows PC running
**AMD RX 570**, **Ryzen 5 5600**, and the Virtual Display Driver.

| Part | Status |
|---|---|
| GPU capture with the CPU encoder (libx264) | Tested, the recommended setup for the hardware listed above |
| CPU encoder (libx264) + Standard capture | Tested, the compatibility fallback |
| AMD hardware encoder | Works, but had a noticeably higher delay than the CPU encoder |
| Intel and NVIDIA encoders | Untested |
| Real touchscreen input (swipe to scroll) | Works in testing. Untick it to fall back to mouse mode |

Reports and fixes for other hardware are very welcome.

## Credits

Video encoding by [FFmpeg](https://ffmpeg.org/). The virtual monitor comes from a third-party virtual
display driver. Neither is included in this project.
