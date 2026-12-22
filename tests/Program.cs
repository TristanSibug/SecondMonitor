using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

if (args.Length > 0 && args[0] == "--child")
{
    if (args[1] == "fail") { Console.Error.Write("expected failure"); return 7; }
    if (args[1] == "wait") { Thread.Sleep(10000); return 0; }
    if (args[1] == "ready-wait")
    {
        File.WriteAllText(args[2], "ready");
        Thread.Sleep(10000);
        return 0;
    }
    if (args[1] == "output")
    {
        Console.Out.Write(new string('o', 128 * 1024));
        Console.Error.Write(new string('e', 128 * 1024));
    }
    return 0;
}

int passed = 0, failed = 0;

Test("desktop audio needs both consent and capability, with bounded stereo samples", () =>
{
    Check(!AudioPacket.CanSend(false,true,"AUDIO 1") && !AudioPacket.CanSend(true,false,"AUDIO 1") &&
        !AudioPacket.CanSend(true,true,"HELLO 1") && AudioPacket.CanSend(true,true,"AUDIO 1"),"negotiation");
    var packet = new byte[16];
    byte[] pcm = { 0,128,254,127 };
    Check(AudioPacket.Encode(packet,pcm,50,500)==16 &&
        packet.SequenceEqual(new byte[]{255,255,255,252,0,0,1,244,0,0,0,4,0,192,255,63}),"PCM gain or framing");
    AudioPacket.Encode(packet,pcm,0,0);
    Check(packet.Skip(12).All(x=>x==0),"mute");
    Throws<ArgumentOutOfRangeException>(()=>AudioPacket.Encode(packet,new byte[3],100,0));
    Throws<ArgumentOutOfRangeException>(()=>AudioPacket.Encode(packet,new byte[9604],100,0));
    Throws<ArgumentOutOfRangeException>(()=>AudioPacket.Encode(packet,pcm,100,501));
    Throws<ArgumentOutOfRangeException>(()=>AudioPacket.Encode(packet,pcm,101,0));
});
Test("tablet display override follows rotation and keeps portrait presets", () =>
{
    TabletInfo Read(int rotation) => TabletInfo.Inspect(a=>new CommandResult{ Started=true, ExitCode=0,
        Output = a.Contains("wm size") ? "Physical size: 1600x2560\nOverride size: 1200x1920" :
        a.Contains("dumpsys input") ? "SurfaceOrientation: "+rotation : "" },"tablet");
    var portrait = Read(2);
    Check(portrait.Width==1200 && portrait.Height==1920 && Read(3).Width==1920,"wrong rotation");
    ModeInfo[] modes = { new(){ Width=1280,Height=800,Hz=60 },new(){ Width=800,Height=1280,Hz=60 },
        new(){ Width=1200,Height=1920,Hz=60 } };
    Check(VideoPresets.Apply(VideoPreset.LowLatency,new AppSettings(),modes,true,portrait)==modes[1],"portrait long side");
    Check(portrait.BestMode(modes,60)==modes[2],"orientation mismatch");
});
Test("settings backup round trips opt-in controls and rejects malformed files", () =>
{
    var path = Path.GetTempFileName();
    try
    {
        var settings = new AppSettings { StreamAudio=true, AudioDelay=350, AudioVolume=95, MatchOnConnect=true,
            TabletSerial="ABC", MonitorIdentity="test=a", ProfileName="My tablet", Encoder="h264_qsv" };
        File.WriteAllLines(path,settings.Export());
        Check(AppSettings.Import(path).Export().SequenceEqual(settings.Export()),"backup");
        foreach (var lines in new[]{settings.Export().Skip(1),settings.Export().SkipLast(1),
            settings.Export().Append("KeyboardText=True"), settings.Export().Select(l=>l.Replace("AudioDelay=350","AudioDelay=510")),
            settings.Export().Select(l=>l.Replace("h264_qsv","invalid"))})
        {
            File.WriteAllLines(path,lines);
            Throws<InvalidDataException>(()=>AppSettings.Import(path));
        }
        var reset = settings.ProfileDefaults();
        Check(reset.ProfileName=="My tablet" && reset.TabletSerial=="ABC" && reset.MonitorIdentity=="test=a" &&
            !reset.MatchOnConnect && !reset.StreamAudio && reset.Encoder=="libx264" && settings.StreamAudio,"reset changed pairing or source");
    }
    finally { File.Delete(path); }
});
Test("activity log filters details, preserves failures and trims old messages", () =>
{
    var log = new ActivityLog();
    log.Add("[ffmpeg] startup detail",false);
    log.Add("[ffmpeg] NVENC failed",false);
    Check(!log.Render(false).Contains("startup") && log.Render(true).Contains("startup") &&
        log.Render(false).Contains("[Error]") && log.SuggestCpu,"filter");
    log.DismissCpu();
    log.Add("USB connection lost",false);
    Check(!log.SuggestCpu && log.Render(false).Contains("[Warning]"),"recovery");
    for (int i=0;i<1000;i++) log.Add("Test line "+i,false);
    Check(log.Render(true).Length<=30000 && log.Render(false).Contains("line 999"),"trimming");
    log.Clear();
    Check(log.Render(true)=="","clear");
});

HealthSample DashboardSample(long at, int frames=60, double write=15, double? capture=3,
    double? encoder=4, TabletReading tablet=null, bool gpu=false, long missed=0)
    => new(new StreamSample(1,frames,1000000,write,.12,160,missed,8,"libx264",8000,60,gpu),
        capture,encoder,tablet,at);

Test("capture and encoder pipeline use matched frames, not USB delivery time", () =>
{
    FrameTiming timing = default;
    Check(!timing.CaptureMs.HasValue && !timing.EncoderMs.HasValue,"missing observations became zero");
    long ms = Stopwatch.Frequency/1000;
    timing.Add(new(ms,4*ms),9*ms);
    timing.Add(new(10*ms,15*ms),24*ms);
    timing.Add(default,30*ms);
    timing.Add(new(100,200),150);
    Check(Math.Abs(timing.CaptureMs.Value-4)<.01 && Math.Abs(timing.EncoderMs.Value-7)<.01,"incorrect stage duration");
});
Test("dashboard avoids blaming an unavailable tablet and discards stale reports", () =>
{
    var live = new LiveStream(new(0,0,1280,800),null,new());
    var health = new StreamHealth();
    for (int i=0; i<3; i++) health.Add(DashboardSample(i*1000));
    Check(health.Title=="PC steady" && health.Latest.Decoder==null && health.Latest.Mbps==8,"legacy statistics");
    live.Reading = new TabletReading(new DecoderReport(1280,800,60,43,10),3000);
    for (int i=3; i<=5; i++) health.Add(DashboardSample(i*1000,tablet:live.Reading));
    Check(health.State==HealthState.Minor && health.Advice=="","one reused tablet report triggered advice");
    live.Reading = live.Reading with { At=6000 };
    for (int i=6; i<=13; i++) health.Add(DashboardSample(i*1000,tablet:live.Reading));
    Check(health.State==HealthState.Tablet && health.Advice.Contains("40 FPS"),"missing decoder advice");
    health.Add(DashboardSample(14000,tablet:live.Reading));
    Check(health.State==HealthState.Stable && health.Latest.Decoder==null,"stale decoder report");
    Check(health.Expire(18000) && health.State==HealthState.Stalled && !health.Expire(18100),"stalled stream looked healthy");
    health.Add(DashboardSample(19000));
    Check(health.Count==1 && health.State==HealthState.Measuring,"history leaked across a stall");
});
Test("dashboard tolerates occasional skips and requires consecutive fresh tablet reports", () =>
{
    var health = new StreamHealth();
    var mild = new DecoderReport(1280,800,60,57,7);
    var exact = mild with { Presented=173 };
    Check(Math.Abs(mild.SkipFraction.Value-7.0/178)<.00001 && Math.Abs(exact.SkipFraction.Value-7.0/180)<.00001,"skip denominator");
    Check(mild.Recommended(60)==60 && exact.Recommended(60)==60,"unnecessary downshift to 54 FPS");
    void Add(long at, DecoderReport report)
    {
        health.Add(DashboardSample(at,tablet:new TabletReading(report,at)));
    }
    Add(0,exact);
    Add(3000,exact);
    Add(6000,exact);
    Check(health.Title=="Minor frame drops" && health.Advice=="","mild skips prompted tuning");
    var slow = exact with { Dropped=15 };
    Add(9000,slow);
    health.Add(DashboardSample(12000,tablet:health.Latest.Tablet));
    Add(15000,slow);
    Check(health.State==HealthState.Minor,"a missing report should break the warning streak");
    Add(18000,slow);
    Check(health.Title=="Tablet struggling" && health.Advice.Length>0,"persistent skips overlooked");
    Add(21000,exact with { Dropped=0, Rendered=60, Limit=59 });
    Check(health.Title=="Smooth" && health.Advice=="","recovered playback retained advice");
});
Test("diagnostics describe local write time and avoid invented GPU timings", () =>
{
    var sample = DashboardSample(0,write:2);
    string details = sample.Diagnostics();
    Check(details.Contains("<0.1 ms") && details.Contains("local ADB") && details.Contains("Encode + I/O") &&
        details.Contains("PC misses"),"missing local timings");
    string gpu = DashboardSample(0,gpu:true).Diagnostics();
    Check(gpu.Contains("GPU capture") && !gpu.Contains("PC misses") && !gpu.Contains("Encode + I/O"),"GPU fields");
});
Test("health advice requires sustained host problems and distinguishes the bottleneck", () =>
{
    var tablet = new TabletReading(new DecoderReport(1280,800,60,28,4),1000);
    HealthState Diagnose(HealthSample s)
    {
        var health = new StreamHealth();
        health.Add(DashboardSample(0));
        health.Add(s);
        health.Add(s with { At=2000 });
        return health.State;
    }
    Check(Diagnose(DashboardSample(1000,30,400,15,24,tablet))==HealthState.Usb,"USB stalls misattributed");
    Check(Diagnose(DashboardSample(1000,30,15,15,24,tablet))==HealthState.Capture,"slow capture misattributed");
    Check(Diagnose(DashboardSample(1000,30,15,2,24,tablet))==HealthState.Encoder,"encoder delay misattributed");
    Check(Diagnose(DashboardSample(1000,30,15,null,null,tablet,true))==HealthState.LowFps,"GPU timing invented");
    Check(Diagnose(DashboardSample(1000,60,15,2,4,tablet))==HealthState.Minor,"one tablet report escalated");
    Check(Diagnose(DashboardSample(1000,60,15,2,4,null,false,6))==HealthState.LowFps,"misses ignored");
    var stable = new StreamHealth();
    for (int i=0;i<40;i++) stable.Add(DashboardSample(i*1000,write:i==38?600:5));
    Check(stable.State==HealthState.Stable && stable.Count==30 && stable.Recent(29).At==10000,"spike or history overflow");
    stable.Clear();
    Check(stable.Count==0 && stable.Latest==null,"stale samples after Stop");
});

