// ============================================================================
// MainForm  --  the settings window
//
// What it does, in plain English:
//   - Shows drop-down lists and tick boxes for every option.
//   - Fills them with the options you used last time (from settings.txt).
//   - Can change the virtual monitor's resolution (the drop-down lists only
//     the modes your virtual display driver offers).
//   - When you press Start, it reads your choices, saves them, and tells the
//     StreamEngine to start.
//   - Automation: it can start with Windows, start streaming by itself, hide
//     in the system tray, and open the app on the tablet by itself.
//   - It shows the engine's messages (status, FPS, log) in the window.
//
// There is no "designer" file: every control is created here in code, so you
// can read exactly what is on the window.
// ============================================================================

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32; // Registry (used for "Run when Windows starts")

partial class MainForm : Form
{
    // ------------------------------------------------------------------
    // The engine that does the real work, and the options being used
    // ------------------------------------------------------------------
    readonly StreamEngine engine;
    AppSettings settings;

    // ------------------------------------------------------------------
    // The controls on the window
    // ------------------------------------------------------------------
    ComboBox monitorBox;          // drop-down: which monitor
    ComboBox resolutionBox;       // drop-down: which resolution to set on that monitor
    ComboBox encoderBox;          // drop-down: CPU / AMD / Intel / NVIDIA
    ComboBox captureBox;          // drop-down: standard or GPU capture
    NumericUpDown fpsBox;         // number box: frames per second
    NumericUpDown bitrateBox;     // number box: video quality budget
    NumericUpDown threadsBox;     // number box: CPU threads for libx264
    NumericUpDown gpuOutputBox;   // number box: GPU capture screen number
    CheckBox priorityCheck;       // tick box: lower priority
    CheckBox showFpsCheck;        // tick box: show FPS
    CheckBox autoOpenCheck;       // tick box: open the tablet app automatically
    CheckBox touchCheck;          // tick box: real touchscreen input (swipe to scroll)
    CheckBox closeTabletCheck;    // tick box: close the tablet app when streaming stops
    CheckBox pauseAtDisplayTimeoutCheck;
    readonly ToolTip optionHelp = new ToolTip();
    CheckBox runWithWindowsCheck; // tick box: run when Windows starts
    CheckBox autoStartCheck;      // tick box: start streaming when the program opens
    CheckBox startInTrayCheck;    // tick box: start hidden in the tray
    CheckBox closeToTrayCheck;    // tick box: closing the window keeps it running in the tray
    Button refreshButton;         // button: refresh the monitor list
    Button applyResButton;        // button: apply the chosen resolution now
    Button checkSetupButton;
    Button startButton;
    Button stopButton;
    Button monitorToggleButton;
    readonly IMonitorConfiguration monitorConfiguration;
    readonly CancellationTokenSource appClosing = new CancellationTokenSource();
    bool changingMonitor;
    bool stopping;
    Label statusLabel;
    readonly PerformancePanel performance = new();
    bool revealPerformance;
    CheckBox sendAudio, matchResolution;
    NumericUpDown audioVolume, audioDelay;
    TextBox logBox;               // the big text area at the bottom

    // The little icon near the clock (system tray)
    NotifyIcon trayIcon;
    ToolStripMenuItem updateMenuItem;
    Uri availableUpdate;
    bool checkingForUpdate;
    long nextUpdateCheck;

    // The monitors Windows knows about (filled by FillMonitorList)
    DesktopMonitor[] screens;

    // true while the engine is streaming (the option controls are locked then)
    bool isRunningNow = false;
    bool checkingSetup = false;

    // true while we are refilling the lists ourselves, so the "selection changed"
    // handlers do not react to our own changes
    bool loading = false;

    // false = the window must stay hidden (used for "start hidden in the tray")
    bool allowVisible = true;

    // true when the program is really being closed (Exit in the tray menu)
    bool exitRequested = false;
    volatile bool showRequested = false;   // set when a second copy of the program asks us to show the window
    System.Windows.Forms.Timer showTimer;  // checks that flag a few times a second
    EventHandler displayChangedHandler;
    Microsoft.Win32.SessionSwitchEventHandler sessionSwitchHandler;
    Microsoft.Win32.SessionEndingEventHandler sessionEndingHandler; // told when Windows shuts down / logs off
    IntPtr displayPowerRegistration;

    // The encoder choices. Both lists are in the SAME order:
    // item 0 of the names goes with item 0 of the codes, and so on.
    static readonly string[] EncoderNames = new string[]
    {
        "CPU - libx264 (works on every PC)",
        "AMD graphics - h264_amf",
        "Intel graphics - h264_qsv",
        "NVIDIA graphics - h264_nvenc"
    };
    static readonly string[] EncoderCodes = new string[]
    {
        "libx264",
        "h264_amf",
        "h264_qsv",
        "h264_nvenc"
    };

    // The first item of the resolution drop-down
    const string LeaveAsIs = "Leave as is";

    // Where Windows keeps the list of programs that start with Windows (for the current user)
    const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValueName = "SecondMonitor";

