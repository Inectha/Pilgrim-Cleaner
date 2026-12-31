<div align="center">

<img src="Assets/PilgrimIconP.png" alt="Pilgrim Cleaner Logo" width="96" />

# Pilgrim Cleaner

**Open-source, non-destructive Windows 10/11 & Windows Server maintenance utility and Sysadmin CLI.**

*Transparent disk cleanup, app uninstaller, WHQL driver auditor, and headless RMM automation — with zero telemetry, zero ads, and zero registry snake oil.*

<p>
  <a href="https://github.com/Inectha/Pilgrim-Cleaner/releases/latest">
    <img src="https://img.shields.io/github/v/release/Inectha/Pilgrim-Cleaner?style=for-the-badge&color=00E5FF&labelColor=0C1522" alt="Latest Release" />
  </a>
  <a href="https://github.com/Inectha/Pilgrim-Cleaner/actions/workflows/ci.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/Inectha/Pilgrim-Cleaner/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=0C1522" alt="CI Status" />
  </a>
  <img src="https://img.shields.io/badge/.NET-10.0%20WPF%20%2B%20CLI-512BD4?style=for-the-badge&labelColor=0C1522" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11%20%7C%20Server-0078D4?style=for-the-badge&labelColor=0C1522" alt="Windows 10/11 & Server" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-GPLv3-00FF9D?style=for-the-badge&labelColor=0C1522" alt="GPLv3 License" />
  </a>
  <a href="https://alternativeto.net/software/pilgrim-cleaner/about/">
    <img src="https://img.shields.io/badge/AlternativeTo-Pilgrim%20Cleaner-0078D4?style=for-the-badge&logo=alternativeto&logoColor=white&labelColor=0C1522" alt="AlternativeTo" />
  </a>
</p>

<p>
  <a href="#features">Features</a> •
  <a href="#screenshots">Screenshots</a> •
  <a href="#sysadmin-cli-pilgrimexe">Sysadmin CLI</a> •
  <a href="#installation">Install</a> •
  <a href="#safety-principles">Safety</a> •
  <a href="#building-from-source">Build</a>
</p>

<br />

<img src="docs/screenshots/dashboard.png" alt="Pilgrim Cleaner Dashboard — Storage Health Audit" width="900" />

</div>

---

## Why Pilgrim Cleaner?

Most commercial "PC cleaners" ship with ads, telemetry, persistent background services, fake RAM "boosters", and risky registry cleaners. **Pilgrim Cleaner** is built as an honest, open-source alternative for both everyday Windows users and enterprise sysadmins.

| Capability | Pilgrim Cleaner | Typical "PC Cleaners" |
| :--- | :---: | :---: |
| Open-source (GPLv3) & zero telemetry | ✅ | ❌ |
| Preview every file before deleting (`Audit → Review → Clean`) | ✅ | Rarely |
| 24-hour age buffer protecting active temp files | ✅ | Rarely |
| No registry "cleaners" | ✅ | ❌ |
| No fake RAM flushing (`EmptyWorkingSet`) | ✅ | ❌ |
| Official Microsoft Windows Update API only (`WUApiLib`) | ✅ | Often 3rd-party sites |
| Zero persistent background service or tray daemon | ✅ | ❌ |
| Native headless Sysadmin CLI (`pilgrim.exe`) with JSON output | ✅ | Paid / ❌ |
| Windows Server, RDS & multi-user profile support | ✅ | ❌ |

---

## Safety Principles

- **No Registry Cleaning:** The Windows Registry is a structured system database. "Cleaning" it offers zero measurable performance gain and risks breaking installed software.
- **No Artificial RAM Flushing:** Calling `EmptyWorkingSet` only makes Task Manager numbers look smaller while forcing Windows to dump active data to the page file. Pilgrim Cleaner reports real memory metrics without touching the working set.
- **Mandatory 24-Hour Age Buffer:** Temporary files created or modified within the last 24 hours are automatically protected so active installers, downloads, and running apps are never disrupted.
- **Junction & Symlink Protection:** File enumeration and deletion refuse reparse points and verify real target locations before removing anything — safe to run elevated or as `SYSTEM`.
- **Native OS APIs Only:** Uses `Shell32` for the Recycle Bin (refusing network/USB drives), `WUApiLib` for WHQL driver checks, and `schtasks.exe` for scheduled audits. Locked files are skipped gracefully.

---

