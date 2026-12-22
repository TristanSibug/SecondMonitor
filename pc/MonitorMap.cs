using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// During a scroll Windows exposes strips of the map. Present the finished
// diagram in one blit instead of erasing and rebuilding it for each strip.
sealed class MonitorMap : Control
{
    DesktopMonitor[] screens;
    int selectedIndex = -1;
    DashboardStyle style = DashboardStyle.Light;
    Bitmap frame;
    public event Action<int> Selected;
    readonly ToolTip hint = new();
    Rectangle[] targets = Array.Empty<Rectangle>();
    int hovered = -1;

    int Hit(Point location) => Array.FindIndex(targets, r => r.Contains(location));

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int i = Hit(e.Location);
        if (e.Button == MouseButtons.Left && i >= 0) Selected?.Invoke(i);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = Hit(e.Location);
        if (i == hovered) return;
        hovered = i;
        Cursor = i < 0 ? Cursors.Default : Cursors.Hand;
        if (i < 0) { hint.SetToolTip(this,null); return; }
        var display = screens[i];
        var mode = DisplayModes.GetCurrent(display.DeviceName);
        hint.SetToolTip(this,$"{display.DeviceName} • {display.Connection} • Connected\n"+
            $"{display.Bounds.Width} × {display.Bounds.Height} • {mode?.Hz.ToString() ?? "?"} Hz");
    }

    bool dirty = true;

    public MonitorMap()
    {
        TabStop = false;
        AccessibleName = "Windows display arrangement";
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void SetDisplays(DesktopMonitor[] displays, int selected, DashboardStyle palette)
    {
        if (screens == displays && selectedIndex == selected && style == palette) return;
        if (screens != displays)
        {
            hovered = -1;
            targets = Array.Empty<Rectangle>();
            hint.SetToolTip(this,null);
        }
        screens = displays;
        selectedIndex = selected;
        style = palette;
        dirty = true;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width == 0 || Height == 0) return;
        if (frame == null || frame.Size != ClientSize || frame.HorizontalResolution != DeviceDpi)
        {
            frame?.Dispose();
            frame = new Bitmap(ClientSize.Width, ClientSize.Height);
            frame.SetResolution(DeviceDpi, DeviceDpi);
            dirty = true;
        }
        if (dirty)
        {
            using var g = Graphics.FromImage(frame);
            g.Clear(style.Canvas);
            DrawScreens(g);
            dirty = false;
        }
        e.Graphics.DrawImageUnscaled(frame, Point.Empty);
        base.OnPaint(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { hint.Dispose(); frame?.Dispose(); }
        base.Dispose(disposing);
    }

    void DrawScreens(Graphics g)
    {
        int gap = LogicalToDeviceUnits(16);
        DashboardStyle.Round(g, ClientRectangle, gap*3/4, style.Surface);
        using var dot = new SolidBrush(style.Line);
        for (int x = gap; x < Width-4; x += gap)
            for (int y = gap; y < Height-4; y += gap)
                g.FillEllipse(dot, x, y, 2, 2);
        if (screens == null) return;
        targets = new Rectangle[screens.Length];
        var active = screens.Where(s => s.Attached && !s.Bounds.IsEmpty).ToArray();
        if (active.Length == 0)
        {
            TextRenderer.DrawText(g, "No active displays", Font, ClientRectangle, style.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        Rectangle all = active.Select(s => s.Bounds).Aggregate(Rectangle.Union);
        float scale = Math.Min((Width-2f*gap)/all.Width, (Height-2f*gap)/all.Height);
        using var label = new Font("Segoe UI Semibold", 11);
        using var dimensions = new Font("Segoe UI", 8.5f);
        for (int i=0; i<screens.Length; i++)
        {
            var s = screens[i];
            if (!s.Attached) continue;
            Rectangle r = Rectangle.Round(new RectangleF((Width-all.Width*scale)/2 + (s.Bounds.X-all.X)*scale,
                (Height-all.Height*scale)/2 + (s.Bounds.Y-all.Y)*scale,s.Bounds.Width*scale,s.Bounds.Height*scale));
            r.Inflate(-gap/8,-gap/8);
            if (r.Width <= 0 || r.Height <= 0) continue;
            targets[i] = r;
            DashboardStyle.Round(g, r, gap/2, i == selectedIndex ? style.Primary : style.Monitor);
            string caption = s.Primary && r.Width > 4*gap ? i + "  Main" : i.ToString();
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            string size = $"{s.Bounds.Width} × {s.Bounds.Height}";
            var text = r;
            if (r.Height >= LogicalToDeviceUnits(46) && r.Width >= TextRenderer.MeasureText(g,size,dimensions).Width+gap/2)
            {
                text.Y += LogicalToDeviceUnits(11);
                TextRenderer.DrawText(g,size,dimensions,text,Color.White,flags);
                text.Y -= LogicalToDeviceUnits(20);
            }
            TextRenderer.DrawText(g,caption,label,text,Color.White,flags);
        }
    }
}
