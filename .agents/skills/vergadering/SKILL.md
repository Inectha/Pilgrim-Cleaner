---
name: vergadering
description: >-
  Voer het gestructureerde 6-fasen Pilgrim Cleaner Team vergaderprotocol
  (/vergadering) uit voor ontwerp-, architectuur-, security-, roadmap- of
  post-release vergaderingen met parallelle read-only specialist-grills,
  Safety & Concept-Toets, een verplichte open rondvraag over alle
  niet-bevraagde disciplines (alle 11 Pilgrim-specialisten),
  conflictbeslechting, Scope-Guard, formele besluitenmatrix en borging in
  .agents/ROADMAP.md, .agents/LESSONS.md en .agents/meetings/.
---

# Pilgrim Cleaner Team — Formeel Vergaderprotocol (`/vergadering`)

Activeer dit runbook zodra de gebruiker `/vergadering` noemt of een formele teamvergadering, architectuur-grill, security-beraad of post-release review inlast.

> [!IMPORTANT]
> **Hard anti-nep-consensus principe:** Claim **nooit** dat "alle specialisten het eens zijn" of "unaniem akkoord" voordat **alle 11 specialisten** (inclusief de verplichte open rondvraag in Fase 3) daadwerkelijk zijn bevraagd en hun antwoorden zijn verwerkt.

---

## Fase 1 — Opening, Context & Agenda-Intake (`pilgrim-lead` + `product-strategist`)
1. Stel vast:
   - **Doel** van de vergadering (bijv. architectuurkeuze, `MainWindow.xaml` modularisatie, roadmap-herijking, post-release grill, release go/no-go, GitHub product-page herinrichting).
   - **Scope:** het volledige **Pilgrim Cleaner 11-Team** (of een expliciet door de gebruiker afgebakende deelscope voor Fase 2 — Fase 3 dekt altijd alle overige disciplines af).
   - **Agenda:** maximaal `3–5` scherpe agendapunten met duidelijke vraagstelling per punt.
2. Lees **read-only** de actuele canonieke bronnen:
   - `AGENTS.md` (het canonieke safety- & engineering-kompas waarop alle 11 specialisten geënt zijn)
   - `Directory.Build.props`, `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md` en `README.md`
   - Bij UI/branding/product-page agenda's: `App.xaml`, `docs/index.html` en `docs/styles.css`
   - Eventuele eerdere `.agents/ROADMAP.md` en `.agents/LESSONS.md` (indien aanwezig)
3. Controleer lopende achtergrondtaken (`dotnet build`, tests, workflows): **verstoor ze nooit** en verbied destructieve of systeemwijzigende commando's in subagents (nooit `-- --user-audit` of live `pilgrim clean`).

---

## Fase 2 — Parallelle Specialist-Grill (Strict Read-Only)
1. Roep de **primaire** specialisten voor de agendapunten parallel aan via `invoke_subagent`.
2. Geef elke subagent het expliciete mandaat: *strict read-only, geen bestandswijzigingen, geen destructieve shell-commando's, geen `--user-audit` of live `pilgrim clean`*.
3. Eis een vast, compact antwoordformat (max `250` woorden per specialist):
   - **Risico's & valkuilen:** concrete breekpunten, EoP/TOCTOU-risico's, data-loss-gevaren, UX-fricties, CLI-contractbreuken of Winget/CI-conflicten (met exacte `path:line`).
   - **Oordeel per punt:** strikt `KEEP`, `MODIFY` of `CUT` met 1-zins onderbouwing.
   - **Nieuwe ideeën:** `1–2` hoog-ROI toevoegingen die nog niet op de agenda stonden.

---

## Fase 3 — Verplichte Open Rondvraag (Alle Overige Disciplines)
Roep **alle nog niet bevraagde specialisten** parallel aan voor een korte open rondvraag (*max `120` woorden, direct ter zake, read-only*):

