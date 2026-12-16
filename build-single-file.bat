@echo off
setlocal
REM Build with the .NET 10 SDK. Run with the .NET 10 Desktop Runtime.
REM Use --no-pause for automation.
set "output=%~dp0app-single"
set "exe=%output%\SecondMonitor-local.exe"
echo Building "%~dp0pc\SecondMonitorServer.csproj"
echo Exit Second Monitor from the system tray before rebuilding or launching.
dotnet publish "%~dp0pc\SecondMonitorServer.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:LocalBuild=true -p:EnableSingleFileAnalyzer=false -p:DebugType=none -o "%output%"
if errorlevel 1 goto failed
if not exist "%exe%" goto failed
echo.
echo Built successfully. Open this file:
echo "%exe%"
echo Look for "Local build" in the title and the Quality dropdown.
echo Older numbered EXEs and installed shortcuts are unchanged.
if /i not "%~1"=="--no-pause" pause
exit /b 0

:failed
echo.
echo BUILD FAILED. Any existing EXE may be from a previous build.
echo Check the first error above. For NuGet restore errors, check NuGet.Config and access to api.nuget.org.
if /i not "%~1"=="--no-pause" pause
exit /b 1
