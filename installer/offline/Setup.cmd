@echo off
setlocal
pushd "%~dp0" || exit /b 1
echo Second Monitor - Offline setup for Windows x64
echo Checking extracted files...
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; foreach ($line in (Get-Content -LiteralPath 'SHA256SUMS.txt')) { $hash,$file=$line -split '  ',2; if ((Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash -ne $hash) { throw ('Damaged file: '+$file) } }"
if errorlevel 1 goto failed
echo.
echo A virtual display is only needed for an extended desktop.
echo Skip this step if you already have a working driver.
choice /C YN /M "Open the included Virtual Driver Control"
if errorlevel 2 goto tablet
start "" /wait "Driver\VirtualDriverControl.exe"
:tablet
echo Connect and authorize exactly one tablet for USB debugging.
choice /C YN /M "Install the bundled Android app 1.1 or update an older installation"
if errorlevel 2 goto launch
"platform-tools\adb.exe" install -r "SecondMonitor.apk"
if errorlevel 1 (
  echo Tablet installation failed. Check USB authorization and version compatibility.
  echo Keep any newer installation. See START-HERE.txt for details.
  pause
)
:launch
start "" "SecondMonitor.exe"
popd
exit /b 0
:failed
echo Verification failed. Extract a fresh copy of the complete ZIP and try again.
pause
popd
exit /b 1