Test("startup migration streams on reconnect without enabling launches on attached screens", () =>
{
    string path = Path.GetTempFileName();
    try
    {
        File.WriteAllText(path,"MonitorName=DISPLAY8\nAutoStartStreaming=False\n");
        var old = AppSettings.Load(path);
        Check(old.ReconnectMonitor && old.StartAfterReconnect && !old.AutoStartStreaming,"lost old reconnect behavior");
        Check(old.Save(path) && AppSettings.Load(path).StreamOnlyAfterReconnect,"migration was lost on save");
        File.WriteAllText(path,"MonitorName=DISPLAY8\nAutoStartStreaming=False\nReconnectMonitor=True\n");
        Check(!AppSettings.Load(path).StartAfterReconnect,"explicit setting overridden");
        File.WriteAllText(path,"MonitorName=DISPLAY8\nAutoStartStreaming=True\n");
        Check(AppSettings.Load(path).AutoStartStreaming && !AppSettings.Load(path).StreamOnlyAfterReconnect,"legacy always-on");
        Check(!new AppSettings().StartAfterReconnect,"fresh installs auto-started");
    }
    finally { File.Delete(path); File.Delete(path+".bak"); }
});
Test("device bursts wake one watcher and revert to a low-frequency fallback", () =>
{
    var usb = new UsbDiscovery { Latest = new CommandResult() };
    usb.Wake(1000);
    usb.Wake(1150);
    Check(usb.Generation == 2 && usb.Changed.WaitOne(0) && !usb.Changed.WaitOne(0),"burst not coalesced");
    Check(usb.Delay(1200,true,false) < 500 && usb.Delay(6000,true,false) >= 5000,"wrong backoff");
    Check(usb.Delay(6000,false,true) < usb.Delay(6000,false,false),"authorization not retried quickly");
});
Test("five-point calibration ignores outliers and rejects inconsistent or missing taps", () =>
{
    var guide = new Calibration(new(1280,800));
    Check(!guide.Tap(new(1200,780)) && guide.Count == 0 && guide.Correction() == null,"stray tap");
    for (int i=0;i<5;i++)
        Check(guide.Tap(new(guide.Target.X+(i==3 ? 70 : 12),guide.Target.Y-7)),"target rejected");
    Check(guide.Correction() == new System.Drawing.Point(-12,7),"incorrect correction");
    guide = new Calibration(new(1280,800));
    for (int i=0;i<5;i++) guide.Tap(new(guide.Target.X+i*30,guide.Target.Y));
    Check(guide.Correction() == null,"bad fit saved");
    string path = Path.GetTempFileName();
    try
    {
        var saved = new TouchCorrection(-12,7);
        saved.Save(path);
        Check(TouchCorrection.Load(path,new()) == saved,"correction lost");
        File.WriteAllText(path,"-999\n2");
        Check(TouchCorrection.Load(path,new()) == new TouchCorrection(0,0),"invalid values accepted");
    }
    finally { File.Delete(path); }
});
Test("native pen packets preserve pen identity and support leaving hover", () =>
{
    Check(IntPtr.Size != 8 || TouchInjector.Pen.PacketSize == 152,"invalid x64 POINTER_TYPE_INFO layout");
    Check(TouchMessage.TryParse("P D 1 .1 .2 512",out var pen) && pen.IsPen,"pressure lost");
    Check(TouchMessage.TryParse("T D 1 .1 .2",out var touch) && !touch.IsPen,"touch became pen");
    Check(TouchMessage.TryParse("P E 1 .1 .2 0",out var leave) && leave.Action=='E',"missing exit");
    Check(!TouchMessage.TryParse("T E 1 .1 .2",out _),"accepted touch hover exit");
});
Test("live benchmark rejects legacy markers and stale acknowledgments", () =>
{
    var live = new LiveStream(new(0,0,1280,800),null,new()) { Playing=true, RawTap=null, Trial=new LiveTrial() };
    var trial = live.Trial;
    Check(trial.Probe(live,Stopwatch.GetTimestamp())==0,"sent timing data to a legacy decoder");
    live.Negotiated = true;
    int id = trial.Probe(live,Stopwatch.GetTimestamp());
    Check(id > 0 && trial.Probe(live,0)==0,"probe rate not bounded");
    trial.Acknowledge(id+1);
    for(int i=0;i<6;i++) trial.Record(new(1,60,1000000,350,.15,120,0,6,"libx264",8000,60,false));
    Check(trial.Summary(live.Bounds.Size).Contains("No decoded"),"accepted stale reply");
    trial.Acknowledge(id);
    trial.Acknowledge(id);
    trial.Decoder(new DecoderReport(1280,800,30,30,0));
    string summary = trial.Summary(live.Bounds.Size);
    Check(summary.Contains("samples: 1") && summary.Contains("30 FPS, 6000 kbit/s"),"bad measurement or recommendation");
});
Test("steady-state AVI parsing keeps the existing frame buffer and avoids per-frame allocations", () =>
{
    var input = new MemoryStream(Movie(Enumerable.Repeat(Chunk("00dc",new byte[22]),10001).ToArray()));
    var reader = new AviFrameReader(input);
    byte[] packet = new byte[64];
    reader.ReadInto(ref packet,12);
    long start = GC.GetAllocatedBytesForCurrentThread();
    for (int i=0;i<10000;i++) if (reader.ReadInto(ref packet,12) != 22) throw new Exception("missing packet");
    long allocated = GC.GetAllocatedBytesForCurrentThread()-start;
    Console.WriteLine($"AVI parser: {allocated} bytes allocated over 10,000 frames");
    Check(allocated < 4096,"per-frame allocations returned");
});

