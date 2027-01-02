<div align="center">

<img src="Assets/PilgrimIconP.png" alt="Pilgrim Cleaner Logo" width="96" />

# Pilgrim Cleaner

**Open-source, non-destructive Windows 10/11 & Windows Server maintenance utility and Sysadmin CLI.**

*Built to be a trusted standard for everyday Windows users, open-source enthusiasts, and Windows Server / IT administrators — with zero telemetry, zero ads, and zero registry snake oil.*

<p>
  <a href="https://inectha.github.io/Pilgrim-Cleaner/">
    <img src="https://img.shields.io/badge/Product%20Page-Live-4C8DF6?style=for-the-badge&labelColor=0B0F17" alt="Product Page" />
  </a>
  <a href="https://github.com/microsoft/winget-pkgs/pull/486301">
    <img src="https://img.shields.io/badge/Winget-PilgrimSoftware.PilgrimCleaner-2575FC?style=for-the-badge&logo=windows&logoColor=white&labelColor=0B0F17" alt="Winget Package" />
  </a>
  <a href="https://github.com/Inectha/Pilgrim-Cleaner/releases/latest">
    <img src="https://img.shields.io/github/v/release/Inectha/Pilgrim-Cleaner?style=for-the-badge&color=0B57D0&labelColor=0B0F17" alt="Latest Release" />
  </a>
  <a href="https://github.com/Inectha/Pilgrim-Cleaner/releases">
    <img src="https://img.shields.io/github/downloads/Inectha/Pilgrim-Cleaner/total?style=for-the-badge&color=81C995&label=Downloads&labelColor=0B0F17" alt="GitHub Downloads" />
  </a>
  <a href="https://github.com/Inectha/Pilgrim-Cleaner/actions/workflows/ci.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/Inectha/Pilgrim-Cleaner/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=0B0F17" alt="CI Status" />
  </a>
  <img src="https://img.shields.io/badge/.NET-10.0%20WPF%20%2B%20CLI-2575FC?style=for-the-badge&labelColor=0B0F17" alt=".NET 10" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-GPLv3-81C995?style=for-the-badge&labelColor=0B0F17" alt="GPLv3 License" />
  </a>
  <a href="https://alternativeto.net/software/pilgrim-cleaner/about/">
    <img src="https://img.shields.io/badge/AlternativeTo-Pilgrim%20Cleaner-0B57D0?style=for-the-badge&logo=alternativeto&logoColor=white&labelColor=0B0F17" alt="AlternativeTo" />
  </a>
</p>

<p>
  <a href="https://inectha.github.io/Pilgrim-Cleaner/"><b>Product Page</b></a> •
  <a href="#features">Features</a> •
  <a href="#screenshots">Screenshots</a> •
  <a href="#sysadmin-cli-pilgrimexe">Sysadmin CLI</a> •
  <a href="#installation">Install</a> •
  <a href="#safety-principles">Safety</a> •
  <a href="#building-from-source">Build</a>
</p>

<br />

<img src="docs/screenshots/dashboard.webp" alt="Pilgrim Cleaner Dashboard — Storage Health Audit" width="900" />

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
- **Mandatory 24-Hour Age Buffer:** Temporary files modified within the last 24 hours are automatically protected so active installers, downloads, and running apps are never disrupted.
- **Junction & Symlink Protection:** Core file enumeration and deletion refuse untrusted reparse points and verify real target locations before removing anything — designed for elevated and `SYSTEM` execution.
- **Native OS APIs Only:** Uses `Shell32` for the Recycle Bin (refusing network/USB drives), `WUApiLib` for WHQL driver checks, and `schtasks.exe` for scheduled audits. Locked files are skipped gracefully.
- **Transparent Update Check:** On startup, the desktop GUI performs one read-only call to `api.github.com` to check for a newer GitHub Release (verified with `SHA256SUMS.txt` before execution). Zero user data or analytics are collected.

---

