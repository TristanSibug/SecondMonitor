@echo off
setlocal
call "%~dp0android\build-env.bat"
if errorlevel 1 goto failed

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
set "V11_SHA256="
set /p "V11_SHA256="<"%~dp0android\v1.1-certificate.sha256"
if not defined V11_SHA256 goto unknownSigner
powershell.exe -NoProfile -Command ^
    "$certs = & (Join-Path $env:JAVA_HOME 'bin\java.exe') --enable-native-access=ALL-UNNAMED -jar $env:APK_SIGNER verify --print-certs $env:APK_FILE;" ^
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
