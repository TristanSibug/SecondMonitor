using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly Panel advanced = new DashboardPanel();
    readonly MonitorMap map = new MonitorMap();
    readonly Label tabletLabel = new Label { AutoEllipsis = true };
    readonly System.Collections.Generic.List<string> setupResults = new();
    readonly DashboardButton logToggle = new(ButtonKind.Disclosure) { Text = "Activity log" };
    readonly DashboardButton tools = new(ButtonKind.Menu) { Text = "Tablet and tools" };
    const string LiveStatus = "Streaming to tablet";
    DashboardStyle style = DashboardStyle.Light;
    CheckBox knownTablet, keyboard, displayOnly, fallback, adaptive, dark, rightClick;

    DashboardSlider bitrateSlider, volumeSlider, delaySlider;
    readonly Panel header = new DashboardPanel(), footer = new DashboardPanel();
    readonly Panel navigation = new DashboardPanel(), viewport = new DashboardPanel();
    readonly Panel dashboard = new DashboardPanel(), overview = new DashboardPanel();
    readonly DashboardCard layoutCard = new("Display layout"), basic = new("Stream settings");
    readonly DashboardCard video = new("Video and capture"), streaming = new("Streaming");
    readonly DashboardCard input = new("Tablet input"), audio = new("Tablet audio");
    readonly DashboardCard startup = new("Startup and tray"), tabletPower = new("Tablet app and power");
    readonly DashboardCard connection = new("Display connection"), summary = new("Stream summary");
    readonly Label logPreview = Caption(), lockedNotice = Caption(), displayHint = Caption();
    readonly DashboardButton[] rates = new DashboardButton[4];
    readonly DashboardButton[] tabs = new DashboardButton[4];
    readonly Label[] summaryValues = new Label[5];
    enum Page { Overview, Video, Input, Startup }
    Page page;

    static Label Caption() => new Label {
        Font = new Font("Segoe UI",9), AutoEllipsis = true, UseMnemonic = false,
        TextAlign = ContentAlignment.MiddleLeft
    };

    DashboardCheck Option(Panel parent, string name, string detail = "")
    {
        var option = new DashboardCheck { Text = name, Detail = detail, Cursor = Cursors.Hand };
        option.CheckedChanged += SlideSwitch;
        parent.Controls.Add(option);
        return option;
    }

    void BuildDashboard()
    {
        SuspendLayout();
        Font = new Font("Segoe UI",10);
        DoubleBuffered = true;
        ClientSize = new Size(992,652);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;

        BuildControls();
        video.Controls.Add(bitrateSlider = new DashboardSlider(bitrateBox));
        audio.Controls.Add(volumeSlider = new DashboardSlider(audioVolume));
        audio.Controls.Add(delaySlider = new DashboardSlider(audioDelay));
        header.Controls.AddRange(new Control[]{statusLabel,tabletLabel,tools});
        statusLabel.Font = new Font("Segoe UI Semibold",12);
        statusLabel.UseMnemonic = tabletLabel.UseMnemonic = false;
        tabletLabel.Font = new Font("Segoe UI",9.5f);
        tabletLabel.TextAlign = ContentAlignment.MiddleLeft;
        tabletLabel.TextChanged += (_,_) => LayoutHeader();
        statusLabel.TextChanged += (_,_) => header.Invalidate();
        header.Paint += (_,e) => {
            int d = D(10);
            using var brush = new SolidBrush(statusLabel.Text == LiveStatus ? style.Live : style.Muted);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(brush,D(20),statusLabel.Top+(statusLabel.Height-d)/2,d,d);
        };
        tools.Click += ShowTools;
        tools.ContextMenuStrip = new ContextMenuStrip { ShowImageMargin = false, Font = Font };
        BuildMenu();

        void Tab(Page target, string title, string glyph)
        {
            var tab = new DashboardButton(ButtonKind.Navigation) {
                Text = title, AccessibleName = title, Glyph = glyph, UseMnemonic = false
            };
            tab.Click += (_,_) => SelectPage(target);
            tabs[(int)target] = tab;
            navigation.Controls.Add(tab);
        }
        Tab(Page.Overview,"Overview","\uE80F");
        Tab(Page.Video,"Video & Encoding","\uE714");
        Tab(Page.Input,"Input & Audio","\uE767");
        Tab(Page.Startup,"Startup & System","\uE713");

        layoutCard.Controls.AddRange(new Control[]{map,displayHint});
        map.Selected += i => { if (monitorBox.Enabled && i < monitorBox.Items.Count) monitorBox.SelectedIndex = i; };
        monitorBox.SelectedIndexChanged += (_,_) => UpdateMap();
        displayHint.TextAlign = lockedNotice.TextAlign = ContentAlignment.MiddleRight;
        lockedNotice.Text = "Stop streaming to edit";
        basic.Controls.Add(lockedNotice);
        overview.Controls.AddRange(new Control[]{layoutCard,basic,performance,summary});
        advanced.Controls.AddRange(new Control[]{video,streaming,input,audio,startup,tabletPower,connection});
        dashboard.Controls.AddRange(new Control[]{overview,advanced});
        viewport.Controls.AddRange(new Control[]{dashboard,rail});
        displayOnly.CheckedChanged += (_,_) => touchCheck.Enabled = displayOnly.Enabled && !displayOnly.Checked;
        audioHint.Text = "If sound reaches the tablet before the picture, increase the delay. The tablet’s volume buttons still control playback.";
        audio.Controls.Add(audioHint);
        BuildSummary();

        logToggle.Click += (_,_) => ShowLog(!logToggle.Expanded);
        footer.Controls.AddRange(new Control[]{logToggle,logPreview});
        dark = AddCheck(footer,"Dark theme",0,0);
        ((DashboardCheck)dark).ThemeSwitch = true;
        dark.CheckedChanged += (_,_) => ChangeTheme();
        Controls.AddRange(new Control[]{header,navigation,viewport,footer});
        BuildLog();
        AddHelp();
        AutoScaleDimensions = new SizeF(96F,96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
        var area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(area.Width,D(600)),Math.Min(area.Height,D(480)));
        Size = new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
        InitializeViewport();
        InitializeMotion();
        SelectPage(Page.Overview);
    }

    void BuildFrameRates()
    {
        for (int i=0; i<rates.Length; i++)
        {
            int fps = (i+1)*30;
            var button = new DashboardButton(ButtonKind.Preset) {
                Text = fps.ToString(), AccessibleName = fps+" FPS", Font = new Font("Segoe UI Semibold",9)
            };
            button.Click += (_,_) => fpsBox.Value = fps;
            basic.Controls.Add(button);
            rates[i] = button;
        }
        void SyncRates()
        {
            foreach (var button in rates)
            {
                button.Enabled = fpsBox.Enabled;
                button.Selected = button.Text == fpsBox.Value.ToString();
            }
        }
        fpsBox.ValueChanged += (_,_) => SyncRates();
        fpsBox.EnabledChanged += (_,_) => SyncRates();
        SyncRates();
    }

    void BuildSummary()
    {
        string[] names = { "Capture", "Encoder", "Bitrate", "Tablet input", "Tablet audio" };
        for (int i=0;i<names.Length;i++)
        {
            var value = new Label { TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true };
            summaryValues[i] = value;
            AddLabel(summary,value,names[i]);
            summary.Controls.Add(value);
        }
        void UpdateSummary(object sender, EventArgs args)
        {
            summaryValues[0].Text = captureBox.SelectedIndex == 1 ? "GPU" : "Standard";
            summaryValues[1].Text = encoderBox.SelectedIndex < 0 ? "" : EncoderCodes[encoderBox.SelectedIndex];
            summaryValues[2].Text = $"{bitrateBox.Value/1000:0.###} Mbps";
            summaryValues[3].Text = displayOnly.Checked ? "Off" : touchCheck.Checked ? "Touch" : "Mouse";
            summaryValues[4].Text = sendAudio.Checked ? $"{audioVolume.Value}%" : "Off";
            summaryHint.Text = showFpsCheck.Checked
                ? "Live readings appear here when video starts."
                : "Turn on Live performance dashboard in Video & Encoding to see frame rates here.";
        }
        foreach (var c in new[]{displayOnly,touchCheck,sendAudio,showFpsCheck}) c.CheckedChanged += UpdateSummary;
        foreach (var c in new[]{encoderBox,captureBox}) c.SelectedIndexChanged += UpdateSummary;
        foreach (var c in new[]{bitrateBox,audioVolume}) c.ValueChanged += UpdateSummary;
        summary.Controls.Add(summaryHint);
        UpdateSummary(null,null);
        performance.AvailabilityChanged += available => summary.Visible = !available;
    }
    readonly Label summaryHint = Caption(), audioHint = Caption();

    void ShowLog(bool show)
    {
        if (logToggle.Expanded == show) return;
        logToggle.Expanded = show;
        logToggle.Invalidate();
        AnimateSection(logSection,show);
    }

    void UpdateMap()
    {
        map.SetDisplays(screens,monitorBox.SelectedIndex,style);
        var selected = screens?.ElementAtOrDefault(monitorBox.SelectedIndex);
        displayHint.Text = selected == null ? "" : !selected.Attached ? "Disconnected" :
            selected.Primary ? "Mirror main display" : "Extend desktop";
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
                case DashboardCard card:
                    card.Style = style;
                    card.BackColor = style.Canvas;
                    foreach (Control child in card.Controls) Apply(child);
                    break;
                case DashboardSlider slider: slider.Style = style; break;
                case PerformancePanel: break;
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
        Apply(this);
        foreach (var c in new[]{viewport,dashboard,overview,advanced,rail}) c.BackColor = style.Page;
        foreach (var c in new[]{logPreview,lockedNotice,displayHint,summaryHint,audioHint}) c.ForeColor = style.Muted;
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
                    var findings = setupResults.Where(x=>x.StartsWith("OK  ") || x.StartsWith("Check  "));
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
