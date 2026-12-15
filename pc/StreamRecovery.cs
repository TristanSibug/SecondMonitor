using System;

// State is local to one Start operation. Fallback never changes saved choices.
sealed class StreamRecovery
{
    int failures;
    public int Delay(bool started)
    {
        if (started) { failures = 0; return 0; }
        failures = Math.Min(5, failures + 1);
        return Math.Min(8000, 500 << (failures - 1));
    }

    public string Fallback(AppSettings run)
    {
        if (!run.AutoFallback || failures < 2) return null;
        if (run.GpuCapture) { run.GpuCapture = false; failures = 0; return "Standard capture"; }
        if (run.Encoder != "libx264") { run.Encoder = "libx264"; failures = 0; return "CPU encoding"; }
        return null;
    }
}

sealed class RateControl
{
    int slow, fast;
    long cooldown;
    public void EncoderRestarted()
    {
        fast = slow = 0;
        cooldown = 12000;
    }

    public int Next(int current, int maximum, long blockedMs, long elapsedMs)
    {
        // Carry hysteresis across encoder restarts. A new connection must settle
        // before another reduction, and recovery needs a full stable minute.
        cooldown = Math.Max(0,cooldown-elapsedMs);
        slow = blockedMs * 3 > elapsedMs ? slow + 1 : 0;
        fast = blockedMs * 20 < elapsedMs ? fast + 1 : 0;
        if (cooldown > 0) return current;
        if (slow >= 3 && current > 1000)
        {
            cooldown = 12000;
            slow = 0;
            return Math.Max(1000, current * 3 / 4);
        }
        if (fast >= 60 && current < maximum)
        {
            return Math.Min(maximum, current + Math.Max(500, maximum / 10));
        }
        return current;
    }
}
