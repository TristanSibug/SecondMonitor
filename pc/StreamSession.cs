// ============================================================================
// StreamSession -- owns one run of video, USB discovery and touch input
//
// What it does, in plain English:
//   1. Runs "adb reverse" so the tablet can reach this PC through the USB cable.
//   2. Waits for the tablet app to connect.
//   3. Starts ffmpeg (the video encoder). There are two ways to feed it:
//        STANDARD capture: we take screenshots ourselves and give them to ffmpeg.
//        GPU capture:      ffmpeg grabs the screen by itself using the graphics
//                          card (ddagrab), so almost nothing goes through the CPU.
//   4. Reads the H.264 video coming out of ffmpeg, cuts it into one piece per
//      picture, and sends every piece to the tablet.
//   5. Listens for touch messages from the tablet and moves/clicks the mouse.
//
// The window (MainForm) just tells this class what settings to use, and shows
// the messages it sends back (Log, Status, Stats).
// ============================================================================

using System;
using System.Collections.Concurrent;  // ConcurrentQueue (a list two threads can safely share)
using System.ComponentModel;          // Win32Exception (the error when a program is not found)
using System.Diagnostics;             // Process (to run ffmpeg/adb), Stopwatch (timing)
using System.Drawing;                 // Bitmap, Graphics, Rectangle (for screenshots)
using System.Drawing.Imaging;         // PixelFormat, BitmapData
using System.Globalization;           // for parsing numbers like "0.5" the same on every PC
using System.IO;                      // streams (reading/writing bytes)
using System.Net;                     // IPAddress
using System.Net.Sockets;             // TcpListener, TcpClient (the network part)
using System.Runtime.InteropServices; // lets us call Windows functions (DllImport)
using System.Threading;               // Thread, Sleep
using System.Windows.Forms;           // Cursor, Cursors

class StreamSession : IStreamSession
{
    // ------------------------------------------------------------------
    // Fixed settings
    // ------------------------------------------------------------------
    int localPort;
    const int Port = 7777;               // must match "adb reverse" and the Android app
    const string FfmpegPath = "ffmpeg";  // works if ffmpeg.exe is next to this program or in PATH

    // The tablet app's name, used to open and close it with adb.
    // If you rename the package in the Android project, change TabletPackage here too.
    const string TabletPackage = "com.example.secondmonitor";
    const string TabletAppComponent = TabletPackage + "/.MainActivity"; // "package name / activity name"

    // ------------------------------------------------------------------
    // Messages we send to the window. The window "subscribes" to these.
    // ------------------------------------------------------------------
    public event Action<string> Log;     // lines for the log box
    public event Action<string> Status;  // short status text ("Waiting for the tablet...")
    public event Action<DecoderReport> ReportDecoder;
    public event Action<HealthSample> Stats;   // optional live dashboard

    // ------------------------------------------------------------------
    // Windows functions we borrow from user32.dll / winmm.dll
    // ------------------------------------------------------------------

    // Windows normally wakes sleeping threads only every ~15 milliseconds.
    // That is too coarse for 60 frames per second (one frame = ~16 ms).
    // This asks Windows to wake us every 1 millisecond instead.
    [DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint milliseconds);

    // Moves the mouse pointer to an exact pixel position on the whole desktop.
    [DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);

    // Simulates mouse button presses (we use it for left button down / up).
    [DllImport("user32.dll")]
    static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

    const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    const uint MOUSEEVENTF_LEFTUP = 0x0004;

    // ------------------------------------------------------------------
    // Things this class remembers while it runs
    // ------------------------------------------------------------------
    AppSettings settings;                 // the options chosen in the window
    Rectangle monitorBounds;              // position + size of the monitor we share
    string monitorDeviceName;             // Windows' name for it, like \\.\DISPLAY8
    volatile bool running = false;        // true between Start() and Stop()
    volatile TcpClient currentClient;     // the tablet connection (so Stop() can close it)
    volatile NetworkStream currentNet;    // the same connection as a stream (so we can say goodbye on it)
    readonly object netWriteLock = new object(); // only one thread may write to the tablet at a time

    int shutdownPrepared;                 // send goodbye at most once for this session
    volatile Process currentFfmpeg;       // the running ffmpeg (so Stop() can close it)
    volatile TcpListener currentListener; // the "door" waiting for the tablet (so Stop() can close it)
    volatile string deviceSerial;         // the plugged-in tablet's adb name (null = none known yet)
    volatile bool monitorMissing;
    readonly object resources = new object();
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    Thread listenThread, watchThread;
    bool used;
    bool timerStarted;
    public string DeviceSerial { get { return deviceSerial; } }
    readonly UsbDiscovery usb;
    public StreamSession(string serial = null, UsbDiscovery discovery = null)
    {
        deviceSerial = serial;
        usb = discovery ?? new UsbDiscovery();
    }

    // Timing for the dashboard and live benchmark (standard capture only).
    // The capture thread writes down the time each screenshot started; the sending thread
    // reads them back when that picture has been sent, and so measures how long the PC took.
    readonly ConcurrentQueue<CaptureStamp> frameStamps = new();

    // ==================================================================
    // Small helpers to send messages to the window
    // ==================================================================
    void WriteLog(string message)
    {
        Action<string> handler = Log;
        if (handler != null) handler(message);
    }

    void SetStatus(string message)
    {
        Action<string> handler = Status;
        if (handler != null) handler(message);
    }

