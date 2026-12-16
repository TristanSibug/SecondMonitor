using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MainForm
{
    (string serial, DecoderReport report)? lastDecoder;

    long decoderAt;

    async Task BenchmarkLive()
    {
        var live = Live;
        if (live == null || !live.Playing || live.Trial != null) return;
        var trial = new LiveTrial();
        live.Trial = trial;
        try
        {
            Notify("Measuring for 15 seconds. Keep the desktop moving.");
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(1000,appClosing.Token);
                if (Live != live || !live.Playing)
                {
                    Notify("Stream changed. Benchmark discarded.");
                    return;
                }
            }
            live.Trial = null;
            string summary = trial.Summary(live.Bounds.Size);
            AppendLog(summary);
            MessageBox.Show(this,summary,"Live stream benchmark");
        }
        catch (OperationCanceledException) { }
        finally { live.Trial = null; }
    }

    void DecoderUpdate(string serial, DecoderReport report)
    {
        if (!isRunningNow || string.IsNullOrEmpty(serial)) return;
        decoderAt = Environment.TickCount64;
        if (lastDecoder == (serial,report)) return;
        bool first = lastDecoder?.serial != serial;
        lastDecoder = (serial,report);
        int fps = report.Recommended((int)fpsBox.Value);
        if (first || fps < fpsBox.Value)
        {
            string detail = $"Tablet decoder • {report.Width} × {report.Height} • {report.Rendered} FPS rendered • {report.Dropped} skipped • try {fps} FPS";
            if (first) AppendLog(detail);
            if (tablet?.Serial == serial)
            {
                optionHelp.SetToolTip(tabletLabel,tabletLabel.Text+"\n"+detail);
                if (first && fps < fpsBox.Value) Notify($"Tablet recommendation • {fps} FPS");
            }
        }
    }

    async Task Benchmark()
    {
        int index = monitorBox.SelectedIndex;
        if (index < 0 || !screens[index].Attached) return;
        var display = screens[index];
        ReadControlsIntoSettings();
        var trial = settings.Copy();
        int generation = usb.Generation;
        string initialMode = DisplayModes.GetCurrent(display.DeviceName)?.Key;
        var token = appClosing.Token;
        SetAdvancedEnabled(false);
        fpsBox.Enabled = resolutionBox.Enabled = applyResButton.Enabled = false;
        var samples = new List<EncoderSample>();
        string previous = statusLabel.Text;
        TabletInfo InspectTablet()
        {
            CommandResult Adb(string args) => CommandRunner.Run(ToolFinder.Find("adb"),args,3000,token);
            var result = Adb("devices");
            token.ThrowIfCancellationRequested();
            var detected = TabletInfo.Devices(result.Output);
            string serial = result.Success ? TabletInfo.Select(detected,trial.TabletSerial) : null;
            if (serial == null && (tablet != null || detected.Length > 0 || trial.TabletSerial != ""))
                throw new InvalidOperationException("Reconnect the selected tablet or choose Automatic for a local benchmark.");
            return serial == null ? null : TabletInfo.Inspect(Adb,serial);
        }
        void CheckSelection()
        {
            token.ThrowIfCancellationRequested();
            if (generation != usb.Generation || monitorBox.SelectedIndex != index ||
                screens[index] != display || engine.HasActiveRun)
                throw new InvalidOperationException("USB or display changed. Run the benchmark again.");
        }
        try
        {
            statusLabel.Text = "Checking tablet…";
            var device = await Task.Run(InspectTablet,token);
            CheckSelection();
            var mode = display.Primary ? null : device?.BestMode(resolutionBox.Items.OfType<ModeInfo>(),trial.Fps)
                ?? resolutionBox.SelectedItem as ModeInfo;
            int width = mode?.Width ?? display.Bounds.Width;
            int height = mode?.Height ?? display.Bounds.Height;
            async Task ValidateTarget()
            {
                CheckSelection();
                var current = await Task.Run(InspectTablet,token);
                CheckSelection();
                if (device?.Serial != current?.Serial || device?.Width != current?.Width || device?.Height != current?.Height ||
                    !monitorConfiguration.List().Any(d => d.Attached && d.Primary == display.Primary &&
                        d.Identity == display.Identity && d.DeviceName == display.DeviceName &&
                        d.TargetKey == display.TargetKey && d.Bounds == display.Bounds) ||
                    DisplayModes.GetCurrent(display.DeviceName)?.Key != initialMode ||
                    mode != null && !DisplayModes.List(display.DeviceName).Any(m => m.Key == mode.Key))
                    throw new InvalidOperationException("Tablet or display changed. Run the benchmark again.");
            }
            foreach (string codec in EncoderCodes)
            {
                statusLabel.Text = $"Testing {codec}…";
                trial.Encoder = codec;
                var sample = await Task.Run(() => EncoderSample.Measure(trial,width,height,token));
                CheckSelection();
                if (sample.HasValue) samples.Add(sample.Value);
                AppendLog(sample?.ToString() ?? codec+" unavailable or timed out");
            }
            if (samples.Count == 0) throw new InvalidOperationException("No encoder passed. Run Check setup and verify FFmpeg.");
            await ValidateTarget();
            int target = Math.Min(trial.Fps,mode?.Hz is >= 10 ? mode.Hz : trial.Fps);
            bool measured = Environment.TickCount64-decoderAt <= 30000 &&
                lastDecoder is { } known && known.serial == device?.Serial &&
                known.report.Width == width && known.report.Height == height;
            if (measured) target = lastDecoder.Value.report.Recommended(target);
            // Keep headroom for desktop capture. Favor fast startup among encoders that meet the target.
            var best = samples.OrderByDescending(x => Math.Min(target,x.Fps*0.8)).ThenBy(x => x.FirstFrameMs).First();
            int fps = Math.Clamp((int)(best.Fps*0.8),10,target);
            string summary = $"Local moving video • {width} × {height} • 120 frames each\n"+
                string.Join("\n",samples)+"\n\nFirst frame includes FFmpeg startup. "+
                (measured ? "Includes recent tablet feedback." : "USB and tablet latency are excluded.")+
                $"\n\nUse {best.Encoder} at {fps} FPS with this resolution?";
            if (MessageBox.Show(this,summary,"Streaming benchmark",MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await ValidateTarget();
            if (measured && Environment.TickCount64-decoderAt > 30000)
                throw new InvalidOperationException("Tablet feedback expired. Run the benchmark again.");
            encoderBox.SelectedIndex = Array.IndexOf(EncoderCodes,best.Encoder);
            fpsBox.Value = fps;
            if (mode != null) resolutionBox.SelectedItem = mode;
            Notify("Recommendation applied");
        }
        finally
        {
            if (!IsDisposed) { statusLabel.Text = previous; SetRunning(engine.HasActiveRun); }
        }
    }
}
