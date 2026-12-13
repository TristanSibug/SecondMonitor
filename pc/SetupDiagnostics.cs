using System;
using System.Text.RegularExpressions;

static class SetupDiagnostics
{
    public static string Recommend(System.Threading.CancellationToken token)
    {
        foreach (string encoder in new[] { "h264_nvenc", "h264_qsv", "h264_amf", "libx264" })
        {
            if (token.IsCancellationRequested || ShutdownGuard.IsShuttingDown) return null;
            var result = CommandRunner.Run(ToolFinder.Find("ffmpeg"),
                "-hide_banner -loglevel error -f lavfi -i color=size=1280x720:rate=30 -frames:v 1 -an -c:v " +
                encoder + " -bf 0 -pix_fmt " + (encoder == "h264_amf" ? "nv12" : "yuv420p") + " -f null -", 8000,token);
            if (result.Success) return encoder;
        }
        return null;
    }

    public static void Run(AppSettings settings, bool monitorAvailable, Action<string> log,
        Func<string, string, int, CommandResult> execute = null)
    {
        if (ShutdownGuard.IsShuttingDown) return;
        execute ??= (file, arguments, timeout) => CommandRunner.Run(ToolFinder.Find(file), arguments, timeout);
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
        CommandResult devices = execute("adb", "devices", 8000);
        if (devices.Cancelled || ShutdownGuard.IsShuttingDown) return;
        if (!devices.Success)
        {
            log("[setup] Cannot query adb devices" + (devices.TimedOut ? " (timed out)" : "") + ". Install Android platform-tools and check USB. " + devices.Output.Trim());
        }
        else
        {
            Match ready = Regex.Match(devices.Output, @"(?m)^([^\s]+)\s+device\s*$");
            if (ready.Success)
            {
                string serial = ready.Groups[1].Value;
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
                    if (version.Success && Version.TryParse(version.Groups[1].Value, out var installed))
                        log(installed < new Version(1,1)
                            ? "[setup] Check  Update the tablet app to 1.1 using Tablet and tools."
                            : "[setup] OK  Tablet app " + installed + " supports this stream.");
                }
            }
            else if (Regex.IsMatch(devices.Output, @"\sunauthorized\b")) log("[setup] Check  Tablet connected: unlock it and tap Allow for USB debugging.");
            else if (Regex.IsMatch(devices.Output, @"\soffline\b")) log("[setup] Check  Tablet is offline. Unlock it and reconnect the USB cable.");
            else log("[setup] Check  No authorized tablet found. Connect a data-capable USB cable and enable USB debugging.");
        }
        log("[setup] Check complete. Driver operation, streaming and touch still require a connected tablet.");
    }
}
