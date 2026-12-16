using System;

// A fresh session owns every connection, encoder and worker for one Start/Stop run.
// Late callbacks and cleanup from a stopped session cannot affect the next one.
sealed class StreamEngine
{
    readonly object lifecycle = new object();
    readonly Func<string, IStreamSession> createSession;
    volatile IStreamSession session;
    volatile AppSettings activeSettings;
    MonitorTarget activeScreen;
    volatile bool displayOff;
    string lastSerial;
    public event Action<string> Log;
    public event Action<string> Status;
    public event Action<HealthSample> Stats;

    public StreamEngine(Func<string, IStreamSession> createSession) { this.createSession = createSession; }
    public IStreamSession CurrentSession => session;
    public string ActiveTablet => session?.DeviceSerial ?? activeSettings?.TabletSerial;
    public bool HasActiveRun => activeSettings != null;

    public bool Start(AppSettings settings, MonitorTarget screen)
    {
        lock (lifecycle)
        {
            if (HasActiveRun || ShutdownGuard.IsShuttingDown) return false;
            AppSettings snapshot = settings.Copy();
            bool paused = snapshot.PauseAtDisplayTimeout && displayOff;
            if (!paused && !StartSession(snapshot, screen)) return false;
            activeScreen = screen;
            activeSettings = snapshot;
            if (paused) ShowDisplayPaused();
            return true;
        }
    }
    public void ResumeAfterSleep()
    {
        lock (lifecycle)
        {
            if (activeSettings == null || ShutdownGuard.IsShuttingDown ||
                (displayOff && activeSettings.PauseAtDisplayTimeout)) return;
            if (session != null) StopSession();
            if (!StartSession(activeSettings, activeScreen))
            {
                activeSettings = null;
                Status?.Invoke("Resume failed. Press Start to retry.");
            }
        }
    }

    public void Stop()
    {
        lock (lifecycle)
        {
            bool wasRunning = HasActiveRun;
            activeSettings = null;
            if (session != null) StopSession();
            else if (wasRunning) Status?.Invoke("Stopped");
        }
    }

    // Record updates on the window thread. Workers reconcile the latest state
    // once they acquire the lifecycle lock.
    public bool ObserveDisplayPower(bool isOff)
    {
        if (displayOff == isOff) return false;
        displayOff = isOff;
        return true;
    }

    public void ApplyDisplayPower()
    {
        lock (lifecycle)
        {
            if (activeSettings?.PauseAtDisplayTimeout != true || ShutdownGuard.IsShuttingDown) return;
            if (displayOff)
            {
                if (session == null) return;
                StopSession();
                ShowDisplayPaused();
            }
            else if (session == null)
            {
                bool resumed = false;
                try { resumed = StartSession(activeSettings, activeScreen); }
                finally
                {
                    if (!resumed)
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
