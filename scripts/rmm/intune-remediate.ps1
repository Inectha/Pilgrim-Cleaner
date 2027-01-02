# Pilgrim Cleaner - Intune Proactive Remediation Execution Script
# Copyright (C) 2026-2027 Pilgrim Software (GPL-3.0-or-later)

param(
    [ValidateSet('workstation', 'server-safe', 'rds')]
    [string]$ProfileName = 'workstation',
    [double]$MinFreeGb = 20.0,
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$pilgrim = Join-Path $env:ProgramFiles 'Pilgrim Cleaner\pilgrim.exe'
if (-not (Test-Path -LiteralPath $pilgrim)) {
    Write-Error "Pilgrim Cleaner CLI not found at $pilgrim."
    exit 1
}

$cliArgs = @(
    'clean',
    '--profile', $ProfileName,
    '--force',
    '--min-free-gb', $MinFreeGb.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--timeout', $TimeoutSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--event-log',
    '--json'
)

$raw = & $pilgrim @cliArgs
$code = $LASTEXITCODE
Write-Output $raw
exit $code
