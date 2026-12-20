# Exercise the publishing step on disposable files, including a failed rebuild.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../installer/ReleaseFiles.ps1"
foreach ($version in @{'1.6.0'='v1.6'; '1.6.1'='v1.6.1'; '2.0.0'='v2.0'; '1.10.10'='v1.10.10'}.GetEnumerator()) {
    if ((Split-Path -Leaf (Get-ReleaseDirectory $version.Key)) -ne $version.Value) {
        throw "Incorrect output folder for $($version.Key)"
    }
}

$root = Join-Path ([IO.Path]::GetTempPath()) "Release test $([guid]::NewGuid())"
$dir = Join-Path $root 'v1.6'
$files = @("$root/SecondMonitor-1.2.apk", "$root/SecondMonitor-1.6.0.exe", "$root/SecondMonitorSetup-1.6.0.exe")
try {
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    Set-Content -LiteralPath "$dir/SecondMonitor-1.1.apk" -Value 'old APK'
    Set-Content -LiteralPath "$dir/SecondMonitor-1.6.0.exe" -Value 'old EXE'
    Set-Content -LiteralPath "$dir/notes.txt" -Value 'keep'
    Set-Content -LiteralPath $files[0] -Value 'new'
    $failed = $false
    try { Publish-ReleaseFiles $dir $files } catch { $failed = $true }
    if (!$failed -or (Test-Path "$dir/SecondMonitor-1.2.apk") -or
        (Get-Content "$dir/SecondMonitor-1.1.apk") -ne 'old APK' -or
        (Get-Content "$dir/SecondMonitor-1.6.0.exe") -ne 'old EXE') {
        throw 'A partial publish damaged the previous release.'
    }
    Set-Content -LiteralPath $files -Value 'new'
    Publish-ReleaseFiles $dir $files
    foreach ($source in $files) {
        if ((Get-Content (Join-Path $dir (Split-Path -Leaf $source))) -ne 'new') { throw 'Release file missing.' }
    }
    if ((Get-Content "$dir/notes.txt") -ne 'keep' -or (Test-Path "$dir/SecondMonitor-1.1.apk") -or
        @(Get-ChildItem -LiteralPath $root -Force).Count -ne 1) { throw 'Incorrect rebuild cleanup.' }
    Write-Host 'Version folders, rebuild and rollback passed.'
} finally {
    Remove-Item -LiteralPath $root -Force -Recurse
}