Test("preferred tablet selection is deterministic and never substitutes a different device", () =>
{
    var devices = TabletInfo.Devices("List of devices attached\r\na\tdevice\r\nb:5555\tdevice\r\nbad id\tdevice\noff\toffline\n");
    Check(devices.Length == 2 && TabletInfo.Select(devices,"") == null,"ambiguous selection");
    Check(TabletInfo.Select(devices,"b:5555")=="b:5555" && TabletInfo.Select(devices,"missing")==null,"wrong tablet");
    Check(TabletInfo.Warning("1.0")!="" && TabletInfo.Warning("1.1")=="" && TabletInfo.Warning("1.2")=="" && TabletInfo.Warning("2.0")!="","version mismatch");
    Check(!TabletInfo.ValidSerial("a -s b"),"invalid serial accepted");
});
Test("tablet menu uses models for authorized devices and retains unambiguous serials", () =>
{
    var models = TabletInfo.DeviceModels("List of devices attached\r\n" +
        "oneaa42     device product:tab model:SM-T805 device:tab transport_id:1\r\n" +
        "twode78\tdevice model:Galaxy_Tab_S9 transport_id:2\n" +
        "bad id device model:Wrong\nlocked unauthorized model:Locked\noff offline model:Old\n" +
        "xyz\tdevice\r\n");
    var choices = models.Keys.ToArray();
    Check(choices.SequenceEqual(new[]{"oneaa42","twode78","xyz"}), "unexpected tablets");
    Check(TabletInfo.MenuLabel("", null, choices, false) == "Automatic • one tablet only", "automatic option lost");
    Check(TabletInfo.MenuLabel("oneaa42", models["oneaa42"], choices, true) == "SM-T805 • aa42", "model missing");
    Check(TabletInfo.MenuLabel("twode78", models["twode78"], choices, false) == "Galaxy Tab S9 • de78 (offline)", "offline label");
    Check(TabletInfo.MenuLabel("xyz", models["xyz"], choices, true) == "Tablet • xyz", "short serial fallback");
    string[] same = { "serial1abcd", "serial2abcd" };
    Check(TabletInfo.MenuLabel(same[0], "Tablet", same, true) == "Tablet • 1abcd" &&
        TabletInfo.MenuLabel(same[1], "Tablet", same, true) == "Tablet • 2abcd", "ambiguous suffixes");
    Check(TabletInfo.Select(same,"1abcd") == null && TabletInfo.Select(same,same[1]) == same[1], "abbreviated selection");
});
Test("detailed tablet discovery preserves the model query when switching ADB ports", () =>
{
    var calls = new List<string>();
    var adb = new AdbDiscovery((command, timeout, token) => {
        calls.Add(command);
        return calls.Count == 1 ? new CommandResult { Started=true, ExitCode=1, Output="protocol fault" }
            : new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\na device model:Pixel_Tablet\n" };
    }, true);
    var models = TabletInfo.DeviceModels(adb.Run("devices -l",default).Output);
    Check(calls.SequenceEqual(new[]{"devices -l","-P 15037 devices -l"}) && models["a"] == "Pixel Tablet", "model query lost");
});
Test("saved tablet, calibration and startup options recover from backup", () =>
{
    string dir = Directory.CreateTempSubdirectory().FullName;
    try
    {
        string path = Path.Combine(dir,"prefs");
        var saved = new AppSettings { TabletSerial="abc", TabletModel="SM-T805", OffsetX=-15, OffsetY=17,
            ReconnectMonitor=false, AutoStartStreaming=true };
        Check(saved.Save(path) && saved.Save(path),"save failed");
        File.WriteAllText(path,"broken");
        var copy = AppSettings.Load(path);
        Check(copy.TabletModel=="SM-T805" && !saved.Export().Any(line => line.StartsWith("TabletModel=")), "local tablet model cache");
        Check(copy.TabletSerial=="abc" && copy.OffsetX==-15 && copy.OffsetY==17 &&
            !copy.ReconnectMonitor && copy.AutoStartStreaming,"preferences lost");
        Check(!saved.Save(Path.Combine(path,"bad")),"save failure hidden");
    }
    finally { Directory.Delete(dir,true); }
});
Test("decoder limits, dropped frames and protocol validation", () =>
{
    Check(DecoderReport.Parse("CAP 1 1920 1200 60 58 0",out var report) && report.Recommended(120)==60,"ignored decoder");
    Check(DecoderReport.Parse("CAP 1 1920 1200 60 42 15",out report) && report.Recommended(60)<42,"ignored drops");
    Check(!DecoderReport.Parse("CAP 2 1920 1200 60 60 0",out _) && !DecoderReport.Parse("CAP 1 1 1 999 0 -1",out _),"unsafe report");
});
Test("restart cooldown suppresses repeated bitrate changes", () =>
{
    var rate = new RateControl();
    rate.EncoderRestarted();
    for (int i=0;i<11;i++) Check(rate.Next(6000,8000,600,1000)==6000,"restarted too early");
    Check(rate.Next(6000,8000,600,1000)==4500,"sustained congestion ignored");
});
Test("wheel bursts preserve momentum and stop at the requested offset", () =>
{
    var scroll = new ScrollMotion();
    scroll.Add(90, 400);
    int first = scroll.Advance(.016, 400);
    scroll.Add(90, 400);
    int second = scroll.Advance(.016, 400);
    Check(first > 0 && second-first > first*2, "new input restarted the movement");
    int previous = second;
    foreach (double delay in new[] { .008, .032, .015, .08, .25 })
    {
        int next = scroll.Advance(delay, 400);
        Check(previous <= next && next <= 180, "scroll bounced or overshot");
        previous = next;
    }
    Check(previous == 180 && !scroll.Moving, "scroll did not settle");
});
Test("scrolling reverses immediately and respects changing page bounds", () =>
{
    var scroll = new ScrollMotion();
    scroll.Add(600, 400);
    int down = scroll.Advance(.06, 400);
    scroll.Add(-90, 400);
    Check(scroll.Advance(.016, 400) < down, "queued forward movement survived reversal");
    Check(scroll.Advance(.05, 50) == 50 && !scroll.Moving, "content shrink");
    scroll.Add(-600, 50);
    Check(scroll.Finish() == 0 && !scroll.Moving, "reduced motion at top edge");
});
Test("small scroll deltas accumulate and frame cadence does not change the distance", () =>
{
    var small = new ScrollMotion();
    var single = new ScrollMotion();
    for (int i=0; i<480; i++) small.Add(.25, 500);
    single.Add(120, 500);
    for (int frame=0; frame<6; frame++) small.Advance(.01,500);
    Check(small.Offset == single.Advance(.06,500) && small.Finish()==120, "frame-dependent position");
});
Test("quality presets match supported modes without overriding unrelated preferences", () =>
{
    ModeInfo[] modes = {new(){Width=1280,Height=720,Hz=60}, new(){Width=1920,Height=1080,Hz=60},
        new(){Width=1920,Height=1200,Hz=60}};
    var s = new AppSettings { AdaptiveRate=true, DisplayOnly=true, Fps=30, GpuOutputIndex=2 };
    VideoPresets.Apply(VideoPreset.Custom,s,modes,true,null);
    Check(s.Fps==30 && s.GpuOutputIndex==2,"custom changed");
    Check(VideoPresets.Apply(VideoPreset.LowLatency,s,modes,true,null)==modes[0] &&
        s.BitrateKbps==5000 && s.Fps==60 && s.AdaptiveRate && s.GpuOutputIndex==-1,"low latency");
    Check(VideoPresets.Apply(VideoPreset.Balanced,s,modes,true,null)==modes[1] &&
        s.BitrateKbps==12000 && s.AdaptiveRate,"balanced");
    Check(VideoPresets.Apply(VideoPreset.HighQuality,s,modes,true,new TabletInfo{Width=1920,Height=1200})==modes[2]
        && s.BitrateKbps==25000 && !s.AdaptiveRate && s.DisplayOnly,"high quality");
    Check(VideoPresets.Apply(VideoPreset.HighQuality,s,modes,true,null)==null && s.Resolution=="","missing tablet");
    Check(VideoPresets.Apply(VideoPreset.LowLatency,s,modes,false,null)==null && s.Resolution=="","primary screen");
    Check(VideoPresets.Parse("unknown")==VideoPreset.Custom && VideoPresets.Parse("77")==VideoPreset.Custom,"corrupt preset");
});
Test("quality presets require a successful encoder trial and fall back to standard capture", () =>
{
    var s = new AppSettings { GpuCapture=true,Encoder="h264_qsv" };
    Check(!VideoPresets.SelectEncoder(s,true,_=>false) && s.GpuCapture && s.Encoder=="h264_qsv","failed trial leaked");
    Check(VideoPresets.SelectEncoder(s,true,t=>!t.GpuCapture && t.Encoder=="libx264") &&
        !s.GpuCapture && s.Encoder=="libx264","fallback failed");
    Check(VideoPresets.SelectEncoder(s,true,t=>t.Encoder=="h264_amf") && s.GpuCapture && s.Encoder=="h264_amf","GPU preference");
});
Test("adaptive rate requires sustained pressure and recovers up to configured ceiling", () =>
{
    var rate = new RateControl();
    Check(rate.Next(8000,8000,400,1000)==8000 && rate.Next(8000,8000,400,1000)==8000,"reacted to spike");
    Check(rate.Next(8000,8000,400,1000)==6000,"failed to reduce");
    for (int i=1; i<60; i++) Check(rate.Next(6000,8000,0,1000)==6000,"premature increase");
    Check(rate.Next(6000,8000,0,1000)==6800 && rate.Next(7800,8000,0,1000)==8000,"recovery");
});
Test("fallback and bounded retries keep user choices intact", () =>
{
    var recovery = new StreamRecovery();
    var original = new AppSettings { GpuCapture = true, Encoder = "h264_amf" };
    var run = original.Copy();
    for (int i=0; i<1000; i++) Check(recovery.Delay(false)<=8000,"unbounded retry");
    Check(recovery.Fallback(run)==null,"opt-in required");
    run.AutoFallback = true;
    Check(recovery.Fallback(run)!=null && !run.GpuCapture,"capture fallback");
    recovery.Delay(false);
    Check(recovery.Fallback(run)==null,"premature fallback");
    recovery.Delay(false);
    Check(recovery.Fallback(run)!=null && run.Encoder=="libx264","encoder fallback");
    Check(original.GpuCapture && original.Encoder=="h264_amf" && recovery.Delay(true)==0,"defaults changed");
});
Test("GPU access loss retries isolated desktop changes and respects session-only fallback", () =>
{
    const string line = "[Parsed_ddagrab_0 @ 00000181a137f000] AcquireNextFrame failed: 887a0026";
    Check(StreamRecovery.LostDesktop(line) && StreamRecovery.LostDesktop("ddagrab: DXGI_ERROR_ACCESS_LOST"),"missed access loss");
    Check(!StreamRecovery.LostDesktop("ddagrab: other error") && !StreamRecovery.LostDesktop("encoder 887a0026"),"unrelated error counted");
    foreach (bool allow in new[]{false,true})
    {
        var recovery = new StreamRecovery();
        var saved = new AppSettings { GpuCapture=true, AutoFallback=allow, Encoder="libx264" };
        var run = saved.Copy();
        foreach (long now in new long[]{0, 90000, 120000})
        {
            Check(recovery.ReconnectDelay(true,true,now)==500,"isolated loss should let the desktop settle");
            Check(recovery.Fallback(run)==null && run.GpuCapture,"switched after isolated loss");
        }
        Check(recovery.ReconnectDelay(true,true,123000)>=1000,"brief video masked repeated losses");
        Check((recovery.Fallback(run)=="Standard capture")==allow && run.GpuCapture==!allow,"ignored preference");
        Check(saved.GpuCapture && run.Encoder=="libx264","modified saved capture or encoder");
        Check(recovery.ReconnectDelay(true,false,124000)==0,"ordinary reconnect delayed");
    }
});
Test("atomic settings backup and damaged file recovery", () =>
{
    var dir = Directory.CreateTempSubdirectory();
    try
    {
        string path = Path.Combine(dir.FullName,"settings.txt");
        var settings = new AppSettings { Fps=90, DisplayOnly=true, Preset=VideoPreset.Balanced };
        Check(settings.Save(path),"save failed");
        settings.Fps=120;
        Check(settings.Save(path) && AppSettings.Load(path).Fps==120,"update lost");
        File.WriteAllText(path,"broken");
        var recovered = AppSettings.Load(path);
        Check(recovered.Fps==90 && recovered.DisplayOnly && recovered.Preset==VideoPreset.Balanced,"backup not used");
        File.WriteAllText(path,"Fps=-500\nEncoder=unknown\nBitrateKbps=999999");
        var invalid = AppSettings.Load(path);
        Check(invalid.Fps==10 && invalid.Encoder=="libx264" && invalid.BitrateKbps==50000,"settings validation");
    }
    finally { dir.Delete(true); }
});
Test("resume replaces the encoder only for an active run", () =>
{
    var sessions = new List<FakeSession>();
    var engine = new StreamEngine(serial => { var s = new FakeSession(serial); sessions.Add(s); return s; });
    engine.Start(new AppSettings(),default);
    for (int i=0; i<100; i++)
    {
        engine.ObserveSystemPower(4, i*100);
        if (i%2 == 0) engine.ApplyDisplayPower();
        engine.ObserveSystemPower(18, i*100+10);
        engine.ApplyDisplayPower();
        engine.ObserveSystemPower(7, i*100+20);
        engine.ApplyDisplayPower();
    }
    engine.Stop();
    engine.ObserveSystemPower(18, 30000);
    engine.ApplyDisplayPower();
    Check(sessions.Count==101 && sessions.All(s=>s.Stops==1),"lost lifecycle ownership");
});
Test("background resume respects display pause, interactive resume clears stale off and keeps the tablet", () =>
{
    var sessions = new List<FakeSession>();
    var engine = new StreamEngine(_ => { var s = new FakeSession("tablet-A"); sessions.Add(s); return s; });
    engine.Start(new AppSettings { PauseAtDisplayTimeout = true },default);
    engine.ObserveDisplayPower(true);
    engine.ObserveSystemPower(4, 100);
    engine.ApplyDisplayPower();
    engine.ObserveSystemPower(18, 200);
    engine.ApplyDisplayPower();
    Check(sessions.Count == 1 && engine.CurrentSession == null, "background wake turned the screen back on");
    Check(engine.ObserveSystemPower(7, 300), "interactive resume ignored");
    engine.ApplyDisplayPower();
    Check(sessions.Count == 2 && sessions.Last().StartedSettings.TabletSerial == "tablet-A", "lost the tablet");
    engine.ObserveDisplayPower(true);
    engine.ApplyDisplayPower();
    engine.ObserveDisplayPower(false, 20000);
    engine.ApplyDisplayPower();
    engine.ObserveSystemPower(18, 20100);
    engine.ApplyDisplayPower();
    Check(sessions.Count == 3, "display-on before resume restarted twice");
    engine.Stop();
});
Test("wake rechecks the saved monitor, its new name and stable coordinates before streaming", () =>
{
    var displays = new FakeMonitorConfiguration();
    var screen = displays.Monitors[2];
    screen.Identity = "Tablet-Display";
    screen.Attached = false;
    screen.Bounds = new System.Drawing.Rectangle(100, -800, 1280, 800);
    var previous = new MonitorTarget("secondary", default);
    var run = new AppSettings { MonitorIdentity = "tablet-display", ReconnectMonitor = false };
    MonitorTarget? Restore() => MonitorActivation.RestoreAfterWake(displays, run, previous, default, _ => {}, 0, 8);
    Check(Restore() == null && displays.Changes.Count == 0, "reconnected despite opt-out or used stale name");
    run.ReconnectMonitor = true;
    var result = Restore();
    Check(result?.DeviceName == "other" && result?.Bounds == screen.Bounds &&
        displays.Changes.SequenceEqual(new[]{"other:True"}), "failed to restore the secondary display");
    screen.Identity = "unrelated";
    displays.Monitors[1].Bounds = screen.Bounds;
    Check(Restore() == null, "switched to another display after renumbering");
});
Test("Stop cancels a pending display restore without blocking or replacing the next run", () =>
{
    using var waiting = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    int starts = 0;
    bool cancelled = false;
    var engine = new StreamEngine(_ => { starts++; return new FakeSession("tablet"); },
        (_, previous, token) => {
            waiting.Set();
            release.Wait(3000);
            cancelled = token.IsCancellationRequested;
            return previous;
        });
    engine.Start(new AppSettings(),default);
    engine.ObserveSystemPower(18, 0);
    var recovery = Task.Run(engine.ApplyDisplayPower);
    Check(waiting.Wait(3000), "did not start restoring");
    engine.Stop();
    Check(engine.Start(new AppSettings(),default), "manual restart blocked");
    release.Set();
    Check(recovery.Wait(3000) && cancelled && starts == 2 && engine.HasActiveRun, "stale recovery ran");
    engine.Stop();
});
Test("tablet detection selects the correct aspect and refresh rate", () =>
{
    var t = TabletInfo.Read(a => new CommandResult { Started=true, ExitCode=0, Output =
        a=="devices" ? "abc\tdevice\n" : a.Contains("wm size") ? "Physical size: 1200x1920" :
        a.Contains("dumpsys") ? "versionName=1.1\n" : "Tablet" });
    ModeInfo[] modes = { new(){Width=1920,Height=1080,Hz=60},new(){Width=1920,Height=1200,Hz=30},new(){Width=1920,Height=1200,Hz=60} };
    Check(t.BestMode(modes,60)==modes[2] && t.Version=="1.1","incorrect display choice");
    Throws<InvalidOperationException>(()=>TabletInfo.Read(_=>new CommandResult{Started=true,ExitCode=0,Output="a\tdevice\nb\tdevice\n"}));
});
Test("pressure and keyboard messages preserve legacy input and reject control characters", () =>
{
    Check(TouchMessage.TryParse("P D 4 .5 .8 920",out var pen) && pen.Pressure==920,"stylus");
    Check(TouchMessage.TryParse("P H 4 .5 .8 0",out var hover) && hover.Action=='H',"hover");
    Check(!TouchMessage.TryParse("T H 4 .5 .8",out _),"legacy hover");
    Check(!TouchMessage.TryParse("P M 4 .5 .8 1025",out _),"invalid pressure");
    Check(TouchMessage.TryParse("T U 4 .5 .8",out var finger) && finger.Pressure==512,"legacy touch");
    Check(TabletKeyboard.TryCharacter("K 65",out char key) && key=='A',"text");
    foreach (string line in new[]{"K 10","K 13","K 55296","K 65536","K -9","T M 1 1 1"})
        Check(!TabletKeyboard.TryCharacter(line,out _),"unexpected keyboard input");
});
Test("reused video buffer preserves header and does not send stale bytes", () =>
{
    var reader = new AviFrameReader(new FragmentedStream(Movie(Chunk("00dc",new byte[]{1,2,3}),Chunk("00dc",new byte[]{9}))));
    byte[] buffer = new byte[64];
    byte[] original = buffer;
    buffer[0]=7;
    Check(reader.ReadInto(ref buffer,4)==3 && buffer[4]==1,"first packet");
    Check(reader.ReadInto(ref buffer,4)==1 && buffer[4]==9 && buffer[0]==7 && buffer==original,"reuse");
    Check(reader.ReadInto(ref buffer,4)==0,"eof");
});
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
void Test(string name, Action body)
{
    try { body(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failed++; Console.Error.WriteLine("FAIL " + name + ": " + ex); }
}
void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

Test("update check chooses the highest newer stable Windows release", () =>
{
    using var releases = JsonDocument.Parse("""
        [
          {"tag_name":"v2.0.0","draft":false,"prerelease":true,"assets":[{"name":"SecondMonitor-2.0.0.exe"}]},
          {"tag_name":"v1.10.0","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitor-1.10.0.exe"}],"html_url":"https://example.com"},
          {"tag_name":"v1.9.0","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitor.exe"}]},
          {"tag_name":"v1.11.0","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitor-1.1.apk"}]},
          {"tag_name":"v1.12.0","draft":true,"prerelease":false,"assets":[{"name":"SecondMonitorSetup-1.12.0.exe"}]},
          {"tag_name":"v1.13.0","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitorSetup-1.5.2.exe"}]},
          {"tag_name":"v1.14.0-rc1","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitor.exe"}]},
          null
        ]
        """);
    Uri update = AppUpdates.FindUpdate(releases.RootElement, new Version(1, 5, 2, 0));
    Check(update?.AbsoluteUri == "https://github.com/TristanSibug/SecondMonitor/releases/tag/v1.10.0",
        "did not select the highest stable Windows update on GitHub");
    Check(AppUpdates.FindUpdate(releases.RootElement, new Version(1, 10, 0, 0)) == null, "offered the installed version");
    Check(AppUpdates.FindUpdate(releases.RootElement, new Version(1, 11)) == null, "offered a downgrade");
});
Test("update check accepts both Windows asset naming conventions and a short version", () =>
{
    using var legacy = JsonDocument.Parse("""
        [{"tag_name":"v1.5.0","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitorSetup-1.5.exe"}]}]
        """);
    using var current = JsonDocument.Parse("""
        [{"tag_name":"v1.5.3","draft":false,"prerelease":false,"assets":[{"name":"SecondMonitorSetup-1.5.3.exe"}]}]
        """);
    Check(AppUpdates.FindUpdate(legacy.RootElement, new Version(1, 4, 1)) != null, "missed the older installer naming convention");
    Check(AppUpdates.FindUpdate(legacy.RootElement, new Version(1, 5)) == null, "did not normalize the installed version");
    Check(AppUpdates.FindUpdate(current.RootElement, new Version(1, 5, 2)) != null, "missed the versioned installer");
});

Test("touch protocol accepts old/new messages and clamps coordinates", () =>
{
    Check(TouchMessage.TryParse("T D 3 0.25 0.75", out var touch) && touch.Id == 3 && touch.Action == 'D' && touch.X == .25f, "new format");
    Check(TouchMessage.TryParse("M 0.5 0.2", out touch) && touch.Id == 0 && touch.Action == 'M', "legacy format");
    Check(TouchMessage.TryParse("T\tU   2  -0.1 1.1", out touch) && touch.X == 0 && touch.Y == 1, "whitespace/clamping");
});
Test("touch protocol rejects malformed and nonfinite values", () =>
{
    foreach (string text in new[] { "", "T  1 0.2 0.3", "T D -1 0 0", "T D 999999999999 0 0", "T D 65536 0 0", "T D 1 NaN 0", "T M 1 Infinity 0", "D 0 -Infinity", "T D 1 1e999 0", "T D 1 x 0", "T DOWN 1 0 0", "X 0 0", "T U 1 0", "T M 1 0 0 extra" })
        Check(!TouchMessage.TryParse(text, out _), "accepted " + text);
});
Test("oversized touch message does not consume the next valid message", () =>
{
    using var reader = new StringReader(new string('a', 100000) + "\nT D 1 0.1 0.2\r\nU 0.1 0.2");
    Check(!TouchMessage.TryParse(TouchMessage.ReadLine(reader), out _), "oversized accepted");
    Check(TouchMessage.TryParse(TouchMessage.ReadLine(reader), out var touch) && touch.Id == 1, "lost next message");
    Check(TouchMessage.TryParse(TouchMessage.ReadLine(reader), out touch) && touch.Action == 'U', "lost EOF message");
    Check(TouchMessage.ReadLine(reader) == null, "EOF");
});
Test("USB recovery retries the same serial with bounded backoff", () =>
{
    var recovery = new UsbRecovery();
    Check(recovery.ShouldAttempt("tablet", false, 0), "initial attempt");
    recovery.AttemptFinished(false, 0);
    Check(!recovery.ShouldAttempt("tablet", false, 2999), "premature retry");
    Check(recovery.ShouldAttempt("tablet", false, 3000), "same serial never retried");
    recovery.AttemptFinished(false, 3000);
    Check(!recovery.ShouldAttempt("tablet", false, 8999) && recovery.ShouldAttempt("tablet", false, 9000), "backoff not increased");
    recovery.AttemptFinished(true, 9000);
    Check(!recovery.ShouldAttempt("tablet", true, 100000), "reconfigured an active connection");
    Check(recovery.ShouldAttempt("tablet", false, 100000), "did not recover a dropped connection");
    Check(recovery.ShouldAttempt("other", false, 100001), "new serial delayed");
    Check(!recovery.ShouldAttempt(null, false, 100002), "attempted missing device");
    Check(recovery.ShouldAttempt("tablet", false, 100003), "replug not detected");
    for (int i = 0; i < 20; i++) recovery.AttemptFinished(false, 0);
    Check(!recovery.ShouldAttempt("tablet", false, 29999) && recovery.ShouldAttempt("tablet", false, 30000), "unbounded backoff");
});
Test("run settings are independent snapshots", () =>
{
    var settings = new AppSettings { Fps = 30 };
    var snapshot = settings.Copy(); settings.Fps = 60;
    Check(snapshot.Fps == 30, "running settings changed");
});

Test("ADB version handshake reset switches the whole session to the alternate server", () =>
{
    var calls = new List<string>();
    var adb = new AdbDiscovery((command,timeout,token) => {
        calls.Add(command);
        if (command.EndsWith("devices")) Check(timeout >= 10000, "short cold-start timeout");
        if (command == "devices") return new CommandResult { Started=true, ExitCode=1,
            Output="adb.exe: failed to check server version: protocol fault (couldn't read status): connection reset" };
        return new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\r\ntablet\tdevice\r\n" };
    }, true);
    var devices = adb.Run("devices",default);
    Check(devices.Success && TabletInfo.Devices(devices.Output).Single()=="tablet","no recovery");
    foreach (string command in new[]{"devices","-s tablet reverse tcp:7777 tcp:8888","-s tablet shell am start","-s tablet install -r test.apk"})
        adb.Run(command,default);
    Check(calls.Count==6 && calls.Skip(1).All(c=>c.StartsWith("-P 15037 ")) && adb.ServerNotice.Contains("15037"),"server mismatch");
});
Test("ADB respects explicit server settings, authorization, cancellation and non-replayable operations", () =>
{
    foreach (var sample in new[] {
        ("devices",true,new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\na\tunauthorized" }),
        ("devices",true,new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\n" }),
        ("devices",true,new CommandResult { Output="file not found" }),
        ("devices",true,new CommandResult { Started=true, Cancelled=true, Output="protocol fault" }),
        ("devices",false,new CommandResult { Started=true, Output="protocol fault" }),
        ("install -r test.apk",true,new CommandResult { Started=true, Output="protocol fault" }) })
    {
        int calls=0;
        var adb = new AdbDiscovery((command,timeout,token)=> { calls++; return sample.Item3; },sample.Item2);
        adb.Run(sample.Item1,default);
        Check(calls==1 && adb.ServerNotice=="","unexpected server change or repeated command");
    }
});
Test("after wake a responsive but empty alternate ADB server gives way to the selected tablet", () =>
{
    const string header = "List of devices attached\r\n";
    foreach (string listing in new[]{"devices","devices -l"})
    {
        long now=0;
        var calls = new List<string>();
        var adb = new AdbDiscovery((command,timeout,token) => {
            calls.Add(command);
            if (calls.Count==1) return new CommandResult { Started=true, ExitCode=1, Output="protocol fault" };
            if (command.StartsWith("-P ")) return new CommandResult { Started=true, ExitCode=0, Output=header };
            if (command==listing)
            {
                Check(timeout<=2000, "long background probe");
                string serial = now<5000 ? "other" : "chosen";
                string detail = listing=="devices" ? "" : " model:Tablet transport_id:2";
                return new CommandResult { Started=true, ExitCode=0, Output=header+serial+"\tdevice"+detail+"\r\n" };
            }
            return new CommandResult { Started=true, ExitCode=0 };
        },true,()=>now);
        CommandResult Poll() => adb.Run(listing,default,preferred:"chosen");
        Check(Poll().Output==header && adb.ServerNotice.Contains("15037"),"missed alternate route");
        Check(Poll().Output==header && adb.ServerNotice.Contains("15037"),"switched for a different tablet");
        now=4999;
        Check(Poll().Output==header && calls.Count==5,"probed on every poll");
        now=5000;
        Check(TabletInfo.DeviceModels(Poll().Output).ContainsKey("chosen") && adb.ServerNotice=="","stuck on alternate after resume");
        const string reverse = "-s chosen reverse tcp:7777 tcp:8888";
        adb.Run(reverse,default);
        Check(calls.Count==8 && calls.Last()==reverse,"tunnel sent to old server or repeated");
    }
});
Test("automatic discovery recovers after an empty scan but preserves USB authorization prompts", () =>
{
    foreach (string row in new[]{"","tablet\tunauthorized","tablet\toffline","tablet\tdevice"})
    {
        int calls=0;
        var adb = new AdbDiscovery((command,timeout,token) => {
            if (++calls==1) return new CommandResult { Started=true, TimedOut=true };
            return new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\n"+
                (command.StartsWith("-P ") ? row : "available\tdevice") };
        }, true);
        adb.Run("devices",default);
        var result=adb.Run("devices",default);
        if (row=="") Check(calls==4 && TabletInfo.Select(TabletInfo.Devices(result.Output),"")=="available","automatic recovery failed");
        else Check(calls==3 && result.Output.EndsWith(row) && adb.ServerNotice.Contains("15037"),"replaced visible tablet");
    }
});
Test("a failed or cancelled default ADB probe leaves the alternate server usable", () =>
{
    foreach (bool cancel in new[]{false,true})
    {
        int calls=0;
        using var stop=new CancellationTokenSource();
        var adb=new AdbDiscovery((command,timeout,token)=>{
            if (++calls==1) return new CommandResult { Started=true, TimedOut=true };
            if (command.StartsWith("-P ")) return new CommandResult { Started=true, ExitCode=0, Output="List of devices attached\n" };
            if (cancel) stop.Cancel();
            return new CommandResult { Started=true, TimedOut=!cancel, ExitCode=0, Output="List of devices attached\ntablet\tdevice" };
        },true);
        adb.Run("devices",default);
        var result=adb.Run("devices",stop.Token);
        Check(result.Cancelled==cancel && (cancel || result.Success) && adb.ServerNotice.Contains("15037"),"probe replaced current route");
    }
});
Test("ADB keeps the original error if the alternate server also fails", () =>
{
    var adb = new AdbDiscovery((command,timeout,token)=> new CommandResult { Started=true, ExitCode=1,
        Output=command=="devices" ? "protocol fault: connection reset" : "cannot bind" }, true);
    var error=AdbDiscovery.Failure(adb.Run("devices",default));
    Check(adb.ServerNotice=="" && error.Contains("connection reset") && error.Contains("cannot bind") &&
        !error.Contains("Install"), "misdiagnosed a port conflict as missing tools");
});
Test("ADB discovery can find the Android Studio SDK without PATH", () =>
{
    string local = Path.GetTempPath();
    string sdk = Path.Combine(local,"custom sdk");
    var paths = ToolFinder.SearchFolders("adb.exe",local,null,sdk,null,local,local).ToArray();
    Check(paths.Contains(Path.Combine(sdk,"platform-tools")) &&
        paths.Contains(Path.Combine(local,"Android","Sdk","platform-tools")) &&
        paths.Any(p=>p.Contains("Google.PlatformTools")), "missing ADB search path");
});
Test("waiting at sign-in honors a late saved display and manual takeover", () =>
{
    int polls=0;
    var other=new DesktopMonitor {DeviceName="DISPLAY8",Identity="other"};
    var saved=new DesktopMonitor {DeviceName="DISPLAY9",Identity="saved"};
    bool Ready() => MonitorActivation.StartupTarget(++polls<3 ? [other] : [other,saved],"saved","DISPLAY8")==saved;
    Check(MonitorActivation.WaitUntilReadyAsync(Ready,default,1000,1).GetAwaiter().GetResult() && polls==3,"lost late monitor");
    polls=0;
    Check(!MonitorActivation.WaitUntilReadyAsync(Ready,default,1000,1,()=>polls<1).GetAwaiter().GetResult() && polls==1,"ignored manual takeover");
});
Test("a queued reconnect cannot disconnect an already restored display", () =>
{
    var config=new FakeMonitorConfiguration();
    var expected=new DesktopMonitor { DeviceName="secondary", Attached=false };
    var connection=new MonitorConnection(config);
    Check(connection.Toggle("secondary",()=>throw new Exception("stopped stream"),out _,default,expected),"missed external reconnect");
    expected.Identity="different";
    Check(!connection.Toggle("secondary",()=>{},out _,default,expected) && config.Changes.Count==0,"toggled a different display");
});
Test("setup check reports missing tools and unauthorized tablets", () =>
{
    var messages = new List<string>();
    SetupDiagnostics.Run(new AppSettings(), false, messages.Add, (file, arguments, timeout) =>
        file == "ffmpeg" ? new CommandResult() : new CommandResult { Started = true, ExitCode = 0, Output = "List of devices attached\nserial\tunauthorized\r\n" });
    Check(messages.Any(x => x.Contains("Cannot run ffmpeg")), "missing ffmpeg not diagnosed");
    Check(messages.Any(x => x.Contains("tap Allow")), "authorization guidance missing");
    Check(messages.Any(x => x.Contains("Select an available monitor")), "missing monitor not diagnosed");
});
Test("setup check encodes sample and verifies the app on the selected tablet", () =>
{
    var messages = new List<string>();
    var calls = new List<string>();
    SetupDiagnostics.Run(new AppSettings { GpuCapture = true }, true, messages.Add, (file, arguments, timeout) =>
    {
        calls.Add(file + " " + arguments);
        string output = arguments.EndsWith("-encoders") ? " V....D libx264 test\n" : arguments.EndsWith("-filters") ? "ddagrab" :
            arguments == "devices" ? "List of devices attached\nother\toffline\nchosen\tdevice\r\n" :
            arguments.Contains("pm path") ? "package:/data/app/secondmonitor.apk" : "";
        return new CommandResult { Started = true, ExitCode = 0, Output = output };
    });
    Check(messages.Any(x => x.Contains("successfully encoded")), "no encoder smoke check");
    Check(messages.Any(x => x.Contains("Tablet app is installed")), "app not verified");
    Check(calls.Any(x => x.Contains("-s \"chosen\" shell pm path")), "wrong adb device");
    Check(!calls.Any(x => x.Contains("am start") || x.Contains("reverse tcp")), "diagnostics modified the connection");
});

Test("restart isolates callbacks and retains the stopped tablet for close", () =>
{
    var sessions = new List<FakeSession>();
    var engine = new StreamEngine(serial => { var session = new FakeSession(serial); sessions.Add(session); return session; });
    var messages = new List<string>();
    engine.Log += messages.Add;
    Check(engine.Start(new AppSettings(), default), "initial start failed");
    var old = sessions[0]; old.DeviceSerial = "tablet";
    old.Emit("first");
    Check(!engine.Start(new AppSettings(), default) && sessions.Count == 1, "double start allowed");
    engine.Stop();
    engine.CloseTabletApp();
    Check(sessions[1].DeviceSerial == "tablet" && sessions[1].ClosedTablet, "lost device targeting after Stop");
    Check(engine.Start(new AppSettings(), default), "restart failed");
    var current = sessions[2];
    old.Emit("stale cleanup"); current.Emit("current");
    Check(messages.SequenceEqual(new[] { "first", "current" }), "stale session callback leaked");
    engine.DisplayChanged();
    Check(current.DisplayChanges == 1 && old.DisplayChanges == 0, "display event reached stale session");
    engine.Stop(); engine.Stop();
    Check(old.Stops == 1 && current.Stops == 1, "Stop not idempotent");
});
Test("Start waits for an in-progress Stop and failed starts can recover", () =>
{
    var old = new FakeSession(null) { StopEntered = new ManualResetEventSlim(), StopRelease = new ManualResetEventSlim() };
    var next = new FakeSession(null);
    int creations = 0;
    var engine = new StreamEngine(_ => Interlocked.Increment(ref creations) == 1 ? old : next);
    Check(engine.Start(new AppSettings(), default), "first start");
    var stopping = Task.Run(engine.Stop);
    Check(old.StopEntered.Wait(2000), "Stop not entered");
    var starting = Task.Run(() => engine.Start(new AppSettings(), default));
    try { Check(!starting.Wait(100), "new session started before cleanup finished"); }
    finally { old.StopRelease.Set(); }
    Check(stopping.Wait(2000) && starting.Wait(2000) && starting.Result, "restart hung");
    engine.Stop();
    int attempts = 0;
    var retry = new StreamEngine(_ => new FakeSession(null) { StartResult = ++attempts > 1 });
    Check(!retry.Start(new AppSettings(), default) && retry.Start(new AppSettings(), default), "failed start blocked retry");
    retry.Stop();
});

Test("Windows display notification parses on and off and ignores dimming", () =>
{
    const int powerBroadcast = 0x0218;
    IntPtr settingChange = (IntPtr)0x8013;
    IntPtr payload = Marshal.AllocHGlobal(24);
    try
    {
        Marshal.StructureToPtr(new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5"), payload, false);
        Marshal.WriteInt32(payload, 16, 4);
        Marshal.WriteInt32(payload, 20, 0);
        Check(DisplayPowerNotifications.TryGetDisplayOff(powerBroadcast, settingChange, payload, out bool off) && off, "off ignored");
        Marshal.WriteInt32(payload, 20, 1);
        Check(DisplayPowerNotifications.TryGetDisplayOff(powerBroadcast, settingChange, payload, out off) && !off, "on ignored");
        Marshal.WriteInt32(payload, 20, 2);
        Check(!DisplayPowerNotifications.TryGetDisplayOff(powerBroadcast, settingChange, payload, out _), "dimming treated as a power transition");
        Marshal.WriteInt32(payload, 20, 0);
        Marshal.WriteInt32(payload, 16, 1);
        Check(!DisplayPowerNotifications.TryGetDisplayOff(powerBroadcast, settingChange, payload, out _), "invalid DWORD length accepted");
    }
    finally { Marshal.FreeHGlobal(payload); }
});

Test("display timeout pauses an opted-in run and resumes its original monitor and settings", () =>
{
    var first = new FakeSession("tablet");
    var next = new FakeSession(null);
    int starts = 0;
    var engine = new StreamEngine(_ => ++starts == 1 ? first : next);
    var statuses = new List<string>();
    engine.Status += statuses.Add;
    var settings = new AppSettings { PauseAtDisplayTimeout = true, Fps = 30, AutoOpenTabletApp = false };
    var monitor = new MonitorTarget("virtual", new System.Drawing.Rectangle(1920, 0, 1280, 800));
    Check(engine.Start(settings, monitor), "initial start failed");
    settings.Fps = 60;
    settings.PauseAtDisplayTimeout = false;

    Check(engine.ObserveDisplayPower(true), "off ignored");
    engine.ApplyDisplayPower();
    Check(first.Stops == 1 && engine.HasActiveRun && statuses.Last().StartsWith("Paused"), "active stream did not pause");
    Check(!engine.ObserveDisplayPower(true) && !engine.Start(settings, default), "duplicate off or start was accepted");
    engine.ObserveDisplayPower(false);
    engine.ObserveDisplayPower(true);
    engine.ApplyDisplayPower();
    Check(starts == 1, "a queued wake restarted the stream after the display went off again");
    Check(engine.ObserveDisplayPower(false), "wake ignored");
    engine.ApplyDisplayPower();
    engine.ApplyDisplayPower();
    Check(starts == 2 && next.StartedMonitor.DeviceName == monitor.DeviceName && next.StartedMonitor.Bounds == monitor.Bounds, "resume changed monitor or restarted twice");
    Check(next.StartedSettings.Fps == 30 && !next.StartedSettings.AutoOpenTabletApp, "resume changed the running settings");
    engine.Stop();
});

Test("display power leaves opt-out streams alone and Stop cancels a queued resume", () =>
{
    var session = new FakeSession(null);
    int creations = 0;
    var engine = new StreamEngine(_ => { creations++; return session; });
    engine.ObserveDisplayPower(true);
    engine.ApplyDisplayPower();
    Check(creations == 0, "display power started an idle stream");
    Check(engine.Start(new AppSettings(), default), "default stream did not start with display off");
    engine.ApplyDisplayPower();
    Check(creations == 1 && session.Stops == 0, "default stream paused");
    engine.Stop();

    var settings = new AppSettings { PauseAtDisplayTimeout = true };
    Check(engine.Start(settings, default) && creations == 1, "starting with the display off opened a session");
    engine.ObserveDisplayPower(false);
    engine.Stop();
    engine.ApplyDisplayPower();
    Check(!engine.HasActiveRun && creations == 1, "wake restarted a manually stopped run");
});

Test("failed display wake releases the run and allows a manual restart", () =>
{
    int creations = 0;
    var engine = new StreamEngine(_ => new FakeSession(null) { StartResult = ++creations > 1 });
    var statuses = new List<string>();
    engine.Status += statuses.Add;
    var settings = new AppSettings { PauseAtDisplayTimeout = true };
    engine.ObserveDisplayPower(true);
    Check(engine.Start(settings, default), "could not queue the run");
    engine.ObserveDisplayPower(false);
    engine.ApplyDisplayPower();
    Check(!engine.HasActiveRun && statuses.Last().Contains("Press Start"), "failed resume kept the run active");
    Check(engine.Start(settings, default), "failed resume blocked manual restart");
    engine.Stop();
});

byte[] Chunk(string tag, byte[] payload)
{
    using var bytes = new MemoryStream();
    using var writer = new BinaryWriter(bytes, Encoding.ASCII, true);
    writer.Write(Encoding.ASCII.GetBytes(tag)); writer.Write((uint)payload.Length); writer.Write(payload);
    if (payload.Length % 2 != 0) writer.Write((byte)0);
    return bytes.ToArray();
}
byte[] Join(params byte[][] pieces) { return pieces.SelectMany(x => x).ToArray(); }
byte[] Movie(params byte[][] chunks)
{
    return Join(Encoding.ASCII.GetBytes("RIFF"), BitConverter.GetBytes(uint.MaxValue), Encoding.ASCII.GetBytes("AVI "),
        Chunk("LIST", Encoding.ASCII.GetBytes("hdrl")),
        Encoding.ASCII.GetBytes("LIST"), BitConverter.GetBytes(uint.MaxValue), Encoding.ASCII.GetBytes("movi"), Join(chunks));
}
Test("AVI delivers complete final frame with fragmented reads and odd padding", () =>
{
    byte[] first = { 0, 0, 0, 1, 9, 16, 42 }, last = { 0, 0, 1, 9, 16, 12 };
    using var input = new FragmentedStream(Movie(Chunk("JUNK", new byte[3]), Chunk("00dc", first), Chunk("00dc", Array.Empty<byte>()), Chunk("00dc", last)));
    var frames = new AviFrameReader(input);
    Check(frames.ReadFrame().SequenceEqual(first), "first frame corrupted");
    Check(frames.ReadFrame().SequenceEqual(last), "last frame requires a later marker");
    Check(frames.ReadFrame() == null, "EOF");
});
Test("AVI supports record lists and extended segments", () =>
{
    byte[] frame = { 0, 0, 1, 9, 16 };
    byte[] extended = Join(Encoding.ASCII.GetBytes("RIFF"), BitConverter.GetBytes(uint.MaxValue), Encoding.ASCII.GetBytes("AVIX"),
        Chunk("LIST", Join(Encoding.ASCII.GetBytes("movi"), Chunk("00dc", frame))));
    var frames = new AviFrameReader(new MemoryStream(Join(Movie(Chunk("LIST", Join(Encoding.ASCII.GetBytes("rec "), Chunk("00dc", frame)))), extended)));
    Check(frames.ReadFrame().SequenceEqual(frame) && frames.ReadFrame().SequenceEqual(frame), "lost segmented frames");
    Check(frames.ReadFrame() == null, "EOF");
});
Test("AVI rejects truncated or oversized output", () =>
{
    Throws<InvalidDataException>(() => new AviFrameReader(new MemoryStream(new byte[12])));
    Throws<EndOfStreamException>(() => new AviFrameReader(new MemoryStream(Movie(Chunk("00dc", new byte[10]))[..^3])).ReadFrame());
    var oversized = Join(Movie(), Encoding.ASCII.GetBytes("00dc"), BitConverter.GetBytes(uint.MaxValue));
    Throws<InvalidDataException>(() => new AviFrameReader(new MemoryStream(oversized)).ReadFrame());
});

Test("monitor toggle protects the primary display and missing selections", () =>
{
    var config = new FakeMonitorConfiguration();
    var toggle = new MonitorConnection(config);
    foreach (string name in new[] { "primary", "missing" })
        Check(!toggle.Toggle(name, () => throw new Exception("stopped for protected selection"), out _), "unsafe selection accepted");
    Check(config.Changes.Count == 0, "changed a protected display");
});
Test("monitor disconnect waits for streaming to stop and preserves other displays", () =>
{
    var config = new FakeMonitorConfiguration();
    var engine = new StreamEngine(_ => new FakeSession(null));
    engine.Start(new AppSettings(), default);
    using var stopped = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var action = Task.Run(() => new MonitorConnection(config).Toggle("secondary", () =>
    {
        engine.Stop(); stopped.Set();
        if (!release.Wait(3000)) throw new Exception("stop not released");
    }, out _));
    try
    {
        Check(stopped.Wait(2000), "stop not entered");
        Check(config.Changes.Count == 0, "detached before stop completed");
    }
    finally { release.Set(); }
    Check(action.Wait(2000) && action.Result, "disconnect failed");
    Check(config.Changes.SequenceEqual(new[] { "secondary:False" }), "wrong display changed");
    Check(config.Monitors[0].Attached && config.Monitors[0].Primary && config.Monitors[2].Attached,
        "other displays changed");
    Check(new MonitorConnection(config).Toggle("secondary", () => throw new Exception("connect stopped streaming"), out _), "reconnect failed");
    Check(config.Changes.Last() == "secondary:True", "wrong reconnect target");
});
Test("failed stop and changed topology abort monitor disconnect", () =>
{
    var config = new FakeMonitorConfiguration();
    var toggle = new MonitorConnection(config);
    Throws<InvalidOperationException>(() => toggle.Toggle("secondary", () => throw new InvalidOperationException(), out _));
    Check(config.Changes.Count == 0, "detached despite stop failure");
    Check(!toggle.Toggle("secondary", () => config.Monitors[1].Primary = true, out _), "detached new primary");
    Check(config.Changes.Count == 0, "new primary changed");
    config.Monitors[1].Primary = false;
    Check(!toggle.Toggle("secondary", () => config.Monitors[1].TargetKey = "replacement", out _), "changed a substituted physical target");
    Check(config.Changes.Count == 0, "target identity protection failed");
    config.Monitors[1].TargetKey = null;
    Check(!toggle.Toggle("secondary", () => config.Monitors = [config.Monitors[0], config.Monitors[2]], out _), "substituted another display");
    Check(config.Changes.Count == 0, "changed a different display");
});
Test("shutdown and cancellation while stopping prevent display changes", () =>
{
    var config = new FakeMonitorConfiguration();
    try
    {
        Check(!new MonitorConnection(config).Toggle("secondary", ShutdownGuard.BeginShutdown, out _), "detached during shutdown");
        Check(config.Changes.Count == 0, "shutdown bypassed");
    }
    finally { ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); }
    using var cancel = new CancellationTokenSource();
    Check(!new MonitorConnection(config).Toggle("secondary", cancel.Cancel, out _, cancel.Token), "detached after closing");
    Check(config.Changes.Count == 0, "cancellation bypassed");
});
Test("connecting extends the existing desktop without moving other displays", () =>
{
    var monitors = new DesktopMonitor[] {
        new() { DeviceName = "primary", Primary = true, Attached = true, Bounds = new(0, 0, 1920, 1080) },
        new() { DeviceName = "left", Attached = true, Bounds = new(-1280, -200, 1280, 720) },
        new() { DeviceName = "right", Attached = true, Bounds = new(1920, 500, 800, 600) },
        new() { DeviceName = "detached", Bounds = new(9000, 0, 1000, 1000) }
    };
    var before = monitors.Select(m => m.Bounds).ToArray();
    Check(MonitorConnection.ConnectionPosition(monitors) == new System.Drawing.Point(2720, 500), "new display not adjacent to rightmost active display");
    Check(monitors.Select(m => m.Bounds).SequenceEqual(before), "existing positions or sizes modified");
});
Test("Windows display refusal is reported without claiming a connection", () =>
{
    var config = new FakeMonitorConfiguration { Succeed = false };
    config.Monitors[1].Attached = false;
    Check(!new MonitorConnection(config).Toggle("secondary", () => { }, out var message), "failure reported as success");
    Check(message.Contains("refused") && !config.Monitors[1].Attached, "failure state lost");
});

Test("DisplayConfig structures match the Windows ABI", () =>
{
    Check(System.Runtime.InteropServices.Marshal.SizeOf<DisplayTopology.TargetName>() == 420, "target identity ABI");
    Check(System.Runtime.InteropServices.Marshal.SizeOf<DisplayTopology.DisplayPath>() == 72, "path ABI");
    Check(System.Runtime.InteropServices.Marshal.SizeOf<DisplayTopology.Mode>() == 64, "mode ABI");
    Check(System.Runtime.InteropServices.Marshal.SizeOf<DisplayTopology.Signal>() == 48, "timing ABI");
});
Test("display selector filters unused sources and deduplicates disconnected targets", () =>
{
    var api = new FakeDisplayApi();
    var gdi = api.Gdi();
    var listed = DisplayTopology.ListMonitors(api, gdi, "DISPLAY8");
    Check(listed.Length == 3 && listed.Count(m => !m.Attached) == 1, "phantom adapters listed as monitors");
    var detached = listed.Single(m => !m.Attached);
    Check(detached.DeviceName == "DISPLAY8" && detached.Bounds.Width == 1280 && detached.Bounds.Height == 800, "lost selected target or preferred dimensions");
    Check(listed[0].Primary && listed[1].DeviceName == "DISPLAY2", "active displays lost");
    api.All.Paths = api.All.Paths.Where(p => p.Target.Id != 101).ToArray();
    Check(DisplayTopology.ListMonitors(api, gdi, "DISPLAY8").Length == 2, "unavailable target retained");
});
Test("display target routing stays stable when another disconnected target is added", () =>
{
    var api = new FakeDisplayApi();
    var remembered = new Dictionary<string, string>();
    var initial = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8", remembered).Single(m => !m.Attached);
    var extra = api.All.Paths.First(p => p.Target.Id == 101);
    extra.Target.Id = 10;
    api.All.Paths = api.All.Paths.Append(extra).ToArray();
    var refreshed = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8", remembered);
    Check(refreshed.Single(m => m.TargetKey == initial.TargetKey).DeviceName == initial.DeviceName, "existing target remapped to another source");
});
Test("DisplayConfig reconnect works without detached GDI modes and preserves active paths", () =>
{
    var api = new FakeDisplayApi();
    var before = api.Current;
    var monitors = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8");
    Check(DisplayTopology.Apply(api, () => monitors, "DISPLAY8", true, out var message), message);
    Check(api.Calls.SequenceEqual(new[] { true, false }), "did not validate before apply");
    var applied = api.Applied;
    Check(applied.Paths.Take(2).SequenceEqual(before.Paths), "changed another display path");
    Check(applied.Modes.Take(before.Modes.Length).SequenceEqual(before.Modes), "changed another display mode");
    var path = applied.Paths.Last();
    var mode = applied.Modes[path.Source.ModeIndex];
    Check(path.Target.Id == 101 && path.Target.ModeIndex == DisplayTopology.InvalidMode, "wrong target/timing selection");
    Check(mode.Data.Width == 1280 && mode.Data.Height == 800 && mode.Data.X == 2720 && mode.Data.Y == 500, "invalid preferred source mode or position");
});
Test("DisplayConfig disconnect retains other paths and can reconnect after app restart", () =>
{
    var api = new FakeDisplayApi();
    var monitors = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8");
    Check(DisplayTopology.Apply(api, () => monitors, "DISPLAY8", true, out _), "connect failed");
    api.Current = api.Applied;
    var attached = api.Gdi().Where(m => m.Attached).Concat(new[] {
        new DesktopMonitor { DeviceName = "DISPLAY8", Attached = true, Bounds = new(2720, 500, 1280, 800) }
    }).ToArray();
    Check(DisplayTopology.Apply(api, () => attached, "DISPLAY8", false, out _), "disconnect failed");
    Check(api.Applied.Paths.SequenceEqual(api.Current.Paths.Take(2)), "removed wrong paths");
    api.Current = api.Applied;
    // A fresh API instance has no in-process saved DEVMODE or connection cache.
    var restarted = new FakeDisplayApi { Current = api.Current };
    var restoredList = DisplayTopology.ListMonitors(restarted, restarted.Gdi(), "DISPLAY8");
    Check(DisplayTopology.Apply(restarted, () => restoredList, "DISPLAY8", true, out _), "restart reconnect needs missing GDI mode cache");
    Check(restarted.Applied.Modes.Count(m => m.Type == 1 && m.Id == 7) == 1, "duplicated a source mode identity");
});
Test("DisplayConfig refuses primary, shared sources, validation errors and stale topology", () =>
{
    var api = new FakeDisplayApi();
    var monitors = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8");
    Throws<InvalidOperationException>(() => DisplayTopology.Plan(api, api.Current, "DISPLAY1", false, monitors));
    var clone = api.Current.Paths[0]; clone.Target.Id = 999;
    api.Current.Paths = api.Current.Paths.Append(clone).ToArray();
    monitors[0].Primary = false;
    Throws<InvalidOperationException>(() => DisplayTopology.Plan(api, api.Current, "DISPLAY1", false, monitors));
    api = new FakeDisplayApi { Error = 87 };
    Check(!DisplayTopology.Apply(api, () => monitors, "DISPLAY8", true, out var message) && message.Contains("87"), "validation error lost");
    Check(api.Applied == null, "applied despite failed validation");
    api = new FakeDisplayApi();
    api.AfterValidate = () => api.Current.Paths = api.Current.Paths.Take(1).ToArray();
    Check(!DisplayTopology.Apply(api, () => monitors, "DISPLAY8", true, out message) && message.Contains("changed"), "stale plan applied");
    Check(api.Applied == null, "topology changed during validation but operation applied");
});

Test("startup selects the saved monitor identity instead of a reused display number", () =>
{
    var wrong = new DesktopMonitor { DeviceName = "DISPLAY8", Identity = "other", Attached = false };
    var saved = new DesktopMonitor { DeviceName = "DISPLAY3", Identity = "saved", Attached = false };
    DesktopMonitor[] monitors = [wrong, saved];
    Check(ReferenceEquals(MonitorActivation.StartupTarget(monitors, "SAVED", "DISPLAY8"), saved), "reused GDI source substituted");
    Check(MonitorActivation.StartupTarget(monitors, "missing", "DISPLAY8") == null, "missing saved target replaced");
    Check(ReferenceEquals(MonitorActivation.StartupTarget(monitors, "", "DISPLAY8"), wrong), "legacy selection not migrated");
});
Test("activation waits for display readiness and starts exactly once", () =>
{
    int polls = 0, starts = 0;
    Check(MonitorActivation.StartWhenReadyAsync(() => ++polls >= 3, () => starts++, default).GetAwaiter().GetResult(), "activation failed");
    Check(polls == 3 && starts == 1, "started before readiness or started repeatedly");
});
Test("activation timeout, closing and shutdown never start streaming", () =>
{
    int starts = 0;
    Check(!MonitorActivation.StartWhenReadyAsync(() => false, () => starts++, default, 0).GetAwaiter().GetResult(), "timeout accepted");
    using var cancel = new CancellationTokenSource(); cancel.Cancel();
    Check(!MonitorActivation.StartWhenReadyAsync(() => true, () => starts++, cancel.Token).GetAwaiter().GetResult(), "closing started a stream");
    try
    {
        ShutdownGuard.BeginShutdown();
        Check(!MonitorActivation.StartWhenReadyAsync(() => true, () => starts++, default).GetAwaiter().GetResult(), "shutdown started a stream");
    }
    finally { ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); }
    Check(starts == 0, "stream started after abort");
});
Test("saved layout restores resolution and negative position after restarting with different source IDs", () =>
{
    string folder = Path.Combine(Path.GetTempPath(), "monitor-layout-" + Guid.NewGuid());
    string file = Path.Combine(folder, "layouts.json");
    try
    {
        var api = new FakeDisplayApi();
        var monitors = DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8");
        var layouts = new MonitorLayoutStore(file);
        Check(DisplayTopology.Apply(api, () => monitors, "DISPLAY8", true, out _, layouts), "initial connect failed");
        api.Current = api.Applied;
        var path = api.Current.Paths[2];
        path.Target.Rotation = 1; path.Target.Scaling = 1;
        path.Target.RefreshRate = new() { Numerator = 60000, Denominator = 1001 };
        api.Current.Paths[2] = path;
        var source = api.Current.Modes[path.Source.ModeIndex];
        source.Data.Width = 1024; source.Data.Height = 768; source.Data.X = -1024; source.Data.Y = -120;
        api.Current.Modes[path.Source.ModeIndex] = source;
        var attached = new DesktopMonitor { DeviceName = "DISPLAY8", Identity = "monitor-101", Attached = true, Bounds = new(-1024, -120, 1024, 768) };
        Check(DisplayTopology.Apply(api, () => [..api.Gdi().Where(m => m.Attached), attached], "DISPLAY8", false, out _, layouts), "disconnect failed");
        Check(File.Exists(file), "layout not persisted");
        var restarted = new FakeDisplayApi();
        // Source numbering changed, but the monitor target identity is unchanged.
        var list = DisplayTopology.ListMonitors(restarted, restarted.Gdi(), "DISPLAY4", null, new MonitorLayoutStore(file));
        var detached = list.Single(m => !m.Attached);
        Check(detached.Bounds == attached.Bounds && detached.DeviceName == "DISPLAY4", "saved bounds or remapped selection lost");
        var before = restarted.Current;
        Check(DisplayTopology.Apply(restarted, () => list, "DISPLAY4", true, out _, new MonitorLayoutStore(file)), "restart connect failed");
        var restoredPath = restarted.Applied.Paths.Last();
        var restored = restarted.Applied.Modes[restoredPath.Source.ModeIndex];
        Check(restored.Data.Width == 1024 && restored.Data.Height == 768 && restored.Data.X == -1024 && restored.Data.Y == -120, "layout reset to preferred mode/right edge");
        Check(restored.Id == 3 && restoredPath.Target.RefreshRate.Numerator == 60000, "source identity or refresh not restored");
        Check(restarted.Applied.Paths.Take(2).SequenceEqual(before.Paths) && restarted.Applied.Modes.Take(2).SequenceEqual(before.Modes), "other displays changed");
    }
    finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
});
Test("layout capture follows Windows display changes and ignores invalid saved dimensions", () =>
{
    string folder = Path.Combine(Path.GetTempPath(), "monitor-layout-" + Guid.NewGuid());
    string file = Path.Combine(folder, "layouts.json");
    try
    {
        var layouts = new MonitorLayoutStore(file);
        var api = new FakeDisplayApi();
        DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8", null, layouts);
        Check(layouts.Get("monitor-100") == null, "primary layout captured");
        Check(layouts.Get("monitor-102").X == 1920, "active secondary not captured");
        var mode = api.Current.Modes[1]; mode.Data.X = -800; api.Current.Modes[1] = mode;
        DisplayTopology.ListMonitors(api, api.Gdi(), "DISPLAY8", null, layouts);
        Check(new MonitorLayoutStore(file).Get("MONITOR-102").X == -800, "last active position not persisted");
        layouts.Remember("invalid", new(0, 0, 4, 0, 0, 1, 1, 60, 1, 0));
        Check(layouts.Get("invalid") == null, "invalid mode accepted");
        File.WriteAllText(file, "broken JSON");
        Check(new MonitorLayoutStore(file).Get("monitor-102") == null, "corrupt layout not ignored");
    }
    finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
});

string self = Environment.ProcessPath;
// Support both 'dotnet tests.dll' and the default apphost created by dotnet run.
string childPrefix = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
    ? "\"" + typeof(FragmentedStream).Assembly.Location + "\" " : "";
Test("command runner preserves exit failures and drains both output streams", () =>
{
    var failure = CommandRunner.Run(self, childPrefix + "--child fail", 5000);
    Check(failure.Started && !failure.Success && failure.ExitCode == 7 && failure.Output.Contains("expected failure"), "exit status lost");
    var output = CommandRunner.Run(self, childPrefix + "--child output", 5000);
    Check(output.Success && output.Output.Count(c => c == 'o') == 128 * 1024 && output.Output.Count(c => c == 'e') == 128 * 1024, "pipe deadlock or lost output");
    Check(!CommandRunner.Run(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), "", 100).Started, "missing executable accepted");
});
Test("command runner bounds timeout and cancellation", () =>
{
    Stopwatch timer = Stopwatch.StartNew();
    var timeout = CommandRunner.Run(self, childPrefix + "--child wait", 200);
    Check(timeout.TimedOut && !timeout.Success && timer.ElapsedMilliseconds < 3000, "timeout ineffective");
    using var cancel = new CancellationTokenSource(200);
    var cancelled = CommandRunner.Run(self, childPrefix + "--child wait", 5000, cancel.Token);
    Check(cancelled.Cancelled && !cancelled.Success, "cancellation ineffective");
    Check(CommandRunner.Run(self, childPrefix + "--child fail", 5000, cancel.Token).Cancelled, "cancelled command launched");
});

