---
name: security-review
description: Performs an adversarial Windows security review on Pilgrim Cleaner code, PRs, or modules touching file deletion, NTFS junctions, elevation, registry access, PowerShell/process launching, the in-app updater, Recycle Bin, CLI flags, or the Inno Setup installer.
---

# Pilgrim Cleaner Security Review Runbook

Use this checklist whenever reviewing or modifying security-sensitive paths (run independently via `security-auditor` whenever possible).

## Threat Model
Standard non-admin users share the machine with an elevated Administrator GUI (`PilgrimCleaner.exe`) and a headless `NT AUTHORITY\SYSTEM` CLI (`pilgrim.exe`).

## Step-by-Step Checklist

### 1. File Enumeration & Deletion (`Interop/SafeFileOps.cs`, `Modules/CleanerModuleBase.cs`)
- Verify all deletions flow through `CleanerModuleBase.SafeEnumerateFiles` + `SafeDeleteFile` (`TryResolveTrustedDirectory` + handle-based `DeleteFileIfAt`).
- Flag any occurrence of `File.Delete`, `Directory.Delete(path, true)`, or `SearchOption.AllDirectories` on scan/registry/user-derived paths.
- Confirm reparse points (junctions/symlinks) owned by non-privileged accounts are refused, both at scan time and at delete time (TOCTOU swap protection).
- Confirm `Services/UserProfileResolver.cs` skips `Public`, `Default`, and reparse-point profile directories.
- Confirm no pre-delete exclusive lock probing (`FileShare.None`) triggers EDR ransomware heuristics.

### 2. Recycle Bin & Data-Loss Guards (`Interop/NativeMethods.cs`, `Services/DuplicatesService.cs`)
- Confirm Recycle Bin calls go through `NativeMethods.SendToRecycleBin` and refuse network/USB drives.
- Verify x64 struct layout for Shell32 Recycle Bin queries/operations.
- Confirm `DuplicatesService` de-duplicates overlapping roots and never deletes the last kept copy.
- Confirm the 24-hour `EngineOptions.AgeSafetyBuffer` is enforced on temp/dump/cache/DO targets and browser caches exclude cookies, passwords, bookmarks, and history.

### 3. Untrusted Registry Data (`Services/AppManagerService.cs`, `Services/StartupService.cs`)
- Confirm `HKEY_CURRENT_USER` uninstall commands are NEVER launched with `Verb = "runas"` and are refused when Pilgrim Cleaner runs elevated.
- Verify `IsSafeFolderName` and `IsPathSafeForLeftoverTarget` guard all leftover scans.
- Confirm shared folders (`Common Files`, `Microsoft`, etc.) and folders referenced by other apps are excluded.
- Confirm `StartupService` only toggles `StartupApproved` (`0x02`/`0x03`) without deleting registry keys.

### 4. Process Launching & Injection (`Interop/SystemTools.cs`, `DriverHealthService`, `SchedulerService`, `UpdateService`)
- Confirm all Windows tools launch by full path via `SystemTools` (`PowerShell`, `Schtasks`, `Dism`, `TaskScheduler`, `Explorer`).
- Confirm external strings passed to PowerShell (update titles, toast text, relaunch paths) use Base64 payloads and `-EncodedCommand` — never string interpolation into command lines.

### 5. In-App Updater Supply Chain (`Services/UpdateService.cs`)
- Verify HTTPS-only GitHub release host/repo allowlist on API & asset URLs (check redirect handling too).
- Verify `SHA256SUMS.txt` validation runs before executing `PilgrimCleanerSetup.exe`.
- Inspect temp download directory ownership/ACLs and TOCTOU window before launching the installer.

### 6. CLI & Installer Privilege Boundaries (`cli/Program.cs`, `installer/PilgrimCleaner.iss`, `.github/workflows/*.yml`)
- Confirm destructive CLI commands require interactive confirmation or `--force` when unattended or with `--json`.
- Confirm `--dry-run` performs zero mutations.
- Confirm installer stays machine-wide (`C:\Program Files\Pilgrim Cleaner`), safely edits `PATH`, quotes `UninstallRun` commands, and guards `runasoriginaluser` relaunch.
- Confirm workflows use `permissions: contents: read` at top level and `persist-credentials: false`.

## Output & Verification
1. Report findings using `security-auditor`'s format (`Severity`, `Location`, `Category`, `Attack Vector`, `Evidence`, `Recommended Fix`, `Required Attack Test`).
2. Confirm every fix gets a real attack regression test in `Tests/Program.cs` (e.g., planted junction, post-scan swap, injection parse test).
3. Run only read-only checks or `.\dotnet.cmd run --project Tests/PilgrimCleaner.Tests.csproj` (NEVER `-- --user-audit` or live `pilgrim clean`).
