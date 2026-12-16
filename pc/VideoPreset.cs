using System;
using System.Collections.Generic;

enum VideoPreset { Custom, LowLatency, Balanced, HighQuality }

static class VideoPresets
{
    public static VideoPreset Parse(string value) => Enum.TryParse(value, out VideoPreset preset)
        && Enum.IsDefined(preset) ? preset : VideoPreset.Custom;

    // Set only video controls. The user owns input, startup and fallback preferences.
    public static ModeInfo Apply(VideoPreset choice, AppSettings options,
        IEnumerable<ModeInfo> modes, bool secondary, TabletInfo tablet)
    {
        if (choice == VideoPreset.Custom) return null;
        options.Preset = choice;
        options.Fps = 60;
        options.GpuOutputIndex = -1;
        options.BitrateKbps = choice switch
        {
            VideoPreset.LowLatency => 5000,
            VideoPreset.Balanced => 12000,
            VideoPreset.HighQuality => 25000,
            _ => throw new ArgumentOutOfRangeException(nameof(choice))
        };
        if (choice == VideoPreset.HighQuality) options.AdaptiveRate = false;
        var target = choice switch
        {
            VideoPreset.LowLatency => new TabletInfo { Width = 1280, Height = 720 },
            VideoPreset.Balanced => new TabletInfo { Width = 1920, Height = 1080 },
            _ => tablet
        };
        if (tablet != null && tablet.Width > 0 && tablet.Height > 0 && choice != VideoPreset.HighQuality)
        {
            double scale = Math.Min(1.0,(double)target.Width/Math.Max(tablet.Width,tablet.Height));
            target.Width = (int)Math.Round(tablet.Width*scale);
            target.Height = (int)Math.Round(tablet.Height*scale);
        }
        ModeInfo mode = secondary ? target?.BestMode(modes, options.Fps) : null;
        options.Resolution = mode?.Key ?? "";
        return mode;
    }

    // Try a working capture/encoder pair before committing any changes to the UI.
    public static bool SelectEncoder(AppSettings candidate, bool gpuAvailable,
        Func<AppSettings,bool> probe)
    {
        foreach (bool gpu in gpuAvailable ? new[] { true,false } : new[] { false })
        foreach (string codec in new[] { "h264_nvenc", "h264_qsv", "h264_amf", "libx264" })
        {
            var trial = candidate.Copy();
            trial.GpuCapture = gpu;
            trial.Encoder = codec;
            if (!probe(trial)) continue;
            candidate.GpuCapture = gpu;
            candidate.Encoder = codec;
            return true;
        }
        return false;
    }
}
