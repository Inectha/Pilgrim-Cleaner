# Pilgrim Cleaner - Intune Proactive Remediation Detection Script
# Copyright (C) 2026-2027 Pilgrim Software (GPL-3.0-or-later)
# Exit 0 = Compliant (below threshold), Exit 1 = Remediation required

param(
    [double]$ThresholdGb = 5.0,
    [int]$TimeoutSeconds = 300,
    [ValidateSet('workstation', 'server-safe', 'rds')]
    [string]$ProfileName = 'workstation'
)

$ErrorActionPreference = 'Stop'
$pilgrim = Join-Path $env:ProgramFiles 'Pilgrim Cleaner\pilgrim.exe'
if (-not (Test-Path -LiteralPath $pilgrim)) {
    Write-Output "Pilgrim Cleaner CLI not installed at $pilgrim."
    exit 0
}

$cliArgs = @(
    'audit',
    '--profile', $ProfileName,
    '--fail-threshold-gb', $ThresholdGb.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--timeout', $TimeoutSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    '--json'
)

$raw = & $pilgrim @cliArgs
$code = $LASTEXITCODE

if ($code -eq 2) {
    $data = $raw | ConvertFrom-Json
    Write-Output "Recoverable storage ($($data.formattedRecoverableBytes)) exceeds threshold ($ThresholdGb GB). Remediation required."
    exit 1
}

if ($code -ne 0) {
    Write-Output "Pilgrim Cleaner audit returned unexpected exit code $code."
    exit 1
}

Write-Output "Compliant: recoverable storage is below $ThresholdGb GB."
exit 0