    // ==================================================================
    // Constructor: runs once when the window is created
    // ==================================================================
    public MainForm()
    {
        settings = AppSettings.Load();
        monitorConfiguration = new WindowsMonitorConfiguration(settings.MonitorName);
        engine = new StreamEngine(serial => {
            var session = new StreamSession(serial, usb);
            session.ReportDecoder += report => {
                string device = session.DeviceSerial;
                RunOnUi(() => DecoderUpdate(device,report));
            };
            return session;
        }, (run, previous, token) => MonitorActivation.RestoreAfterWake(monitorConfiguration,
            run, previous, token, message => RunOnUi(() => AppendLog(message))));

        // If "start hidden in the tray" is ticked, the window must not appear when the program opens
        allowVisible = !settings.StartInTray;

        // Window basics
        Text = "Second Monitor v" + AppUpdates.VersionLabel;
#if LOCAL_BUILD
        Text += " — Local build " + Program.BuildId[..8];
#endif
        StartPosition = FormStartPosition.CenterScreen;

        BuildDashboard();
        BuildTrayIcon();
        FillMonitorList();
        LoadControlsFromSettings();
        SetRunning(false);
        ApplyTheme();

        // From now on, react when you change these
        resolutionBox.SelectedIndexChanged += (_,_) => UpdateResolutionControls();
        WireQualityEvents();
        monitorBox.SelectedIndexChanged += OnMonitorChanged;
        runWithWindowsCheck.CheckedChanged += OnRunWithWindowsChanged;

        // Listen to the engine's messages. The engine runs on other threads,
        // and only the window's own thread may touch controls, so every message
        // goes through RunOnUi() first.
        engine.Log += delegate (string message) { RunOnUi(delegate { AppendLog(message); }); };
        engine.Status += message => RunOnUi(() =>
        {
            bool streaming = message == "Tablet connected - streaming";
            statusLabel.Text = streaming ? LiveStatus : message;
            trayIcon.Text = "Second Monitor • " + message;
            if (!streaming) performance.Reset();
        });
        engine.Stats += sample => RunOnUi(() => {
            if (sample == null) { performance.Reset(); return; }
            if (!isRunningNow || Live?.Playing != true) return;
            bool reveal = revealPerformance && Visible && WindowState != FormWindowState.Minimized;
            revealPerformance = false;
            performance.UpdateSample(sample);
            if (reveal) Reveal(performance);
        });

        FormClosing += OnFormClosing;
        displayChangedHandler = delegate { RunOnUi(delegate { engine.DisplayChanged(); RefreshMonitors(); }); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += displayChangedHandler;
        // Some drivers omit the display-on broadcast when unlocking after sleep.
        sessionSwitchHandler = (_, args) => {
            if (args.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
                RunOnUi(() => {
                    if (!appClosing.IsCancellationRequested && engine.ObserveDisplayPower(false))
                        ApplyDisplayPowerAsync();
                });
        };
        Microsoft.Win32.SystemEvents.SessionSwitch += sessionSwitchHandler;

        // Windows tells us BEFORE it shuts down or logs off. React at once: stop using adb
        // (Windows cannot start programs any more) and tell the tablet app to close itself.
        sessionEndingHandler = delegate (object sender, Microsoft.Win32.SessionEndingEventArgs args)
        {
            engine.PrepareForShutdown();
        };
        Microsoft.Win32.SystemEvents.SessionEnding += sessionEndingHandler;

        // If someone opens SecondMonitor.exe a second time, that copy closes itself and asks THIS
        // copy to show its window instead. This timer notices the request.
        showTimer = new System.Windows.Forms.Timer();
        showTimer.Interval = 300;
        showTimer.Tick += delegate
        {
            if (showRequested)
            {
                showRequested = false;
                ShowFromTray();
            }
        };
        showTimer.Tick += PollKnownTablet;
        showTimer.Tick += (_,_) => performance.CheckFreshness(Environment.TickCount64);
        showTimer.Start();

        // Make sure the window's handle exists even if the window stays hidden,
        // otherwise the messages above could not reach the log.
        IntPtr handle = Handle;

        // Queue after handle creation so display changes and readiness polling
        // run on the UI context, including when starting hidden in the tray.
        BeginInvoke(new Action(async () => await InitializeMonitorAsync()));
        BeginInvoke(new Action(() => _ = RefreshUpdateAsync()));
    }

    // ==================================================================
    // SetVisibleCore: Windows Forms calls this when the window is about to be shown.
    // We use it to keep the window hidden at startup (tray mode).
    // ==================================================================
    protected override void SetVisibleCore(bool value)
    {
        base.SetVisibleCore(allowVisible && value);
    }

    // ==================================================================
    // BuildControls: creates every control and puts it on the window
    // ==================================================================
    void BuildControls(Panel basic, Panel actionsRow)
    {
        monitorBox = AddList(basic, "Display", 0, 260);
        monitorBox.DropDownWidth = LogicalToDeviceUnits(360);
        refreshButton = new DashboardButton { Text = "Refresh" };
        refreshButton.SetBounds(456, 0, 88, 34);
        refreshButton.Click += delegate { RefreshMonitors(); };
        basic.Controls.Add(refreshButton);

        resolutionBox = AddList(basic, "Resolution", 1, 260);
        applyResButton = new DashboardButton { Text = "Apply" };
        applyResButton.SetBounds(456, 44, 88, 34);
        applyResButton.Click += async (_,_) => await ApplySelectedResolution();
        basic.Controls.Add(applyResButton);
        fpsBox = AddNumber(basic, "Frames per second", 2, 10, 120, 5);

        encoderBox = AddList(advanced, "Video encoder", 0);
        encoderBox.Items.AddRange(EncoderNames);
        captureBox = AddList(advanced, "Capture method", 1);
        captureBox.Items.Add("Standard (CPU capture, most compatible)");
        captureBox.Items.Add("GPU capture (experimental, lightest)");
        bitrateBox = AddNumber(advanced, "Video bitrate (kbit/s)", 2, 1000, 50000, 1000);
        threadsBox = AddNumber(advanced, "CPU threads (0 = auto)", 3, 0, 16, 1);
        gpuOutputBox = AddNumber(advanced, "GPU display (−1 = auto)", 4, -1, 15, 1);

        // Group by purpose, keeping the same order whatever the saved preferences.
        int nextGroupTop = 228;
        Panel Options(string title)
        {
            var group = new DashboardPanel {
                AccessibleName = title, AccessibleRole = AccessibleRole.Grouping,
                Size = new Size(544, 84), Top = nextGroupTop
            };
            var heading = new Label { Text = title, Font = new Font("Segoe UI Semibold", 10), AutoSize = true };
            group.Controls.Add(heading);
            group.Paint += (_, e) => {
                using var pen = new Pen(style.Line);
                int y = heading.Height / 2;
                e.Graphics.DrawLine(pen, heading.Right + group.LogicalToDeviceUnits(10), y, group.Width, y);
            };
            nextGroupTop = group.Bottom + 18;
            advanced.Controls.Add(group);
            return group;
        }

        var streaming = Options("Streaming");
        priorityCheck = AddCheck(streaming, "Lower priority (game gets CPU first)", 0, 26);
        showFpsCheck = AddCheck(streaming, "Live performance dashboard", 278, 26);
        fallback = AddCheck(streaming, "Allow automatic fallback", 0, 56);
        adaptive = AddCheck(streaming, "Adaptive bitrate (brief pause)", 278, 56);

        var input = Options("Tablet input");
        displayOnly = AddCheck(input, "Display only (disable input)", 0, 26);
        touchCheck = AddCheck(input, "Use Windows touch gestures", 278, 26);
        keyboard = AddCheck(input, "Forward tablet keyboard to PC", 0, 56);
        rightClick = AddCheck(input, "Long press for right click", 278, 56);

        var startup = Options("Startup and tray");
        runWithWindowsCheck = AddCheck(startup, "Run when Windows starts", 0, 26);
        autoStartCheck = AddCheck(startup, "Stream on launch", 278, 26);
        startInTrayCheck = AddCheck(startup, "Start hidden in the tray", 0, 56);
        closeToTrayCheck = AddCheck(startup, "Keep running in tray when closed", 278, 56);

        var tablet = Options("Tablet app and power");
        autoOpenCheck = AddCheck(tablet, "Open tablet app automatically", 0, 26);
        closeTabletCheck = AddCheck(tablet, "Close tablet app when stopped", 278, 26);
        knownTablet = AddCheck(tablet, "Start when saved tablet connects", 0, 56);
        pauseAtDisplayTimeoutCheck = AddCheck(tablet, "Pause at Windows display timeout", 278, 56);
        var connection = Options("Display connection");
        reconnect = AddCheck(connection, "Reconnect saved monitor on launch", 0, 26);
        matchResolution = AddCheck(connection, "Match resolution on connect", 278, 26);
        matchResolution.CheckedChanged += (_,_) => matchedSerial = null;
        connection.Height = 56;
        var audio = Options("Tablet audio");
        audio.Top = connection.Bottom+18;
        sendAudio = AddCheck(audio,"Play PC audio on tablet",0,26);
        var levels = new DashboardPanel { Top=audio.Top+58, Size=new Size(544,88) };
        advanced.Controls.Add(levels);
        audio.Height = 56;
        audioVolume = AddNumber(levels,"Tablet volume (%)",0,0,100,5);
        audioDelay = AddNumber(levels,"Audio delay (ms)",1,0,500,10);
        autoStartCheck.CheckedChanged += (_,_) => {
            if (!loading && !autoStartCheck.Checked) ClearLegacyStartup();
        };
        reconnect.CheckedChanged += (_,_) => {
            if (!loading && !reconnect.Checked && settings.StreamOnlyAfterReconnect)
            {
                ClearLegacyStartup();
                autoStartCheck.Checked = false;
            }
        };
        advanced.Size = new Size(544,levels.Bottom);

        startButton = new DashboardButton(ButtonKind.Start) { Text = "Start streaming" };
        startButton.Font = new Font("Segoe UI Semibold", 10);
        startButton.SetBounds(0, 0, 168, 40);
        startButton.Click += OnStartClicked;
        actionsRow.Controls.Add(startButton);

        stopButton = new DashboardButton(ButtonKind.Stop) { Text = "Stop streaming" };
        stopButton.Font = startButton.Font;
        stopButton.SetBounds(0, 0, 168, 40);
        stopButton.Click += OnStopClicked;
        actionsRow.Controls.Add(stopButton);

        monitorToggleButton = new DashboardButton { Text = "Connect monitor" };
        monitorToggleButton.SetBounds(178, 0, 200, 40);
        monitorToggleButton.Click += OnMonitorToggleClicked;
        actionsRow.Controls.Add(monitorToggleButton);

        checkSetupButton = new DashboardButton { Text = "Check setup" };
        checkSetupButton.SetBounds(388, 0, 156, 40);
        checkSetupButton.Click += OnCheckSetupClicked;
        actionsRow.Controls.Add(checkSetupButton);

        statusLabel = new Label { Text = "Stopped", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };

        logBox = new TextBox();
        logBox.Multiline = true;
        logBox.Size = new Size(544,130);
        logBox.BorderStyle = BorderStyle.None;
        logBox.ReadOnly = true;
        logBox.ScrollBars = ScrollBars.Vertical;
    }

    void AddLabel(Control parent, string text, int row)
    {
        var label = new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft };
        label.SetBounds(0, row * 44, 184, 34);
        parent.Controls.Add(label);
    }

    ComboBox AddList(Control parent, string text, int row, int width = 356)
    {
        AddLabel(parent, text, row);
        var list = new DashboardCombo { AccessibleName = text };
        list.SetBounds(188, row * 44, width, 34);
        parent.Controls.Add(list);
        return list;
    }

    NumericUpDown AddNumber(Control parent, string text, int row, int min, int max, int step)
    {
        AddLabel(parent, text, row);
        var field = new DashboardPanel();
        field.SetBounds(188, row * 44, 120, 34);
        var box = new NumericUpDown {
            AccessibleName = text, Minimum = min, Maximum = max, Increment = step, BorderStyle = BorderStyle.None
        };
        box.SetBounds(12, 8, 98, 20);
        // Retain the native spin buttons' repeat and keyboard behavior.
        foreach (Control child in box.Controls)
        {
            if (child is TextBoxBase) continue;
            child.Paint += (_, e) => {
                var g = e.Graphics;
                g.Clear(style.Surface);
                if (!box.Enabled) return;
                int x = child.Width/2, y = child.Height/4, r = child.LogicalToDeviceUnits(3);
                g.TranslateTransform(x,y);
                g.RotateTransform(180);
                DashboardStyle.Chevron(g, style.Muted, 0,0,r);
                g.ResetTransform();
                DashboardStyle.Chevron(g, style.Muted, x, child.Height-y, r);
            };
        }
        // Windows overrides disabled edit text with system gray, even on dark surfaces.
        field.Paint += (_, e) => {
            DashboardStyle.Round(e.Graphics, Rectangle.Inflate(field.ClientRectangle,-1,-1),
                field.LogicalToDeviceUnits(7), style.Surface, box.ContainsFocus ? style.Accent : null);
            if (!box.Enabled)
                TextRenderer.DrawText(e.Graphics, box.Value.ToString(), box.Font,
                    Rectangle.Inflate(field.ClientRectangle, -field.LogicalToDeviceUnits(10), 0),
                    style.Muted, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        };
        box.EnabledChanged += (_,_) => { box.Visible = box.Enabled; field.Invalidate(); };
        box.ValueChanged += (_,_) => { if (!box.Enabled) field.Invalidate(); };
        box.Enter += (_, _) => field.Invalidate();
        box.Leave += (_, _) => field.Invalidate();
        field.Controls.Add(box);
        parent.Controls.Add(field);
        return box;
    }

    // Small helper: adds a tick box
    CheckBox AddCheck(Control parent, string text, int x, int y)
    {
        CheckBox box = new DashboardCheck { Cursor = Cursors.Hand };
        box.Text = text;
        box.SetBounds(x, y, 266, 26);
        parent.Controls.Add(box);
        return box;
    }

    // ==================================================================
    // BuildTrayIcon: the little icon near the clock. Double-click to open the
    // window; right-click for a menu.
    // ==================================================================
    void BuildTrayIcon()
    {
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Open window", null, delegate { ShowFromTray(); });
        var start = menu.Items.Add("Start streaming", null, delegate { TryStart(true); });
        var end = menu.Items.Add("Stop streaming", null, delegate { OnStopClicked(null,EventArgs.Empty); });
        var restart = menu.Items.Add("Restart streaming", null, async delegate {
            await StopAsync(false);
            if (!IsDisposed && !engine.HasActiveRun) TryStart(false);
        });
        menu.Opening += delegate {
            start.Enabled = startButton.Enabled;
            end.Enabled = restart.Enabled = stopButton.Enabled;
        };
        updateMenuItem = new ToolStripMenuItem("Update • release notes and downloads", null, OpenUpdate)
        {
            Available = false,
            ToolTipText = "Open the Windows release on GitHub"
        };
        menu.Items.Add(updateMenuItem);
        menu.Items.Add("Exit", null, delegate { exitRequested = true; Close(); });
        menu.Opening += delegate { _ = RefreshUpdateAsync(); };

        trayIcon = new NotifyIcon();
        trayIcon.Icon = LoadAppIcon(SystemInformation.SmallIconSize); // your icon.ico (or a plain icon if there is none)
        Icon = LoadAppIcon(SystemInformation.SmallIconSize);        // the same icon in the window's title bar
        trayIcon.Text = "Second Monitor";
        trayIcon.ContextMenuStrip = menu;
        trayIcon.DoubleClick += delegate { ShowFromTray(); };
        trayIcon.Visible = true;
    }

    async Task RefreshUpdateAsync()
    {
        if (checkingForUpdate || appClosing.IsCancellationRequested || Environment.TickCount64 < nextUpdateCheck)
            return;
        checkingForUpdate = true;
        try
        {
            Uri update = await AppUpdates.CheckAsync(appClosing.Token);
            if (appClosing.IsCancellationRequested) return;
            availableUpdate = update;
            updateMenuItem.Available = update != null;
            if (update != null)
                updateMenuItem.Text = "Update " + update.Segments[^1] + " • release notes and downloads";
            nextUpdateCheck = Environment.TickCount64 + 30 * 60 * 1000;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            // Keep the menu usable offline and avoid retrying on every right-click.
            nextUpdateCheck = Environment.TickCount64 + 5 * 60 * 1000;
        }
        finally { checkingForUpdate = false; }
    }

    void OpenUpdate(object sender, EventArgs e)
    {
        if (availableUpdate == null || ShutdownGuard.IsShuttingDown) return;
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(availableUpdate.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            MessageBox.Show("Could not open your browser. Visit " + availableUpdate.AbsoluteUri,
                "Second Monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // ==================================================================
    // LoadAppIcon: loads "icon.ico" (it is put inside the program when you build it).
    // If there is no icon.ico, a plain built-in icon is used instead.
    // 'size' picks the best-fitting picture inside the .ico file, so the icon stays sharp.
    // ==================================================================
    static Icon LoadAppIcon(Size size)
    {
        try
        {
            using (System.IO.Stream stream =
                typeof(MainForm).Assembly.GetManifestResourceStream("icon.ico"))
            {
                if (stream != null) return new Icon(stream, size);
            }
        }
        catch
        {
            // Broken icon file: fall through to the plain icon.
        }
        return SystemIcons.Application;
    }

    // Called (from another thread) when a second copy of the program was started.
    // It only sets a flag; the timer above then shows the window on the window's own thread.
    public void RequestShow()
    {
        showRequested = true;
    }

    // Brings the window back from the tray
    void ShowFromTray()
    {
        allowVisible = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    // ==================================================================
    // "Run when Windows starts": adds/removes this program in Windows' startup list.
    // ==================================================================
    static string StartupExe => Environment.ProcessPath ?? Application.ExecutablePath;

    static bool MatchesStartupExe(string command, string path) =>
        command.Trim().Trim('"').Equals(path, StringComparison.OrdinalIgnoreCase);

    // Explorer remembers disabled startup apps separately from their Run entries.
    // Report the setting, but only Windows should change the user's approval.
    static bool DisabledByWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            return key?.GetValue(RunValueName) is byte[] { Length: >= 4 } state &&
                BitConverter.ToUInt32(state, 0) is 3 or 7;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException)
        {
            return false;
        }
    }

    const string DisabledStartupHint = "Windows startup is disabled. Enable Second Monitor in Task Manager > Startup apps.";

    bool IsRunWithWindows()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (key?.GetValue(RunValueName) is not string command) return false;
                if (MatchesStartupExe(command, StartupExe)) return true;
                AppendLog("Windows startup points to another EXE. Enable Run when Windows starts to use this copy.");
                return false;
            }
        }
        catch
        {
            return false;
        }
    }

    void SetRunWithWindows(bool enable)
    {
        try
        {
            using (RegistryKey key = enable ? Registry.CurrentUser.CreateSubKey(RunKeyPath) :
                Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;

                if (enable)
                {
                    key.SetValue(RunValueName, "\"" + StartupExe + "\"");
                    AppendLog("Registered this copy to start with Windows.");
                }
                else
                {
                    key.DeleteValue(RunValueName, false);
                    AppendLog("Will no longer start with Windows.");
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog("Could not change the Windows startup setting: " + ex.Message);
        }
    }

    void OnRunWithWindowsChanged(object sender, EventArgs e)
    {
        if (loading) return;
        SetRunWithWindows(runWithWindowsCheck.Checked);
        bool actual = IsRunWithWindows();
        if (actual && runWithWindowsCheck.Checked && DisabledByWindows())
        {
            AppendLog(DisabledStartupHint);
            MessageBox.Show(this, DisabledStartupHint, "Windows startup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        if (actual != runWithWindowsCheck.Checked)
        {
            loading = true;
            runWithWindowsCheck.Checked = actual;
            loading = false;
            MessageBox.Show(this,"Windows could not change the startup registration. Check your account permissions.");
        }
    }

    // ==================================================================
    // FillMonitorList: lists every monitor Windows knows about
    // ==================================================================
    void FillMonitorList()
    {
        try { screens = monitorConfiguration.List(); }
        catch (InvalidOperationException ex)
        {
            // Windows can deny topology queries in remote sessions or during a display change.
            // Keep the dashboard available without substituting another capture target.
            screens = Array.Empty<DesktopMonitor>();
            statusLabel.Text = "Displays unavailable. Press Refresh to retry.";
            AppendLog(ex.Message);
        }
        monitorBox.Items.Clear();
        UpdateMap();

        for (int i = 0; i < screens.Length; i++)
        {
            DesktopMonitor s = screens[i];
            string name = "[" + i + "] " + s.DeviceName.Replace("\\\\.\\", "")
                + "  " + s.Bounds.Width + " × " + s.Bounds.Height;
            if (!s.Attached) name += "  (disconnected)";
            if (s.Primary) name += "  (main screen)";
            monitorBox.Items.Add(name);
        }

        if (monitorBox.Items.Count > 0 && monitorBox.SelectedIndex < 0)
        {
            monitorBox.SelectedIndex = 0;
        }
    }

    // Picks the monitor you used last time. We look for it by its Windows name first
    // (the list numbers can change between restarts), then by list number. If neither
    // fits, pick the first monitor that is not the main screen.
    void LoadMonitorSelection()
    {
        if (settings.MonitorIdentity.Length > 0)
        {
            monitorBox.SelectedIndex = Array.FindIndex(screens, m => string.Equals(m.Identity, settings.MonitorIdentity, StringComparison.OrdinalIgnoreCase));
            return; // Never substitute another monitor for an unavailable saved target.
        }
        if (settings.MonitorName.Length > 0)
        {
            for (int i = 0; i < screens.Length; i++)
            {
                if (screens[i].DeviceName == settings.MonitorName)
                {
                    monitorBox.SelectedIndex = i;
                    return;
                }
            }
        }

        int wanted = settings.MonitorIndex;
        if (wanted >= 0 && wanted < screens.Length)
        {
            monitorBox.SelectedIndex = wanted;
            return;
        }

        for (int i = 0; i < screens.Length; i++)
        {
            if (!screens[i].Primary)
            {
                monitorBox.SelectedIndex = i;
                return;
            }
        }

        if (monitorBox.Items.Count > 0) monitorBox.SelectedIndex = 0;
    }

    // ==================================================================
    // RefreshMonitors: re-reads the monitor list (and the resolution list),
    // keeping the monitor and resolution you had picked if they still exist.
    // ==================================================================
    void RefreshMonitors()
    {
        // Remember what is chosen now
        string keepName = null;
        string keepIdentity = null;
        if (screens != null && monitorBox.SelectedIndex >= 0 && monitorBox.SelectedIndex < screens.Length)
        {
            keepName = screens[monitorBox.SelectedIndex].DeviceName;
            keepIdentity = screens[monitorBox.SelectedIndex].Identity;
        }
        ModeInfo keepMode = resolutionBox.SelectedItem as ModeInfo;
        string keepKey = keepMode != null ? keepMode.Key : "";

        loading = true;
        FillMonitorList();

        // Find the same monitor again by its Windows name
        if (keepName == null)
        {
            // At sign-in the saved display can appear after the primary display.
            LoadMonitorSelection();
            keepKey = settings.Resolution;
        }
        else
        {
            monitorBox.SelectedIndex = -1;
            for (int i = 0; i < screens.Length; i++)
            {
                if (!string.IsNullOrEmpty(keepIdentity) ? string.Equals(screens[i].Identity, keepIdentity, StringComparison.OrdinalIgnoreCase) : screens[i].DeviceName == keepName)
                {
                    monitorBox.SelectedIndex = i;
                    break;
                }
            }
        }

        FillResolutionList();
        SelectResolutionByKey(keepKey);
        loading = false;
        UpdateMonitorControls();
    }

    // ==================================================================
    // FillResolutionList: fills the resolution drop-down with the modes
    // the selected monitor offers.
    // ==================================================================
    void FillResolutionList()
    {
        resolutionBox.Items.Clear();
        resolutionBox.Items.Add(LeaveAsIs);

        if (screens != null && monitorBox.SelectedIndex >= 0 && monitorBox.SelectedIndex < screens.Length)
        {
            DesktopMonitor s = screens[monitorBox.SelectedIndex];
            foreach (ModeInfo mode in DisplayModes.List(s.DeviceName))
            {
                resolutionBox.Items.Add(mode);
            }
        }

        resolutionBox.SelectedIndex = 0; // "Leave as is"
        UpdateResolutionControls();
    }

    // Selects the item whose key matches (like "1280x800@60"). Does nothing if there is none.
    void SelectResolutionByKey(string key)
    {
        if (key == null || key.Length == 0) return;

        for (int i = 0; i < resolutionBox.Items.Count; i++)
        {
            ModeInfo mode = resolutionBox.Items[i] as ModeInfo;
            if (mode != null && mode.Key == key)
            {
                resolutionBox.SelectedIndex = i;
                return;
            }
        }
    }

    // The resolution controls are only usable when we are NOT streaming and the
    // selected monitor is NOT your main screen (we never change your main screen).
    void UpdateResolutionControls()
    {
        bool canChange = !checkingSetup && !working && !isRunningNow && !changingMonitor && !stopping && monitorBox.SelectedIndex >= 0;

        if (screens != null && monitorBox.SelectedIndex >= 0 && monitorBox.SelectedIndex < screens.Length
            && (screens[monitorBox.SelectedIndex].Primary || !screens[monitorBox.SelectedIndex].Attached))
        {
            canChange = false;
        }

        resolutionBox.Enabled = canChange;
        applyResButton.Enabled = canChange && resolutionBox.SelectedItem is ModeInfo;
        if (applyResButton.Enabled) applyResButton.AccessibleDescription = "";
        else if (canChange) applyResButton.AccessibleDescription = "Choose a resolution instead of Leave as is.";
    }

    // Runs when you pick a different monitor in the list
    void OnMonitorChanged(object sender, EventArgs e)
    {
        if (loading) return;
        startupPending = false;
        FillResolutionList();
        UpdateMonitorControls();
    }

    // ==================================================================
    // ApplySelectedResolution: changes the selected monitor to the chosen
    // resolution. Returns true if that worked (or if there was nothing to do).
    // ==================================================================
    async Task<bool> ApplySelectedResolution(string automaticSerial = null)
    {
        ModeInfo mode = resolutionBox.SelectedItem as ModeInfo;
        if (mode == null)
        {
            AppendLog("Resolution: leaving the monitor as it is.");
            return true;
        }

        if (screens == null || monitorBox.SelectedIndex < 0 || monitorBox.SelectedIndex >= screens.Length)
        {
            AppendLog("Pick a monitor first.");
            return false;
        }

        DesktopMonitor s = screens[monitorBox.SelectedIndex];
        if (s.Primary || !s.Attached)
        {
            AppendLog("Select a connected secondary monitor. The primary display is protected.");
            return false;
        }

        if (working || changingMonitor || (isRunningNow && automaticSerial == null) || stopping || checkingSetup) return false;
        int generation = usb.Generation;
        string preferred = engine.ActiveTablet ?? settings.TabletSerial;
        working = true;
        SetAdvancedEnabled(false);
        fpsBox.Enabled = false;
        UpdateMonitorControls();
        try
        {
            var token = appClosing.Token;
            var result = await Task.Run(() => {
                if (automaticSerial != null)
                {
                    var list = AdbDiscovery.Shared.Run("devices", token, preferred: preferred);
                    if (!list.Success || TabletInfo.Select(TabletInfo.Devices(list.Output),preferred) != automaticSerial ||
                        generation != usb.Generation)
                        return (applied:false,detail:"Tablet changed. Skipped automatic resolution change.");
                }
                if (token.IsCancellationRequested || !Array.Exists(monitorConfiguration.List(), d =>
                    d.Attached && !d.Primary && d.DeviceName == s.DeviceName &&
                    d.Identity == s.Identity && d.TargetKey == s.TargetKey))
                    return (applied:false,detail:"Display changed. Refresh before retrying.");
                bool applied = DisplayModes.Apply(s.DeviceName,mode,out string detail);
                return (applied,detail);
            }, token);
            if (token.IsCancellationRequested) return false;
            AppendLog(result.detail);
            if (!result.applied) { ShowLog(true); return false; }
            bool ready = await MonitorActivation.StartWhenReadyAsync(() =>
                DisplayModes.GetCurrent(s.DeviceName)?.Key == mode.Key &&
                Array.Exists(Screen.AllScreens, x => x.DeviceName == s.DeviceName &&
                    x.Bounds.Size == new Size(mode.Width,mode.Height)), () => {}, token, 5000);
            if (token.IsCancellationRequested) return false;
            RefreshMonitors();
            var target = monitorBox.SelectedIndex < 0 ? null : screens[monitorBox.SelectedIndex];
            if (ready && target != null && target.Attached && !target.Primary &&
                target.DeviceName == s.DeviceName && target.Identity == s.Identity) return true;
            AppendLog("Display changed or did not become ready. Refresh before retrying.");
            ShowLog(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed) AppendLog(ex.Message); }
        finally
        {
            working = false;
            if (!IsDisposed && !appClosing.IsCancellationRequested) SetRunning(engine.HasActiveRun);
        }
        return false;
    }

    // ==================================================================
    // LoadControlsFromSettings: shows the saved options in the controls
    // ==================================================================
    void LoadControlsFromSettings()
    {
        LoadMonitorSelection();
        FillResolutionList();
        SelectResolutionByKey(settings.Resolution);

        int encoderIndex = Array.IndexOf(EncoderCodes, settings.Encoder);
        encoderBox.SelectedIndex = encoderIndex >= 0 ? encoderIndex : 0;

        captureBox.SelectedIndex = settings.GpuCapture ? 1 : 0;

        fpsBox.Value = Clamp(settings.Fps, fpsBox);
        bitrateBox.Value = Clamp(settings.BitrateKbps, bitrateBox);
        threadsBox.Value = Clamp(settings.EncoderThreads, threadsBox);
        gpuOutputBox.Value = Clamp(settings.GpuOutputIndex, gpuOutputBox);
        priorityCheck.Checked = settings.LowerPriority;
        showFpsCheck.Checked = settings.ShowFps;
        autoOpenCheck.Checked = settings.AutoOpenTabletApp;
        touchCheck.Checked = settings.TouchScreenInput;
        displayOnly.Checked = settings.DisplayOnly;
        fallback.Checked = settings.AutoFallback;
        adaptive.Checked = settings.AdaptiveRate;
        sendAudio.Checked = settings.StreamAudio;
        audioVolume.Value = settings.AudioVolume;
        audioDelay.Value = settings.AudioDelay;
        matchResolution.Checked = settings.MatchOnConnect;
        reconnect.Checked = settings.ReconnectMonitor;
        knownTablet.Checked = settings.StartOnKnownTablet;
        keyboard.Checked = settings.KeyboardText;
        rightClick.Checked = settings.LongPressRightClick;
        dark.Checked = settings.DarkTheme;
        closeTabletCheck.Checked = settings.CloseTabletOnStop;
        pauseAtDisplayTimeoutCheck.Checked = settings.PauseAtDisplayTimeout;
        autoStartCheck.Checked = settings.StartAfterReconnect;
        UpdateStartupCaption();
        startInTrayCheck.Checked = settings.StartInTray;
        closeToTrayCheck.Checked = settings.CloseToTray;

        // This one is not in settings.txt: Windows itself remembers it
        quality.SelectedIndex = settings.Resolution == "" || resolutionBox.SelectedIndex > 0 ? (int)settings.Preset : 0;
        runWithWindowsCheck.Checked = IsRunWithWindows();
        if (runWithWindowsCheck.Checked && DisabledByWindows()) AppendLog(DisabledStartupHint);
    }

    // Keeps a number inside what the number box allows (so a bad saved value cannot crash us)
    static decimal Clamp(int value, NumericUpDown box)
    {
        if (value < box.Minimum) return box.Minimum;
        if (value > box.Maximum) return box.Maximum;
        return value;
    }

    // ==================================================================
    // Retain the legacy launch policy until the user changes a startup control.
    // ==================================================================
    void ClearLegacyStartup()
    {
        settings.StreamOnlyAfterReconnect = false;
        UpdateStartupCaption();
    }

    void UpdateStartupCaption()
    {
        bool legacy = settings.StreamOnlyAfterReconnect;
        autoStartCheck.Text = legacy ? "Stream only after reconnect" : "Stream on launch";
        string hint = legacy
            ? "Your previous setup starts video only when restoring a disconnected monitor. Uncheck to disable, then check again to stream on every launch."
            : "Start streaming on launch when the selected display is ready.";
        autoStartCheck.AccessibleDescription = hint;
        optionHelp.SetToolTip(autoStartCheck,hint);
    }

    void ReadControlsIntoSettings()
    {
        settings.Preset = (VideoPreset)quality.SelectedIndex;
        if (screens != null && monitorBox.SelectedIndex >= 0 && monitorBox.SelectedIndex < screens.Length)
        {
            settings.MonitorIndex = monitorBox.SelectedIndex;
            settings.MonitorName = screens[monitorBox.SelectedIndex].DeviceName;
            settings.MonitorIdentity = screens[monitorBox.SelectedIndex].Identity ?? "";
        }

        ModeInfo mode = resolutionBox.SelectedItem as ModeInfo;
        if (monitorBox.SelectedIndex >= 0 && screens[monitorBox.SelectedIndex].Attached)
            settings.Resolution = mode != null ? mode.Key : "";

        settings.Encoder = EncoderCodes[encoderBox.SelectedIndex];
        settings.GpuCapture = captureBox.SelectedIndex == 1;
        settings.Fps = (int)fpsBox.Value;
        settings.BitrateKbps = (int)bitrateBox.Value;
        settings.EncoderThreads = (int)threadsBox.Value;
        settings.GpuOutputIndex = (int)gpuOutputBox.Value;
        settings.LowerPriority = priorityCheck.Checked;
        settings.ShowFps = showFpsCheck.Checked;
        settings.AutoOpenTabletApp = autoOpenCheck.Checked;
        settings.TouchScreenInput = touchCheck.Checked;
        settings.DisplayOnly = displayOnly.Checked;
        settings.AutoFallback = fallback.Checked;
        settings.AdaptiveRate = adaptive.Checked;
        settings.StreamAudio = sendAudio.Checked;
        settings.AudioVolume = (int)audioVolume.Value;
        settings.AudioDelay = (int)audioDelay.Value;
        settings.MatchOnConnect = matchResolution.Checked;
        settings.ReconnectMonitor = reconnect.Checked;
        settings.StartOnKnownTablet = knownTablet.Checked;
        settings.KeyboardText = keyboard.Checked;
        settings.LongPressRightClick = rightClick.Checked;
        settings.DarkTheme = dark.Checked;
        settings.CloseTabletOnStop = closeTabletCheck.Checked;
        settings.PauseAtDisplayTimeout = pauseAtDisplayTimeoutCheck.Checked;
        settings.AutoStartStreaming = autoStartCheck.Checked && !settings.StreamOnlyAfterReconnect;
        settings.StartInTray = startInTrayCheck.Checked;
        settings.CloseToTray = closeToTrayCheck.Checked;
    }

    // ==================================================================
    // SetRunning: while streaming, the option controls are locked
    // (change them by pressing Stop first)
    // ==================================================================
    void SetRunning(bool isRunning)
    {
        // Reveal once per Start, never drag the page back after a cable reconnect.
        if (!isRunningNow && isRunning) revealPerformance = showFpsCheck.Checked;
        isRunningNow = isRunning;
        startButton.Visible = !isRunning;
        stopButton.Visible = isRunning;
        checkSetupButton.Enabled = !isRunning && !checkingSetup;

        monitorBox.Enabled = !isRunning;
        refreshButton.Enabled = !isRunning;
        fpsBox.Enabled = !isRunning;
        SetAdvancedEnabled(!isRunning);
        startButton.Enabled = !isRunning;
        stopButton.Enabled = isRunning;
        UpdateMonitorControls();

        if (!isRunning) { performance.Reset(); nextPoll = 0; }
    }

    // Disabling the whole panel makes Windows paint even the headings and
    // field labels in its disabled color, which can be black on a dark canvas.
    void SetAdvancedEnabled(bool enabled)
    {
        void SetInputs(Control container)
        {
            foreach (Control child in container.Controls)
            {
                if (child is ComboBox or NumericUpDown or CheckBox)
                    child.Enabled = enabled && (child != touchCheck || !displayOnly.Checked);
                else if (child is Panel)
                    SetInputs(child);
            }
        }
        SetInputs(advanced);
    }

    void UpdateMonitorControls()
    {
        DesktopMonitor selected = screens != null && monitorBox.SelectedIndex >= 0 && monitorBox.SelectedIndex < screens.Length
            ? screens[monitorBox.SelectedIndex] : null;
        bool busy = working || changingMonitor || stopping;
        useCpu.Enabled = !busy && !checkingSetup && !isRunningNow;
        bool ambiguous = settings?.TabletSerial == "" && devices.Length > 1;
        string unavailable = ambiguous ? "Choose a tablet in Tablet and tools." :
            busy || checkingSetup ? "Wait for the current operation to finish." : "Connect a display first.";
        monitorToggleButton.Text = selected != null && selected.Attached ? "Disconnect monitor" : "Connect monitor";
        monitorToggleButton.Enabled = !busy && !checkingSetup && selected != null && !selected.Primary && !ShutdownGuard.IsShuttingDown;
        startButton.Enabled = !ambiguous && !busy && !checkingSetup && !isRunningNow && selected != null && selected.Attached;
        quality.Enabled = startButton.Enabled;
        stopButton.Enabled = !busy && isRunningNow;
        monitorBox.Enabled = !busy && !isRunningNow;
        refreshButton.Enabled = !busy && !isRunningNow;
        checkSetupButton.Enabled = !busy && !checkingSetup && !isRunningNow;
        UpdateResolutionControls();
        ExplainDisabled(stopButton,stopping ? "Stopping the stream…" : "Wait for the current operation to finish.");
        ExplainDisabled(refreshButton,isRunningNow ? "Stop streaming to refresh the monitor list." : "Wait for the current operation to finish.");
        ExplainDisabled(startButton,unavailable);
        ExplainDisabled(monitorToggleButton,selected?.Primary == true ? "Windows protects the main screen." :
            "Select a secondary monitor and wait for any pending operation.");
        ExplainDisabled(applyResButton,isRunningNow ? "Stop streaming to change resolution." :
            selected?.Primary == true ? "Windows protects the main screen." :
            "Choose a resolution for a connected secondary display.");
        ExplainDisabled(checkSetupButton,"Stop streaming and finish pending operations first.");
    }

    // ==================================================================
    // TryStart: everything that happens when streaming starts.
    // 'interactive' is true when YOU pressed Start (we may show a message box),
    // false when the program started streaming by itself at startup.
    // ==================================================================
    async void TryStart(bool interactive, bool preserveDisplayMode = false)
    {
        startupPending = false;
        if (working || checkingSetup || changingMonitor || stopping || appClosing.IsCancellationRequested || ShutdownGuard.IsShuttingDown) return;
        if (screens == null || monitorBox.SelectedIndex < 0 || monitorBox.SelectedIndex >= screens.Length)
        {
            if (interactive)
            {
                MessageBox.Show("Please pick a monitor first (press Refresh if the list is empty).");
            }
            else
            {
                AppendLog("Could not start by itself: no monitor found. Open the window and press Start.");
            }
            return;
        }

        ReadControlsIntoSettings();
        DesktopMonitor chosen = screens[monitorBox.SelectedIndex];
        SaveSettings(interactive);
        if (monitorBox.SelectedIndex < 0 || screens[monitorBox.SelectedIndex] != chosen) return;
        Screen active = Array.Find(Screen.AllScreens, screen => screen.DeviceName == chosen.DeviceName);
        if (!chosen.Attached || active == null)
        {
            AppendLog("Connect the selected monitor before starting streaming.");
            RefreshMonitors();
            return;
        }

        // If you picked a resolution, set it first (only when it differs from the current one)
        ModeInfo wanted = resolutionBox.SelectedItem as ModeInfo;
        if (wanted != null && !chosen.Primary && !preserveDisplayMode)
        {
            ModeInfo current = DisplayModes.GetCurrent(chosen.DeviceName);
            if (current == null || current.Key != wanted.Key)
            {
                if (!await ApplySelectedResolution() || appClosing.IsCancellationRequested) return; // it already wrote the reason in the log
                active = Array.Find(Screen.AllScreens, screen => screen.DeviceName == chosen.DeviceName);
                if (active == null) { AppendLog("The selected monitor is no longer connected."); return; }
            }
        }

        if (chosen.Primary)
        {
            AppendLog("Note: you picked your MAIN screen, so the tablet will just mirror it.");
        }

        requireDetach = true;
        var run = settings.Copy();
        if (run.TabletSerial == "" && devices.Length == 1) run.TabletSerial = devices[0];
        bool started = engine.Start(run, new MonitorTarget(chosen.DeviceName, active.Bounds));
        SetRunning(started);
    }

    // ==================================================================
    // Button handlers
    // ==================================================================
    void OnCheckSetupClicked(object sender, EventArgs e)
    {
        setupList.Items.Clear();
        setupList.Visible = true;
        Reveal(setupList);
        if (IsRunWithWindows())
            AppendLog(DisabledByWindows() ? "[setup] Check  " + DisabledStartupHint :
                "[setup] OK  This copy is registered to start with Windows.");
        else
            AppendLog("[setup] This EXE isn't registered for Windows startup. Enable Run when Windows starts to register it.");
        ReadControlsIntoSettings();
        AppSettings snapshot = settings.Copy();
        bool available = false;
        foreach (Screen screen in Screen.AllScreens)
            if (screen.DeviceName == snapshot.MonitorName) available = true;
        checkingSetup = true;
        UpdateMonitorControls();
        Thread worker = new Thread(delegate ()
        {
            try { engine.CheckSetup(snapshot, available); }
            catch (Exception ex) { RunOnUi(delegate { AppendLog("Setup check failed: " + ex.Message); }); }
            finally { RunOnUi(delegate { checkingSetup = false; nextPoll = 0; UpdateMonitorControls(); }); }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    void OnStartClicked(object sender, EventArgs e)
    {
        TryStart(true);
    }

    void StopStreaming(bool closeTablet)
    {
        if (closeTablet) engine.SayGoodbye();
        engine.Stop();
        if (closeTablet) engine.CloseTabletApp();
    }

    async void OnStopClicked(object sender, EventArgs e) => await StopAsync(closeTabletCheck.Checked);

    async Task StopAsync(bool closeTablet)
    {
        if (stopping || changingMonitor) return;
        stopping = true;
        UpdateMonitorControls();
        statusLabel.Text = "Stopping…";
        try
        {
            await Task.Run(() => StopStreaming(closeTablet));
        }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Stop failed: " + ex.Message); }
        finally
        {
            stopping = false;
            if (!IsDisposed) SetRunning(engine.HasActiveRun);
        }
    }

    // A manual selection or action takes precedence over a delayed driver at sign-in.
    bool startupPending = true;
    async Task InitializeMonitorAsync()
    {
        var launch = settings;
        string identity = launch.MonitorIdentity, name = launch.MonitorName;
        bool saved = identity.Length > 0 || name.Length > 0;
        bool wait = saved && (launch.ReconnectMonitor || launch.AutoStartStreaming);
        try
        {
            DesktopMonitor selected = null;
            bool CanContinue() => startupPending && !IsDisposed && !working && !changingMonitor &&
                !checkingSetup && !stopping && !engine.HasActiveRun && settings == launch &&
                !appClosing.IsCancellationRequested && !ShutdownGuard.IsShuttingDown;
            if (!CanContinue()) return;
            bool first = true;
            bool ready = await MonitorActivation.WaitUntilReadyAsync(() =>
            {
                if (!first) RefreshMonitors();
                first = false;
                selected = MonitorActivation.StartupTarget(screens, identity, name);
                if (selected == null) return false;
                if (!selected.Attached) return reconnect.Checked || !autoStartCheck.Checked;
                return Array.Exists(Screen.AllScreens, screen => screen.DeviceName == selected.DeviceName);
            }, appClosing.Token, wait ? 30000 : 0, 750, CanContinue);
            if (!CanContinue()) return;
            startupPending = false;
            if (!ready || selected == null)
            {
                if (saved) AppendLog("Saved monitor is unavailable. Press Refresh when Windows detects it.");
                return;
            }
            monitorBox.SelectedIndex = Array.IndexOf(screens, selected);
            if (!selected.Attached && !selected.Primary)
            {
                if (saved && reconnect.Checked) await ChangeMonitorAsync(autoStartCheck.Checked);
            }
            else if (autoStartCheck.Checked && !settings.StreamOnlyAfterReconnect)
                TryStart(false);
        }
        catch (OperationCanceledException) when (appClosing.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Startup connection failed: " + ex.Message); }
        finally { startupPending = false; }
    }

    async void OnMonitorToggleClicked(object sender, EventArgs e)
    {
        await ChangeMonitorAsync();
    }

    async Task ChangeMonitorAsync(bool startAfterConnect = true)
    {
        startupPending = false;
        if (changingMonitor || stopping || checkingSetup || ShutdownGuard.IsShuttingDown ||
            appClosing.IsCancellationRequested || monitorBox.SelectedIndex < 0 || monitorBox.SelectedIndex >= screens.Length) return;
        var selected = screens[monitorBox.SelectedIndex];
        string name = selected.DeviceName;
        string identity = selected.Identity;
        bool connecting = !selected.Attached;
        bool closeTablet = closeTabletCheck.Checked;
        bool changed = false;
        ReadControlsIntoSettings();
        SaveSettings(Visible);
        changingMonitor = true;
        UpdateMonitorControls();
        try
        {
            string message = await Task.Run(() =>
            {
                var connection = new MonitorConnection(monitorConfiguration);
                changed = connection.Toggle(name, () => StopStreaming(closeTablet), out string detail, appClosing.Token, selected);
                return detail;
            });
            if (!IsDisposed) AppendLog(message);
            if (changed && connecting && !IsDisposed && !appClosing.IsCancellationRequested)
            {
                bool started = await MonitorActivation.StartWhenReadyAsync(() =>
                {
                    RefreshMonitors();
                    var active = Array.Find(screens, m => !string.IsNullOrEmpty(identity)
                        ? string.Equals(m.Identity, identity, StringComparison.OrdinalIgnoreCase) : m.DeviceName == name);
                    if (active == null || !active.Attached || active.Primary) return false;
                    monitorBox.SelectedIndex = Array.IndexOf(screens, active);
                    return Array.Exists(Screen.AllScreens, screen => screen.DeviceName == active.DeviceName);
                }, () =>
                {
                    changingMonitor = false;
                    if (startAfterConnect) TryStart(false, true);
                }, appClosing.Token, 12000, 250);
                if (!started && !IsDisposed && !appClosing.IsCancellationRequested && !ShutdownGuard.IsShuttingDown)
                    AppendLog("Monitor connected, but Windows has not made it ready for capture yet. Press Start when available.");
            }
        }
        catch (OperationCanceledException) { } // Closing cancels readiness polling.
        catch (Exception ex) { if (!IsDisposed) AppendLog("Display change failed: " + ex.Message); }
        finally
        {
            changingMonitor = false;
            if (!IsDisposed)
            {
                SetRunning(engine.HasActiveRun);
                RefreshMonitors();
            }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleBar();
        displayPowerRegistration = DisplayPowerNotifications.Register(Handle);
        if (displayPowerRegistration == IntPtr.Zero)
            RunOnUi(() => AppendLog("Windows display power notifications are unavailable."));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        DisplayPowerNotifications.Unregister(displayPowerRegistration);
        displayPowerRegistration = IntPtr.Zero;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        // Latch shutdown before WinForms raises closing events. This also works
        // while hidden in the tray and covers both shutdown and user logoff.
        ShutdownGuard.ObserveWindowMessage(message.Msg, message.WParam);
        // WM_DEVICECHANGE: DBT_DEVNODES_CHANGED, DEVICEARRIVAL or DEVICEREMOVECOMPLETE.
        if (message.Msg == 0x219 && message.WParam.ToInt64() is 7 or 0x8000 or 0x8004)
        {
            usb.Wake(Environment.TickCount64);
            nextPoll = Environment.TickCount64 + 150;
        }
        if (DisplayPowerNotifications.TryGetDisplayOff(message.Msg, message.WParam, message.LParam, out bool displayOff))
        {
            if (!appClosing.IsCancellationRequested && engine.ObserveDisplayPower(displayOff))
                ApplyDisplayPowerAsync();
            message.Result = (IntPtr)1;
            return;
        }
        if (message.Msg == 0x218 && !appClosing.IsCancellationRequested &&
            engine.ObserveSystemPower(message.WParam.ToInt32(), Environment.TickCount64))
        {
            if (message.WParam != (IntPtr)4)
            {
                usb.Wake(Environment.TickCount64);
                nextInfo = nextPoll = 0;
            }
            ApplyDisplayPowerAsync();
        }
        base.WndProc(ref message);
    }

    async void ApplyDisplayPowerAsync()
    {
        try { await Task.Run(engine.ApplyDisplayPower, appClosing.Token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Display power change failed: " + ex.Message); }
        finally
        {
            if (!IsDisposed && !appClosing.IsCancellationRequested && !stopping && !changingMonitor && isRunningNow && !engine.HasActiveRun)
                SetRunning(false);
        }
    }

    void OnFormClosing(object sender, FormClosingEventArgs e)
    {
        bool windowsIsEnding = e.CloseReason == CloseReason.WindowsShutDown || ShutdownGuard.IsShuttingDown;
        if (windowsIsEnding) engine.PrepareForShutdown();

        // The X button was pressed and "keep running in tray" is ticked: just hide the window
        if (!windowsIsEnding && e.CloseReason == CloseReason.UserClosing && closeToTrayCheck.Checked && !exitRequested)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        // Really closing: remember the options and shut everything down
        if (encoderBox.SelectedIndex >= 0)
        {
            ReadControlsIntoSettings();
            if (!SaveSettings(!windowsIsEnding, notify:false) && !windowsIsEnding &&
                MessageBox.Show(this,"Exit without saving your changes?","Settings",MessageBoxButtons.YesNo) != DialogResult.Yes)
            {
                e.Cancel = true;
                exitRequested = false;
                return;
            }
        }
        appClosing.Cancel();
        // Windows shutting down / logging off: no adb is possible any more, so only say goodbye
        // through the video connection. (Normally this was already done by SessionEnding.)
        if (!windowsIsEnding && closeTabletCheck.Checked)
        {
            engine.SayGoodbye();
        }

        engine.Stop();

        if (!windowsIsEnding && closeTabletCheck.Checked)
        {
            engine.CloseTabletApp(); // do it now: the program is about to exit
        }

        Microsoft.Win32.SystemEvents.SessionEnding -= sessionEndingHandler;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= displayChangedHandler;
        Microsoft.Win32.SystemEvents.SessionSwitch -= sessionSwitchHandler;
        showTimer.Stop();
        showTimer.Dispose();
        optionHelp.Dispose();

        trayIcon.Visible = false;
        trayIcon.ContextMenuStrip.Dispose();
        trayIcon.Dispose();
    }

    // ==================================================================
    // Log box helpers
    // ==================================================================
    void AppendLog(string message)
    {
        if (message.StartsWith("[setup] "))
        {
            string result = message.Substring(8);
            setupList.Items.Add(result);
            setupList.TopIndex = Math.Max(0, setupList.Items.Count - 5);
        }
        bool suggested = activity.SuggestCpu;
        string line = activity.Add(message,technicalLog.Checked);
        if (activity.SuggestCpu && !suggested) useCpu.Visible = true;
        if (line == null) RefreshLog();
        else if (line.Length > 0) logBox.AppendText(line);
    }

    // Runs 'action' on the window's own thread (the only thread allowed to change controls)
    void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() => { if (!IsDisposed && !appClosing.IsCancellationRequested) action(); }));
        }
        catch
        {
            // The window is closing; nothing to update any more.
        }
    }
}
