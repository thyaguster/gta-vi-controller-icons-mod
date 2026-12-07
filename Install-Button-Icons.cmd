@echo off
powershell.exe -STA -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-From-Source.ps1"
exit /b %errorlevel%
