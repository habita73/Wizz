param(
    [string]$Configuration = "Release",
    [string]$Version = "0.6.51",
    [string]$IsccPath = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\Wizz.Presentation\Wizz.Presentation\Wizz.Presentation.csproj"
$publishDir = Join-Path $root "publish\win-x64-full"
$installerOut = Join-Path $root "publish\installer"
$script = Join-Path $PSScriptRoot "WizzSetup.iss"

# 1) Publish a self-contained single-file win-x64 build (includes .NET/ASP.NET runtime and Blazor assets).
if (-not $SkipPublish) {
    if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
    & dotnet publish $project -c $Configuration -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $publishDir --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}

if (-not (Test-Path (Join-Path $publishDir "Wizz.Presentation.exe"))) {
    throw "Published executable not found in $publishDir"
}

# 2) Bundle the Visual C++ runtime DLLs needed by ONNX Runtime (OCR) app-locally.
#    They are loaded from the application directory before System32, so a clean Windows install works
#    without installing the VC++ Redistributable separately.
$vcDlls = @("vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll")
$vcSearchDirs = New-Object System.Collections.Generic.List[string]
if ($env:VCToolsRedistDir) {
    $crtDir = Join-Path $env:VCToolsRedistDir "x64\Microsoft.VC143.CRT"
    if (Test-Path $crtDir) { $vcSearchDirs.Add($crtDir) }
}
$vcSearchDirs.Add((Join-Path $env:WINDIR "System32"))
foreach ($dll in $vcDlls) {
    $src = $null
    foreach ($dir in $vcSearchDirs) {
        $candidate = Join-Path $dir $dll
        if (Test-Path $candidate) { $src = $candidate; break }
    }
    if (-not $src) {
        throw "Missing $dll. Install the Visual C++ 2015-2022 Redistributable (x64) or Visual Studio Build Tools, then rebuild."
    }
    Copy-Item -LiteralPath $src -Destination (Join-Path $publishDir $dll) -Force
}

# 3) Locate Inno Setup 6 compiler.
if (-not $IsccPath) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    )
    $isccCmd = Get-Command iscc.exe -ErrorAction SilentlyContinue
    if ($isccCmd) { $candidates += $isccCmd.Source }
    $IsccPath = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $IsccPath -or -not (Test-Path $IsccPath)) {
    throw "Inno Setup 6 not found. Install it first (for example: winget install --id JRSoftware.InnoSetup --scope user)."
}

# 4) Compile the installer.
New-Item -ItemType Directory -Path $installerOut -Force | Out-Null
& $IsccPath "/DMyAppVersion=$Version" "/O$installerOut" $script
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compile failed with exit code $LASTEXITCODE" }

$installer = Join-Path $installerOut "Wizz-Setup-$Version-win-x64.exe"
if (-not (Test-Path $installer)) { throw "Installer not produced: $installer" }
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $installer).Hash
$sizeMb = [math]::Round((Get-Item -LiteralPath $installer).Length / 1MB, 1)
Write-Host ""
Write-Host "Installer: $installer"
Write-Host "Size:      $sizeMb MB"
Write-Host "SHA256:    $hash"
