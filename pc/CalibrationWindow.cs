using System;
using System.Drawing;
using System.Windows.Forms;

// Draw on the monitor being streamed. Only raw events arriving through the
// tablet connection can advance the guide, never local clicks on the PC.
sealed class CalibrationWindow : Form
{
    readonly Calibration calibration;
    readonly Timer timeout = new() { Interval = 250 };
    readonly Func<bool> connected;
    long deadline, nextTap;
    string instruction = "Tap the center of the circle";
    public Point? Result => calibration.Correction();

    public CalibrationWindow(Rectangle bounds, Func<bool> connected)
    {
        this.connected = connected;
        calibration = new(bounds.Size);
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        Bounds = bounds;
        DoubleBuffered = true;
        TopMost = true;
        BackColor = Color.FromArgb(18,29,46);
        ForeColor = Color.White;
        Font = new Font("Segoe UI",14);
        deadline = Environment.TickCount64+60000;
        timeout.Tick += (_,_) => {
            if (!connected() || Environment.TickCount64 >= deadline) Close();
        };
        timeout.Start();
    }

    public void Tap(Point point)
    {
        if (!Visible || IsDisposed || Environment.TickCount64 < nextTap) return;
        nextTap = Environment.TickCount64+320;
        if (!calibration.Tap(point)) instruction = "Missed the target. Tap the circle again";
        else if (calibration.Count == 5) { DialogResult = DialogResult.OK; return; }
        else instruction = "Tap the center of the circle";
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keys)
    {
        if (keys != Keys.Escape) return base.ProcessCmdKey(ref msg,keys);
        Close();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Point p = calibration.Target;
        int r = Math.Clamp(Math.Min(Width,Height)/20,18,60);
        using var outline = new Pen(Color.FromArgb(98,202,255),3);
        g.DrawEllipse(outline,p.X-r,p.Y-r,2*r,2*r);
        g.FillEllipse(Brushes.White,p.X-5,p.Y-5,10,10);
        TextRenderer.DrawText(g,$"{instruction}   •   {calibration.Count+1} / 5\nEsc to cancel",Font,
            new Rectangle(0,Height/4,Width,Height/6),ForeColor,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timeout.Dispose();
        base.Dispose(disposing);
    }
}
