$ErrorActionPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $dir) { $dir = (Get-Location).Path }
Set-Location -LiteralPath $dir

$url = 'http://127.0.0.1:5183'

function Test-WizzReady {
    try {
        $response = Invoke-WebRequest -Uri "$url/login" -UseBasicParsing -TimeoutSec 2
        return ($response.StatusCode -ge 200 -and $response.StatusCode -lt 400)
    } catch {
        return $false
    }
}

if (Test-WizzReady) {
    Start-Process $url
    exit 0
}

$phoneHelper = Join-Path $dir 'Wizz-PhoneUSB.ps1'
if (Test-Path -LiteralPath $phoneHelper) {
    try {
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File $phoneHelper -Quiet | Out-Null
    } catch { }
}

$env:ASPNETCORE_ENVIRONMENT = 'Production'
if (-not $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR) {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $env:LOCALAPPDATA 'Wizz\runtime'
}

$exe = Join-Path $dir 'Wizz.Presentation.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    exit 1
}

Start-Process -FilePath $exe -WorkingDirectory $dir -ArgumentList '--urls', $url -WindowStyle Hidden

for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Milliseconds 700
    if (Test-WizzReady) { break }
}

Start-Process $url
exit 0
