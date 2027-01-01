$ErrorActionPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $dir) { $dir = (Get-Location).Path }
Set-Location -LiteralPath $dir

# المنفذ يُقرأ من إعدادات الشبكة المحلية إن وُجدت (افتراضي 5183)، وعناوين الاستماع يقررها التطبيق نفسه.
$port = 5183
try {
    $netPath = Join-Path $env:LOCALAPPDATA 'Wizz\network-settings.json'
    if (Test-Path -LiteralPath $netPath) {
        $net = Get-Content -LiteralPath $netPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($net.port -and $net.port -ge 1024 -and $net.port -le 65535) { $port = [int]$net.port }
    }
} catch { }
$url = "http://127.0.0.1:$port"
$exe = Join-Path $dir 'Wizz.Presentation.exe'
$dirFull = [System.IO.Path]::GetFullPath($dir).TrimEnd('\')

function Test-WizzReady {
    try {
        $response = Invoke-WebRequest -Uri "$url/login" -UseBasicParsing -TimeoutSec 2
        return ($response.StatusCode -ge 200 -and $response.StatusCode -lt 400)
    } catch {
        return $false
    }
}

function Test-WebView2Runtime {
    $clients = @(
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
        'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
        'HKCU:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
    )
    foreach ($client in $clients) {
        $pv = (Get-ItemProperty -LiteralPath $client -ErrorAction SilentlyContinue).pv
        if ($pv -and $pv -ne '0.0.0.0') { return $true }
    }
    return $false
}

function Show-ExistingWizzWindow {
    $proc = Get-Process -Name 'Wizz.Presentation' -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and ([System.IO.Path]::GetDirectoryName($_.Path).TrimEnd('\')).Equals($dirFull, [System.StringComparison]::OrdinalIgnoreCase) -and $_.MainWindowHandle -ne 0
    } | Select-Object -First 1
    if (-not $proc) { return $false }
    try {
        if (-not ('WizzNative.Window' -as [type])) {
            Add-Type -Namespace WizzNative -Name Window -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindowAsync(System.IntPtr hWnd, int nCmdShow);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr hWnd);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void SwitchToThisWindow(System.IntPtr hWnd, bool fAltTab);
'@
        }
        [WizzNative.Window]::ShowWindowAsync($proc.MainWindowHandle, 9) | Out-Null
        [WizzNative.Window]::SwitchToThisWindow($proc.MainWindowHandle, $true)
        [WizzNative.Window]::SetForegroundWindow($proc.MainWindowHandle) | Out-Null
        return $true
    } catch {
        return $false
    }
}

if (Test-WizzReady) {
    # الخادم يعمل: أعِد نافذة التطبيق إلى المقدمة إن كانت مفتوحة، وإلا فافتح الواجهة في المتصفح.
    if (-not (Show-ExistingWizzWindow)) { Start-Process $url }
    exit 0
}

$phoneHelper = Join-Path $dir 'Wizz-PhoneUSB.ps1'
if (Test-Path -LiteralPath $phoneHelper) {
    try {
        # تشغيل مستقل بلا انتظار ولا أنبوب إخراج: خدمة adb التي يبدأها المساعد قد تحتفظ بمقبض الإخراج فلا نعلّق التشغيل.
        Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$phoneHelper`" -Quiet" -WindowStyle Hidden
    } catch { }
}

$env:ASPNETCORE_ENVIRONMENT = 'Production'
if (-not $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR) {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $env:LOCALAPPDATA 'Wizz\runtime'
}

if (-not (Test-Path -LiteralPath $exe)) {
    exit 1
}

$useWindow = Test-WebView2Runtime
if ($useWindow) {
    Start-Process -FilePath $exe -WorkingDirectory $dir -ArgumentList '--window' -WindowStyle Hidden
} else {
    Start-Process -FilePath $exe -WorkingDirectory $dir -WindowStyle Hidden
}

for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Milliseconds 700
    if (Test-WizzReady) { break }
}

if (-not $useWindow) {
    Start-Process $url
}
exit 0
