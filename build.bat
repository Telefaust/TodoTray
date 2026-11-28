@echo off
rem TodoTray - Copyright (c) Andrey "Telefaust" Bogachev
rem Build: TodoTray.exe (.NET Framework 4.8, no dependencies)
setlocal
cd /d "%~dp0"

set "CSC="
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%VSWHERE%" (
  for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -prerelease -products * -find MSBuild\**\Bin\Roslyn\csc.exe`) do set "CSC=%%i"
)
if not defined CSC (
  echo Roslyn csc.exe not found. Install Visual Studio or Build Tools with .NET desktop workload.
  exit /b 1
)

set "REF=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if not exist "%REF%\mscorlib.dll" set "REF=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"

if not exist src\app_alert.ico powershell -NoProfile -ExecutionPolicy Bypass -File tools\make_icon.ps1

"%CSC%" -nologo -noconfig -nostdlib+ -target:winexe -platform:anycpu -optimize+ -langversion:7.3 -codepage:65001 ^
  -out:TodoTray.exe ^
  -win32icon:src\app.ico -win32manifest:src\app.manifest ^
  -resource:src\app.ico,TodoTray.app.ico ^
  -resource:src\app_alert.ico,TodoTray.app_alert.ico ^
  -reference:"%REF%\mscorlib.dll" ^
  -reference:"%REF%\System.dll" ^
  -reference:"%REF%\System.Core.dll" ^
  -reference:"%REF%\System.Drawing.dll" ^
  -reference:"%REF%\System.Windows.Forms.dll" ^
  src\*.cs
if errorlevel 1 exit /b 1
echo OK: %CD%\TodoTray.exe
