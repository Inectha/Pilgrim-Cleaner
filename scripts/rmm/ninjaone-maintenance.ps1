# Pilgrim Cleaner - NinjaOne Scheduled Maintenance Script
# Copyright (C) 2026-2027 Pilgrim Software (GPL-3.0-or-later)

param(
    [ValidateSet('workstation', 'server-safe', 'rds')]
    [string]$ProfileName = 'server-safe',
    [double]$MinFreeGb = 0.0,
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$pilgrim = Join-Path $env:ProgramFiles 'Pilgrim Cleaner\pilgrim.exe'
if (-not (Test-Path -LiteralPath $pilgrim)) {
    Write-Error "Pilgrim Cleaner CLI not found at $pilgrim."
    exit 3
}

$cliArgs = @(
    'clean',
    '--profile', $ProfileName,
    '--force',
    '--timeout', $TimeoutSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--event-log',
    '--json'
)

if (-not [double]::IsNaN($MinFreeGb) -and -not [double]::IsInfinity($MinFreeGb) -and $MinFreeGb -gt 0) {
    $cliArgs += '--min-free-gb'
    $cliArgs += $MinFreeGb.ToString([System.Globalization.CultureInfo]::InvariantCulture)
}

$raw = & $pilgrim @cliArgs
$code = $LASTEXITCODE

if ($raw) {
    Write-Output $raw
}

if ($code -eq 5) {
    Write-Error "Pilgrim Cleaner maintenance timed out after ${TimeoutSeconds}s."
}

exit $code
