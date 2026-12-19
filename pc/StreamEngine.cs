using System;
using System.Threading;

// A fresh session owns every connection, encoder and worker for one Start/Stop run.
// Late callbacks and cleanup from a stopped session cannot affect the next one.
sealed class StreamEngine
{
    readonly object lifecycle = new object();
    readonly Func<string, IStreamSession> createSession;
    volatile IStreamSession session;
    volatile AppSettings activeSettings;
    MonitorTarget activeScreen;
    volatile bool displayOff, suspended;
    long lastWake = long.MinValue;
    int restartPending;
    CancellationTokenSource recovery;
    readonly Func<AppSettings,MonitorTarget,CancellationToken,MonitorTarget?> resolveDisplay;
    string lastSerial;
    public event Action<string> Log;
    public event Action<string> Status;
    public event Action<HealthSample> Stats;

    public StreamEngine(Func<string, IStreamSession> createSession,
        Func<AppSettings,MonitorTarget,CancellationToken,MonitorTarget?> resolveDisplay = null)
    {
        this.createSession = createSession;
        this.resolveDisplay = resolveDisplay;
    }
    public IStreamSession CurrentSession => session;
    public string ActiveTablet => session?.DeviceSerial ?? activeSettings?.TabletSerial;
    public bool HasActiveRun => activeSettings != null;

    public bool Start(AppSettings settings, MonitorTarget screen)
    {
        lock (lifecycle)
        {
            if (HasActiveRun || ShutdownGuard.IsShuttingDown) return false;
            AppSettings snapshot = settings.Copy();
            Interlocked.Exchange(ref restartPending, 0);
            bool paused = suspended || (snapshot.PauseAtDisplayTimeout && displayOff);
            if (!paused && !StartSession(snapshot, screen)) return false;
            activeScreen = screen;
            activeSettings = snapshot;
            if (paused) ShowDisplayPaused();
            return true;
        }
    }
    // Record broadcasts immediately on the window thread. Windows can send both
    // automatic and interactive resume for one wake, in either display state.
    public bool ObserveSystemPower(int kind, long now)
    {
        if (kind == 4) // PBT_APMSUSPEND
        {
            suspended = true;
            lastWake = long.MinValue;
            Interlocked.Exchange(ref restartPending, 1);
            return true;
        }
        if (kind is not (6 or 7 or 18)) return false;
        // An automatic wake can be a background task. Only an interactive
        // wake or display-on notification should override a paused screen.
        bool on = kind != 18 && ObserveDisplayPower(false, now);
        bool fresh = suspended || lastWake == long.MinValue || now - lastWake > 10000;
        if (fresh)
        {
            lastWake = now;
            if (!suspended && HasActiveRun) Interlocked.Exchange(ref restartPending, 1);
        }
        suspended = false;
        return fresh || on;
    }

    public void Stop()
    {
        lock (lifecycle)
        {
            bool wasRunning = HasActiveRun;
            activeSettings = null;
            recovery?.Cancel();
            recovery = null;
            if (session != null) StopSession();
            else if (wasRunning) Status?.Invoke("Stopped");
        }
    }

    // Record updates on the window thread. Workers reconcile the latest state
    // once they acquire the lifecycle lock.
    public bool ObserveDisplayPower(bool isOff, long? now = null)
    {
        if (displayOff == isOff) return false;
        // Display-on can precede the resume broadcast even without a suspend
        // notification. A paused session will already get a fresh encoder.
        if (!isOff && session == null && activeSettings?.PauseAtDisplayTimeout == true)
            lastWake = now ?? Environment.TickCount64;
        displayOff = isOff;
        return true;
    }

    bool Paused => suspended || (displayOff && activeSettings?.PauseAtDisplayTimeout == true);

    public void ApplyDisplayPower()
    {
        AppSettings run;
        MonitorTarget previous;
        using var attempt = new CancellationTokenSource();
        lock (lifecycle)
        {
            if (!HasActiveRun || ShutdownGuard.IsShuttingDown) return;
            bool restart = Interlocked.Exchange(ref restartPending, 0) != 0;
            if (Paused || restart)
            {
                recovery?.Cancel();
                recovery = null;
                if (session != null)
                {
                    if (activeSettings.TabletSerial == "" && session.DeviceSerial is string serial)
                        activeSettings.TabletSerial = serial;
                    StopSession();
                }
                if (Paused) { ShowDisplayPaused(); return; }
            }
            if (session != null || recovery != null) return;
            recovery = attempt;
            run = activeSettings;
            previous = activeScreen;
            Status?.Invoke("Restoring display…");
        }

        // Never hold the lifecycle lock while Windows is rebuilding its desktop.
        // Stop, shutdown, and a second sleep can cancel this attempt.
        try
        {
            MonitorTarget? target = resolveDisplay == null ? previous : resolveDisplay(run, previous, attempt.Token);
            lock (lifecycle)
            {
                if (recovery != attempt || attempt.IsCancellationRequested || Paused ||
                    ShutdownGuard.IsShuttingDown || activeSettings != run) return;
                if (target == null)
                {
                    Log?.Invoke("Saved display did not return after wake. Check Windows display settings and press Refresh.");
                    return;
                }
                activeScreen = target.Value;
                StartSession(run, activeScreen);
            }
        }
        catch (OperationCanceledException) when (attempt.IsCancellationRequested) { }
        finally
        {
            lock (lifecycle)
            {
                if (recovery == attempt)
                {
                    recovery = null;
                    if (session == null && activeSettings == run && !Paused && !ShutdownGuard.IsShuttingDown)
                    {
                        activeSettings = null;
                        Status?.Invoke("Could not resume streaming. Press Start to retry.");
                    }
                }
            }
        }
    }

    void ShowDisplayPaused()
    {
        Stats?.Invoke(null);
        Status?.Invoke("Paused while the Windows display is off");
    }

    bool StartSession(AppSettings settings, MonitorTarget screen)
    {
        IStreamSession next = createSession(null);
        next.Log += message => { if (ReferenceEquals(session, next)) Log?.Invoke(message); };
        next.Status += message => { if (ReferenceEquals(session, next)) Status?.Invoke(message); };
        next.Stats += message => { if (ReferenceEquals(session, next)) Stats?.Invoke(message); };
        session = next;
        bool started = false;
        try
        {
            started = next.Start(settings, screen);
            return started;
        }
        finally
        {
            if (!started)
            {
                try { next.Stop(); }
                finally { session = null; }
            }
        }
    }

    void StopSession()
    {
        IStreamSession old = session;
        lastSerial = old.DeviceSerial;
        try { old.Stop(); }
        finally { session = null; }
    }

    public void SayGoodbye() { session?.SayGoodbye(); }
    public void PrepareForShutdown()
    {
        ShutdownGuard.BeginShutdown();
        (session ?? createSession(null)).PrepareForShutdown();
    }
    public void DisplayChanged() { session?.DisplayChanged(); }

    IStreamSession ManualSession()
    {
        IStreamSession manual = createSession(session?.DeviceSerial ?? lastSerial);
        manual.Log += message => Log?.Invoke(message);
        return manual;
    }
    public void OpenTabletApp() { if (!ShutdownGuard.IsShuttingDown) ManualSession().OpenTabletApp(); }
    public void CloseTabletApp() { if (!ShutdownGuard.IsShuttingDown) ManualSession().CloseTabletApp(); }
    public void CheckSetup(AppSettings settings, bool monitorAvailable)
    {
        SetupDiagnostics.Run(settings, monitorAvailable, message => Log?.Invoke(message));
    }
}