Test("shutdown blocks a queued launch after its caller passed an earlier check", () =>
{
    var gate = new ProcessLaunchGate();
    using var checkedEarlier = new ManualResetEventSlim();
    using var continueLaunch = new ManualResetEventSlim();
    int started = 0;
    var queued = Task.Run(() =>
    {
        bool wasEnding = gate.IsShuttingDown;
        checkedEarlier.Set();
        continueLaunch.Wait(3000);
        return !wasEnding && gate.TryStart(() => started++, default, out _);
    });
    try
    {
        Check(checkedEarlier.Wait(2000), "caller never reached pre-launch check");
        gate.BeginShutdown();
    }
    finally { continueLaunch.Set(); }
    Check(queued.Wait(2000) && !queued.Result && started == 0, "queued process started during shutdown");
});
Test("launch gate serializes shutdown with process creation", () =>
{
    var gate = new ProcessLaunchGate();
    using var creating = new ManualResetEventSlim();
    using var finishCreation = new ManualResetEventSlim();
    using var ending = new ManualResetEventSlim();
    CancellationToken lifetime = default;
    var launch = Task.Run(() => gate.TryStart(() => { creating.Set(); finishCreation.Wait(3000); }, default, out lifetime));
    Check(creating.Wait(2000), "process creation not entered");
    var shutdown = Task.Run(() => { ending.Set(); gate.BeginShutdown(); });
    try
    {
        Check(ending.Wait(2000), "shutdown not requested");
        Check(!shutdown.Wait(100), "shutdown completed while process creation was still in progress");
    }
    finally { finishCreation.Set(); }
    Check(launch.Wait(2000) && launch.Result && shutdown.Wait(2000), "creation/shutdown deadlocked");
    Check(lifetime.IsCancellationRequested && !gate.TryStart(() => { }, default, out _), "shutdown failed to cancel/block launches");
});
Test("Windows session messages block launches and handle aborted shutdown", () =>
{
    try
    {
        Check(ShutdownGuard.TryStart(() => { }, default, out var oldLifetime), "initial launch blocked");
        ShutdownGuard.ObserveWindowMessage(0x0011, IntPtr.Zero); // WM_QUERYENDSESSION
        Check(ShutdownGuard.IsShuttingDown && oldLifetime.IsCancellationRequested, "early shutdown message ignored");
        ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); // shutdown cancelled
        Check(!ShutdownGuard.IsShuttingDown, "cancelled shutdown blocked future commands");
        Check(ShutdownGuard.TryStart(() => { }, default, out var resumedLifetime) && !resumedLifetime.IsCancellationRequested,
            "new commands inherited cancelled token");
        Check(oldLifetime.IsCancellationRequested, "old command was re-enabled");
        ShutdownGuard.ObserveWindowMessage(0x0016, new IntPtr(1)); // confirmed shutdown/logoff
        Check(!ShutdownGuard.TryStart(() => throw new Exception("launched during shutdown"), default, out _), "confirmed shutdown ignored");
    }
    finally { ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); }
});
Test("shutdown cancels an in-flight helper and prevents the next helper from starting", () =>
{
    string marker = Path.Combine(Path.GetTempPath(), "secondmonitor-shutdown-" + Guid.NewGuid());
    Task<CommandResult> command = null;
    try
    {
        command = Task.Run(() => CommandRunner.Run(self, childPrefix + "--child ready-wait \"" + marker + "\"", 10000));
        Check(SpinWait.SpinUntil(() => File.Exists(marker), 5000), "child did not start");
        ShutdownGuard.BeginShutdown();
        Check(command.Wait(3000), "shutdown did not cancel running command");
        Check(command.Result.Started && command.Result.Cancelled && !command.Result.Success, "running command reported success during shutdown");
        var later = CommandRunner.Run(self, childPrefix + "--child fail", 5000);
        Check(later.Cancelled && !later.Started, "next helper started during shutdown");
    }
    finally
    {
        ShutdownGuard.BeginShutdown();
        command?.Wait(3000);
        ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero);
        File.Delete(marker);
    }
});
Test("diagnostics stop before reaching adb when shutdown begins between checks", () =>
{
    try
    {
        int calls = 0;
        SetupDiagnostics.Run(new AppSettings(), true, _ => { }, (file, arguments, timeout) =>
        {
            calls++;
            Check(file == "ffmpeg", "diagnostics launched adb during shutdown");
            ShutdownGuard.BeginShutdown();
            return new CommandResult { Started = true, ExitCode = 0 };
        });
        Check(calls == 1, "diagnostics continued after shutdown");
        SetupDiagnostics.Run(new AppSettings(), true, _ => { }, (_, _, _) => throw new Exception("diagnostics started during shutdown"));
    }
    finally { ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); }
});
Test("shutdown preparation reaches the active session and blocks new manual work", () =>
{
    var sessions = new List<FakeSession>();
    var engine = new StreamEngine(serial => { var session = new FakeSession(serial); sessions.Add(session); return session; });
    try
    {
        Check(engine.Start(new AppSettings(), default), "stream did not start");
        engine.PrepareForShutdown();
        Check(ShutdownGuard.IsShuttingDown && sessions[0].ShutdownPreparations == 1, "active session did not receive shutdown/goodbye preparation");
        engine.Stop();
        engine.OpenTabletApp(); engine.CloseTabletApp();
        Check(!engine.Start(new AppSettings(), default) && sessions.Count == 1, "manual/start work created a session during shutdown");
    }
    finally { engine.Stop(); ShutdownGuard.ObserveWindowMessage(0x0016, IntPtr.Zero); }
});