## Screenshots

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/storage-modules.webp" alt="Storage Target Audit" loading="lazy" />
      <br /><sub><b>Storage Target Audit</b> — Granular cleaning modules with live 24h guardrail metrics</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/app-manager.webp" alt="Applications & Software Manager" loading="lazy" />
      <br /><sub><b>Applications Manager</b> — Win32 & Microsoft Store apps with quiet uninstall & residue hunter</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/driver-health.webp" alt="Hardware Driver Health & WHQL Auditor" loading="lazy" />
      <br /><sub><b>WHQL Driver Health</b> — Official Microsoft signature verification & Windows Update API</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/system-vitals.webp" alt="System Vitals & Telemetry" loading="lazy" />
      <br /><sub><b>System Vitals</b> — Real-time CPU, RAM, GPU, and disk telemetry without memory hacks</sub>
    </td>
  </tr>
</table>

<details>
<summary><b>View More Screenshots (Space Lens, Duplicates, Startup, Privacy, Action Terminal, Automation, Manual & About)</b></summary>
<br />
<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/space-lens.webp" alt="Space Lens — Large & Ancient Files" loading="lazy" />
      <br /><sub><b>Space Lens</b> — Catalog large archives, ISOs, videos &amp; installers with size/age filters</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/duplicates.webp" alt="Duplicate & Redundant File Finder" loading="lazy" />
      <br /><sub><b>Duplicate Finder</b> — SHA-256 matching with NTFS hardlink safety &amp; Recycle Bin removal</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/startup.webp" alt="Startup Boot Accelerator" loading="lazy" />
      <br /><sub><b>Startup Boot Accelerator</b> — Reversible <code>StartupApproved</code> toggles (64/32-bit &amp; Startup folders)</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/privacy-shield.webp" alt="Privacy & Footprint Shield" loading="lazy" />
      <br /><sub><b>Privacy & Footprint Shield</b> — Inspect Recent Docs, Jump Lists, Explorer MRU & Clipboard</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/action-terminal.webp" alt="Operational Action Terminal" loading="lazy" />
      <br /><sub><b>Action Terminal</b> — Live transparent log showing every guarded & skipped item</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/automation.webp" alt="Automated Background Maintenance" loading="lazy" />
      <br /><sub><b>Automation</b> — Native Windows Task Scheduler audits & toast notifications</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/user-manual.webp" alt="Built-in User Manual" loading="lazy" />
      <br /><sub><b>Built-In User Manual</b> — 13 searchable offline documentation chapters</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/about.webp" alt="About Pilgrim Cleaner & Enterprise Safety Manifesto" loading="lazy" />
      <br /><sub><b>About Pilgrim</b> — Non-destructive safety manifesto, update check & GPLv3 license</sub>
    </td>
  </tr>
</table>
</details>

---

## Features

| Module | What it does |
| :--- | :--- |
| **Dashboard & Storage Health Audit** | Real-time asynchronous scan with a custom vector donut gauge and protected-file guardrail counters. |
| **Storage Cleaning Modules** | System Temp (`%TEMP%`, `Windows\Temp`), Crash Dumps & WER, non-destructive Browser Caches (Chrome, Edge, Brave, Vivaldi & local-only Firefox `cache2\entries` — excludes cookies, passwords & history), Recycle Bin, Delivery Optimization, Developer Caches (NPM, pnpm, NuGet, Cargo, Pip, Rust), DISM WinSxS Component Store, and rotated **IIS / CBS Server Logs**. |
| **Audit Report Export & Enterprise Policy** | Export non-destructive audit summaries to JSON, formula-safe CSV, or plain text; enforce org settings exclusively via `HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner` and `scripts/rmm/`. |
| **Space Lens** | Indexes user libraries (Downloads, Documents, Videos, Desktop) with category, size (`>50 MB`–`>500 MB`), and age filters. Deletes via Recycle Bin. |
| **Duplicate Finder** | Two-tier matching (exact size → 4 KB prefix hash → full SHA-256) with smart `[Original (Keep)]` protection and Recycle Bin removal. |
| **Application Manager & Residue Hunter** | Lists 64/32-bit Win32 and Appx/MSIX apps, protects system components, supports quiet uninstalls, and scans `%APPDATA%` / `%LOCALAPPDATA%` for leftovers. |
| **Hardware & WHQL Driver Health** | Verifies signatures via `Win32_PnPSignedDriver` and checks updates exclusively via the Microsoft Windows Update API (`WUApiLib`). |
| **Startup Manager** | Reversible enable/disable using Windows Task Manager's official `StartupApproved` bitmask (`0x02` / `0x03`). Zero deleted keys. |
| **System Telemetry & Vitals** | CPU (`GetSystemTimes`), RAM (`GlobalMemoryStatusEx`), GPU, and partition metrics. |
| **Privacy & Activity Footprint** | Audits Recent Items, Jump Lists, Explorer Run MRU, and Clipboard with an expandable inspection drawer. |
| **Scheduled Automation** | Registers a native Windows Task Scheduler job (`--silent-audit`) with toast notifications — zero persistent background daemon. |
| **In-App Updater** | Checks GitHub Releases on startup and verifies `PilgrimCleanerSetup.exe` against `SHA256SUMS.txt` before executing a silent upgrade and relaunch. |
| **Built-In User Manual** | 13 searchable offline chapters covering safety rules, architecture, CLI usage, and FAQ. |

