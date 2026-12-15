using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly ToolStripMenuItem devicesMenu = new("Choose tablet");
    string[] devices = Array.Empty<string>();
    TabletInfo tablet;
    long nextInfo;
    bool polling, requireDetach;
    long nextPoll;
    CheckBox reconnect;
    readonly ToolTip notification = new() { ShowAlways = true };

    void Notify(string text)
    {
        if (Visible) notification.Show(text, this, LogicalToDeviceUnits(24),
            Math.Max(0, ClientSize.Height-LogicalToDeviceUnits(54)), 2200);
    }

    bool SaveSettings(bool interactive, bool notify = true, string profile = null)
    {
        while (!(profile == null ? settings.Save() : settings.Save(profile)))
        {
            const string error = "Could not save settings. Check free space and write access to AppData\\Roaming\\SecondMonitor. Your changes are still in memory.";
            AppendLog(error);
            if (!interactive || MessageBox.Show(this,error,"Save failed",MessageBoxButtons.RetryCancel,
                MessageBoxIcon.Warning) != DialogResult.Retry) return false;
        }
        if (interactive && notify) Notify(profile == null ? "Settings saved" : "Tablet profile saved");
        return true;
    }

    void BuildMenu()
    {
        var menu = tools.ContextMenuStrip;
        menu.ShowItemToolTips = true;
        menu.Padding = new Padding(4,6,4,6);
        menu.Items.Add(devicesMenu);
        foreach (string action in new[] { "Identify tablet", "Match tablet resolution", "Test Windows touch", "Calibrate touch…",
            "-", "Save device profile", "Load device profile", "-", "Streaming benchmark…", "Install bundled APK…",
            "Export diagnostics…", "-", "Save settings", "Restore defaults…" })
        {
            if (action == "-") menu.Items.Add(new ToolStripSeparator { Margin = new Padding(8,4,8,4) });
            else menu.Items.Add(action,null,async (_,_) => await ToolAction(action));
        }
        foreach (ToolStripItem item in menu.Items)
            if (item is ToolStripMenuItem) item.Padding = new Padding(12,8,12,8);
        string shownReason = "";
        menu.MouseMove += (_,e) => {
            var hover = menu.GetItemAt(e.Location);
            string reason = hover?.Enabled == false ? hover.AccessibleDescription ?? "" : "";
            if (shownReason == reason) return;
            shownReason = reason;
            if (reason == "") notification.Hide(menu);
            else notification.Show(reason,menu,e.X+10,e.Y+18,3500);
        };
        menu.Closed += (_,_) => { shownReason = ""; notification.Hide(menu); };
        menu.Opening += (_,_) => {
            while (devicesMenu.DropDownItems.Count != 0) devicesMenu.DropDownItems[0].Dispose();
            foreach (string serial in new[]{""}.Concat(devices.Append(settings.TabletSerial).Distinct().Where(x=>x!="")))
            {
                var entry = new ToolStripMenuItem(serial == "" ? "Automatic • one tablet only" :
                    serial + (devices.Contains(serial) ? "" : " (offline)")) {
                    Checked = settings.TabletSerial == serial, Padding = new Padding(8,6,8,6)
                };
                entry.Click += (_,_) => {
                    if (isRunningNow || working) return;
                    settings.TabletSerial = serial;
                    tablet = null;
                    tabletLabel.Text = "";
                    nextPoll = nextInfo = 0;
                    ReadControlsIntoSettings();
                    UpdateMonitorControls();
                    SaveSettings(true);
                };
                devicesMenu.DropDownItems.Add(entry);
            }
            devicesMenu.DropDown.Renderer = menu.Renderer;
            foreach (ToolStripItem item in menu.Items)
            {
                if (item is not ToolStripMenuItem) continue;
                string reason = item.Text switch {
                    _ when working || checkingSetup || changingMonitor || stopping => "Wait for the current operation to finish.",
                    "Export diagnostics…" => "",
                    "Test Windows touch" => !isRunningNow || displayOnly.Checked ? "Start streaming with input enabled." : "",
                    _ when isRunningNow => "Stop streaming to change settings.",
                    "Calibrate touch…" or "Save settings" or "Restore defaults…" or "Choose tablet" => "",
                    "Streaming benchmark…" => !startButton.Enabled ? "Connect a display first." : "",
                    _ when tablet == null => "Connect and authorize a tablet, then choose it above.",
                    "Match tablet resolution" when !resolutionBox.Enabled => "Select a connected secondary display.",
                    "Load device profile" when !File.Exists(tablet.Profile) => "Save a profile for this tablet first.",
                    "Install bundled APK…" when !File.Exists(Path.Combine(AppContext.BaseDirectory,"SecondMonitor.apk")) => "The bundled APK is missing from the program folder.",
                    _ => ""
                };
                item.Enabled = reason == "";
                item.ToolTipText = reason;
                item.AccessibleDescription = reason;
            }
        };
        Disposed += (_,_) => notification.Dispose();
    }

    async void PollKnownTablet(object sender, EventArgs args)
    {
        if (polling || working || checkingSetup || changingMonitor || stopping ||
            Environment.TickCount64 < nextPoll || appClosing.IsCancellationRequested || ShutdownGuard.IsShuttingDown) return;
        polling = true;
        try
        {
            var token = appClosing.Token;
            CommandResult Adb(string cmd) => CommandRunner.Run(ToolFinder.Find("adb"),cmd,3000,token);
            var result = await Task.Run(() => Adb("devices"));
            if (token.IsCancellationRequested) return;
            if (!result.Success)
            {
                tabletLabel.Text = "ADB unavailable • run Check setup";
                tablet = null;
                return;
            }
            var detected = TabletInfo.Devices(result.Output);
            if (!devices.SequenceEqual(detected))
            {
                devices = detected;
                UpdateMonitorControls();
            }
            string Preferred() => engine.ActiveTablet ?? settings.TabletSerial;
            string serial = TabletInfo.Select(devices,Preferred());
            if (serial == null)
            {
                if (devices.Length == 0 || (Preferred() != "" && !devices.Contains(Preferred()))) requireDetach = false;
                tablet = null;
                optionHelp.SetToolTip(tabletLabel,"");
                tabletLabel.Text = Preferred() != "" ? "Selected tablet offline • reconnect USB" :
                    devices.Length > 1 ? "Multiple tablets • choose one in tools" :
                    result.Output.Contains("unauthorized") ? "Unlock tablet and allow USB debugging" : "No tablet connected";
                return;
            }
            if (tablet?.Serial != serial || Environment.TickCount64 >= nextInfo)
            {
                var info = await Task.Run(() => TabletInfo.Inspect(Adb,serial));
                if (token.IsCancellationRequested || working || TabletInfo.Select(devices,Preferred()) != serial) return;
                ShowTablet(info);
                nextInfo = Environment.TickCount64 + 15000;
            }
            if (requireDetach || !knownTablet.Checked || !startButton.Enabled || isRunningNow || !File.Exists(tablet.Profile)) return;
            var profile = AppSettings.Load(tablet.Profile);
            int index = monitorBox.SelectedIndex;
            if (index < 0 || screens[index].Primary || string.IsNullOrEmpty(profile.MonitorIdentity) ||
                screens[index].Identity != profile.MonitorIdentity) return;
            ApplyProfile(profile);
            TryStart(false);
        }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Tablet check failed: "+ex.Message); }
        finally
        {
            nextPoll = Environment.TickCount64 + (isRunningNow ? 2400 : 750);
            polling = false;
        }
    }

    void ShowTablet(TabletInfo info)
    {
        tablet = info;
        string warning = TabletInfo.Warning(info.Version);
        tabletLabel.Text = (warning == "" ? "" : warning+" • ")+info.Model+" • Android "+info.Android+
            " • "+info.Width+" × "+info.Height+" • APK "+(info.Version == "" ? "unknown" : info.Version);
        optionHelp.SetToolTip(tabletLabel,tabletLabel.Text);
    }

    void Calibrate()
    {
        using var dialog = new Form { Text = "Touch calibration", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(390,200), Font = Font, BackColor = style.Canvas, ForeColor = style.Ink };
        dialog.Controls.Add(new Label { Bounds = new Rectangle(16,12,358,60),
            Text = "Adjust in Windows display pixels. Positive moves right or down. Start streaming and use Test Windows touch to verify." });
        NumericUpDown Offset(string label, int y, int value)
        {
            dialog.Controls.Add(new Label { Text = label, Bounds = new Rectangle(16,y,190,28) });
            var field = new NumericUpDown { Minimum = -200, Maximum = 200, Value = value,
                Bounds = new Rectangle(218,y,150,28), BackColor = style.Surface, ForeColor = style.Ink };
            dialog.Controls.Add(field);
            return field;
        }
        var x = Offset("Horizontal offset",76,settings.OffsetX);
        var y = Offset("Vertical offset",110,settings.OffsetY);
        var save = new Button { Text = "Save", DialogResult = DialogResult.OK, Bounds = new Rectangle(258,154,110,34) };
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        dialog.AutoScaleDimensions = new SizeF(96,96);
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        settings.OffsetX = (int)x.Value;
        settings.OffsetY = (int)y.Value;
        ReadControlsIntoSettings();
        SaveSettings(true);
    }
}
