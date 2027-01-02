---
name: safe-build-and-test
description: Standard build, zero-warning check, and safe testing runbook for Pilgrim Cleaner GUI, CLI, and custom Tests/Program.cs harness, including rules for adding new tests safely without running --user-audit or destructive CLI commands.
---

# Safe Build & Test Runbook

Follow this runbook for every code or C# manual change in Pilgrim Cleaner.

## Standard Build & Test Commands
From the workspace root (`dotnet` if on PATH, otherwise `.\dotnet.cmd`):

```powershell
.\dotnet.cmd build PilgrimCleaner.csproj
.\dotnet.cmd build cli/PilgrimCli.csproj
.\dotnet.cmd run --project Tests/PilgrimCleaner.Tests.csproj
```

### Acceptance Criteria
- Both builds finish with **0 warnings** and **0 errors**.
- Test run exits `0` and ends with `ALL TESTS PASSED SUCCESSFULLY! (<N> passed, 0 failed)`.

## Hard Safety Bans (Never Run Locally)
- **NEVER** run `Tests/PilgrimCleaner.Tests.csproj -- --user-audit` on a real machine (registers a real scheduled task and toggles a real startup entry — VM / Windows Sandbox / release CI runner only).
- **NEVER** run live `pilgrim clean`, uninstall, or duplicate deletion commands against the user's machine. Only `pilgrim audit`, `pilgrim status`, `pilgrim modules`, `pilgrim man`, or `--dry-run`.

## Adding a New Test to `Tests/Program.cs`
Pilgrim Cleaner uses a custom `[STAThread]` harness (NOT xUnit/NUnit):
1. Register the test in `Main`:
   ```csharp
   await RunTest("Area: concise description", MyNewTest);
   ```
2. Use `Assert(condition, "clear failure message");` for every assertion.
3. **Bug fixes:** Write a test that reproduces the failure on the old code.
4. **Security fixes:** Test the real attack (e.g., planting a real NTFS junction, post-scan swap, PowerShell injection script parsing, spoofed leftover path, SHA-256 mismatch).
5. **Strict isolation:** Create temp files/folders ONLY under `Path.GetTempPath()`, and delete them inside `finally`.
6. **Elevated CI compatibility:** CI runs tests as Administrator; do not assume standard-user permissions (use `SetOwnerToCurrentUser` where relevant).
7. **Never weaken safety checks** to make a test pass.

## Optional Read-Only CLI Smoke Check
```powershell
.\cli\bin\Debug\net10.0-windows\pilgrim.exe audit --profile server-safe --json
```
Verify valid JSON output without mutating any file or setting.
