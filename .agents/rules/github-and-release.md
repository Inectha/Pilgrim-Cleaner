---
trigger: glob
globs: "**/docs/**/*, **/.github/**/*, **/winget/**/*, **/installer/**/*, **/README.md, **/CHANGELOG.md, **/Directory.Build.props, **/build-release.ps1"
description: Versioning, packaging, Inno Setup, GitHub Actions, Winget, and product-page consistency rules for Pilgrim Cleaner.
---

# Pilgrim Cleaner — GitHub, Release & Winget Rules

- **Single version source:** Keep the version only in `Directory.Build.props` (overridden by `vX.Y.Z` tags in release builds). Never hardcode release versions in workflows, scripts, or templates.
- **Single packager:** Put packaging changes in `build-release.ps1`, not duplicated inside workflow YAML. Releases happen only by pushing a `vX.Y.Z` tag.
- **Installer invariants:** Keep `installer/PilgrimCleaner.iss` machine-wide (`C:\Program Files\Pilgrim Cleaner`) and framework-dependent on the `.NET 10 Desktop Runtime (x64)` unless approved via issue first.
- **Winget templates:** `PilgrimSoftware.PilgrimCleaner` is live on Winget (`microsoft/winget-pkgs#486301`). Never edit `InstallerSha256` in `winget/*.yaml` by hand; the release workflow injects version, URL, and hash.
- **Verify GitHub Actions:** Never invent action names, inputs, or versions — verify they exist first. Keep `permissions: contents: read` at workflow level and `persist-credentials: false` on checkout.
- **Product page & README truthfulness:** Every feature, safety guarantee, CLI snippet, screenshot, and Winget instruction on `docs/index.html` and `README.md` must match actual repo behavior, use Material 3 Cobalt branding, and include zero tracking/analytics scripts.
