# Pilgrim Cleaner - Datto RMM Component Script
# Copyright (C) 2026-2027 Pilgrim Software (GPL-3.0-or-later)
# Reads optional environment variables: PilgrimProfile, PilgrimMinFreeGb, PilgrimTimeoutSec

$ErrorActionPreference = 'Stop'
$pilgrim = Join-Path $env:ProgramFiles 'Pilgrim Cleaner\pilgrim.exe'
if (-not (Test-Path -LiteralPath $pilgrim)) {
    Write-Error "Pilgrim Cleaner CLI not found at $pilgrim."
    exit 3
}

$profileName = if ($env:PilgrimProfile -in @('workstation', 'server-safe', 'rds')) { $env:PilgrimProfile } else { 'server-safe' }
$timeoutSec = 600
if ($env:PilgrimTimeoutSec) {
    $parsedTimeout = 0
    if ([int]::TryParse($env:PilgrimTimeoutSec, [ref]$parsedTimeout) -and $parsedTimeout -gt 0) {
        $timeoutSec = $parsedTimeout
    }
}

$cliArgs = @(
    'clean',
    '--profile', $profileName,
    '--force',
    '--timeout', $timeoutSec.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--event-log',
    '--json'
)

if ($env:PilgrimMinFreeGb) {
    $parsedMinFree = 0.0
    if ([double]::TryParse($env:PilgrimMinFreeGb, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsedMinFree) -and
        -not [double]::IsNaN($parsedMinFree) -and -not [double]::IsInfinity($parsedMinFree) -and $parsedMinFree -gt 0) {
        $cliArgs += '--min-free-gb'
        $cliArgs += $parsedMinFree.ToString([System.Globalization.CultureInfo]::InvariantCulture)
    }
}

$raw = & $pilgrim @cliArgs
$code = $LASTEXITCODE
Write-Output $raw
exit $code
