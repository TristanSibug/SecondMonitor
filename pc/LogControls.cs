using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MainForm
{
    readonly ActivityLog activity = new();
    readonly Panel logSection = new DashboardPanel { Width = 544, Height = 174, Margin = new Padding(0,8,0,0) };
    readonly DashboardButton useCpu = new() { Text = "Use CPU", Visible = false };
    CheckBox technicalLog;

    void BuildLog()
    {
        Controls.Add(logSection);
        logSection.Visible = false;
        technicalLog = AddCheck(logSection,"Technical details",0,4);
        technicalLog.Width = 202;
        technicalLog.CheckedChanged += (_,_) => RefreshLog();
        var copy = new DashboardButton { Text = "Copy log" };
        var clear = new DashboardButton { Text = "Clear" };
        logSection.Controls.AddRange(new Control[] { useCpu,copy,clear,logBox });
        useCpu.SetBounds(220,0,104,34);
        copy.SetBounds(334,0,104,34);
        clear.SetBounds(448,0,96,34);
        foreach (var button in new[] { useCpu,copy,clear }) button.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        logBox.Top = 44;
        logBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        copy.Click += (_,_) => {
            if (logBox.TextLength == 0) { Notify("No visible entries to copy"); return; }
            try { Clipboard.SetText(logBox.Text); Notify("Visible log copied"); }
            catch (ExternalException) { Notify("Clipboard busy. Try copying again."); }
        };
        clear.Click += (_,_) => { activity.Clear(); logBox.Clear(); logPreview.Text = ""; useCpu.Visible = false; };
        useCpu.Click += (_,_) => {
            if (!useCpu.Enabled) return;
            captureBox.SelectedIndex = 0;
            encoderBox.SelectedIndex = Array.IndexOf(EncoderCodes,"libx264");
            quality.SelectedIndex = 0;
            activity.DismissCpu();
            useCpu.Visible = false;
            AppendLog("Standard capture and CPU encoding selected. Press Start to test.");
        };
    }

    void RefreshLog()
    {
        logBox.Text = activity.Render(technicalLog.Checked);
        logBox.SelectionStart = logBox.TextLength;
        logBox.ScrollToCaret();
    }
}