if (args.Contains("--ffmpeg"))
{
    Test("stream benchmark measures throughput and first frame on libx264", () =>
    {
        var sample = EncoderSample.Measure(new AppSettings(),1280,720,CancellationToken.None);
        Check(sample.HasValue && sample.Value.FirstFrameMs>0 && sample.Value.Fps>0,"incomplete benchmark");
        Console.WriteLine(sample.Value);
    });
    Test("a bitrate switch keeps two independently encoded segments decodable on one stream", () =>
    {
        string path = Path.GetTempFileName();
        try
        {
            using (var output = File.Create(path))
            foreach (int rate in new[]{8000,6000})
            {
                var start = new ProcessStartInfo("ffmpeg", "-hide_banner -loglevel error -f lavfi -i testsrc2=size=320x200:rate=30 -frames:v 20 "+
                    EncoderSample.EncoderOptions(new AppSettings{BitrateKbps=rate})+" -g 30 -bf 0 -bsf:v h264_metadata=aud=insert -flush_packets 1 -f avi pipe:1")
                    { RedirectStandardOutput=true, UseShellExecute=false };
                using var encoder = Process.Start(start);
                var frames = new AviFrameReader(encoder.StandardOutput.BaseStream);
                byte[] packet = null;
                int size;
                while ((size = frames.ReadInto(ref packet,12)) > 0) output.Write(packet,12,size);
                encoder.WaitForExit();
                Check(encoder.ExitCode==0,"encoder failed");
            }
            var decoded = CommandRunner.Run("ffprobe","-v error -count_frames -select_streams v:0 -show_entries stream=nb_read_frames -of csv=p=0 \""+path+"\"",10000);
            Check(decoded.Success && decoded.Output.Trim()=="40","lost frames at bitrate switch: "+decoded.Output);
        }
        finally { File.Delete(path); }
    });
    Test("real ffmpeg packets decode and carry SPS/PPS with both encoder header modes", () =>
    {
        foreach (bool global in new[] { false, true })
        {
            var info = new ProcessStartInfo("ffmpeg", "-hide_banner -loglevel error -f lavfi -i testsrc2=size=128x96:rate=30 -frames:v 30 -c:v libx264 -preset ultrafast -tune zerolatency -profile:v main -pix_fmt yuv420p -bf 0 "
                + (global ? "-flags +global_header -bsf:v dump_extra=freq=keyframe,h264_metadata=aud=insert" : "-bsf:v h264_metadata=aud=insert")
                + " -flush_packets 1 -f avi pipe:1") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var encoder = Process.Start(info);
            var errors = encoder.StandardError.ReadToEndAsync();
            var reader = new AviFrameReader(encoder.StandardOutput.BaseStream);
            using var raw = new MemoryStream();
            int count = 0;
            byte[] packet;
            while ((packet = reader.ReadFrame()) != null) { count++; raw.Write(packet); }
            encoder.WaitForExit();
            Check(encoder.ExitCode == 0 && count == 30, "encoder lost frames: " + count + " " + errors.Result);
            string path = Path.Combine(Path.GetTempPath(), "secondmonitor-" + Guid.NewGuid() + ".h264");
            try
            {
                File.WriteAllBytes(path, raw.ToArray());
                var decoded = CommandRunner.Run("ffmpeg", "-hide_banner -loglevel error -xerror -i \"" + path + "\" -f null -", 10000);
                Check(decoded.Success && decoded.Output.Length == 0, "tablet payload not decodable: " + decoded.Output);
                var probe = CommandRunner.Run("ffprobe", "-v error -count_frames -select_streams v:0 -show_entries stream=nb_read_frames -of csv=p=0 \"" + path + "\"", 10000);
                Check(probe.Success && probe.Output.Trim() == "30", "decoded frame count: " + probe.Output);
            }
            finally { File.Delete(path); }
        }
    });
    Test("real ffmpeg delivers a single frame before a second input frame or EOF", () =>
    {
        var info = new ProcessStartInfo("ffmpeg", "-hide_banner -loglevel error -f rawvideo -pix_fmt bgra -video_size 128x96 -framerate 30 -i - -c:v libx264 -preset ultrafast -tune zerolatency -profile:v main -pix_fmt yuv420p -bf 0 -bsf:v h264_metadata=aud=insert -flush_packets 1 -f avi pipe:1")
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var encoder = Process.Start(info);
        var error = encoder.StandardError.ReadToEndAsync();
        try
        {
            encoder.StandardInput.BaseStream.Write(new byte[128 * 96 * 4]);
            encoder.StandardInput.BaseStream.Flush();
            var frame = Task.Run(() => new AviFrameReader(encoder.StandardOutput.BaseStream).ReadFrame());
            Check(frame.Wait(3000) && frame.Result.Length > 0, "first frame buffered until future input");
        }
        finally { encoder.Kill(true); encoder.WaitForExit(); }
    });
}
Console.WriteLine($"{passed} passed, {failed} failed" + (args.Contains("--ffmpeg") ? "" : "; ffmpeg integration unrun (pass --ffmpeg to include)"));
return failed == 0 ? 0 : 1;

