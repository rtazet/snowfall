@echo off
rem Install Snowfall for the current user (no admin rights needed):
rem   - copies Snowfall.exe (+ .config) to %LOCALAPPDATA%\Snowfall
rem   - adds a Start menu shortcut "Snowfall"
rem   - optionally enables "launch at login"
rem Builds the exe first if it is missing. Run again to update.
setlocal
cd /d "%~dp0"
set "DEST=%LOCALAPPDATA%\Snowfall"
set "LNK=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Snowfall.lnk"
set "RUNKEY=HKCU\Software\Microsoft\Windows\CurrentVersion\Run"

if not exist Snowfall.exe (
  echo Snowfall.exe not found - building it first...
  call build.bat
  if errorlevel 1 exit /b 1
)

rem Close a running copy, otherwise the exe is locked and cannot be replaced.
taskkill /im Snowfall.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul

if not exist "%DEST%" mkdir "%DEST%"
if /i not "%CD%"=="%DEST%" (
  copy /y Snowfall.exe "%DEST%\" >nul
  if errorlevel 1 (
    echo Could not copy Snowfall.exe to %DEST%
    exit /b 1
  )
  if exist Snowfall.exe.config copy /y Snowfall.exe.config "%DEST%\" >nul
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:APPDATA+'\Microsoft\Windows\Start Menu\Programs\Snowfall.lnk'); $s.TargetPath=$env:LOCALAPPDATA+'\Snowfall\Snowfall.exe'; $s.WorkingDirectory=$env:LOCALAPPDATA+'\Snowfall'; $s.Description='Pre-New-Year snow over your windows'; $s.Save()"
if errorlevel 1 (
  echo Could not create the Start menu shortcut.
) else (
  echo Start menu shortcut: Snowfall
)

rem Autostart: if it is already on, just repoint it to the installed copy; otherwise ask.
reg query "%RUNKEY%" /v Snowfall >nul 2>&1
if not errorlevel 1 (
  reg add "%RUNKEY%" /v Snowfall /t REG_SZ /d "\"%DEST%\Snowfall.exe\"" /f >nul
  echo Launch at login: updated to the installed copy.
) else (
  choice /c YN /m "Start Snowfall automatically when you sign in"
  if not errorlevel 2 (
    reg add "%RUNKEY%" /v Snowfall /t REG_SZ /d "\"%DEST%\Snowfall.exe\"" /f >nul
    echo Launch at login: on.
  )
)

echo Installed to %DEST%
start "" "%DEST%\Snowfall.exe"
echo Started. Look for the snowflake in the tray (it may be under the hidden-icons arrow).
