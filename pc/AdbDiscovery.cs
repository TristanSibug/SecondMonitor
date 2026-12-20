using System;
using System.Threading;

// Route every ADB operation through the same local server. Only device enumeration
// is safe to retry. Never restart a shared server or replay install/input commands.
sealed class AdbDiscovery
{
    public const int TimeoutMs = 12000;
    const int AlternatePort = 15037;
    readonly SemaphoreSlim scans = new(1, 1);
    readonly Func<string,int,CancellationToken,CommandResult> execute;
    readonly bool allowFallback;
    volatile bool alternate;
    public string ServerNotice => alternate ? $"ADB recovered on local port {AlternatePort}." : "";

    public static readonly AdbDiscovery Shared = new(
        (args, timeout, token) => CommandRunner.Run(ToolFinder.Find("adb"), args, timeout, token),
        !Configured("ADB_SERVER_SOCKET") && !Configured("ANDROID_ADB_SERVER_PORT") && !Configured("ANDROID_ADB_SERVER_ADDRESS"));

    static bool Configured(string variable) => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable));

    internal AdbDiscovery(Func<string,int,CancellationToken,CommandResult> execute, bool allowFallback)
    {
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

    public CommandResult Run(string arguments, CancellationToken token, int timeout = 3000)
    {
        if (arguments is not ("devices" or "devices -l")) return execute(Args(arguments, alternate), timeout, token);
        // The dashboard, startup worker and setup check can overlap at sign-in.
        // Let one scan start the server before another tries to launch a daemon.
        try { scans.Wait(token); }
        catch (OperationCanceledException) { return new CommandResult { Cancelled = true }; }
        try
        {
            CommandResult Scan(bool useAlternate) => execute(Args(arguments, useAlternate), TimeoutMs, token);
            var result = Scan(alternate);
            if (!allowFallback || !ServerFailure(result) || token.IsCancellationRequested || ShutdownGuard.IsShuttingDown)
                return result;

            // ADB starts its daemon on demand. A port conflict can reset the version
            // handshake even with a working SDK. Probe the other port before switching.
            var retry = Scan(!alternate);
            if (retry.Success && retry.Output.Contains("List of devices attached") &&
                !token.IsCancellationRequested && !ShutdownGuard.IsShuttingDown)
            {
                alternate = !alternate;
                return retry;
            }
            if (retry.Cancelled || token.IsCancellationRequested || ShutdownGuard.IsShuttingDown)
                return new CommandResult { Cancelled = true };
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
