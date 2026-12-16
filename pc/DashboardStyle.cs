using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The form owns the palette. Use the same surfaces and focus treatment for both themes.
sealed class DashboardStyle(double darkness)
{
    public static readonly DashboardStyle Light = new(0);
    public static readonly DashboardStyle Dark = new(1);
    public readonly double Darkness = darkness;

    public static Color Blend(double fraction, int light, int dark)
    {
        int Channel(int shift)
        {
            int from = (light >> shift) & 255, to = (dark >> shift) & 255;
            return (int)Math.Round(from + (to-from)*fraction);
        }
        return Color.FromArgb(Channel(16), Channel(8), Channel(0));
    }
    public readonly Color Canvas = Blend(darkness, 0xFFFFFF, 0x171B22);
    public readonly Color Ink = Blend(darkness, 0x182336, 0xF1F5FB);
    public readonly Color Muted = Blend(darkness, 0x52627A, 0xB0BDCE);
    public readonly Color Surface = Blend(darkness, 0xF2F5F9, 0x242B36);
    public readonly Color Secondary = Blend(darkness, 0xE9EFF6, 0x303948);
    public readonly Color Hover = Blend(darkness, 0xDCE6F3, 0x3D4B60);
    public readonly Color Disabled = Blend(darkness, 0x65748B, 0x98A6BB);
    public readonly Color Line = Blend(darkness, 0xE2E8F0, 0x374151);
    public readonly Color Accent = Blend(darkness, 0x245BD0, 0x8AB6FF);
    public readonly Color Primary = Blend(darkness, 0x245BD0, 0x3369D5);
    public readonly Color Live = Blend(darkness, 0x06966D, 0x51DAAD);
    public readonly Color Monitor = Blend(darkness, 0x60738E, 0x485973);

    public static void Round(Graphics g, Rectangle rect, int radius, Color color, Color? outline = null)
    {
        if (rect.Width < 2 || rect.Height < 2) return;
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1),
            new Size(Math.Min(radius, rect.Width / 2), Math.Min(radius, rect.Height / 2)));
        using var fill = new SolidBrush(color);
        g.FillPath(fill, path);
        if (outline.HasValue)
        {
            using var pen = new Pen(outline.Value, 1.5f);
            g.DrawPath(pen, path);
        }
        g.SmoothingMode = mode;
    }

    public static void Chevron(Graphics g, Color ink, int x, int y, int r, bool right = false)
    {
        using var pen = new Pen(ink, r * .42f) { LineJoin = LineJoin.Round };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (right) g.DrawLines(pen, new Point[] { new(x-r/2,y-r), new(x+r/2,y), new(x-r/2,y+r) });
        else g.DrawLines(pen, new Point[] { new(x-r,y-r/2), new(x,y+r/2), new(x+r,y-r/2) });
    }
}

// Buffer each painted surface locally. Compositing the entire scrolling form
// makes Windows wait for every descendant window to paint on each scroll.
sealed class DashboardPanel : Panel
{
    public DashboardPanel() => DoubleBuffered = true;
}

sealed class DashboardLayout : FlowLayoutPanel
{
    public DashboardLayout() => DoubleBuffered = true;
}

enum ButtonKind { Secondary, Start, Stop, Disclosure, Menu }

sealed class DashboardButton : Button
{
    public DashboardStyle Style = DashboardStyle.Light;
    public readonly ButtonKind Kind;
    public bool Expanded;
    bool hover, pressed;

    public DashboardButton(ButtonKind kind = ButtonKind.Secondary)
    {
        Kind = kind;
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Style.Canvas);
        bool primary = Kind is ButtonKind.Start or ButtonKind.Stop;
        bool disclosure = Kind == ButtonKind.Disclosure;
        Color bg = primary ? Style.Primary : disclosure ? Style.Canvas : Style.Secondary;
        Color ink = primary ? Color.White : Style.Ink;
        if (!Enabled) { bg = Style.Surface; ink = Style.Disabled; }
        else if (pressed && hover) bg = primary ? ControlPaint.Dark(bg, .15f) : Style.Line;
        else if (hover) bg = primary ? Color.FromArgb(29, 78, 183) : disclosure ? Style.Surface : Style.Hover;
        int unit = Math.Max(3, DeviceDpi / 24);
        var box = ClientRectangle;
        box.Inflate(-1, -1);
        DashboardStyle.Round(g, box, 2*unit, bg);
        if (Focused && ShowFocusCues)
        {
            using var cue = new SolidBrush(primary ? ink : Style.Accent);
            g.FillRectangle(cue, 3*unit, Height-unit-1, Width-6*unit, unit/2);
        }

        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        if (disclosure)
        {
            DashboardStyle.Chevron(g, ink, 3*unit, Height/2, unit, !Expanded);
            box.X += 6*unit;
            box.Width -= 6*unit;
        }
        else
        {
            flags |= TextFormatFlags.HorizontalCenter;
            if (Kind == ButtonKind.Menu)
            {
                box.Width -= 4*unit;
                DashboardStyle.Chevron(g, ink, Width-5*unit, Height/2, unit);
            }
            if (primary)
            {
                int x = (Width - TextRenderer.MeasureText(g, Text, Font).Width)/2 - 3*unit;
                int y = Height/2;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(ink);
                if (Kind == ButtonKind.Start)
                    g.FillPolygon(brush, new Point[] { new(x, y-unit-1), new(x+2*unit+1,y), new(x,y+unit+1) });
                else g.FillRectangle(brush, x, y-unit, 2*unit, 2*unit);
                box.X += 4*unit;
                box.Width -= 4*unit;
            }
        }
        TextRenderer.DrawText(g, Text, Font, box, ink, flags);
    }
}

