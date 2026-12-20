# Run on a clean Windows runner. Exercise the actual published EXEs, including
# WinForms construction and the message loop, without a tablet or active stream.
param([switch]$ReleaseBuild)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class DashboardWindow {
    private delegate bool Visit(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, Visit callback, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam,
        StringBuilder text, uint flags, uint timeout, out IntPtr result);

    [StructLayout(LayoutKind.Sequential)]
    public struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);

    public static Bounds Position(IntPtr control) {
        if (!GetWindowRect(control, out Bounds rect)) throw new Exception("Cannot measure dashboard control");
        return rect;
    }

    public static void WheelDown(IntPtr window) {
        // WM_MOUSEWHEEL, one notch down
        if (SendMessageTimeout(window, 0x020A, new IntPtr(-120 << 16), null, 2, 3000, out _) == IntPtr.Zero)
            throw new Exception("Dashboard did not respond to mouse wheel");
    }

    public static IntPtr Find(IntPtr window, string caption) {
        IntPtr match = IntPtr.Zero;
        EnumChildWindows(window, (handle, unused) => {
            if (!IsWindowVisible(handle)) return true;
            var text = new StringBuilder(256);
            IntPtr result;
            // WM_GETTEXT reads child captions across process boundaries.
            SendMessageTimeout(handle, 0x000D, (IntPtr)text.Capacity, text, 2, 2000, out result);
            if (text.ToString() != caption) return true;
            match = handle;
            return false;
        }, IntPtr.Zero);
        return match;
    }

    public static void Click(IntPtr button) {
        IntPtr result;
        if (SendMessageTimeout(button, 0x00F5, IntPtr.Zero, null, 2, 3000, out result) == IntPtr.Zero)
            throw new Exception("Dashboard control did not respond to BM_CLICK");
    }
}
'@

function Test-DashboardStartup([string]$Path, [bool]$LocalBuild) {
    $program = Start-Process -FilePath (Resolve-Path $Path).Path -PassThru
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        do {
            Start-Sleep -Milliseconds 250
            $program.Refresh()
            if ($program.HasExited) { throw "$Path exited during startup with code $($program.ExitCode)" }
            $window = $program.MainWindowHandle
            if ($window -ne [IntPtr]::Zero -and $program.MainWindowTitle -like 'Second Monitor v*') {
                if ([DashboardWindow]::Find($window, 'Quality') -ne [IntPtr]::Zero) { break }
            }
        } while ([DateTime]::UtcNow -lt $deadline)
        if ($window -eq [IntPtr]::Zero -or [DashboardWindow]::Find($window, 'Quality') -eq [IntPtr]::Zero) {
            throw "No visible Quality control in $Path. Window title was '$($program.MainWindowTitle)'"
        }
        if (($program.MainWindowTitle -match 'Local build [0-9a-f]{8}') -ne $LocalBuild) {
            throw "Unexpected build identity: $($program.MainWindowTitle)"
        }
        foreach ($caption in 'Tablet and tools', 'Start streaming', 'Activity log') {
            if ([DashboardWindow]::Find($window, $caption) -eq [IntPtr]::Zero) { throw "Missing $caption" }
        }
        if ([DashboardWindow]::Find($window, 'Stop streaming') -ne [IntPtr]::Zero) {
            throw 'Idle dashboard showed both streaming actions'
        }
        $theme = [DashboardWindow]::Find($window, 'Dark theme')
        if ($theme -eq [IntPtr]::Zero) { throw 'Missing theme switch' }
        [DashboardWindow]::Click($theme)
        $advanced = [DashboardWindow]::Find($window, 'Advanced settings')
        if ($advanced -eq [IntPtr]::Zero) { throw 'Missing Advanced settings button' }
        $before = [DashboardWindow]::Position($advanced)
        [DashboardWindow]::Click($advanced)
        Start-Sleep -Milliseconds 350
        foreach ($caption in 'Streaming', 'Tablet input', 'Startup and tray', 'Tablet app and power', 'Adaptive bitrate (brief pause)') {
            if ([DashboardWindow]::Find($window, $caption) -eq [IntPtr]::Zero) { throw "Missing $caption" }
        }
        if ([DashboardWindow]::Position($advanced).Left -ne $before.Left) {
            throw 'Opening Advanced settings shifted the left margin'
        }
        [DashboardWindow]::WheelDown($window)
        Start-Sleep -Milliseconds 400
        $scrolled = [DashboardWindow]::Position($advanced)
        if ($scrolled.Top -ge $before.Top -or $scrolled.Left -ne $before.Left) {
            throw 'Wheel did not scroll vertically with a stable margin'
        }
        [DashboardWindow]::Click($advanced)
        Start-Sleep -Milliseconds 350
        if ([DashboardWindow]::Find($window, 'Adaptive bitrate (brief pause)') -ne [IntPtr]::Zero) {
            throw 'Advanced settings did not collapse'
        }
        $log = [DashboardWindow]::Find($window, 'Activity log')
        [DashboardWindow]::Click($log)
        Start-Sleep -Milliseconds 300
        if ([DashboardWindow]::Position($advanced).Left -ne $before.Left) {
            throw 'Opening the activity log shifted the left margin'
        }
        [DashboardWindow]::Click($log)
        [DashboardWindow]::Click($theme)
        Write-Host "PASS $Path opened $($program.MainWindowTitle) and exercised the theme switch and Advanced settings"
        if (!$program.CloseMainWindow() -or !$program.WaitForExit(10000) -or $program.ExitCode -ne 0) {
            throw "$Path failed to close cleanly"
        }
    } catch {
        $log = Join-Path $env:LOCALAPPDATA 'SecondMonitor\startup-error.txt'
        if (Test-Path $log) { Get-Content $log }
        throw
    } finally {
        if (!$program.HasExited) { $program.Kill(); $program.WaitForExit() }
        $program.Dispose()
    }
}

if ($ReleaseBuild) {
    . ./installer/ReleaseFiles.ps1
    $version = ([xml](Get-Content -Raw 'pc/SecondMonitorServer.csproj')).Project.PropertyGroup.Version |
        Where-Object { $_ } | Select-Object -First 1
    Test-DashboardStartup '.\app\SecondMonitor.exe' $false
    Test-DashboardStartup "$(Get-ReleaseDirectory $version)\SecondMonitor-$version.exe" $false
} else {
    Test-DashboardStartup '.\app\SecondMonitor.exe' $true
    Test-DashboardStartup '.\app-single\SecondMonitor-local.exe' $true
}