## Screenshots

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/storage-modules.png" alt="Storage Target Audit" />
      <br /><sub><b>Storage Target Audit</b> — Granular cleaning modules with live 24h guardrail metrics</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/app-manager.png" alt="Applications & Software Manager" />
      <br /><sub><b>Applications Manager</b> — Win32 & Microsoft Store apps with quiet uninstall & residue hunter</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/driver-health.png" alt="Hardware Driver Health & WHQL Auditor" />
      <br /><sub><b>WHQL Driver Health</b> — Official Microsoft signature verification & Windows Update API</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/system-vitals.png" alt="System Vitals & Telemetry" />
      <br /><sub><b>System Vitals</b> — Real-time CPU, RAM, GPU, and disk telemetry without memory hacks</sub>
    </td>
  </tr>
</table>

<details>
<summary><b>📸 View More Screenshots (Privacy, Action Terminal, Automation, Built-in Manual & About)</b></summary>
<br />
<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/privacy-shield.png" alt="Privacy & Footprint Shield" />
      <br /><sub><b>Privacy & Footprint Shield</b> — Inspect Recent Docs, Jump Lists, Explorer MRU & Clipboard</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/action-terminal.png" alt="Operational Action Terminal" />
      <br /><sub><b>Action Terminal</b> — Live transparent log showing every guarded & skipped item</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/automation.png" alt="Automated Background Maintenance" />
      <br /><sub><b>Automation</b> — Native Windows Task Scheduler audits & toast notifications</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/user-manual.png" alt="Built-in User Manual" />
      <br /><sub><b>Built-In User Manual</b> — 13 searchable offline documentation chapters</sub>
    </td>
  </tr>
  <tr>
    <td colspan="2" align="center">
      <img src="docs/screenshots/about.png" alt="About Pilgrim Cleaner & Enterprise Safety Manifesto" width="60%" />
      <br /><sub><b>About Pilgrim</b> — Enterprise Safety Manifesto, version check & GPLv3 license</sub>
    </td>
  </tr>
</table>
</details>

---

## Features

| Module | What it does |
| :--- | :--- |
| **Dashboard & Storage Health Audit** | Real-time asynchronous scan with a custom vector donut gauge and protected-file guardrail counters. |
| **Storage Cleaning Modules** | System Temp (`%TEMP%`, `Windows\Temp`), Crash Dumps & WER, non-destructive Browser Caches (Chrome/Edge — excludes cookies, passwords & history), Recycle Bin, Delivery Optimization, Developer Caches (NPM, NuGet, Cargo, Pip, Gradle, Rust), Thumbnail Cache, and rotated **IIS / CBS Server Logs**. |
| **Space Lens** | Indexes user libraries (Downloads, Documents, Videos, Desktop) with category, size (`>50 MB`–`>500 MB`), and age filters. Deletes via Recycle Bin. |
| **Duplicate Finder** | Two-tier matching (exact size → 4 KB prefix hash → full SHA-256) with smart `[Original (Keep)]` protection and Recycle Bin removal. |
| **Application Manager & Residue Hunter** | Lists 64/32-bit Win32 and Appx/MSIX apps, protects system components, supports quiet uninstalls, and scans `%APPDATA%` / `%LOCALAPPDATA%` for leftovers. |
| **Hardware & WHQL Driver Health** | Verifies signatures via `Win32_PnPSignedDriver` and checks updates exclusively via the Microsoft Windows Update API (`WUApiLib`). |
| **Startup Manager** | Reversible enable/disable using Windows Task Manager's official `StartupApproved` bitmask (`0x02` / `0x03`). Zero deleted keys. |
| **System Telemetry & Vitals** | Accurate CPU (`GetSystemTimes`), RAM (`GlobalMemoryStatusEx`), GPU, and partition metrics. |
| **Privacy & Activity Footprint** | Audits Recent Items, Jump Lists, Explorer Run MRU, and Clipboard with an expandable inspection drawer. |
| **Scheduled Automation** | Registers a native Windows Task Scheduler job (`--silent-audit`) that finishes in <3 seconds, fires a toast if thresholds are exceeded, and exits. |
| **Built-In User Manual** | 13 searchable offline chapters covering safety rules, architecture, CLI usage, and FAQ. |

---

## Sysadmin CLI (`pilgrim.exe`)

Pilgrim Cleaner ships with a native headless console binary (`pilgrim.exe`) sharing the same safe module engine — built for PowerShell, SSH, WinRM, Microsoft Intune, SCCM, and RMM platforms (NinjaOne, Datto, Atera).

