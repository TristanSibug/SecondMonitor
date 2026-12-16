using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

// One instance per socket. Never mix results, input or control words across reconnects.
sealed class LiveStream
{
    public readonly Rectangle Bounds;
    public readonly string CalibrationPath;
    public volatile TouchCorrection Correction;
    public volatile Action<Point> RawTap;
    public volatile bool Playing, Negotiated;
    public volatile bool AudioOffered = false;
    public volatile LiveTrial Trial;
    public volatile TabletReading Reading;
    public int Sequence;

    public LiveStream(Rectangle bounds,string serial,AppSettings settings)
    {
        Bounds = bounds;
        if (TabletInfo.ValidSerial(serial))
            CalibrationPath = new TabletInfo { Serial = serial }.Profile+$".{bounds.Width}x{bounds.Height}.touch";
        Correction = TouchCorrection.Load(CalibrationPath,settings);
    }
}

readonly record struct StreamSample(double Seconds,int Frames,long Bytes,double WriteMs,
    double Cpu,long MemoryMb,long Missed,double PcMs,string Encoder,int Rate,int Fps,bool Gpu);

sealed class LiveTrial
{
    readonly List<StreamSample> samples = new();
    readonly List<DecoderReport> reports = new();
    readonly List<double> roundTrips = new();
    long nextProbe, sent;
    int pending;
    readonly object gate = new();

    public int Probe(LiveStream live, long start)
    {
        if (!live.Negotiated || Environment.TickCount64 < nextProbe) return 0;
        lock (gate)
        {
            nextProbe = Environment.TickCount64+1000;
            sent = start;
            return pending = ++live.Sequence;
        }
    }

    public void Acknowledge(int id)
    {
        lock (gate)
        {
            if (id <= 0 || pending != id) return;
            pending = 0;
            roundTrips.Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
        }
    }

    public void Record(StreamSample sample) { lock (gate) samples.Add(sample); }
    public void Decoder(DecoderReport report) { lock (gate) reports.Add(report); }

    public string Summary(Size size)
    {
        lock (gate)
        {
            if (samples.Count < 5) return "Too few complete samples. Check the connection and try again.";
            var last = samples[^1];
            double seconds = samples.Sum(s=>s.Seconds);
            double fps = samples.Sum(s=>s.Frames)/seconds;
            double blocked = samples.Sum(s=>s.WriteMs)/(seconds*1000);
            int target = fps < last.Fps*.92 ? (int)(fps*.95) : last.Fps;
            string tablet = "Tablet feedback unavailable. Only PC and transport results are shown.";
            if (reports.Count > 0)
            {
                target = Math.Min(target,reports.Select(r=>r.Recommended(last.Fps)).Order().ElementAt(reports.Count/2));
                tablet = $"Tablet {reports.Average(r=>r.Rendered):F1} FPS • {reports.Sum(r=>r.Dropped)} skipped";
            }
            var times = roundTrips.Order().ToArray();
            string latency = times.Length == 0 ? "No decoded frame acknowledgments." :
                $"Frame to decoder acknowledgment (samples: {times.Length})\nMedian {times[times.Length/2]:F1} ms • p95 {times[(int)Math.Ceiling(times.Length*.95)-1]:F1} ms";
            string start = last.Gpu ? "GPU capture. Timing starts at encoded output." :
                $"PC capture to send {samples.Average(s=>s.PcMs):F1} ms. Timing starts at capture.";
            int rate = blocked > .25 ? Math.Max(1000,last.Rate*3/4) : last.Rate;
            return $"{last.Encoder} • {size.Width} × {size.Height} • {seconds:F1} s\n"+
                $"{fps:F1} FPS • {samples.Sum(s=>s.Bytes)*8/seconds/1e6:F1} Mbps • {samples.Sum(s=>s.Missed)} missed slots\n"+
                $"USB write {blocked:P1} of time • CPU {samples.Average(s=>s.Cpu):P1} • Peak {samples.Max(s=>s.MemoryMb)} MB\n"+
                $"{tablet}\n{start}\n{latency}\nAcknowledgments include the return trip and exclude screen scanout.\n\n"+
                $"Suggested next run: {Math.Clamp(target,10,last.Fps)} FPS, {rate} kbit/s.";
        }
    }
}
