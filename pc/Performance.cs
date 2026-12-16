using System;
using System.Diagnostics;
using System.Threading;

readonly record struct DecoderReport(int Width, int Height, int Limit, int Rendered, int Dropped, int? Presented = null)
{
    public static bool Parse(string line, out DecoderReport report)
    {
        report = default;
        string[] parts = line.Split(' ');
        if (parts.Length != 7 || parts[0] != "CAP" || parts[1] != "1") return false;
        Span<int> values = stackalloc int[5];
        for (int i=0; i<5; i++)
            if (!int.TryParse(parts[i+2], out values[i]) || values[i] < 0 || values[i] > 8192) return false;
        if (values[0] == 0 || values[1] == 0 || values[2] > 240 || values[3] > 240) return false;
        report = new(values[0],values[1],values[2],values[3],values[4]);
        return true;
    }

    // Older APKs report rounded FPS and drops for approximately three seconds.
    public double? SkipFraction
    {
        get
        {
            int total = (Presented ?? Rendered*3) + Dropped;
            return total > 0 ? (double)Dropped/total : null;
        }
    }

    public bool FallingBehind(int target) => SkipFraction >= .05 || Rendered < target*.90;

    public int Recommended(int target)
    {
        int fps = Limit > 0 ? Math.Min(target,Limit) : target;
        if (Rendered > 0 && FallingBehind(fps))
            fps = Math.Min(fps,(int)(Rendered*0.95));
        return Math.Clamp(fps,10,120);
    }
}

readonly record struct EncoderSample(string Encoder, double Fps, double FirstFrameMs)
{
    public override string ToString() => $"{Encoder}   {Fps:F1} FPS   •   first frame {FirstFrameMs:F0} ms";

    public static EncoderSample? Measure(AppSettings trial, int width, int height, CancellationToken token)
    {
        // Use the streaming encoder options and moving synthetic input. No desktop pixels leave the PC.
        const int count = 120;
        string args = $"-hide_banner -nostdin -loglevel error -stats_period 0.01 -progress pipe:1 -f lavfi -i testsrc2=size={width}x{height}:rate={trial.Fps} " +
            EncoderOptions(trial) + $" -g {trial.Fps} -bf 0 -frames:v {count} -f null -";
        var result = CommandRunner.Run(ToolFinder.Find("ffmpeg"),args,15000,token,measureProgress:true);
        if (!result.Success || result.FirstFrameMs <= 0 || !result.Output.Contains("progress=end") ||
            !result.Output.Contains($"frame={count}\n")) return null;
        return new EncoderSample(trial.Encoder,count*1000.0/result.DurationMs,result.FirstFrameMs);
    }

    public static string EncoderOptions(AppSettings settings)
    {
        string encoderName = settings.Encoder;
        string encoder;
        if (encoderName == "libx264")
        {
            // ultrafast + zerolatency = least possible delay. "main" profile = old tablets understand it.
            encoder = "-c:v libx264 -preset ultrafast -tune zerolatency -profile:v main -pix_fmt yuv420p";

            // Limit how many CPU threads the encoder uses (so your game keeps the rest)
            if (settings.EncoderThreads > 0)
            {
                encoder += " -threads " + settings.EncoderThreads;
            }
        }
        else if (encoderName == "h264_nvenc")
        {
            encoder = "-c:v h264_nvenc -preset p1 -tune ll -rc cbr -zerolatency 1 -profile:v main";
        }
        else if (encoderName == "h264_qsv")
        {
            encoder = "-c:v h264_qsv -preset veryfast -async_depth 1 -profile:v main";
        }
        else if (encoderName == "h264_amf")
        {
            // -usage lowlatency = "send each picture out as fast as possible"
            // -quality speed    = pick speed over compression
            encoder = "-c:v h264_amf -usage lowlatency -quality speed -profile:v main";

            // nv12 is the pixel layout AMD likes
            encoder += " -pix_fmt nv12";
        }
        else
        {
            encoder = "-c:v " + encoderName; // some other encoder name
        }

        string rate = " -b:v " + settings.BitrateKbps + "k -maxrate " + settings.BitrateKbps
            + "k -bufsize " + (settings.BitrateKbps / 2) + "k";

        return encoder + rate;
    }
}
