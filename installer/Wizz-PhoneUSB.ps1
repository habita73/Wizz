[CmdletBinding()]
param(
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Write-Info([string]$Message) {
    if (-not $Quiet) { Write-Host $Message }
}

function Wait-Close {
    if (-not $Quiet) {
        try { [void](Read-Host "`nاضغط Enter للإغلاق") } catch { }
    }
}

function Find-Adb {
    $cmd = Get-Command adb.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @()
    if ($env:ANDROID_HOME) { $candidates += (Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe') }
    if ($env:ANDROID_SDK_ROOT) { $candidates += (Join-Path $env:ANDROID_SDK_ROOT 'platform-tools\adb.exe') }
    $candidates += @(
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'),
        'C:\Android\Sdk\platform-tools\adb.exe',
        (Join-Path $env:ProgramFiles 'Android\platform-tools\adb.exe')
    )
    if (${env:ProgramFiles(x86)}) {
        $candidates += (Join-Path ${env:ProgramFiles(x86)} 'Android\platform-tools\adb.exe')
    }

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { return $candidate }
    }
    return $null
}

try {
    $adb = Find-Adb
    if (-not $adb) {
        Write-Info 'لم يتم العثور على أداة adb (Android Platform-Tools).'
        Write-Info ''
        Write-Info 'لربط ماسح الهاتف عبر USB: ثبّت Android Platform-Tools أو أضف adb إلى PATH ثم أعد المحاولة.'
        Write-Info 'ويوجد بديل عبر الواي فاي (بدون USB) موضّح في ملف README-AR.txt.'
        Wait-Close
        exit 1
    }

    # رسائل adb على stderr (مثل بدء الخدمة) ليست أخطاءً قاتلة؛ نتحقق من رمز الخروج والنتائج بأنفسنا.
    $ErrorActionPreference = 'Continue'
    & $adb start-server *> $null
    $lines = @()
    $devices = @()
    $unauthorized = $false
    $offline = $false
    # خدمة adb قد تحتاج لحظة بعد الإقلاع للتعرف على الهاتف؛ نعيد القراءة بضع مرات قصيرة قبل إعلان عدم وجود جهاز.
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        $lines = @(& $adb devices 2>$null)
        $devices = @()
        $unauthorized = $false
        $offline = $false
        foreach ($line in $lines) {
            if ($line -match '^\s*(\S+)\s+device\s*$') {
                $devices += $Matches[1]
            } elseif ($line -match '\sunauthorized\s*$') {
                $unauthorized = $true
            } elseif ($line -match '\soffline\s*$') {
                $offline = $true
            }
        }
        if ($devices.Count -gt 0) { break }
        Start-Sleep -Milliseconds 600
    }

    if ($devices.Count -eq 0) {
        if ($unauthorized) {
            Write-Info 'الهاتف موصول لكنه لم يسمح للحاسوب بعد.'
            Write-Info 'افتح شاشة الهاتف واقبل رسالة السماح بتصحيح USB ثم أعد المحاولة.'
        } elseif ($offline) {
            Write-Info 'الهاتف موصول لكنه غير متصل (offline).'
            Write-Info 'افصل الكابل وأعد توصيله ثم أعد المحاولة.'
        } else {
            Write-Info 'لم يتم العثور على هاتف موصول عبر USB.'
            Write-Info 'وصّل الهاتف بكابل USB وفعّل خيارات المطور ثم تصحيح USB (USB debugging)، واقبل رسالة السماح على الهاتف.'
        }
        Wait-Close
        exit 2
    }

    $ok = 0
    foreach ($serial in $devices) {
        & $adb -s $serial reverse tcp:52000 tcp:52000 *> $null
        if ($LASTEXITCODE -eq 0) { $ok++ }
    }

    if ($ok -gt 0) {
        Write-Info 'تم ربط ماسح الهاتف عبر USB بنجاح.'
        Write-Info 'أي رمز يرسله تطبيق الهاتف إلى 127.0.0.1:52000 سيصل الآن إلى Wizz.'
        Write-Info 'ملاحظة: يُعاد الربط تلقائيًا عند تشغيل Wizz والهاتف موصول؛ إن فصلت الكابل فأعد المحاولة.'
        Wait-Close
        exit 0
    }

    Write-Info 'فشل إنشاء نفق USB. تأكد من قبول تصحيح USB على الهاتف ثم أعد المحاولة.'
    Wait-Close
    exit 3
}
catch {
    Write-Info ('حدث خطأ أثناء ربط الهاتف: ' + $_.Exception.Message)
    Wait-Close
    exit 4
}
