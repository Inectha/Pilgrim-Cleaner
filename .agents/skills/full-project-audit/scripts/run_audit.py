# Pilgrim Cleaner — 360-degree Multi-Agent Audit Workflow
# Executed via Antigravity's `run_workflow` tool.
# Top-level `await` and primitives (`phase`, `parallel`, `agent`, `with_budget`,
# `tokens_used`, `log`, `BudgetExceeded`, `args`) are provided by the runtime.

import json

TRACKS = {
    "security": {
        "agent": "security-auditor",
        "role": "Security & Privilege Audit",
        "prompt": (
            "Perform a read-only red-team security audit of Pilgrim Cleaner for elevated Admin and "
            "NT AUTHORITY\\SYSTEM execution. Inspect Interop/SafeFileOps.cs, Interop/NativeMethods.cs, "
            "Interop/SystemTools.cs, Modules/CleanerModuleBase.cs, Services/AppManagerService.cs, "
            "Services/DriverHealthService.cs, Services/SchedulerService.cs, Services/UpdateService.cs, "
            "Services/UserProfileResolver.cs, cli/Program.cs, installer/PilgrimCleaner.iss, and "
            ".github/workflows/*.yml. Never modify files or run destructive commands. "
            "Return structured findings with exact file:line citations."
        ),
    },
    "core-engine": {
        "agent": "core-engine-dev",
        "role": "Core Engine & Interop Audit",
        "prompt": (
            "Perform a read-only audit of Interop/, Modules/, Services/EngineService.cs, "
            "Services/DuplicatesService.cs, Services/SpaceLensService.cs, Services/PrivacyService.cs, "
            "and Services/UserProfileResolver.cs. Check SafeEnumerateFiles/SafeDeleteFile compliance, "
            "24h AgeSafetyBuffer, browser cache non-destructiveness, duplicate overlap safety, "
            "SendToRecycleBin usage, --dry-run purity, empty catch blocks, and refactoring candidates. "
            "Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "windows-systems": {
        "agent": "windows-systems-dev",
        "role": "Windows Systems & Updater Audit",
        "prompt": (
            "Perform a read-only audit of Services/AppManagerService.cs, DriverHealthService.cs, "
            "StartupService.cs, SystemTelemetryService.cs, SchedulerService.cs, UpdateService.cs, "
            "and EventLogService.cs. Check HKCU elevation safety, leftover spoofing checks, WUApiLib-only "
            "driver updates, StartupApproved reversibility, honest memory telemetry (no EmptyWorkingSet), "
            "Base64 -EncodedCommand usage, UpdateService URL/SHA256 verification, and error handling. "
            "Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "wpf-ui": {
        "agent": "wpf-ui-designer",
        "role": "WPF UI & Material 3 Audit",
        "prompt": (
            "Perform a read-only audit of App.xaml, MainWindow.xaml, MainWindow.xaml.cs, Controls/, "
            "Converters/, ViewModels/, and Assets/. Evaluate MainWindow.xaml modularization (~258 KB), "
            "Material 3 Cobalt + Acrylic consistency (flag any legacy #00E5FF/#00FF9D), hardcoded versions "
            "instead of AppInfo.Version, MVVM/thread-safety, virtualization, accessibility, and destructive "
            "action confirmation UX. Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "sysadmin-cli": {
        "agent": "sysadmin-cli-dev",
        "role": "Sysadmin CLI & RMM Audit",
        "prompt": (
            "Perform a read-only audit of cli/PilgrimCli.csproj, cli/Program.cs, and cli/TerminalManual.cs. "
            "Evaluate modularization of cli/Program.cs (~55 KB), --force/--dry-run safety on destructive "
            "commands, --json schema cleanliness for ConvertFrom-Json, --event-log consistency (IDs 1000-1003), "
            "headless SYSTEM safety, profiles (server-safe, rds, workstation), and exit codes. "
            "Do not edit files or run destructive CLI commands. Return structured findings with file:line citations."
        ),
    },
    "qa-tests": {
        "agent": "qa-test-engineer",
        "role": "QA & Test Coverage Audit",
        "prompt": (
            "Perform a read-only audit of Tests/PilgrimCleaner.Tests.csproj and Tests/Program.cs. "
            "Check coverage gaps against security-sensitive paths (SafeFileOps, AppManagerService, "
            "UpdateService, DriverHealthService, SchedulerService, CLI flags, duplicates, Recycle Bin), "
            "temp-path isolation + finally cleanup, CI elevated-run resilience, flaky risks, and "
            "modularization options that preserve the RunTest harness contract. Do NOT run --user-audit. "
            "Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "release-winget": {
        "agent": "release-winget-devops",
        "role": "Release, CI & Winget Audit",
        "prompt": (
            "Perform a read-only audit of Directory.Build.props, AppInfo.cs, build-release.ps1, "
            "installer/PilgrimCleaner.iss, .github/workflows/ci.yml, .github/workflows/build-and-release.yml, "
            "and winget/*.yaml. Note PilgrimSoftware.PilgrimCleaner v1.2.3 is already merged in "
            "microsoft/winget-pkgs (#486301). Check stale template values, GitHub Action versions/permissions, "
            "Inno Setup safety, SHA256SUMS flow, and opportunities to automate Winget PRs on release tags. "
            "Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "github-product": {
        "agent": "github-product-specialist",
        "role": "GitHub & Product Page Audit",
        "prompt": (
            "Perform a read-only audit of docs/index.html, docs/styles.css, docs/.nojekyll, docs/screenshots/, "
            "README.md, and .github/ ISSUE/PR templates. Note microsoft/winget-pkgs#486301 (v1.2.3) is MERGED. "
            "Check stale 'initial submission PR' wording, legacy #00E5FF/#00FF9D vs Material 3 Cobalt branding, "
            "hardcoded versions, broken links/images, SEO/OpenGraph tags, accessibility, mobile layout, and "
            "zero-tracker compliance. Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "docs-manual": {
        "agent": "docs-manual-writer",
        "role": "Docs & Manual Drift Audit",
        "prompt": (
            "Perform a read-only documentation-vs-code drift audit across Services/HelpService.cs, "
            "cli/TerminalManual.cs, INSTALL.md, CHANGELOG.md, CONTRIBUTING.md, SECURITY.md, AGENTS.md, "
            "and CLAUDE.md. Flag outdated palette references, stale Winget/installer instructions, mismatched "
            "CLI flags/exit codes, version inconsistencies, and safety manifesto gaps. "
            "Do not edit files. Return structured findings with exact file:line citations."
        ),
    },
    "product-strategy": {
        "agent": "product-strategist",
        "role": "Product & Roadmap Strategy",
        "prompt": (
            "Perform a read-only product and competitive review of Pilgrim Cleaner for both everyday "
            "Windows 10/11 users and enterprise Windows Server / RMM sysadmins. Ground every insight in "
            "the actual codebase (README.md, CHANGELOG.md, Modules/, Services/, cli/Program.cs, docs/index.html). "
            "Never suggest registry cleaners, RAM hacks, telemetry, or weakening the 24h buffer. "
            "Return prioritized gaps, quick wins, and Won't-Do boundaries."
        ),
    },
}

FINDING_ITEM_SCHEMA = {
    "type": "object",
    "properties": {
        "severity": {"type": "string", "enum": ["CRITICAL", "HIGH", "MEDIUM", "LOW", "INFO"]},
        "location": {"type": "string"},
        "title": {"type": "string"},
        "evidence": {"type": "string"},
        "recommendation": {"type": "string"},
    },
    "required": ["severity", "location", "title", "evidence", "recommendation"],
}

TRACK_SCHEMA = {
    "type": "object",
    "properties": {
        "area": {"type": "string"},
        "health_score_1_to_10": {"type": "integer"},
        "critical_findings": {"type": "array", "items": FINDING_ITEM_SCHEMA},
        "improvements": {"type": "array", "items": FINDING_ITEM_SCHEMA},
        "quick_wins": {"type": "array", "items": {"type": "string"}},
        "files_inspected": {"type": "array", "items": {"type": "string"}},
        "not_inspected": {"type": "array", "items": {"type": "string"}},
    },
    "required": [
        "area",
        "health_score_1_to_10",
        "critical_findings",
        "improvements",
        "quick_wins",
        "files_inspected",
        "not_inspected",
    ],
}

SYNTHESIS_SCHEMA = {
    "type": "object",
    "properties": {
        "executive_summary": {"type": "string"},
        "overall_health_score_1_to_10": {"type": "integer"},
        "markdown_report": {"type": "string"},
    },
    "required": ["executive_summary", "overall_health_score_1_to_10", "markdown_report"],
}

cfg = args if isinstance(args, dict) else {}
requested_tracks = cfg.get("tracks") or list(TRACKS.keys())
selected = [t for t in requested_tracks if t in TRACKS]
if not selected:
    raise ValueError(f"No valid tracks selected. Valid keys: {list(TRACKS.keys())}")

model_choice = cfg.get("model", "inherit")
max_tokens = int(cfg.get("max_tokens", 2500000))
max_seconds = int(cfg.get("max_seconds", 900))


async def run_all_tracks(scope):
    phase("Phase 1: Parallel Domain Audits")
    log(f"Starting {len(selected)} audit tracks: {', '.join(selected)}")
    results = await parallel(
        selected,
        lambda tid: agent(
            TRACKS[tid]["prompt"],
            schema=TRACK_SCHEMA,
            role=TRACKS[tid]["role"],
            type_name=TRACKS[tid]["agent"],
            workspace="inherit",
            model=model_choice,
        ),
    )

    phase("Phase 2: Cross-Check & Prioritized Roadmap")
    payload = json.dumps(
        [{"track": tid, "result": res} for tid, res in zip(selected, results)],
        indent=2,
    )
    synthesis = await agent(
        (
            "Deduplicate, cross-check, and synthesize these Pilgrim Cleaner specialist audit reports "
            "into a single actionable executive Markdown report. Order priorities strictly as "
            "P0 Critical Security -> P1 Correctness & Architecture -> P2 UX / CLI / DevOps / GitHub -> "
            "P3 Docs & Polish. Include a concise scorecard table (track, score/10, finding counts), "
            "exact file:line citations, owner agent per item, cross-team dependencies (e.g., security "
            "fix + QA attack test + docs update), and a clear 'Not Inspected' section.\n\n"
            f"RAW AUDIT RESULTS:\n{payload}"
        ),
        schema=SYNTHESIS_SCHEMA,
        role="Audit Synthesis & Roadmap",
        type_name="pilgrim-lead",
        workspace="inherit",
        model=model_choice,
    )
    log("Scope tokens used:", tokens_used(scope)["total_tokens"])
    return synthesis


try:
    final_report = await with_budget(
        run_all_tracks,
        max_tokens=max_tokens,
        max_agents=len(selected) + 1,
        max_seconds=max_seconds,
    )
except BudgetExceeded as e:
    log(f"Audit stopped by budget limit: {e}")
    raise

phase("Phase 3: Report Output")
usage = tokens_used()
log(f"Total workflow tokens: {usage['total_tokens']}")
log(f"Overall health score: {final_report['overall_health_score_1_to_10']}/10")
print(final_report["markdown_report"])
