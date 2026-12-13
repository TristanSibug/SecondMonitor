// ============================================================================
// Program.cs  --  the very start of the program.
//
// All it does is open the settings window (MainForm). The real work happens
// in StreamEngine.cs (video + touch) and MainForm.cs (the window).
// ============================================================================

using System;
using System.IO;
using System.Threading;               // Mutex (one copy only), EventWaitHandle, Thread
using System.Runtime.InteropServices; // lets us call Windows functions (DllImport)
using System.Windows.Forms;           // Application

static class Program
{
    // MVID changes with the compiled code, even when two EXEs share a release version.
    internal static readonly string BuildId = typeof(Program).Module.ModuleVersionId.ToString("N");

    // Tells Windows "don't lie to me about pixel sizes on high-DPI screens".
    // Without this, our screen positions and mouse positions can be wrong/scaled.
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    // [STAThread] is needed by Windows Forms windows. Just leave it here.
    [STAThread]
    static void Main()
    {
        // Must be done before any window is created
        SetProcessDPIAware();

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try { Run(); }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            string detail = ex.GetBaseException().Message;
            try
            {
                string directory = Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData), "SecondMonitor");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "startup-error.txt");
                File.WriteAllText(path, $"Second Monitor {AppUpdates.VersionLabel} build {BuildId}\r\n{ex}");
                detail += "\n\nDiagnostic log: " + path;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                detail += "\n\nThe diagnostic log could not be written.";
            }
            MessageBox.Show(detail, "Second Monitor could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static void Run()
    {
        // ---- Only allow ONE copy of the program ----
        // A "mutex" is a named flag that Windows keeps for us. The first copy creates it.
        // A second copy sees that it already exists (createdNew = false) and knows
        // another copy is running.
        bool createdNew;
        using (Mutex oneCopyFlag = new Mutex(false, "SecondMonitor_SingleInstance", out createdNew))
        {
            // This is a named "doorbell". A second copy rings it to say "please show your window".
            EventWaitHandle showBell = new EventWaitHandle(
                false, EventResetMode.AutoReset, "SecondMonitor_ShowWindow");

            string marker = "SecondMonitor_Build_" + BuildId;
            if (!createdNew)
            {
                // Keep the original single-instance protocol, including for older tray copies.
                showBell.Set();
                if (EventWaitHandle.TryOpenExisting(marker, out var sameBuild))
                {
                    sameBuild.Dispose();
                    return;
                }

                // Do not keep the old instance alive while the user reads the message.
                showBell.Dispose();
                oneCopyFlag.Dispose();
                MessageBox.Show("A different build of Second Monitor is already running. " +
                    "This EXE did not start.\n\nRight-click the Second Monitor icon in the system tray, " +
                    "choose Exit, then reopen:\n" + Environment.ProcessPath,
                    "Second Monitor — different build running", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var buildMarker = new EventWaitHandle(false, EventResetMode.ManualReset, marker);
            // We are the first copy: open the window.
            using MainForm form = new MainForm();

            // A helper thread waits for the doorbell. When a second copy rings it,
            // we ask the window to show itself.
            Thread bellThread = new Thread(delegate ()
            {
                while (true)
                {
                    showBell.WaitOne();
                    form.RequestShow();
                }
            });
            bellThread.IsBackground = true; // ends by itself when the program ends
            bellThread.Start();

            // Keep the program alive until the window is closed
            Application.Run(form);
        }
    }
}
