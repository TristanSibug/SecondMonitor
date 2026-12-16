<p align="center"><img src="Logo.png" width="180"></p>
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

Drag a window onto your tablet and keep working on your main screen. You can
scroll with a finger, pinch to zoom or switch to mouse input for older Windows
apps. Everything travels over a USB data cable. There’s no account, subscription
or time limit.

[Download the Windows installer](../../releases) for the PC app. It can also
install the Android app over USB.
If you prefer the portable EXE, check [what you need](#what-you-need) first.

This branch builds **Windows v1.6.0** and **Android v1.2**. The installer still
ships Android v1.1, which works for video and touch. For audio, pen pressure or tablet FPS
reporting, [build both apps from source](#build-from-source).

## Install

You need a 64-bit Windows 10 or 11 PC, an Android 5.0 or newer tablet and a
USB cable that carries data. You’ll need administrator access for the Windows
installer and display driver.

1. Run `SecondMonitorSetup-<version>.exe` from [Releases](../../releases).
   Leave **Install missing required programs with winget** checked. Setup needs
   internet access to fetch missing programs. Follow any driver prompts and
   restart Windows if asked.
2. On the tablet, open **Settings > About** and tap **Build number** seven
   times. Open **Developer options** and enable **USB debugging**.
3. Connect the unlocked tablet. Tap **Allow** when Android asks about USB
   debugging. Choose **Always allow** only on a PC you trust.
4. If you need the Android app, select **Install tablet app over USB** on
   Setup’s last page. You can also run **Install tablet app (USB)** from the
   Start menu later.
5. Open **Second Monitor** from the Start menu or desktop shortcut.

### Updating

Right-click the Second Monitor icon by the Windows clock. **New update
available** opens the release page when there’s a newer Windows build.
Select **Exit** before updating. Closing the window can leave the old copy
running in the tray. Check the title bar for the version you opened.

### What you need

If you use the portable EXE or Setup can’t install a dependency, install
the missing items yourself.

| Windows dependency | What to install |
|---|---|
| [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) | The x64 Desktop Runtime. The .NET 10 SDK also includes it. |
| [FFmpeg](https://github.com/ffmpeg/ffmpeg) | Use a recent full build, version 6.0 or newer for GPU capture. Put `ffmpeg.exe` next to the Windows app or on your PATH. |
| [Android SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) | Add the folder containing `adb.exe` to your PATH. |
| [Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) | A driver that gives Windows a second display. You can install this one with `winget install --id=VirtualDrivers.Virtual-Display-Driver -e`. |

For a manual install, download `SecondMonitor-<version>.exe` and
`SecondMonitor-<android-version>.apk` from [Releases](../../releases).
Open the APK on the tablet and allow installation from that source if Android
asks. Follow steps 2 and 3 above. Run `adb devices` on the PC to check the
connection. The tablet should appear as `device`.

## Use

1. In **Display**, select the secondary monitor on the map or in the list.
   Selecting your main screen mirrors it on the tablet.
2. If you see **Connect monitor**, click it. Windows restores the display and
   Second Monitor starts streaming. If the display is already connected,
   click **Start streaming**.
3. Drag a window past the edge of your main screen. If it goes the wrong way,
   drag the displays into place in Windows **Settings > System > Display**.
4. When you’re done, click **Disconnect monitor** to bring your windows back.

With **Open tablet app automatically** enabled, Second Monitor opens the app
when it finds your authorized tablet. Unlock the tablet if the app starts
behind the lock screen. If you have several devices plugged in, use **Tablet
and tools > Choose tablet**. Automatic selection works with one authorized
device at a time.

<details>
<summary>Screenshot of the Windows v1.5.3 controls</summary>

<p align="center"><img src="UI.png" width="480" alt="Second Monitor v1.5.3 for Windows while streaming to a connected tablet"></p>

</details>

### Stop or disconnect?

**Stop streaming** leaves the display active. Use it when you want to change
a setting and come back to the same windows.

**Disconnect monitor** removes that display from the Windows desktop. With
two screens, your windows return to the main screen. With more displays,
Windows decides where they go. The driver stays installed and the monitor
stays in the list. The app protects your main screen and leaves other active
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

To apply a match each time the tablet connects, turn on **Advanced settings >
Display connection > Match resolution on connect**. It skips the main display
and modes with the wrong orientation. A mode change can briefly interrupt video.

### Checking your setup

**Check setup** tests FFmpeg, the selected encoder, display availability,
USB authorization and the tablet app. Second Monitor retries USB setup
automatically. If you move or resize the display, the stream reconnects at
the new dimensions. If the display disappears, the app waits for it to return.

## Options

The main window has the display, resolution, frame rate and quality controls.
Open **Advanced settings** for capture, encoding, input, startup and audio.
The **Dark theme** switch sits next to **Activity log**.

### Quality presets

Stop streaming and pick a **Quality** preset. Second Monitor tries GPU capture
first, then Standard capture. It checks which encoders work and records the
choice in the Activity log. If none work, your settings stay as they were.

| Quality | Target resolution | FPS | Bitrate |
|---|---|---|---|
| Low latency | 1280 × 720 | 60 | 5 Mbps |
| Balanced | 1920 × 1080 | 60 | 12 Mbps |
| High quality | Tablet display size | 60 | 25 Mbps |
| Custom | Your current settings | Your choice | Your choice |

For an authorized tablet, the first two presets follow its aspect ratio and
limit the longer side to 1280 or 1920 pixels. The app picks a supported
secondary display mode. High quality keeps the current mode if the tablet’s
size is unknown and turns off adaptive bitrate. The other presets leave the adaptive
bitrate switch alone.

The GPU test uses your current desktop mode. Review the suggested resolution
before you click **Apply** or **Start streaming**, then check the picture on
the tablet. Editing a video setting switches **Quality** to **Custom**.
Selecting **Custom** leaves the values alone. Older settings load as Custom.

### Recommended settings

On the [hardware I tested](#tested-on), I got the lowest delay with **GPU
capture** and the **CPU (libx264)** encoder. At 1280 × 800, try 60 FPS and
8000 kbit/s. If the tablet can’t keep up, try 30 FPS. If GPU capture picks
the wrong screen or shows a black picture, try **Standard**.

Capture and encoding are separate. GPU capture uses FFmpeg’s `ddagrab`.
Standard capture takes screenshots on the PC. Both include the Windows cursor.
AMD AMF, Intel QSV and NVIDIA NVENC can take encoding work off the CPU.

| Advanced setting | When to use it |
|---|---|
| CPU threads (0 = auto) | Limit how many threads libx264 uses to leave CPU time for a game. |
| GPU display (−1 = auto) | Override automatic screen selection if FFmpeg captures the wrong output on the default GPU. |
| Lower priority (game gets CPU first) | Give other apps more CPU time if the game slows down. Video on the tablet may stutter. |
| Allow automatic fallback | Let the app try CPU capture or encoding after repeated failures. The change lasts for the current run. |
| Adaptive bitrate (brief pause) | Let the encoder adjust to sustained USB congestion and recovery. The picture may pause briefly while the USB stream stays connected. |

### Tablet and tools

| Menu item | What you can do |
|---|---|
| Choose tablet | Remember an authorized tablet by its ADB serial or switch back to automatic selection. |
| Identify tablet | Check the model, Android version, screen size and installed APK version. |
| Match tablet resolution | Pick a supported Windows mode close to the tablet’s display size. |
| Install bundled APK | Install the tablet app that came with the Windows installer over USB. |
| Touch tools | Test Windows touch, calibrate it or reset a correction. |
| Device profiles | Save or load a tablet’s settings and manage saved profiles. |
| Tests and diagnostics | Compare encoders, test the live stream or export a diagnostic report. |
| Settings | Save, export, import or reset the Windows app’s preferences. |

**Device profiles** remember video, input, audio and touch offsets. You can
inspect, rename, reset or delete a profile in **Manage profiles** even when
the tablet is offline. Resetting a profile keeps its display pairing.

**Export settings** writes a private `.smsettings` file with display and
tablet identifiers. **Import settings** checks the file and asks before
replacing your preferences. Importing or restoring defaults leaves profiles,
calibration, monitor layouts and Windows startup registration alone.

The Windows app stores settings in `%APPDATA%\SecondMonitor\settings.txt` and
layouts in `%APPDATA%\SecondMonitor\monitor-layouts.json`. It can still read
an older settings file beside the EXE when you first upgrade.

### Touch and keyboard

Leave **Use Windows touch gestures** on for swiping, pinching and multitouch.
Turn it off to use one finger as a mouse. The app also switches to mouse input
if Windows refuses touch. In mouse mode, **Long press for right click** waits
600 ms for a stationary press, which delays ordinary clicks. **Display only
(disable input)** blocks touch, pen and keyboard input.

If every tap lands a little off, start streaming with input enabled. Choose
**Tablet and tools > Touch tools > Calibrate touch**, tap the five circles
and confirm the correction on the PC. Check the edges with **Test Windows
touch**. **Reset touch calibration** clears only the current tablet’s
correction at this resolution. If the error grows toward the edges, check
video scaling first.

With Android v1.2, press **Back** to open the tablet options. Under **Display**
you can choose Fit (the default), Fill or Stretch. A supported stylus can send
pressure and hover to Windows 10 version 1809 or newer with Windows touch
gestures enabled. Older hosts and PCs without pen injection use touch instead.

To type into the focused Windows app from an external tablet keyboard, enable
**Forward external keyboard text** on Android v1.2 and **Forward tablet
keyboard to PC** on Windows. Only enable this on a tablet you trust.

### Tablet audio

You need Windows v1.6.0 and an audio-capable Android v1.2 build. The bundled
v1.1 APK and earlier development builds still stream video without audio.

With streaming stopped, open **Advanced settings > Tablet audio** and turn on
**Play PC audio on tablet**. Click **Start streaming**. You’ll hear everything
from the default Windows output, including notifications. The PC speakers
keep playing. Tablet volume starts at 80% and leaves the Windows volume alone.
If the sound arrives before the picture, add up to 500 ms of audio delay.

Audio is off by default. Windows checks that the tablet supports it before
sending sound. [NAudio](pc/NAudio-LICENSE.txt) captures playback using WASAPI
loopback. Stereo PCM adds about 1.54 Mbit/s of USB traffic.

### Automatic start

**Reconnect saved monitor on launch** restores a disconnected secondary
display. **Stream on launch** starts video when the selected display is ready.
You can turn either option on independently. Clicking **Connect monitor**
yourself always connects and starts streaming.

Older settings may show **Stream only after reconnect**. This starts video
only when restoring the display at launch. Uncheck it to disable that behavior.
Check **Stream on launch** to stream whenever the display is ready at startup.

| Option | What happens |
|---|---|
| Run when Windows starts | Second Monitor opens when you sign in to your Windows account. |
| Start hidden in the tray | Double-click the icon by the clock to show the window. |
| Keep running in tray when closed | Closing the window hides it. Choose **Exit** from the tray menu to quit. |
| Start when saved tablet connects | The app loads the saved profile and starts streaming if the selected secondary display matches. |
| Open tablet app automatically | The app opens on the authorized tablet when it connects during a streaming session. |
| Close tablet app when stopped | The tablet app closes when you stop streaming, disconnect the monitor or exit Second Monitor. |
| Pause at Windows display timeout | Streaming pauses while the Windows display sleeps. The tablet can follow its own screen timeout. |

### Performance and diagnostics

To compare encoders before streaming, open **Tablet and tools > Tests and
diagnostics > Streaming benchmark**. It measures 120 synthetic frames per
encoder, including startup time. The test runs locally and excludes USB and
tablet latency. It can use matching decoder reports from the last 30 seconds.
You decide whether to apply the suggested encoder, resolution and FPS.

To measure the actual stream, select **Test live stream (15 s)** in the same
menu. Move a window around or play a video while the test runs. You’ll get
frame rates, throughput, USB write time, CPU and memory use, missed captures
and suggested settings. The test works with the dashboard turned off.

<details>
<summary>Reading the live performance dashboard</summary>

Enable **Advanced settings > Streaming > Live performance dashboard** before
starting. The chart shows the last 30 samples. Blue tracks PC output and the
dashed teal line tracks tablet FPS. Hover over a measurement for details.
The dashboard suggests changes when it detects a persistent slowdown. You
choose whether to make them.

**Encode + I/O** runs from the completed screenshot to the encoded packet,
including the FFmpeg pipes and queues. GPU capture combines both stages inside
FFmpeg, so separate capture and encoding times and missed capture slots are
unavailable. A dash means there’s no measurement.

Tablet FPS and skips need recent reports from Android v1.2. During a live
test, the tablet also acknowledges sampled frames. Timing starts at the
screenshot for Standard capture and at encoded output for GPU capture. It
includes the return trip to the PC and excludes physical screen scanout.

</details>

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

Windows treats the virtual display like another monitor. FFmpeg encodes it
as H.264 and ADB carries the video over USB. Android’s hardware decoder draws
the picture. Touch events travel back over the same cable.

## Build from source

### Windows app

Install the .NET 10 SDK. Right-click the Second Monitor tray icon and select
**Exit** before rebuilding. From the repository root, run either script.

```
build-exe.bat           builds the app folder
build-single-file.bat   builds app-single\SecondMonitor-local.exe
```

Both builds need the .NET 10 Desktop Runtime to run. The first build downloads
missing packages, including NAudio, from NuGet.org. Keep the files beside
`app\SecondMonitor.exe` together if you use the folder build.

Open `app\SecondMonitor.exe` or `app-single\SecondMonitor-local.exe` directly.
The title bar should say **Local build** followed by an eight-character ID.
If the window starts hidden, double-click the tray icon. Your installed
shortcut and older numbered EXEs still point to their own builds. The release
workflow creates `SecondMonitor-<version>.exe`.

### Android app

Install Android Studio. In SDK Manager, install Android SDK Platform 37 and
Build-Tools 36.0.0. Double-click `build-apk.bat` or run `.\build-apk.bat` in
PowerShell from the repository root. The script checks for a JDK with
`javac.exe` and `jlink.exe` and prints the output path.

The current debug build is `android\app\build\outputs\apk\debug\SecondMonitor-1.2-debug.apk`.
It uses your local debug key. Android requires the same signing key to update
an existing installation. If the keys differ, use a separate test device or
emulator. Uninstalling the existing app erases its local data.

For custom installations, set `JAVA_HOME` to Android Studio’s `jbr` folder or
a full JDK 21, and `ANDROID_HOME` to the Android SDK folder. You can also open
the `android` folder in Android Studio and select **Build > Generate App
Bundles or APKs > Build APK(s)**. If you rename the Android package, update
`TabletAppComponent` in `StreamSession.cs` to match.

### Windows installer

1. Run `build-exe.bat` to populate `app\`.
2. Copy the released tablet APK to `installer\SecondMonitor.apk`.
3. Install [Inno Setup 7](https://jrsoftware.org/isinfo.php) or newer, then run `build-installer.bat`.
4. Find the x64 installer at `installer\output\SecondMonitorSetup-<version>.exe`.

The script checks the standard Inno Setup 7 folders and PATH. For a custom
compiler location, set `ISCC` to the full path of `ISCC.exe`. Only the person
building the installer needs Inno Setup.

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
For later launches open **SecondMonitor.exe** directly. Keep the folder intact.
The [offline instructions](installer/offline/START-HERE.txt) cover manual driver
installation and manufacturer-specific USB drivers. Driver installation requires
administrator approval. Settings stay in the Windows user profile.

This is a local personal-use build. Review redistribution terms and source
obligations before sharing third-party binaries. The normal installer workflow
does not publish the offline package.

## Known limitations

- Streaming requires Windows and a USB connection with debugging enabled.
- Apps without touch support may handle taps but ignore swipes. Windows blocks
  touch in elevated apps unless Second Monitor also runs as administrator.
- The Windows installer includes Android v1.1. See [Android app](#android-app)
  for details about testing v1.2.

## Troubleshooting

| Problem | What to try |
|---|---|
| Windows still shows the old controls | Choose **Exit** in the tray, then open the new EXE directly. If startup fails, check `%LOCALAPPDATA%\SecondMonitor\startup-error.txt`. |
| Windows are stranded after stopping | Click **Disconnect monitor** to bring them back to your active displays. |
| The display comes back in the wrong place | Arrange it in Windows Display settings while Second Monitor is open, then disconnect and reconnect it. |
| The monitor won’t connect | Check the DisplayConfig error in the Activity log. Confirm Windows sees the monitor, click **Refresh** and select it again. |
| A resolution is missing | Add it to the driver’s settings file (`vdd_settings.xml` for Virtual Display Driver), then disable and re-enable the adapter in Device Manager. |
| The tablet app won’t open | Unlock it, check that the APK is installed and run `adb devices`. Accept the USB debugging prompt if the device is unauthorized. |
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
Windows and tablet checklist. The [next-week shortlist](docs/next-week.md)
and [deferred ideas](docs/backlog.md) track future work.

## Credits

[FFmpeg](https://ffmpeg.org/) encodes the video. A third-party display driver
provides the virtual monitor. The source repository includes neither binary.