// Keep the native list, selection model, keyboard navigation and accessibility.
sealed class DashboardCombo : ComboBox
{
    public DashboardStyle Style = DashboardStyle.Light;
    public DashboardCombo()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        ItemHeight = LogicalToDeviceUnits(28);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = true;
    }

    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = LogicalToDeviceUnits(28);
    }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = LogicalToDeviceUnits(28);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Style.Canvas);
        var rect = Rectangle.Inflate(ClientRectangle, -1, -1);
        int pad = LogicalToDeviceUnits(10);
        Color bg = Enabled && ClientRectangle.Contains(PointToClient(MousePosition)) ? Style.Secondary : Style.Surface;
        DashboardStyle.Round(g, rect, LogicalToDeviceUnits(7), bg, Focused ? Style.Accent : null);
        rect.X += pad;
        rect.Width -= pad*4;
        TextRenderer.DrawText(g, Text, Font, rect, Enabled ? Style.Ink : Style.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Enabled) DashboardStyle.Chevron(g, Style.Muted, Width-2*pad, Height/2, LogicalToDeviceUnits(4));
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        using var fill = new SolidBrush(e.State.HasFlag(DrawItemState.Selected) ? Style.Hover : Style.Canvas);
        e.Graphics.FillRectangle(fill, e.Bounds);
        var rect = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(8), 0);
        TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, rect, Style.Ink,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

sealed class DashboardMenu(DashboardStyle style) : ToolStripProfessionalRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(style.Canvas);
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(style.Line);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width-1, e.ToolStrip.Height-1);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Selected)
            DashboardStyle.Round(e.Graphics, Rectangle.Inflate(new Rectangle(Point.Empty, e.Item.Size), -3, -1), 5, style.Secondary);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = style.Muted;
        base.OnRenderArrow(e);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // WinForms gives padded dropdowns a text box above the row's midpoint.
        // Keep its horizontal space for checkmarks and submenu arrows.
        var text = e.TextRectangle;
        e.TextRectangle = new Rectangle(text.X, 0, text.Width, e.Item.Height);
        e.TextFormat = (e.TextFormat & ~TextFormatFlags.Bottom) |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        e.TextColor = e.Item.Enabled ? style.Ink : style.Muted;
        base.OnRenderItemText(e);
    }
}

sealed class DashboardCheck : CheckBox
{
    public DashboardStyle Style = DashboardStyle.Light;
    public bool Switch;

    public DashboardCheck()
    {
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Style.Canvas);
        int size = LogicalToDeviceUnits(Switch ? 18 : 16);
        int gap = LogicalToDeviceUnits(8);
        var box = new Rectangle(1, (Height-size)/2, Switch ? size*2 : size, size);
        var text = new Rectangle(box.Right+gap, 0, Width-box.Right-gap, Height);
        if (Switch)
        {
            box.X = Width-box.Width-2;
            text.X = 0;
            float diameter = box.Height;
            float cy = Height/2f;
            float left = box.X + diameter/2;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var track = new Pen(DashboardStyle.Blend(Style.Darkness,0x65748B,0x3369D5), diameter) {
                StartCap = LineCap.Round, EndCap = LineCap.Round
            };
            g.DrawLine(track,left,cy,left+diameter,cy);
            float radius = diameter/3;
            float cx = left + (float)Style.Darkness*diameter;
            g.FillEllipse(Brushes.White,cx-radius,cy-radius,2*radius,2*radius);
        }
        else
        {
            var ink = Enabled ? Style.Primary : Style.Muted;
            DashboardStyle.Round(g, box, size/4, Checked ? ink : Style.Canvas, Checked ? null : Style.Muted);
            if (Checked)
            {
                using var pen = new Pen(Color.White, size/8f) { LineJoin = LineJoin.Round };
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLines(pen, new PointF[] {
                    new(box.X+size*.20f,box.Y+size*.49f), new(box.X+size*.42f,box.Y+size*.70f),
                    new(box.X+size*.78f,box.Y+size*.28f) });
            }
        }
        TextRenderer.DrawText(g, Text, Font, text, Enabled ? Style.Ink : Style.Muted,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            (Switch ? TextFormatFlags.Right : TextFormatFlags.Left));
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, text, Style.Ink, Style.Canvas);
    }
}