**Volledig Pilgrim Cleaner 11-Team (`.agents/agents/`):**
1. `pilgrim-lead` — Tech Lead, architectuur & coördinatie
2. `product-strategist` — Product Owner & concurrentiestrategie (read-only)
3. `security-auditor` — Windows security, EoP, junction/TOCTOU & supply chain (read-only)
4. `core-engine-dev` — `Interop/`, `Modules/`, `EngineService`, `Duplicates`, `SpaceLens`, `Privacy`
5. `windows-systems-dev` — `AppManager`, `DriverHealth`, `Startup`, `Telemetry`, `Scheduler`, `UpdateService`, `EventLog`
6. `wpf-ui-designer` — `App.xaml`, `MainWindow.xaml`, `Controls/`, `Converters/`, `ViewModels/`, `Assets/`
7. `sysadmin-cli-dev` — `cli/PilgrimCli.csproj`, `cli/Program.cs`, `cli/TerminalManual.cs`, RMM/`SYSTEM`
8. `qa-test-engineer` — `Tests/PilgrimCleaner.Tests.csproj`, `Tests/Program.cs`, attack/regressietests
9. `release-winget-devops` — `Directory.Build.props`, `build-release.ps1`, `installer/PilgrimCleaner.iss`, `.github/workflows/`, `winget/`
10. `github-product-specialist` — `docs/` (GitHub Pages product site), `README.md`, screenshots, SEO/Winget CTA, `.github/` templates
11. `docs-manual-writer` — `Services/HelpService.cs`, `cli/TerminalManual.cs`, `INSTALL.md`, `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`, `AGENTS.md`

Vraag iedere nog niet bevraagde discipline expliciet:
*"Welke blinde vlek, ontbrekende kwaliteitspoort, afhankelijkheid of kans missen we nog?"*

---

## Fase 4 — Synthese, Conflictbeslechting & Scope-Guard (`pilgrim-lead` + `security-auditor` + `product-strategist`)
1. Verzamel alle outputs uit Fase 2 en Fase 3 pas **nadat** iedere uitgenodigde subagent gereageerd heeft.
2. Voer een expliciete **Safety & Concept-Toets** uit (toets aan `AGENTS.md` en `CONTRIBUTING.md`):
   - Botst een voorstel met veilige verwijdering (`SafeFileOps` / `CleanerModuleBase`), `SendToRecycleBin`, untrusted-registry-regels (`HKCU` nooit elevated), `SystemTools` absolute paden / `-EncodedCommand`, de 24-uurs buffer, *geen registry cleaners*, *geen RAM-hacks (`EmptyWorkingSet`)*, *zero telemetry*, of het Material 3 Cobalt-ontwerpsysteem?
   - Zo ja: direct aanpassen (`MODIFY`) of schrappen (`CUT`).
3. Benoem expliciete meningsverschillen of trade-offs (bijv. snelheid vs. TOCTOU-veiligheid, feature-rijkdom vs. `MainWindow.xaml`-eenvoud, automatisering vs. least-privilege secrets in GitHub Actions) en hak de knoop door met duidelijke onderbouwing.
4. Stel een harde **Scope-Guard** op:
   - Welke ideeën worden bewust **geschrapt (`CUT`)**?
   - Welke ideeën schuiven naar een latere release/mijlpaal?

---

## Fase 5 — Formele Notulen & Besluitenlijst
Presenteer aan de gebruiker één helder, scanbaar overzicht in het Nederlands:
1. **Besluitenmatrix:** `| Onderwerp | Besluit (KEEP/MODIFY/CUT) | Eigenaar | Mijlpaal | Verificatiepoort |`
2. **Oogst uit de Open Rondvraag:** concrete toevoegingen per discipline (geen vage instemming).
3. **Scope-Guard & Open Trade-offs:** expliciete grenzen en eventuele koerskeuzes voor de gebruiker.
4. **Autonome Technische Besluitvorming:** Elke nieuwe feature of grote architectuurwijziging loopt eerst via `/vergadering` (sla security, CLI, QA, release/Winget of GitHub nooit eenzijdig over). Technische, architecturale, UX- en documentatiekeuzes binnen de vergadering worden vervolgens **direct en autonoom door het team beslist** (`pilgrim-lead` + specialisten) — val de gebruiker niet lastig met kleine technische goedkeuringsvragen. Vraag **uitsluitend** expliciet akkoord vóór onomkeerbare externe acties (`git push`, publieke GitHub-tags/releases, PR's naar `microsoft/winget-pkgs`, betaalde diensten), of een koerswijziging op de productvisie/veiligheidsregels.

---

## Fase 6 — Borging & Archivering
Direct aansluitend bij het sluiten van de vergadering (bewaar interne notulen bewust onder `.agents/` en **niet** onder `docs/`, omdat `docs/` publiek op GitHub Pages staat):
1. Werk `.agents/ROADMAP.md` (`- [x]` / `- [ ]`) bij (maak aan als die nog niet bestaat) en synchroniseer `AGENTS.md` alleen als echte projectregels wijzigen (houd `CLAUDE.md` als `@AGENTS.md`-pointer).
2. Leg maximaal `1–2` scherpe, herbruikbare anti-pattern lessen vast in `.agents/LESSONS.md` (voorkom prompt-bloat).
3. Archiveer de volledige notulen als `.agents/meetings/YYYY-MM-DD_<onderwerp>.md`.
