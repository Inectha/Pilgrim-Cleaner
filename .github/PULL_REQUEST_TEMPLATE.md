## What changed and why
<!-- Briefly describe the change and the reason behind it. -->

## How it was tested
- [ ] `dotnet build PilgrimCleaner.slnx -c Release -warnaserror` (0 warnings)
- [ ] `dotnet run --project Tests/PilgrimCleaner.Tests.csproj` (`ALL TESTS PASSED`)
- [ ] New or updated regression/attack test added (for bug fixes, features, or security changes)

## What was not tested
<!-- Note any platforms, modes (e.g. elevated/SYSTEM, RDS, server), or scenarios not tested locally. -->

## Safety Checklist
- [ ] File enumeration/deletion only uses `CleanerModuleBase.SafeEnumerateFiles` / `SafeDeleteFile` (no reparse-point traversal, no unsafe `File.Delete` / `Directory.Delete`)
- [ ] Recycle Bin actions use `NativeMethods.SendToRecycleBin`
- [ ] No registry cleaning and no RAM flushing hacks
- [ ] 24-hour age buffer preserved for temp files
- [ ] External processes use absolute paths in `Interop/SystemTools` and `-EncodedCommand` where applicable
- [ ] Destructive CLI actions prompt for confirmation or require `--force`; `--dry-run` makes no changes

## Documentation Sync
- [ ] Updated `Services/HelpService.cs`, `cli/TerminalManual.cs`, `CHANGELOG.md`, `README.md`, or `docs/` if user-facing behavior, modules, UI, or CLI flags changed (or N/A)
