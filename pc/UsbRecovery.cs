using System;

// Retry a failed tunnel/app launch even if adb keeps reporting the same device.
sealed class UsbRecovery
{
    string serial;
    long nextAttempt;
    int failures;
    public bool ShouldAttempt(string device, bool connected, long nowMs)
    {
        if (device != serial)
        {
            serial = device; nextAttempt = 0; failures = 0;
        }
        return device != null && !connected && nowMs >= nextAttempt;
    }
    public void AttemptFinished(bool success, long nowMs)
    {
        failures = success ? 0 : Math.Min(failures + 1, 5);
        nextAttempt = nowMs + (success ? 10000 : Math.Min(30000, 3000 << (failures - 1)));
    }
}

// Windows can broadcast several device changes for one cable. Coalesce them,
// then retry briefly while the ADB driver and authorization dialog settle.
sealed class UsbDiscovery
{
    readonly System.Threading.AutoResetEvent changed = new(false);
    public System.Threading.WaitHandle Changed => changed;
    long burstUntil;
    int generation;
    public int Generation => System.Threading.Volatile.Read(ref generation);

    public void Wake(long now)
    {
        System.Threading.Interlocked.Exchange(ref burstUntil, now+4500);
        System.Threading.Interlocked.Increment(ref generation);
        changed.Set();
    }

    public int Delay(long now, bool connected, bool authorizing)
    {
        if (now < System.Threading.Interlocked.Read(ref burstUntil)) return 450;
        if (authorizing) return 1000;
        return connected ? 5000 : 2000;
    }

    // Only the streaming worker queries ADB during a run. The header reads
    // the same snapshot, including unauthorized/offline device states.
    public volatile CommandResult Latest;
}