    // ==================================================================
    // Start: called when you press the Start button.
    // Returns true if it started, false if something stopped it.
    // ==================================================================
    public bool Start(AppSettings newSettings, MonitorTarget screen)
    {
        if (used || ShutdownGuard.IsShuttingDown) return false;
        used = true;

        settings = newSettings.Copy();
        maxBitrate = settings.BitrateKbps;
        Rectangle bounds = screen.Bounds;
        monitorBounds = bounds;
        monitorDeviceName = screen.DeviceName; // remembered so we can find it again later

        // H.264 video needs an even width and height.
        if (bounds.Width % 2 != 0 || bounds.Height % 2 != 0)
        {
            WriteLog("The monitor size must be even numbers (like 1280x800).");
            return false;
        }

        // Ask Windows for 1 ms timer precision (see the comment on timeBeginPeriod)
        timerStarted = timeBeginPeriod(1) == 0;

        // Run below the game's priority (or normal priority), depending on the checkbox
        try
        {
            Process.GetCurrentProcess().PriorityClass =
                settings.LowerPriority ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
        }
        catch
        {
            // Not allowed for some reason. Not important, keep going.
        }

        // Open a TCP "door" on this PC. IPAddress.Loopback = 127.0.0.1 = only this PC.
        // The USB cable reaches it because of "adb reverse".
        TcpListener listener;
        try
        {
            // Each run gets a fresh local endpoint so a stale reverse mapping on a
            // different tablet cannot connect when the preferred device changes.
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            localPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        catch (SocketException ex)
        {
            WriteLog("Could not open a local streaming port: " + ex.Message);
            WriteLog("Check Windows network permissions and try starting again.");
            if (timerStarted) { timeEndPeriod(1); timerStarted = false; }
            return false;
        }

        currentListener = listener;
        running = true;

        listenThread = new Thread(() => ListenLoop(listener));
        listenThread.IsBackground = true; // dies automatically when the program closes
        listenThread.Start();

        // This thread watches for the tablet being plugged in. When it appears, it sets up the
        // USB tunnel ("adb reverse") and, if you want, opens the app on the tablet.
        usb.Latest = null;
        watchThread = new Thread(() => WatchDevices());
        watchThread.IsBackground = true;
        watchThread.Start();

        WriteLog("Sharing monitor " + monitorBounds.Width + "x" + monitorBounds.Height
            + " at (" + monitorBounds.X + "," + monitorBounds.Y + ")");
        WriteLog("Encoder: " + settings.Encoder + "   Capture: " + (settings.GpuCapture ? "GPU" : "standard")
            + "   Target: " + settings.Fps + " fps   Bitrate: " + settings.BitrateKbps + " kbit/s");
        SetStatus("Waiting for the tablet...");
        return true;
    }

    // ==================================================================
    // Stop: called when you press the Stop button (or close the window).
    // ==================================================================
    public void Stop()
    {
        running = false;
        stop.Cancel();
        lock (resources)
        {
            try { currentClient?.Close(); } catch { }
            StopFfmpeg(currentFfmpeg);
            try { currentListener?.Stop(); } catch { }
        }
        // Bounded joins keep Stop responsive; each Start owns a fresh StreamSession,
        // so any late cleanup can only touch this session's resources.
        JoinWorker(listenThread);
        JoinWorker(watchThread);
        if (timerStarted) { timeEndPeriod(1); timerStarted = false; }

        SetStatus("Stopped");
        WriteLog("Stopped.");
    }

    // ==================================================================
    // SayGoodbye: tells the tablet app to close ITSELF, through the video connection.
    // No adb is needed, so this also works while Windows is shutting down.
    // (An old tablet app does not understand it and just reconnects later; harmless.)
    // ==================================================================
    public void SayGoodbye()
    {
        NetworkStream net = currentNet;
        if (net == null) return; // no tablet connected

        bool gotLock = false;
        try
        {
            // Wait at most half a second for the video sender to finish its current picture
            gotLock = Monitor.TryEnter(netWriteLock, 500);
            if (!gotLock) return;

            // A picture size of -1 is our secret "goodbye" signal
            byte[] bye = new byte[4];
            PutInt(bye, 0, -1);
            net.Write(bye, 0, 4);
            net.Flush();
        }
        catch
        {
            // The tablet is already gone. Nothing to do.
        }
        finally
        {
            if (gotLock) Monitor.Exit(netWriteLock);
        }

        Thread.Sleep(400); // give the message a moment to leave before the connection is closed
    }

    // ==================================================================
    // PrepareForShutdown: call this the moment Windows starts shutting down / logging off.
    // It stops all new adb runs and tells the tablet app to close itself.
    // ==================================================================
    public void PrepareForShutdown()
    {
        ShutdownGuard.BeginShutdown();
        if (Interlocked.Exchange(ref shutdownPrepared, 1) != 0) return;
        SayGoodbye();
    }

    // ==================================================================
    // RunAdbReverse maps Android port 7777 to the current Windows loopback port.
    // Called by automatic USB recovery, including after re-plugging the cable.
    // ==================================================================
    bool RunAdbReverse()
    {
        CommandResult result = RunAdb(AdbPrefix() + "reverse tcp:" + Port + " tcp:" + localPort, 8000);
        if (result.Cancelled) return false;
        if (result.Success) WriteLog("adb reverse OK (USB tunnel is ready).");
        else WriteLog("Could not set up USB tunnel: " + Describe(result));
        return result.Success;
    }

    // ==================================================================
    // AdbPrefix: if we know which tablet is plugged in, adb commands must say
    // "-s <name>" so they go to that tablet (needed when more than one device is connected).
    // ==================================================================
    string AdbPrefix()
    {
        string serial = deviceSerial;
        return serial != null ? "-s \"" + serial.Replace("\"", "") + "\" " : "";
    }

    // ==================================================================
    // QueryDevice: asks adb which devices are plugged in.
    //   serial = the selected device (or null)
    //   state  = "device" (ready), "unauthorized" (tablet must tap Allow),
    //            "offline", or "none" (nothing found / adb missing)
    // ==================================================================
    void QueryDevice(out string serial, out string state)
    {
        serial = null;
        state = "none";

        CommandResult result = AdbDiscovery.Shared.Run("devices", stop.Token, preferred: settings.TabletSerial);
        if (running && !result.Cancelled) usb.Latest = result;
        string text = result.Success ? result.Output : null;
        if (text == null)
        {
            state = "unknown";
            return;
        }

        var devices = TabletInfo.Devices(text);
        serial = TabletInfo.Select(devices,settings.TabletSerial);
        if (serial != null) state = "device";
        else if (devices.Length > 1 && string.IsNullOrEmpty(settings.TabletSerial)) state = "multiple";
        else if (text.Contains("\tunauthorized")) state = "unauthorized";
        else if (text.Contains("\toffline")) state = "offline";
    }

    // ==================================================================
    // WatchDevices: runs in the background while streaming is on.
    // It checks on device changes with a polling fallback. When the tablet APPEARS
    // (plugged in, or already plugged in when you pressed Start) it runs
    // "adb reverse" and opens the app on the tablet.
    // ==================================================================
    void WatchDevices()
    {
        string lastSerial = null;
        string lastState = null;
        UsbRecovery recovery = new UsbRecovery();
        var waits = new[] { stop.Token.WaitHandle, usb.Changed };
        Stopwatch clock = Stopwatch.StartNew();
        while (running && !ShutdownGuard.IsShuttingDown)
        {
            string serial, state;
            QueryDevice(out serial, out state);
            if (!running || ShutdownGuard.IsShuttingDown) break;
            if (state == "device")
            {
                if (serial != lastSerial) WriteLog("Tablet detected (" + serial + ").");
                if (settings.TabletSerial == "") settings.TabletSerial = serial;
                deviceSerial = serial;
                bool connected = currentClient != null;
                if (recovery.ShouldAttempt(serial, connected, clock.ElapsedMilliseconds))
                {
                    bool ready = RunAdbReverse();
                    if (ready && running && settings.AutoOpenTabletApp) ready = OpenTabletApp();
                    recovery.AttemptFinished(ready, clock.ElapsedMilliseconds);
                }
                lastSerial = serial;
            }
            else if (state != "unknown")
            {
                recovery.ShouldAttempt(null, false, clock.ElapsedMilliseconds);
                if (lastSerial != null)
                {
                    WriteLog("USB connection lost. Waiting for the tablet.");
                    currentClient?.Close();
                }
                lastSerial = null; deviceSerial = null;
                if (state != lastState && state == "multiple")
                    WriteLog("Multiple tablets detected. Choose one in Tablet and tools.");
                else if (state != lastState && state == "none")
                    WriteLog("Waiting for the tablet over USB. If it stays missing, unlock it and reconnect the cable.");
                else if (state != lastState && state == "unauthorized")
                    WriteLog("Tablet connected: tap Allow for USB debugging on its screen.");
                else if (state != lastState && state == "offline")
                    WriteLog("Tablet is offline. Unlock it and reconnect the USB cable.");
            }
            lastState = state;
            int delay = usb.Delay(Environment.TickCount64,currentClient != null,state is "unauthorized" or "offline");
            int wake = WaitHandle.WaitAny(waits,delay);
            if (wake == 0 || (wake == 1 && stop.Token.WaitHandle.WaitOne(150))) break;
        }
    }

    // ==================================================================
    // OpenTabletApp: opens the Second Monitor app on the tablet using adb.
    // (public so the window's "Open tablet app" button can use it)
    // ==================================================================
    public bool OpenTabletApp()
    {
        string prefix = AdbPrefix();
        RunAdb(prefix + "shell input keyevent 224", 8000);
        CommandResult result = RunAdb(prefix + "shell am start -n " + TabletAppComponent, 8000);
        // am may report a launch error with exit code zero on old Android versions.
        bool ok = result.Success && result.Output.IndexOf("Error", StringComparison.OrdinalIgnoreCase) < 0;
        if (!result.Cancelled) WriteLog(ok ? "Opened the app on the tablet." : "Could not open tablet app: " + Describe(result));
        return ok;
    }

    // ==================================================================
    // CloseTabletApp: closes the Second Monitor app on the tablet using adb
    // ("force-stop" = stop the app completely).
    // (public so the window can call it from a button, and when you press Stop)
    // ==================================================================
    public void CloseTabletApp()
    {
        if (deviceSerial == null) return;
        CommandResult result = RunAdb(AdbPrefix() + "shell am force-stop " + TabletPackage, 8000);
        if (!result.Cancelled) WriteLog(result.Success ? "Closed the app on the tablet." : "Could not close tablet app: " + Describe(result));
    }

    // ==================================================================
    // RefreshMonitorBounds: finds our monitor again by its Windows name and
    // updates its position and size, in case you changed the display layout.
    // ==================================================================
    bool RefreshMonitorBounds()
    {
        if (!string.IsNullOrEmpty(settings.MonitorIdentity))
        {
            DesktopMonitor match = Array.Find(DisplayTopology.ListMonitors(monitorDeviceName,null,null),
                d => d.Attached && string.Equals(d.Identity, settings.MonitorIdentity, StringComparison.OrdinalIgnoreCase));
            if (match == null) { monitorMissing = true; return false; }
            monitorDeviceName = match.DeviceName;
        }
        foreach (Screen s in Screen.AllScreens)
        {
            if (s.DeviceName == monitorDeviceName)
            {
                if (s.Bounds != monitorBounds)
                {
                    WriteLog("The monitor changed: now " + s.Bounds.Width + "x" + s.Bounds.Height
                        + " at (" + s.Bounds.X + "," + s.Bounds.Y + "). Using the new values.");
                    monitorBounds = s.Bounds;
                }
                monitorMissing = false;
                return true;
            }
        }

        monitorMissing = true;
        WriteLog("Selected monitor is unavailable. Waiting for it to return.");
        SetStatus("Waiting for the selected monitor...");
        return false;
    }

    // ==================================================================
    // ListenLoop: waits for a tablet, handles it, then waits for the next.
    // ==================================================================
    readonly StreamRecovery recovery = new();
    int maxBitrate;
    readonly RateControl rate = new();
    long skippedCaptures;
    volatile bool delivered, desktopLost;
    long lastSent;

    void ListenLoop(TcpListener myListener)
    {
        try
        {
            while (running)
            {
                TcpClient client;
                try
                {
                    client = myListener.AcceptTcpClient(); // waits here until the tablet connects
                }
                catch
                {
                    break; // the listener was closed
                }

                // If we were woken up by Stop(), leave without doing anything
                if (!running)
                {
                    client.Close();
                    break;
                }

                lock (resources)
                {
                    if (!running) { client.Close(); break; }
                    currentClient = client;
                }
                WriteLog("Tablet connected!");
                SetStatus("Tablet connected - starting stream...");
                Interlocked.Exchange(ref skippedCaptures,0);
                delivered = desktopLost = false;

                try
                {
                    HandleClient(client);
                }
                catch (Exception ex)
                {
                    // Happens normally when you unplug the cable or close the app
                    WriteLog("Connection ended: " + ex.Message);
                }
                finally
                {
                    client.Close();
                    currentClient = null;
                    currentNet = null;
                }

                if (!running) break;
                int delay = recovery.ReconnectDelay(delivered || monitorMissing,
                    desktopLost && !monitorMissing, Environment.TickCount64);
                string fallback = recovery.Fallback(settings);
                if (fallback != null) WriteLog("Retrying with " + fallback + " for this run only.");
                if (delay > 0) stop.Token.WaitHandle.WaitOne(delay);

                if (running)
                {
                    SetStatus(monitorMissing ? "Waiting for the selected monitor..." : "Reconnecting to the tablet...");
                    WriteLog("Waiting for the tablet again...");
                }
            }
        }
        finally
        {
            try { myListener.Stop(); } catch { }
        }
    }

    // ==================================================================
    // HandleClient: runs while one tablet is connected
    // ==================================================================
    void HandleClient(TcpClient client)
    {
        client.SendTimeout = 3000; // bound writes during a stalled USB connection/shutdown
        client.NoDelay = true; // send small packets right away (less lag)
        NetworkStream net = client.GetStream();
        currentNet = net; // so SayGoodbye() can reach the tablet

        // The monitor may have been moved or resized in Windows' display settings since
        // we pressed Start, so look up its CURRENT position and size.
        if (!RefreshMonitorBounds()) return;
        if (monitorBounds.Width % 2 != 0 || monitorBounds.Height % 2 != 0)
        {
            WriteLog("The monitor size is now " + monitorBounds.Width + "x" + monitorBounds.Height
                + ". H.264 needs even numbers. Change its resolution in Windows display settings.");
            stop.Token.WaitHandle.WaitOne(3000);
            return;
        }

        int width = monitorBounds.Width;
        int height = monitorBounds.Height;

        // First thing the tablet receives: the video size (two 4-byte numbers).
        byte[] hello = new byte[8];
        PutInt(hello, 0, width);
        PutInt(hello, 4, height);
        net.Write(hello, 0, 8);

        // For GPU capture, ffmpeg needs to know WHICH screen (its own numbering).
        int gpuOutput = settings.GpuOutputIndex;
        if (settings.GpuCapture && gpuOutput < 0)
        {
            gpuOutput = GpuOutput.Find(monitorDeviceName, monitorBounds);
            if (gpuOutput < 0)
            {
                WriteLog("GPU capture: could not find the screen automatically.");
                WriteLog("Use Standard capture or choose the correct GPU output manually.");
                stop.Token.WaitHandle.WaitOne(3000); // so we do not spam the log if the tablet keeps reconnecting
                return;
            }
            WriteLog("GPU capture will use screen number " + gpuOutput + ".");
        }

        var live = new LiveStream(monitorBounds,deviceSerial,settings);
        Live = live;
        var touch = new Thread(() => {
            ReadTouchLoop(net,live);
            lock (resources)
            {
                if (currentClient == client)
                {
                    client.Close();
                    StopFfmpeg(currentFfmpeg);
                }
            }
        }) { IsBackground = true };
        touch.Start();
        try
        {
            // Change rate at a complete frame boundary. Preserve the USB socket,
            // input contacts and decoder while replacing only the encoder.
            while (running && client.Connected && !ShutdownGuard.IsShuttingDown)
            {
                int next = RunEncoder(client,live,net,width,height,gpuOutput);
                if (next <= 0 || !running || !client.Connected) break;
                settings.BitrateKbps = next;
                rate.EncoderRestarted();
                WriteLog($"Adjusting encoder to {next} kbit/s on the current USB connection.");
            }
        }
        finally
        {
            live.Playing = false;
            Live = null;
            pixels = null;
            client.Close();
            JoinWorker(touch);
        }
    }

    public volatile LiveStream Live;
    // The capture thread is sequential across rate changes and reconnections.
    byte[] pixels;

    int RunEncoder(TcpClient client,LiveStream live,NetworkStream net,int width,int height,int gpuOutput)
    {
        using Process ffmpeg = StartFfmpeg(width,height,gpuOutput);
        lock (resources)
        {
            if (!running || !client.Connected) { StopFfmpeg(ffmpeg); return 0; }
            currentFfmpeg = ffmpeg;
        }
        Interlocked.Exchange(ref lastSent,Environment.TickCount64);
        long audioDeadline = Environment.TickCount64 + 4000;
        using var watchdog = new System.Threading.Timer(_ => {
            if (running && settings.StreamAudio && !live.AudioOffered && live.Playing &&
                Environment.TickCount64 >= audioDeadline && Interlocked.Exchange(ref audioDeadline,long.MaxValue) != long.MaxValue)
                WriteLog("Audio unavailable on this APK. Install the audio-capable Android build to hear PC sound. Video will continue.");
            if (!running || Environment.TickCount64-Interlocked.Read(ref lastSent) < 8000) return;
            lock (resources)
            {
                if (currentFfmpeg != ffmpeg) return;
                WriteLog("No frames for eight seconds. Restarting the stream.");
                client.Close();
                StopFfmpeg(ffmpeg);
            }
        },null,1000,1000);
        int next = 0;
        var errors = new Thread(() => EchoFfmpegErrors(ffmpeg)) { IsBackground = true };
        var pump = new Thread(() => PumpVideoToTablet(ffmpeg,net,live,out next)) { IsBackground = true };
        try
        {
            errors.Start();
            pump.Start();
            if (settings.GpuCapture) pump.Join();
            else
            {
                try { CaptureLoop(ffmpeg,width,height,live); }
                catch (IOException) when (next > 0) { } // Expected closed pipe during a rate switch.
            }
        }
        finally
        {
            StopFfmpeg(ffmpeg);
            if (pump.IsAlive && !pump.Join(1500)) { client.Close(); next = 0; }
            if (errors.IsAlive) JoinWorker(errors);
            lock (resources) { if (currentFfmpeg == ffmpeg) currentFfmpeg = null; }
        }
        return next;
    }

    static void JoinWorker(Thread thread)
    {
        if (thread != null && thread != Thread.CurrentThread) thread.Join(1500);
    }

    // Called on a Windows display-change notification for both capture modes.
    public void DisplayChanged()
    {
        lock (resources)
        {
            if (!running || currentClient == null) return;
            if (!settings.GpuCapture && string.IsNullOrEmpty(settings.MonitorIdentity))
            {
                foreach (Screen screen in Screen.AllScreens)
                    if (screen.DeviceName == monitorDeviceName && screen.Bounds == monitorBounds) return;
            }
            WriteLog("Display changed. Reconnecting with the current monitor dimensions.");
            currentClient.Close();
            StopFfmpeg(currentFfmpeg);
        }
    }

    // ==================================================================
    // StartFfmpeg: launches ffmpeg.exe with the right settings
    // ==================================================================
    Process StartFfmpeg(int width, int height, int gpuOutput)
    {
        string arguments = BuildFfmpegArguments(settings, width, height, gpuOutput);
        WriteLog("Starting: ffmpeg " + arguments);

        ProcessStartInfo info = new ProcessStartInfo(ToolFinder.Find(FfmpegPath), arguments);
        info.UseShellExecute = false;        // needed so we can connect to its input/output
        info.RedirectStandardInput = true;   // standard capture: we WRITE raw pictures into ffmpeg
        info.RedirectStandardOutput = true;  // we READ encoded H.264 video out of ffmpeg
        info.RedirectStandardError = true;   // we READ ffmpeg's messages
        info.CreateNoWindow = true;          // no extra black window

        try
        {
            Process started = null;
            if (!ShutdownGuard.TryStart(() => started = Process.Start(info), stop.Token, out _))
                throw new OperationCanceledException("Shutdown cancelled encoder startup.");

            // Make ffmpeg lower priority than your game too (it does the heavy encoding work)
            if (settings.LowerPriority)
            {
                try { started.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch { /* not allowed for some reason; not important, keep going */ }
            }

            return started;
        }
        catch (Win32Exception)
        {
            WriteLog("Could not start ffmpeg. Put ffmpeg.exe next to SecondMonitor.exe,");
            WriteLog("or install it (winget install Gyan.FFmpeg) and restart this program.");
            throw;
        }
    }

    // ==================================================================
    // BuildFfmpegArguments: the text of options we give ffmpeg
    // ==================================================================
    internal static string BuildFfmpegArguments(AppSettings settings, int width, int height, int gpuOutput, bool probe = false)
    {
        string encoderName = settings.Encoder;
        int fps = settings.Fps;

        // ---------------- INPUT: where do the pictures come from? ----------------
        string input;
        if (probe && !settings.GpuCapture)
        {
            input = $"-hide_banner -loglevel error -nostdin -f lavfi -i color=size={width}x{height}:rate={fps} ";
        }
        else if (!settings.GpuCapture)
        {
            // STANDARD: raw pictures arrive through the pipe ("-i -" = read from my input pipe).
            // "bgra" matches how Windows stores our screenshot pixels (Blue, Green, Red, Alpha).
            // Rawvideo already has explicit framing. nobuffer discards the initial probe frame,
            // so leave it off: one screenshot must produce one immediately usable packet.
            input = "-hide_banner -loglevel warning -nostats "
                + "-f rawvideo -pix_fmt bgra "
                + "-video_size " + width + "x" + height + " "
                + "-framerate " + fps + " -i - ";
        }
        else
        {
            // GPU: ffmpeg's "ddagrab" filter grabs the screen using the graphics card.
            // The pictures stay in video memory, which is why this uses so little CPU.
            string capture = "ddagrab=output_idx=" + gpuOutput + ":framerate=" + fps + ":draw_mouse=1";
            string chain;
            string deviceOption = "";

            if (encoderName == "libx264" || encoderName == "h264_amf")
            {
                // The CPU encoder cannot read video memory, so copy each picture into normal memory.
                // AMD's encoder refused the video-memory picture on your PC (error 18),
                // so it gets the normal-memory picture too.
                chain = capture + ",hwdownload,format=bgra";
            }
            else if (encoderName == "h264_qsv")
            {
                // Intel's encoder wants its own kind of video-memory picture.
                chain = capture + ",hwmap=derive_device=qsv,format=qsv";
                deviceOption = "-init_hw_device d3d11va ";
            }
            else
            {
                // The NVIDIA encoder can take the video-memory picture directly.
                chain = capture;
            }

            // -nostdin = ffmpeg must not wait for keyboard input (we have no console)
            input = "-hide_banner -loglevel warning -nostats -nostdin " + deviceOption
                + "-filter_complex \"" + chain + "\" ";
        }

        // ---------------- ENCODER: which H.264 encoder, with "fast, no delay" settings ----------------
        string encoder = EncoderSample.EncoderOptions(settings);

        // Hardware encoders do not always repeat the SPS/PPS settings block in the stream,
        // but the tablet needs it. These options make ffmpeg put it in front of every keyframe.
        // (libx264 already does this by itself, so we leave it alone.)
        string bitstreamFilters = "h264_metadata=aud=insert";
        if (encoderName != "libx264")
        {
            encoder += " -flags +global_header";
            bitstreamFilters = "dump_extra=freq=keyframe," + bitstreamFilters;
        }

        // AVI chunks frame the local pipe so each encoded picture can be sent as
        // soon as it is complete. The container is stripped before tablet delivery.
        // Disable B frames to keep packet order equal to display order.
        string output = " -g " + fps
            + " -bf 0 -bsf:v " + bitstreamFilters + " -flush_packets 1 -f avi pipe:1";

        // Probe a single frame locally. No screen contents are written to disk or USB.
        if (probe) output = " -bf 0 -frames:v 1 -f null -";
        return input + encoder + output;
    }

    // ==================================================================
    CommandResult RunAdb(string arguments, int timeoutMs)
    {
        if (ShutdownGuard.IsShuttingDown) return new CommandResult { Cancelled = true };
        return AdbDiscovery.Shared.Run(arguments, stop.Token, timeoutMs);
    }

    static string Describe(CommandResult result)
    {
        if (result.Cancelled) return "cancelled";
        if (result.TimedOut) return "command timed out. Check the USB cable and tablet authorization.";
        if (!result.Started) return "program not found or could not start. " + result.Output.Trim();
        return "exit code " + result.ExitCode + ": " + result.Output.Trim();
    }

    // ==================================================================
    // StopFfmpeg: closes ffmpeg (ignoring errors if it is already closed)
    // ==================================================================
    static void StopFfmpeg(Process ffmpeg)
    {
        if (ffmpeg == null) return;
        try
        {
            if (!ffmpeg.HasExited) ffmpeg.Kill();
        }
        catch
        {
            // already gone, nothing to do
        }
    }

    // ==================================================================
    // EchoFfmpegErrors: copies anything ffmpeg says (warnings/errors) into the log
    // ==================================================================
    void EchoFfmpegErrors(Process ffmpeg)
    {
        try
        {
            string line;
            while ((line = ffmpeg.StandardError.ReadLine()) != null)
            {
                if (StreamRecovery.LostDesktop(line))
                {
                    lock (resources)
                    {
                        if (currentFfmpeg == ffmpeg) desktopLost = true;
                    }
                }
                WriteLog("[ffmpeg] " + line);
            }
        }
        catch
        {
            // ffmpeg closed, nothing to do
        }
    }

    // ==================================================================
    // CaptureLoop (STANDARD capture only):
    // screenshot -> raw bytes -> into ffmpeg, many times a second
    // ==================================================================
    void CaptureLoop(Process ffmpeg, int width, int height, LiveStream live)
    {
        Stream toFfmpeg = ffmpeg.StandardInput.BaseStream;
        int fps = settings.Fps;

        // Give GDI+ the actual pipe buffer. Its address remains stable until the bitmap is disposed.
        int length = checked(width * height * 4);
        if (pixels?.Length != length) pixels = GC.AllocateArray<byte>(length,pinned:true);
        byte[] frameBytes = pixels;
        Bitmap shot = new Bitmap(width,height,width*4,PixelFormat.Format32bppArgb,
            Marshal.UnsafeAddrOfPinnedArrayElement(frameBytes,0));
        Graphics graphics = Graphics.FromImage(shot);
        var pointer = new DesktopCursor();

        // Timing: we aim for one frame every (1/fps) second.
        // Stopwatch.GetTimestamp() counts in tiny "ticks"; Frequency = ticks per second.
        long ticksPerFrame = Stopwatch.Frequency / fps;
        long nextFrameAt = Stopwatch.GetTimestamp();

        // Report detailed timings every five seconds with the live dashboard.
        bool timing = settings.ShowFps;
        long sumShotTicks = 0, maxShotTicks = 0;   // time to take the screenshot and copy it
        long sumWriteTicks = 0, maxWriteTicks = 0; // time spent waiting to hand the frame to ffmpeg
        int timedFrames = 0;
        Stopwatch reportTimer = Stopwatch.StartNew();

        // Forget stamps left over from an earlier connection
        frameStamps.Clear();

        try
        {
            while (running)
            {
                long frameStart = Stopwatch.GetTimestamp(); // for the timing test

                // (a) Take a screenshot of just the virtual monitor
                graphics.CopyFromScreen(
                    monitorBounds.X, monitorBounds.Y, // where to start on the desktop
                    0, 0,                             // where to put it in our bitmap
                    monitorBounds.Size);              // how big

                // (b) Windows screenshots do NOT include the mouse pointer,
                // so we paint the pointer onto the screenshot ourselves.
                pointer.Draw(graphics,monitorBounds);
                graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);

                long shotDone = Stopwatch.GetTimestamp(); // for the timing test
                if (timing || live.Trial != null) frameStamps.Enqueue(new(frameStart,shotDone)); // the sending thread will match this to the picture

                // (d) Give the frame to ffmpeg. If ffmpeg is busy this waits, which
                // naturally slows us down to the speed of the encoder.
                toFfmpeg.Write(frameBytes, 0, frameBytes.Length);

                if (timing)
                {
                    long writeDone = Stopwatch.GetTimestamp();
                    long shotTicks = shotDone - frameStart;
                    long writeTicks = writeDone - shotDone;
                    sumShotTicks += shotTicks;
                    sumWriteTicks += writeTicks;
                    if (shotTicks > maxShotTicks) maxShotTicks = shotTicks;
                    if (writeTicks > maxWriteTicks) maxWriteTicks = writeTicks;
                    timedFrames++;

                    if (reportTimer.ElapsedMilliseconds >= 5000 && timedFrames > 0)
                    {
                        double toMs = 1000.0 / Stopwatch.Frequency; // ticks -> milliseconds
                        WriteLog("[timing] screenshot: average " + (sumShotTicks * toMs / timedFrames).ToString("F1", CultureInfo.InvariantCulture)
                            + " ms, worst " + (maxShotTicks * toMs).ToString("F1", CultureInfo.InvariantCulture)
                            + " ms   |   handing frame to ffmpeg: average " + (sumWriteTicks * toMs / timedFrames).ToString("F1", CultureInfo.InvariantCulture)
                            + " ms, worst " + (maxWriteTicks * toMs).ToString("F1", CultureInfo.InvariantCulture) + " ms");
                        sumShotTicks = 0; maxShotTicks = 0;
                        sumWriteTicks = 0; maxWriteTicks = 0;
                        timedFrames = 0;
                        reportTimer.Restart();
                    }
                }

                // (e) Wait until it is time for the next frame.
                nextFrameAt += ticksPerFrame;
                long now = Stopwatch.GetTimestamp();
                long waitTicks = nextFrameAt - now;
                if (waitTicks > 0)
                {
                    int waitMs = (int)(waitTicks * 1000 / Stopwatch.Frequency);
                    if (waitMs > 0) Thread.Sleep(waitMs);
                }
                else if (waitTicks <= -ticksPerFrame)
                {
                    // Skip overdue capture slots before encoding. Never discard a dependent H.264 packet.
                    Interlocked.Add(ref skippedCaptures, -waitTicks / ticksPerFrame);
                    nextFrameAt = now;
                }
            }
        }
        finally
        {
            graphics.Dispose();
            shot.Dispose();
            GC.KeepAlive(frameBytes);
        }
    }

    // ==================================================================
    // PumpVideoToTablet: strips the local AVI container and sends each complete
    // H.264 access unit immediately, without waiting for the next picture's AUD.
    //
    // What we send to the tablet for each picture:
    //   [4 bytes: size][the picture's bytes]
    // ==================================================================
    void PumpVideoToTablet(Process ffmpeg, NetworkStream net, LiveStream live, out int next)
    {
        next = 0;
        try
        {
            var frames = new AviFrameReader(ffmpeg.StandardOutput.BaseStream);
            byte[] buffer = new byte[512*1024];
            using var host = Process.GetCurrentProcess();
            TimeSpan Cpu() => host.TotalProcessorTime + ffmpeg.TotalProcessorTime;
            var trial = live.Trial;
            bool measure = settings.ShowFps || trial != null;
            TimeSpan cpu = measure ? Cpu() : default;
            long started = Stopwatch.GetTimestamp(), blocked = 0, bytes = 0, totalPc = 0;
            long missed = Interlocked.Read(ref skippedCaptures);
            int count = 0, timed = 0, pictureSize;
            FrameTiming timing = default;
            bool first = true;
            while ((pictureSize = frames.ReadInto(ref buffer,12)) != 0)
            {
                if (trial != live.Trial)
                {
                    trial = live.Trial;
                    if (!settings.ShowFps) frameStamps.Clear();
                    measure = settings.ShowFps || trial != null;
                    if (measure) cpu = Cpu();
                    started = Stopwatch.GetTimestamp();
                    timing = default;
                    count = timed = 0;
                    blocked = bytes = totalPc = 0;
                    missed = Interlocked.Read(ref skippedCaptures);
                }
                long capture = 0;
                if (!settings.GpuCapture && measure)
                {
                    while (frameStamps.Count > 20) frameStamps.TryDequeue(out _);
                    if (frameStamps.TryDequeue(out var stamp))
                    {
                        capture = stamp.Start;
                        timing.Add(stamp,Stopwatch.GetTimestamp());
                    }
                }
                PutInt(buffer,8,pictureSize);
                long before = Stopwatch.GetTimestamp();
                int id = trial?.Probe(live,capture != 0 ? capture : before) ?? 0;
                if (id > 0)
                {
                    PutInt(buffer,0,-3);
                    PutInt(buffer,4,id);
                }
                lock (netWriteLock)
                {
                    int offset = id > 0 ? 0 : 8;
                    net.Write(buffer,offset,pictureSize+12-offset);
                }
                Interlocked.Exchange(ref lastSent,Environment.TickCount64);
                if (first)
                {
                    first = false;
                    live.Playing = delivered = true;
                    SetStatus("Tablet connected - streaming");
                }
                if (!measure && !settings.AdaptiveRate) continue;
                long now = Stopwatch.GetTimestamp();
                blocked += now-before;
                if (capture != 0) { totalPc += now-capture; timed++; }
                count++;
                bytes += pictureSize+4;
                double seconds = (now-started)/(double)Stopwatch.Frequency;
                if (seconds < 1) continue;
                double writeMs = blocked*1000.0/Stopwatch.Frequency;
                if (measure)
                {
                    host.Refresh();
                    ffmpeg.Refresh();
                    TimeSpan used = Cpu();
                    double load = (used-cpu).TotalSeconds/seconds/Environment.ProcessorCount;
                    cpu = used;
                    long memory = (host.WorkingSet64+ffmpeg.WorkingSet64)/1048576;
                    long skipped = Interlocked.Read(ref skippedCaptures);
                    double pc = totalPc*1000.0/Stopwatch.Frequency/Math.Max(1,timed);
                    var sample = new StreamSample(seconds,count,bytes,writeMs,load,memory,skipped-missed,
                        pc,settings.Encoder,settings.BitrateKbps,settings.Fps,settings.GpuCapture);
                    trial?.Record(sample);
                    missed = skipped;
                    if (settings.ShowFps)
                        Stats?.Invoke(new HealthSample(sample,timing.CaptureMs,timing.EncoderMs,
                            live.Reading,Environment.TickCount64));
                    timing = default;
                }
                if (settings.AdaptiveRate)
                {
                    int change = rate.Next(settings.BitrateKbps,maxBitrate,(long)writeMs,(long)(seconds*1000));
                    if (change != settings.BitrateKbps) { next = change; break; }
                }
                blocked = bytes = totalPc = 0;
                count = timed = 0;
                started = now;
            }
        }
        catch (Exception ex) { if (running) WriteLog("Video stream ended: "+ex.Message); }
        finally { StopFfmpeg(ffmpeg); }
    }

    // ==================================================================
    // PutInt: writes a whole number into 4 bytes, "big endian"
    // (most important byte first). Java's readInt() expects this.
    // ==================================================================
    static void PutInt(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    // ==================================================================
    // ReadTouchLoop: listens for touch lines from the tablet.
    //   New format:    "T D 1 0.25 0.50"   (T, action, finger number, x, y)
    //   Old format:    "D 0.25 0.50"       (action, x, y: one finger only)
    //   action: D = finger down, M = finger moved, U = finger lifted
    //   x and y are fractions of the screen (0.0 = left/top, 1.0 = right/bottom)
    // ==================================================================
    void ReadTouchLoop(NetworkStream stream, LiveStream live)
    {
        TouchInjector injector = null;
        using var pen = new TouchInjector.Pen();
        DesktopAudio audio = null;
        bool penFallback = false;
        int calibrationFinger = -1;
        Point tap = default;
        bool pressed = false;
        int startX = 0, startY = 0;
        long began = 0;
        int mouseFinger = -1; // in mouse mode: which finger is acting as the mouse (-1 = none)

        try
        {
            // Start real touch input if the option is ticked
            if (!settings.DisplayOnly && settings.TouchScreenInput)
            {
                TouchInjector candidate = new TouchInjector();
                string message;
                if (candidate.Init(out message)) injector = candidate;
                WriteLog(message);
                if (injector == null) WriteLog("Falling back to mouse mode (one finger = mouse).");
            }
            else
            {
                WriteLog(settings.DisplayOnly ? "Display only. Input disabled." : "Mouse mode: one finger = left mouse button.");
            }

            StreamReader reader = new StreamReader(stream);
            int? pendingCount = null;
            while (true)
            {
                string line = TouchMessage.ReadLine(reader);
                if (line == null) return;
                // The optional count applies only to the immediately following CAP line.
                int? presented = pendingCount;
                pendingCount = null;
                if (line.StartsWith("SHOWN ",StringComparison.Ordinal))
                {
                    if (int.TryParse(line.AsSpan(6),out int count) && count is > 0 and <= 8192)
                        pendingCount = count;
                    continue;
                }
                if (line == "HELLO 1" && !live.Negotiated)
                {
                    // Only upgraded tablets understand control words between pictures.
                    byte[] ack = new byte[4];
                    PutInt(ack,0,-2);
                    lock (netWriteLock) stream.Write(ack,0,4);
                    live.Negotiated = true;
                    continue;
                }
                if (audio == null && AudioPacket.CanSend(settings.StreamAudio,live.Negotiated,line))
                {
                    live.AudioOffered = true;
                    audio = new DesktopAudio(stream,netWriteLock,settings,WriteLog);
                    continue;
                }
                if (line == "AUDIO FAILED")
                {
                    audio?.Dispose();
                    audio = null;
                    WriteLog("Tablet audio unavailable. Check the media output on Android and restart streaming.");
                    continue;
                }
                if (line.StartsWith("FRAME ",StringComparison.Ordinal) && int.TryParse(line.AsSpan(6),out int marker))
                {
                    live.Trial?.Acknowledge(marker);
                    continue;
                }
                if (line.StartsWith("CAP ",StringComparison.Ordinal))
                {
                    if (DecoderReport.Parse(line,out var report) && report.Width == live.Bounds.Width && report.Height == live.Bounds.Height)
                    {
                        report = report with { Presented = presented };
                        live.Trial?.Decoder(report);
                        if (settings.ShowFps) live.Reading = new TabletReading(report,Environment.TickCount64);
                        ReportDecoder?.Invoke(report);
                    }
                    else WriteLog("Unrecognized tablet capability report. Check PC and APK versions.");
                    continue;
                }
                if (settings.DisplayOnly || !running) continue;
                if (settings.KeyboardText && TabletKeyboard.TryCharacter(line, out char key))
                {
                    TabletKeyboard.Type(key);
                    continue;
                }
                TouchMessage message;
                if (!TouchMessage.TryParse(line, out message)) continue;
                char action = message.Action;
                int id = message.Id;
                float fx = message.X, fy = message.Y;

                // Convert the 0..1 fractions into real desktop pixels on OUR monitor.
                int px = monitorBounds.X + (int)Math.Round(fx * (monitorBounds.Width - 1), MidpointRounding.AwayFromZero);
                int py = monitorBounds.Y + (int)Math.Round(fy * (monitorBounds.Height - 1), MidpointRounding.AwayFromZero);

                var raw = live.RawTap;
                if (raw != null || calibrationFinger == id)
                {
                    if (action == 'D' && calibrationFinger == -1)
                    {
                        injector?.ReleaseAll();
                        if (pressed) mouse_event(MOUSEEVENTF_LEFTUP,0,0,0,UIntPtr.Zero);
                        pressed = false;
                        mouseFinger = -1;
                        calibrationFinger = id;
                        tap = new Point(px-monitorBounds.Left,py-monitorBounds.Top);
                    }
                    if (action == 'U' && calibrationFinger == id)
                    {
                        calibrationFinger = -1;
                        raw?.Invoke(tap);
                    }
                    continue;
                }
                var correction = live.Correction;
                px = Math.Clamp(px+correction.X,monitorBounds.Left,monitorBounds.Right-1);
                py = Math.Clamp(py+correction.Y,monitorBounds.Top,monitorBounds.Bottom-1);
                if (message.IsPen && settings.TouchScreenInput && !penFallback)
                {
                    if (pen.Send(action,px,py,message.Pressure)) continue;
                    penFallback = true;
                    WriteLog("Native pen unavailable. Using touchscreen input for the stylus.");
                }
                if (action == 'E') continue;
                if (action == 'H')
                {
                    if (mouseFinger == -1) SetCursorPos(px, py);
                    continue;
                }
                if (injector != null)
                {
                    if (!injector.Handle(action, id, px, py, message.Pressure))
                    {
                        WriteLog("Windows refused the touch input (error " + injector.LastError + "). Switching to mouse mode.");
                        injector.ReleaseAll();
                        injector = null;
                    }
                    else
                    {
                        continue; // handled as real touch
                    }
                }

                // ---- Mouse mode: only the first finger counts ----
                if (action == 'D' && mouseFinger == -1)
                {
                    mouseFinger = id;
                    began = Environment.TickCount64;
                    startX = px;
                    startY = py;
                    SetCursorPos(px, py);
                    pressed = !settings.LongPressRightClick;
                    if (pressed) mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                }
                else if (id == mouseFinger)
                {
                    if (!pressed && (Math.Abs(px-startX) > 8 || Math.Abs(py-startY) > 8))
                    {
                        SetCursorPos(startX,startY);
                        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                        pressed = true;
                    }
                    SetCursorPos(px, py);
                    if (action == 'U')
                    {
                        bool right = !pressed && Environment.TickCount64 - began >= 600;
                        if (!pressed) mouse_event(right ? 0x8u : MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                        mouse_event(right ? 0x10u : MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                        pressed = false;
                        mouseFinger = -1;
                    }
                }
            }
        }
        catch
        {
            // Connection closed. Nothing to do.
        }
        finally
        {
            // Never leave a finger or the mouse button stuck down
            if (injector != null) injector.ReleaseAll();
            if (pressed) mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            audio?.Dispose();
        }
    }
}
