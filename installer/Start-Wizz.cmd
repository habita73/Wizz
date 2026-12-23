@echo off
setlocal
cd /d "%~dp0"
set ASPNETCORE_ENVIRONMENT=Production
if not defined DOTNET_BUNDLE_EXTRACT_BASE_DIR set "DOTNET_BUNDLE_EXTRACT_BASE_DIR=%LOCALAPPDATA%\Wizz\runtime"
set "URL=http://127.0.0.1:5183"
curl.exe -s -f -o nul --max-time 2 %URL%/login >nul 2>&1
if not errorlevel 1 (
    start "" %URL%
    exit /b 0
)
start "Wizz Server" "%~dp0Wizz.Presentation.exe" --urls %URL%
timeout /t 3 /nobreak >nul
start "" %URL%
endlocal
