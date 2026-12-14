using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MainForm
{
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);

    bool CanAnimate()
    {
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        return Visible && WindowState != FormWindowState.Minimized &&
            (!SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out int enabled, 0) || enabled != 0);
    }

    readonly Timer motion = new Timer { Interval = 15 };
    readonly ScrollMotion scroll = new ScrollMotion();
    long lastFrame, themeStart;
    double themeFrom;
    bool scrolling, fading;

    void InitializeMotion()
    {
        motion.Tick += AdvanceMotion;
        Disposed += (_,_) => motion.Dispose();
        Scroll += (_,_) => scrolling = false;
        VisibleChanged += (_,_) => {
            if (Visible || IsDisposed || Disposing) return;
            motion.Stop();
            scrolling = fading = false;
            ApplyTheme();
        };

        // A wheel gesture passing over a closed dropdown or an unfocused
        // number field should move the page without editing the settings.
        foreach (Control field in new Control[] { monitorBox, resolutionBox, quality, encoderBox,
            captureBox, fpsBox, bitrateBox, threadsBox, gpuOutputBox })
        {
            field.MouseWheel += (_, e) => {
                if (field is ComboBox { DroppedDown: true } || field is NumericUpDown { ContainsFocus: true }) return;
                if (VScroll && e is HandledMouseEventArgs wheel) OnMouseWheel(wheel);
            };
        }
    }

    int ScrollLimit => Math.Max(0, DisplayRectangle.Height - ClientSize.Height);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!VScroll) { base.OnMouseWheel(e); return; }
        if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
        int lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0 || e.Delta == 0) return;
        double distance = lines < 0 ? ClientSize.Height : Math.Min(ClientSize.Height, lines * LogicalToDeviceUnits(30));
        double delta = -e.Delta * distance / 120;
        ScrollBy(delta);
    }

    void Reveal(Control control)
    {
        if (VScroll) ScrollBy(AutoScrollPosition.Y - ScrollToControl(control).Y, replace: true);
        else if (HScroll) ScrollControlIntoView(control);
    }

    void ScrollBy(double delta, bool replace = false)
    {
        int current = -AutoScrollPosition.Y;
        if (replace || current != scroll.Offset || (!scrolling && scroll.Moving))
        {
            scroll.Reset(current);
            scrolling = false;
        }
        if (!scrolling) lastFrame = Stopwatch.GetTimestamp();
        scroll.Add(delta, ScrollLimit);
        scrolling = scroll.Moving && CanAnimate();
        if (scrolling) motion.Start();
        else SetOffset(scroll.Finish());
    }

    void SetOffset(int offset)
    {
        if (offset != -AutoScrollPosition.Y)
            AutoScrollPosition = new Point(-AutoScrollPosition.X, offset);
    }

    void ChangeTheme()
    {
        fading = CanAnimate();
        if (!fading) { ApplyTheme(); return; }
        themeFrom = style.Darkness;
        themeStart = Environment.TickCount64;
        motion.Start();
    }

    void AdvanceMotion(object sender, EventArgs args)
    {
        // Let a scrollbar drag, keyboard navigation or a collapsed section take over.
        if (scrolling && (!VScroll || scroll.Offset != -AutoScrollPosition.Y)) scrolling = false;
        if (scrolling)
        {
            long now = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(lastFrame, now).TotalSeconds;
            lastFrame = now;
            SetOffset(scroll.Advance(seconds, ScrollLimit));
            scrolling = scroll.Moving;
        }
        if (fading)
        {
            double t = Math.Min(1, (Environment.TickCount64 - themeStart) / 220.0);
            double ease = t*t*(3-2*t);
            double target = dark.Checked ? 1 : 0;
            ApplyTheme(themeFrom + (target-themeFrom)*ease);
            fading = t < 1;
        }
        if (!scrolling && !fading) motion.Stop();
    }
}
