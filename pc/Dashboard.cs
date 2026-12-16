using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly Panel advanced = new DashboardPanel();
    readonly FlowLayoutPanel dashboard = new DashboardLayout();
    readonly MonitorMap map = new MonitorMap();
    readonly Label tabletLabel = new Label { AutoEllipsis = true };
    readonly ListBox setupList = new ListBox { Size = new Size(544,110), HorizontalScrollbar = true, Visible = false, BorderStyle = BorderStyle.None };
    readonly DashboardButton logToggle = new(ButtonKind.Disclosure) { Text = "Activity log" };
    readonly DashboardButton tools = new(ButtonKind.Menu) { Text = "Tablet and tools" };
    const string LiveStatus = "Streaming to tablet";
    DashboardStyle style = DashboardStyle.Light;
    CheckBox knownTablet, keyboard, displayOnly, fallback, adaptive, dark, rightClick;

    void BuildDashboard()
    {
        SuspendLayout();
        Font = new Font("Segoe UI", 10);
        DoubleBuffered = true;
        AutoScroll = false;
        ClientSize = new Size(592,590);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        dashboard.FlowDirection = FlowDirection.TopDown;
        dashboard.WrapContents = false;
        dashboard.AutoSize = true;
        dashboard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        dashboard.Location = new Point(24,18);
        dashboard.Padding = new Padding(0,0,0,12);
        Panel Row(int height, int after = 0)
        {
            Panel panel = new DashboardPanel { Width = 544, Height = height, Margin = new Padding(0,0,0,after) };
            dashboard.Controls.Add(panel);
            return panel;
        }
        var header = Row(62);
        map.Size = new Size(544,150);
        map.Margin = new Padding(0,0,0,16);
        dashboard.Controls.Add(map);
        var basic = Row(168,6);
        var actionsRow = new DashboardPanel { Width = 544, Height = 40, Margin = new Padding(0,12,0,0) };
        BuildControls(basic,actionsRow);
        BuildQualityControls(basic);
        statusLabel.SetBounds(20,0,356,28);
        statusLabel.Font = new Font("Segoe UI Semibold", 12);
        tabletLabel.SetBounds(0,30,380,24);
        tabletLabel.Font = new Font("Segoe UI", 9.5f);
        tabletLabel.Visible = false;
        tabletLabel.TextChanged += (_,_) => {
            tabletLabel.Visible = tabletLabel.Text.Length > 0;
            statusLabel.Top = tabletLabel.Text.Length == 0 ? header.LogicalToDeviceUnits(10) : 0;
            header.Invalidate();
        };
        statusLabel.TextChanged += (_,_) => header.Invalidate();
        header.Paint += (_, e) => {
            int d = header.LogicalToDeviceUnits(10);
            using var brush = new SolidBrush(statusLabel.Text == LiveStatus ? style.Live : style.Muted);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(brush, 2, statusLabel.Top + (statusLabel.Height-d)/2, d,d);
        };
        statusLabel.Top = 10;
        header.Controls.Add(statusLabel);
        header.Controls.Add(tabletLabel);
        tools.SetBounds(388,6,156,36);
        header.Controls.Add(tools);
        tools.Click += ShowTools;
        tools.ContextMenuStrip = new ContextMenuStrip { ShowImageMargin = false, Font = Font };
        BuildMenu();
        map.Selected += i => { if (monitorBox.Enabled && i < monitorBox.Items.Count) monitorBox.SelectedIndex = i; };
        monitorBox.SelectedIndexChanged += (_,_) => UpdateMap();
        advanced.Margin = new Padding(0,10,0,0);
        displayOnly.CheckedChanged += (_,_) => touchCheck.Enabled = displayOnly.Enabled && !displayOnly.Checked;
        var expandRow = Row(36);
        var expand = new DashboardButton(ButtonKind.Disclosure) { Text = "Advanced settings" };
        expand.SetBounds(0,0,200,36);
        expandRow.Controls.Add(expand);
        expand.Click += (_,_) => {
            expand.Expanded = !expand.Expanded;
            AnimateSection(advanced,expand.Expanded);
            expand.Invalidate();
        };
        dashboard.Controls.Add(advanced);
        advanced.Visible = false;
        dashboard.Controls.Add(actionsRow);
        statsLabel.Size = new Size(544,52);
        statsLabel.Margin = new Padding(0,10,0,0);
        statsLabel.Visible = false;
        statsLabel.TextChanged += (_,_) => statsLabel.Visible = statsLabel.Text.Length != 0;
        dashboard.Controls.Add(statsLabel);
        setupList.Margin = new Padding(0,10,0,0);
        dashboard.Controls.Add(setupList);
        startButton.Click += (_,_) => setupList.Visible = false;
        var footer = Row(44);
        footer.Margin = new Padding(0,18,0,0);
        footer.Paint += (_,e) => {
            using var pen = new Pen(style.Line);
            e.Graphics.DrawLine(pen,0,0,footer.Width,0);
        };
        logToggle.SetBounds(0,8,146,36);
        logToggle.Click += (_,_) => ShowLog(!logToggle.Expanded);
        footer.Controls.Add(logToggle);
        dark = AddCheck(footer, "Dark theme",384,13);
        dark.Width = 160;
        ((DashboardCheck)dark).Switch = true;
        dark.CheckedChanged += (_,_) => ChangeTheme();
        logBox.Margin = new Padding(0,8,0,0);
        dashboard.Controls.Add(logBox);
        logBox.Visible = false;
        AddHelp();
        foreach (var c in new Control[]{tools,refreshButton,applyResButton,checkSetupButton,dark})
            c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        foreach (var c in new Control[]{monitorBox,resolutionBox,quality,encoderBox,captureBox,statusLabel,tabletLabel,monitorToggleButton})
            c.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(dashboard);
        // Scale the complete control tree together, once the design-time bounds exist.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
        var workArea = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, workArea.Width), Math.Min(Height, workArea.Height));
        InitializeViewport();
        InitializeMotion();
    }

    void ShowLog(bool show)
    {
        AnimateSection(logBox,show);
        logToggle.Expanded = show;
        logToggle.Invalidate();
    }

    void UpdateMap() => map.SetDisplays(screens, monitorBox.SelectedIndex, style);

    void ApplyTheme() => ApplyTheme(dark.Checked ? 1 : 0);

    void ApplyTheme(double darkness)
    {
        style = darkness == 0 ? DashboardStyle.Light :
            darkness == 1 ? DashboardStyle.Dark : new DashboardStyle(darkness);
        // Plain labels and panels inherit the form colors. Only override fields
        // that use a different surface or have custom drawing.
        BackColor = style.Canvas;
        ForeColor = style.Ink;
        void Apply(Control c)
        {
            switch (c)
            {
                case DashboardButton button: button.Style = style; break;
                case DashboardCombo combo: combo.Style = style; break;
                case DashboardCheck check: check.Style = style; break;
                case NumericUpDown or TextBox or ListBox:
                    c.BackColor = style.Surface;
                    c.ForeColor = style.Ink;
                    break;
                default:
                    foreach (Control child in c.Controls) Apply(child);
                    break;
            }
        }
        Apply(dashboard);
        rail.Invalidate();
        UpdateMap();
        tabletLabel.ForeColor = statsLabel.ForeColor = style.Muted;
        if (darkness == 0 || darkness == 1)
        {
            tools.ContextMenuStrip.Renderer = new DashboardMenu(style);
            ApplyTitleBar();
        }
        Invalidate(true);
    }

    void ShowTools(object sender, EventArgs args)
    {
        tools.ContextMenuStrip.Show(tools, new Point(tools.Width,tools.Height+4), ToolStripDropDownDirection.BelowLeft);
    }
    void ApplyProfile(AppSettings profile)
    {
        // Profiles don't change PC startup options or switch the active monitor.
        encoderBox.SelectedIndex = Array.IndexOf(EncoderCodes,profile.Encoder);
        captureBox.SelectedIndex = profile.GpuCapture ? 1 : 0;
        fpsBox.Value = profile.Fps;
        bitrateBox.Value = profile.BitrateKbps;
        threadsBox.Value = profile.EncoderThreads;
        gpuOutputBox.Value = profile.GpuOutputIndex;
        settings.OffsetX = profile.OffsetX;
        settings.OffsetY = profile.OffsetY;
        adaptive.Checked = profile.AdaptiveRate;
        fallback.Checked = profile.AutoFallback;
        displayOnly.Checked = profile.DisplayOnly;
        touchCheck.Checked = profile.TouchScreenInput;
        rightClick.Checked = profile.LongPressRightClick;
        resolutionBox.SelectedIndex = 0;
        SelectResolutionByKey(profile.Resolution);
        quality.SelectedIndex = profile.Resolution == "" || resolutionBox.SelectedIndex > 0 ? (int)profile.Preset : 0;
    }

    bool working;
    async Task ToolAction(string action)
    {
        if (working || checkingSetup || changingMonitor || stopping || ShutdownGuard.IsShuttingDown) return;
        if (action.StartsWith("Test live stream")) { await BenchmarkLive(); return; }
        working = true;
        UpdateMonitorControls();
        try
        {
            if (action.StartsWith("Calibrate")) { Calibrate(); return; }
            if (action == "Test Windows touch")
            {
                int index = monitorBox.SelectedIndex;
                if (!isRunningNow || index < 0 || !screens[index].Attached)
                    throw new InvalidOperationException("Start streaming to the selected display first.");
                using var target = new TouchTarget(screens[index].Bounds);
                target.ShowDialog(this);
                return;
            }
            if (action.StartsWith("Export"))
            {
                using var save = new SaveFileDialog { Filter = "Text report|*.txt", FileName = "SecondMonitor-report.txt" };
                if (save.ShowDialog(this) == DialogResult.OK)
                {
                    // Export fixed diagnostic summaries only. Raw tool output may contain paths and serials.
                    var findings = setupList.Items.Cast<string>().Where(x=>x.StartsWith("OK  ") || x.StartsWith("Check  "));
                    File.WriteAllLines(save.FileName,new[]{ "Second Monitor "+AppUpdates.VersionLabel, Environment.OSVersion.ToString(),
                        statusLabel.Text, statsLabel.Text, encoderBox.Text, captureBox.Text, fpsBox.Value+" FPS",
                        bitrateBox.Value+" kbit/s", "Displays: "+screens.Length, "Input: "+(displayOnly.Checked?"Disabled":touchCheck.Checked?"Touch":"Mouse") }.Concat(findings));
                }
                return;
            }
            if (isRunningNow || checkingSetup || changingMonitor) { MessageBox.Show(this,"Stop streaming and finish setup checks first."); return; }
            if (action == "Save settings") { ReadControlsIntoSettings(); SaveSettings(true); return; }
            if (action.StartsWith("Restore"))
            {
                if (MessageBox.Show(this,"Reset app settings? Saved profiles and the Windows startup registration will be kept.",
                    "Restore defaults",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                settings = new AppSettings();
                tablet = null;
                nextInfo = 0;
                loading = true;
                try { LoadControlsFromSettings(); }
                finally { loading = false; }
                SaveSettings(true);
                return;
            }
            if (action.StartsWith("Streaming")) { await Benchmark(); return; }
            CommandResult Adb(string args) => CommandRunner.Run(ToolFinder.Find("adb"),args,10000,appClosing.Token);
            TabletInfo t = await Task.Run(() => TabletInfo.Read(Adb,settings.TabletSerial));
            if (IsDisposed || isRunningNow || changingMonitor) return;
            ShowTablet(t);
            if (action.StartsWith("Match"))
            {
                ModeInfo best = t.BestMode(resolutionBox.Items.OfType<ModeInfo>(), (int)fpsBox.Value);
                if (best == null || monitorBox.SelectedIndex < 0 || screens[monitorBox.SelectedIndex].Primary || !screens[monitorBox.SelectedIndex].Attached) throw new InvalidOperationException("Select a connected secondary display with available modes.");
                resolutionBox.SelectedItem = best;
            }
            if (action.StartsWith("Save"))
            {
                ReadControlsIntoSettings();
                SaveSettings(true,profile:t.Profile);
            }
            if (action.StartsWith("Load"))
            {
                if (!File.Exists(t.Profile)) throw new InvalidOperationException("No saved profile for this tablet.");
                AppSettings profile = AppSettings.Load(t.Profile);
                ApplyProfile(profile);
                Notify("Tablet profile loaded");
            }
            if (action.StartsWith("Install"))
            {
                string apk = Path.Combine(AppContext.BaseDirectory,"SecondMonitor.apk");
                if (!File.Exists(apk)) throw new IOException("The installer includes SecondMonitor.apk. Reinstall or use manual setup.");
                if (Version.TryParse(t.Version, out Version installed) && installed >= new Version(1,1))
                {
                    MessageBox.Show(this, "The bundled APK is version 1.1. Your tablet is already on "+installed+".");
                    return;
                }
                if (MessageBox.Show(this,"Install the bundled APK on "+t.Model+"? Existing app data will be retained.",
                    "Tablet installation", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                var result = await Task.Run(() => CommandRunner.Run(ToolFinder.Find("adb"), $"-s {t.Serial} install -r \"{apk}\"",90000,appClosing.Token));
                if (!IsDisposed) MessageBox.Show(this,result.Success ? "APK installed." :
                    "Installation failed. Check the signing certificate and version. "+result.Output.Trim());
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        { if (!IsDisposed) MessageBox.Show(this,e.Message); }
        finally { working = false; if (!IsDisposed) UpdateMonitorControls(); }
    }
}
