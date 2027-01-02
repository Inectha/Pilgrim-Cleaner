# Installation & Enterprise Deployment Guide — Pilgrim Cleaner

Pilgrim Cleaner supports Winget, interactive installation, portable execution, and unattended enterprise / Windows Server deployment.

**Requirement:** the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). Windows Update / Microsoft Update keeps it patched. Winget installs it automatically; the setup wizard checks for it and links to the download if it is missing.

---

## Option 1: Winget (Recommended)

`PilgrimSoftware.PilgrimCleaner` is live in the official Microsoft community repository ([`microsoft/winget-pkgs#486301`](https://github.com/microsoft/winget-pkgs/pull/486301)):

```powershell
winget install PilgrimSoftware.PilgrimCleaner
```

To upgrade an existing installation:
```powershell
winget upgrade PilgrimSoftware.PilgrimCleaner
```

Winget installs the .NET 10 Desktop Runtime dependency automatically. Each release workflow run also attaches the generated manifests as a **GitHub Actions workflow artifact** (`winget-manifests-<version>`) so you can validate or install locally:
```powershell
winget install --manifest .\winget-manifests-<version>\
```

---

## Option 2: Setup Wizard (`PilgrimCleanerSetup.exe`)

1. Download **`PilgrimCleanerSetup.exe`** from [GitHub Releases](https://github.com/Inectha/Pilgrim-Cleaner/releases/latest).
2. Run it. The installer asks for administrator rights and installs machine-wide to `C:\Program Files\Pilgrim Cleaner`. That location satisfies default AppLocker and WDAC path rules, and a standard user cannot change files there that later run as administrator or `SYSTEM`.
3. Optionally, it adds the `pilgrim` CLI to the system `PATH` (on by default).

**Unattended / RMM / Intune (`.intunewin`):**
```powershell
.\PilgrimCleanerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```
Add `/TASKS="desktopicon,addtopath"` to choose the optional tasks explicitly, and `/LOG="C:\Temp\pilgrim-setup.log"` for a log file.

---

## Option 3: Portable ZIP (no installation)

1. Download **`PilgrimCleaner-v<version>-Windows-x64.zip`** (GUI + CLI) from [GitHub Releases](https://github.com/Inectha/Pilgrim-Cleaner/releases/latest).
2. Extract it to a folder that standard users cannot write to if you will run it elevated (e.g. `C:\Tools\PilgrimCleaner` with default ACLs is **not** suitable; `C:\Program Files\...` is).
3. Run `PilgrimCleaner.exe` for the desktop UI, or `.\pilgrim.exe man` for the CLI manual.

Every release includes `SHA256SUMS.txt`, a **CycloneDX 1.7 JSON SBOM** (`PilgrimCleaner-v<version>-sbom.cdx.json`), and GitHub **SLSA Build Provenance** attestations for integrity verification:
```powershell
Get-FileHash .\PilgrimCleanerSetup.exe -Algorithm SHA256
```

---

## Enterprise Policy (`HKLM`) & RMM Automation

Pilgrim Cleaner reads optional machine-wide policy settings exclusively from **`HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner`** (never `HKCU`):

- `DisableUpdateCheck` (`REG_DWORD`: `1` disables startup GitHub Releases checks)
- `EnforcedProfile` (`REG_SZ`: `workstation`, `server-safe`, or `rds` — overrides CLI `--profile`)
- `DisabledModules` (`REG_SZ` / `REG_MULTI_SZ`: module IDs locked off)
- `MinAgeHours` (`REG_DWORD`: minimum age safety buffer floor in hours)
- `ExcludedPaths` (`REG_MULTI_SZ` / `REG_SZ`: rooted paths or segment names merged with `%ProgramData%\PilgrimCleaner\exclusions.txt`)

Reference automation scripts for **Microsoft Intune** (Proactive Remediations), **NinjaOne**, and **Datto RMM** are included under [`scripts/rmm/`](scripts/rmm/README.md). All JSON object outputs carry `"schemaVersion": 1`.

---

## How to Uninstall

- **Winget:**
  ```powershell
  winget uninstall PilgrimSoftware.PilgrimCleaner
  ```
- **Windows Settings:** go to **Settings → Apps → Installed apps**, find **Pilgrim Cleaner**, and click **Uninstall**. This also removes the `PATH` entry and the background maintenance task.
- **Unattended:**
  ```powershell
  & "C:\Program Files\Pilgrim Cleaner\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
  ```

### Upgrading from v1.0 / v1.1
Installing over a machine-wide v1.0/v1.1 install replaces it and removes its old uninstall entry. A **per-user** v1.0/v1.1 install (in `%LOCALAPPDATA%\Programs\Pilgrim Cleaner`) is not touched: uninstall it first from **Installed apps**.