sealed class FragmentedStream(byte[] bytes) : Stream
{
    readonly MemoryStream inner = new(bytes);
    public override bool CanRead => true;
    public override bool CanWrite => false;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(3, count));
    public override int Read(Span<byte> buffer) => inner.Read(buffer[..Math.Min(3, buffer.Length)]);
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

sealed class FakeSession(string serial) : IStreamSession
{
    public event Action<string> Log;
    public event Action<string> Status { add { } remove { } }
    public event Action<HealthSample> Stats { add { } remove { } }
    public string DeviceSerial { get; set; } = serial;
    public bool StartResult = true, ClosedTablet;
    public int Stops, DisplayChanges, ShutdownPreparations;
    public ManualResetEventSlim StopEntered, StopRelease;
    public AppSettings StartedSettings;
    public MonitorTarget StartedMonitor;
    public bool Start(AppSettings settings, MonitorTarget screen)
    {
        StartedSettings = settings;
        StartedMonitor = screen;
        return StartResult;
    }
    public void Stop() { Stops++; StopEntered?.Set(); StopRelease?.Wait(3000); }
    public void Emit(string message) => Log?.Invoke(message);
    public void SayGoodbye() { }
    public void PrepareForShutdown() => ShutdownPreparations++;
    public void DisplayChanged() => DisplayChanges++;
    public bool OpenTabletApp() => true;
    public void CloseTabletApp() => ClosedTablet = true;
}

