@echo off
rem ------------------------------------------------------------
rem  WorkLog build script
rem  Uses the C# compiler bundled with Windows (.NET Framework 4.x).
rem  No Visual Studio / .NET SDK / internet connection required.
rem ------------------------------------------------------------
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found. .NET Framework 4.x is required.
    pause
    exit /b 1
)

if not exist bin mkdir bin

"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /warn:4 ^
    /out:bin\WorkLog.exe ^
    /r:System.dll /r:System.Core.dll /r:System.Data.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    src\*.cs

if errorlevel 1 (
    echo.
    echo [ERROR] Build failed. If WorkLog.exe is running, exit it from the tray icon and retry.
    pause
    exit /b 1
)

echo.
echo Build succeeded: %~dp0bin\WorkLog.exe
endlocal
