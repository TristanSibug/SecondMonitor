<p align="center"><img src="docs/assets/Logo.png" width="128" alt="Second Monitor logo"></p>
<h1 align="center">Second Monitor</h1>

<p align="center">
  <b>Use an Android tablet as a second touchscreen for your Windows PC over USB.</b>
</p>

<p align="center">
  <img alt="Android 5.0+" src="https://img.shields.io/badge/Android-5.0%2B-3DDC84?logo=android&logoColor=white">
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="Wired USB" src="https://img.shields.io/badge/link-USB%20(adb)-lightgrey">
</p>

<p align="center">
  <a href="../../releases">Download</a> &middot;
  <a href="#screenshots">Screenshots</a> &middot;
  <a href="#install">Install</a> &middot;
  <a href="#use">Use</a> &middot;
  <a href="#options">Options</a> &middot;
  <a href="#tablet-audio">Audio</a> &middot;
  <a href="#performance-and-diagnostics">Performance</a> &middot;
  <a href="#how-it-works">How it works</a> &middot;
  <a href="#build-from-source">Build</a> &middot;
  <a href="#troubleshooting">Troubleshooting</a>
</p>

Drag a window onto your tablet to extend your desktop, or mirror your main
screen. Swipe to scroll, pinch to zoom or use one finger as a mouse in older
Windows apps. Video, touch and optional audio travel over the same USB cable.
There’s no account, subscription or time limit.

[Download the Windows installer](../../releases) to install both apps.
[Windows v1.7.0](docs/releases/v1.7.0.md) groups settings into four pages
and keeps the streaming controls visible on every page. If you already
have **Android v1.2**, you only need to update the Windows app.

## Screenshots

**Overview** shows where the tablet sits on your desktop. In this example,
drag a window up past the top of the main screen to move it onto the tablet.
Select any screenshot to see it at full size.

[![Windows v1.7.0 Overview with the 1280 × 800 tablet above the main display and a stream summary showing GPU capture, libx264 and touch input](docs/screenshots/overview.png)](docs/screenshots/overview.png)

<table>
  <tr>
    <td width="50%" align="center">
      <a href="docs/screenshots/video-encoding.png"><img src="docs/screenshots/video-encoding.png" alt="GPU capture and the libx264 encoder selected at 8000 kbit/s, with the live dashboard off"></a>
      <strong>Video &amp; Encoding</strong>
    </td>
    <td width="50%" align="center">
      <a href="docs/screenshots/input-audio.png"><img src="docs/screenshots/input-audio.png" alt="Windows touch gestures enabled, with controls for keyboard forwarding, tablet volume and audio delay"></a>
      <strong>Input &amp; Audio</strong>
    </td>
  </tr>
  <tr>
    <td align="center">
      <a href="docs/screenshots/startup-system.png"><img src="docs/screenshots/startup-system.png" alt="Options to start with Windows, run in the tray and reconnect the saved monitor on launch"></a>
      <strong>Startup &amp; System</strong>
    </td>
    <td align="center">
      <a href="docs/screenshots/tablet-tools-dark.png"><img src="docs/screenshots/tablet-tools-dark.png" alt="Dark theme with the menu open to touch tools, device profiles, tests and diagnostics, and settings"></a>
      <strong>Tablet and tools in dark mode</strong>
    </td>
  </tr>
</table>

## Install

