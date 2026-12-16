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
for %%F in ("app\build\outputs\apk\debug\*.apk") do echo APK ready: "%%~fF"
popd
if /i not "%~1"=="--no-pause" pause
exit /b 0

:failed
if /i not "%~1"=="--no-pause" pause
exit /b 1
