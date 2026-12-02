<#
.SYNOPSIS
    Creates (or removes) a RAW TCP printer queue that points to the virtual
    thermal printer listener built into Wizz at 127.0.0.1:9100.

.DESCRIPTION
    Uses only built-in Windows components:
      * a Standard TCP/IP port (protocol RAW, SNMP disabled) via WMI,
      * the inbox "Generic / Text Only" driver.

    It does NOT download or install any vendor driver, does NOT change the
    default printer, and does NOT touch the existing "XP-480B (Virtual)" queue.

    Wizz must be running for its listener to accept jobs. Without it, Windows
    shows the queue as offline and jobs stay in the spooler: this is expected.

    Run from an ELEVATED PowerShell ("Run as administrator").

.PARAMETER PrinterName
    Queue name. Default: "XP-480B (Network Virtual)".

.PARAMETER PortName
    Standard TCP/IP port name. Default: "IP_127.0.0.1_9100".

.PARAMETER HostAddress
    Listener address. Default: "127.0.0.1".

.PARAMETER PortNumber
    Listener port. Default: 9100.

.PARAMETER DriverName
    Inbox driver. Default: "Generic / Text Only".

.PARAMETER Remove
    Removes the queue and its port instead of creating them.

.PARAMETER WhatIfOnly
    Prints the planned actions without changing the system. No admin needed.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\add-network-virtual-printer.ps1 -WhatIfOnly

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\add-network-virtual-printer.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\add-network-virtual-printer.ps1 -Remove
#>
[CmdletBinding()]
param(
    [string]$PrinterName = 'XP-480B (Network Virtual)',
    [string]$PortName = 'IP_127.0.0.1_9100',
    [string]$HostAddress = '127.0.0.1',
    [int]$PortNumber = 9100,
    [string]$DriverName = 'Generic / Text Only',
    [switch]$Remove,
    [switch]$WhatIfOnly
)

$ErrorActionPreference = 'Stop'

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

Write-Host 'Wizz - virtual network thermal printer helper'
Write-Host "  Queue   : $PrinterName"
Write-Host "  Port    : $PortName -> ${HostAddress}:$PortNumber (RAW)"
Write-Host "  Driver  : $DriverName"
Write-Host ''

if ($Remove) {
    if ($WhatIfOnly) {
        Write-Host "[what-if] Remove-Printer -Name '$PrinterName'"
        Write-Host "[what-if] Remove-PrinterPort -Name '$PortName'"
        exit 0
    }
    if (-not (Test-Administrator)) {
        Write-Host 'Administrator rights are required to remove a printer queue.' -ForegroundColor Yellow
        Write-Host 'Open PowerShell with "Run as administrator" and run the same command again.'
        exit 1
    }
    if (Get-Printer -Name $PrinterName -ErrorAction SilentlyContinue) {
        Remove-Printer -Name $PrinterName
        Write-Host "Removed queue: $PrinterName"
    }
    else {
        Write-Host "Queue not found: $PrinterName"
    }
    if (Get-PrinterPort -Name $PortName -ErrorAction SilentlyContinue) {
        Remove-PrinterPort -Name $PortName
        Write-Host "Removed port: $PortName"
    }
    else {
        Write-Host "Port not found: $PortName"
    }
    exit 0
}

if ($WhatIfOnly) {
    Write-Host "[what-if] create RAW TCP port '$PortName' -> ${HostAddress}:$PortNumber"
    Write-Host "[what-if] Add-Printer -Name '$PrinterName' -DriverName '$DriverName' -PortName '$PortName'"
    Write-Host '[what-if] no change was made.'
    exit 0
}

if (-not (Test-Administrator)) {
    Write-Host 'Administrator rights are required to create a printer queue.' -ForegroundColor Yellow
    Write-Host 'Open PowerShell with "Run as administrator" and run the same command again.'
    Write-Host 'To preview only, add -WhatIfOnly (no admin needed).'
    exit 1
}

$driver = Get-PrinterDriver -Name $DriverName -ErrorAction SilentlyContinue
if (-not $driver) {
    Write-Host "Driver not found: $DriverName" -ForegroundColor Red
    exit 2
}

if (-not (Get-PrinterPort -Name $PortName -ErrorAction SilentlyContinue)) {
    $portClass = [wmiclass]"\\localhost\root\cimv2:Win32_TCPIPPrinterPort"
    $newPort = $portClass.CreateInstance()
    $newPort.Name = $PortName
    $newPort.HostAddress = $HostAddress
    $newPort.PortNumber = $PortNumber
    $newPort.Protocol = 1          # 1 = RAW (port 9100 printing)
    $newPort.SnmpEnabled = $false
    $newPort.Description = 'Wizz virtual thermal printer (RAW TCP, local only)'
    # Put() لا يُعيد دائمًا خاصية ReturnValue؛ التحقق الفعلي هو وجود المنفذ بعد الإنشاء.
    $null = $newPort.Put()
    if (-not (Get-PrinterPort -Name $PortName -ErrorAction SilentlyContinue)) {
        throw "TCP port '$PortName' was not created. Check Print Spooler permissions."
    }
    Write-Host "Created RAW TCP port: $PortName -> ${HostAddress}:$PortNumber"
}
else {
    Write-Host "Port already exists: $PortName"
}

if (Get-Printer -Name $PrinterName -ErrorAction SilentlyContinue) {
    Write-Host "Queue already exists: $PrinterName (nothing to do)"
}
else {
    Add-Printer -Name $PrinterName -DriverName $DriverName -PortName $PortName
    Write-Host "Created queue: $PrinterName"
}

Write-Host ''
Write-Host 'Next steps:'
Write-Host '  1. Run Wizz so its listener on 127.0.0.1:9100 is active.'
Write-Host '  2. Open /virtual-printer in Wizz and send the test receipt.'
Write-Host '  3. Or print a Windows test page to the new queue; it appears on that page.'
Write-Host '  4. Remove with: .\add-network-virtual-printer.ps1 -Remove'