You’ll need a 64-bit PC running Windows 10 or 11, a tablet running Android 5.0
or newer, and a USB cable that carries data. The Windows installer and display
driver require administrator access. For the portable EXE, skip to
[manual setup](#what-you-need).

1. On the tablet, open **Settings > About** and tap **Build number** seven
   times. Open **Developer options** and turn on **USB debugging**.
2. Connect the unlocked tablet to your PC. When Android asks about USB
   debugging, tap **Allow**. Choose **Always allow** only on a PC you trust.
3. Run `SecondMonitorSetup-<version>.exe` from [Releases](../../releases).
   Leave **Install missing required programs with winget** checked. Setup
   needs internet access to download anything missing. Follow the driver
   prompts and restart Windows if asked.
4. On the last page of Setup, select **Install or update the tablet app over USB**.
   If you skip this step, open **Install tablet app (USB)** from the Windows
   Start menu later.
5. Open **Second Monitor** from the Start menu or desktop shortcut.

### Updating

Right-click the Second Monitor icon by the Windows clock. If you see **New
update available**, select it to open the release page.

Choose **Exit** from the tray menu before running Setup. Closing the window
can leave the old version running. The title bar shows the Windows app
version. When the tablet is connected, its app version appears under the
connection status next to **APK**.

- **Android v1.2** is already up to date. Skip the tablet installation
  step when updating the Windows app.
- **Android v1.1** still supports video and touch. Update to v1.2 for
  [tablet audio](#tablet-audio), pen pressure on supported devices and
  [tablet FPS](#performance-and-diagnostics). Leave the app installed,
  unlock the tablet and connect it over USB. On the last page of Setup,
  select **Install or update the tablet app over USB**.

### What you need

If you use the portable EXE or Setup couldn’t install a dependency, check
that you have the following programs on your PC.

| Windows dependency | What to install |
|---|---|
| [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) | The x64 Desktop Runtime. The .NET 10 SDK also includes it. |
| [FFmpeg](https://github.com/ffmpeg/ffmpeg) | Use a recent full build, version 6.0 or newer for GPU capture. Put `ffmpeg.exe` next to the Windows app or on your PATH. |
| [Android SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) | Add the folder containing `adb.exe` to your PATH. |
| [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) | A driver that gives Windows a second display. You can install this one with `winget install --id=VirtualDrivers.Virtual-Display-Driver -e`. |

Download `SecondMonitor-<version>.exe` and `SecondMonitor-<android-version>.apk`
from [Releases](../../releases). Open the APK on the tablet and allow installation
from that source if Android asks. Follow [steps 1 and 2](#install) to authorize
the PC. Run `adb devices` on the PC. Once the tablet appears as `device`,
open the portable EXE.

## Use

1. On **Overview**, select the secondary monitor in **Display layout** or
   the **Display** list. Select the main screen to mirror it instead.
2. Click **Connect monitor** to restore a disconnected display and start
   streaming. If the display is already connected, click **Start streaming**.
3. Unlock your tablet. If **Open tablet app automatically** is off, open
   Second Monitor on the tablet yourself.
4. Drag a window past the edge of your main screen. If it goes the wrong way,
   rearrange the displays in Windows **Settings > System > Display**.

If you’ve connected more than one Android device, use **Tablet and tools >
Choose tablet**. Automatic selection needs exactly one authorized device.

### Stop or disconnect?

**Stop streaming** keeps the display active and leaves your windows where
they are. Use it to change a setting before you resume.

**Disconnect monitor** removes the display from your desktop. If you have two
screens, your windows return to the main screen. With more screens, Windows
chooses where to put them. The driver stays installed and the monitor
stays in the list. Second Monitor leaves your main screen and other active
displays alone.

### Remembering your monitor layout

Set the resolution and position in Windows Display settings while Second
Monitor is running. It remembers both across disconnects and restarts. A new
display starts at its preferred resolution, to the right of the other displays.
If Windows can’t restore the layout, check the Activity log for the reason.

Use **Resolution** and **Apply** to change a secondary display’s mode, or
choose a mode and start streaming. The list shows 32-bit modes from 24 to
60 Hz offered by the driver. **Tablet and tools > Match tablet resolution**
suggests the closest mode for the tablet’s current size and orientation.

To apply a match each time the tablet connects, turn on **Startup & System >
Display connection > Match resolution on connect**. It skips the main display
and modes with the wrong orientation. A mode change can briefly interrupt video.

### Checking your setup

Stop streaming and click **Check setup** in the bottom bar to test FFmpeg,
the selected encoder, display availability, USB authorization and the
tablet app.

During a session, Second Monitor retries USB setup automatically. If you move
or resize the display, the stream reconnects at the new dimensions. If the
display disappears, the app waits for it to return.

## Options

Use the sidebar to switch pages. In a narrow window, the same pages appear
as tabs across the top. If a setting is grayed out, click **Stop streaming**
at the top right. Your windows stay on the extended desktop while you edit.

| Page | What you can change |
|---|---|
| Overview | Select a display, resolution and [quality preset](#quality-presets). Under **Frame rate**, choose 30, 60, 90 or 120 FPS or enter a value from 10 to 120. |
| Video & Encoding | Choose a [capture method and encoder](#recommended-settings), adjust bitrate or enable the [live dashboard](#reading-the-live-dashboard). |
| Input & Audio | Set up [touch and keyboard input](#touch-and-keyboard) or adjust [tablet volume and audio delay](#tablet-audio). |
| Startup & System | Manage [automatic start](#automatic-start), tray behavior, tablet power and [display reconnection](#remembering-your-monitor-layout). |

For bitrate, tablet volume and audio delay, drag the slider or type an exact
value in the box above it. The bottom bar lets you switch **Dark theme** on
or off and open the **Activity log**. It also shows the latest log message
when there’s room.

### Quality presets

Stop streaming, then go to **Overview > Stream settings > Quality**. When
you pick a preset, Second Monitor tries GPU capture first, then Standard
capture. It checks which encoders work and records the choice in the
Activity log. If none work, your settings stay as they were.

| Quality | Target resolution | FPS | Bitrate |
|---|---|---|---|
| Low latency | 1280 × 720 | 60 | 5 Mbps |
| Balanced | 1920 × 1080 | 60 | 12 Mbps |
| High quality | Tablet display size | 60 | 25 Mbps |
| Custom | Your current settings | Your choice | Your choice |

With an authorized tablet, **Low latency** and **Balanced** keep the tablet’s
aspect ratio and limit the longer side to 1280 and 1920 pixels respectively.
Second Monitor picks a resolution the secondary display supports.
**High quality** turns off adaptive bitrate and keeps the current resolution
if the tablet’s size is unknown. Other presets leave adaptive bitrate alone.

The GPU test uses your current desktop mode. Check the suggested resolution
before clicking **Apply** or **Start streaming**, then check the picture on
the tablet. Changing a video setting switches **Quality** to **Custom**.
You can also select **Custom** to keep the values you have. Settings from
older versions load as Custom.

### Recommended settings

On the [hardware I tested](#tested-on), I got the lowest delay with **GPU
capture** and the **CPU (libx264)** encoder. At 1280 × 800, try 60 FPS and
8000 kbit/s. If the tablet can’t keep up, try 30 FPS. If GPU capture picks
the wrong screen or shows a black picture, try **Standard**.

Capture and encoding are separate. GPU capture uses FFmpeg’s `ddagrab`.
Standard capture takes screenshots on the PC. Both include the Windows cursor.
AMD AMF, Intel QSV and NVIDIA NVENC can take encoding work off the CPU.

| Video & Encoding setting | When to use it |
|---|---|
| CPU threads (0 = auto) | Limit how many threads libx264 uses to leave CPU time for a game. |
| GPU display (−1 = auto) | Override automatic screen selection if FFmpeg captures the wrong output on the default GPU. |
| Lower priority (game gets CPU first) | Give other apps more CPU time if the game slows down. Video on the tablet may stutter. |
| Allow automatic fallback | Let the app try CPU capture or encoding after repeated failures. The change lasts for the current run. |
| Adaptive bitrate (brief pause) | Lower the bitrate when the USB connection struggles and raise it as the connection recovers. Video may pause briefly while USB stays connected. |

### Tablet and tools

If a command is unavailable, hover over it to see why. For example, you need
to stop streaming to switch tablets, but touch calibration needs a live stream.

| Menu item | What you can do |
|---|---|
| Choose tablet | Pick a tablet by model and the last four characters of its serial. If two endings match, the menu shows more characters. |
| Identify tablet | Check the full ADB serial, model, Android version, screen size and installed APK version. |
| Match tablet resolution | Pick a supported Windows mode close to the tablet’s display size. |
| Install bundled APK | Install the tablet app that came with the Windows installer over USB. |
| Touch tools | Test Windows touch, calibrate it or reset a correction. |
| Device profiles | Save or load a tablet’s settings and manage saved profiles. |
| Tests and diagnostics | Compare encoders, test the live stream, inspect timings or export a report. |
| Settings | Save, export, import or reset the Windows app’s preferences. |

A **device profile** saves video, input and audio settings along with touch
offsets for one tablet. Open **Manage profiles** to inspect, rename, reset or
delete a profile, even when the tablet is offline. Resetting a profile keeps
its display pairing.

**Export settings** saves your preferences to a `.smsettings` file. Keep it
private because it contains display and tablet identifiers. **Import settings**
checks the file and asks before replacing your preferences. Importing settings
or restoring defaults preserves profiles, calibration, monitor layouts and
Windows startup registration.

The Windows app stores settings in `%APPDATA%\SecondMonitor\settings.txt` and
layouts in `%APPDATA%\SecondMonitor\monitor-layouts.json`. It can still read
an older settings file beside the EXE when you first upgrade.

### Touch and keyboard

Open **Input & Audio > Tablet input**. Leave **Use Windows touch gestures**
on for swiping, pinching and multitouch.
Turn it off to use one finger as a mouse. The app also switches to mouse input
if Windows refuses touch. In mouse mode, **Long press for right click** waits
600 ms for a stationary press, which delays ordinary clicks. **Display only
(disable input)** blocks touch, pen and keyboard input.

If taps miss by the same distance across the screen, start streaming with
input enabled. Choose **Tablet and tools > Touch tools > Calibrate touch**.
Tap the five circles and confirm the correction on the PC. Check the edges
with **Test Windows touch**. **Reset touch calibration** clears only the current tablet’s
correction at this resolution. If the error grows toward the edges, check
video scaling first.

On Android v1.2, press **Back** and open **Display**. Choose **Fit** (the
default) to see the whole picture, **Fill** to crop it to the screen or
**Stretch** to match the screen’s dimensions.

With **Use Windows touch gestures** enabled, supported pens can send
pressure and hover to Windows 10 version 1809 or newer. On older PCs or
systems without pen support, the stylus works like a finger.

To type into the active Windows app with a keyboard attached to the tablet,
turn on **Forward external keyboard text** on Android v1.2 and **Forward
tablet keyboard to PC** on Windows. Only do this on a tablet you trust.

### Tablet audio

Audio is off by default. It requires Windows app v1.6.0 or later and
tablet app v1.2 or later.

1. Stop streaming and open **Input & Audio > Tablet audio**.
2. Turn on **Play PC audio on tablet**. **Tablet volume** starts at 80%
   and doesn’t change your Windows volume.
3. Click **Start streaming**. If you hear sound before you see the matching
   picture, increase **Audio delay** by up to 500 ms.

You’ll hear everything from the default Windows output, including
notifications. Sound also keeps playing on the PC. Second Monitor checks
that the tablet supports audio before sending it. [NAudio](pc/NAudio-LICENSE.txt)
captures playback through WASAPI loopback. Stereo PCM uses about 1.54 Mbit/s
of additional USB bandwidth.

### Automatic start

On **Startup & System**, turn on **Reconnect saved monitor on launch** under
**Display connection** to restore a disconnected secondary display when the
app opens. Turn on **Stream on launch** under **Startup and tray** to start
video as soon as the display is ready. You can use either setting on its own.
Clicking **Connect monitor** manually always starts the stream.

If you see **Stream only after reconnect**, you’re using a setting from an
older version. It starts video only when the app restores the display at
launch. Uncheck it to turn it off, or select **Stream on launch** to start
video even when the display is already connected.

| Option | What happens |
|---|---|
| Run when Windows starts | Second Monitor opens when you sign in to your Windows account. |
| Start hidden in the tray | Double-click the icon by the clock to show the window. |
| Keep running in tray when closed | Closing the window hides it. Choose **Exit** from the tray menu to quit. |
| Start when saved tablet connects | The app loads the saved profile and starts streaming if the selected secondary display matches. |
| Open tablet app automatically | The app opens on the authorized tablet when it connects during a streaming session. |
| Close tablet app when stopped | The tablet app closes when you stop streaming, disconnect the monitor or exit Second Monitor. |
| Pause at Windows display timeout | Streaming pauses while the Windows display sleeps. The tablet can follow its own screen timeout. |

On Android, press **Back** to find **Keep waiting after disconnect**.
With it off, the app retries for about 10 seconds after losing a stream or
70 seconds while waiting for the first connection. With it on, the app
keeps retrying while open and can keep the screen awake. Either way, the
small **Reconnecting** notice appears after three seconds of connection loss.

### Performance and diagnostics

Open **Tablet and tools > Tests and diagnostics** and choose a test based on
what you want to measure.

- **Streaming benchmark** compares encoders while streaming is stopped.
  Each encoder processes 120 synthetic frames. The timing includes startup
  but excludes USB and tablet latency. The app can use a matching tablet
  report from the last 30 seconds to suggest an encoder, resolution and
  frame rate. You decide whether to apply the changes.
- **Test live stream (15 s)** measures your current session. Move a window
  around or play a video during the test. The results include frame rates,
  throughput, USB write time, CPU and memory use, missed captures and
  suggested settings. You can run this test with the dashboard off.

#### Reading the live dashboard

By default, **Overview** shows a [**Stream summary**](#screenshots) with
the capture method, encoder, bitrate, input mode and tablet audio setting.

To see live readings, stop streaming, turn on **Video & Encoding > Streaming >
Live performance dashboard** and start streaming again. On **Overview**,
the chart replaces the summary when the first sample arrives.

The chart shows the last 30 samples. The blue line tracks frames sent by
the PC and the dashed teal line tracks frames rendered by the tablet.
Gaps in the teal line mean the PC hasn’t received a recent tablet report.

The panel also shows bitrate, CPU and memory use. If the stream slows down
for several samples, the dashboard suggests what to change. Hover over a
reading for details.

**Tablet FPS** and **Skipped frames** appear only when the PC has a recent
report from Android v1.2. The percentage is the share of decoded frames
the tablet skipped during that interval. The ≈ symbol marks an estimate.

#### Stream timings

Once the dashboard has data, open **Tablet and tools > Tests and diagnostics >
Stream details**.

- **USB write** measures how long the PC takes to pass a frame to the local
  ADB connection. A value of `<0.1 ms` means that step took less than a
  tenth of a millisecond. It excludes cable transit, decoding and display time.
- **Encode + I/O** includes time in FFmpeg’s pipes and queues. With GPU
  capture, FFmpeg handles capture and encoding together, so the app can’t
  report separate timings or count missed captures.

During the live test, Android v1.2 sends a reply for sampled frames. With
Standard capture, timing starts when the PC takes the screenshot. With GPU
capture, it starts when FFmpeg produces the encoded frame. Both include the
reply’s trip back to the PC and exclude the time the screen takes to draw
the picture.

#### Activity log

The **Activity log** timestamps each message and marks warnings and errors.
Turn on **Technical details** for commands and timings. **Copy log** copies
the visible entries, which may include paths and device IDs. To share a
report, use **Tests and diagnostics > Export diagnostics**. **Clear** removes
the in-memory log.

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

Windows treats the virtual display like another monitor. The Windows app
(C#) uses FFmpeg to encode the picture as H.264. Android Debug Bridge (ADB)
carries the video over USB to the tablet app (Java), which uses Android’s
hardware decoder to display it. Touch events travel back over the same cable.

## Build from source

To build the installer, portable Windows app and signed APK together, run
`build-installer.bat` from the repository root. See [Windows installer](#windows-installer)
for the required tools and signing key. For local testing, you can build either
app separately with the commands below.

### Windows app

Install the .NET 10 SDK. Right-click the Second Monitor tray icon and select
**Exit** before rebuilding. For a single test EXE, run this in PowerShell
from the repository root.

```powershell
dotnet publish pc -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:LocalBuild=true -p:EnableSingleFileAnalyzer=false -p:DebugType=none -o app-single
```

Open `app-single\SecondMonitor-local.exe`. Look for **Local build** and an
eight-character ID in the title bar. If the window starts hidden, double-click
the tray icon. The Start menu shortcut opens the installed version.

For a folder build, run `dotnet publish pc -c Release -p:LocalBuild=true -o app`.
Open `app\SecondMonitor.exe` and keep the files beside it together. Both builds
need the .NET 10 Desktop Runtime. The first build downloads missing packages,
including NAudio, from NuGet.org.

### Android app

Install Android Studio. In SDK Manager, install Android SDK Platform 37 and
Build-Tools 36.0.0. To build a debug APK, open **Command Prompt** in the
repository root and run the following commands. The first selects a full JDK
with `javac.exe` and `jlink.exe` for this session.

```bat
call android\build-env.bat
call android\gradlew.bat -p android "-Dorg.gradle.java.home=%JAVA_HOME%" :app:assembleDebug
```

The current debug build is `android\app\build\outputs\apk\debug\SecondMonitor-1.2-debug.apk`.
It uses your local debug key. Android requires the same signing key to update
an existing installation. If the keys differ, use a separate test device or
emulator. Uninstalling the existing app erases its local data.

For custom installations, set `JAVA_HOME` to Android Studio’s `jbr` folder or
a full JDK 21, and `ANDROID_HOME` to the Android SDK folder. You can also open
the `android` folder in Android Studio and select **Build > Generate App
Bundles or APKs > Build APK(s)**. If you rename the Android package, update
`TabletPackage` in [StreamSession.cs](pc/StreamSession.cs) to match.
`TabletAppComponent` uses that value to launch the app.

### Windows installer

Install the Windows and Android build tools listed above, plus
[Inno Setup 7](https://jrsoftware.org/isinfo.php). Only the person building
Setup needs Inno Setup. If you installed it outside the standard folders,
put the compiler on PATH or set `ISCC` to the full path of `ISCC.exe`.

On the PC with the original Android signing key, run `build-installer.bat`
from the repository root. This single script builds both apps, verifies the
APK and bundles it into Setup. You can delete any leftover
`installer\SecondMonitor.apk` from earlier builds.

The script checks the Android package, version and signing certificate.
It stops if debugging is enabled or the certificate differs from the one
used for Android v1.1. Keep a private backup of the original keystore.
To test with your own key, use [the debug build](#android-app).

For Windows v1.7.0, the three files appear in `installer\output\v1.7\`.
Rebuilding the same version replaces its release files. Older version folders
in `installer\output` stay where they are.

| File | Contents |
|---|---|
| `SecondMonitorSetup-1.7.0.exe` | Windows installer with the tablet app and USB installer |
| `SecondMonitor-1.7.0.exe` | Portable Windows app |
| `SecondMonitor-1.2.apk` | Signed Android release with debugging disabled |

Use the local build for releases. The GitHub Actions compatibility build
still includes the v1.1 tablet app.

### Personal offline package for Windows x64

Use a PC with internet access, .NET SDK 10, Python 3.10+ and curl. Review the
[Android SDK terms](https://developer.android.com/studio/terms) and the other
vendors’ terms before downloading their packages. Run these commands from the
repository root.

```sh
python installer/offline/build.py --download
python installer/offline/build.py --verify installer/output/SecondMonitor-Offline-win-x64.zip
```

The ZIP includes .NET, FFmpeg, Platform-Tools, Virtual Driver Control, the
driver files and Android v1.1. The builder verifies each download against a
known checksum, including files from the cache. Omit `--download` to reuse
cached files.

Copy the ZIP and its adjacent SHA-256 file to the offline PC. Compare the ZIP
hash against the trusted build copy before extracting. Run **Setup.cmd** in the
extracted folder for integrity checks and optional driver and tablet setup.
After setup, open **SecondMonitor.exe** directly. Keep the folder intact.
The [offline instructions](installer/offline/START-HERE.txt) cover manual driver
installation and manufacturer-specific USB drivers. Driver installation requires
administrator approval. Settings stay in the Windows user profile.

The offline ZIP is for personal use. The regular installer workflow doesn’t
publish it. Review redistribution terms and source code obligations before
sharing any third-party binaries.

## Known limitations

- Streaming requires Windows and a USB connection with debugging enabled.
- Apps without touch support may handle taps but ignore swipes. Windows blocks
  touch in elevated apps unless Second Monitor also runs as administrator.
- Use one tablet at a time. If several are connected, select one under
  **Tablet and tools > Choose tablet**.

## Troubleshooting

| Problem | What to try |
|---|---|
| Windows still shows the old controls | Choose **Exit** in the tray, then open the new EXE directly. If startup fails, check `%LOCALAPPDATA%\SecondMonitor\startup-error.txt`. |
| I can’t find **Advanced settings** | In v1.7.0, use [Video & Encoding, Input & Audio or Startup & System](#options). Stop streaming to edit settings. |
| A window is stuck on the tablet after streaming stops | Click **Disconnect monitor** to move it back to an active display. |
| The tablet says “Waiting for Windows PC” after sleep | Unlock both devices and open **Activity log**. If “Tablet detected” never appears, reconnect the USB cable, stop streaming and run **Check setup**. Accept the USB debugging prompt if it appears. |
| The tablet stays on “Reconnecting” after sleep | Unlock both devices and allow up to 30 seconds for Windows to restore the display. If video doesn’t return, stop streaming, click **Refresh**, select the same display and choose **Connect monitor** or **Start streaming**. |
| The display comes back in the wrong place | Arrange it in Windows Display settings while Second Monitor is open, then disconnect and reconnect it. |
| The monitor won’t connect | Check the DisplayConfig error in the Activity log. Confirm Windows sees the monitor, click **Refresh** and select it again. |
| A resolution is missing | Add it to the driver’s settings file (`vdd_settings.xml` for Virtual Display Driver), then disable and re-enable the adapter in Device Manager. |
| The tablet app won’t open | Unlock it, check that the APK is installed and run `adb devices`. Accept the USB debugging prompt if the device is unauthorized. |
| Video works but the tablet is silent | Check that the tablet app is v1.2. Stop streaming, turn on [tablet audio](#tablet-audio) and start again. Check the tablet’s media volume. |
| `Could not run adb` | Add Android SDK Platform-Tools to your PATH. |
| `Could not start ffmpeg` | Put `ffmpeg.exe` beside `SecondMonitor.exe` or on your PATH. |
| Black picture and `[ffmpeg]` errors | Stop streaming. Choose **Use CPU** in the Activity log when offered, or select Standard capture and libx264 manually. |
| Could not open a local streaming port | Check Windows network permissions and restart streaming. ADB forwards tablet port 7777 to a local Windows port chosen for each run. |
| Touch lands in the wrong spot | Check the selected display and video scaling, then use **Touch tools** to calibrate. |
| `NU1100` for `NAudio.Wasapi` | Pull the latest `NuGet.Config` and run `dotnet nuget list source` in the repository root. Check that `https://api.nuget.org/v3/index.json` is enabled and reachable, then rebuild. |

## Tested on

My test setup was a Samsung Galaxy Tab S 10.5 LTE running Android 5.0.2 and
a Windows PC with a Ryzen 5 5600, an AMD RX 570 and Virtual Display Driver.
At 1280 × 800 and 60 FPS, the delay was about 60 to 110 ms.

GPU capture with libx264 worked best on this setup. Standard capture also
worked with libx264. The AMD hardware encoder had noticeably more delay.
I could swipe to scroll with Windows touch enabled. I haven’t tested Intel
or NVIDIA encoding. Reports from other hardware are welcome.

See the [validation guide](docs/validation.md) for automated checks and the
Windows and tablet checklist. The [backlog](docs/backlog.md) lists pending
checks and deferred features.

## Credits

[FFmpeg](https://ffmpeg.org/) encodes the video. A third-party display driver
provides the virtual monitor. The source repository includes neither binary.
