// ============================================================================
// AppSettings
//
// This class just HOLDS every option you can choose in the window, and it
// remembers them between runs by saving them into a small text file called
// "settings.txt" (saved in your user folder: AppData\Roaming\SecondMonitor).
//
// The file looks like this, one option per line:
//     Encoder=libx264
//     Fps=60
// ============================================================================

using System;
using System.IO;
using System.Linq;

class AppSettings
{
    // Runs keep their own settings snapshot, even if the window is edited later.
    public AppSettings Copy() { return (AppSettings)MemberwiseClone(); }

    // ------------------------------------------------------------------
    // The options, with the values they start with the very first time.
    // ------------------------------------------------------------------
    public int MonitorIndex = 1;          // which monitor in the list is the virtual one
    public string Encoder = "libx264";    // libx264 (CPU), h264_amf (AMD), h264_qsv (Intel), h264_nvenc (NVIDIA)
    public bool GpuCapture = false;       // false = standard capture, true = GPU capture (ffmpeg ddagrab)
    public int Fps = 60;                  // pictures per second
    public int BitrateKbps = 8000;        // video quality budget (8000 = 8 Mbit/s)
    public bool LowerPriority = true;     // run below the game's priority so the game wins
    public int EncoderThreads = 2;        // CPU threads libx264 may use (0 = let it decide)
    public bool ShowFps = false;          // show the FPS number in the window
    public int GpuOutputIndex = -1;       // which screen ffmpeg's GPU capture uses (-1 = find it automatically)
    public string Resolution = "";        // monitor resolution to set on Start, like "1280x800@60" ("" = leave as is)
    public string MonitorName = "";       // Windows' own name for the chosen monitor, like \\.\DISPLAY8 (more reliable than its list number)
    public string MonitorIdentity = ""; // Stable Windows monitor device path.
    public bool AutoStartStreaming = false; // start streaming as soon as the program opens
    public bool StartInTray = false;      // when the program opens, hide the window in the system tray
    public bool CloseToTray = false;      // closing the window keeps the program running in the tray
    public bool AutoOpenTabletApp = true; // open the app on the tablet by itself when the tablet is plugged in
    public bool TouchScreenInput = true;  // true = real touchscreen input (swipe to scroll, pinch...), false = mouse only
    public bool CloseTabletOnStop = false; // close the tablet app when you press Stop or exit the program
    public VideoPreset Preset;
    public bool DisplayOnly;
    public bool StreamAudio;
    public int AudioVolume = 80, AudioDelay;
    public bool MatchOnConnect;
    public string ProfileName = "";
    public bool AutoFallback;
    public bool AdaptiveRate;
    public bool ReconnectMonitor = true;
    public bool StreamOnlyAfterReconnect;
    public bool StartAfterReconnect => AutoStartStreaming || StreamOnlyAfterReconnect;
    public string TabletSerial = "";
    public string TabletModel = ""; // Last known display name for the offline selection.
    public int OffsetX = 0;
    public int OffsetY = 0;
    public bool DarkTheme;
    public bool StartOnKnownTablet;
    public bool KeyboardText;
    public bool LongPressRightClick;
    public bool PauseAtDisplayTimeout = false;

