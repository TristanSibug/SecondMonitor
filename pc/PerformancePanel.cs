using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Both the idle summary and the live chart use the same area on Overview.
sealed class PerformancePanel : Control
{
    readonly StreamHealth health = new();
    readonly ToolTip tips = new() { AutoPopDelay = 15000 };
    public DashboardStyle Style = DashboardStyle.Light;
    public string Summary { get; private set; } = "";
    bool HasData => health.Count != 0;

    public event Action<bool> AvailabilityChanged;
    int MetricsTop => Height-D(health.Advice.Length == 0 ? 132 : 184);
    bool HasTablet => !Stalled && health.Latest.Decoder.HasValue;
    int Columns => HasTablet ? 4 : 3;
    public string Details { get; private set; } = "";
    static readonly string[] Labels = { "Bitrate", "CPU", "Memory", "Skipped frames" };
    static readonly string[] Help = {
        "Video throughput over the last sample.",
        "Second Monitor and FFmpeg CPU use across all logical processors.",
        "Combined working memory of Second Monitor and FFmpeg.",
        "Share of decoded frames skipped by the tablet in its last report. ≈ means an estimate from three seconds of FPS data."
    };
    string[] values = Array.Empty<string>();

    public PerformancePanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw,true);
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "Live performance dashboard";
        Visible = false;
    }

    public void Reset()
    {
        health.Clear();
        Summary = Details = AccessibleDescription = "";
        Visible = false;
        AvailabilityChanged?.Invoke(false);
    }

    public void UpdateSample(HealthSample sample)
    {
        bool first = !HasData;
        health.Add(sample);
        RefreshReadings();
        Visible = true;
        if (first) AvailabilityChanged?.Invoke(true);
    }

    public void CheckFreshness(long now)
    {
        if (health.Expire(now)) RefreshReadings();
    }

    bool Stalled => health.State == HealthState.Stalled;
    string PcFps => Stalled ? "—" : health.Latest.Fps.ToString("F1");
    string TabletFps => Stalled ? "—" : health.Latest.Decoder?.Rendered.ToString() ?? "—";
    string Source => (health.Latest.Pc.Gpu ? "GPU" : "Standard")+"  /  "+health.Latest.Pc.Encoder;

    void RefreshReadings()
    {
        var s = health.Latest;
        string skipped = "—";
        if (s.Decoder is { } report && report.SkipFraction is double fraction)
            skipped = (report.Presented.HasValue ? "" : "≈") + $"{fraction*100:F1}%";
        values = new[] { $"{s.Mbps:F1} Mbps", $"{s.Pc.Cpu:P0}", $"{s.Pc.MemoryMb} MB", skipped };
        if (Stalled) Array.Fill(values,"—");
        string tablet = HasTablet ? $" • Tablet {TabletFps} FPS" : "";
        Summary = $"{health.Title} • {Source} • Target {s.Pc.Fps} FPS • PC {PcFps} FPS{tablet}\n"+
            string.Join(" • ",Labels.Take(Columns).Zip(values,(label,value) => label+" "+value));
        if (health.Advice.Length > 0) Summary += "\n"+health.Advice;
        AccessibleDescription = Summary;
        Details = Stalled ? Summary : Summary+"\n\n"+s.Diagnostics();
        Invalidate();
    }

    int D(int value) => LogicalToDeviceUnits(value);
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!HasData) return;
        int index = (e.Y-MetricsTop)/D(58)*2 + (e.X >= Width/2 ? 1 : 0);
        string text = e.Y >= MetricsTop && e.Y < MetricsTop+D(116)
            ? index < Columns ? Help[index] : ""
            : e.Y >= D(54) && e.Y < MetricsTop
            ? "Last 30 samples. Blue shows frames sent by the PC. Teal shows the latest tablet FPS. Gaps mean no recent tablet report."
            : health.Advice;
        if (tips.GetToolTip(this) != text) tips.SetToolTip(this,text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!HasData || Width <= D(240)) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DashboardStyle.Round(g,ClientRectangle,D(12),Style.Canvas);
        int pad = D(18), inner = Width-pad*2;
        using var caption = new Font("Segoe UI",D(13),FontStyle.Regular,GraphicsUnit.Pixel);
        using var value = new Font("Segoe UI Semibold",D(17),FontStyle.Regular,GraphicsUnit.Pixel);
        using var large = new Font("Segoe UI Semibold",D(26),FontStyle.Regular,GraphicsUnit.Pixel);
        void Label(string text,Font font,Color color,int x,int y,int width,int height,bool right = false)
        {
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (right) flags |= TextFormatFlags.Right;
            TextRenderer.DrawText(g,text,font,new Rectangle(x,y,width,D(height)),color,flags);
        }
        void Dot(Color color,int x,int y,int radius)
        {
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush,x-D(radius),D(y)-D(radius),2*D(radius),2*D(radius));
        }

        Color teal = DashboardStyle.Blend(Style.Darkness,0x007C72,0x5EDAC3);
        Color status = health.State switch {
            HealthState.Measuring => Style.Muted,
            HealthState.Stable => Style.Live,
            HealthState.Minor => DashboardStyle.Blend(Style.Darkness,0xB38400,0xF3D16B),
            HealthState.Usb or HealthState.Stalled => DashboardStyle.Blend(Style.Darkness,0xBE3543,0xFF828D),
            _ => DashboardStyle.Blend(Style.Darkness,0xA04C08,0xFFBD74)
        };
        Dot(status,pad+D(5),26,5);
        Label(health.Title,value,Style.Ink,pad+D(18),D(11),inner-D(18),30);
        Label(Source,caption,Style.Muted,pad,D(42),inner,22);

        int col = inner/2;
        for (int i=0;i<(HasTablet ? 2 : 1);i++)
        {
            int x = pad+col*i;
            Dot(i == 0 ? Style.Accent : teal,x+D(4),88,4);
            Label(i == 0 ? "PC FPS" : "Tablet FPS",caption,Style.Muted,x+D(15),D(76),col-D(20),23);
            Label(i == 0 ? PcFps : TabletFps,large,Style.Ink,x,D(100),col-D(6),36);
        }
        Label($"Target {health.Latest.Pc.Fps} FPS",caption,Style.Muted,pad,D(138),inner,20,true);
        int top = MetricsTop;
        Plot(g,new Rectangle(pad,D(166),inner,Math.Max(D(22),top-D(192))),teal);
        using var line = new Pen(Style.Line,Math.Max(1,D(1)));
        g.DrawLine(line,pad,top-D(10),Width-pad,top-D(10));
        for (int i=0;i<Columns;i++)
        {
            int x = pad+col*(i%2), y = top+(i/2)*D(58);
            Label(Labels[i],caption,Style.Muted,x,y,col-D(4),20);
            Label(values[i],value,Style.Ink,x,y+D(20),col-D(4),26);
        }
        if (health.Advice.Length > 0)
        {
            g.DrawLine(line,pad,Height-D(66),Width-pad,Height-D(66));
            TextRenderer.DrawText(g,health.Advice,caption,new Rectangle(pad,Height-D(58),inner,D(53)),Style.Ink,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
        }
    }

    void Plot(Graphics g, Rectangle area, Color teal)
    {
        using var guide = new Pen(Style.Line,Math.Max(1,D(1))) { DashStyle = DashStyle.Dash };
        g.DrawLine(guide,area.Left,area.Top,area.Right,area.Top);
        g.DrawLine(guide,area.Left,area.Bottom,area.Right,area.Bottom);
        if (Stalled) return;
        void Series(bool tablet)
        {
            using var stroke = new Pen(tablet ? teal : Style.Accent, D(2)) {
                LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round
            };
            if (tablet) stroke.DashStyle = DashStyle.Dash;
            using var fill = new SolidBrush(stroke.Color);
            PointF? previous = null;
            for (int i=health.Count-1;i>=0;i--)
            {
                var s = health.Recent(i);
                double? fps = tablet ? s.Decoder?.Rendered : s.Fps;
                if (!fps.HasValue) { previous = null; continue; }
                var point = new PointF(area.Right-i*area.Width/(float)(StreamHealth.Capacity-1),
                    area.Bottom-(float)Math.Clamp(fps.Value/s.Pc.Fps,0,1)*area.Height);
                if (previous is PointF p) g.DrawLine(stroke,p,point);
                if (i == 0 || previous == null)
                {
                    int radius = D(tablet ? 2 : 3);
                    g.FillEllipse(fill,point.X-radius,point.Y-radius,2*radius,2*radius);
                }
                previous = point;
            }
        }
        Series(false);
        if (HasTablet) Series(true);
    }
}
