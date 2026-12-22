using System;
using System.Text.RegularExpressions;

static class SetupDiagnostics
{
    public static void Run(AppSettings settings, bool monitorAvailable, Action<string> log,
        Func<string, string, int, CommandResult> execute = null)
    {
        if (ShutdownGuard.IsShuttingDown) return;
        execute ??= (file, arguments, timeout) => file == "adb"
            ? AdbDiscovery.Shared.Run(arguments, default, timeout, settings.TabletSerial)
            : CommandRunner.Run(ToolFinder.Find(file), arguments, timeout);
        log("[setup] Checking prerequisites...");
        log(monitorAvailable ? "[setup] OK  Selected monitor is available." : "[setup] Check  Select an available monitor; press Refresh if needed.");
        CommandResult encoders = execute("ffmpeg", "-hide_banner -encoders", 8000);
        if (encoders.Cancelled || ShutdownGuard.IsShuttingDown) return;
        if (!encoders.Success) log("[setup] Check  FFmpeg is unavailable. Repair or install it.");
        if (!encoders.Success) log("[setup] Cannot run ffmpeg. Install it or put ffmpeg.exe beside SecondMonitor.exe. " + encoders.Output.Trim());
        else
        {
            foreach (string encoder in new[] { "libx264", "h264_amf", "h264_qsv", "h264_nvenc" })
            {
                bool available = Regex.IsMatch(encoders.Output, @"(?m)^\s*V\S*\s+" + Regex.Escape(encoder) + @"\s");
                log("[setup] " + encoder + ": " + (available ? "included in ffmpeg (hardware support still required)." : "not included in this ffmpeg build."));
            }
            CommandResult sample = execute("ffmpeg",
                "-hide_banner -loglevel error -f lavfi -i color=size=128x96:rate=30 -frames:v 1 -an -c:v "
                + settings.Encoder + " -bf 0 -pix_fmt " + (settings.Encoder == "h264_amf" ? "nv12" : "yuv420p") + " -f null -", 8000);
            if (sample.Cancelled || ShutdownGuard.IsShuttingDown) return;
            if (!sample.Success) log("[setup] Check  Encoder failed. Test the CPU encoder.");
            log(sample.Success ? "[setup] OK  Selected encoder successfully encoded a sample frame."
                : "[setup] Selected encoder sample failed" + (sample.TimedOut ? " (timed out)" : "") + ": " + sample.Output.Trim() + " Try CPU/libx264.");
            if (settings.GpuCapture)
            {
                CommandResult filters = execute("ffmpeg", "-hide_banner -filters", 8000);
                if (filters.Cancelled || ShutdownGuard.IsShuttingDown) return;
                log(filters.Success && Regex.IsMatch(filters.Output, @"\bddagrab\b")
                    ? "[setup] OK  GPU capture filter is included; the selected display must also support it."
                    : "[setup] Check  GPU capture filter is unavailable. Use Standard capture or update ffmpeg.");
            }
        }
        log("[setup] ADB location: " + ToolFinder.Find("adb"));
        CommandResult devices = execute("adb", "devices", AdbDiscovery.TimeoutMs);
        if (devices.Cancelled || ShutdownGuard.IsShuttingDown) return;
        if (!devices.Success)
        {
            log("[setup] Check  " + AdbDiscovery.Failure(devices));
        }
        else
        {
            string server = AdbDiscovery.Shared.ServerNotice;
            if (server.Length > 0) log("[setup] OK  " + server);
            string serial = TabletInfo.Select(TabletInfo.Devices(devices.Output),settings.TabletSerial);
            if (serial != null)
            {
                log("[setup] OK  Tablet authorized.");
                CommandResult app = execute("adb", "-s \"" + serial.Replace("\"", "") + "\" shell pm path com.example.secondmonitor", 8000);
                if (app.Cancelled || ShutdownGuard.IsShuttingDown) return;
                log(app.Success && app.Output.Contains("package:")
                    ? "[setup] OK  Tablet app is installed."
                    : "[setup] Could not verify the tablet app. Install SecondMonitor.apk on the tablet. " + app.Output.Trim());
                if (app.Success && app.Output.Contains("package:") && !ShutdownGuard.IsShuttingDown)
                {
                    var info = execute("adb", "-s \"" + serial.Replace("\"", "") + "\" shell dumpsys package com.example.secondmonitor", 8000);
                    var version = Regex.Match(info.Output, @"versionName=(\d+\.\d+)");
                    string warning = TabletInfo.Warning(version.Groups[1].Value);
                    log(warning == "" ? "[setup] OK  Tablet app " + version.Groups[1].Value + " supports this stream."
                        : "[setup] Check  " + warning);
                }
            }
            else if (TabletInfo.Devices(devices.Output).Length > 0) log("[setup] Check  Choose an authorized tablet in Tablet and tools.");
            else if (Regex.IsMatch(devices.Output, @"\sunauthorized\b")) log("[setup] Check  Tablet connected: unlock it and tap Allow for USB debugging.");
            else if (Regex.IsMatch(devices.Output, @"\soffline\b")) log("[setup] Check  Tablet is offline. Unlock it and reconnect the USB cable.");
            else log("[setup] Check  No authorized tablet found. Connect a data-capable USB cable and enable USB debugging.");
        }
        log("[setup] Check complete. Driver operation, streaming and touch still require a connected tablet.");
    }
}
