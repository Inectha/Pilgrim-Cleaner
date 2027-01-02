# Pilgrim Cleaner — Antigravity Agent Team

Dit document beschrijft het volledig ingerichte Antigravity-team voor **Pilgrim Cleaner** (`.NET 10` WPF GUI + `pilgrim.exe` Sysadmin CLI, GPL-3.0-or-later, namespace `LuminaCleaner`).

Alle 11 specialisten hebben **execution symmetry** (`mainAgent: true` en `subagent: true`): je kunt ze direct starten vanuit het agent-dropdownmenu of via `agy --agent <naam>`, én `pilgrim-lead` kan ze parallel aansturen als subagents.

---

## 1. Overzicht van de 11 Specialisten (`.agents/agents/`)

| Agent ID | Rol | Rechten | Eigenaarschap / Hoofddomein |
| :--- | :--- | :--- | :--- |
| `pilgrim-lead` | Tech Lead & Team Coordinator | R/W + orchestratie | Architectuur, refactoring-roadmap (`MainWindow.xaml`, `cli/Program.cs`, `Tests/Program.cs`), coördinatie & PR-kwaliteit |
| `product-strategist` | Product Owner & Strategie | **Read-only** | Roadmap, concurrentiebenchmark, balans thuisgebruiker vs. enterprise/RMM, Winget-adoptie |
| `security-auditor` | Windows Security & Red-Team | **Read-only** | Onafhankelijke audit op Admin/`SYSTEM` EoP, NTFS-junctions/TOCTOU, `HKCU`-trust, `-EncodedCommand`, `UpdateService`, installer |
| `core-engine-dev` | Core Engine & Win32 Interop | R/W | `Interop/`, `Modules/*`, `EngineService`, `UserProfileResolver`, `DuplicatesService`, `SpaceLensService`, `PrivacyService` |
| `windows-systems-dev` | Windows Systems & Updater | R/W | `AppManagerService`, `DriverHealthService`, `StartupService`, `SystemTelemetryService`, `SchedulerService`, `UpdateService`, `EventLogService` |
| `wpf-ui-designer` | WPF UI/UX & Material 3 Cobalt | R/W | `App.xaml`, `MainWindow.xaml`, `Controls/`, `Converters/`, `ViewModels/`, `Assets/` |
| `sysadmin-cli-dev` | Sysadmin CLI & Enterprise RMM | R/W | `cli/PilgrimCli.csproj`, `cli/Program.cs`, `cli/TerminalManual.cs`, profiles, `--json`, `--event-log`, `--dry-run` |
| `qa-test-engineer` | QA & Security Regression | R/W | `Tests/PilgrimCleaner.Tests.csproj`, `Tests/Program.cs`, aanvals- en regressietests, temp-only isolatie |
| `release-winget-devops` | Release, CI/CD & Winget | R/W | `Directory.Build.props`, `AppInfo.cs`, `build-release.ps1`, `installer/PilgrimCleaner.iss`, `.github/workflows/`, `winget/*.yaml` |
| `github-product-specialist` | GitHub Presence & Product Page | R/W | `docs/` (GitHub Pages product site), `README.md`, screenshots, SEO/OpenGraph, Winget CTA, `.github/` issue/PR-templates |
| `docs-manual-writer` | Technical Writer & Manuals | R/W | `Services/HelpService.cs`, `cli/TerminalManual.cs`, `INSTALL.md`, `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`, `AGENTS.md` |

