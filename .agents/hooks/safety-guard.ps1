# Pilgrim Cleaner - Antigravity PreToolUse Safety Guardrail
# Copyright (C) 2026 Pilgrim Software
#
# Enforces AGENTS.md hard bans deterministically before `run_command` executes:
#   - DENY: `--user-audit` (registers a real scheduled task and toggles a real startup entry)
#   - DENY: live destructive `pilgrim` CLI runs (`clean`, `uninstall`, `duplicates --recycle`,
#           `privacy --clean|--purge`) without `--dry-run`
#   - DENY: direct `PilgrimCleaner.exe --silent-audit` execution
#   - ASK:  destructive git operations (`push --force/-f`, `reset --hard`, `tag -d`, deleting remote tags)
#   - ALLOW: read-only commands, builds, default tests, `--dry-run`, and non-invocation mentions
#
# Contract: reads camelCase JSON on stdin, emits strictly camelCase JSON on stdout, exits 0.

$ErrorActionPreference = "Stop"

function Write-Decision {
    param(
        [Parameter(Mandatory = $true)][string]$Decision,
        [string]$Reason = ""
    )
    if ($Reason) {
        $obj = [ordered]@{
            decision = $Decision
            reason   = $Reason
        }
    } else {
        $obj = [ordered]@{
            decision = $Decision
        }
    }
    [Console]::Out.WriteLine(($obj | ConvertTo-Json -Compress))
    exit 0
}

try {
    $raw = [Console]::In.ReadToEnd()
    if ([string]::IsNullOrWhiteSpace($raw)) {
        Write-Decision -Decision "allow"
    }
    $payload = $raw | ConvertFrom-Json
} catch {
    # Fail open on malformed hook stdin so broken input never deadlocks the agent loop.
    Write-Decision -Decision "allow"
}

$cmd = ""
if ($null -ne $payload -and $null -ne $payload.toolCall -and $null -ne $payload.toolCall.args) {
    $cmd = [string]$payload.toolCall.args.CommandLine
}
if ([string]::IsNullOrWhiteSpace($cmd)) {
    Write-Decision -Decision "allow"
}

# Normalize quotes only for checking actual command segments while avoiding false positives
# inside commit messages, grep/Select-String patterns, echo/Write-Host, or file reads.
$segments = $cmd -split '(?:;|\r?\n|\|)'

foreach ($rawSeg in $segments) {
    $seg = $rawSeg.Trim()
    if (-not $seg) { continue }

    # Ignore pure text/search/read commands so mentioning banned flags in docs or commits passes.
    if ($seg -match '^(?:git\s+(?:commit|log|show|diff|grep)|Select-String|Get-Content|Write-Host|Write-Output|echo)\b') {
        continue
    }

    # 1. Hard ban: --user-audit mutates real Task Scheduler and Startup registry entries.
    if ($seg -match '(?i)(?:dotnet(?:\.cmd|\.exe)?|PilgrimCleaner\.Tests(?:\.exe)?)\b.*--user-audit\b' -or
        $seg -match '(?i)(?:^|\s)--\s+--user-audit\b') {
        Write-Decision -Decision "deny" -Reason "Blocked by AGENTS.md: never run --user-audit on a real machine (registers a real scheduled task and toggles a real startup entry). Use a VM or Windows Sandbox."
    }

    # 2. Hard ban: launching PilgrimCleaner.exe --silent-audit directly.
    if ($seg -match '(?i)(?:^|[\\/\s"&])PilgrimCleaner\.exe["'']?\s+.*--silent-audit\b') {
        Write-Decision -Decision "deny" -Reason "Blocked by AGENTS.md: do not trigger PilgrimCleaner.exe --silent-audit directly on the host machine."
    }

    # 3. Hard ban: live destructive `pilgrim` CLI subcommands without `--dry-run`.
    $isPilgrimInvocation = $seg -match '(?i)^(?:&\s*)?["'']?(?:[^"'']*[\\/])?pilgrim(?:\.exe)?["'']?(?:\s|$)' -or
                           $seg -match '(?i)^(?:&\s*)?(?:[^"'']*[\\/])?dotnet(?:\.cmd|\.exe)?["'']?\s+run\b.*PilgrimCli\.csproj\b.*--\s+'
    if ($isPilgrimInvocation) {
        $hasDryRun = $seg -match '(?i)(?:^|\s)--dry-run(?:\s|$)'
        if (-not $hasDryRun) {
            if ($seg -match '(?i)\b(?:clean|uninstall)\b') {
                Write-Decision -Decision "deny" -Reason "Blocked by AGENTS.md: never run live pilgrim clean or uninstall on the developer machine. Use 'pilgrim audit' or add '--dry-run'."
            }
            if ($seg -match '(?i)\bduplicates\b' -and $seg -match '(?i)(?:^|\s)--recycle(?:\s|$)') {
                Write-Decision -Decision "deny" -Reason "Blocked by AGENTS.md: never run live 'pilgrim duplicates --recycle' on the developer machine. Add '--dry-run'."
            }
            if ($seg -match '(?i)\bprivacy\b' -and $seg -match '(?i)(?:^|\s)--(?:clean|purge)(?:\s|$)') {
                Write-Decision -Decision "deny" -Reason "Blocked by AGENTS.md: never run live 'pilgrim privacy --clean/--purge' on the developer machine. Add '--dry-run'."
            }
        }
    }

    # 4. Ask confirmation: destructive git history or tag operations.
    if ($seg -match '(?i)^git\s+push\b.*(?:--force(?:-with-lease)?(?:\s|$)|\s-f(?:\s|$)|:refs/tags/)') {
        Write-Decision -Decision "ask" -Reason "Confirm destructive git push operation (--force / remote tag deletion)."
    }
    if ($seg -match '(?i)^git\s+reset\s+--hard\b') {
        Write-Decision -Decision "ask" -Reason "Confirm destructive 'git reset --hard' command."
    }
    if ($seg -match '(?i)^git\s+tag\s+(?:-d|--delete)\b') {
        Write-Decision -Decision "ask" -Reason "Confirm git tag deletion."
    }
}

Write-Decision -Decision "allow"
