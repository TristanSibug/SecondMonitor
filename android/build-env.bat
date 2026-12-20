@echo off
rem Called inside build-installer.bat or a temporary command shell. No permanent changes to Windows.
rem A runtime bundled with an editor may run Gradle but lack the Android build tools.
set "JDK="
for %%J in ("%JAVA_HOME%" "%ProgramFiles%\Android\Android Studio\jbr" "%JAVA_HOME_21_X64%") do (
    if not defined JDK if not "%%~J"=="" if exist "%%~J\bin\java.exe" if exist "%%~J\bin\javac.exe" if exist "%%~J\bin\jlink.exe" set "JDK=%%~J"
)
if not defined JDK (
    echo A full JDK with javac.exe and jlink.exe is required.
    echo Install Android Studio or set JAVA_HOME to a full JDK 21 folder.
    exit /b 1
)
set "JAVA_HOME=%JDK%"
if not defined ANDROID_HOME if defined ANDROID_SDK_ROOT set "ANDROID_HOME=%ANDROID_SDK_ROOT"
if not defined ANDROID_HOME if exist "%LOCALAPPDATA%\Android\Sdk" set "ANDROID_HOME=%LOCALAPPDATA%\Android\Sdk"

exit /b 0