| Profile | Description |
| :--- | :--- |
| `server-safe` | Targets `system_temp`, `crash_dumps`, `delivery_optimization`, and `server_logs` (IIS & CBS logs older than 14 days). Skips browser and developer caches. |
| `rds` | Enables `--all-profiles` to audit and clean across all `C:\Users\*` profiles on RDS / Citrix / AVD hosts while enforcing the 24-hour guardrail. |
| `workstation` | Standard endpoint maintenance across user and system caches. |

```powershell
# Interactive audit using the Windows Server safe profile
pilgrim audit --profile server-safe

# RMM / PowerShell JSON pipeline with threshold check
$audit = pilgrim audit --profile server-safe --json | ConvertFrom-Json
if ($audit.totalRecoverableBytes -gt 5GB) {
    pilgrim clean --profile server-safe --force --event-log
}

# Multi-user RDS / Citrix / AVD cleanup across all C:\Users\* profiles
pilgrim clean --profile rds --force --event-log

# Built-in offline terminal manual (overview, profiles, security, automation, exitcodes)
pilgrim man
pilgrim man automation
```

- **Structured JSON (`--json`):** Pipe directly into PowerShell or monitoring scripts.
- **Windows Event Log (`--event-log`):** Logs event IDs `1000`–`1003` under source `PilgrimCleaner` in the Application log.
- **Safe unattended execution:** Destructive commands require `--force` when run unattended or with `--json`; `--dry-run` never modifies anything.

---

## Installation

Requires the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0).

### 1. Setup Wizard (Recommended)
Download **`PilgrimCleanerSetup.exe`** from [GitHub Releases](https://github.com/Inectha/Pilgrim-Cleaner/releases/latest).
- Installs machine-wide to `C:\Program Files\Pilgrim Cleaner` (AppLocker & WDAC compliant) and adds `pilgrim.exe` to the system `PATH`.
- Unattended deploy (RMM / Intune):
  ```powershell
  .\PilgrimCleanerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
  ```

### 2. Winget
```powershell
winget install PilgrimSoftware.PilgrimCleaner
```
*(Automatically installs the .NET 10 Desktop Runtime dependency. Initial submission PR: [microsoft/winget-pkgs#486301](https://github.com/microsoft/winget-pkgs/pull/486301).)*

### 3. Portable ZIP
Download **`PilgrimCleaner-v<version>-Windows-x64.zip`**, extract it, and run `PilgrimCleaner.exe` (GUI) or `pilgrim.exe` (CLI). Every release includes `SHA256SUMS.txt` for integrity verification.

See [**INSTALL.md**](INSTALL.md) for full workstation and Windows Server deployment details.

---

## Building from Source

**Prerequisites:** Windows 10 (1903+) or Windows 11 and the [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Inectha/Pilgrim-Cleaner.git
cd Pilgrim-Cleaner

dotnet build PilgrimCleaner.csproj
dotnet build cli/PilgrimCli.csproj
dotnet run --project Tests/PilgrimCleaner.Tests.csproj
```

---

## Tech Stack

- **Runtime:** .NET 10.0 (`net10.0-windows`)
- **GUI:** WPF with `WPF-UI 4.3.0` (Fluent Design 2, Mica / Acrylic frosted glass)
- **CLI:** Native console companion (`cli/PilgrimCli.csproj`)
- **Architecture:** MVVM with `CommunityToolkit.Mvvm 8.4.2`, service interfaces, nullable reference types
- **Interop:** Direct P/Invoke (`Shell32`, `Kernel32`, `Advapi32`) and COM (`WUApiLib`)

---

## Documentation

| Document | Description |
| :--- | :--- |
| [**INSTALL.md**](INSTALL.md) | Workstation, Windows Server, and unattended deployment guide |
| [**CHANGELOG.md**](CHANGELOG.md) | Version history and release notes |
| [**CONTRIBUTING.md**](CONTRIBUTING.md) | Developer setup, safety rules, and PR guidelines |
| [**SECURITY.md**](SECURITY.md) | Supported versions and private vulnerability disclosure |
| [**AGENTS.md**](AGENTS.md) | Single-source engineering & security rules for humans and AI agents |

---

## License

Licensed under the **GNU General Public License v3.0 (GPLv3)** — see [LICENSE](LICENSE).

<div align="center">
  <sub>Built with care by <b>Pilgrim Software</b> — honest, fast, and non-destructive Windows maintenance.</sub>
</div>
