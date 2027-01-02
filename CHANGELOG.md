# Changelog — Pilgrim Cleaner

All notable changes to **Pilgrim Cleaner** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

---

## [1.3.0] — 2027-01-02

### Added
- **Enterprise Policy, RMM Automation & Exports (Ring 2):**
  - Added HKLM-only `EnterprisePolicyService` (`HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner`, never HKCU) enforcing `DisableUpdateCheck`, `EnforcedProfile`, `DisabledModules`, `MinAgeHours`, and `ExcludedPaths` across GUI, CLI, and `UpdateService`.
  - Added path-boundary-safe `ExclusionPolicy` requiring privileged ownership (`SYSTEM`, `Administrators`, `TrustedInstaller`) on `%ProgramData%\PilgrimCleaner\exclusions.txt`.
  - Added additive `schemaVersion: 1` CLI JSON metadata, `--timeout <sec>` (exit `5`), `--min-free-gb <N>` skip threshold, live progress banners/drive-root warnings (closes #6), and `scripts/rmm/` (Intune, NinjaOne, Datto RMM).
  - Added Brave, Vivaldi, and local-only Firefox (`cache2\entries`) caches, NTFS hardlink/`SUBST` deduplication in `DuplicatesService`, formula-safe JSON/CSV/TXT `AuditReportExporter` (+ Dashboard export button), native `GetSystemPowerStatus` battery telemetry, 32-bit `WOW6432Node` `StartupApproved`, and DTD-prohibited `/query /xml` parsing in `SchedulerService`.
  - Enabled Central Package Management (`Directory.Packages.props`), CycloneDX 1.7 JSON SBOM generation alongside SLSA Build Provenance, and end-to-end silent install / in-place upgrade / uninstall smoke testing in CI.
- **Modular Architecture & Server Core CLI (Ring 3):**
  - Extracted WPF-free `Core/PilgrimCleaner.Core.csproj` and switched `cli/PilgrimCli.csproj` to `Microsoft.NETCore.App 10.0.0` only; publishes a **0.73 MB** Server Core CLI-only portable ZIP (`PilgrimCleaner-CLI-vX.Y.Z-Windows-x64.zip`) with zero WPF or satellite DLLs.
  - Split `cli/Program.cs` into `CliOptions.cs`, `CliOutput.cs`, `SchemaV2.cs`, and `cli/Commands/*`, and split `Tests/Program.cs` into `Tests/Helpers/TestHarness.cs` and 6 suites under `Tests/Suites/`.
  - Split `MainWindow.xaml` (3,102 → 449 lines) into `Themes/CobaltTheme.xaml` and 14 `Views/*.xaml` including a read-only `SettingsView` (HKLM policy, `%ProgramData%\PilgrimCleaner\exclusions.txt`, update verification status, and interface language selector), and fixed Space Lens/Duplicates header spacing at `1240×820`.
  - Added strictly read-only `pilgrim apps [--no-store] [--limit <N>] [--json]` (skips Store/AppX under `SYSTEM` and omits raw `uninstallString`) and `pilgrim policy [show] [--json]`.
- **Authenticode Verifier, WCAG AA Accessibility, Live NL/EN & Opt-In Schema v2 (Ring 4A):**
  - Added handle-based `WinVerifyTrust` Authenticode verifier (`Core/Interop/AuthenticodeVerifier.cs`) with synchronous `FileShare.Read` enforcement, `WTD_STATEACTION_CLOSE` + unmanaged string cleanup, Code Signing EKU + exact X.509 RDN `CN`/`O` pinning, online vs. cache-only revocation split, `EventLog` `1003` logging, and self-signature anti-downgrade (zero bypass flags).
  - Added `-Stage PublishOnly|PackageOnly|VerifyInstaller`, `-RequireSigned` (verifies all 9 first-party executables and managed DLLs incl. `nl\PilgrimCleaner.resources.dll` + RFC-3161 timestamp + publisher DN), and `-SkipInstallerSigCheck` to `build-release.ps1`.
  - Upgraded GUI accessibility: WCAG AA text tokens (`BrushTextMuted` replacing 83 low-contrast labels), `PilgrimFocusVisualStyle` focus rings, `HighContrast` backdrop fallback, and `DonutGaugeAutomationPeer`.
  - Added live `{loc:Loc}` EN/NL GUI localization (`Resources/Strings.{,nl.}resx` in WPF only, `<SatelliteResourceLanguages>en;nl</SatelliteResourceLanguages>`), reparse-safe >4 KB-capped `UserPreferencesService` (`auto|en|nl`, isolated from HKLM), dynamic `HelpService` with canonical `CategoryId` and Chapter 14 (`Settings`), and `Dutch.isl` in Inno Setup. CLI, JSON, Event Log, README, and docs remain English-only (`InvariantCulture`).
  - Added opt-in `--schema-version 2` uniform typed envelope (`schemas/v2/envelope.schema.json`). Default JSON output remains `schemaVersion: 1` until `v2.0.0`.

#### `schemaVersion: 1 → 2` Migration Table (Opt-In Preview; Default Flips in `v2.0.0`)

| Area | `schemaVersion: 1` (Current Default) | `schemaVersion: 2` (`--schema-version 2`) |
|---|---|---|
| Top-level envelope | Varied per command (`modules` was a bare JSON array) | Always `{ schemaVersion: 2, command, version, timestampUtc, computerName, isAdministrator, policyEnforced, status, exitCode, error, data }` |
| Host / admin field names | `computerName`/`isAdministrator` in `audit`/`status` vs `machineName`/`isElevated` in `apps` | Always `computerName` and `isAdministrator` |
| `status` field | Omitted on normal `clean` success | Always one of `ok`, `clean`, `skipped_free_space`, `threshold_exceeded`, `error` |
| Error responses | `{ schemaVersion, status, exitCode, error }` | Same full uniform envelope with `data: null` |
| Command payload | Mixed with envelope fields | Nested cleanly under `data` (`modules` under `data.modules`) |
| Truncation (`spacelens`/`apps`) | Implicit `Take(100)` on `spacelens` | Controlled via `--limit <N>` with `returnedCount` and `truncated` |

### Fixed
- Rejected UNC paths (`\\...`) from untrusted registry `InstallLocation`/`DisplayIcon` values in `AppManagerService` to prevent outbound SMB/NTLMv2 probes.
- Fixed `DriverHealthService` audio device matching false positives and prevented `Microsoft.WindowsDesktop.App` leakage into the Server Core CLI bundle (`pilgrim.runtimeconfig.json` check).

### Changed
- Converted all screenshots in `docs/screenshots/` to WebP (`loading="lazy"`), expanded the product page tour to all 13 views, added a live GitHub Downloads badge in `README.md`, and synced `AGENTS.md` to the `Core/` architecture.
- Bumped GitHub Actions dependencies to latest SHA-pinned releases (PR #8).

---

## [1.2.4] — 2027-01-02

### Security
- **File & Reparse-Point Safety (`Interop/SafeFileOps.cs`, `Interop/NativeMethods.cs`, `Modules/CleanerModuleBase.cs`, `Services/PrivacyService.cs`, `Services/AppManagerService.cs`):**
  - Added handle-verified `DeleteEmptyDirectoryIfAt`, `SafeDeleteDirectoryTree`, and `SafeMeasureDirectory` helpers that refuse junctions and symbolic links and verify final resolved paths before deletion.
  - Migrated `AppManagerService` leftover sizing/deletion, `PrivacyService` audit/purge, and `CleanerModuleBase.SafeDeleteEmptyDirectories` to `SafeFileOps`.
  - Hardened `NativeMethods.SendToRecycleBin` with reparse-point and trusted-parent directory validation, and removed the unused `NativeMethods.IsFileLocked` helper.
- **In-App Updater Supply-Chain & Staging Hardening (`Services/UpdateService.cs`):**
  - Scoped trusted GitHub URLs strictly to `Inectha/Pilgrim-Cleaner`, disabled blind HTTP auto-redirects with explicit CDN redirect validation, and cross-checked the GitHub Releases API SHA-256 digest against `SHA256SUMS.txt`.
  - Made `LaunchInstallerAndRequestRestart` fail-closed on unverified paths while holding a `FileShare.Read` lock across re-verification and launch, relaunched exclusively from `%ProgramFiles%\Pilgrim Cleaner\PilgrimCleaner.exe`, and replaced recursive staging cleanup with non-recursive reparse-safe cleanup.
- **PowerShell & External Process Hardening (`Services/AppManagerService.cs`, `Modules/DismComponentCleanerModule.cs`, `Services/SchedulerService.cs`):**
  - Switched `Remove-AppxPackage`, elevated DISM invocation, and scheduled-task removal fallback to Base64 `-EncodedCommand` using absolute `SystemTools` paths, with async stdout/stderr draining and UAC-cancel exit handling (`1223`) for DISM.
  - Added strict validation for scheduled task names, days, and times, removed deletion side-effects from `SchedulerService.IsTaskScheduled`, and hardened `AppManagerService.GetOrphanCleanupCommand` against control characters and PowerShell 5.1 typographic single-quote delimiters.
- **CI/CD & Supply-Chain Hardening (`.github/workflows/`):**
  - SHA-pinned all GitHub Actions, isolated `contents: write` into a dedicated `release` job, enforced strict semver validation on `v*` release tags, passed dynamic values via `env:`, added `-warnaserror` and `concurrency:` to `ci.yml`, added read-only CLI smoke checks (`--version`, `modules --json`, `clean --json` exit 4 guardrail), and enabled SLSA Build Provenance attestations (`actions/attest@v4`) for tagged releases.

### Fixed
- **Cleaning Engine & Modules:**
  - Enforced the 24-hour age safety buffer against the newer of `CreationTimeUtc` and `LastWriteTimeUtc` across all 6 cleaning modules so freshly created or extracted files with older modification timestamps remain protected.
  - Fixed `--exclude-path` byte totals in `EngineService`, eliminated double-counting of locked files in `DeveloperCacheCleanerModule`, fixed a 2–4 GB integer cast overflow in `DuplicatesService.ComputeHeaderHash`, and removed disk mutations from `StartupService` read-only enumeration.
- **Sysadmin CLI (`cli/Program.cs`, `cli/TerminalManual.cs`):**
  - Parsed numeric flags (`--min-age`, `--server-log-days`, `--fail-threshold-gb`, `--min-size-mb`) with `CultureInfo.InvariantCulture` and `double.IsFinite` checks so decimal values work reliably on EU locales and reject `NaN`/`Infinity`.
  - Validated `--exclude` module IDs, fixed `duplicates --dry-run` and `--keep newest` reporting (`dryRun`, `recycled`, `plannedRecycleFiles`, `isOriginal`), emitted a complete 0-byte `clean --json` schema while honoring `--event-log`/`--log-file`, standardized JSON error responses, logged Event ID `1003` on unhandled fatal errors, and verified log-file ancestor directories before creating subfolders.
  - Synchronized `TerminalManual.cs` synopsis, flags, JSON format documentation, and `--detailed-exit-code` behavior.
- **WPF UI, Help & Assets:**
  - Added `StringNotEmptyToVisibilityConverter` for `SkipReason`, corrected checkbox `IsEnabled` binding to `StringToBool`, removed the stray `Visibility` text binding in the log drawer, and replaced the legacy `#00E5FF` per-frame tip brush in `DonutGaugeControl` with a frozen Cobalt brush.
  - Fixed broken `NavigationTargetView` links and outdated content in `HelpService.cs`, copied `Assets/PilgrimIconP.png` to the output directory for toast notification icons, and removed the duplicate `Assets/DesktopIcon.png` asset and `--generate-assets` helper.

### Changed
- **GitHub Product Page & README (`docs/`, `README.md`):**
  - Harmonized the GitHub Pages site (`docs/styles.css`, `docs/index.html`), `README.md` badges, and `CONTRIBUTING.md` to the **Material 3 Cobalt + Acrylic** palette (`#0B57D0`, `#2575FC`, `#4C8DF6`, `#A8C7FA`, `#81C995`).
  - Promoted live Winget installation (`winget install PilgrimSoftware.PilgrimCleaner`, merged in `microsoft/winget-pkgs#486301`), added clickable Product Page and Winget badges to `README.md`, and corrected module descriptions to match the codebase (`DISM WinSxS`, `pnpm`, In-App Updater, full CLI command list).
  - Optimized `docs/assets/icon.png` (128×128, 22 KB), added a 1200×630 Material 3 Cobalt social preview (`docs/assets/social-preview.png`), improved SEO/OpenGraph metadata, fixed the silent-flag copy mismatch, and enhanced keyboard/accessibility support.
  - Documented the desktop GUI's transparent startup update check against `api.github.com`.
- **Repository Hygiene, Build & Tooling:**
  - Added `PilgrimCleaner.slnx` solution file, updated `dotnet.cmd` to prefer `PATH`/`DOTNET_ROOT` and preserve exit codes reliably inside conditional blocks, excluded `docs/` and `.agents/` in `PilgrimCleaner.csproj`, tightened `.gitignore` and `.gitattributes`, and removed unused `Run-Pilgrim.bat` and ~1.5 MB of unreferenced PNG assets (`PilgrimEmblemFull.png`, `PilgrimText.png`).
  - Updated `installer/PilgrimCleaner.iss` to require `/DMyAppVersion` explicitly and refreshed `winget/*.yaml` template placeholders (no hardcoded real hashes).
- **Documentation & Governance:**
  - Updated `SECURITY.md` supported versions (`1.2.x` only) and added a public **Code Signing Policy** aligned with SignPath Foundation OSS requirements.
  - Updated `INSTALL.md`, `CONTRIBUTING.md`, issue/PR templates, and added `.github/release.yml`, `.github/CODEOWNERS`, and `.github/dependabot.yml`.
- **Testing & Automated Guardrails (`Tests/`):**
  - Isolated leftover tests strictly under `%TEMP%`, enforced hard failures when NTFS junction setup fails, and expanded the test suite to **43 tests** covering security regressions, PowerShell AST validation, CLI locale/JSON/dry-run contracts, static forbidden-API checks, and documentation/navigation consistency.

---

## [1.2.3] — 2026-11-14

### Changed
- **Material 3 Cobalt + Acrylic Frosted Glass UI (`App.xaml`, `MainWindow.xaml`, `DonutGaugeControl.cs`):**
  - Replaced the legacy neon-cyan (`#00E5FF`) and bright emerald (`#00FF9D`) palette with the new **Cobalt Material 3** palette (`#0B57D0` → `#2575FC` → `#4C8DF6`, Ice Blue `#D3E3FD` / `#A8C7FA`, and muted Material Mint `#81C995` for status indicators) to match the `Pcl` brand icon.
  - Enabled Windows 11 **Acrylic** frosted-glass backdrop (`WindowBackdropType="Acrylic"`, `Background="Transparent"`) with translucent layered surfaces for the title bar, sidebar, cards, and console drawer.
  - Upgraded primary and secondary buttons with tactile Cobalt glass gradients, specular borders, uniform `CornerRadius="10"`, and centered press scaling (`RenderTransformOrigin="0.5,0.5"`).

### Fixed
- **Windows 11 Toast Notifications (`Services/SchedulerService.cs`):**
  - Registered `HKCU\Software\Classes\AppUserModelId\PilgrimSoftware.PilgrimCleaner` so Windows 10/11 Action Center displays native toast notifications reliably for the unpackaged app.
  - Switched `ShowWindowsNotification` to Base64 `-EncodedCommand` via `SystemTools.PowerShell` to prevent quoting/injection issues.

---

## [1.2.2] — 2026-11-14

### Added
- **In-App Updater (`Services/UpdateService`):**
  - Automatically checks GitHub Releases on startup and displays a one-click **Update & Restart** pill in the title bar, sidebar, and *About Pilgrim* view when a newer version is available.
  - Verifies the downloaded `PilgrimCleanerSetup.exe` against `SHA256SUMS.txt` before execution, runs the silent installer (`/relaunch=1`), and restarts Pilgrim Cleaner automatically.

### Changed
- **Branding & Icons:**
  - Updated `Assets/app.ico` (multi-resolution 16–256 px), `Assets/DesktopIcon.png`, `Assets/PilgrimIconP.png`, and `Controls/PilgrimLogoControl.cs` to render the new Material 3 `Pcl` periodic-element icon across the title bar, *About Pilgrim* view, taskbar, and installer.
  - Updated `installer/PilgrimCleaner.iss` to embed `Assets/app.ico`, refresh existing desktop shortcuts on upgrade, and flush the Windows Explorer icon cache (`ie4uinit.exe -show`).

---

## [1.2.0] — 2026-11-11

### Security
- **Junction / symlink protection for all cleanup modules (`Interop/SafeFileOps`):**
  - A standard user could point a scanned folder (e.g. a browser cache) at another location with `mklink /J` and make an elevated or SYSTEM cleanup delete files there.
  - Scan roots that are, or sit below, a junction/symlink not created by SYSTEM, Administrators or TrustedInstaller are now refused.
  - Every file is deleted through a handle after verifying it still lives where the scan found it, which also blocks swapping a folder for a junction after the scan.
- **App Manager:**
  - Uninstall commands from `HKEY_CURRENT_USER` are no longer started "as administrator"; they run as the user, and are refused when Pilgrim Cleaner itself runs elevated.
  - Leftover folders are only offered once the app is really gone from the registry, never pre-selected while it is still installed, and never include shared folders (`Common Files`, `Microsoft`, …), folders used by other apps, or registry values containing path tricks.
- **Windows tools are started from System32 by full path:** `powershell.exe`, `schtasks.exe`, `dism.exe`, `explorer.exe` and `taskschd.msc`, so a planted copy in the working directory cannot run as SYSTEM.
- **Driver install fallback:** update titles are passed to PowerShell as Base64 via `-EncodedCommand` and can no longer inject code.

### Fixed
- **Duplicates:** overlapping scan folders could make a file a "duplicate" of itself and recycle the only copy. Paths are now de-duplicated, and a copy is only removed when a different kept file exists.
- **Recycle Bin:**
  - On network shares and USB drives, "Move to Recycle Bin" silently deleted permanently; those paths are now skipped, and the GUI warns before any permanent delete.
  - The Recycle Bin size was always reported as 0 on 64-bit Windows (wrong struct layout).
- **Uninstall:**
  - A cancelled or failed uninstall was reported as successful; exit codes are now checked.
  - The old `Uninstall.bat` split the install path at spaces and never removed the install folder.
- **CLI:**
  - `clean --json` no longer deletes files without `--force`.
  - `duplicates --recycle` now asks for confirmation.
  - An invalid `--keep` value is now an error.
- `--dry-run` no longer removes empty folders in the Delivery Optimization module.
- The PowerShell driver-install fallback could never run (syntax error).

### Changed
- **.NET 10 LTS:** all projects target `net10.0-windows` (.NET 8 reached end of support on 10 Nov 2026). Requires the .NET 10 Desktop Runtime.
- **New installer (Inno Setup):**
  - Machine-wide only, in `C:\Program Files\Pilgrim Cleaner`.
  - Checks for the .NET 10 Desktop Runtime.
  - Adds `pilgrim` to the system PATH and removes it again on uninstall.
  - Removes the background maintenance task on uninstall.
  - Silent install: `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`.
  - Replaces the previous custom setup wizard and the `Install.bat` / `Install-PilgrimCleaner.ps1` scripts.
- **Winget:** the manifest now uses the Inno Setup installer with machine scope and depends on `Microsoft.DotNet.DesktopRuntime.10`.
- **Version number in one place** (`Directory.Build.props`, overridden by the release tag). The GUI badge, About page and `pilgrim` read it from the build.

### Added
- **CI on every pull request:** builds GUI, CLI and tests, runs the test suite, and builds the installer.
- **Automated releases:** pushing a `vX.Y.Z` tag builds, tests and publishes `PilgrimCleanerSetup.exe`, the portable ZIP and `SHA256SUMS.txt`, plus ready-to-submit winget manifests.
- **`AGENTS.md`:** shared project and safety rules for contributors and AI coding agents (Antigravity, Claude Code, Cursor).
- **9 new tests (30 in total)**, including tests that plant real junctions and verify nothing outside the scanned folder is deleted.

### Upgrade notes
- Installing 1.2.0 over a machine-wide 1.1 install replaces it and removes the old uninstall entry. A **per-user** 1.1 install (`%LOCALAPPDATA%\Programs\Pilgrim Cleaner`) is not touched; uninstall it first via *Settings → Apps*.

---

## [1.1.0] — 2026-11-10

### Added
- **Sysadmin CLI (`pilgrim.exe`) & Windows Server Edition (`cli/PilgrimCli.csproj`):**
  - Native Windows Console Subsystem binary (`pilgrim.exe`) supporting interactive terminal tables, ANSI color themes, and headless execution in PowerShell, SSH, WinRM, Intune, and RMM tools.
  - Subcommands: `pilgrim audit`, `pilgrim clean`, `pilgrim status`, `pilgrim modules`, and `pilgrim man [topic]`.
  - Structured JSON output (`--json`) for seamless PowerShell pipeline integration (`ConvertFrom-Json`).
  - Built-in offline Sysadmin Terminal Manual (`pilgrim man overview|profiles|security|automation|exitcodes`).
- **Execution Profiles (`--profile`):**
  - `server-safe`: Targets `system_temp`, `crash_dumps`, `delivery_optimization`, and `server_logs` while skipping browser and developer caches.
  - `rds`: Designed for multi-session Terminal Servers (RDS / Citrix / AVD); automatically enables `--all-profiles`.
  - `workstation`: Standard endpoint cleanup profile.
- **Multi-User Profile Enumeration (`--all-profiles` & `SYSTEM` Context):**
  - `UserProfileResolver` safely enumerates all user profiles in `C:\Users\*` (excluding `Public`, `Default`, and NTFS ReparsePoints/junctions) when running elevated or under `NT AUTHORITY\SYSTEM`.
  - Multi-SID `$Recycle.Bin` enumeration when running elevated with `--all-profiles`.
- **Windows Server & CBS Archived Logs Module (`server_logs`):**
  - Safely audits and purges rotated IIS Web Server logs (`%SystemDrive%\inetpub\logs\LogFiles\W3SVC*`) and archived Windows Component-Based Servicing (`CbsPersist_*`) logs older than the configurable retention window (default 14 days).
- **Windows Event Log Integration (`--event-log`):**
  - Writes structured operational events (IDs `1000`–`1003`, Source `PilgrimCleaner`) to the Windows Application Event Log for enterprise RMM monitoring.
- **Enterprise Machine-Wide Installer & Winget Manifests:**
  - `PilgrimCleanerSetup.exe` and `Install-PilgrimCleaner.ps1` now automatically install to `C:\Program Files\Pilgrim Cleaner` (AppLocker/WDAC compliant) when run as Administrator, register `pilgrim.exe` in `PATH`, and support silent `/S` installation.
  - Added multi-file Winget package manifests (`winget/PilgrimSoftware.PilgrimCleaner*.yaml`).

### Changed & Fixed (Security & Engine Audit)
- **EDR & Ransomware Heuristic Prevention (`CleanerModuleBase.SafeDeleteFile`):**
  - Removed pre-delete `FileStream(..., FileAccess.ReadWrite, FileShare.None)` lock probing which doubled I/O syscalls and could trigger behavioral ransomware alerts in enterprise EDR sensors (CrowdStrike, Defender for Endpoint). File deletion now uses direct atomic unlink with native kernel sharing-violation handling.
- **Universal 24-Hour Age Safety Buffer:**
  - Enforced `EngineOptions.AgeSafetyBuffer` (default 24h) across `DeliveryOptimizationCleanerModule`, `CrashDumpsCleanerModule`, and `BrowserCacheCleanerModule` to protect in-progress Windows Updates and fresh incident crash dumps.
- **Authentic WinSxS Measurement (`DismComponentCleanerModule`):**
  - Replaced the static 2.0 GB estimate with real byte measurement of WinSxS staging/temp/manifest folders and prevented interactive UAC prompts during headless CLI runs.

---

## [1.0.0] — 2026-11-08

### Added
- **Storage Health Audit & Donut Gauge:**
  - Real-time disk hygiene scan with smooth vector gauge.
  - Multi-threaded Dispatcher synchronization via `BindingOperations.EnableCollectionSynchronization`.
  - 24-Hour Age Safety Buffer preserving active installers and running files.
- **Granular Storage Cleaning Engine (7 Modules):**
  - System Temp & Logs with 24-hour age buffer.
  - Crash Dumps & Windows Error Reporting (WER) queues.
  - Non-destructive Chromium & Edge browser cache cleaning (passwords and cookies strictly preserved).
  - Native Windows Shell32 Recycle Bin query and purge.
  - Windows Delivery Optimization staging cache.
  - Developer Caches (NPM, NuGet, Cargo, Pip, Gradle, Rust).
  - Windows Thumbnail & Icon database rebuilder.
- **Space Lens (Large & Old Files Explorer):**
  - High-capacity file cataloging across Downloads, Documents, Videos, and Desktop.
  - Category filters (Videos, Archives, Documents, Images, Executables).
  - Configurable threshold filters by size (>50MB, >100MB, >500MB) and age (>1 Month, >6 Months, >1 Year).
- **Duplicate & Redundant Files Finder:**
  - Two-tier verification: 4KB prefix hashing followed by full SHA-256 analysis.
  - Byte-for-byte exact matches only; original copy safely preserved.
  - Redundant copies moved to the Windows Recycle Bin for safe recovery.
- **Application Manager & Leftover Residue Hunter:**
  - Complete inventory of 64-bit and 32-bit Win32 programs and packaged Store apps.
  - Quiet/unattended uninstallation switch support (`/qn`, `/quiet`, `/verysilent`).
  - Scans `%APPDATA%` and `%LOCALAPPDATA%` for orphaned leftover folders after uninstall.
- **Hardware & WHQL Driver Health:**
  - Hardware device classification across Graphics, Audio, Network, Storage, and System.
  - Queries official Microsoft Windows Update API (`WUApiLib`) for certified WHQL updates.
  - Zero third-party driver scraping.
- **Startup Boot Accelerator:**
  - Reversible toggle using Windows `StartupApproved` binary bitmasks (`0x02` enabled, `0x03` disabled).
  - Matches Windows Task Manager behavior; zero registry run keys deleted.
- **System Telemetry & Vitals:**
  - Real-time CPU utilization via `GetSystemTimes`.
  - Memory analysis via `GlobalMemoryStatusEx` without destructive memory flushing.
  - GPU telemetry (adapter description, driver version, memory).
  - Logical partition volume cards (capacity, free space, filesystem).
- **Recent Activity & Privacy Shield:**
  - Audits Windows Recent Items, Taskbar Jump Lists, Explorer Run history, and Clipboard.
  - Transparent item drawer to inspect individual paths, timestamps, and sizes before clearing.
- **Background Automation:**
  - Windows Task Scheduler (`schtasks.exe`) integration for weekly background audits (`--silent-audit`).
  - Zero idle background CPU or memory usage.
  - Native Windows 11 Toast Notifications when recoverable cache exceeds threshold.
- **Built-In Documentation:**
  - 12 comprehensive chapters with instant keyword search.
- **Testing & Verification Suite:**
  - 21-point architecture test suite and 11-module end-user audit harness.
