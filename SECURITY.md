# Security Policy — Pilgrim Cleaner

## Supported Versions

| Version | Supported | Notes |
| ------- | --------- | ----- |
| `1.2.x` | :white_check_mark: | Current .NET 10 release line (`SafeFileOps` + Inno Setup machine-wide installer) |
| `< 1.2.0` | :x: | End of life (`1.1.x` targeted EOL .NET 8 and predates `SafeFileOps` and Inno Setup) |

---

## Security Principles

Pilgrim Cleaner is designed to minimize the risks traditionally associated with system maintenance utilities:

- **Non-Destructive Operations:** Prioritizes system stability over aggressive cleanup numbers — zero registry cleaning, zero artificial RAM flushing (`EmptyWorkingSet`), and a mandatory 24-hour age buffer for temp files.
- **Safe File Handling & Process Execution:** Core cleanup modules use `Interop/SafeFileOps` to refuse untrusted junctions/symlinks and verify real target paths before deleting. External Windows utilities are launched using full system paths from `Interop/SystemTools`, and scripted parameters are passed via Base64 `-EncodedCommand`.
- **Elevation Transparency:** Standard user mode works without permanent elevation; operations requiring administrator privileges request explicit elevation or skip gracefully. Machine-wide installation under `C:\Program Files\Pilgrim Cleaner` protects binaries from standard-user tampering.
- **Zero Third-Party Driver Downloads:** Driver Health queries native Microsoft Windows Update infrastructure (`WUApiLib`) exclusively.
- **Transparent Verified Updates:** The desktop GUI performs one read-only release check against `api.github.com` on startup and verifies `PilgrimCleanerSetup.exe` against `SHA256SUMS.txt` before execution. No user telemetry or analytics are collected.

---

## Code Signing Policy

This policy applies to official binaries built and distributed by **Pilgrim Software** for **Pilgrim Cleaner** (`https://github.com/Inectha/Pilgrim-Cleaner`):

- **Signed Artifacts:** Only official release installers (`PilgrimCleanerSetup.exe`) and first-party release executables built exclusively from tagged commits (`vX.Y.Z`) on GitHub Actions may be submitted for code signing. No third-party binaries or locally compiled developer builds are ever signed.
- **License & Software Integrity:** Pilgrim Cleaner is 100% open source under **GPL-3.0-or-later** with zero proprietary components, zero malware, zero adware, and zero potentially unwanted programs (PUPs).
- **Build Provenance & Integrity:** Every release is compiled cleanly in a public GitHub Actions runner (`.github/workflows/build-and-release.yml`), accompanied by `SHA256SUMS.txt`, a **CycloneDX 1.7 JSON SBOM** (`PilgrimCleaner-v<version>-sbom.cdx.json`), and GitHub **SLSA Build Provenance** attestations (`actions/attest`).
- **Approvers & Access Control:** Repository administration, release tagging, and code-signing approval roles are restricted to project maintainers protected by mandatory **Multi-Factor Authentication (MFA)** on GitHub (and SignPath once enrolled).
- **Free Code Signing:** Pending approval by the **SignPath Foundation** open-source program, official Windows releases will be signed via SignPath's Hardware Security Module (HSM) directly from the automated GitHub Actions release pipeline.

---

## Reporting a Vulnerability

If you discover a security vulnerability in Pilgrim Cleaner:

1. **Please do NOT open a public GitHub issue or pull request.**
2. Open a **Private Vulnerability Report** directly on GitHub under **Security → Advisories → New draft security advisory**.
3. Include a clear description of the issue, affected version, privilege context (standard user, Administrator, or `SYSTEM`), and reproduction steps.
4. We aim to acknowledge receipt within 48 hours and coordinate a private fix and release.
