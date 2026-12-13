using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly Panel advanced = new Panel();
    readonly Panel inputOptions = new Panel();
    readonly FlowLayoutPanel dashboard = new FlowLayoutPanel();
    readonly Label tabletLabel = new Label { AutoEllipsis = true };
    readonly ListBox setupList = new ListBox { Size = new Size(536,110), HorizontalScrollbar = true, Visible = false };
    readonly Button logToggle = new Button();
    CheckBox knownTablet, keyboard, displayOnly, fallback, adaptive, dark, rightClick;

    void BuildDashboard()
    {
        AutoScroll = true;
        ClientSize = new Size(586, Math.Min(650, Screen.FromControl(this).WorkingArea.Height - 60));
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        dashboard.FlowDirection = FlowDirection.TopDown;
        dashboard.WrapContents = false;
        dashboard.AutoSize = true;
        dashboard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        dashboard.Location = new Point(8,8);
        Panel Row(int height)
        {
            Panel panel = new Panel { Width = 552, Height = height };
            dashboard.Controls.Add(panel);
            return panel;
        }
        Button ActionButton(Control row, int x, int width, string label, EventHandler click)
        {
            Button button = new Button { Text = label };
            button.SetBounds(x,0,width,32);
            row.Controls.Add(button);
            button.Click += click;
            return button;
        }
        var basic = new Panel { Width = 552, Height = 142 };
        var actionsRow = new Panel { Width = 552, Height = 36 };
        BuildControls(basic,actionsRow);
        BuildQualityControls(basic);
        var header = Row(46);
        statusLabel.SetBounds(12,2,328,21);
        tabletLabel.SetBounds(12,24,520,20);
        header.Controls.Add(statusLabel);
        header.Controls.Add(tabletLabel);
        var tools = ActionButton(header,344,196,"Tablet and tools ▾", ShowTools);
        tools.ContextMenuStrip = new ContextMenuStrip();
        string[] actions = { "Identify tablet", "Test Windows touch", "Match tablet resolution", "Save device profile",
            "Load device profile", "Install bundled APK…", "Test encoders and recommend", "Export diagnostics…" };
        foreach (string action in actions)
            tools.ContextMenuStrip.Items.Add(action,null,async (_,_) => await ToolAction(action));
        var map = Row(126);
        map.AccessibleName = "Windows display arrangement";
        map.Paint += DrawScreens;
        monitorBox.SelectedIndexChanged += (_,_) => map.Invalidate();
        dashboard.Controls.Add(basic);
        advanced.Size = new Size(552,314);
        inputOptions.Size = new Size(552,80);
        knownTablet = AddCheck(inputOptions, "Start on saved tablet connection",282,52);
        keyboard = AddCheck(inputOptions, "Allow tablet keyboard text",16,52);
        displayOnly = AddCheck(inputOptions, "Display only (disable input)",16,0);
        rightClick = AddCheck(inputOptions, "Long press for right click",282,0);
        fallback = AddCheck(inputOptions, "Allow automatic fallback",16,26);
        adaptive = AddCheck(inputOptions, "Adaptive bitrate (reconnects)",282,26);
        displayOnly.CheckedChanged += (_,_) => touchCheck.Enabled = !displayOnly.Checked && !isRunningNow;
        optionHelp.SetToolTip(rightClick, "In mouse mode, hold still for 600 ms and release for a right click.");
        optionHelp.SetToolTip(fallback, "After repeated startup failures try Standard capture, then CPU encoding, for this session.");
        optionHelp.SetToolTip(adaptive, "Restart the stream at a lower bitrate after sustained USB backpressure. Restore gradually after recovery.");
        optionHelp.SetToolTip(fpsBox, "Higher frame rates require a faster encoder, tablet and display.");
        optionHelp.SetToolTip(bitrateBox, "More kbit/s preserves detail but requires more USB bandwidth.");
        optionHelp.SetToolTip(gpuOutputBox, "Use -1 to match the selected Windows display automatically.");
        optionHelp.SetToolTip(encoderBox, "Test hardware support from Tablet and tools before choosing a GPU encoder.");
        optionHelp.SetToolTip(captureBox, "Standard works across adapters. GPU uses DirectX desktop duplication.");
        var expandRow = Row(34);
        ActionButton(expandRow,10,262,"+ Advanced settings",(sender,_) => {
            advanced.Visible = inputOptions.Visible = !advanced.Visible;
            ((Button)sender).Text = advanced.Visible ? "− Advanced settings" : "+ Advanced settings";
        });
        dark = AddCheck(expandRow, "Dark theme",324,5);
        dark.CheckedChanged += (_,_) => ApplyTheme();
        dashboard.Controls.Add(advanced);
        dashboard.Controls.Add(inputOptions);
        advanced.Visible = inputOptions.Visible = false;
        dashboard.Controls.Add(actionsRow);
        startButton.BackColor = Color.FromArgb(26,102,68);
        startButton.ForeColor = Color.White;
        statsLabel.Size = new Size(536,22);
        dashboard.Controls.Add(statsLabel);
        dashboard.Controls.Add(setupList);
        startButton.Click += (_,_) => setupList.Visible = false;
        logToggle.Size = new Size(536,32);
        logToggle.Click += (_,_) => ShowLog(!logBox.Visible);
        dashboard.Controls.Add(logToggle);
        dashboard.Controls.Add(logBox);
        ShowLog(false);
        Controls.Add(dashboard);
    }

    void ShowLog(bool show)
    {
        logBox.Visible = show;
        logToggle.Text = show ? "− Activity log" : "+ Activity log";
        if (show) ScrollControlIntoView(logBox);
    }

    void DrawScreens(object sender, PaintEventArgs e)
    {
        if (screens == null) return;
        var active = screens.Where(s => s.Attached && !s.Bounds.IsEmpty).ToArray();
        if (active.Length == 0) return;
        Rectangle all = active.Select(s => s.Bounds).Aggregate(Rectangle.Union);
        float scale = Math.Min(510f / all.Width, 112f / all.Height);
        var panel = (Panel)sender;
        scale *= panel.Width / 552f;
        for (int i=0; i<screens.Length; i++)
        {
            var s = screens[i];
            if (!s.Attached) continue;
            Rectangle r = Rectangle.Round(new RectangleF((panel.Width-all.Width*scale)/2 + (s.Bounds.X-all.X)*scale,
                (panel.Height-all.Height*scale)/2 + (s.Bounds.Y-all.Y)*scale,s.Bounds.Width*scale,s.Bounds.Height*scale));
            r.Inflate(-2,-2);
            if (r.Width <= 0 || r.Height <= 0) continue;
            e.Graphics.FillRectangle(i == monitorBox.SelectedIndex ? Brushes.SeaGreen : Brushes.DimGray,r);
            TextRenderer.DrawText(e.Graphics,"["+i+"]"+(s.Primary ? " Main" : ""),Font,r,Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    void ApplyTheme()
    {
        bool night = dark.Checked;
        void Style(Control c)
        {
            if (c == startButton) return;
            c.BackColor = night ? Color.FromArgb(35,42,41) : Color.FromArgb(245,248,245);
            c.ForeColor = night ? Color.WhiteSmoke : Color.FromArgb(25,38,34);
            if (c is Button b) b.FlatStyle = FlatStyle.Flat;
            if (c is NumericUpDown) return;
            foreach (Control child in c.Controls) Style(child);
        }
        Style(this);
    }

    void ShowTools(object sender, EventArgs args)
    {
        Button button = (Button)sender;
        button.ContextMenuStrip.Show(button,0,button.Height);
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
