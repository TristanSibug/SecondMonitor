using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly Panel advanced = new Panel();
    readonly FlowLayoutPanel dashboard = new FlowLayoutPanel();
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
        AutoScroll = true;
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
            Panel panel = new Panel { Width = 544, Height = height, Margin = new Padding(0,0,0,after) };
            dashboard.Controls.Add(panel);
            return panel;
        }
        var header = Row(62);
        var map = Row(150,16);
        var basic = Row(168,6);
        var actionsRow = new Panel { Width = 544, Height = 40, Margin = new Padding(0,12,0,0) };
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
        string[] actions = { "Identify tablet", "Test Windows touch", "Match tablet resolution", "Save device profile",
            "Load device profile", "Install bundled APK…", "Test encoders and recommend", "Export diagnostics…" };
        foreach (string action in actions)
        {
            var item = tools.ContextMenuStrip.Items.Add(action,null,async (_,_) => await ToolAction(action));
            item.Padding = new Padding(10,6,10,6);
        }
        map.AccessibleName = "Windows display arrangement";
        map.Paint += DrawScreens;
        monitorBox.SelectedIndexChanged += (_,_) => map.Invalidate();
        advanced.Margin = new Padding(0,10,0,0);
        displayOnly.CheckedChanged += (_,_) => touchCheck.Enabled = !displayOnly.Checked && !isRunningNow;
        optionHelp.SetToolTip(rightClick, "In mouse mode, hold still for 600 ms and release for a right click.");
        optionHelp.SetToolTip(fallback, "After repeated startup failures try Standard capture, then CPU encoding, for this session.");
        optionHelp.SetToolTip(adaptive, "Restart the stream at a lower bitrate after sustained USB backpressure. Restore gradually after recovery.");
        optionHelp.SetToolTip(fpsBox, "Higher frame rates require a faster encoder, tablet and display.");
        optionHelp.SetToolTip(bitrateBox, "More kbit/s preserves detail but requires more USB bandwidth.");
        optionHelp.SetToolTip(gpuOutputBox, "Use -1 to match the selected Windows display automatically.");
        optionHelp.SetToolTip(encoderBox, "Test hardware support from Tablet and tools before choosing a GPU encoder.");
        optionHelp.SetToolTip(captureBox, "Standard works across adapters. GPU uses DirectX desktop duplication.");
        var expandRow = Row(36);
        var expand = new DashboardButton(ButtonKind.Disclosure) { Text = "Advanced settings" };
        expand.SetBounds(0,0,200,36);
        expandRow.Controls.Add(expand);
        expand.Click += (_,_) => {
            expand.Expanded = !expand.Expanded;
            advanced.Visible = expand.Expanded;
            expand.Invalidate();
        };
        dashboard.Controls.Add(advanced);
        advanced.Visible = false;
        dashboard.Controls.Add(actionsRow);
        statsLabel.Size = new Size(544,24);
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
        logToggle.Click += (_,_) => ShowLog(!logBox.Visible);
        footer.Controls.Add(logToggle);
        dark = AddCheck(footer, "Dark theme",384,13);
        dark.Width = 160;
        ((DashboardCheck)dark).Switch = true;
        dark.CheckedChanged += (_,_) => ChangeTheme();
        logBox.Margin = new Padding(0,8,0,0);
        dashboard.Controls.Add(logBox);
        ShowLog(false);
        Controls.Add(dashboard);
        // Scale the complete control tree together, once the design-time bounds exist.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
        var workArea = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, workArea.Width), Math.Min(Height, workArea.Height));
        // Center within the full window. AutoScroll subtracts the scrollbar from
        // ClientSize when a section opens, even though the window did not resize.
        void PositionDashboard()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int bar = SystemInformation.VerticalScrollBarWidth;
            int space = ClientSize.Width + (VScroll ? bar : 0) - dashboard.Width;
            dashboard.Left = AutoScrollPosition.X + Math.Max(0, Math.Min(space / 2, space - bar));
        }
        PositionDashboard();
        SizeChanged += (_,_) => PositionDashboard();
        InitializeMotion();
    }

    void ShowLog(bool show)
    {
        logBox.Visible = show;
        logToggle.Expanded = show;
        logToggle.Invalidate();
        if (show) Reveal(logBox);
    }

    void DrawScreens(object sender, PaintEventArgs e)
    {
        var panel = (Panel)sender;
        int gap = panel.LogicalToDeviceUnits(16);
        var g = e.Graphics;
        DashboardStyle.Round(g, panel.ClientRectangle, gap*3/4, style.Surface);
        using var dot = new SolidBrush(style.Line);
        for (int x = gap; x < panel.Width-4; x += gap)
            for (int y = gap; y < panel.Height-4; y += gap)
                g.FillEllipse(dot, x, y, 2, 2);
        if (screens == null) return;
        var active = screens.Where(s => s.Attached && !s.Bounds.IsEmpty).ToArray();
        if (active.Length == 0)
        {
            TextRenderer.DrawText(g, "No active displays", Font, panel.ClientRectangle, style.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        Rectangle all = active.Select(s => s.Bounds).Aggregate(Rectangle.Union);
        float scale = Math.Min((panel.Width-2f*gap)/all.Width, (panel.Height-2f*gap)/all.Height);
        using var label = new Font("Segoe UI Semibold", 11);
        for (int i=0; i<screens.Length; i++)
        {
            var s = screens[i];
            if (!s.Attached) continue;
            Rectangle r = Rectangle.Round(new RectangleF((panel.Width-all.Width*scale)/2 + (s.Bounds.X-all.X)*scale,
                (panel.Height-all.Height*scale)/2 + (s.Bounds.Y-all.Y)*scale,s.Bounds.Width*scale,s.Bounds.Height*scale));
            r.Inflate(-gap/8,-gap/8);
            if (r.Width <= 0 || r.Height <= 0) continue;
            DashboardStyle.Round(g, r, gap/2, i == monitorBox.SelectedIndex ? style.Primary : style.Monitor);
            string caption = s.Primary && r.Width > 4*gap ? i + "  Main" : i.ToString();
            TextRenderer.DrawText(g,caption,label,r,Color.White,
                TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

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
        tabletLabel.ForeColor = statsLabel.ForeColor = style.Muted;
        if (darkness == 0 || darkness == 1)
            tools.ContextMenuStrip.Renderer = new DashboardMenu(style);
        Invalidate(true);
    }

    void ShowTools(object sender, EventArgs args)
    {
        tools.ContextMenuStrip.Show(tools, new Point(tools.Width,tools.Height+4), ToolStripDropDownDirection.BelowLeft);
    }
    bool polling, requireDetach;
    long nextPoll;
    async void PollKnownTablet(object sender,EventArgs args)
    {
        if (!knownTablet.Checked || polling || isRunningNow || !startButton.Enabled ||
            Environment.TickCount64 < nextPoll || appClosing.IsCancellationRequested) return;
        nextPoll = Environment.TickCount64 + 4000;
        polling = true;
        try
        {
            var result = await Task.Run(() => CommandRunner.Run(ToolFinder.Find("adb"),"devices",3000,appClosing.Token));
            if (IsDisposed || !result.Success || isRunningNow || !knownTablet.Checked || !startButton.Enabled) return;
            string[] devices = result.Output.Split('\n').Select(line => line.Trim())
                .Where(line => line.EndsWith("\tdevice",StringComparison.Ordinal)).ToArray();
            if (devices.Length == 0) { requireDetach = false; return; }
            if (requireDetach || devices.Length != 1) return;
            var tablet = new TabletInfo { Serial = devices[0].Split('\t')[0] };
            if (!File.Exists(tablet.Profile)) return;
            // Never automatically start on a substituted or primary monitor.
            var profile = AppSettings.Load(tablet.Profile);
            int index = monitorBox.SelectedIndex;
            if (index < 0 || screens[index].Primary || string.IsNullOrEmpty(profile.MonitorIdentity) ||
                screens[index].Identity != profile.MonitorIdentity) return;
            ApplyProfile(profile);
            TryStart(false);
        }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Tablet check failed: "+ex.Message); }
        finally { polling = false; }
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
        if (working || ShutdownGuard.IsShuttingDown) return;
        working = true;
        UpdateMonitorControls();
        try
        {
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
            if (action.StartsWith("Test"))
            {
                string encoder = await Task.Run(() => SetupDiagnostics.Recommend(appClosing.Token));
                if (IsDisposed || isRunningNow) return;
                if (encoder == null) { MessageBox.Show(this,"No encoder passed. Check the FFmpeg installation."); return; }
                if (MessageBox.Show(this,"A sample frame encoded successfully. Use "+encoder+"?", "Encoder recommendation",
                    MessageBoxButtons.YesNo) == DialogResult.Yes) encoderBox.SelectedIndex = Array.IndexOf(EncoderCodes,encoder);
                return;
            }
            CommandResult Adb(string args) => CommandRunner.Run(ToolFinder.Find("adb"),args,10000,appClosing.Token);
            TabletInfo t = await Task.Run(() => TabletInfo.Read(Adb));
            if (IsDisposed || isRunningNow || changingMonitor) return;
            tabletLabel.Text = t.Model+"  •  Android "+t.Android+"  •  "+t.Width+" × "+t.Height+"  •  APK "+(t.Version == "" ? "unknown" : t.Version);
            if (action.StartsWith("Match"))
            {
                ModeInfo best = t.BestMode(resolutionBox.Items.OfType<ModeInfo>(), (int)fpsBox.Value);
                if (best == null || !resolutionBox.Enabled) throw new InvalidOperationException("Select a connected secondary display with available modes.");
                resolutionBox.SelectedItem = best;
            }
            if (action.StartsWith("Save"))
            {
                ReadControlsIntoSettings();
                if (!settings.Save(t.Profile)) throw new IOException("Could not save the device profile.");
                tabletLabel.Text += "  •  Saved";
            }
            if (action.StartsWith("Load"))
            {
                if (!File.Exists(t.Profile)) throw new InvalidOperationException("No saved profile for this tablet.");
                AppSettings profile = AppSettings.Load(t.Profile);
                ApplyProfile(profile);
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
