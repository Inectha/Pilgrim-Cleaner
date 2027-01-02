# Contributing to Pilgrim Cleaner

Thank you for your interest in contributing to **Pilgrim Cleaner**!

---

## Safety Principles

All contributions must strictly uphold Pilgrim Cleaner's core safety commitments (see [AGENTS.md](AGENTS.md) for the full rulebook):

1. **Zero Registry Tampering:** PRs that introduce registry cleaning, registry pruning, or scanning of the Windows Registry for "invalid keys" will be rejected.
2. **Zero RAM Hacks:** No artificial working set dumps or `EmptyWorkingSet` memory flush routines.
3. **24-Hour Age Safety Buffer:** Temporary file cleaners must maintain a minimum 24-hour age buffer before targeting files for deletion.
4. **Resilient File Handling:** All file I/O must use safe enumeration/deletion (`CleanerModuleBase.SafeEnumerateFiles` / `SafeDeleteFile`) and gracefully skip locked or in-use files.
5. **Driver Safety:** Driver queries must interact exclusively with native Microsoft Windows Update Sessions (`WUApiLib`) or WHQL certified catalogs.

---

## Development Setup

### Prerequisites
- Windows 10 (1903+) or Windows 11
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Visual Studio, JetBrains Rider, VS Code, or Google Antigravity

### Build & Run
```powershell
# Restore and build GUI, CLI, and Tests (0 warnings required)
dotnet build PilgrimCleaner.slnx

# Launch Pilgrim Cleaner GUI
dotnet run --project PilgrimCleaner.csproj
```

### Running Tests
Before opening a pull request, ensure the architecture test suite passes with zero failures. CI runs the same checks on every pull request with `-warnaserror`:
```powershell
dotnet run --project Tests/PilgrimCleaner.Tests.csproj
```

The end-user audit harness changes real system state (it registers a scheduled task and toggles a startup entry). Run it **only** in a VM or Windows Sandbox (the release workflow runs it on a throwaway GitHub runner):
```powershell
dotnet run --project Tests/PilgrimCleaner.Tests.csproj -- --user-audit
```

---

## Releasing a New Version

Releases are built exclusively by GitHub Actions (`.github/workflows/build-and-release.yml`). Never build or upload release binaries by hand.

1. Ensure `main` is green (CI passes) and update `CHANGELOG.md`.
2. Tag the release and push the tag:
   ```powershell
   git tag vX.Y.Z
   git push origin vX.Y.Z
   ```
3. The workflow tests, packages, generates SLSA build provenance attestations, and publishes a GitHub Release with `PilgrimCleanerSetup.exe`, `PilgrimCleaner-vX.Y.Z-Windows-x64.zip`, and `SHA256SUMS.txt`. The version comes strictly from the tag; `Directory.Build.props` sets the version for local builds only.
4. Download the `winget-manifests-X.Y.Z` artifact from the GitHub Actions workflow run and submit it to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) (for example via `wingetcreate submit`).

To test packaging locally, run `.\build-release.ps1 -Version X.Y.Z`. The installer step requires [Inno Setup 6.3 or newer](https://jrsoftware.org/isinfo.php).

---

## Pull Request Guidelines

1. **Fork the repository** and create a topic branch from `main` (`feat/…`, `fix/…`, `docs/…`, `ci/…`, `test/…`, `build/…`, `chore/…`):
   ```bash
   git checkout -b feat/your-feature-name
   ```
2. **Commit messages:** Use a prefix and concise description (e.g., `feat: add browser cache target`, `fix: handle locked file cleanly`).
3. **Keep UI cohesive:** Follow the **Material 3 Cobalt + Windows 11 Acrylic** design tokens in `App.xaml` (Deep Blue `#0B57D0`, Cobalt `#2575FC`, Teal `#4C8DF6`, Cyan/Ice `#A8C7FA` / `#D3E3FD`, Mint `#81C995`, Acrylic Dark `#B80B0F17` / Surface `#A6121926`).
4. **Submit PR:** Open a Pull Request against `main` using the PR template, noting what was tested and what was **not** tested.
