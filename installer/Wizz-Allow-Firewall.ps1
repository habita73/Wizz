[CmdletBinding()]
param(
    [switch]$Quiet,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$ruleName = 'Wizz Barcode Reader TCP 52000'

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

$existing = Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue
if ($CheckOnly) {
    if ($existing) {
        if (-not $Quiet) { Write-Host 'قاعدة جدار الحماية موجودة.' }
        exit 0
    }
    if (-not $Quiet) { Write-Host 'قاعدة جدار الحماية غير موجودة.' }
    exit 1
}

if (-not (Test-IsAdmin)) {
    if ($Quiet) { exit 5 }
    Write-Host 'ستظهر نافذة إذن المسؤول (UAC) لإضافة استثناء جدار الحماية للمنفذ 52000.'
    try {
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath)
        Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $arguments | Out-Null
        exit 0
    } catch {
        Write-Host 'لم يتم منح صلاحية المسؤول؛ لم يتغير جدار الحماية.'
        try { [void](Read-Host "`nاضغط Enter للإغلاق") } catch { }
        exit 5
    }
}

if (-not $existing) {
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort 52000 -Action Allow -Profile Private | Out-Null
    Write-Host 'تمت إضافة استثناء جدار الحماية للمنفذ 52000 على الشبكات الخاصة.'
} else {
    Write-Host 'استثناء جدار الحماية للمنفذ 52000 موجود مسبقًا.'
}

if (-not $Quiet) {
    try { [void](Read-Host "`nاضغط Enter للإغلاق") } catch { }
}
exit 0
