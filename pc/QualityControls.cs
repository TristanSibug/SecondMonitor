using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    readonly ComboBox quality = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Quality" };
    bool applyingPreset;

    void BuildQualityControls(Panel basic)
    {
        AddLabel(basic, "Quality:", 110);
        quality.SetBounds(250,106,294,24);
        quality.Items.AddRange(new[] { "Custom", "Low latency", "Balanced", "High quality" });
        quality.SelectedIndex = 0;
        basic.Controls.Add(quality);
        optionHelp.SetToolTip(quality, "Tests video capture and encoding locally. Resolution changes when you start or apply.");
    }

    // Subscribe after both the basic and advanced controls have been created
    // and saved preferences loaded. Initialization must not mark a preset Custom.
    void WireQualityEvents()
    {
        quality.SelectionChangeCommitted += async (_,_) => await ChooseQuality();
        foreach (var number in new[] { fpsBox, bitrateBox, gpuOutputBox, threadsBox })
            number.ValueChanged += MarkCustom;
        foreach (var list in new[] { encoderBox, captureBox, resolutionBox, monitorBox })
            list.SelectedIndexChanged += MarkCustom;
        adaptive.CheckedChanged += MarkCustom;
    }

    void MarkCustom(object sender, EventArgs args)
    {
        if (!loading && !applyingPreset) quality.SelectedIndex = 0;
    }

    async Task ChooseQuality()
    {
        var choice = (VideoPreset)quality.SelectedIndex;
        if (choice == VideoPreset.Custom || working || isRunningNow) return;
        var display = screens[monitorBox.SelectedIndex];
        var modes = resolutionBox.Items.OfType<ModeInfo>().ToArray();
        ReadControlsIntoSettings();
        var candidate = settings.Copy();
        working = true;
        quality.SelectedIndex = 0;
        settings.Preset = VideoPreset.Custom;
        advanced.Enabled = inputOptions.Enabled = resolutionBox.Enabled = applyResButton.Enabled = fpsBox.Enabled = false;
        UpdateMonitorControls();
        statusLabel.Text = "Testing video settings…";
        try
        {
            var token = appClosing.Token;
            var mode = await Task.Run(() =>
            {
                TabletInfo tablet = null;
                if (!display.Primary && choice == VideoPreset.HighQuality)
                {
                    try
                    {
                        tablet = TabletInfo.Read(args => CommandRunner.Run(ToolFinder.Find("adb"), args, 3000, token));
                    }
                    catch (InvalidOperationException) { /* No unique tablet. Keep the current display mode. */ }
                }
                var selected = VideoPresets.Apply(choice, candidate, modes, !display.Primary, tablet);
                int output = GpuOutput.Find(display.DeviceName, display.Bounds);
                bool ok = VideoPresets.SelectEncoder(candidate, output >= 0, trial =>
                {
                    token.ThrowIfCancellationRequested();
                    string args = StreamSession.BuildFfmpegArguments(trial, selected?.Width ?? display.Bounds.Width,
                        selected?.Height ?? display.Bounds.Height, output, probe:true);
                    return CommandRunner.Run(ToolFinder.Find("ffmpeg"), args, 5000, token).Success;
                });
                if (!ok) throw new InvalidOperationException("No encoder passed. Run Check setup and verify FFmpeg.");
                return selected;
            }, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (monitorBox.SelectedIndex < 0 || screens[monitorBox.SelectedIndex] != display)
                throw new InvalidOperationException("Display configuration changed. Please select the preset again.");

            applyingPreset = true;
            encoderBox.SelectedIndex = Array.IndexOf(EncoderCodes,candidate.Encoder);
            captureBox.SelectedIndex = candidate.GpuCapture ? 1 : 0;
            gpuOutputBox.Value = -1;
            fpsBox.Value = candidate.Fps;
            bitrateBox.Value = candidate.BitrateKbps;
            adaptive.Checked = candidate.AdaptiveRate;
            resolutionBox.SelectedItem = (object)mode ?? LeaveAsIs;
            quality.SelectedIndex = (int)choice;
            string size = mode == null ? "Current resolution" : $"{mode.Width} × {mode.Height}";
            statusLabel.Text = $"{size} • {candidate.BitrateKbps/1000} Mbps";
            AppendLog($"{quality.Text}: {statusLabel.Text}, 60 FPS, {captureBox.Text}, {candidate.Encoder}.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !appClosing.IsCancellationRequested)
            {
                statusLabel.Text = "Preset unavailable. Settings unchanged.";
                AppendLog(ex.Message);
                ShowLog(true);
            }
        }
        finally
        {
            applyingPreset = working = false;
            if (!IsDisposed && !appClosing.IsCancellationRequested) SetRunning(engine.HasActiveRun);
        }
    }
}
