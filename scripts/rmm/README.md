# Pilgrim Cleaner — Enterprise RMM & Intune Script Pack

These reference PowerShell scripts automate **Pilgrim Cleaner CLI (`pilgrim.exe`)** across Microsoft Intune, NinjaOne, and Datto RMM using `schemaVersion: 1` JSON telemetry, Windows Application Event Log reporting, timeouts, and `--min-free-gb` thresholds.

## Prerequisites

- Install Pilgrim Cleaner machine-wide (via Winget `winget install PilgrimSoftware.PilgrimCleaner` or `PilgrimCleanerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`).
- Default binary path: `%ProgramFiles%\Pilgrim Cleaner\pilgrim.exe`

## Intune Win32 Packaging (`.intunewin`)

Package the official Inno Setup installer directly (no separate MSI required):

```powershell
IntuneWinAppUtil.exe -c .\installer-source -s PilgrimCleanerSetup.exe -o .\intune-out -q
```

- **Install command:** `PilgrimCleanerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`
- **Uninstall command:** `"%ProgramFiles%\Pilgrim Cleaner\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`
- **Detection / Remediation (Proactive Remediations):**
  - `intune-detect.ps1` — runs `pilgrim audit --fail-threshold-gb 5 --timeout 300 --json` (exits `1` when cleanup is warranted).
  - `intune-remediate.ps1` — runs `pilgrim clean --profile workstation --force --min-free-gb 20 --timeout 600 --event-log --json`.

## Included Scripts

| Script | Platform | Purpose |
|---|---|---|
| `intune-detect.ps1` | Microsoft Intune | Proactive Remediation detection script (`exit 1` if recoverable > threshold) |
| `intune-remediate.ps1` | Microsoft Intune | Proactive Remediation cleanup script |
| `ninjaone-maintenance.ps1` | NinjaOne | Scheduled Windows Server / Workstation cleanup with Event Log & JSON summary |
| `datto-rmm-maintenance.ps1` | Datto RMM | Component script reading `$env:PilgrimProfile`, `$env:PilgrimMinFreeGb`, `$env:PilgrimTimeoutSec` safely |

## Enterprise Group Policy / MDM (`HKLM` Only)

Pilgrim Cleaner reads administrator-enforced policies exclusively from:

```text
HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner
```

| Value Name | Type | Description |
|---|---|---|
| `DisableUpdateCheck` | `REG_DWORD` | Set to `1` to disable GitHub Releases update checks in the GUI. |
| `EnforcedProfile` | `REG_SZ` | `workstation`, `server-safe`, or `rds` (overrides CLI `--profile`). |
| `DisabledModules` | `REG_SZ` or `REG_MULTI_SZ` | Comma/semicolon-separated module IDs locked off (e.g., `recycle_bin,browser_cache`). |
| `MinAgeHours` | `REG_DWORD` | Minimum age safety buffer floor in hours (CLI cannot lower below this). |
| `ExcludedPaths` | `REG_MULTI_SZ` or `REG_SZ` | Rooted paths or path segments merged with `%ProgramData%\PilgrimCleaner\exclusions.txt`. |
