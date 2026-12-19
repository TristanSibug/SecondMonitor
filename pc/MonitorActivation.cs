using System;
using System.Threading;
using System.Threading.Tasks;

static class MonitorActivation
{
    public static DesktopMonitor StartupTarget(DesktopMonitor[] monitors, string identity, string name)
    {
        if (!string.IsNullOrEmpty(identity))
            return Array.Find(monitors, m => string.Equals(m.Identity, identity, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(name)) return Array.Find(monitors, m => m.DeviceName == name);
        return Array.Find(monitors, m => !m.Primary);
    }

    // Runs on the power worker. Wait for a stable mode instead of passing
    // pre-sleep GDI names and coordinates to the encoder and touch injector.
    public static MonitorTarget? RestoreAfterWake(IMonitorConfiguration displays, AppSettings run,
        MonitorTarget previous, CancellationToken token, Action<string> log, int intervalMs = 500, int attempts = 60)
    {
        string identity = run.MonitorIdentity;
        string name = previous.DeviceName;
        if (string.IsNullOrEmpty(identity) && string.IsNullOrEmpty(name)) return null;
        MonitorTarget? candidate = null;
        string lastError = "";
        bool reconnected = false;
        for (int i = 0; i < attempts && !ShutdownGuard.IsShuttingDown; i++)
        {
            if (token.WaitHandle.WaitOne(intervalMs) || ShutdownGuard.IsShuttingDown) return null;
            try
            {
                var display = StartupTarget(displays.List(), identity, name);
                if (display != null && display.Attached && display.Bounds.Width > 0 && display.Bounds.Height > 0)
                {
                    if (candidate is MonitorTarget ready && ready.DeviceName == display.DeviceName && ready.Bounds == display.Bounds)
                        return ready;
                    candidate = new MonitorTarget(display.DeviceName, display.Bounds);
                    continue;
                }
                candidate = null;
                // Give Windows time to restore the topology itself. Only extend
                // a detached, identified display that this run was already using.
                if (i < 3 || reconnected || !run.ReconnectMonitor || string.IsNullOrEmpty(identity) ||
                    display == null || display.Primary || display.Attached || i % 4 != 3) continue;
                reconnected = new MonitorConnection(displays).Toggle(display.DeviceName, () => { },
                    out string message, token, display);
                if (reconnected || message != lastError) log(message);
                lastError = message;
            }
            catch (InvalidOperationException ex)
            {
                candidate = null;
                if (lastError != ex.Message) log("Waiting for Windows displays: " + ex.Message);
                lastError = ex.Message;
            }
        }
        return null;
    }

    // Windows can announce a topology change before WinForms sees the new screen.
    // Poll readiness without blocking the UI; cancellation/timeout never starts a stream.
    public static async Task<bool> StartWhenReadyAsync(Func<bool> ready, Action start,
        CancellationToken cancellation, int timeoutMs = 3000, int intervalMs = 50)
    {
        if (!await WaitUntilReadyAsync(ready, cancellation, timeoutMs, intervalMs) ||
            cancellation.IsCancellationRequested || ShutdownGuard.IsShuttingDown) return false;
        start();
        return true;
    }

    public static async Task<bool> WaitUntilReadyAsync(Func<bool> ready, CancellationToken cancellation,
        int timeoutMs, int intervalMs, Func<bool> keepWaiting = null)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!cancellation.IsCancellationRequested && !ShutdownGuard.IsShuttingDown)
        {
            if (keepWaiting != null && !keepWaiting()) return false;
            if (ready()) return true;
            if (timer.ElapsedMilliseconds >= timeoutMs) return false;
            await Task.Delay(intervalMs, cancellation);
        }
        return false;
    }
}
