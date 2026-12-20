# Invoked by build-installer.bat with the local JDK, Android SDK and Inno Setup.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\ReleaseFiles.ps1"
$root = Split-Path -Parent $PSScriptRoot
$android = Join-Path $root 'android'
$project = Join-Path $root 'pc\SecondMonitorServer.csproj'
$installer = Join-Path $PSScriptRoot 'SecondMonitor.iss'
$output = Join-Path $PSScriptRoot 'output'
$stage = Join-Path $output ('.build-' + [guid]::NewGuid().ToString('N'))

function Confirm-TabletUpdate([string]$Apk, [string]$Version, [int]$Code) {
    $tools = Join-Path $env:ANDROID_HOME 'build-tools\36.0.0'
    $java = Join-Path $env:JAVA_HOME 'bin\java.exe'
    $signer = Join-Path $tools 'lib\apksigner.jar'
    $aapt = Join-Path $tools 'aapt.exe'
    if (!(Test-Path -LiteralPath $aapt) -or !(Test-Path -LiteralPath $signer)) {
        throw 'Install Android SDK Build-Tools 36.0.0 and check ANDROID_HOME.'
    }

    $certs = & $java --enable-native-access=ALL-UNNAMED -jar $signer verify --print-certs $Apk
    if ($LASTEXITCODE -ne 0) { throw 'APK signature verification failed.' }
    $digests = @($certs -match '^Signer #\d+ certificate SHA-256 digest: [0-9a-f]{64}$')
    $expected = (Get-Content -LiteralPath "$android\v1.1-certificate.sha256" -Raw).Trim()
    if ($expected -notmatch '^[0-9a-f]{64}$' -or $digests.Count -ne 1 -or
        $digests[0] -ne "Signer #1 certificate SHA-256 digest: $expected") {
        throw 'Signing key DOES NOT MATCH the published v1.1 APK. Use the PC and account with the original debug.keystore. Do not uninstall the tablet app.'
    }

    $manifest = (& $aapt dump badging $Apk) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the compiled Android manifest.' }
    $identity = "package: name='com.example.secondmonitor' versionCode='$Code' versionName='$Version'"
    if ($Code -le 2 -or !$manifest.Contains($identity)) {
        throw 'APK must match the project package and version and have a newer version code than v1.1.'
    }
    if (!$manifest.Contains("sdkVersion:'21'")) {
        throw 'The tablet APK must still support Android 5.0 (API 21).'
    }
    if ($manifest -match 'application-debuggable|application-testOnly') {
        throw 'Refusing to package a debuggable or test-only APK.'
    }
    Write-Host "Verified Android $Version (code $Code). Signing key matches v1.1 and debugging is off."
}

# Keep the output filenames in sync with the projects and reject stale outputs.
$windows = ([xml](Get-Content -LiteralPath $project -Raw)).SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($windows -notmatch '^\d+\.\d+\.\d+$' -or
    !(Get-Content -LiteralPath $installer -Raw).Contains('#define MyAppVersion "' + $windows + '"')) {
    throw 'The Windows app and installer must have the same version.'
}
$gradle = Get-Content -LiteralPath "$android\app\build.gradle.kts" -Raw
$version = [regex]::Match($gradle, '(?m)^\s*versionName\s*=\s*"(\d+(?:\.\d+)+)"').Groups[1].Value
$code = [int][regex]::Match($gradle, '(?m)^\s*versionCode\s*=\s*(\d+)\s*$').Groups[1].Value
if (!$version -or $code -le 2) { throw 'Check the Android version name and version code.' }
if (!$env:ANDROID_HOME) { throw 'Set ANDROID_HOME to your Android SDK directory.' }
if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK.' }

$releaseDir = Get-ReleaseDirectory $windows
$apkName = "SecondMonitor-$version.apk"
$setupName = "SecondMonitorSetup-$windows.exe"
$portableName = "SecondMonitor-$windows.exe"
$publish = Join-Path $stage 'app'
$apk = Join-Path $stage $apkName
New-Item -ItemType Directory -Path $stage -Force | Out-Null
try {
    Write-Host "Building Android $version for existing v1.1 installations..."
    Push-Location -LiteralPath $android
    try {
        & .\gradlew.bat "-Dorg.gradle.java.home=$env:JAVA_HOME" '-PsignTabletUpdate=true' :app:assembleRelease
        if ($LASTEXITCODE -ne 0) { throw 'Android release build failed.' }
    } finally {
        Pop-Location
    }
    Copy-Item -LiteralPath "$android\app\build\outputs\apk\release\$apkName" -Destination $apk
    Confirm-TabletUpdate $apk $version $code

    Write-Host "Building Windows $windows and the portable EXE..."
    $common = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
        '-p:LocalBuild=false', '-p:DebugType=none')
    & dotnet @common -o $publish
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath "$publish\SecondMonitor.exe")) {
        throw 'Windows publish failed.'
    }
    & dotnet @common '-p:PublishSingleFile=true' -o "$stage\portable"
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath "$stage\portable\$portableName")) {
        throw 'Portable Windows publish failed.'
    }

    Write-Host 'Compiling Setup with the verified APK...'
    & $env:ISCC "/DAppSource=$publish" "/DTabletApk=$apk" "/O$stage" $installer
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath "$stage\$setupName")) {
        throw 'Inno Setup failed to build the installer.'
    }

    # Never use an existing app folder or APK as an input to the release build.
    Copy-Item -LiteralPath $apk -Destination "$PSScriptRoot\SecondMonitor.apk" -Force
    Publish-ReleaseFiles $releaseDir @($apk, "$stage\portable\$portableName", "$stage\$setupName")
    Write-Host "`nBuild successful. Release files in $releaseDir"
    Write-Host "  $setupName"
    Write-Host "  $portableName"
    Write-Host "  $apkName"
} finally {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
