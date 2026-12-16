using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Only persistent problems need an extra row for advice.
sealed class PerformancePanel : Control
{
    readonly StreamHealth health = new();
    readonly ToolTip tips = new() { AutoPopDelay = 15000 };
    public DashboardStyle Style = DashboardStyle.Light;
    public string Summary { get; private set; } = "";
    bool HasData => health.Count != 0;

    const int CompactHeight = 194;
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
        Size = new Size(544,CompactHeight);
        Margin = new Padding(0,14,0,0);
    }

    public void Reset()
    {
        health.Clear();
        Summary = Details = AccessibleDescription = "";
        Visible = false;
    }

    public void UpdateSample(HealthSample sample)
    {
        health.Add(sample);
        RefreshReadings();
        Visible = true;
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
        Height = D(CompactHeight+(health.Advice.Length == 0 ? 0 : 38));
        Invalidate();
    }

    int D(int value) => LogicalToDeviceUnits(value);
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!HasData) return;
        int col = Math.Clamp((e.X-D(18))*Columns/Math.Max(1,Width-D(36)),0,Columns-1);
        string text = e.Y >= D(133) && e.Y < D(CompactHeight)
            ? Help[col]
            : e.Y >= D(48) && e.Y < D(133)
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
        DashboardStyle.Round(g,ClientRectangle,D(14),Style.Surface);
        int pad = D(18), inner = Width-pad*2;
        using var caption = new Font("Segoe UI",D(13),FontStyle.Regular,GraphicsUnit.Pixel);
        using var value = new Font("Segoe UI Semibold",D(17),FontStyle.Regular,GraphicsUnit.Pixel);
        using var large = new Font("Segoe UI Semibold",D(26),FontStyle.Regular,GraphicsUnit.Pixel);
        void Label(string text,Font font,Color color,int x,int y,int width,int height,bool right = false)
        {
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (right) flags |= TextFormatFlags.Right;
            TextRenderer.DrawText(g,text,font,new Rectangle(x,D(y),width,D(height)),color,flags);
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
        Dot(status,pad+D(5),25,5);
        Label(health.Title,value,Style.Ink,pad+D(18),10,inner/2-D(18),30);
        Label(Source,caption,Style.Muted,pad+inner/2,12,inner/2,26,true);

        int col = inner/4;
        for (int i=0;i<(HasTablet ? 2 : 1);i++)
        {
            int x = pad+col*i;
            Dot(i == 0 ? Style.Accent : teal,x+D(4),65,4);
            Label(i == 0 ? "PC FPS" : "Tablet FPS",caption,Style.Muted,x+D(15),53,col-D(20),23);
            Label(i == 0 ? PcFps : TabletFps,large,Style.Ink,x,76,col-D(6),36);
        }

        int left = pad+(HasTablet ? 2 : 1)*col;
        int plotWidth = Width-pad-left;
        Label($"Target {health.Latest.Pc.Fps} FPS",caption,Style.Muted,left,48,plotWidth,20,true);
        Plot(g,new Rectangle(left,D(74),plotWidth,D(34)),teal);
        using var line = new Pen(Style.Line,Math.Max(1,D(1)));
        g.DrawLine(line,pad,D(125),Width-pad,D(125));
        col = inner/Columns;
        for (int i=0;i<Columns;i++)
        {
            int x = pad+col*i;
            const int top = 136;
            Label(Labels[i],caption,Style.Muted,x,top,col-D(4),20);
            Label(values[i],value,Style.Ink,x,top+19,col-D(4),26);
        }
        if (health.Advice.Length > 0)
        {
            g.DrawLine(line,pad,D(191),Width-pad,D(191));
            Label(health.Advice,caption,Style.Ink,pad,196,inner,30);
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
