// Lumina Cleaner - Enterprise Windows Disk Cleaner & Optimizer
// Copyright (C) 2026 Pilgrim Software
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Linq;
using LuminaCleaner.Models;

namespace LuminaCleaner.Services;

public class HelpService : IHelpService
{
    private Func<string, string?>? _localizer;
    private List<HelpArticleModel> _articles = [];

    public HelpService() : this(null) { }

    public HelpService(Func<string, string?>? localizer)
    {
        _localizer = localizer;
        RebuildArticles();
    }

    public void SetLocalizer(Func<string, string?>? localizer)
    {
        _localizer = localizer;
        RebuildArticles();
    }

    private string Loc(string key, string fallback)
    {
        string? value = _localizer?.Invoke(key);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private string[] LocKeywords(string key, string[] fallback)
    {
        string? raw = _localizer?.Invoke(key);
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var extra = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return fallback.Concat(extra).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void RebuildArticles()
    {
        _articles = BuildDefaultArticles()
            .Select(a => new HelpArticleModel
            {
                Id = a.Id,
                Title = Loc($"Help_{a.Id}_Title", a.Title),
                Category = Loc($"Help_Cat_{a.CategoryId}", a.Category),
                CategoryId = a.CategoryId,
                Summary = Loc($"Help_{a.Id}_Summary", a.Summary),
                Content = Loc($"Help_{a.Id}_Content", a.Content),
                IconSymbol = a.IconSymbol,
                Keywords = LocKeywords($"Help_{a.Id}_Keywords", a.Keywords),
                NavigationTargetView = a.NavigationTargetView,
                IsSelected = a.IsSelected
            })
            .ToList();
    }

    private static List<HelpArticleModel> BuildDefaultArticles() =>
        [
            new HelpArticleModel
            {
                Id = "getting_started",
                Title = "1. Introduction & Quick Start Guide",
                Category = "Getting Started",
                CategoryId = "getting_started",
                Summary = "An overview of Pilgrim Cleaner, the 3-phase safe maintenance workflow, and core navigation.",
                IconSymbol = "Sparkle24",
                Keywords = ["start", "intro", "introduction", "begin", "dashboard", "scan", "audit", "basics", "workflow", "keyboard", "accessibility", "tab"],
                NavigationTargetView = "Dashboard",
                Content =
@"WELCOME TO PILGRIM CLEANER
Pilgrim Cleaner is a Windows disk optimization and systems utility developed by Pilgrim Software. It combines the visual polish of modern Material 3 Cobalt styling and Windows 11 Acrylic backdrops with safe, transparent maintenance standards.

THE THREE-PHASE ENTERPRISE MAINTENANCE WORKFLOW:
1. Audit & Inspection:
   When you click 'Audit System Storage', Pilgrim Cleaner performs a non-destructive dry-run across all enabled cleaner modules. Every candidate file is identified, categorized, and calculated to the exact byte. Nothing is ever deleted during the audit phase.

2. Review & Fine-Tuning:
   In the 'Storage Modules' view, you can inspect each individual cleaner category. Expandable cards show the exact file path, last modified date, and size of every candidate item. You have complete control to toggle categories or uncheck specific items.

3. Safe Execution:
   Only after your explicit review and confirmation are selected files cleaned. An animated 60 FPS donut gauge and progress bar follow the operation in real time. Once finished, the progress gauge always locks cleanly at 100%.

KEYBOARD NAVIGATION & ACCESSIBILITY:
Use Tab / Shift+Tab to move across sidebar items, cards, and action buttons with high-visibility Ice Blue focus rings. Press Enter or Space to activate buttons, and High Contrast mode automatically switches off Acrylic transparency for maximum readability."
            },

            new HelpArticleModel
            {
                Id = "safety_manifesto",
                Title = "2. The Enterprise Safety Manifesto",
                Category = "Safety & Policies",
                CategoryId = "safety",
                Summary = "Why Pilgrim Cleaner never tampers with the Registry, never flushes RAM, and enforces a 24-hour age buffer.",
                IconSymbol = "ShieldCheckmark24",
                Keywords = ["safety", "manifesto", "registry", "ram", "buffer", "24h", "locked", "resilience", "enterprise", "policies"],
                NavigationTargetView = "About",
                Content =
@"- THE SAFETY FOUNDATION:
Pilgrim Cleaner stands fundamentally apart from shady third-party utilities through immutable, hardcoded guardrails designed to prevent system corruption:

1. Zero Registry Tampering:
   Pilgrim Cleaner NEVER modifies or deletes Windows Registry keys for so-called 'cleaning'. Decades of industry research confirm that registry cleaners offer zero measurable performance benefit while risking irreparable OS corruption.

2. Zero RAM Flushing Hacks:
   Pilgrim Cleaner NEVER forces artificial 'working set dumps' or memory purges. Modern Windows dynamically manages available RAM as a high-speed file cache. Forcibly emptying RAM degrades performance by forcing Windows to reread data from disk.

3. The 24-Hour Safety Buffer:
   Temporary files created or modified within the last 24 hours are STRICTLY PRESERVED. This prevents disruption to active software installers, running background updaters, and active office sessions.

4. Resilient File Handling & Reparse-Point Defense:
   Files currently locked or opened by running applications are gracefully bypassed without halting the audit or cleanup process. All scans and deletions flow through SafeFileOps, refusing user-planted NTFS junctions/symlinks and verifying each file's real handle location before unlinking.

5. Verified In-App Updates & Enterprise Policy:
   In-app updates download exclusively from official Inectha/Pilgrim-Cleaner GitHub Releases over HTTPS with validated redirects, cross-checking the release API SHA-256 digest against SHA256SUMS.txt before holding a read-locked handle to launch the installer. Organizations can enforce update suppression, profiles, module locks, age floors, and exclusions via HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner (never HKCU).

6. Audit Report Export:
   After an audit, use 'Export Report' on the Dashboard to save non-destructive summaries in JSON, formula-safe CSV, or plain text."
            },

            new HelpArticleModel
            {
                Id = "storage_modules",
                Title = "3. Storage Modules & Safe Cleanup Rules",
                Category = "Storage & Cleanup",
                CategoryId = "storage",
                Summary = "Detailed breakdown of the 8 core cleaner modules, from System Temp and Browser Caches to Server Logs and DISM WinSxS.",
                IconSymbol = "Storage24",
                Keywords = ["modules", "temp", "crash", "dumps", "browser", "recycle", "delivery", "developer", "dism", "winsxs", "server", "iis", "cbs", "storage"],
                NavigationTargetView = "Modules",
                Content =
@"CORE STORAGE CLEANER MODULES:

• System Temporary Files (%TEMP%, C:\Windows\Temp):
  Cleans stale temporary files left behind by completed application sessions, strictly preserving files modified within the last 24 hours. Supports multi-profile RDS scanning (--all-profiles).

• Windows Crash Dumps & Diagnostic Minidumps:
  Reclaims disk space by purging historical minidumps (Minidump) and Windows Error Reporting (WER ReportQueue/ReportArchive) files while keeping recent diagnostics (>24h safety buffer).

• Browser Caches (Chrome, Edge, Brave, Vivaldi & Firefox):
  Cleans cached web images, script buffers, and offline media caches (>24h) strictly under %LOCALAPPDATA% (including Firefox cache2\entries) without touching saved passwords, cookies, or browser history.

• Windows Recycle Bin (Native Shell32 API):
  Safely queries and empties the Recycle Bin across all fixed drives via the official Windows Shell32 API (SHEmptyRecycleBinW).

• Delivery Optimization Cache:
  Purges stale peer-to-peer Windows Update delivery cache packages (>24h) that have already been distributed.

• Developer & Package Manager Caches:
  Reclaims gigabytes of disk space from package caches: NuGet, npm, pnpm, Python Pip, and Rust Cargo.

• Windows Server & IIS Logs (W3SVC & CBS):
  Purges rotated IIS W3SVC access logs (%SystemDrive%\inetpub\logs\LogFiles) and archived CBS servicing logs (CbsPersist_*.log/.cab) older than 14 days while never touching active log files.

• DISM Windows Component Store (WinSxS):
  Analyzes real WinSxS Temp/Backup staging directories and optimizes the Windows Component Store using DISM (/StartComponentCleanup) with graceful administrator elevation."
            },

            new HelpArticleModel
            {
                Id = "space_lens",
                Title = "4. Space Lens: Large & Ancient Files Explorer",
                Category = "Storage & Cleanup",
                CategoryId = "storage",
                Summary = "Visually discover and reclaim storage occupied by massive archives, media, and forgotten downloads.",
                IconSymbol = "FolderZip24",
                Keywords = ["space lens", "large", "ancient", "files", "video", "iso", "archives", "downloads", "threshold"],
                NavigationTargetView = "SpaceLens",
                Content =
@"SPACE LENS GUIDE:
Traditional disk cleaners only look at temp folders. Space Lens scans your real user libraries (Downloads, Documents, Videos, Desktop) to reveal where your disk space actually went.

FEATURES:
- Intelligent Size Threshold: Focuses on significant space-consumers (>50 MB).
- Age Filter: Instantly sort and filter files untouched for more than 6 months or 1 year.
- Category Classification: Automatically tags video files (.mp4, .mkv), archives (.zip, .rar, .7z), disk images (.iso, .vhd), and software installers (.exe, .msi).
- Safe Recycle Action: When you select items to clean, Space Lens safely sends them to the Windows Recycle Bin using native Shell32, allowing full undo at any time."
            },

            new HelpArticleModel
            {
                Id = "duplicate_finder",
                Title = "5. Duplicate File Finder & SHA-256 Engine",
                Category = "Storage & Cleanup",
                CategoryId = "storage",
                Summary = "Identify and remove byte-identical duplicate files with cryptographic 100% precision.",
                IconSymbol = "DocumentCopy24",
                Keywords = ["duplicates", "sha256", "hash", "redundant", "copies", "photos", "finder", "recycle"],
                NavigationTargetView = "Duplicates",
                Content =
@"DUPLICATE FINDER GUIDE:
Users frequently accumulate duplicate downloads, duplicate photos, and repeated document copies without realizing how much disk space is wasted.

HOW IT WORKS (2-TIER PRECISION):
1. Size Pre-Filter: Only files with exact matching byte sizes are considered candidates.
2. Fast Header Screening: Compares initial 4KB file headers to eliminate false collisions instantly without disk thrashing.
3. Cryptographic SHA-256 Hash: Candidate files are verified using full SHA-256 cryptographic hashes. Two distinct files can NEVER match by mistake!
4. Smart Pre-Selection: The original oldest file is preserved, while redundant copies are pre-selected for safe deletion to the Windows Recycle Bin."
            },

            new HelpArticleModel
            {
                Id = "app_manager",
                Title = "6. App Manager & Leftover Residue Hunter",
                Category = "System Management",
                CategoryId = "system",
                Summary = "Inspect installed Win32 software and Windows Apps, execute quiet uninstalls, and purge leftover folders.",
                IconSymbol = "Apps24",
                Keywords = ["apps", "uninstaller", "applications", "win32", "appx", "leftovers", "residue", "purge"],
                NavigationTargetView = "Applications",
                Content =
@"APP MANAGER & UNINSTALLER GUIDE:

CAPABILITIES:
• Comprehensive Software Inventory:
  Enumerates 64-bit and 32-bit Win32 programs via Windows Registry as well as packaged modern Windows Store Apps (AppX/MSIX).

• System Component Exclusions:
  Core Windows OS components, security hotfixes, and driver packages are protected and excluded from deletion targets.

• Quiet & Standard Uninstall:
  Launches official vendor uninstallers silently (/quiet, /passive) or via interactive setup.

• Post-Uninstall Leftover Residue Hunter:
  Following an uninstallation, Pilgrim Cleaner scans %APPDATA% and %LOCALAPPDATA% for abandoned residue folders matching the software name, presenting them in a dedicated review drawer for explicit user confirmation before deletion."
            },

            new HelpArticleModel
            {
                Id = "driver_health",
                Title = "7. Driver Health & Certified WHQL Updates",
                Category = "System Management",
                CategoryId = "system",
                Summary = "Inventory installed hardware drivers and audit official Microsoft WHQL updates directly via Windows Update.",
                IconSymbol = "DeveloperBoard24",
                Keywords = ["drivers", "whql", "hardware", "windows update", "certified", "graphics", "network", "audio"],
                NavigationTargetView = "Drivers",
                Content =
@"DRIVER HEALTH & WHQL AUDIT GUIDE:

ZERO SHADY REPOSITORIES POLICY:
Many commercial 'driver updaters' download unverified or beta drivers from dubious overseas mirrors, causing blue screens (BSODs). Pilgrim Cleaner connects EXCLUSIVELY to official Microsoft Windows Update servers via the native Windows Update Session API (WUApiLib).

CATEGORIES & INVENTORY:
- Graphics Adapters: NVIDIA, AMD, Intel displays and GPUs.
- Network Adapters: Wi-Fi 6/7, Gigabit Ethernet, and Bluetooth controllers.
- Audio Controllers: High Definition Audio, Realtek, and USB DACs.
- Storage Controllers: NVMe SSD controllers, RAID, and SATA controllers.
- System Devices: Motherboard chipsets and ACPI controllers.

Direct Installation: Pending WHQL certified drivers can be installed directly through the Windows Update service with automatic restart coordination."
            },

            new HelpArticleModel
            {
                Id = "startup_accelerator",
                Title = "8. Startup Boot Accelerator",
                Category = "System Management",
                CategoryId = "system",
                Summary = "Accelerate Windows boot times using native StartupApproved bitmasks without deleting registry keys.",
                IconSymbol = "Flash24",
                Keywords = ["startup", "boot", "accelerator", "run", "startupapproved", "toggle", "impact"],
                NavigationTargetView = "Startup",
                Content =
@"STARTUP ACCELERATOR GUIDE:

SAFE NATIVE CONTROL (STARTUPAPPROVED):
Instead of recklessly deleting registry keys from HKLM\Run (which breaks software updaters), Pilgrim Cleaner utilizes the official Windows Task Manager architecture: the StartupApproved registry bitmask:
- 0x02 = Enabled for Windows boot.
- 0x03 = Disabled / deferred.

IMPACT CLASSIFICATION:
Startup programs are analyzed for estimated boot delay impact:
- High: Large memory footprints, background helper updaters, and browser launchers.
- Medium: Utility sync tools and system tray monitors.
- Low: Lightweight driver control panels and single-threaded helpers.

Use the toggle switch on any item to instantly enable or disable it for Windows startup."
            },

            new HelpArticleModel
            {
                Id = "system_vitals",
                Title = "9. System Vitals & Hardware Integrity",
                Category = "Vitals & Privacy",
                CategoryId = "vitals",
                Summary = "Real-time CPU telemetry, RAM allocation breakdown, storage volume partitions, and battery wear health.",
                IconSymbol = "Heart24",
                Keywords = ["vitals", "cpu", "ram", "memory", "battery", "drives", "storage", "gpu", "uptime", "hardware"],
                NavigationTargetView = "Telemetry",
                Content =
@"SYSTEM VITALS & HARDWARE TELEMETRY:

DEEP HARDWARE INTROSPECTION:
• Processor (CPU):
  Displays processor model name, active cores, logical threads, system-wide CPU utilization, and running process counts.

• Memory (RAM) & Pagefile:
  Real-time physical RAM usage percentage, available memory, committed pagefile buffer, and standby cache tracking.

• Logical Disk Volumes:
  Inventories all fixed and removable storage drives (C:\, D:\, etc.) with volume label, file system (NTFS, FAT32), used vs free space, and visual capacity indicators.

• Graphics Controller (GPU):
  Displays adapter name, WHQL driver version, and dedicated VRAM capacity.

• Laptop Battery & Power Health:
  Queries native Windows battery telemetry to report charge percentage, charging state, estimated wear level, and health verdict. Displays direct AC status on desktop workstations."
            },

            new HelpArticleModel
            {
                Id = "privacy_shield",
                Title = "10. Privacy & Footprint Shield",
                Category = "Vitals & Privacy",
                CategoryId = "vitals",
                Summary = "Inspect and eradicate Windows Recent Documents, Taskbar Jump Lists, Explorer MRU, and Clipboard traces.",
                IconSymbol = "Shield24",
                Keywords = ["privacy", "shield", "recent", "jump lists", "mru", "clipboard", "traces", "inspect"],
                NavigationTargetView = "Privacy",
                Content =
@"PRIVACY & FOOTPRINT SHIELD GUIDE:

COMPLETE FILE-LEVEL INSPECTION:
Unlike tools that only show total numbers without proof, Pilgrim Cleaner's Privacy Shield lets you expand each category to inspect every single trace file, access timestamp, and file size before cleaning.

SUPPORTED TARGETS:
• Windows Recent Documents:
  Recent file shortcuts (%APPDATA%\Microsoft\Windows\Recent) created when files are opened in File Explorer.

• Taskbar Jump Lists (Automatic & Custom Destinations):
  Frequent folder pins and per-app recent file histories registered on the Windows Taskbar.

• File Explorer Search & Run History:
  Typed commands in the Windows Run dialog and File Explorer address bar history (Explorer MRU).

• Live Clipboard Buffer:
  Active copied text, images, or credentials residing in system clipboard memory."
            },

            new HelpArticleModel
            {
                Id = "automation_scheduler",
                Title = "11. Background Automation & Windows 11 Alerts",
                Category = "System Management",
                CategoryId = "system",
                Summary = "Configure scheduled daily or weekly maintenance in Windows Task Scheduler and native toast notifications.",
                IconSymbol = "Timer24",
                Keywords = ["automation", "scheduler", "daily", "weekly", "toast", "notifications", "silent", "schtasks"],
                NavigationTargetView = "Scheduler",
                Content =
@"BACKGROUND AUTOMATION GUIDE:

ZERO IDLE CPU USAGE:
Pilgrim Cleaner does NOT run a permanent background memory-eating daemon. Instead, it leverages the native Windows Task Scheduler (schtasks.exe).

HOW IT OPERATES:
1. When activated, a scheduled task ('PilgrimCleanerAutoMaintenance') is registered on your chosen daily or weekly schedule (default: Sundays at 02:00 AM).
2. The task launches Pilgrim Cleaner in silent audit mode ('--silent-audit').
3. If recoverable junk storage exceeds the threshold, Pilgrim Cleaner dispatches a native Windows 11 Toast Notification inviting you to review or purge.
4. You can toggle the automation switch ON or OFF at any time."
            },

            new HelpArticleModel
            {
                Id = "terminal_and_license",
                Title = "12. Action Terminal, Logs & Open Source License",
                Category = "Safety & Policies",
                CategoryId = "safety",
                Summary = "Live operational terminal stream, forensic action logs, and the GNU General Public License v3.",
                IconSymbol = "DocumentBulletListClock24",
                Keywords = ["terminal", "logs", "license", "gnu", "gpl", "open source", "pilgrim", "audit"],
                NavigationTargetView = "Terminal",
                Content =
@"ACTION TERMINAL & OPEN SOURCE GNU LICENSE:

FORENSIC AUDIT TRAIL:
The Action Terminal provides a transparent live log stream of every file operation, elevation check, and safety guardrail decision executed by the engine.

FREQUENTLY ASKED QUESTIONS (FAQ):
Q: Can I restore deleted files?
A: Yes! Space Lens and Duplicate Finder send files to the Windows Recycle Bin using native Shell32, allowing full restoration at any time.

Q: Under which license is Pilgrim Cleaner released?
A: Pilgrim Cleaner is Free and Open Source Software released under the GNU General Public License version 3 (GPLv3). You have the complete freedom to inspect, run, modify, and redistribute the software.

Copyright (C) 2026 Pilgrim Software. All rights reserved."
            },

            new HelpArticleModel
            {
                Id = "sysadmin_cli_guide",
                Title = "13. Sysadmin CLI (pilgrim.exe) & Windows Server Guide",
                Category = "System Management",
                CategoryId = "system",
                Summary = "Headless CLI tool, Windows Server & RDS profiles, JSON telemetry pipelines, Event Log integration, and EDR/AppLocker safety.",
                IconSymbol = "WindowConsole20",
                Keywords = ["cli", "sysadmin", "server", "rds", "json", "powershell", "intune", "rmm", "winget", "applocker", "manual"],
                NavigationTargetView = "Scheduler",
                Content =
@"SYSADMIN CLI (pilgrim.exe) & WINDOWS SERVER MAINTENANCE:

Pilgrim Cleaner includes a native console companion binary ('pilgrim.exe') designed for Windows System Administrators, MSPs, and DevOps engineers managing Windows 10/11 Workstations, Windows Servers (2019/2022/2025), and Remote Desktop Services (RDS / Citrix / AVD).

1. CORE CLI COMMANDS:
• pilgrim audit      [--profile <name>] [--modules <list>] [--all-profiles] [--json]
• pilgrim clean      [--profile <name>] [--dry-run] [--force] [--min-free-gb <N>] [--timeout <sec>] [--detailed-exit-code] [--event-log] [--json]
• pilgrim status     [--json]
• pilgrim modules    [--json]
• pilgrim duplicates [<path>] [--keep oldest|newest] [--recycle] [--dry-run] [--force] [--json]
• pilgrim spacelens  [<path>] [--min-size-mb <N>] [--json]
• pilgrim startup    [--json]
• pilgrim drivers    [--check-whql] [--json]
• pilgrim apps       [--no-store] [--json]
• pilgrim man        [overview | profiles | duplicates | spacelens | tools | security | automation | exitcodes]

2. BUILT-IN EXECUTION PROFILES (--profile):
• server-safe : Targets system_temp, crash_dumps, delivery_optimization, and server_logs (IIS W3SVC & CBS archived logs >14d). Skips browser and developer caches.
• rds         : Automatically activates --all-profiles across C:\Users\* for multi-session Terminal Servers while enforcing the 24-hour active session guardrail.
• workstation : Standard endpoint cleanup across temp, dumps, browser caches, recycle bin, delivery optimization, and dev caches.

3. POWERSHELL & RMM JSON PIPELINE EXAMPLE:
  $audit = pilgrim audit --profile server-safe --json | ConvertFrom-Json
  if ($audit.totalRecoverableBytes -gt 5GB) {
      pilgrim clean --profile server-safe --force --event-log
  }

4. IN-TERMINAL MANUAL:
Open PowerShell or Command Prompt and run 'pilgrim man' (or 'pilgrim man security', 'pilgrim man automation', 'pilgrim man exitcodes') for complete offline sysadmin documentation."
            },

            new HelpArticleModel
            {
                Id = "settings_policy",
                Title = "14. Settings, Enterprise Policy & Exclusions",
                Category = "Safety & Policies",
                CategoryId = "safety",
                Summary = "Inspect HKLM Group Policy/MDM guardrails, trusted machine exclusions, interface language, and update verification status.",
                IconSymbol = "Settings24",
                Keywords = ["settings", "policy", "hklm", "gpo", "mdm", "exclusions", "language", "nederlands", "english", "authenticode", "updates"],
                NavigationTargetView = "Settings",
                Content =
@"SETTINGS, ENTERPRISE POLICY & EXCLUSIONS:

1. Organization Policy (HKLM Only):
   Displays whether Pilgrim Cleaner is managed via HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner. Policies enforced by IT administrators (profile locks, disabled modules, minimum age floor, update suppression) can never be bypassed by HKCU or standard-user settings.

2. Machine-Wide Exclusions Viewer:
   Shows active rules from %ProgramData%\PilgrimCleaner\exclusions.txt only when both the folder and file are owned by SYSTEM, Administrators, or TrustedInstaller and are not NTFS junctions or symbolic links.

3. Interface Language (EN / NL):
   Choose Auto (System), English, or Nederlands for the GUI and User Manual. The Sysadmin CLI (pilgrim.exe), JSON output, Event Log entries, README, and online docs remain English-only with InvariantCulture formatting.

4. Update Verification Chain:
   In-app updates validate HTTPS repo-pinned URLs, SHA-256 digests cross-checked against SHA256SUMS.txt, and handle-based WinVerifyTrust Authenticode checks (automatically enforced on signed builds)."
            }
        ];

    public IReadOnlyList<HelpArticleModel> GetAllArticles() => _articles;

    public IReadOnlyList<HelpArticleModel> SearchArticles(string query, string categoryFilter)
    {
        var result = _articles.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            string cat = categoryFilter.Trim();

            if (cat.Equals("All", StringComparison.OrdinalIgnoreCase) || cat.Equals("Alles", StringComparison.OrdinalIgnoreCase))
            {
                // Match all
            }
            else if (cat.Equals("storage", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Storage & Cleanup", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Opslag & Schoonmaken", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(a => a.CategoryId == "storage");
            }
            else if (cat.Equals("system", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("System Management", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Systeembeheer", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(a => a.CategoryId == "system");
            }
            else if (cat.Equals("vitals", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Vitals & Privacy", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Status & Privacy", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(a => a.CategoryId == "vitals");
            }
            else if (cat.Equals("safety", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Safety & Policies", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Veiligheid", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Veiligheid & Policies", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Veiligheid & Beleid", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(a => a.CategoryId == "safety");
            }
            else if (cat.Equals("getting_started", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Getting Started", StringComparison.OrdinalIgnoreCase) ||
                     cat.Equals("Aan de slag", StringComparison.OrdinalIgnoreCase))
            {
                result = result.Where(a => a.CategoryId == "getting_started");
            }
            else
            {
                result = result.Where(a =>
                    a.Category.Equals(cat, StringComparison.OrdinalIgnoreCase) ||
                    a.CategoryId.Equals(cat, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            result = result.Where(a =>
                a.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Summary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Content.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Keywords.Any(k => k.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }

        return result.ToList();
    }
}
