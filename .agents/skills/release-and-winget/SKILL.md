---
name: release-and-winget
description: Step-by-step release, Inno Setup packaging verification, GitHub Release publishing, microsoft/winget-pkgs update, and post-release sync workflow for Pilgrim Cleaner. Use when preparing a new vX.Y.Z release or updating Winget manifests.
---

# Release & Winget Workflow (`PilgrimSoftware.PilgrimCleaner`)

Pilgrim Cleaner is **live on Winget** (`PilgrimSoftware.PilgrimCleaner`, merged in [microsoft/winget-pkgs#486301](https://github.com/microsoft/winget-pkgs/pull/486301)). Releasing is strictly tag-driven via `.github/workflows/build-and-release.yml`.

## Pre-Release Checklist
1. Verify `main` is green in GitHub Actions (`.github/workflows/ci.yml`).
2. Confirm `Directory.Build.props` matches the intended local build version (note: release workflows override it from the `vX.Y.Z` tag). Never hardcode versions in code, XAML, or scripts.
3. Run local verification via [safe-build-and-test](../safe-build-and-test/SKILL.md):
   ```powershell
   .\dotnet.cmd build PilgrimCleaner.csproj
   .\dotnet.cmd build cli/PilgrimCli.csproj
   .\dotnet.cmd run --project Tests/PilgrimCleaner.Tests.csproj
   ```
   Must show **0 warnings** and `ALL TESTS PASSED`.
4. Update `CHANGELOG.md` with the new `## [X.Y.Z] — YYYY-MM-DD` section (Keep a Changelog + SemVer) and check `SECURITY.md` supported version rows if starting a new minor branch.
5. Check `winget/*.yaml` templates (`ManifestVersion: 1.28.0`) — do NOT edit `InstallerSha256` by hand; the release workflow fills in `PackageVersion`, `InstallerUrl`, and `InstallerSha256`.

## Optional Local Packaging Smoke Test
```powershell
.\build-release.ps1 -Version X.Y.Z
```
If Inno Setup 6.3+ (`ISCC.exe`) is installed locally, verify `dist\installer\PilgrimCleanerSetup.exe` and `dist\PilgrimCleaner-vX.Y.Z-Windows-x64.zip` are produced. If `ISCC.exe` is missing, explicitly note installer compilation as skipped locally (CI tests it with `-RequireInstaller`).

## Tag & Publish (Never Upload Release Assets Manually)
```powershell
git tag vX.Y.Z
git push origin vX.Y.Z
```
Confirm `.github/workflows/build-and-release.yml` succeeds:
- Runs architecture suite AND `-- --user-audit` on the throwaway runner.
- Publishes `PilgrimCleanerSetup.exe`, `PilgrimCleaner-vX.Y.Z-Windows-x64.zip`, and `SHA256SUMS.txt`.
- Uploads the ready-to-submit `winget-manifests-X.Y.Z` artifact.

## Update `microsoft/winget-pkgs`
1. Download the `winget-manifests-X.Y.Z` artifact from the workflow run (or use `wingetcreate update PilgrimSoftware.PilgrimCleaner --version X.Y.Z --urls https://github.com/Inectha/Pilgrim-Cleaner/releases/download/vX.Y.Z/PilgrimCleanerSetup.exe --submit`).
2. Verify manifest schema validation passes and confirm `winget-pkgs` PR checks turn green.
3. Wait for merge, then verify with `winget show PilgrimSoftware.PilgrimCleaner` (read-only).

## Post-Release Sync (Hand off to `github-product-specialist` & `docs-manual-writer`)
- Update version label/download links on `docs/index.html` (and `README.md` if any static text changed).
- Verify in-app `UpdateService` detects the new GitHub Release and matches `SHA256SUMS.txt`.
