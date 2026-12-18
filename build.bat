@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"
title HyperShot build

rem build.bat /ci : no pauses, no start at the end, and a failed model download fails the build
rem (used by the GitHub Actions workflow that makes the installer).
set "CI_MODE="
if /i "%~1"=="/ci" set "CI_MODE=1"
set "PAUSE=pause"
if defined CI_MODE set "PAUSE=echo."

rem Built-in C# compiler of .NET Framework 4.x (present in every Windows 10/11), no SDK needed.
set "FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo [ERROR] csc.exe not found in %SystemRoot%\Microsoft.NET\Framework*\v4.0.30319
  echo Enable ".NET Framework 4.8 Advanced Services" in "Turn Windows features on or off".
  %PAUSE% & exit /b 1
)

set "WM=%SystemRoot%\System32\WinMetadata"
if not exist "%WM%\Windows.Media.winmd" (
  echo [ERROR] %WM%\Windows.Media.winmd not found. Windows 10 or 11 is required.
  %PAUSE% & exit /b 1
)

if exist HyperShot.exe (
  tasklist /FI "IMAGENAME eq HyperShot.exe" 2>nul | find /I "HyperShot.exe" >nul && (
    echo HyperShot is running - closing it before rebuilding...
    taskkill /IM HyperShot.exe /F >nul 2>&1
    timeout /t 1 >nul
  )
)

echo Downloading PaddleOCR models and ONNX Runtime (first time ~80 MB, then only checks)...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\fetch-models.ps1"
if errorlevel 1 (
  if defined CI_MODE (
    echo [ERROR] The models could not be downloaded.
    exit /b 1
  )
  echo.
  echo [WARNING] PaddleOCR could not be downloaded. HyperShot will still work with the Windows OCR engine.
  echo           Run build.bat again later to retry.
  echo.
)

set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll"
for %%F in (System.Runtime.dll System.Runtime.WindowsRuntime.dll System.Runtime.InteropServices.WindowsRuntime.dll System.Threading.Tasks.dll) do (
  if exist "%FW%\%%F" set "REFS=!REFS! /r:"%FW%\%%F""
)
for %%F in ("%WM%\*.winmd") do set "REFS=!REFS! /r:"%%~fF""

rem Interface translations: src\lang\<code>.txt -> resource HyperShot.lang.<code>.txt
set "LANGRES="
for %%F in (src\lang\*.txt) do set "LANGRES=!LANGRES! /resource:src\lang\%%~nxF,HyperShot.lang.%%~nxF"

echo Compiling HyperShot.exe ...
"%FW%\csc.exe" /nologo /noconfig /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output ^
  /nowarn:1701,1702,0414 /win32icon:src\app.ico /win32manifest:src\app.manifest /out:HyperShot.exe ^
  /resource:src\res\tray-dark.ico,HyperShot.tray-dark.ico /resource:src\res\tray-dark-rec.ico,HyperShot.tray-dark-rec.ico ^
  /resource:src\res\tray-light.ico,HyperShot.tray-light.ico /resource:src\res\tray-light-rec.ico,HyperShot.tray-light-rec.ico ^
  /resource:src\res\app-112.png,HyperShot.app-112.png ^
  !LANGRES! ^
  !REFS! src\*.cs > build.log 2>&1
set ERR=%ERRORLEVEL%
type build.log | findstr /V /C:"only supports language versions up to C# 5" /C:"https://go.microsoft.com/fwlink" /C:"This compiler is provided as part of"

if not "%ERR%"=="0" (
  echo.
  echo [FAILED] See build.log - send it to Claude.
  %PAUSE% & exit /b 1
)
echo.
if defined CI_MODE (
  echo [OK] HyperShot.exe is ready.
  exit /b 0
)
echo [OK] HyperShot.exe is ready. Starting it...
start "" "%~dp0HyperShot.exe"
timeout /t 3 >nul
