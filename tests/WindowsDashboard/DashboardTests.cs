using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Test-only entry point. Build the actual controls without starting the USB,
// monitor management or saved-settings paths in the normal constructor.
partial class MainForm
{
    MainForm(DesktopMonitor[] displays)
    {
        // Creating the window registers for display power notifications. Those
        // callbacks need a real engine even though this test never starts a run.
        engine = new StreamEngine(_ => throw new InvalidOperationException("Unexpected stream in UI test"));
        settings = new AppSettings();
        BuildDashboard();
        screens = displays;
        monitorBox.Items.AddRange(new[] { "Main", "Tablet" });
        monitorBox.SelectedIndex = 1;
        advanced.Visible = true;
        dark.Checked = true;
        SetRunning(true);
    }

    static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    [STAThread]
    static void Main()
    {
        // Surface exceptions to CI instead of waiting for a modal WinForms dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        AppDomain.CurrentDomain.UnhandledException += (_,args) =>
            Console.Error.WriteLine("::error::" + args.ExceptionObject.ToString().Replace("\r","").Replace("\n","%0A"));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new MainForm(new[] {
            new DesktopMonitor { Attached = true, Primary = true, Bounds = new Rectangle(0,0,1920,1080) },
            new DesktopMonitor { Attached = true, Bounds = new Rectangle(1920,0,1920,1080) }
        });
        form.Show();
        Check(MatchesStartupExe("\"C:\\Program Files\\Second Monitor\\SecondMonitor.exe\"", @"c:\Program Files\Second Monitor\SecondMonitor.exe")
            && !MatchesStartupExe(@"C:\Downloads\SecondMonitor-1.5.3.exe", StartupExe),
            "Windows startup distinguishes the current app from an older portable build");
        foreach (var palette in new[] { DashboardStyle.Light, DashboardStyle.Dark })
        foreach (int height in new[] { 38, 57 })
        {
            using var item = new ToolStripMenuItem("Identify tablet") { AutoSize = false, Size = new Size(220,height) };
            using var row = new Bitmap(item.Width,item.Height);
            using var g = Graphics.FromImage(row);
            g.Clear(palette.Secondary);
            var args = new ToolStripItemTextRenderEventArgs(g,item,item.Text,new Rectangle(12,2,190,20),
                palette.Ink,form.Font,TextFormatFlags.Left);
            new DashboardMenu(palette).DrawItemText(args);
            var ink = Enumerable.Range(0,row.Height).Where(y => Enumerable.Range(0,row.Width)
                .Any(x => Math.Abs(row.GetPixel(x,y).R-palette.Secondary.R) > 40)).ToArray();
            Check(ink.Length > 0 && Math.Abs(ink.First()-(row.Height-1-ink.Last())) <= 4 &&
                args.TextRectangle.Left == 12 && args.TextRectangle.Width == 190,
                $"Menu text sits in the middle of the {height}px highlight and keeps its horizontal inset");
        }
        var menu = form.tools.ContextMenuStrip;
        var top = menu.Items.OfType<ToolStripMenuItem>().ToArray();
        var groups = top.Where(item => item != form.devicesMenu && item.HasDropDownItems).ToArray();
        Check(top.Length == 8 && groups.Length == 4 &&
            groups.SelectMany(g => g.DropDownItems.OfType<ToolStripMenuItem>()).Select(i => i.Text).Distinct().Count() == 14,
            "Tablet and tools keeps all commands in eight rows with four groups");
        form.devices = new[] { "usb0001", "usb0002" };
        form.deviceModels = TabletInfo.DeviceModels("usb0001 device model:SM-T805\nusb0002 device model:Pixel_Tablet\n");
        form.settings.TabletSerial = "usb0003";
        form.settings.TabletModel = "My tablet";
        menu.Show(form.tools,Point.Empty);
        var choices = form.devicesMenu.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        Check(choices.Select(c => c.Text).SequenceEqual(new[]{"Automatic • one tablet only",
            "SM-T805 • 0001", "Pixel Tablet • 0002", "My tablet • 0003 (offline)"}) &&
            choices.Single(c => c.Checked) == choices.Last(), "Tablet menu names connected devices and checks the offline selection");
        form.devices = Array.Empty<string>();
        form.deviceModels.Clear();
        form.settings.TabletSerial = form.settings.TabletModel = "";
        foreach (var group in groups)
        {
            group.ShowDropDown();
            Check(group.DropDown.Visible && group.DropDown.Renderer == menu.Renderer,group.Text+" flyout opens with the menu theme");
            group.HideDropDown();
        }
        menu.Close();
        var diagnostics = groups.Single(g => g.Text == "Tests and diagnostics").DropDownItems;
        Check(diagnostics[3].Enabled && !diagnostics[2].Enabled && !diagnostics[0].Enabled && !string.IsNullOrEmpty(diagnostics[0].AccessibleDescription),
            "Diagnostics remain available while the stopped benchmark explains why it is disabled");
        var labels = Descendants(form.advanced).OfType<Label>().ToArray();
        var inputs = Descendants(form.advanced).Where(c => c is ComboBox or NumericUpDown or CheckBox).ToArray();
        Check(labels.Length >= 9 && labels.All(l => l.Enabled && l.ForeColor == DashboardStyle.Dark.Ink),
            "Dark streaming keeps every advanced label and heading legible");
        Check(inputs.Length >= 21 && inputs.All(c => !c.Enabled), "Streaming locks advanced inputs");

        Check(!form.refreshButton.Enabled && form.refreshButton.AccessibleDescription.Contains("Stop streaming"),
            "Disabled refresh explains why it is locked");
        Check(form.keyboard.Text == "Forward tablet keyboard to PC" && form.adaptive.Text.Contains("brief pause"),"Clear keyboard and bitrate choices");
        form.stopping = true;
        form.UpdateMonitorControls();
        Check(!form.stopButton.Enabled && form.stopButton.AccessibleDescription.Contains("Stopping"),"Stop explains pending shutdown");
        form.stopping = false;
        form.UpdateMonitorControls();
        var map = form.map;
        using var bitmap = new Bitmap(map.Width, map.Height);
        int LeftDisplayColor()
        {
            map.DrawToBitmap(bitmap, map.ClientRectangle);
            return bitmap.GetPixel(map.Width/3, map.Height/3).ToArgb();
        }
        int original = LeftDisplayColor();
        form.SetOffset(map.Bottom);
        Check(form.offset > 0 && form.rail.Visible, "Custom scrollbar moves the dashboard");
        form.SetOffset(0);
        Check(inputs.All(c => !string.IsNullOrWhiteSpace(form.optionHelp.GetToolTip(c))), "Advanced fields have guidance");
        Check(form.priorityCheck.Text == "Lower priority (game gets CPU first)" &&
            form.fallback.Text == "Allow automatic fallback" &&
            form.gpuOutputBox.AccessibleName == "GPU display (−1 = auto)" &&
            form.threadsBox.AccessibleName == "CPU threads (0 = auto)", "Preserved setting labels");
        Check(original == DashboardStyle.Dark.Monitor.ToArgb() && LeftDisplayColor() == original,
            "Monitor diagram survives a scroll away and back");
        var panel = form.performance;
        Check(!panel.Visible,"Performance stays hidden until a stream reports");
        long now = Environment.TickCount64;
        var stats = new StreamSample(1,60,1000000,12,.1,123,0,9,"libx264",8000,60,false);
        var reading = new TabletReading(new DecoderReport(1280,800,60,58,1),now);
        for (int i=0;i<4;i++) panel.UpdateSample(new HealthSample(stats,3,5,reading,now+i*1000));
        Check(panel.Visible && panel.Summary.Contains("Tablet 58 FPS") && panel.Summary.Contains("Smooth") &&
            panel.Summary.Contains("Skipped frames ≈") && !panel.Summary.Contains("USB write") &&
            !panel.Summary.Contains("PC misses") && panel.Details.Contains("USB write") && panel.Details.Contains("Encode + I/O"),
            "Compact readings keep technical data in diagnostics");
        int compact = panel.Height;
        Check(compact == panel.LogicalToDeviceUnits(194),"Normal dashboard uses one row of metrics");
        form.UpdateToolItems(groups.Single(g => g.Text == "Tests and diagnostics").DropDown);
        Check(diagnostics[2].Enabled,"A live sample enables stream details");
        foreach (var palette in new[] {DashboardStyle.Light,DashboardStyle.Dark})
        {
            panel.Style = palette;
            using var image = new Bitmap(panel.Width,panel.Height);
            panel.DrawToBitmap(image,panel.ClientRectangle);
            Check(image.GetPixel(panel.LogicalToDeviceUnits(8),panel.Height/2).ToArgb()==palette.Surface.ToArgb(),
                "Performance dashboard uses the selected theme");
        }
        panel.CheckFreshness(now+8000);
        Check(panel.Summary.Contains("Connection unstable") && !panel.Summary.Contains("58 FPS") &&
            panel.Height>compact && !panel.Details.Contains("USB write"),"Stall clears obsolete rates and shows advice");
        panel.UpdateSample(new HealthSample(stats with { Gpu=true },null,null,null,now+9000));
        Check(!panel.Summary.Contains("Capture") && !panel.Summary.Contains("Tablet") &&
            !panel.Summary.Contains("Skipped frames") && panel.Height==compact && panel.Details.Contains("GPU capture"),
            "Hide unavailable tablet and GPU metrics");
        var exact = new TabletReading(new DecoderReport(1280,800,60,57,7,173),now+10000);
        for (int i=0;i<3;i++) panel.UpdateSample(new HealthSample(stats with { Gpu=true },null,null,exact,now+10000+i*1000));
        Check(panel.Summary.Contains("Minor frame drops") && panel.Summary.Contains($"Skipped frames {3.9:F1}%") &&
            !panel.Summary.Contains("Try ") && panel.Height==compact,"Exact skip percentage without unnecessary advice");
        form.AppendLog("[ffmpeg] startup detail");
        form.AppendLog("[setup] Check  Encoder failed.");
        Check(!form.useCpu.Enabled && !form.logBox.Text.Contains("startup detail") &&
            form.logBox.Text.Contains("Use CPU"),"Recovery is visible but locked during streaming");
        form.technicalLog.Checked = true;
        Check(form.logBox.Text.Contains("startup detail"),"Technical details restore filtered entries");
        form.SetRunning(false);
        var profiles = groups.Single(g => g.Text == "Device profiles").DropDown;
        form.UpdateToolItems(profiles);
        Check(!profiles.Items[0].Enabled && !profiles.Items[1].Enabled && profiles.Items[2].Enabled &&
            profiles.Renderer == menu.Renderer,"Offline profile management stays available and uses the menu theme");
        Check(form.useCpu.Enabled && !form.matchResolution.Checked && !form.sendAudio.Checked,
            "Recovery unlocks and audio and matching remain opt-in");
        Check(!panel.Visible && panel.Summary == "", "Stopping clears chart, readings and diagnostics");
        Check(inputs.All(c => c.Enabled), "Stopping unlocks advanced inputs");
        typeof(Control).GetMethod("OnMouseClick",System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Invoke(map,new object[] {
                new MouseEventArgs(MouseButtons.Left,1,map.Width/3,map.Height/3,0) });
        Check(form.monitorBox.SelectedIndex == 0,"Map click selects the corresponding monitor");
        Check(LeftDisplayColor() == DashboardStyle.Dark.Primary.ToArgb(), "Monitor selection refreshes the diagram");
        form.displayOnly.Checked = true;
        form.SetAdvancedEnabled(false);
        form.SetAdvancedEnabled(true);
        Check(!form.touchCheck.Enabled, "Display only still suppresses touch after a preset test");
    }
}
