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
        dashboard.Controls.Add(performance);
        setupList.Margin = new Padding(0,10,0,0);
        dashboard.Controls.Add(setupList);
        setupList.MouseMove += (_, e) =>
        {
            int row = setupList.IndexFromPoint(e.Location);
            string text = row < 0 ? "" : setupList.Items[row].ToString();
            if (optionHelp.GetToolTip(setupList) != text) optionHelp.SetToolTip(setupList, text);
        };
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
        BuildLog();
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
        AnimateSection(logSection,show);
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
        tabletLabel.ForeColor = style.Muted;
        performance.Style = style;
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
        sendAudio.Checked = profile.StreamAudio;
        audioVolume.Value = profile.AudioVolume;
        audioDelay.Value = profile.AudioDelay;
        adaptive.Checked = profile.AdaptiveRate;
        fallback.Checked = profile.AutoFallback;
        displayOnly.Checked = profile.DisplayOnly;
        touchCheck.Checked = profile.TouchScreenInput;
        rightClick.Checked = profile.LongPressRightClick;
        resolutionBox.SelectedIndex = 0;
        SelectResolutionByKey(profile.Resolution);
        quality.SelectedIndex = profile.Resolution == "" || resolutionBox.SelectedIndex > 0 ? (int)profile.Preset : 0;
    }

    static bool IsPublishedTabletApk(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) ==
            "BF286FEADE89A42F93C2D945EF6BA0C30159A546E5CC8120E0D09B859B38372D";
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
            if (action.StartsWith("Reset touch")) { ResetCalibration(); return; }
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
            if (action == "Stream details…")
            {
                MessageBox.Show(this,performance.Details.Length == 0 ? "No recent stream data." : performance.Details,
                    "Stream details • latest sample");
                return;
            }
            if (action == "Export diagnostics…")
            {
                using var save = new SaveFileDialog { Filter = "Text report|*.txt", FileName = "SecondMonitor-report.txt" };
                if (save.ShowDialog(this) == DialogResult.OK)
                {
                    // Export fixed diagnostic summaries only. Raw tool output may contain paths and serials.
                    var findings = setupList.Items.Cast<string>().Where(x=>x.StartsWith("OK  ") || x.StartsWith("Check  "));
                    File.WriteAllLines(save.FileName,new[]{ "Second Monitor "+AppUpdates.VersionLabel, Environment.OSVersion.ToString(),
                        statusLabel.Text, performance.Details, encoderBox.Text, captureBox.Text, fpsBox.Value+" FPS",
                        bitrateBox.Value+" kbit/s", "Displays: "+screens.Length, "Input: "+(displayOnly.Checked?"Disabled":touchCheck.Checked?"Touch":"Mouse") }.Concat(findings));
                }
                return;
            }
            if (isRunningNow || checkingSetup || changingMonitor) { MessageBox.Show(this,"Stop streaming and finish setup checks first."); return; }
            if (action == "Manage profiles…") { ManageProfiles(); return; }
            if (action == "Export settings…") { ExportSettings(); return; }
            if (action == "Import settings…") { ImportSettings(); return; }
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
            CommandResult Adb(string args) => AdbDiscovery.Shared.Run(args, appClosing.Token, 10000, settings.TabletSerial);
            TabletInfo t = await Task.Run(() => TabletInfo.Read(Adb,settings.TabletSerial));
            if (IsDisposed || isRunningNow || changingMonitor) return;
            ShowTablet(t);
            if (action == "Identify tablet")
            {
                MessageBox.Show(this, tabletLabel.Text + Environment.NewLine + "ADB serial   " + t.Serial,
                    "Identify tablet", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (action.StartsWith("Match"))
            {
                ModeInfo best = t.BestMode(resolutionBox.Items.OfType<ModeInfo>(), (int)fpsBox.Value);
                if (best == null || monitorBox.SelectedIndex < 0 || screens[monitorBox.SelectedIndex].Primary || !screens[monitorBox.SelectedIndex].Attached) throw new InvalidOperationException("Select a connected secondary display with available modes.");
                resolutionBox.SelectedItem = best;
            }
            if (action.StartsWith("Save"))
            {
                ReadControlsIntoSettings();
                var profile = settings.Copy();
                profile.TabletSerial = t.Serial;
                profile.TabletModel = t.Model;
                profile.ProfileName = AppSettings.Load(t.Profile).ProfileName;
                if (profile.ProfileName == "") profile.ProfileName = new string(t.Model.Where(c=>!char.IsControl(c)).Take(64).ToArray()).Trim();
                SaveSettings(true,profile:t.Profile,data:profile);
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
                // A local installer can bundle a newer APK under the same filename.
                // Only identify the specific published v1.1 binary as v1.1.
                if (Version.TryParse(t.Version, out Version installed) && installed >= new Version(1,1) &&
                    IsPublishedTabletApk(apk))
                {
                    MessageBox.Show(this, "The bundled APK is version 1.1. Your tablet is already on "+installed+".");
                    return;
                }
                if (MessageBox.Show(this,"Install the bundled APK on "+t.Model+"? Existing app data will be retained.",
                    "Tablet installation", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                var result = await Task.Run(() => AdbDiscovery.Shared.Run($"-s {t.Serial} install -r \"{apk}\"",appClosing.Token,90000));
                if (!IsDisposed) MessageBox.Show(this,result.Success ? "APK installed." :
                    "Installation failed. Check the signing certificate and version. "+result.Output.Trim());
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException or UnauthorizedAccessException)
        { if (!IsDisposed) MessageBox.Show(this,e.Message); }
        finally { working = false; if (!IsDisposed) UpdateMonitorControls(); }
    }
}
