# SignPath Foundation OSS — Kant-en-klare Aanvraagtekst

Gebruik deze waarden om de aanvraag zelf in te dienen op **https://signpath.org** (handmatig vereist i.v.m. persoonsgegevens, juridische voorwaarden en MFA).

> **Tip voor timing:** Dien in zodra **Fase A** (inclusief `SECURITY.md#code-signing-policy`, de bijgewerkte Cobalt productpagina en SLSA Build Provenance) live staat op `main` — en idealiter nadat `v1.2.4` + extra community-tractie (stars, AlternativeTo-reviews, Winget-downloads) erbij staan.

---

## Formuliervelden

| Veld | Waarde |
| :--- | :--- |
| **Project Name** | `Pilgrim Cleaner` |
| **Organization / Maintainer** | `Pilgrim Software` (`Inectha`) |
| **Public Repository URL** | `https://github.com/Inectha/Pilgrim-Cleaner` |
| **Website / Download Page URL** | `https://inectha.github.io/Pilgrim-Cleaner/` |
| **Code Signing Policy URL** | `https://github.com/Inectha/Pilgrim-Cleaner/blob/main/SECURITY.md#code-signing-policy` |
| **License** | `GPL-3.0-or-later` (OSI-approved, no commercial dual-licensing) |
| **Winget Package ID** | `PilgrimSoftware.PilgrimCleaner` (`https://github.com/microsoft/winget-pkgs/pull/486301`) |
| **CI/CD Platform** | GitHub Actions (`https://github.com/Inectha/Pilgrim-Cleaner/actions`) |
| **Artifacts to Sign** | `PilgrimCleanerSetup.exe` (Inno Setup machine-wide installer) and first-party release binaries built strictly from tagged commits (`vX.Y.Z`) |

---

## Project Description (copy-paste)

> Pilgrim Cleaner is an open-source (GPL-3.0-or-later), non-destructive Windows 10/11 and Windows Server maintenance utility with a companion headless Sysadmin CLI (`pilgrim.exe`), built with C# and .NET 10. It provides transparent disk cleanup with a mandatory 24-hour active-file buffer, application management, official Microsoft Windows Update API (`WUApiLib`) driver auditing, duplicate detection, and RMM/Intune automation — with zero telemetry, zero ads, zero registry cleaners, and zero RAM flushing hacks. Pilgrim Cleaner is distributed live via Microsoft Winget (`PilgrimSoftware.PilgrimCleaner`) and GitHub Releases.

## Build Provenance & Security Practices (copy-paste)

> All official releases are built cleanly on public GitHub Actions runners (`.github/workflows/build-and-release.yml`) exclusively from semantic version tags (`vX.Y.Z`), with SHA-pinned Actions, isolated job permissions (`contents: read` for build, `contents: write` for release publication), automated architecture and security regression tests, `SHA256SUMS.txt` checksums, and GitHub SLSA Build Provenance attestations (`actions/attest`). Maintainer access is protected by MFA, and our Code Signing Policy is published at `https://github.com/Inectha/Pilgrim-Cleaner/blob/main/SECURITY.md#code-signing-policy`.

## Na goedkeuring (handmatige vervolgstappen)
1. Voeg SignPath-signingstap toe in `.github/workflows/build-and-release.yml` **vóór** `SHA256SUMS.txt` en Winget-hashberekening.
2. Schakel `WinVerifyTrust`-certificaatcheck in `UpdateService` in (`v2.0.0` of eerder in `v1.3.x`).
3. Deel `v1.3.0 + SignPath` breed op Reddit/HN/AlternativeTo zodra SmartScreen-waarschuwingen weg zijn.
