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

        var map = form.map;
        using var bitmap = new Bitmap(map.Width, map.Height);
        int LeftDisplayColor()
        {
            map.DrawToBitmap(bitmap, map.ClientRectangle);
            return bitmap.GetPixel(map.Width/3, map.Height/3).ToArgb();
        }
        int original = LeftDisplayColor();
        form.AutoScrollPosition = new Point(0, map.Bottom);
        form.AutoScrollPosition = Point.Empty;
        Check(original == DashboardStyle.Dark.Monitor.ToArgb() && LeftDisplayColor() == original,
            "Monitor diagram survives a scroll away and back");
        form.SetRunning(false);
        Check(inputs.All(c => c.Enabled), "Stopping unlocks advanced inputs");
        form.monitorBox.SelectedIndex = 0;
        Check(LeftDisplayColor() == DashboardStyle.Dark.Primary.ToArgb(), "Monitor selection refreshes the diagram");
        form.displayOnly.Checked = true;
        form.SetAdvancedEnabled(false);
        form.SetAdvancedEnabled(true);
        Check(!form.touchCheck.Enabled, "Display only still suppresses touch after a preset test");
    }
}
