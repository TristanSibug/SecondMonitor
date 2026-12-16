using System;
using System.Diagnostics;

// Both stamps come from the capture thread. The pump observes the matching
// packet before it writes to USB. FFmpeg time includes pipe and queue delays.
readonly record struct CaptureStamp(long Start, long Captured);

struct FrameTiming
{
    long capture, encode;
    int count;

    public void Add(CaptureStamp stamp,long packetReady)
    {
        if (stamp.Start == 0 || stamp.Captured < stamp.Start || packetReady < stamp.Captured) return;
        capture += stamp.Captured - stamp.Start;
        encode += packetReady - stamp.Captured;
        count++;
    }

    double? Average(long ticks) => count == 0 ? null : ticks * 1000.0 / Stopwatch.Frequency / count;
    public double? CaptureMs => Average(capture);
    public double? EncoderMs => Average(encode);
}

sealed record TabletReading(DecoderReport Report,long At);

sealed record HealthSample(StreamSample Pc, double? CaptureMs, double? EncoderMs, TabletReading Tablet, long At)
{
    public double Fps => Pc.Frames / Pc.Seconds;
    public double Mbps => Pc.Bytes * 8 / Pc.Seconds / 1e6;
    public double WriteFraction => Pc.WriteMs / (1000 * Pc.Seconds);
    // Android reports about every three seconds. Allow one missed report.
    public DecoderReport? Decoder => Tablet != null && At - Tablet.At is >= 0 and <= 7000 ? Tablet.Report : null;
}

enum HealthState { Measuring, Stable, Usb, Tablet, Capture, Encoder, LowFps, Stalled }

sealed class StreamHealth
{
    public const int Capacity = 30;
    readonly HealthSample[] samples = new HealthSample[Capacity];
    int next;
    public int Count { get; private set; }
    public HealthSample Recent(int age) => age < 0 || age >= Count ? null :
        samples[(next + Capacity - age - 1) % Capacity];
    public HealthSample Latest => Recent(0);
    public HealthState State { get; private set; }
    public void Clear()
    {
        Array.Clear(samples);
        next = Count = 0;
        State = HealthState.Measuring;
    }

    public void Add(HealthSample sample)
    {
        if (State == HealthState.Stalled || (Latest != null && sample.At - Latest.At > 3500)) Clear();
        samples[next] = sample;
        next = (next+1) % Capacity;
        Count = Math.Min(Capacity,Count+1);
        State = Diagnose();
    }

    public bool Expire(long now)
    {
        if (Latest == null || State == HealthState.Stalled || now - Latest.At <= 3500) return false;
        State = HealthState.Stalled;
        return true;
    }

    HealthState Diagnose()
    {
        if (Count < 3) return HealthState.Measuring;
        int usb = 0, slow = 0, capture = 0, encode = 0;
        // Require two poor samples out of three. A single scheduling hiccup
        // or the first second of encoder warm-up should not trigger advice.
        for (int i=0;i<3;i++)
        {
            var s = Recent(i);
            if (s.WriteFraction >= .25) usb++;
            if (s.Fps >= s.Pc.Fps*.92 && s.Pc.Missed < 3) continue;
            slow++;
            double budget = 1000.0 / s.Pc.Fps;
            if (s.CaptureMs >= budget*.7) capture++;
            if (s.EncoderMs >= budget) encode++;
        }
        if (usb >= 2) return HealthState.Usb;
        if (capture >= 2) return HealthState.Capture;
        if (encode >= 2) return HealthState.Encoder;
        if (slow >= 2) return HealthState.LowFps;
        // A slow source also limits the tablet. Only flag a decoder limit
        // when the PC is keeping up and fresh tablet feedback supports it.
        if (Latest.Decoder is { } d &&
            (d.Dropped >= 3 || d.Rendered < Latest.Pc.Fps*.9 || (d.Limit > 0 && d.Limit < Latest.Pc.Fps)))
            return HealthState.Tablet;
        return HealthState.Stable;
    }

    public string Title => State switch {
        HealthState.Measuring => "Measuring",
        HealthState.Stable => Latest.Decoder == null ? "PC steady" : "Smooth",
        HealthState.Usb => "USB congestion",
        HealthState.Tablet => "Tablet limit",
        HealthState.Capture => "Slow capture",
        HealthState.Encoder => "Slow encoding path",
        HealthState.LowFps => "Below target",
        _ => "Waiting for frames"
    };

    public string Advice => State switch {
        HealthState.Measuring => "Collecting the first few seconds of video…",
        HealthState.Usb => "USB writes are taking longer. Try a lower bitrate or another cable.",
        HealthState.Tablet when Latest.Decoder.Value.Recommended(Latest.Pc.Fps) < Latest.Pc.Fps
            => $"The tablet is falling behind. Try {Latest.Decoder.Value.Recommended(Latest.Pc.Fps)} FPS or a smaller resolution.",
        HealthState.Tablet => "The tablet is skipping frames. Try a smaller resolution.",
        HealthState.Capture => "Screen capture is slow. Try GPU capture or a smaller resolution.",
        HealthState.Encoder => "FFmpeg is falling behind. Run Streaming benchmark while stopped.",
        HealthState.LowFps => "Output is below target. Try a lower frame rate or resolution.",
        HealthState.Stalled => "No recent frames. Check the USB cable and Activity log.",
        _ when Latest.Decoder == null => "No recent tablet report. Showing PC and USB measurements only.",
        _ => "PC and tablet are keeping up with the selected frame rate."
    };
}
