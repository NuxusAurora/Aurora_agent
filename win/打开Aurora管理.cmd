@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -File "%~dp0scripts\gateway.ps1" -Action Connect
if errorlevel 1 goto failed
powershell.exe -NoProfile -File "%~dp0scripts\gateway.ps1" -Action Admin
if errorlevel 1 goto failed
exit /b 0
:failed
echo Unable to open Aurora Admin. Check your SSH connection and try again.
pause
exit /b 1
