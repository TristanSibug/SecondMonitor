using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

sealed class TabletInfo
{
    public string Serial, Model, Android, Version;
    public int Width, Height;
    public static string ProfilesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SecondMonitor", "devices");
    public static string ProfileFile(string serial) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serial))) + ".txt";
    public string Profile => Path.Combine(ProfilesFolder, ProfileFile(Serial));

    public static bool ValidSerial(string value) =>
        value != null && Regex.IsMatch(value, @"\A[a-zA-Z0-9._:-]{1,128}\z");

    public static string[] Devices(string output) => Regex.Matches(output,
        @"(?m)^([a-zA-Z0-9._:-]{1,128})[ \t]+device[ \t]*\r?$")
        .Select(m => m.Groups[1].Value).Distinct().ToArray();

    // ADB's long listing includes every authorized model, even before a
    // tablet is selected. Keep serials intact for selection and profile lookup.
    public static Dictionary<string,string> DeviceModels(string output)
    {
        var models = new Dictionary<string,string>();
        foreach (Match row in Regex.Matches(output,
            @"(?m)^([a-zA-Z0-9._:-]{1,128})[ \t]+device(?:[ \t]+([^\r\n]*))?\r?$"))
        {
            string value = Regex.Match(row.Groups[2].Value, @"(?:^|\s)model:(\S+)").Groups[1].Value;
            models[row.Groups[1].Value] = CleanModel(value.Replace('_', ' '));
        }
        return models;
    }

    public static string CleanModel(string model) =>
        string.IsNullOrWhiteSpace(model) || model.Length > 64 || model.Any(char.IsControl) ? "" : model.Trim();

    public static string MenuLabel(string serial, string model, string[] choices, bool online)
    {
        if (serial == "") return "Automatic • one tablet only";
        int length = Math.Min(4, serial.Length);
        while (length < serial.Length && choices.Any(other => other != serial &&
            other.EndsWith(serial[^length..], StringComparison.Ordinal))) length++;
        string name = CleanModel(model);
        return (name == "" ? "Tablet" : name) + " • " + serial[^length..] + (online ? "" : " (offline)");
    }

    public static string Select(string[] devices, string preferred) =>
        string.IsNullOrEmpty(preferred) ? (devices.Length == 1 ? devices[0] : null)
        : devices.Contains(preferred) ? preferred : null;

    public static string Warning(string version)
    {
        if (!System.Version.TryParse(version, out var v)) return "Check APK installation";
        if (v < new Version(1,1)) return "Update tablet APK";
        if (v.Major > 1 || v.Minor > 2) return "Newer APK • check PC updates";
        return "";
    }

    public static TabletInfo Read(Func<string,CommandResult> adb, string preferred = "")
    {
        var devices = adb("devices");
        string serial = Select(Devices(devices.Output),preferred);
        if (!devices.Success || serial == null)
            throw new InvalidOperationException("Connect and authorize the selected tablet or choose one in Tablet and tools.");
        return Inspect(adb,serial);
    }

    public static TabletInfo Inspect(Func<string,CommandResult> adb, string serial)
    {
        if (!ValidSerial(serial)) throw new InvalidOperationException("Invalid tablet ID.");
        string Query(string command)
        {
            var result = adb("-s " + serial + " shell " + command);
            return result.Success ? result.Output.Trim() : "";
        }
        string model = CleanModel(Query("getprop ro.product.model"));
        string android = Query("getprop ro.build.version.release");
        string sizes = Query("wm size");
        const string dimensions = @"\b([0-9]{2,5})x([0-9]{2,5})\b";
        var size = Regex.Match(sizes,@"Override size:\s*"+dimensions);
        if (!size.Success) size = Regex.Match(sizes,dimensions);
        var rotation = Regex.Match(Query("dumpsys input | grep SurfaceOrientation"),@"SurfaceOrientation:\s*([0-3])\b");
        string version = Regex.Match(Query("dumpsys package com.example.secondmonitor"), @"versionName=([^\s]+)").Groups[1].Value;
        int.TryParse(size.Groups[1].Value, out int w);
        int.TryParse(size.Groups[2].Value, out int h);
        if (w is < 100 or > 16384 || h is < 100 or > 16384) w = h = 0;
        if (rotation.Success ? rotation.Groups[1].Value is "1" or "3" : w < h) (w,h) = (h,w);
        return new TabletInfo { Serial = serial, Model = model, Android = android, Version = version,
            Width = w, Height = h };
    }

    public ModeInfo BestMode(System.Collections.Generic.IEnumerable<ModeInfo> modes, int fps)
    {
        if (Width <= 0 || Height <= 0) return null;
        return modes.Where(m => m.Height > 0 && m.Width > 0 && m.Width%2 == 0 && m.Height%2 == 0)
            .OrderByDescending(m => (m.Width < m.Height) == (Width < Height))
            .ThenBy(m => Math.Abs(Math.Log((double)m.Width / m.Height * Height / Width)) * 4 +
                Math.Abs(Math.Log((double)m.Width / Width)))
            .ThenBy(m => Math.Abs(m.Hz - fps)).FirstOrDefault();
    }
}
