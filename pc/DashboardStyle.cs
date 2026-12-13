using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The form owns the palette. Use the same surfaces and focus treatment for both themes.
sealed class DashboardStyle(bool dark)
{
    public static readonly DashboardStyle Light = new(false);
    static Color Rgb(int value) => Color.FromArgb(255, Color.FromArgb(value));
    public readonly Color Canvas = Rgb(dark ? 0x171B22 : 0xFFFFFF);
    public readonly Color Ink = Rgb(dark ? 0xF1F5FB : 0x182336);
    public readonly Color Muted = Rgb(dark ? 0xB0BDCE : 0x52627A);
    public readonly Color Surface = Rgb(dark ? 0x242B36 : 0xF2F5F9);
    public readonly Color Secondary = Rgb(dark ? 0x303948 : 0xE9EFF6);
    public readonly Color Hover = Rgb(dark ? 0x3D4B60 : 0xDCE6F3);
    public readonly Color Disabled = Rgb(dark ? 0x98A6BB : 0x65748B);
    public readonly Color Line = Rgb(dark ? 0x374151 : 0xE2E8F0);
    public readonly Color Accent = Rgb(dark ? 0x8AB6FF : 0x245BD0);
    public readonly Color Primary = Rgb(dark ? 0x3369D5 : 0x245BD0);
    public readonly Color Live = Rgb(dark ? 0x51DAAD : 0x06966D);
    public readonly Color Monitor = Rgb(dark ? 0x485973 : 0x60738E);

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
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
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
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? style.Ink : style.Muted;
        base.OnRenderItemText(e);
    }
}

sealed class DashboardCheck : CheckBox
{
    public DashboardStyle Style = DashboardStyle.Light;
    public bool Switch;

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
            DashboardStyle.Round(g, box, size/2, Checked ? Style.Primary : Style.Muted);
            int pad = LogicalToDeviceUnits(3);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.White, box.X+pad+(Checked ? size : 0), box.Y+pad, size-2*pad-1, size-2*pad-1);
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
