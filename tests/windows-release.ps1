# Exercise both branches in a disposable copy. Never upload these test builds.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$env:RUNNER_TEMP) { throw 'CI only.' }
$checkout = Join-Path $env:RUNNER_TEMP 'Setup test'
$archive = Join-Path $env:RUNNER_TEMP 'Setup-test.zip'
git archive -o $archive HEAD
if ($LASTEXITCODE) { throw 'Could not export a clean checkout.' }
Expand-Archive -LiteralPath $archive -DestinationPath $checkout
$env:ANDROID_USER_HOME = Join-Path $env:RUNNER_TEMP 'test-android-user'
$env:JAVA_HOME = $env:JAVA_HOME_21_X64

function Test-Build([string]$Command, [switch]$ExpectMismatch) {
    cmd.exe /d /c "$Command --no-pause > builder.log 2>&1"
    $result = $LASTEXITCODE
    $log = Get-Content -LiteralPath builder.log -Raw
    Write-Host $log
    if ($ExpectMismatch) {
        if ($result -ne 0 -and $log.Contains('DOES NOT MATCH')) { return }
    } elseif ($result -eq 0) { return }
    $errors = ($log -split '\r?\n' | Where-Object { $_ -match 'error|failed|exception|throw|^e:|^>' }) -join ' '
    throw "Unexpected $Command exit $result. $errors"
}

Push-Location -LiteralPath $checkout
try {
    Test-Build build-apk.bat
    $debug = Get-Item android/app/build/outputs/apk/debug/SecondMonitor-*-debug.apk
    $tools = Join-Path $env:ANDROID_HOME 'build-tools/36.0.0'
    $cert = (& "$env:JAVA_HOME/bin/java.exe" -jar "$tools/lib/apksigner.jar" verify --print-certs $debug.FullName) -join "`n"
    if ($LASTEXITCODE -or $cert -notmatch 'Signer #1 certificate SHA-256 digest: ([0-9a-f]{64})') {
        throw 'Cannot read temporary signing certificate.'
    }
    $digest = $Matches[1]
    Set-Content installer/SecondMonitor.apk 'existing file'
    Test-Build build-installer.bat -ExpectMismatch
    if ((Get-Content installer/SecondMonitor.apk -Raw).Trim() -ne 'existing file' -or
        (Test-Path installer/output/SecondMonitor*.exe)) {
        throw 'The rejected build changed the installer inputs or outputs.'
    }

    # Trust the disposable certificate only in this isolated copy.
    Set-Content android/v1.1-certificate.sha256 $digest -Encoding ascii
    Test-Build build-installer.bat
    $release = Get-Item android/app/build/outputs/apk/release/SecondMonitor-*.apk
    $hash = (Get-FileHash $release.FullName).Hash
    foreach ($file in @('installer/SecondMonitor.apk', "installer/output/$($release.Name)")) {
        if ((Get-FileHash $file).Hash -ne $hash) { throw "Incorrect APK at $file" }
    }
    $manifest = & "$tools/aapt.exe" dump badging $release.FullName
    if ($LASTEXITCODE -or ($manifest -match 'application-debuggable')) { throw 'Invalid release APK.' }
    if (!(Test-Path installer/output/SecondMonitorSetup-*.exe) -or !(Test-Path installer/output/SecondMonitor-*.exe)) {
        throw 'Missing Windows release files.'
    }
} finally {
    Pop-Location
}
