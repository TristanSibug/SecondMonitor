using System;
using System.Collections.Generic;
using System.IO;

static class ToolFinder
{
    static readonly Dictionary<string, string> found = new(StringComparer.OrdinalIgnoreCase);

    public static string Find(string name)
    {
        lock (found)
        {
            if (found.TryGetValue(name, out string path) && File.Exists(path)) return path;

            string file = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
            foreach (string folder in SearchFolders(file, AppContext.BaseDirectory,
                Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
            {
                string candidate = Path.Combine(folder, file);
                if (File.Exists(candidate)) return found[name] = candidate;
            }
            // Do not cache misses. The user may install Platform-Tools while we are open.
            return name;
        }
    }

    internal static IEnumerable<string> SearchFolders(string file, string app, string path,
        string androidHome, string sdkRoot, string local, string programFiles)
    {
        bool adb = file.Equals("adb.exe", StringComparison.OrdinalIgnoreCase);
        yield return app;
        if (adb) yield return Path.Combine(app, "platform-tools");
        foreach (string entry in (path ?? "").Split(';'))
        {
            string folder = entry.Trim().Trim('"');
            if (folder.Length != 0) yield return folder;
        }

        // Explorer's PATH at sign-in may predate an SDK or WinGet installation.
        if (adb)
        {
            foreach (string sdk in new[] { androidHome, sdkRoot })
            {
                string root = sdk?.Trim().Trim('"');
                if (!string.IsNullOrEmpty(root) && Path.IsPathFullyQualified(root))
                    yield return Path.Combine(root, "platform-tools");
            }
            if (local.Length != 0) yield return Path.Combine(local, "Android", "Sdk", "platform-tools");
        }

        foreach (string winget in new[] { Path.Combine(local, "Microsoft", "WinGet"), Path.Combine(programFiles, "WinGet") })
        {
            if (!Path.IsPathFullyQualified(winget)) continue;
            yield return Path.Combine(winget, "Links");
            if (adb)
            {
                // WinGet can install the ZIP without creating a working adb alias.
                string package = Path.Combine(winget, "Packages", "Google.PlatformTools_Microsoft.Winget.Source_8wekyb3d8bbwe");
                yield return Path.Combine(package, "platform-tools");
                yield return package;
            }
        }
    }
}
