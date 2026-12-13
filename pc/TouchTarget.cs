using System;
using System.Drawing;
using System.Windows.Forms;

// The target receives local Windows pointer events, not tablet-side predictions.
sealed class TouchTarget : Form
{
    Point? last;
    readonly Timer timer = new() { Interval = 60000 };

    public TouchTarget(Rectangle screen)
    {
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        Bounds = screen;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(20,36,34);
        ForeColor = Color.White;
        var close = new Button { Text = "End test", ForeColor = Color.Black, BackColor = Color.White,
            Size = new Size(112,38), Location = new Point(16,16), DialogResult = DialogResult.Cancel };
        close.Click += (_,_) => Close();
        Controls.Add(close);
        CancelButton = close;
        timer.Tick += (_,_) => Close();
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        last = e.Location;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        foreach (int x in new[]{32,ClientSize.Width/2,ClientSize.Width-33})
        foreach (int y in new[]{80,ClientSize.Height/2,ClientSize.Height-33})
            e.Graphics.DrawEllipse(Pens.White,x-20,y-20,40,40);
        string label = "Tap each circle. Esc closes the test. Automatic close after 60 seconds.";
        if (last is Point p)
        {
            e.Graphics.FillEllipse(Brushes.SpringGreen,p.X-8,p.Y-8,16,16);
            Point desktop = PointToScreen(p);
            label = $"Windows received ({desktop.X}, {desktop.Y})   •   Local ({p.X}, {p.Y})";
        }
        TextRenderer.DrawText(e.Graphics,label,Font,new Rectangle(144,12,Math.Max(1,ClientSize.Width-160),44),
            ForeColor,TextFormatFlags.WordBreak);
    }
}
