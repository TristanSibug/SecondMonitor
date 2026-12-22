using System;
using System.Collections.Generic;
using System.Linq;

sealed class ActivityLog
{
    const int Limit = 30000;
    readonly Queue<(string text,bool technical)> entries = new();
    int length;
    public bool SuggestCpu { get; private set; }
    public void DismissCpu() => SuggestCpu = false;
    public void Clear()
    {
        entries.Clear();
        length = 0;
        SuggestCpu = false;
    }

    public string Render(bool details) => string.Concat(entries.Where(e => details || !e.technical).Select(e=>e.text));

    // Return the new line for incremental display, or null to refresh after trimming.
    public string Add(string message,bool details)
    {
        bool Has(string text) => message.Contains(text,StringComparison.OrdinalIgnoreCase);
        bool ffmpeg = message.StartsWith("[ffmpeg]");
        bool error = Has("failed") || Has("could not") || Has("error ") || Has("refused") ||
            Has("invalid ") || Has("no frames") || Has("cannot ") || Has("unable to");
        bool warning = Has("[setup] Check ") || Has("unavailable") || Has("offline") ||
            Has("lost") || Has("retrying") || Has("falling back") || Has("tap Allow") || Has("timed out");
        bool technical = !error && !warning && (ffmpeg || message.StartsWith("Starting: ffmpeg") ||
            message.StartsWith("[timing]") || message.StartsWith("adb reverse OK"));
        string hint = message switch {
            _ when Has("set up USB tunnel") => "Unlock the tablet, reconnect the USB cable and allow debugging.",
            _ when Has("could not open tablet app") => "Check the APK installation in Tablet and tools.",
            _ when Has("monitor is unavailable") => "Reconnect the monitor in Windows display settings.",
            _ when Has("could not run adb") => "Run Check setup to locate Android platform-tools.",
            _ when Has("could not start ffmpeg") => "Run Check setup to verify the FFmpeg installation.",
            _ => ""
        };
        if ((error && (Has("encoder") || Has("nvenc") || Has("amf") || Has("qsv") || Has("ddagrab"))) ||
            Has("GPU capture: could not") || Has("GPU capture filter is unavailable"))
        {
            SuggestCpu = true;
            hint = StreamRecovery.LostDesktop(message)
                ? "Windows ended this GPU capture session. If it keeps happening, try Use CPU."
                : "Stop streaming and select Use CPU to try Standard capture with libx264.";
        }
        string level = error ? "Error" : warning ? "Warning" : "Info";
        if (message.Length > 8000) message = message[..8000]+"…";
        string line = $"{DateTime.Now:HH:mm:ss}  [{level}]  {message}"+(hint == "" ? "" : "  "+hint)+Environment.NewLine;
        entries.Enqueue((line,technical));
        length += line.Length;
        if (length <= Limit) return technical && !details ? "" : line;
        while (length > Limit*3/4) length -= entries.Dequeue().text.Length;
        return null;
    }
}
