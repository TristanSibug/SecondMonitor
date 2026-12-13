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

    public static TabletInfo Read(Func<string,CommandResult> adb)
    {
        var devices = adb("devices");
        var matches = Regex.Matches(devices.Output, @"(?m)^([a-zA-Z0-9._:-]+)\s+device\s*$");
        if (!devices.Success || matches.Count != 1)
            throw new InvalidOperationException("Connect exactly one authorized tablet and tap Allow for USB debugging.");
        string serial = matches[0].Groups[1].Value;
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
