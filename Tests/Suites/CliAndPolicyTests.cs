// Lumina Cleaner - Enterprise Windows Disk Cleaner & Optimizer
// Copyright (C) 2026-2027 Pilgrim Software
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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Modules;
using LuminaCleaner.Services;
using LuminaCleaner.ViewModels;
using static LuminaCleaner.Tests.TestHarness;

namespace LuminaCleaner.Tests;

internal static class CliAndPolicyTests
{
    internal static async Task TestCliRing1Contracts()
    {
        // 1. InvariantCulture float parsing under EU locale (nl-NL)
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
            bool parsedOk = LuminaCleaner.Cli.Program.TryParseArguments(
                ["audit", "--min-age", "2.5", "--server-log-days", "1.5", "--fail-threshold-gb", "0.5", "--min-size-mb", "12.5"],
                out var opts,
                out string? err);
            Assert(parsedOk && err == null, $"CLI parse failed under nl-NL: {err}");
            Assert(Math.Abs(opts.MinAgeHours - 2.5) < 0.001, $"Expected MinAgeHours 2.5, got {opts.MinAgeHours}.");
            Assert(Math.Abs(opts.ServerLogDays - 1.5) < 0.001, $"Expected ServerLogDays 1.5, got {opts.ServerLogDays}.");
            Assert(opts.FailThresholdGb.HasValue && Math.Abs(opts.FailThresholdGb.Value - 0.5) < 0.001,
                $"Expected FailThresholdGb 0.5, got {opts.FailThresholdGb}.");
            Assert(Math.Abs(opts.MinSizeMb - 12.5) < 0.001, $"Expected MinSizeMb 12.5, got {opts.MinSizeMb}.");
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        // 2. Reject NaN / Infinity numeric flags
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["audit", "--min-age", "NaN"], out _, out _),
            "CLI must reject --min-age NaN.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["audit", "--server-log-days", "Infinity"], out _, out _),
            "CLI must reject --server-log-days Infinity.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["audit", "--fail-threshold-gb", "NaN"], out _, out _),
            "CLI must reject --fail-threshold-gb NaN.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["spacelens", "--min-size-mb", "Infinity"], out _, out _),
            "CLI must reject --min-size-mb Infinity.");

        // 3. --exclude validates module IDs
        Assert(LuminaCleaner.Cli.Program.TryParseArguments(["audit", "--exclude", "nonexistent_mod"], out var exclOpts, out _),
            "TryParseArguments should accept --exclude syntax.");
        bool configured = LuminaCleaner.Cli.Program.ConfigureModules(new EngineService(), exclOpts, new EngineOptions(), out string? modErr);
        Assert(!configured && modErr != null && modErr.Contains("nonexistent_mod"),
            "ConfigureModules must fail on unknown --exclude module ID.");

        // 3. Spawn pilgrim.exe for end-to-end JSON & dry-run contract verification
        string cliExe = FindCliExecutable();
        Assert(File.Exists(cliExe), $"Expected pilgrim.exe next to test runner at {cliExe}.");

        // 3a. clean --json without --force must exit 4 and emit JSON error
        var (cleanExit, cleanOut, _) = await RunProcessCaptureAsync(cliExe, "clean --json");
        Assert(cleanExit == 4 || cleanExit == 0, $"Expected exit 4 (or 0 if already clean) for 'clean --json', got {cleanExit}.");
        using (var doc = JsonDocument.Parse(cleanOut))
        {
            if (cleanExit == 4)
            {
                Assert(doc.RootElement.GetProperty("status").GetString() == "error", "clean --json abort must emit status=error.");
                Assert(doc.RootElement.GetProperty("exitCode").GetInt32() == 4, "clean --json abort must emit exitCode=4.");
            }
            else
            {
                Assert(doc.RootElement.TryGetProperty("modules", out _), "0-byte clean --json must emit full schema including modules.");
            }
        }

        // 3b. duplicates --recycle --dry-run --keep newest --json
        string dupDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_CliDup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dupDir);
        try
        {
            string older = Path.Combine(dupDir, "older.bin");
            string newer = Path.Combine(dupDir, "newer.bin");
            byte[] data = new byte[2048];
            for (int b = 0; b < data.Length; b++) data[b] = (byte)(b % 251);
            await File.WriteAllBytesAsync(older, data);
            await File.WriteAllBytesAsync(newer, data);
            File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-10));
            File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-1));

            var (dupExit, dupOut, dupErr) = await RunProcessCaptureAsync(cliExe, $"duplicates --path \"{dupDir}\" --recycle --dry-run --keep newest --json");
            Assert(dupExit == 0, $"duplicates dry-run failed (exit {dupExit}): {dupErr}");
            Assert(File.Exists(older) && File.Exists(newer), "duplicates --dry-run must never delete or recycle files.");

            using var doc = JsonDocument.Parse(dupOut);
            var root = doc.RootElement;
            Assert(root.GetProperty("dryRun").GetBoolean(), "Expected dryRun=true in duplicates JSON.");
            Assert(!root.GetProperty("recycled").GetBoolean(), "Expected recycled=false in dry-run JSON.");
            Assert(root.GetProperty("recycledFiles").GetInt32() == 0, "Expected recycledFiles=0 in dry-run JSON.");
            Assert(root.GetProperty("plannedRecycleFiles").GetInt32() == 1, "Expected plannedRecycleFiles=1 in dry-run JSON.");

            var copies = root.GetProperty("groups")[0].GetProperty("copies").EnumerateArray().ToList();
            var newestCopy = copies.Single(c => c.GetProperty("fullPath").GetString()!.EndsWith("newer.bin", StringComparison.OrdinalIgnoreCase));
            var olderCopy = copies.Single(c => c.GetProperty("fullPath").GetString()!.EndsWith("older.bin", StringComparison.OrdinalIgnoreCase));
            Assert(newestCopy.GetProperty("isOriginal").GetBoolean(), "With --keep newest, newer.bin must have isOriginal=true.");
            Assert(!olderCopy.GetProperty("isOriginal").GetBoolean(), "With --keep newest, older.bin must have isOriginal=false.");
        }
        finally
        {
            DeleteTestTree(dupDir);
        }
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunProcessCaptureAsync(string exePath, string arguments)
    {
        var psi = new ProcessStartInfo(exePath, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi)!;
        Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
        Task<string> errTask = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return (proc.ExitCode, await outTask, await errTask);
    }


    internal static Task TestEnterprisePolicyParsingAndPrecedence()
    {
        var values = new Dictionary<string, object?>
        {
            ["DisableUpdateCheck"] = 1,
            ["EnforcedProfile"] = "server-safe",
            ["DisabledModules"] = "recycle_bin, browser_cache",
            ["MinAgeHours"] = 48,
            ["ExcludedPaths"] = new[] { @"C:\KeepDir", "backups" }
        };

        var policy = EnterprisePolicyService.ParseValues(values);
        Assert(policy.PolicyEnforced, "Policy must be marked enforced when values are set.");
        Assert(policy.DisableUpdateCheck, "DisableUpdateCheck=1 must parse true.");
        Assert(policy.EnforcedProfile == CleanupProfile.ServerSafe, "EnforcedProfile should parse server-safe.");
        Assert(policy.DisabledModules.Contains("recycle_bin") && policy.DisabledModules.Contains("browser_cache"),
            "DisabledModules must include both configured module IDs.");
        Assert(policy.MinAgeHoursFloor == 48.0, "MinAgeHoursFloor should be 48.");
        Assert(policy.ExcludedPaths.Count == 2, "ExcludedPaths should retain both entries.");

        // CLI precedence: HKLM policy must override --profile, raise --min-age floor, lock DisabledModules off,
        // and refuse widening EnforcedProfile via --modules or --include-dism.
        Assert(LuminaCleaner.Cli.Program.TryParseArguments(
            ["audit", "--profile", "workstation", "--min-age", "12", "--include-dism", "--modules", "system_temp,recycle_bin,browser_cache"],
            out var cliOpts, out _), "CLI parse should succeed.");

        var engOpts = LuminaCleaner.Cli.Program.BuildEngineOptions(cliOpts, policy);
        Assert(engOpts.Profile == CleanupProfile.ServerSafe, "HKLM EnforcedProfile must override CLI --profile.");
        Assert(engOpts.AgeSafetyBuffer.TotalHours == 48.0, "HKLM MinAgeHours floor must raise CLI --min-age.");
        Assert(engOpts.ExcludedPaths.Contains(@"C:\KeepDir"), "HKLM ExcludedPaths must be merged into EngineOptions.");

        var engine = new EngineService();
        Assert(LuminaCleaner.Cli.Program.ConfigureModules(engine, cliOpts, engOpts, out string? modErr, policy),
            $"ConfigureModules failed: {modErr}");
        Assert(!engine.Modules.Single(m => m.Id == "recycle_bin").IsEnabled,
            "HKLM DisabledModules must force recycle_bin off even if passed via --modules.");
        Assert(!engine.Modules.Single(m => m.Id == "browser_cache").IsEnabled,
            "HKLM EnforcedProfile=ServerSafe must block browser_cache even if passed via --modules.");
        Assert(!engine.Modules.Single(m => m.Id == "dism_component_store").IsEnabled,
            "HKLM EnforcedProfile=ServerSafe must block --include-dism.");
        Assert(engine.Modules.Single(m => m.Id == "system_temp").IsEnabled,
            "Non-disabled module system_temp should remain enabled.");

        // GUI precedence: ApplyEnterprisePolicyForTest must apply EnforcedProfile=ServerSafe.
        var vm = new MainViewModel(new EngineService());
        vm.ApplyEnterprisePolicyForTest(policy);
        Assert(!vm.Modules.Single(m => m.Id == "browser_cache").IsEnabled &&
               !vm.Modules.Single(m => m.Id == "recycle_bin").IsEnabled &&
               !vm.Modules.Single(m => m.Id == "developer_caches").IsEnabled,
               "GUI must disable modules excluded by HKLM EnforcedProfile=ServerSafe.");
        Assert(vm.IsPolicyManaged, "GUI IsPolicyManaged should be true when policy is enforced.");
        return Task.CompletedTask;
    }

    internal static Task TestExclusionPolicyBoundaryMatching()
    {
        var policy = new ExclusionPolicy([@"C:\Data", "keep_me"]);
        Assert(policy.IsExcluded(@"C:\Data\report.tmp"), @"C:\Data must exclude C:\Data\report.tmp.");
        Assert(!policy.IsExcluded(@"C:\Data2\report.tmp"), @"C:\Data must NOT exclude C:\Data2\report.tmp.");
        Assert(policy.IsExcluded(@"D:\Temp\keep_me\file.tmp"), "Segment 'keep_me' must match folder segment.");
        Assert(!policy.IsExcluded(@"D:\Temp\keep_me_not\file.tmp"), "Segment 'keep_me' must NOT match 'keep_me_not'.");

        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_ExclJunc_" + Guid.NewGuid().ToString("N"));
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionDir = Path.Combine(baseDir, "linked_cfg");
        Directory.CreateDirectory(victimDir);
        try
        {
            string victimFile = Path.Combine(victimDir, "exclusions.txt");
            File.WriteAllText(victimFile, @"C:\Windows");
            Assert(TryCreateJunction(junctionDir, victimDir, out string reason), $"mklink /J failed: {reason}");
            var loaded = ExclusionPolicy.LoadMachineExclusions(Path.Combine(junctionDir, "exclusions.txt"));
            Assert(loaded.Count == 0, "LoadMachineExclusions must refuse exclusions behind a junction.");

            // Standard-user-owned exclusions.txt must be refused when requirePrivilegedOwner is true.
            string userOwnedFile = Path.Combine(victimDir, "user_exclusions.txt");
            File.WriteAllText(userOwnedFile, @"C:\");
            SetOwnerToCurrentUser(victimDir);
            SetOwnerToCurrentUser(userOwnedFile);
            var refusedUserOwned = ExclusionPolicy.LoadMachineExclusions(userOwnedFile, requirePrivilegedOwner: true);
            Assert(refusedUserOwned.Count == 0, "LoadMachineExclusions must refuse user-owned exclusions when privileged owner is required.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionDir);
        }
        return Task.CompletedTask;
    }


    internal static async Task TestCliRing2ContractsAndRmmScripts()
    {
        // 1. --timeout & --min-free-gb parsing (reject invalid/NaN/Infinity)
        Assert(LuminaCleaner.Cli.Program.TryParseArguments(
            ["clean", "--timeout", "120.5", "--min-free-gb", "15.25"], out var opts, out string? err) && err == null,
            $"Ring 2 CLI flags failed to parse: {err}");
        Assert(opts.TimeoutSeconds == 120.5 && opts.MinFreeGb == 15.25, "Parsed timeout/min-free-gb values mismatch.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["clean", "--timeout", "0"], out _, out _), "--timeout 0 must be rejected.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["clean", "--timeout", "NaN"], out _, out _), "--timeout NaN must be rejected.");
        Assert(!LuminaCleaner.Cli.Program.TryParseArguments(["clean", "--min-free-gb", "Infinity"], out _, out _), "--min-free-gb Infinity must be rejected.");

        // 2. Drive root detection (Issue #6)
        Assert(LuminaCleaner.Cli.Program.IsDriveRootPath(@"C:\"), @"C:\ must be detected as a drive root.");
        Assert(!LuminaCleaner.Cli.Program.IsDriveRootPath(@"C:\Users"), @"C:\Users must NOT be detected as a drive root.");

        // 3. schemaVersion: 1 in live read-only CLI JSON outputs
        string cliExe = FindCliExecutable();
        var (statusExit, statusOut, statusErr) = await RunProcessCaptureAsync(cliExe, "status --json");
        Assert(statusExit == 0, $"status --json failed ({statusExit}): {statusErr}");
        using (var doc = JsonDocument.Parse(statusOut))
        {
            Assert(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "status --json must emit schemaVersion=1.");
        }

        // 4. --min-free-gb tiny threshold skips cleanly with exit 0 and skippedDueToFreeSpace=true
        var (skipExit, skipOut, skipErr) = await RunProcessCaptureAsync(cliExe, "clean --dry-run --min-free-gb 0.001 --json");
        Assert(skipExit == 0, $"clean --min-free-gb skip failed ({skipExit}): {skipErr}");
        using (var doc = JsonDocument.Parse(skipOut))
        {
            Assert(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "skipped clean --json must emit schemaVersion=1.");
            Assert(doc.RootElement.GetProperty("skippedDueToFreeSpace").GetBoolean(), "Expected skippedDueToFreeSpace=true.");
        }

        // 5. All scripts/rmm/*.ps1 pass Windows PowerShell AST parsing with 0 errors
        string rmmDir = Path.Combine(FindRepoRoot(), "scripts", "rmm");
        var scripts = Directory.EnumerateFiles(rmmDir, "*.ps1", SearchOption.TopDirectoryOnly).ToList();
        Assert(scripts.Count >= 4, $"Expected at least 4 RMM scripts in scripts/rmm, found {scripts.Count}.");
        foreach (string scriptPath in scripts)
        {
            AssertPowerShellScriptParses(File.ReadAllText(scriptPath), Path.GetFileName(scriptPath));
        }
    }

    internal static Task TestCoreAndCliAreWpfFree()
    {
        string[] forbiddenRefs = ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml", "Wpf.Ui"];
        var coreRefs = typeof(EngineService).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();
        var cliRefs = typeof(LuminaCleaner.Cli.Program).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();

        foreach (string forbidden in forbiddenRefs)
        {
            Assert(!coreRefs.Any(r => r.Equals(forbidden, StringComparison.OrdinalIgnoreCase)),
                $"PilgrimCleaner.Core must NOT reference WPF assembly '{forbidden}'.");
            Assert(!cliRefs.Any(r => r.Equals(forbidden, StringComparison.OrdinalIgnoreCase)),
                $"pilgrim CLI must NOT reference WPF assembly '{forbidden}'.");
        }
        return Task.CompletedTask;
    }

    internal static async Task TestCliAppsInventoryContract()
    {
        string cliExe = FindCliExecutable();
        var (exitCode, stdout, stderr) = await RunProcessCaptureAsync(cliExe, "apps --json --no-store");
        Assert(exitCode == 0, $"pilgrim apps --json --no-store failed ({exitCode}): {stderr}");
        Assert(!stdout.Contains("uninstallString", StringComparison.OrdinalIgnoreCase),
            "pilgrim apps --json must NOT emit raw uninstallString values.");

        using var doc = JsonDocument.Parse(stdout);
        var root = doc.RootElement;
        Assert(root.GetProperty("schemaVersion").GetInt32() == 1, "apps --json must emit schemaVersion=1.");
        Assert(root.GetProperty("command").GetString() == "apps", "apps --json must emit command='apps'.");
        Assert(!root.GetProperty("includeStoreApps").GetBoolean(), "--no-store must set includeStoreApps=false.");
        Assert(root.GetProperty("applications").ValueKind == JsonValueKind.Array, "applications must be a JSON array.");
        Assert(root.GetProperty("totalApps").GetInt32() == root.GetProperty("applications").GetArrayLength(),
            "totalApps must match applications array length.");
    }

    internal static async Task TestCliSchemaV2AndPolicyCommand()
    {
        string cliExe = FindCliExecutable();

        // 1. Validate schemas/v2/envelope.schema.json parses cleanly and requires all envelope keys
        string schemaPath = Path.Combine(FindRepoRoot(), "schemas", "v2", "envelope.schema.json");
        Assert(File.Exists(schemaPath), "schemas/v2/envelope.schema.json must exist.");
        using (var schemaDoc = JsonDocument.Parse(File.ReadAllText(schemaPath)))
        {
            var required = schemaDoc.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToHashSet();
            foreach (string key in new[] { "schemaVersion", "command", "version", "timestampUtc", "computerName", "isAdministrator", "policyEnforced", "status", "exitCode", "error", "data" })
            {
                Assert(required.Contains(key), $"envelope.schema.json missing required key '{key}'.");
            }
        }

        // 2. pilgrim policy show --json (read-only, default v1)
        var (polExit, polOut, polErr) = await RunProcessCaptureAsync(cliExe, "policy show --json");
        Assert(polExit == 0, $"pilgrim policy show --json failed ({polExit}): {polErr}");
        using (var doc = JsonDocument.Parse(polOut))
        {
            Assert(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "policy show default schemaVersion must be 1.");
            Assert(doc.RootElement.GetProperty("command").GetString() == "policy", "policy command name mismatch.");
        }

        // 3. pilgrim modules --schema-version 2 --json (uniform envelope, NOT bare array)
        var (modExit, modOut, modErr) = await RunProcessCaptureAsync(cliExe, "modules --schema-version 2 --json");
        Assert(modExit == 0, $"modules --schema-version 2 failed ({modExit}): {modErr}");
        using (var doc = JsonDocument.Parse(modOut))
        {
            var root = doc.RootElement;
            Assert(root.GetProperty("schemaVersion").GetInt32() == 2, "Expected schemaVersion=2.");
            Assert(root.GetProperty("command").GetString() == "modules", "Expected command='modules'.");
            Assert(root.GetProperty("status").GetString() == "ok", "Expected status='ok'.");
            Assert(root.GetProperty("data").GetProperty("modules").ValueKind == JsonValueKind.Array, "Expected data.modules array.");
        }

        // 4. pilgrim apps --no-store --limit 3 --schema-version 2 --json
        var (appsExit, appsOut, appsErr) = await RunProcessCaptureAsync(cliExe, "apps --no-store --limit 3 --schema-version 2 --json");
        Assert(appsExit == 0, $"apps --schema-version 2 --limit 3 failed ({appsExit}): {appsErr}");
        Assert(!appsOut.Contains("uninstallString", StringComparison.OrdinalIgnoreCase), "apps v2 JSON must NOT leak uninstallString.");
        using (var doc = JsonDocument.Parse(appsOut))
        {
            var root = doc.RootElement;
            Assert(root.GetProperty("schemaVersion").GetInt32() == 2, "Expected schemaVersion=2.");
            Assert(root.TryGetProperty("computerName", out _), "v2 envelope must expose computerName.");
            Assert(root.TryGetProperty("isAdministrator", out _), "v2 envelope must expose isAdministrator.");
            var data = root.GetProperty("data");
            Assert(data.GetProperty("applications").GetArrayLength() <= 3, "--limit 3 must cap returned applications.");
            Assert(data.TryGetProperty("truncated", out _), "apps JSON must include truncated flag.");
        }

        // 5. Invalid --schema-version 99 must fail with exit 4 & v1 error JSON
        var (badExit, badOut, _) = await RunProcessCaptureAsync(cliExe, "modules --schema-version 99 --json");
        Assert(badExit == 4, $"Invalid --schema-version must exit 4, got {badExit}.");
        using (var doc = JsonDocument.Parse(badOut))
        {
            Assert(doc.RootElement.GetProperty("status").GetString() == "error", "Expected status='error'.");
        }

        // 6. Unattended clean --schema-version 2 --json without --force must emit uniform v2 envelope (exit 4 or 0 if clean)
        var (cleanExit, cleanOut, _) = await RunProcessCaptureAsync(cliExe, "clean --schema-version 2 --json");
        Assert(cleanExit == 4 || cleanExit == 0, $"Expected exit 4 or 0 for clean v2 without --force, got {cleanExit}.");
        using (var doc = JsonDocument.Parse(cleanOut))
        {
            var root = doc.RootElement;
            Assert(root.GetProperty("schemaVersion").GetInt32() == 2, "clean error/ok must emit schemaVersion=2.");
            Assert(root.GetProperty("command").GetString() == "clean", "clean v2 envelope must expose command='clean'.");
            Assert(root.TryGetProperty("version", out _), "clean v2 envelope must expose version.");
        }
    }
}
