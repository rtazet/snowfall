@echo off
rem Remove Snowfall installed by install.bat: process, autostart entry, Start menu shortcut, program folder.
rem Settings in %APPDATA%\Snowfall are kept unless you answer Y.
setlocal
set "DEST=%LOCALAPPDATA%\Snowfall"
set "LNK=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Snowfall.lnk"

taskkill /im Snowfall.exe /f >nul 2>&1
ping -n 2 127.0.0.1 >nul

reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Snowfall /f >nul 2>&1
if exist "%LNK%" del /q "%LNK%"
if exist "%DEST%" rd /s /q "%DEST%"

choice /c YN /d N /t 15 /m "Also delete settings and logs in %APPDATA%\Snowfall (default N in 15 s)"
if not errorlevel 2 rd /s /q "%APPDATA%\Snowfall"

echo Snowfall removed.