> **Winget-status:** `PilgrimSoftware.PilgrimCleaner` (`v1.2.3`) is gemerged in [`microsoft/winget-pkgs#486301`](https://github.com/microsoft/winget-pkgs/pull/486301) (`winget install PilgrimSoftware.PilgrimCleaner`).

---

## 2. Samenwerking & Handoff-stroom

```mermaid
flowchart TD
    User["Gebruiker"] --> Lead["pilgrim-lead (Coordinator)"]
    Lead --> Prod["product-strategist (RO)"]
    Lead --> Core["core-engine-dev"]
    Lead --> Win["windows-systems-dev"]
    Lead --> UI["wpf-ui-designer"]
    Lead --> CLI["sysadmin-cli-dev"]
    Lead --> Rel["release-winget-devops"]
    Lead --> GH["github-product-specialist"]
    Lead --> Docs["docs-manual-writer"]

    Core --> Sec["security-auditor (RO Gate)"]
    Win --> Sec
    CLI --> Sec
    Rel --> Sec

    Core --> QA["qa-test-engineer (Test Gate)"]
    Win --> QA
    UI --> QA
    CLI --> QA
    Sec --> QA

    Rel --> GH
    Rel --> Docs
    UI --> GH
    CLI --> Docs
```

**Vaste kwaliteits- en veiligheidspoorten:**
- Wijzigingen aan verwijdering, elevatie, registry, proces-launches, `UpdateService`, `SchedulerService` of `installer/PilgrimCleaner.iss` → **altijd** review door `security-auditor`.
- Elke bugfix of feature → **altijd** regressie-/aanvalstest via `qa-test-engineer`.
- Elke release of grote architectuur-/featurebeslissing → via `/vergadering` met alle 11 specialisten (inclusief verplichte open rondvraag).

---

## 3. Herbruikbare Skills (`.agents/skills/`)

| Skill | Pad | Doel |
| :--- | :--- | :--- |
| `/vergadering` | `.agents/skills/vergadering/SKILL.md` | 6-fasen teamvergaderprotocol (geënt op Shamata `/vergadering`): specialist-grill, verplichte open rondvraag over alle 11 rollen, Safety & Concept-Toets, Scope-Guard, besluitenmatrix en borging onder `.agents/` |
| `/full-project-audit` | `.agents/skills/full-project-audit/SKILL.md` + `scripts/run_audit.py` | 360° parallelle doorlichting over 10 tracks met `run_workflow`, budgetbeperking en synthese door `pilgrim-lead` |
| `/security-review` | `.agents/skills/security-review/SKILL.md` | Adversarial Windows security-checklist voor Admin/`SYSTEM`-code en PR's |
| `/release-and-winget` | `.agents/skills/release-and-winget/SKILL.md` | Tag-gedreven releaseflow (`vX.Y.Z`), `SHA256SUMS.txt` en `microsoft/winget-pkgs`-updates |
| `/github-product-page` | `.agents/skills/github-product-page/SKILL.md` | Runbook voor GitHub Pages (`docs/`), `README.md`, screenshots, SEO/a11y en community-templates |
| `/safe-build-and-test` | `.agents/skills/safe-build-and-test/SKILL.md` | Standaard builds (0 warnings), veilige testuitvoering en harde verboden |

*(Interne vergadernotulen, `.agents/ROADMAP.md` en `.agents/LESSONS.md` leven bewust onder `.agents/` in plaats van `docs/`, zodat ze niet publiek op GitHub Pages verschijnen.)*

---

## 4. Scoped Rules (`.agents/rules/`)

| Regelbestand | Globs | Beschermt |
| :--- | :--- | :--- |
| `security-and-interop.md` | `**/Interop/**/*.cs, **/Modules/**/*.cs, **/Services/**/*.cs` | `SafeFileOps`, `SystemTools`, `-EncodedCommand`, 24u-buffer, geen registry/RAM-hacks |
| `wpf-material3-ui.md` | `**/App.xaml, **/MainWindow.xaml, **/Controls/**/*.cs, **/Converters/**/*.cs, **/ViewModels/**/*.cs` | Material 3 Cobalt + Acrylic palet, MVVM, thread safety, `AppInfo.Version` |
| `github-and-release.md` | `**/docs/**/*, **/.github/**/*, **/winget/**/*, **/installer/**/*, **/README.md, **/CHANGELOG.md, **/Directory.Build.props, **/build-release.ps1` | Single-source versie, `build-release.ps1`, Inno Setup, Winget templates, zero trackers |

---

## 5. Deterministische Safety Hook (`.agents/hooks.json`)

`.agents/hooks/safety-guard.ps1` draait als `PreToolUse`-hook vóór elk `run_command`:
- **DENY:** `-- --user-audit` (past echte Task Scheduler en Startup registry aan — VM/Sandbox only).
- **DENY:** live destructieve `pilgrim`-commando's (`clean`, `uninstall`, `duplicates --recycle`, `privacy --clean/--purge`) zonder `--dry-run`.
- **DENY:** directe `PilgrimCleaner.exe --silent-audit` uitvoering.
- **ASK:** destructieve git-acties (`git push --force/-f`, `git reset --hard`, `git tag -d`, verwijderen van remote tags).
- **ALLOW:** builds, default tests, read-only audits, `--dry-run`, en tekstuele vermeldingen in `git commit` / `Select-String`.

---

## 6. Direct starten

- **Volledige 360°-doorlichting:** activeer `/full-project-audit` (of laat `pilgrim-lead` het script `.agents/skills/full-project-audit/scripts/run_audit.py` via `run_workflow` starten).
- **Formele teamvergadering:** typ `/vergadering` gevolgd door het onderwerp of de agenda.
- **Eén specialist direct openen:** kies de specialist in het Antigravity agent-dropdownmenu of start via CLI:
  ```powershell
  agy --agent security-auditor
  agy --agent github-product-specialist
  ```