    // ------------------------------------------------------------------
    // Where the settings file lives
    // ------------------------------------------------------------------
    // The settings are kept in your own user folder (C:\Users\<you>\AppData\Roaming\SecondMonitor),
    // because the program itself may live in "Program Files", where normal programs may not write.
    static string FilePath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SecondMonitor", "settings.txt");
    }

    // Older versions saved settings.txt right next to the program. We still read that one
    // (only if there is no settings file in the new place yet), so nobody loses their choices.
    static string OldFilePath()
    {
        return Path.Combine(AppContext.BaseDirectory, "settings.txt");
    }

    // ------------------------------------------------------------------
    // Load: read settings.txt (if it exists) and return the settings in it.
    // If anything is missing or broken, we simply keep the starting values.
    // ------------------------------------------------------------------
    public static AppSettings Load() => Load(FilePath(), OldFilePath());

    internal static AppSettings Load(string path, string legacy = null)
    {
        foreach (string candidate in new[] { path, path+".bak",legacy })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                AppSettings loaded = Parse(File.ReadAllLines(candidate));
                if (loaded != null) return loaded;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new AppSettings();
    }

    static AppSettings Parse(string[] lines)
    {
        AppSettings s = new AppSettings();

        bool recognized = false, hasStartupPolicy = false;
        foreach (string line in lines)
        {
            // Each line is "name=value". Find the "=" sign and cut the line in two.
            int equalsAt = line.IndexOf('=');
            if (equalsAt <= 0) continue; // not a valid line, skip it
            string name = line.Substring(0, equalsAt).Trim();
            string value = line.Substring(equalsAt + 1).Trim();
            int number;
            bool flag;
            if (name == "MonitorIndex" && int.TryParse(value, out number)) s.MonitorIndex = number;
            else if (name == "Encoder" && value.Length > 0) s.Encoder = value;
            else if (name == "GpuCapture" && bool.TryParse(value, out flag)) s.GpuCapture = flag;
            else if (name == "Fps" && int.TryParse(value, out number)) s.Fps = number;
            else if (name == "BitrateKbps" && int.TryParse(value, out number)) s.BitrateKbps = number;
            else if (name == "LowerPriority" && bool.TryParse(value, out flag)) s.LowerPriority = flag;
            else if (name == "EncoderThreads" && int.TryParse(value, out number)) s.EncoderThreads = number;
            else if (name == "ShowFps" && bool.TryParse(value, out flag)) s.ShowFps = flag;
            else if (name == "GpuOutputIndex" && int.TryParse(value, out number)) s.GpuOutputIndex = number;
            else if (name == "Resolution") s.Resolution = value;
            else if (name == "MonitorName") s.MonitorName = value;
            else if (name == "MonitorIdentity") s.MonitorIdentity = value;
            else if (name == "AutoStartStreaming" && bool.TryParse(value, out flag)) s.AutoStartStreaming = flag;
            else if (name == "StartInTray" && bool.TryParse(value, out flag)) s.StartInTray = flag;
            else if (name == "CloseToTray" && bool.TryParse(value, out flag)) s.CloseToTray = flag;
            else if (name == "AutoOpenTabletApp" && bool.TryParse(value, out flag)) s.AutoOpenTabletApp = flag;
            else if (name == "TouchScreenInput" && bool.TryParse(value, out flag)) s.TouchScreenInput = flag;
            else if (name == "CloseTabletOnStop" && bool.TryParse(value, out flag)) s.CloseTabletOnStop = flag;
            else if (name == "Preset") s.Preset = VideoPresets.Parse(value);
            else if (name == "ProfileName") s.ProfileName = value.Length <= 64 ? value : "";
            else if (name == "StreamAudio" && bool.TryParse(value,out flag)) s.StreamAudio = flag;
            else if (name == "AudioVolume" && int.TryParse(value,out number)) s.AudioVolume = Math.Clamp(number,0,100);
            else if (name == "AudioDelay" && int.TryParse(value,out number)) s.AudioDelay = Math.Clamp(number,0,500);
            else if (name == "MatchOnConnect" && bool.TryParse(value,out flag)) s.MatchOnConnect = flag;
            else if (name == "DisplayOnly" && bool.TryParse(value, out flag)) s.DisplayOnly = flag;
            else if (name == "AutoFallback" && bool.TryParse(value, out flag)) s.AutoFallback = flag;
            else if (name == "AdaptiveRate" && bool.TryParse(value, out flag)) s.AdaptiveRate = flag;
            else if (name == "ReconnectMonitor" && bool.TryParse(value, out flag)) { s.ReconnectMonitor = flag; hasStartupPolicy = true; }
            else if (name == "StreamOnlyAfterReconnect" && bool.TryParse(value, out flag)) s.StreamOnlyAfterReconnect = flag;
            else if (name == "TabletSerial" && TabletInfo.ValidSerial(value)) s.TabletSerial = value;
            else if (name == "TabletModel") s.TabletModel = TabletInfo.CleanModel(value);
            else if (name == "OffsetX" && int.TryParse(value, out number)) s.OffsetX = Math.Clamp(number,-200,200);
            else if (name == "OffsetY" && int.TryParse(value, out number)) s.OffsetY = Math.Clamp(number,-200,200);
            else if (name == "DarkTheme" && bool.TryParse(value, out flag)) s.DarkTheme = flag;
            else if (name == "StartOnKnownTablet" && bool.TryParse(value, out flag)) s.StartOnKnownTablet = flag;
            else if (name == "KeyboardText" && bool.TryParse(value, out flag)) s.KeyboardText = flag;
            else if (name == "LongPressRightClick" && bool.TryParse(value, out flag)) s.LongPressRightClick = flag;
            else if (name == "PauseAtDisplayTimeout" && bool.TryParse(value, out flag)) s.PauseAtDisplayTimeout = flag;
            else continue;
            recognized = true;
        }
        if (!recognized) return null;
        // Older builds streamed on reconnect even with auto-start unchecked.
        // Preserve that distinction without starting on an already attached screen.
        if (!hasStartupPolicy)
            s.StreamOnlyAfterReconnect = s.MonitorIdentity != "" || s.MonitorName != "";
        s.StreamOnlyAfterReconnect &= s.ReconnectMonitor && !s.AutoStartStreaming;
        if (s.Encoder is not ("libx264" or "h264_nvenc" or "h264_qsv" or "h264_amf")) s.Encoder = "libx264";
        s.Fps = Math.Clamp(s.Fps, 10,120);
        s.BitrateKbps = Math.Clamp(s.BitrateKbps,1000,50000);
        s.EncoderThreads = Math.Clamp(s.EncoderThreads,0,16);
        s.GpuOutputIndex = Math.Clamp(s.GpuOutputIndex,-1,15);
        return s;
    }

    internal AppSettings ProfileDefaults() => new AppSettings {
        ProfileName = ProfileName, TabletSerial = TabletSerial, MonitorName = MonitorName,
        MonitorIdentity = MonitorIdentity, MonitorIndex = MonitorIndex
    };

    const string ExportHeader = "Second Monitor settings v1";
    internal string[] Export() => Lines().Prepend(ExportHeader).ToArray();

    internal static AppSettings Import(string path)
    {
        const string error = "Invalid or unsupported settings backup. Choose an unedited Second Monitor settings export.";
        if (new FileInfo(path).Length > 65536) throw new InvalidDataException(error);
        var lines = File.ReadAllLines(path);
        if (lines.FirstOrDefault() != ExportHeader || lines.Any(l=>l.Any(char.IsControl)))
            throw new InvalidDataException(error);
        var settings = Parse(lines);
        // Normal startup tolerates incomplete or old files. An explicit import must be complete
        // and round-trip without unknown keys, clamped values or invalid device identifiers.
        if (settings == null || settings.MonitorIndex is < -1 or > 1024 ||
            !lines.SequenceEqual(settings.Export())) throw new InvalidDataException(error);
        return settings;
    }

    string[] Lines() => new string[]
    {
        "MonitorIndex=" + MonitorIndex,
        "Encoder=" + Encoder,
        "GpuCapture=" + GpuCapture,
        "Fps=" + Fps,
        "BitrateKbps=" + BitrateKbps,
        "LowerPriority=" + LowerPriority,
        "EncoderThreads=" + EncoderThreads,
        "ShowFps=" + ShowFps,
        "GpuOutputIndex=" + GpuOutputIndex,
        "Resolution=" + Resolution,
        "MonitorName=" + MonitorName,
        "MonitorIdentity=" + MonitorIdentity,
        "AutoStartStreaming=" + AutoStartStreaming,
        "StartInTray=" + StartInTray,
        "CloseToTray=" + CloseToTray,
        "AutoOpenTabletApp=" + AutoOpenTabletApp,
        "TouchScreenInput=" + TouchScreenInput,
        "CloseTabletOnStop=" + CloseTabletOnStop,
        "Preset=" + Preset,
        "DisplayOnly=" + DisplayOnly,
        "ProfileName=" + ProfileName,
        "StreamAudio=" + StreamAudio,
        "AudioVolume=" + AudioVolume,
        "AudioDelay=" + AudioDelay,
        "MatchOnConnect=" + MatchOnConnect,
        "AutoFallback=" + AutoFallback,
        "AdaptiveRate=" + AdaptiveRate,
        "ReconnectMonitor=" + ReconnectMonitor,
        "StreamOnlyAfterReconnect=" + StreamOnlyAfterReconnect,
        "TabletSerial=" + TabletSerial,
        "OffsetX=" + OffsetX,
        "OffsetY=" + OffsetY,
        "DarkTheme=" + DarkTheme,
        "StartOnKnownTablet=" + StartOnKnownTablet,
        "KeyboardText=" + KeyboardText,
        "LongPressRightClick=" + LongPressRightClick,
        "PauseAtDisplayTimeout=" + PauseAtDisplayTimeout
    };

    // ------------------------------------------------------------------
    // Save: write every option into settings.txt
    // ------------------------------------------------------------------
    public bool Save() => Save(FilePath());
    internal bool Save(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Keep cached device metadata out of the versioned settings export.
            var lines = Lines();
            string model = TabletInfo.CleanModel(TabletModel);
            File.WriteAllLines(temp, TabletSerial != "" && model != "" ? lines.Append("TabletModel=" + model) : lines);
            if (File.Exists(path))
            {
                bool valid = Parse(File.ReadAllLines(path)) != null;
                File.Replace(temp, path, valid ? path+".bak" : null);
            }
            else File.Move(temp, path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
