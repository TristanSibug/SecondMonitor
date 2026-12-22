using System;
using System.Collections.Generic;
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

    readonly HashSet<DashboardCheck> slides = new();

    void SlideSwitch(object sender, EventArgs args)
    {
        var toggle = (DashboardCheck)sender;
        long now = Environment.TickCount64;
        if (!toggle.Visible || !toggle.Enabled || loading || !CanAnimate())
        {
            slides.Remove(toggle);
            toggle.AdvanceSlide(now,finish:true);
            return;
        }
        toggle.BeginSlide(now);
        slides.Add(toggle);
        motion.Start();
    }

    void InitializeMotion()
    {
        motion.Tick += AdvanceMotion;
        Disposed += (_,_) => motion.Dispose();

        VisibleChanged += (_,_) => {
            if (Visible || IsDisposed || Disposing) return;
            FinishSections();
            foreach (var toggle in slides) toggle.AdvanceSlide(0,finish:true);
            slides.Clear();
            motion.Stop();
            scrolling = fading = false;
            ApplyTheme();
        };

        // A wheel gesture passing over a closed dropdown or an unfocused
        // number field should move the page without editing the settings.
        foreach (Control field in new Control[] { monitorBox, resolutionBox, quality, encoderBox,
            captureBox, fpsBox, bitrateBox, threadsBox, gpuOutputBox, audioVolume, audioDelay })
        {
            field.MouseWheel += (_, e) => {
                if (field is ComboBox { DroppedDown: true } || field is NumericUpDown { ContainsFocus: true }) return;
                if (ScrollLimit > 0 && e is HandledMouseEventArgs wheel) OnMouseWheel(wheel);
            };
        }
    }

    int ScrollLimit => AutoScroll ? 0 : Math.Max(0, D(32) + dashboard.Height - viewport.Height);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (AutoScroll || ScrollLimit == 0) { base.OnMouseWheel(e); return; }
        if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
        int lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0 || e.Delta == 0) return;
        double distance = lines < 0 ? viewport.Height : Math.Min(viewport.Height, lines * LogicalToDeviceUnits(30));
        double delta = -e.Delta * distance / 120;
        ScrollBy(delta);
    }

    void ScrollBy(double delta, bool replace = false)
    {
        int current = offset;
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

    void SetOffset(int value)
    {
        if (AutoScroll) return;
        offset = Math.Clamp(value,0,ScrollLimit);
        dashboard.Top = D(16)-offset;
        rail.Visible = ScrollLimit > 0;
        rail.Invalidate();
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
        AdvanceSections();
        if (slides.Count > 0)
        {
            long tick = Environment.TickCount64;
            slides.RemoveWhere(toggle => !toggle.AdvanceSlide(tick,finish:!toggle.Visible));
        }
        // Let a scrollbar drag, keyboard navigation or a collapsed section take over.
        if (scrolling && (ScrollLimit == 0 || scroll.Offset != offset)) scrolling = false;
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
        if (!scrolling && !fading && slides.Count == 0 && sections.Count == 0) motion.Stop();
    }
}
