@echo off
setlocal
rem One local release build. Keep the original tablet signing key on this PC.
echo Exit Second Monitor from the system tray before rebuilding this version.
call "%~dp0android\build-env.bat"
if errorlevel 1 goto failed

REM An explicit ISCC path supports portable or custom Inno Setup 7 installations.
if defined ISCC (
    if exist "%ISCC%" goto build
    echo The configured ISCC compiler was not found: "%ISCC%"
    goto failed
)

REM Prefer the 64-bit edition, then check the other standard install locations.
set "ISCC=%ProgramFiles%\Inno Setup 7\ISCC.exe"
if exist "%ISCC%" goto build
set "ISCC=%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe"
if exist "%ISCC%" goto build
set "ISCC=%ProgramFiles(x86)%\Inno Setup 7 (32-bit)\ISCC.exe"
if exist "%ISCC%" goto build
set "ISCC=%LocalAppData%\Programs\Inno Setup 7\ISCC.exe"
if exist "%ISCC%" goto build
set "ISCC=%LocalAppData%\Programs\Inno Setup 7 (32-bit)\ISCC.exe"
if exist "%ISCC%" goto build
for /f "delims=" %%I in ('where ISCC.exe 2^>nul') do (
    set "ISCC=%%I"
    goto build
)
goto noinno

:build
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0installer\Build-Release.ps1"
if errorlevel 1 goto failed
if /i not "%~1"=="--no-pause" pause
exit /b 0

:noinno
echo Inno Setup 7 was not found. Install it from https://jrsoftware.org/isinfo.php
echo For a custom installation, set ISCC to the full path of its ISCC.exe.

:failed
echo BUILD FAILED. Do not distribute files from an earlier build.
if /i not "%~1"=="--no-pause" pause
exit /b 1
