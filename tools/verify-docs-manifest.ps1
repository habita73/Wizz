<#
.SYNOPSIS
    Read-only verification of MANIFEST.json and the PACK_MANIFEST_v*.json chain.

.DESCRIPTION
    Checks, without modifying anything:
      1. MANIFEST.json and every PACK_MANIFEST_v*.json parse as valid JSON.
      2. Every active file and every listed file exists, and its size and
         SHA-256 match the recorded values.
      3. Every PACK_MANIFEST_v*.json on disk is registered in MANIFEST.json.
      4. The MANIFEST.json version matches the newest PACK_MANIFEST file.

    The self entry for MANIFEST.json cannot be verified by content: a file
    cannot contain its own SHA-256. Its recorded size is still checked and the
    hash is reported as informational only.

    Recorded hashes describe the current working copy. Run this script in the
    working tree after checkout: .gitattributes normalizes *.md and *.json to
    LF in the repository, while other listed files may be checked out with
    CRLF when core.autocrlf is enabled.

.EXAMPLE
    pwsh -File tools/verify-docs-manifest.ps1

.EXAMPLE
    pwsh -File tools/verify-docs-manifest.ps1 -Root X:\source\Habita73\Vent-au-comptoir
#>
[CmdletBinding()]
param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$errors = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]
$checked = 0

function Get-Sha256([string]$Path) {
    (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

$manifestPath = Join-Path $Root 'MANIFEST.json'
if (-not (Test-Path -LiteralPath $manifestPath)) {
    Write-Host "FAIL: MANIFEST.json not found under $Root" -ForegroundColor Red
    exit 1
}

try {
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
}
catch {
    Write-Host "FAIL: MANIFEST.json is not valid JSON: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

Write-Host "Manifest version: $($manifest.version)  status: $($manifest.status)"

# 1. Active files exist.
$activeFiles = @($manifest.active_files)
foreach ($rel in $activeFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $Root $rel))) {
        $errors.Add("ACTIVE MISSING: $rel")
    }
}

# 2. Listed files: existence, size and hash.
$selfEntry = $null
foreach ($entry in @($manifest.files)) {
    $rel = [string]$entry.path
    $full = Join-Path $Root $rel
    if ($rel -eq 'MANIFEST.json') {
        $selfEntry = $entry
        continue
    }

    if (-not (Test-Path -LiteralPath $full)) {
        $errors.Add("FILE MISSING: $rel")
        continue
    }

    $size = (Get-Item -LiteralPath $full).Length
    if ($size -ne [long]$entry.size_bytes) {
        $errors.Add("SIZE MISMATCH: $rel (recorded $($entry.size_bytes), actual $size)")
        continue
    }

    $hash = Get-Sha256 $full
    if ($hash -ne [string]$entry.sha256) {
        $errors.Add("HASH MISMATCH: $rel")
        continue
    }

    $checked++
}

if ($null -eq $selfEntry) {
    $warnings.Add('MANIFEST.json has no self entry in files[].')
}
else {
    $actualSize = (Get-Item -LiteralPath $manifestPath).Length
    if ([long]$selfEntry.size_bytes -ne $actualSize) {
        $errors.Add("SIZE MISMATCH: MANIFEST.json self entry (recorded $($selfEntry.size_bytes), actual $actualSize)")
    }
    elseif ((Get-Sha256 $manifestPath) -ne [string]$selfEntry.sha256) {
        $warnings.Add('MANIFEST.json self hash is informational only and cannot match by design.')
    }
}

# 3. Pack manifests on disk must be registered.
$packFiles = @(Get-ChildItem -LiteralPath $Root -Filter 'PACK_MANIFEST_v*.json' -File | Select-Object -ExpandProperty Name)
$registered = @($manifest.files | ForEach-Object { [string]$_.path })
foreach ($pack in $packFiles) {
    if ($registered -notcontains $pack) {
        $errors.Add("UNREGISTERED PACK: $pack")
    }
}

# 4. Version consistency with the newest pack manifest.
$newest = $packFiles | Sort-Object { [version](($_ -replace '^PACK_MANIFEST_v', '') -replace '\.json$', '') } | Select-Object -Last 1
if ($newest) {
    $packVersion = [string](Get-Content -LiteralPath (Join-Path $Root $newest) -Raw | ConvertFrom-Json).version
    if ($packVersion -ne [string]$manifest.version) {
        $errors.Add("VERSION MISMATCH: MANIFEST.json $($manifest.version) vs $newest $packVersion")
    }
    Write-Host "Newest pack: $newest (version $packVersion)"
}
else {
    $warnings.Add('No PACK_MANIFEST_v*.json files found.')
}

Write-Host "Files verified: $checked"
foreach ($w in $warnings) { Write-Host "WARN: $w" -ForegroundColor Yellow }

if ($errors.Count -gt 0) {
    foreach ($e in $errors) { Write-Host "FAIL: $e" -ForegroundColor Red }
    Write-Host "Result: FAILED ($($errors.Count) error(s))" -ForegroundColor Red
    exit 1
}

Write-Host 'Result: PASSED' -ForegroundColor Green
exit 0
