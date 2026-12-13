using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MainForm
{
    // Paint the parent and child windows as a single frame. Buffering the form
    // alone still exposes the individual controls while their colors change.
    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_COMPOSITED = 0x02000000;
            var parameters = base.CreateParams;
            parameters.ExStyle |= WS_EX_COMPOSITED;
            return parameters;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);

    bool CanAnimate()
    {
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        return Visible && WindowState != FormWindowState.Minimized &&
            (!SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out int enabled, 0) || enabled != 0);
    }

    readonly Timer motion = new Timer { Interval = 15 };
    long scrollStart, themeStart;
    int scrollFrom, lastScroll;
    double scrollTarget, themeFrom;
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
        int current = -AutoScrollPosition.Y;
        // Accumulate smaller trackpad deltas, but reverse immediately on direction changes.
        bool continuing = scrolling && current == lastScroll && (scrollTarget-current)*delta > 0;
        if (continuing && lastScroll == scrollFrom)
        {
            // Coalesce input received between frames without restarting the timer.
            scrollTarget = Math.Clamp(scrollTarget + delta, 0, ScrollLimit);
            return;
        }
        ScrollTo((continuing ? scrollTarget : current) + delta);
    }

    void Reveal(Control control)
    {
        if (VScroll) ScrollTo(-ScrollToControl(control).Y);
        else if (HScroll) ScrollControlIntoView(control);
    }

    void ScrollTo(double target)
    {
        scrollFrom = lastScroll = -AutoScrollPosition.Y;
        scrollTarget = Math.Clamp(target, 0, ScrollLimit);
        scrolling = scrollFrom != scrollTarget && CanAnimate();
        if (!scrolling)
        {
            AutoScrollPosition = new Point(-AutoScrollPosition.X, (int)Math.Round(scrollTarget));
            return;
        }
        scrollStart = Environment.TickCount64;
        motion.Start();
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
        long now = Environment.TickCount64;
        // Let a scrollbar drag, keyboard navigation or a collapsed section take over.
        if (scrolling && (!VScroll || lastScroll != -AutoScrollPosition.Y)) scrolling = false;
        if (scrolling)
        {
            double t = Math.Min(1, (now - scrollStart) / 165.0);
            double remaining = Math.Pow(1-t, 3);
            lastScroll = Math.Min(ScrollLimit, (int)Math.Round(scrollTarget + (scrollFrom-scrollTarget)*remaining));
            AutoScrollPosition = new Point(-AutoScrollPosition.X, lastScroll);
            scrolling = t < 1 && lastScroll != (int)Math.Round(scrollTarget);
        }
        if (fading)
        {
            double t = Math.Min(1, (now - themeStart) / 220.0);
            double ease = t*t*(3-2*t);
            double target = dark.Checked ? 1 : 0;
            ApplyTheme(themeFrom + (target-themeFrom)*ease);
            fading = t < 1;
        }
        if (!scrolling && !fading) motion.Stop();
    }
}
