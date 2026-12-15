using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

sealed class TabletInfo
{
    public string Serial, Model, Android, Version;
    public int Width, Height;
    public string Profile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SecondMonitor", "devices", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serial))) + ".txt");

    public static bool ValidSerial(string value) =>
        value != null && Regex.IsMatch(value, @"\A[a-zA-Z0-9._:-]{1,128}\z");

    public static string[] Devices(string output) => Regex.Matches(output,
        @"(?m)^([a-zA-Z0-9._:-]{1,128})[ \t]+device[ \t]*\r?$")
        .Select(m => m.Groups[1].Value).Distinct().ToArray();

    public static string Select(string[] devices, string preferred) =>
        string.IsNullOrEmpty(preferred) ? (devices.Length == 1 ? devices[0] : null)
        : devices.Contains(preferred) ? preferred : null;

    public static string Warning(string version)
    {
        if (!System.Version.TryParse(version, out var v)) return "Check APK installation";
        if (v < new Version(1,1)) return "Update tablet APK";
        if (v.Major > 1 || v.Minor > 2) return "Newer APK • check PC updates";
        return v.Minor < 2 ? "Update APK for pen support" : "";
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
        string model = Query("getprop ro.product.model");
        string android = Query("getprop ro.build.version.release");
        Match size = Regex.Match(Query("wm size"), @"(\d{2,5})x(\d{2,5})");
        string version = Regex.Match(Query("dumpsys package com.example.secondmonitor"), @"versionName=([^\s]+)").Groups[1].Value;
        int.TryParse(size.Groups[1].Value, out int w);
        int.TryParse(size.Groups[2].Value, out int h);
        return new TabletInfo { Serial = serial, Model = model, Android = android, Version = version,
            Width = Math.Max(w,h), Height = Math.Min(w,h) };
    }

    public ModeInfo BestMode(System.Collections.Generic.IEnumerable<ModeInfo> modes, int fps)
    {
        if (Height == 0) return null;
        return modes.Where(m => m.Height > 0 && m.Width > 0 && m.Width%2 == 0 && m.Height%2 == 0)
            .OrderBy(m => Math.Abs(Math.Log((double)m.Width / m.Height * Height / Width)) * 4 +
                Math.Abs(Math.Log((double)m.Width / Width)))
            .ThenBy(m => Math.Abs(m.Hz - fps)).FirstOrDefault();
    }
}
