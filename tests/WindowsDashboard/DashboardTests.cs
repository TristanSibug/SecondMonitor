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
        form.SetRunning(false);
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
