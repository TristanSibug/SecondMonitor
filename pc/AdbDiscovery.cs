using System;
using System.Text.RegularExpressions;
using System.Threading;

// Route every ADB operation through the same local server. Only device enumeration
// is safe to retry. Never restart a shared server or replay install/input commands.
sealed class AdbDiscovery
{
    public const int TimeoutMs = 12000;
    const int AlternatePort = 15037;
    const int ProbeIntervalMs = 5000;
    readonly SemaphoreSlim scans = new(1, 1);
    readonly Func<string,int,CancellationToken,CommandResult> execute;
    readonly bool allowFallback;
    readonly Func<long> clock;
    long nextProbe;
    volatile bool alternate;
    public string ServerNotice => alternate ? $"Using the alternate ADB server on port {AlternatePort}." : "";

    public static readonly AdbDiscovery Shared = new(
        (args, timeout, token) => CommandRunner.Run(ToolFinder.Find("adb"), args, timeout, token),
        !Configured("ADB_SERVER_SOCKET") && !Configured("ANDROID_ADB_SERVER_PORT") && !Configured("ANDROID_ADB_SERVER_ADDRESS"));

    static bool Configured(string variable) => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable));

    internal AdbDiscovery(Func<string,int,CancellationToken,CommandResult> execute, bool allowFallback, Func<long> clock = null)
    {
        this.clock = clock ?? (() => Environment.TickCount64);
        this.execute = execute;
        this.allowFallback = allowFallback;
    }

    static string Args(string arguments, bool useAlternate) =>
        useAlternate ? $"-P {AlternatePort} {arguments}" : arguments;

    static bool ServerFailure(CommandResult result)
    {
        if (!result.Started || result.Success || result.Cancelled) return false;
        bool Has(string text) => result.Output.Contains(text, StringComparison.OrdinalIgnoreCase);
        return result.TimedOut || Has("failed to check server version") || Has("protocol fault") ||
            Has("cannot connect to daemon") || Has("failed to start daemon") || Has("cannot bind");
    }

    // A daemon can answer normally but see no tablet. Another server can own
    // the USB transport after resume. Never use a different serial as a match.
    static bool HasTablet(CommandResult list, string preferred)
    {
        var devices = TabletInfo.DeviceModels(list.Output);
        return string.IsNullOrEmpty(preferred) ? devices.Count > 0 : devices.ContainsKey(preferred);
    }

    public CommandResult Run(string arguments, CancellationToken token, int timeout = 3000, string preferred = "")
    {
        if (arguments is not ("devices" or "devices -l")) return execute(Args(arguments, alternate), timeout, token);
        // The dashboard, startup worker and setup check can overlap at sign-in.
        // Let one scan start the server before another tries to launch a daemon.
        try { scans.Wait(token); }
        catch (OperationCanceledException) { return new CommandResult { Cancelled = true }; }
        try
        {
            bool Cancelled() => token.IsCancellationRequested || ShutdownGuard.IsShuttingDown;
            CommandResult Scan(bool useAlternate, int limit) => execute(Args(arguments, useAlternate), limit, token);
            var result = Scan(alternate, TimeoutMs);
            if (!allowFallback || Cancelled() || result.Cancelled) return result;

            bool failure = ServerFailure(result);
            if (!failure)
            {
                // Only probe back from our fallback port. A healthy default
                // server with no cable must never start a competing daemon.
                if (!alternate || !result.Success || clock() < nextProbe || HasTablet(result, preferred))
                    return result;
                // In automatic mode keep the visible tablet's authorization
                // prompt instead of silently choosing a different device.
                if (string.IsNullOrEmpty(preferred) &&
                    Regex.IsMatch(result.Output, @"(?m)^\S+[ \t]+(?:offline|unauthorized)\b")) return result;
                nextProbe = clock() + ProbeIntervalMs;
            }

            // ADB starts its daemon on demand. A port conflict can reset the version
            // handshake even with a working SDK. Probe the other port before switching.
            var retry = Scan(!alternate, failure ? TimeoutMs : 2000);
            if (retry.Cancelled || Cancelled()) return new CommandResult { Cancelled = true };
            if (retry.Success && retry.Output.Contains("List of devices attached") &&
                (failure || HasTablet(retry, preferred)))
            {
                alternate = !alternate;
                nextProbe = 0;
                return retry;
            }
            if (!failure) return result;
            result.Output += "\nAlternate ADB check: " + Failure(retry);
            return result;
        }
        finally { scans.Release(); }
    }

    public static string Status(CommandResult result) =>
        !result.Started ? "ADB could not start • run Check setup" :
        result.TimedOut ? "ADB timed out • retrying" :
        ServerFailure(result) ? "ADB server failed • retrying" :
        $"ADB failed (exit {result.ExitCode}) • retrying";

    public static string Failure(CommandResult result)
    {
        string advice = !result.Started ? "ADB could not start. Install or repair Android SDK Platform-Tools." :
            result.TimedOut ? "ADB timed out waiting for the server." :
            ServerFailure(result) ? "ADB server handshake failed. Check the Activity log." :
            result.Success ? "Unexpected response to adb devices." : $"ADB failed with exit code {result.ExitCode}.";
        string detail = result.Output.Trim();
        return detail == "" ? advice : advice + " " + detail;
    }
}
