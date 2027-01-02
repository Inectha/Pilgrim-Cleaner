---
trigger: glob
globs: "**/Interop/**/*.cs, **/Modules/**/*.cs, **/Services/**/*.cs"
description: Safety, interop, deletion, process-launching, and cleaning-policy guardrails for Pilgrim Cleaner backend C# files.
---

# Pilgrim Cleaner — Security & Interop Rules

- **Safe deletion only:** Delete files exclusively via `CleanerModuleBase.SafeEnumerateFiles` + `SafeDeleteFile` (`Interop/SafeFileOps`). Never add `File.Delete`, `Directory.Delete(path, true)`, or `SearchOption.AllDirectories` on paths from scans, the registry, or user input. Never follow junctions or symlinks.
- **Recycle Bin safety:** Always call `NativeMethods.SendToRecycleBin` (refuses network and USB drives). Keep x64 Shell32 struct layouts exact.
- **Untrusted registry data:** Never run `HKEY_CURRENT_USER` entries with administrator rights (no `Verb = "runas"`). Validate registry paths via `AppManagerService.IsSafeFolderName` / `IsPathSafeForLeftoverTarget`.
- **Safe process launching:** Always use absolute paths from `Interop/SystemTools` (`PowerShell`, `Schtasks`, `Dism`, `TaskScheduler`, `Explorer`). Pass external data to PowerShell as Base64 with `-EncodedCommand` — never interpolate untrusted text into command strings.
- **Cleaning policy:** Enforce the 24-hour `EngineOptions.AgeSafetyBuffer` for temp files, no registry cleaning, no RAM flushing (`EmptyWorkingSet`), no pre-delete exclusive lock probing (`FileShare.None`), and skip locked files gracefully.
- **Style & licensing:** Keep the GPL-3.0 license header on new `.cs` files, preserve the `LuminaCleaner` namespace, keep nullable reference types clean (0 warnings), and avoid empty `catch { }` blocks.
- **Mandatory follow-up:** Changes affecting deletion, elevation, registry, process launching, `UpdateService`, or `SchedulerService` must be reviewed by `security-auditor` and paired with attack/regression tests by `qa-test-engineer`.
