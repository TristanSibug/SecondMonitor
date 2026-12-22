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
    public readonly Color Page = Blend(darkness, 0xF2F5FA, 0x0F1117);
    public readonly Color Canvas = Blend(darkness, 0xFFFFFF, 0x171B24);
    public readonly Color Selection = Blend(darkness, 0xE5EEFF, 0x213554);
    public readonly Color Ink = Blend(darkness, 0x182336, 0xF1F5FB);
    public readonly Color Muted = Blend(darkness, 0x52627A, 0xB0BDCE);
    public readonly Color Surface = Blend(darkness, 0xF2F5F9, 0x222736);
    public readonly Color Secondary = Blend(darkness, 0xE9EFF6, 0x282F40);
    public readonly Color Hover = Blend(darkness, 0xDCE6F3, 0x3D4B60);
    public readonly Color Disabled = Blend(darkness, 0x65748B, 0x98A6BB);
    public readonly Color Line = Blend(darkness, 0xE2E8F0, 0x323B4D);
    public readonly Color Accent = Blend(darkness, 0x245BD0, 0x8AB6FF);
    public readonly Color Primary = Blend(darkness, 0x245BD0, 0x3068DE);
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

sealed class DashboardCard : Panel
{
    public DashboardStyle Style = DashboardStyle.Light;

    public DashboardCard(string title)
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = title;
        AccessibleRole = AccessibleRole.Grouping;
        var heading = new Label {
            Text = title, AutoSize = true, Font = new Font("Segoe UI Semibold",11),
            Location = new Point(14,13)
        };
        Controls.Add(heading);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Style.Page);
        DashboardStyle.Round(e.Graphics,ClientRectangle,LogicalToDeviceUnits(12),Style.Canvas);
    }
}

enum ButtonKind { Secondary, Start, Stop, Disclosure, Menu, Navigation, Preset }

sealed class DashboardButton : Button
{
    public DashboardStyle Style = DashboardStyle.Light;
    public readonly ButtonKind Kind;
    public bool Expanded, CenterText;
    public string Glyph;
    bool selected;
    [System.ComponentModel.DefaultValue(false)]
    internal bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            AccessibleDescription = value ? "Selected" : "";
            Invalidate();
        }
    }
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
        bool nav = Kind == ButtonKind.Navigation;
        Color bg = primary ? Style.Primary : Selected ? Style.Selection :
            disclosure || nav ? Style.Canvas : Style.Secondary;
        Color ink = primary ? Color.White : Selected ? Style.Accent : nav ? Style.Muted : Style.Ink;
        if (!Enabled && !Selected) { bg = Style.Surface; ink = Style.Disabled; }
        else if (pressed && hover) bg = primary ? ControlPaint.Dark(bg, .15f) : Style.Line;
        else if (Enabled && hover) bg = primary ? Color.FromArgb(29, 78, 183) : disclosure ? Style.Surface : Style.Hover;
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
        if (nav)
        {
            flags |= TextFormatFlags.NoPrefix;
            if (CenterText) flags |= TextFormatFlags.HorizontalCenter;
            else
            {
                using var icon = new Font("Segoe MDL2 Assets",11);
                TextRenderer.DrawText(g,Glyph,icon,new Rectangle(2*unit,0,6*unit,Height),ink,
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                box.X += 9*unit;
                box.Width -= 10*unit;
            }
        }
        else if (disclosure)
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
    public bool ThemeSwitch;
    public string Detail = "";

    public DashboardCheck()
    {
        UseMnemonic = false;
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Style.Canvas);
        int size = LogicalToDeviceUnits(18);
        float left = Width - size*1.5f - 2, cy = Height/2f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color color = Checked ? Style.Primary : DashboardStyle.Blend(Style.Darkness,0x758398,0x56637A);
        if (!Enabled) color = Checked ? DashboardStyle.Blend(Style.Darkness,0x7A97D2,0x416599) : Style.Line;
        using var track = new Pen(color,size) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(track,left,cy,left+size,cy);
        float radius = size*.36f;
        float progress = ThemeSwitch ? (float)Style.Darkness : Checked ? 1 : 0;
        float cx = left+progress*size;
        g.FillEllipse(Brushes.White,cx-radius,cy-radius,2*radius,2*radius);

        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        int width = Width-size*2-LogicalToDeviceUnits(12);
        int h = LogicalToDeviceUnits(23);
        var area = new Rectangle(0,0,width,Height);
        if (Detail.Length > 0)
        {
            area.Y = LogicalToDeviceUnits(10);
            area.Height = h;
            using var small = new Font("Segoe UI",9);
            var detail = new Rectangle(0,area.Bottom+LogicalToDeviceUnits(2),width,Height-area.Bottom-LogicalToDeviceUnits(4));
            TextRenderer.DrawText(g,Detail,small,detail,Style.Muted,flags | TextFormatFlags.WordBreak);
        }
        if (ThemeSwitch) flags |= TextFormatFlags.Right;
        TextRenderer.DrawText(g,Text,Font,area,Enabled ? Style.Ink : Style.Muted,
            flags | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,area,Style.Ink,Style.Canvas);
    }
}

// The existing number field remains the source of truth, including its bounds,
// keyboard editing, disabled state and changes from a preset or a profile.
sealed class DashboardSlider : Control
{
    readonly NumericUpDown field;
    public DashboardStyle Style = DashboardStyle.Light;
    int Inset => LogicalToDeviceUnits(9);

    public DashboardSlider(NumericUpDown source)
    {
        field = source;
        AccessibleName = source.AccessibleName;
        AccessibleRole = AccessibleRole.Slider;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        SetStyle(ControlStyles.Selectable,false);
        Cursor = Cursors.Hand;
        Enabled = field.Enabled;
        field.EnabledChanged += (_,_) => Enabled = field.Enabled;
        field.ValueChanged += (_,_) => Invalidate();
    }

    void Seek(int x)
    {
        decimal ratio = Math.Clamp((x-Inset)/(decimal)Math.Max(1,Width-2*Inset),0,1);
        decimal steps = Math.Round(ratio*(field.Maximum-field.Minimum)/field.Increment);
        field.Value = Math.Clamp(field.Minimum+steps*field.Increment,field.Minimum,field.Maximum);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        field.Focus();
        Capture = true;
        Seek(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) Seek(e.X);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int start = Inset, y = Height/2;
        if (Width <= 2*start) return;
        int x = start+(int)Math.Round((Width-2*start)*(field.Value-field.Minimum)/(field.Maximum-field.Minimum));
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var track = new Pen(Style.Line,LogicalToDeviceUnits(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(track,start,y,Width-start,y);
        track.Color = Enabled ? Style.Primary : Style.Disabled;
        g.DrawLine(track,start,y,x,y);
        int r = LogicalToDeviceUnits(7);
        using var fill = new SolidBrush(Style.Canvas);
        g.FillEllipse(fill,x-r,y-r,2*r,2*r);
        track.Width = LogicalToDeviceUnits(3);
        g.DrawEllipse(track,x-r,y-r,2*r,2*r);
    }
}