---

## Sysadmin CLI (`pilgrim.exe`)

Pilgrim Cleaner ships with a native headless console binary (`pilgrim.exe`) sharing the same module engine — built for PowerShell, SSH, WinRM, Microsoft Intune, SCCM, and RMM platforms (NinjaOne, Datto, Atera).

Commands: `audit`, `clean`, `status`, `modules`, `duplicates`, `spacelens`, `startup`, `drivers`, and `man`.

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

# Built-in offline terminal manual:
# overview, profiles, security, automation, exitcodes, duplicates, spacelens, tools
pilgrim man
pilgrim man automation
```

- **Structured JSON (`--json`):** Pipe directly into PowerShell or monitoring scripts.
- **Windows Event Log (`--event-log`):** Logs event IDs `1000`–`1003` under source `PilgrimCleaner` in the Application log.
- **Safe unattended execution:** Destructive commands require `--force` when run unattended or with `--json`; `--dry-run` never modifies anything.

---

## Installation

Requires the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). Winget installs it automatically.

```powershell
# Recommended: Live on Winget (merged in microsoft/winget-pkgs#486301)
winget install PilgrimSoftware.PilgrimCleaner
```

For the **Setup Wizard** (`PilgrimCleanerSetup.exe`), **unattended Intune/RMM deployment**, **Portable ZIP**, and `SHA256SUMS.txt` verification, see [**INSTALL.md**](INSTALL.md) or visit the [**Product Page**](https://inectha.github.io/Pilgrim-Cleaner/#download).

> **Code signing:** Free code signing for official releases is provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org) (see our [Code Signing Policy](SECURITY.md#code-signing-policy)).

---

## Building from Source

**Prerequisites:** Windows 10 (1903+) or Windows 11 and the [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Inectha/Pilgrim-Cleaner.git
cd Pilgrim-Cleaner

dotnet build PilgrimCleaner.slnx
dotnet run --project Tests/PilgrimCleaner.Tests.csproj
```

---

## Tech Stack

- **Runtime:** .NET 10.0 (`net10.0-windows`)
- **GUI:** WPF with `WPF-UI 4.3.0` (Material 3 Cobalt + Windows 11 Acrylic frosted glass)
- **CLI:** Native console companion (`cli/PilgrimCli.csproj`)
- **Architecture:** MVVM with `CommunityToolkit.Mvvm 8.4.2`, service interfaces, nullable reference types
- **Interop:** Direct P/Invoke (`Shell32`, `Kernel32`, `Advapi32`) and COM (`WUApiLib`)

---

## Documentation

| Document | Description |
| :--- | :--- |
| [**Product Page**](https://inectha.github.io/Pilgrim-Cleaner/) | Live GitHub Pages showcase, interactive screenshots & Winget quick-copy |
| [**INSTALL.md**](INSTALL.md) | Workstation, Windows Server, and unattended deployment guide |
| [**CHANGELOG.md**](CHANGELOG.md) | Version history and release notes |
| [**CONTRIBUTING.md**](CONTRIBUTING.md) | Developer setup, safety rules, and PR guidelines |
| [**SECURITY.md**](SECURITY.md) | Supported versions, private vulnerability reporting & Code Signing Policy |
| [**AGENTS.md**](AGENTS.md) | Single-source engineering & security rules for humans and AI agents |

---

## License

Licensed under the **GNU General Public License v3.0 (GPLv3)** — see [LICENSE](LICENSE).

<div align="center">
  <sub>Built with care by <b>Pilgrim Software</b> — honest, fast, and non-destructive Windows maintenance.</sub>
</div>
