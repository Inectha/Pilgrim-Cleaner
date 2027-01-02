---
name: full-project-audit
description: Runs a complete 360-degree multi-agent audit of Pilgrim Cleaner across all specialist roles (security, core engine, Windows systems, WPF UI, Sysadmin CLI, QA, release/Winget, GitHub product page, docs, and product strategy). Use when the user asks for a full project review, doorlichting, or pre-release health audit.
---

# Full Project Audit (360° Pilgrim Cleaner Review)

Runs every relevant specialist agent in `.agents/agents/` in parallel over Pilgrim Cleaner, then hands the aggregated findings to `pilgrim-lead` to deduplicate, cross-check, and prioritize into a single actionable roadmap (`P0` → `P3`).

## Option A — Automated Multi-Agent Workflow (`run_workflow`)

Execute the programmed workflow script with `run_workflow`:

```text
ScriptPath: c:\Users\arjan\OneDrive\Github\Pilgrim Cleaner\.agents\skills\full-project-audit\scripts\run_audit.py
Description: Pilgrim Cleaner 360-degree multi-agent project audit
```

Optional `Args` JSON:
- `tracks`: subset of track IDs to run (defaults to all 10 tracks: `security`, `core-engine`, `windows-systems`, `wpf-ui`, `sysadmin-cli`, `qa-tests`, `release-winget`, `github-product`, `docs-manual`, `product-strategy`).
- `model`: `"inherit"` (default), `"flash"`, or `"pro"`.
- `max_tokens`: total token cap including cache reads (default `2500000`).
- `max_seconds`: wall-clock timeout in seconds (default `900`).

### Phases
1. **Phase 1 — Parallel Domain Audits:** Each specialist runs with its own isolated context (`type_name` matching `.agents/agents/<id>.md`) and returns structured JSON (`area`, `health_score_1_to_10`, `critical_findings`, `improvements`, `quick_wins`, `files_inspected`, `not_inspected`).
2. **Phase 2 — Synthesis & Roadmap:** `pilgrim-lead` deduplicates findings across tracks, flags cross-team dependencies (e.g., security fixes requiring QA attack tests or docs drift), and outputs a prioritized Markdown report.
3. **Phase 3 — Budget & Output:** Logs total tokens spent via `tokens_used()` and prints the executive report.

## Option B — Targeted Single-Track Audit (`invoke_subagent`)

For a narrower review, invoke just the relevant specialist(s) directly:
- Security only → `security-auditor` (pair with [security-review](../security-review/SKILL.md))
- GitHub / product page only → `github-product-specialist` (pair with [github-product-page](../github-product-page/SKILL.md))
- Release / Winget / CI only → `release-winget-devops` (pair with [release-and-winget](../release-and-winget/SKILL.md))

## Safety Guardrails
- Read-only audit: do NOT modify repository files during the audit phase unless the user explicitly asks to implement fixes.
- NEVER run `Tests/PilgrimCleaner.Tests.csproj -- --user-audit` or live destructive `pilgrim` subcommands.
- Verify findings against exact `file:line` references before presenting them to the user.
