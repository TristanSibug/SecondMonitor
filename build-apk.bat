@echo off
setlocal
rem A runtime bundled with an editor may run Gradle but lack the Android build tools.
set "JDK="
for %%J in ("%JAVA_HOME%" "%ProgramFiles%\Android\Android Studio\jbr" "%JAVA_HOME_21_X64%") do (
    if not defined JDK if not "%%~J"=="" if exist "%%~J\bin\java.exe" if exist "%%~J\bin\javac.exe" if exist "%%~J\bin\jlink.exe" set "JDK=%%~J"
)
if not defined JDK (
    echo A full JDK with javac.exe and jlink.exe is required.
    echo Install Android Studio or set JAVA_HOME to a full JDK 21 folder.
    goto failed
)
set "JAVA_HOME=%JDK%"
if not defined ANDROID_HOME if exist "%LOCALAPPDATA%\Android\Sdk" set "ANDROID_HOME=%LOCALAPPDATA%\Android\Sdk"

pushd "%~dp0android" || goto failed
echo Using JDK "%JAVA_HOME%"
call gradlew.bat "-Dorg.gradle.java.home=%JAVA_HOME%" :app:assembleDebug
if errorlevel 1 (
    popd
    goto failed
)
for %%F in ("app\build\outputs\apk\debug\*.apk") do (
    echo APK ready: "%%~fF"
    call :checkSigner "%%~fF"
)
popd
if /i not "%~1"=="--no-pause" pause
exit /b 0

:failed
if /i not "%~1"=="--no-pause" pause
exit /b 1

:checkSigner
rem Compare only the public certificate. No keystore or password is needed.
set "APK_FILE=%~1"
set "APK_SIGNER=%ANDROID_HOME%\build-tools\36.0.0\lib\apksigner.jar"
if not exist "%APK_SIGNER%" goto unknownSigner
set "V11_SHA256=3e8d15883266c7a41c19fc7c31c29fe4f1c2fc616fab1c1b9e7db93c82b1607e"
powershell.exe -NoProfile -Command ^
    "$certs = & (Join-Path $env:JAVA_HOME 'bin\java.exe') -jar $env:APK_SIGNER verify --print-certs $env:APK_FILE;" ^
    "if ($LASTEXITCODE -ne 0) { exit 2 };" ^
    "$digests = @($certs -match '^Signer #\d+ certificate SHA-256 digest: [0-9a-f]{64}$');" ^
    "if ($digests.Count -ne 1) { exit 2 };" ^
    "if ($digests[0].EndsWith($env:V11_SHA256, [StringComparison]::OrdinalIgnoreCase)) { exit 0 };" ^
    "exit 3"
if "%errorlevel%"=="3" (
    echo Android signing key DOES NOT MATCH the published v1.1 APK.
    echo Keep the installed app. Use the original signing key to update in place.
    exit /b 0
)
if errorlevel 1 goto unknownSigner
echo Android signing key MATCHES the published v1.1 APK.
echo You can test an in-place update. This is still a debug build.
exit /b 0

:unknownSigner
echo Could not check the Android signing key. Verify ANDROID_HOME and Build-Tools 36.0.0.
exit /b 0
