using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MainForm
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int bytes);

    void ApplyTitleBar()
    {
        if (!IsHandleCreated || !OperatingSystem.IsWindowsVersionAtLeast(10,0,17763)) return;
        int value = dark?.Checked == true ? 1 : 0;
        if (DwmSetWindowAttribute(Handle,20,ref value,4) != 0)
            DwmSetWindowAttribute(Handle,19,ref value,4);
    }

    readonly Panel rail = new DashboardPanel { AccessibleName = "Scroll dashboard", Cursor = Cursors.Hand };
    int offset;
    void InitializeViewport()
    {
        Controls.Add(rail);
        rail.BringToFront();
        void LayoutPage()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int min = LogicalToDeviceUnits(544);
            int width = Math.Clamp(ClientSize.Width-LogicalToDeviceUnits(48),min,LogicalToDeviceUnits(800));
            // Retain native two-axis scrolling when the display cannot fit the form.
            bool narrow = ClientSize.Width < min + LogicalToDeviceUnits(18);
            if (narrow != AutoScroll)
            {
                AutoScrollPosition = Point.Empty;
                dashboard.Location = new Point(0,LogicalToDeviceUnits(18));
                AutoScroll = narrow;
                offset = 0;
            }
            dashboard.SuspendLayout();
            foreach (Control row in dashboard.Controls) row.Width = width;
            foreach (Control group in advanced.Controls.OfType<Panel>())
            {
                if (group.AccessibleRole != AccessibleRole.Grouping) continue;
                group.Width = width;
                foreach (var check in group.Controls.OfType<CheckBox>())
                {
                    int gap = LogicalToDeviceUnits(12);
                    check.Width = (width-gap)/2;
                    if (check.Left != 0) check.Left = check.Width+gap;
                }
            }
            dashboard.ResumeLayout(true);
            int track = LogicalToDeviceUnits(16);
            rail.SetBounds(ClientSize.Width-track,0,track,ClientSize.Height);
            if (narrow) { rail.Visible = false; return; }
            dashboard.Left = (ClientSize.Width-width)/2;
            SetOffset(offset);
        }
        SizeChanged += (_,_) => LayoutPage();
        DpiChanged += (_,_) => { FinishSections(); BeginInvoke(LayoutPage); };
        dashboard.SizeChanged += (_,_) => SetOffset(offset);
        LayoutPage();

        int Thumb() => Math.Min(rail.Height, Math.Max(LogicalToDeviceUnits(32),
            (int)((double)rail.Height*rail.Height/Math.Max(1,rail.Height+ScrollLimit))));
        int TopOfThumb() => (int)((double)offset*(rail.Height-Thumb())/Math.Max(1,ScrollLimit));
        rail.Paint += (_,e) => {
            int width = LogicalToDeviceUnits(rail.Capture || rail.ClientRectangle.Contains(rail.PointToClient(MousePosition)) ? 8 : 6);
            DashboardStyle.Round(e.Graphics,new Rectangle((rail.Width-width)/2,TopOfThumb(),width,Thumb()),
                width/2,rail.Capture ? style.Accent : style.Muted);
        };
        int drag = 0;
        void Seek(int y)
        {
            scrolling = false;
            SetOffset((int)((double)(y-drag)*ScrollLimit/Math.Max(1,rail.Height-Thumb())));
        }
        rail.MouseDown += (_,e) => {
            if (e.Button != MouseButtons.Left) return;
            drag = e.Y-TopOfThumb();
            if (drag < 0 || drag > Thumb()) drag = Thumb()/2;
            rail.Capture = true;
            Seek(e.Y);
        };
        rail.MouseMove += (_,e) => { if (rail.Capture && e.Button == MouseButtons.Left) Seek(e.Y); };
        rail.MouseUp += (_,_) => { rail.Capture = false; rail.Invalidate(); };
        rail.MouseEnter += (_,_) => rail.Invalidate();
        rail.MouseLeave += (_,_) => rail.Invalidate();

        void WatchTab(Control c)
        {
            c.Enter += (_,_) => {
                if (AutoScroll || !c.CanSelect || !c.TabStop) return;
                var bounds = RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                int pad = LogicalToDeviceUnits(10);
                if (bounds.Top < pad) ScrollBy(bounds.Top-pad,true);
                else if (bounds.Bottom > ClientSize.Height-pad) ScrollBy(bounds.Bottom-ClientSize.Height+pad,true);
            };
            foreach (Control child in c.Controls) WatchTab(child);
        }
        WatchTab(dashboard);
    }

    readonly Dictionary<Control,(int from,int full,bool open,long start)> sections = new();

    void AnimateSection(Control panel, bool open)
    {
        int full = sections.TryGetValue(panel,out var previous) ? previous.full : panel.Height;
        int from = panel.Visible ? panel.Height : 0;
        sections[panel] = (from,full,open,Environment.TickCount64);
        if (!CanAnimate()) { FinishSections(); return; }
        panel.Height = Math.Max(1,from);
        panel.Visible = true;
        motion.Start();
    }

    void FinishSections() => AdvanceSections(true);
    void AdvanceSections(bool finish = false)
    {
        if (sections.Count == 0) return;
        foreach (var (panel,state) in sections.ToArray())
        {
            double t = finish ? 1 : Math.Min(1,(Environment.TickCount64-state.start)/190.0);
            int end = state.open ? state.full : 0;
            if (t < 1)
                panel.Height = Math.Max(1,state.from+(int)Math.Round((end-state.from)*t*t*(3-2*t)));
            else
            {
                panel.Visible = state.open;
                panel.Height = state.full;
                sections.Remove(panel);
                if (state.open && panel == logSection && Visible) Reveal(panel);
            }
        }
    }

    // Disabled controls do not receive mouse events. Their parent does.
    string DisabledReason(Control field)
    {
        if (field is Button) return field.AccessibleDescription;
        if (isRunningNow) return "Stop streaming to change this setting.";
        if (working || stopping || checkingSetup || changingMonitor) return "Wait for the current operation to finish.";
        if (field == touchCheck && displayOnly.Checked) return "Turn off Display only to enable touch input.";
        if (field == resolutionBox) return "Select a connected secondary display to change resolution.";
        if (field == quality && devices.Length > 1 && settings.TabletSerial == "") return "Choose a tablet in Tablet and tools.";
        return "Select a connected display first.";
    }

    readonly HashSet<Control> explained = new();
    void ExplainDisabled(Control button,string reason)
    {
        if (button is Button) button.AccessibleDescription = button.Enabled ? "" : reason;
        var row = button.Parent;
        if (!explained.Add(row)) return;
        row.MouseMove += (_,e) => {
            var disabled = row.Controls.Cast<Control>().FirstOrDefault(c =>
                !c.Enabled && ((c.Visible && c.Bounds.Contains(e.Location)) || c is NumericUpDown));
            string tip = disabled == null ? "" : DisabledReason(disabled);
            if (optionHelp.GetToolTip(row) != tip) optionHelp.SetToolTip(row,tip);
        };
    }

    void AddHelp()
    {
        optionHelp.AutoPopDelay = 15000;
        void Help(Control field,string text)
        {
            ExplainDisabled(field,null);
            field.AccessibleDescription = text;
            optionHelp.SetToolTip(field,text);
            if (field is not CheckBox)
            {
                Control parent = field is NumericUpDown ? field.Parent.Parent : field.Parent;
                foreach (var label in parent.Controls.OfType<Label>())
                    if (label.Text == field.AccessibleName) optionHelp.SetToolTip(label,text);
            }
        }
        Help(monitorBox,"Choose a connected secondary display to extend Windows. The main display only mirrors.");
        Help(resolutionBox,"Keep the current mode unless the aspect ratio differs. Match tablet resolution reduces black bars.");
        Help(fpsBox,"Start at 60 FPS. Use 30 for slower tablets or lower CPU use.");
        Help(quality,"Try Balanced first. High quality uses more bandwidth. Presets test capture before applying.");
        Help(encoderBox,"Try the benchmark first. Hardware saves CPU, while libx264 works across GPUs.");
        Help(captureBox,"Standard is most compatible. GPU reduces copying but needs a supported DirectX output.");
        Help(bitrateBox,"Start at 8000 kbit/s. Raise for sharper motion or lower for unstable USB.");
        Help(threadsBox,"Try 2 for gaming. Automatic may improve encoding at the expense of game performance.");
        Help(gpuOutputBox,"Keep −1 for automatic selection. Override only if GPU capture shows the wrong screen.");
        Help(priorityCheck,"Leave on for gaming. Turn off if encoding falls behind under load.");
        Help(showFpsCheck,"Show PC and tablet FPS, capture and encoder timings, USB load and troubleshooting tips below the streaming controls.");
        Help(fallback,"Enable for unattended use. Repeated failures may switch capture or encoding to CPU for this run.");
        Help(adaptive,"For unstable USB. Sustained congestion lowers quality. Restarting the encoder can briefly pause video.");
        Help(displayOnly,"Enable for viewing only. Blocks all tablet input, including keyboard and pen.");
        Help(touchCheck,"Leave on for gestures and pressure. Turn off for mouse-only applications.");
        Help(keyboard,"Leave off unless you trust the tablet. Types external keyboard text into the active PC app. Also enable forwarding on the tablet.");
        Help(rightClick,"Enable in mouse mode for a right click after holding still for 600 ms. Delays normal clicks.");
        Help(runWithWindowsCheck,"Enable for daily use. Adds a Windows sign-in task and runs in the background.");
        Help(autoStartCheck,"Leave off to review settings first. When on, streaming starts on launch if the monitor is available.");
        Help(sendAudio,"Mirror all PC playback to the tablet. Requires an audio-capable APK. PC speakers stay active.");
        Help(audioVolume,"Adjust the level sent to the tablet. Android media volume also applies.");
        Help(audioDelay,"If audio arrives before video, delay it by 0–500 milliseconds.");
        Help(matchResolution,"When an authorized tablet connects, apply the closest supported resolution to the selected secondary display.");
        Help(reconnect,"Leave on to restore the saved monitor at launch. This can move windows even without streaming.");
        Help(startInTrayCheck,"Enable for unattended startup. Open the tray icon to see errors.");
        Help(closeToTrayCheck,"Enable to keep streaming after closing the window. Use Exit in the tray to quit.");
        Help(autoOpenCheck,"Leave on for automatic USB setup. The tablet may wake when connected.");
        Help(closeTabletCheck,"Enable to save battery on stop. Leave off for faster reconnection.");
        Help(knownTablet,"Enable only for a trusted tablet with a saved profile. Starts on connection if the secondary display matches.");
        Help(pauseAtDisplayTimeoutCheck,"Enable to save power when the PC display sleeps. Streaming briefly reconnects on wake.");
        Help(dark,"Use dark theme in low light. Light theme is easier to read in bright rooms.");
    }
}
