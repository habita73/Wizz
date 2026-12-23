@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -WindowStyle Hidden -Command "Get-Process -Name 'Wizz.Presentation' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and ([System.IO.Path]::GetDirectoryName($_.Path)).Equals($PWD.Path, [System.StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force -ErrorAction SilentlyContinue"
endlocal