sealed class FakeMonitorConfiguration : IMonitorConfiguration
{
    public DesktopMonitor[] Monitors = [
        new() { DeviceName = "primary", Primary = true, Attached = true },
        new() { DeviceName = "secondary", Attached = true },
        new() { DeviceName = "other", Attached = true }
    ];
    public List<string> Changes = new();
    public bool Succeed = true;
    public DesktopMonitor[] List() => Monitors;
    public bool SetConnected(string name, bool connected, out string message)
    {
        Changes.Add(name + ":" + connected);
        message = Succeed ? "done" : "Windows refused the display configuration";
        if (Succeed) Monitors.Single(x => x.DeviceName == name).Attached = connected;
        return Succeed;
    }
}

sealed class FakeDisplayApi : DisplayTopology.IApi
{
    public DisplayTopology.Snapshot Current, All, Applied;
    public List<bool> Calls = new();
    public int Error;
    public Action AfterValidate;
    static DisplayTopology.DisplayPath Path(uint source, uint target, bool active = true) => new() {
        Source = new() { Id = source, ModeIndex = source == 0 ? 0u : 1u },
        Target = new() { Id = target, Available = 1, ModeIndex = DisplayTopology.InvalidMode }, Flags = active ? 1u : 0u
    };
    public FakeDisplayApi()
    {
        Current = new() { Paths = [Path(0, 100), Path(1, 102)], Modes = [
            new() { Type = 1, Id = 0, Data = new() { Width = 1920, Height = 1080, PixelFormat = 4 } },
            new() { Type = 1, Id = 1, Data = new() { Width = 800, Height = 600, PixelFormat = 4, X = 1920, Y = 500 } }
        ] };
        All = new() { Paths = Current.Paths.Concat(Enumerable.Range(2, 6).Select(i => Path((uint)i, 101, false)))
            .Append(new() { Source = new() { Id = 8 }, Target = new() { Id = 500, Available = 0 } }).ToArray(), Modes = [] };
    }
    public DesktopMonitor[] Gdi() => [
        new() { DeviceName = "DISPLAY1", Primary = true, Attached = true, Bounds = new(0, 0, 1920, 1080) },
        new() { DeviceName = "DISPLAY2", Attached = true, Bounds = new(1920, 500, 800, 600) },
        ..Enumerable.Range(3, 7).Select(i => new DesktopMonitor { DeviceName = "DISPLAY" + i })
    ];
    public DisplayTopology.Snapshot Query(bool activeOnly) => new() {
        Paths = (activeOnly ? Current : All).Paths.ToArray(), Modes = (activeOnly ? Current : All).Modes.ToArray()
    };
    public string Identity(DisplayTopology.Target target) => "monitor-" + target.Id;
    public string SourceName(DisplayTopology.Source source) => "DISPLAY" + (source.Id + 1);
    public DisplayTopology.Mode PreferredSource(DisplayTopology.DisplayPath path) => new() {
        Type = 1, Id = path.Source.Id, Adapter = path.Source.Adapter, Data = new() { Width = 1280, Height = 800, PixelFormat = 4 }
    };
    public int Set(DisplayTopology.Snapshot snapshot, bool validate)
    {
        Calls.Add(validate);
        if (validate) AfterValidate?.Invoke();
        else Applied = snapshot;
        return Error;
    }
}
