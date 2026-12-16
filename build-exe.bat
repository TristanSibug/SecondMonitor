@echo off
REM ==========================================================
REM  build-exe.bat - builds the program into the "app" folder
REM
REM  Result: app\SecondMonitor.exe  (plus a few small files next to it
REM  that it needs: keep them together in the same folder).
REM  It does not contain .NET. A PC needs the ".NET 10 Desktop Runtime"
REM  installed to run it (the .NET 10 SDK includes it).
REM
REM  Want ONE single exe file instead? Use build-single-file.bat.
REM ==========================================================

setlocal
echo Exit Second Monitor from the system tray before rebuilding or launching.

dotnet publish "%~dp0pc\SecondMonitorServer.csproj" -c Release -p:LocalBuild=true -o "%~dp0app"
if errorlevel 1 (
    echo.
    echo BUILD FAILED. Check the first error above.
    echo For NuGet restore errors, check NuGet.Config and access to api.nuget.org.
    if /i not "%~1"=="--no-pause" pause
    exit /b 1
)

echo.
echo Done. Your program is: "%~dp0app\SecondMonitor.exe"
echo Look for "Local build" in the title and the Quality dropdown.
if /i not "%~1"=="--no-pause" pause
exit /b 0
