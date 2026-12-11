@echo off
rem Build Snowfall.exe with the C# compiler that ships with Windows (.NET Framework 4.x). No SDK needed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe not found. Install .NET Framework 4.x ^(it is built into Windows 10/11^).
  exit /b 1
)
set ICON=
if exist snowfall.ico set ICON=/win32icon:snowfall.ico
"%CSC%" /nologo /target:winexe /optimize+ /unsafe /codepage:65001 /out:Snowfall.exe %ICON% /win32manifest:app.manifest ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
  Native.cs Core.cs Render.cs Weather.cs App.cs
if errorlevel 1 (
  echo Build FAILED.
  exit /b 1
)
echo Built %CD%\Snowfall.exe
echo Run it:  .\Snowfall.exe        (in PowerShell the ".\" is required; add  --stats  to log CPU/memory numbers to %%APPDATA%%\Snowfall\stats.log)
