@echo off
setlocal
cd /d "%~dp0"
set ASPNETCORE_ENVIRONMENT=Production
if not defined DOTNET_BUNDLE_EXTRACT_BASE_DIR set "DOTNET_BUNDLE_EXTRACT_BASE_DIR=%LOCALAPPDATA%\Wizz\runtime"
set "URL=http://127.0.0.1:5183"
if exist "%~dp0Wizz-PhoneUSB.ps1" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0Wizz-PhoneUSB.ps1" -Quiet >nul 2>&1
curl.exe -s -f -o nul --max-time 2 %URL%/login >nul 2>&1
if not errorlevel 1 (
    start "" %URL%
    exit /b 0
)
powershell.exe -NoProfile -WindowStyle Hidden -Command "Start-Process -FilePath 'Wizz.Presentation.exe' -WorkingDirectory $PWD.Path -ArgumentList '--urls','http://127.0.0.1:5183' -WindowStyle Hidden"
for /l %%i in (1,1,30) do (
    curl.exe -s -f -o nul --max-time 1 %URL%/login >nul 2>&1
    if not errorlevel 1 goto ready
    ping -n 2 127.0.0.1 >nul
)
:ready
start "" %URL%
endlocal
