using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly ToolStripMenuItem devicesMenu = new("Choose tablet");
    string[] devices = Array.Empty<string>();
    Dictionary<string,string> deviceModels = new();
    TabletInfo tablet;
    long nextInfo;
    string matchedSerial;
    bool polling, requireDetach;
    CommandResult lastSeen;
    string adbFailure, lastServerNotice;
    readonly UsbDiscovery usb = new();
    long nextPoll;
    CheckBox reconnect;
    readonly ToolTip notification = new() { ShowAlways = true };

    void Notify(string text)
    {
        if (Visible) notification.Show(text, this, LogicalToDeviceUnits(24),
            Math.Max(0, ClientSize.Height-LogicalToDeviceUnits(54)), 2200);
    }

    bool SaveSettings(bool interactive, bool notify = true, string profile = null, AppSettings data = null)
    {
        data ??= settings;
        while (!(profile == null ? data.Save() : data.Save(profile)))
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
        var rowPadding = new Padding(12);
        void AddActions(ToolStripDropDown target, params string[] actions)
        {
            foreach (string action in actions)
                target.Items.Add(action,null,async (_,_) => await ToolAction(action));
            DashboardMenu.Shape(target);
            target.ShowItemToolTips = true;
            target.Padding = new Padding(4,6,4,6);
            foreach (var item in target.Items.OfType<ToolStripMenuItem>())
                item.Padding = rowPadding;
            AddMenuHints(target);
            target.Opening += (_,_) => UpdateToolItems(target);
        }
        void AddGroup(string name, params string[] actions)
        {
            var group = new ToolStripMenuItem(name) { Padding = rowPadding };
            menu.Items.Add(group);
            var flyout = (ToolStripDropDownMenu)group.DropDown;
            flyout.ShowImageMargin = false;
            AddActions(flyout,actions);
        }

        menu.Items.Add(devicesMenu);
        var choicesMenu = (ToolStripDropDownMenu)devicesMenu.DropDown;
        choicesMenu.ShowImageMargin = false;
        choicesMenu.ShowCheckMargin = true;
        choicesMenu.Padding = new Padding(4,6,4,6);
        DashboardMenu.Shape(choicesMenu);
        AddActions(menu,"Identify tablet","Match tablet resolution","Install bundled APK…");
        menu.Items.Add(new ToolStripSeparator { Margin = new Padding(8,0,8,0) });
        AddGroup("Touch tools","Test Windows touch","Calibrate touch…","Reset touch calibration…");
        AddGroup("Device profiles","Save device profile","Load device profile","Manage profiles…");
        AddGroup("Tests and diagnostics","Streaming benchmark…","Test live stream (15 s)…","Stream details…","Export diagnostics…");
        AddGroup("Settings","Save settings","Export settings…","Import settings…","Restore defaults…");

        menu.Opening += (_,_) => {
            while (devicesMenu.DropDownItems.Count != 0) devicesMenu.DropDownItems[0].Dispose();
            var choices = devices.Append(settings.TabletSerial).Where(x => x != "").Distinct().ToArray();
            foreach (string serial in choices.Prepend(""))
            {
                deviceModels.TryGetValue(serial, out string model);
                if (tablet?.Serial == serial && tablet.Model != "") model = tablet.Model;
                if (serial == settings.TabletSerial && string.IsNullOrEmpty(model)) model = settings.TabletModel;
                string label = TabletInfo.MenuLabel(serial, model, choices, devices.Contains(serial));
                var entry = new ToolStripMenuItem(label.Replace("&", "&&")) {
                    Checked = settings.TabletSerial == serial, Padding = rowPadding
                };
                entry.Click += (_,_) => {
                    if (isRunningNow || working) return;
                    settings.TabletSerial = serial;
                    settings.TabletModel = serial == "" ? "" : model ?? "";
                    matchedSerial = null;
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
        };
        Disposed += (_,_) => notification.Dispose();
    }

    void AddMenuHints(ToolStripDropDown menu)
    {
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
    }

    void UpdateToolItems(ToolStripDropDown menu)
    {
        if (menu != tools.ContextMenuStrip) menu.Renderer = tools.ContextMenuStrip.Renderer;
        foreach (ToolStripItem item in menu.Items)
        {
            // A flyout can contain both live and stopped actions. Check each command separately.
            if (item is not ToolStripMenuItem command || (command != devicesMenu && command.HasDropDownItems)) continue;
            string reason = item.Text switch {
                _ when working || checkingSetup || changingMonitor || stopping => "Wait for the current operation to finish.",
                "Export diagnostics…" => "",
                "Stream details…" => performance.Details.Length > 0 ? "" :
                    "Enable Live performance dashboard and wait for stream data.",
                "Test live stream (15 s)…" => Live?.Playing != true ? "Start a stream and wait for video." :
                    Live?.Trial != null ? "A live benchmark is already running." : "",
                "Test Windows touch" or "Calibrate touch…" or "Reset touch calibration…" => Live?.Playing != true || displayOnly.Checked ?
                    "Start streaming with input enabled and wait for video." : "",
                _ when isRunningNow => "Stop streaming to change settings.",
                "Save settings" or "Export settings…" or "Import settings…" or "Manage profiles…" or "Restore defaults…" or "Choose tablet" => "",
                "Streaming benchmark…" => startButton.Enabled ? "" : startButton.AccessibleDescription,
                _ when adbFailure != null => adbFailure,
                _ when tablet == null => "Connect and authorize a tablet, then use Choose tablet.",
                "Match tablet resolution" when !resolutionBox.Enabled => "Select a connected secondary display.",
                "Load device profile" when !File.Exists(tablet.Profile) => "Save a profile for this tablet first.",
                "Install bundled APK…" when !File.Exists(Path.Combine(AppContext.BaseDirectory,"SecondMonitor.apk")) => "The bundled APK is missing from the program folder.",
                _ => ""
            };
            item.Enabled = reason == "";
            item.ToolTipText = reason;
            item.AccessibleDescription = reason;
        }
    }

    async void PollKnownTablet(object sender, EventArgs args)
    {
        if (polling || working || checkingSetup || changingMonitor || stopping ||
            Environment.TickCount64 < nextPoll || appClosing.IsCancellationRequested || ShutdownGuard.IsShuttingDown) return;
        polling = true;
        int generation = usb.Generation;
        bool authorizing = false;
        try
        {
            var token = appClosing.Token;
            string selected = settings.TabletSerial;
            CommandResult Adb(string cmd) => AdbDiscovery.Shared.Run(cmd, token, preferred: selected);
            var result = engine.CurrentSession != null ? usb.Latest : await Task.Run(() => Adb("devices -l"));
            if (result == null || result.Cancelled || generation != usb.Generation) return;
            if (isRunningNow && result == lastSeen && Environment.TickCount64 < nextInfo) return;
            lastSeen = result;
            authorizing = result.Output.Contains("unauthorized") || result.Output.Contains("offline");
            if (token.IsCancellationRequested) return;
            if (!result.Success)
            {
                matchedSerial = null;
                lastDecoder = null;
                devices = Array.Empty<string>();
                deviceModels.Clear();
                UpdateMonitorControls();
                tablet = null;
                string status = AdbDiscovery.Status(result);
                string detail = AdbDiscovery.Failure(result);
                if (adbFailure != status) AppendLog(detail);
                adbFailure = tabletLabel.Text = status;
                optionHelp.SetToolTip(tabletLabel,detail);
                return;
            }
            if (adbFailure != null) AppendLog("ADB is responding again.");
            adbFailure = null;
            string notice = AdbDiscovery.Shared.ServerNotice;
            if (notice != "" && lastServerNotice != notice) AppendLog(notice);
            if (notice == "" && !string.IsNullOrEmpty(lastServerNotice)) AppendLog("Switched back to the default ADB server.");
            lastServerNotice = notice;
            deviceModels = TabletInfo.DeviceModels(result.Output);
            var detected = deviceModels.Keys.ToArray();
            if (deviceModels.TryGetValue(settings.TabletSerial, out string model) && model != "")
                settings.TabletModel = model;
            if (!devices.SequenceEqual(detected))
            {
                devices = detected;
                UpdateMonitorControls();
            }
            string Preferred() => engine.ActiveTablet ?? settings.TabletSerial;
            string serial = TabletInfo.Select(devices,Preferred());
            if (serial == null)
            {
                matchedSerial = null;
                lastDecoder = null;
                if (devices.Length == 0 || (Preferred() != "" && !devices.Contains(Preferred()))) requireDetach = false;
                tablet = null;
                optionHelp.SetToolTip(tabletLabel,"");
                tabletLabel.Text = devices.Length == 0 && result.Output.Contains("unauthorized") ? "Unlock tablet and allow USB debugging" :
                    Preferred() != "" ? "Selected tablet offline • reconnect USB" :
                    devices.Length > 1 ? "Multiple tablets • choose one in tools" :
                    authorizing ? "Tablet offline • reconnect USB" : "No tablet connected";
                return;
            }
            if (tablet?.Serial != serial || Environment.TickCount64 >= nextInfo)
            {
                var info = await Task.Run(() => TabletInfo.Inspect(Adb,serial));
                if (token.IsCancellationRequested || generation != usb.Generation || working || TabletInfo.Select(devices,Preferred()) != serial) return;
                ShowTablet(info);
                nextInfo = Environment.TickCount64 + 15000;
            }
            int index = monitorBox.SelectedIndex;
            if (working || stopping || changingMonitor || checkingSetup || index < 0 ||
                screens[index].Primary || !screens[index].Attached) return;
            var display = screens[index];
            bool start = !requireDetach && knownTablet.Checked && startButton.Enabled &&
                !isRunningNow && File.Exists(tablet.Profile);
            if (start)
            {
                var profile = AppSettings.Load(tablet.Profile);
                start = !string.IsNullOrEmpty(profile.MonitorIdentity) && display.Identity == profile.MonitorIdentity;
                if (start) ApplyProfile(profile);
            }
            if (matchResolution.Checked && matchedSerial != serial && tablet.Width > 0)
            {
                var mode = tablet.BestMode(resolutionBox.Items.OfType<ModeInfo>(),(int)fpsBox.Value);
                matchedSerial = serial;
                if (mode != null && (mode.Width < mode.Height) == (tablet.Width < tablet.Height))
                {
                    resolutionBox.SelectedItem = mode;
                    if (DisplayModes.GetCurrent(display.DeviceName)?.Key != mode.Key &&
                        !await ApplySelectedResolution(serial)) return;
                }
                else AppendLog("No display mode matches the tablet orientation. Check Windows display settings.");
            }
            if (start && !token.IsCancellationRequested && startButton.Enabled && !requireDetach &&
                monitorBox.SelectedIndex >= 0 && screens[monitorBox.SelectedIndex].Identity == display.Identity)
                TryStart(false);
        }
        catch (Exception ex) { if (!IsDisposed) AppendLog("Tablet check failed: "+ex.Message); }
        finally
        {
            if (generation == usb.Generation)
                nextPoll = Environment.TickCount64 + (isRunningNow ? 450 :
                    usb.Delay(Environment.TickCount64,tablet != null,authorizing));
            polling = false;
        }
    }

    void ShowTablet(TabletInfo info)
    {
        tablet = info;
        if (settings.TabletSerial == info.Serial && info.Model != "") settings.TabletModel = info.Model;
        string warning = TabletInfo.Warning(info.Version);
        tabletLabel.Text = (warning == "" ? "" : warning+" • ")+info.Model+" • Android "+info.Android+
            " • "+info.Width+" × "+info.Height+" • APK "+(info.Version == "" ? "unknown" : info.Version);
        optionHelp.SetToolTip(tabletLabel,tabletLabel.Text);
    }

    LiveStream Live => (engine.CurrentSession as StreamSession)?.Live;

    void ResetCalibration()
    {
        var live = Live;
        if (live?.CalibrationPath == null || !live.Playing || displayOnly.Checked) return;
        if (MessageBox.Show(this,$"Clear the touch offset for this tablet at {live.Bounds.Width} × {live.Bounds.Height}?",
            "Reset touch calibration",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes || Live != live || !live.Playing) return;
        // Explicit zero overrides any legacy global offsets.
        var neutral = new TouchCorrection(0,0);
        neutral.Save(live.CalibrationPath);
        live.Correction = neutral;
        Notify("Touch calibration reset");
    }

    void Calibrate()
    {
        var live = Live;
        if (live?.CalibrationPath == null || !live.Playing)
        {
            Notify("Wait for video on an authorized tablet.");
            return;
        }
        using var guide = new CalibrationWindow(live.Bounds,() => Live == live && live.Playing);
        live.RawTap = point => RunOnUi(() => guide.Tap(point));
        try
        {
            if (guide.ShowDialog(this) != DialogResult.OK || Live != live) return;
        }
        finally { live.RawTap = null; }
        if (guide.Result is not Point correction)
        {
            MessageBox.Show(this,"Taps were inconsistent. Try again with the tablet in its usual orientation. The previous calibration is unchanged.");
            return;
        }
        if (MessageBox.Show(this,$"Apply a correction of {correction.X} px horizontally and {correction.Y} px vertically for this tablet at {live.Bounds.Width} × {live.Bounds.Height}?",
            "Save touch calibration", MessageBoxButtons.YesNo) != DialogResult.Yes || Live != live) return;
        var value = new TouchCorrection(correction.X,correction.Y);
        value.Save(live.CalibrationPath);
        live.Correction = value;
        Notify("Touch calibrated");
    }
}
