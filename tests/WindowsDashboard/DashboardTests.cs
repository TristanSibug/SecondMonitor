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
        Text = "Second Monitor v"+AppUpdates.VersionLabel;
        BuildDashboard();
        screens = displays;
        monitorBox.Items.AddRange(new[] { "Main", "Tablet" });
        monitorBox.SelectedIndex = 1;
        resolutionBox.Items.Add("Leave as is");
        resolutionBox.SelectedIndex = 0;
        priorityCheck.Checked = touchCheck.Checked = true;
        audioVolume.Value = 80;
        captureBox.SelectedIndex = 0;
        encoderBox.SelectedIndex = 0;
        fpsBox.Value = 60;
        bitrateBox.Value = 8000;
        showFpsCheck.Checked = true;
        tabletLabel.Text = "SM-T805 • Android 5.0.2 • 2560 × 1600 • APK 1.2";
        statusLabel.Text = LiveStatus;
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

    // Only render the isolated test window with fixture data. Never capture the desktop.
    void Preview(string name)
    {
        string directory = Environment.GetEnvironmentVariable("DASHBOARD_PREVIEWS");
        if (string.IsNullOrEmpty(directory)) return;
        System.IO.Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(Width,Height);
        DrawToBitmap(bitmap,new Rectangle(Point.Empty,Size));
        bitmap.Save(System.IO.Path.Combine(directory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
    }

    static void CheckSwitchMotion()
    {
        using var toggle = new DashboardCheck { Checked = true };
        toggle.BeginSlide(100);
        Check(toggle.AdvanceSlide(150) && toggle.Position > 0 && toggle.Position < 1,
            "Switch interpolates while the actual value changes immediately");
        float inFlight = toggle.Position;
        toggle.Checked = false;
        toggle.BeginSlide(150);
        toggle.AdvanceSlide(150);
        Check(toggle.Position == inFlight && !toggle.Checked, "Reversing a switch starts at its visible position");
        Check(toggle.AdvanceSlide(220) && toggle.Position > 0 && toggle.Position < inFlight,
            "Reversed switch eases back");
        Check(!toggle.AdvanceSlide(340) && toggle.Position == 0, "Switch animation finishes");
        toggle.Checked = true;
        Check(!toggle.AdvanceSlide(341,finish:true) && toggle.Position == 1, "Reduced motion snaps to the checked state");
    }

    static void CheckRoundedMenu(ToolStripDropDown menu)
    {
        Check(menu.Region != null && !menu.Region.IsVisible(0,0) &&
            menu.Region.IsVisible(menu.Width/2,menu.Height/2), "Menu region clips only the rounded corners");
    }

    static void CheckDigitCenter(Control field)
    {
        using var image = new Bitmap(field.Width,field.Height);
        field.DrawToBitmap(image,field.ClientRectangle);
        int margin = field.LogicalToDeviceUnits(6);
        var ink = new Rectangle();
        int background = image.GetPixel(margin,image.Height/2).R;
        for (int x=margin;x<image.Width-margin;x++)
        for (int y=margin;y<image.Height-margin;y++)
        {
            if (Math.Abs(image.GetPixel(x,y).R-background)<35) continue;
            var pixel = new Rectangle(x,y,1,1);
            ink = ink.IsEmpty ? pixel : Rectangle.Union(ink,pixel);
        }
        Check(!ink.IsEmpty && Math.Abs(ink.Left+ink.Right-image.Width)<=2 &&
            Math.Abs(ink.Top+ink.Bottom-image.Height)<=2, $"Centered FPS digits in {field.Text} at {ink}");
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
        CheckSwitchMotion();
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
        CheckRoundedMenu(menu);
        Check(menu.Items.OfType<ToolStripSeparator>().Count()==1 && menu.Items[4] is ToolStripSeparator &&
            top.All(item=>item.Padding.Vertical >= 22), "One inset separator separates the four commands from the tool groups");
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
            CheckRoundedMenu(group.DropDown);
            Check(group.DropDown.Visible && group.DropDown.Renderer == menu.Renderer,group.Text+" flyout opens with the menu theme");
            group.HideDropDown();
        }
        menu.Close();
        var diagnostics = groups.Single(g => g.Text == "Tests and diagnostics").DropDownItems;
        Check(diagnostics[3].Enabled && !diagnostics[2].Enabled && !diagnostics[0].Enabled && !string.IsNullOrEmpty(diagnostics[0].AccessibleDescription),
            "Diagnostics remain available while the stopped benchmark explains why it is disabled");
        var labels = Descendants(form.advanced).OfType<Label>().ToArray();
        Check(((DashboardCheck)form.showFpsCheck).Position == 1 && ((DashboardCheck)form.dark).Position == 1,
            "Loading saved switches before showing the window needs no animation");
        var inputs = Descendants(form.advanced).Where(c => c is ComboBox or NumericUpDown or CheckBox).ToArray();
        Check(labels.Length >= 9 && labels.All(l => l.Enabled && l.ForeColor == (l == form.audioHint ? DashboardStyle.Dark.Muted : DashboardStyle.Dark.Ink)),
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
        foreach (int width in new[]{ 584, 770, 952, 992, 1250 })
        {
            form.ClientSize = form.LogicalToDeviceUnits(new Size(width,600));
            form.SelectPage(Page.Overview);
            CheckDigitCenter(form.fpsBox.Parent);
            foreach (var preset in form.rates) CheckDigitCenter(preset);
            var label = form.fieldLabels[form.fpsBox];
            Check(label.PreferredSize.Width <= label.Width && label.PreferredSize.Height <= label.Height,
                "Frame rate label fits on one line");
            foreach (Page page in Enum.GetValues<Page>())
            {
                form.tabs[(int)page].PerformClick();
                Check(form.page == page && form.tabs.Count(tab => tab.Selected) == 1 &&
                    form.overview.Visible == (page == Page.Overview) && form.advanced.Visible != form.overview.Visible,
                    $"Correct navigation for {page} at {width}");
                Check(form.header.Visible && form.stopButton.Visible && !form.startButton.Visible &&
                    form.footer.Visible && form.tools.Visible && form.logToggle.Visible, "Stream actions remain visible");
                foreach (Control parent in new Control[]{ form.header,form.footer,form.navigation,form.overview,form.advanced }
                    .Concat(Descendants(form.dashboard).OfType<DashboardCard>()))
                {
                    var children = parent.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
                    foreach (var child in children)
                    {
                        if (!parent.ClientRectangle.Contains(child.Bounds) || child.Width <= 0 || child.Height <= 0)
                            throw new Exception($"{width} {page}: {child.Text} {child.Bounds} outside {parent.AccessibleName} {parent.ClientRectangle}");
                        foreach (var other in children.Where(c=>c!=child))
                            if (child.Bounds.IntersectsWith(other.Bounds))
                                throw new Exception($"{width} {page}: {child.Text} {child.Bounds} overlaps {other.Text} {other.Bounds}");
                    }
                }
            }
        }
        form.SelectPage(Page.Startup);
        Check(Math.Abs(form.knownTablet.Height-form.D(47)) <= 1 && form.connection.DividerY == 0,
            "Compact options have room and a single display group has no internal divider");
        foreach (int darkness in new[]{0,1})
        {
            form.ApplyTheme(darkness);
            var card = form.tabletPower;
            using var image = new Bitmap(card.Width,card.Height);
            card.DrawToBitmap(image,card.ClientRectangle);
            int y = card.DividerY;
            Check(y > form.closeTabletCheck.Bottom && y < form.knownTablet.Top &&
                image.GetPixel(card.Width/2,y).ToArgb()==form.style.Line.ToArgb() &&
                image.GetPixel(form.D(8),y).ToArgb()==form.style.Canvas.ToArgb() &&
                image.GetPixel(card.Width/2,y+1).ToArgb()==form.style.Canvas.ToArgb(),
                $"Inset hairline between tablet groups in theme {darkness}");
        }
        form.ClientSize = form.LogicalToDeviceUnits(new Size(592,590));
        form.SelectPage(Page.Overview);
        var map = form.map;

        int LeftDisplayColor()
        {
            using var bitmap = new Bitmap(map.Width, map.Height);
            map.DrawToBitmap(bitmap, map.ClientRectangle);
            return bitmap.GetPixel(map.Width/3, map.Height/3).ToArgb();
        }
        int original = LeftDisplayColor();
        int headerTop = form.header.Top, footerTop = form.footer.Top;
        form.SetOffset(map.Bottom);
        Check(form.header.Top == headerTop && form.footer.Top == footerTop && form.dashboard.Top < 0,"Scroll keeps the actions fixed");
        Check(form.offset > 0 && form.rail.Visible, "Custom scrollbar moves the dashboard");
        form.SetOffset(0);
        Check(inputs.All(c => !string.IsNullOrWhiteSpace(form.optionHelp.GetToolTip(c))), "Advanced fields have guidance");
        Check(form.priorityCheck.Text == "Lower priority (game gets CPU first)" &&
            form.fallback.Text == "Allow automatic fallback" &&
            form.gpuOutputBox.AccessibleName == "GPU display (−1 = auto)" &&
            form.threadsBox.AccessibleName == "CPU threads (0 = auto)", "Preserved setting labels");
        Check(original == DashboardStyle.Dark.Monitor.ToArgb() && LeftDisplayColor() == original,
            "Monitor diagram survives a scroll away and back");
        form.ClientSize = form.LogicalToDeviceUnits(new Size(992,652));
        Check(form.ScrollLimit == 0 && form.summary.Visible && form.summary.Left > form.basic.Right &&
            form.rates.All(b=>!b.Enabled),"Overview fits both columns and locks presets while streaming");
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
        Check(!form.summary.Visible && panel.Bounds == form.summary.Bounds && panel.Left > form.basic.Right,
            "Live readings replace the summary without shifting the display map");
        form.Preview("Overview-dark");
        form.ApplyTheme(0);
        form.Preview("Overview-light");
        form.ApplyTheme(1);
        form.SelectPage(Page.Input);
        form.SelectPage(Page.Overview);
        Check(panel.Visible && !form.summary.Visible && panel.Summary.Contains("Tablet 58 FPS"),"Tab change keeps live readings");
        form.UpdateToolItems(groups.Single(g => g.Text == "Tests and diagnostics").DropDown);
        Check(diagnostics[2].Enabled,"A live sample enables stream details");
        foreach (var palette in new[] {DashboardStyle.Light,DashboardStyle.Dark})
        {
            panel.Style = palette;
            using var image = new Bitmap(panel.Width,panel.Height);
            panel.DrawToBitmap(image,panel.ClientRectangle);
            Check(image.GetPixel(panel.LogicalToDeviceUnits(8),panel.LogicalToDeviceUnits(8)).ToArgb()==palette.Canvas.ToArgb(),
                "Performance dashboard uses the selected theme");
        }
        panel.CheckFreshness(now+8000);
        Check(panel.Summary.Contains("Connection unstable") && !panel.Summary.Contains("58 FPS") &&
            panel.Height==compact && !panel.Details.Contains("USB write"),"Stall clears obsolete rates and shows advice");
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
        Check(form.summary.Visible, "Stream summary returns on Stop");
        form.statusLabel.Text = "Stopped";
        form.Preview("Stopped");
        foreach (Page page in new[]{Page.Video,Page.Input,Page.Startup})
        {
            form.SelectPage(page);
            form.Preview(page.ToString());
        }
        form.SelectPage(Page.Overview);
        var edit = form.fpsBox.Controls.OfType<TextBoxBase>().Single();
        int center = form.fpsBox.Left+edit.Left+edit.Width/2;
        Check(form.fpsBox.TextAlign == HorizontalAlignment.Center &&
            Math.Abs(center-form.fpsBox.Parent.Width/2) <= form.D(2),"Editable FPS number balances the spin buttons");
        form.rates[0].PerformClick();
        Check(form.fpsBox.Value==30 && form.rates[0].Selected,"Preset sets the frame rate");
        form.fpsBox.Value = 55;
        Check(form.rates.All(b=>!b.Selected),"Custom frame rate clears preset");
        form.ShowLog(true);
        form.FinishSections();
        Check(form.logSection.Visible && form.logPreview.Text.Contains("Encoder failed") &&
            form.logSection.Bottom <= form.footer.Top && form.ScrollLimit > 0,"Log drawer and preview share the available space");
        form.ShowLog(false);
        form.FinishSections();
        Check(!form.logSection.Visible && form.ScrollLimit == 0,"Closing log restores viewport");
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
