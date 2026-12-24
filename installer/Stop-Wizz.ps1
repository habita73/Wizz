$ErrorActionPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $dir) { $dir = (Get-Location).Path }
$target = [System.IO.Path]::GetFullPath($dir).TrimEnd('\')

Get-Process -Name 'Wizz.Presentation' -ErrorAction SilentlyContinue | Where-Object {
    $_.Path -and ([System.IO.Path]::GetDirectoryName($_.Path).TrimEnd('\')).Equals($target, [System.StringComparison]::OrdinalIgnoreCase)
} | Stop-Process -Force -ErrorAction SilentlyContinue

exit 0
