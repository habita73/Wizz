@echo off
setlocal
chcp 65001 >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Wizz-Allow-Firewall.ps1" %*
exit /b %errorlevel%
