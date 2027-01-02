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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli.Commands;

internal static class AuditCleanCommands
{
    internal static async Task<int> ExecuteAuditAsync(CliOptions opts, CancellationToken ct)
    {
        var engine = new EngineService();
        var policy = EnterprisePolicyService.Load();
        var engineOptions = CliOptionsParser.BuildEngineOptions(opts, policy);

        if (engineOptions.AllProfiles && !NativeMethods.IsRunningAsAdministrator())
        {
            CliOutput.WriteCliError(opts.Json, "Elevation Required: '--all-profiles' requires running from an elevated Administrator or SYSTEM shell.", 3, opts.UseColor, opts.SchemaVersion, "audit");
            return 3;
        }

        if (!CliOptionsParser.ConfigureModules(engine, opts, engineOptions, out string? modError, policy))
        {
            CliOutput.WriteCliError(opts.Json, modError!, 4, opts.UseColor, opts.SchemaVersion, "audit");
            return 4;
        }

        if (!opts.Json)
        {
            CliOutput.RenderBanner("STORAGE AUDIT (NON-DESTRUCTIVE)", opts, engineOptions);
        }

        var progress = new Progress<ScanProgressReport>(p =>
        {
            if (!opts.Json && !Console.IsOutputRedirected)
            {
                Console.Write($"\r  [AUDITING] {p.ModuleName,-42} | Found: {p.ItemsFound,6:N0} files ({CleanItemModel.FormatBytes(p.TotalBytesFound),10})   ");
            }
        });

        var sw = Stopwatch.StartNew();
        var results = await engine.ScanAllAsync(engineOptions, progress, ct);
        ct.ThrowIfCancellationRequested();
        sw.Stop();

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalRecoverableBytes = results.Sum(r => r.TotalBytes);
        int totalRecoverableFiles = results.Sum(r => r.Items.Count(i => i.Status == CleanItemStatus.Scanned));
        long totalProtectedBytes = results.Sum(r => r.SkippedBytes);
        int totalProtectedFiles = results.Sum(r => r.SkippedCount);

        bool thresholdExceeded = opts.FailThresholdGb.HasValue &&
                                 (totalRecoverableBytes / (1024.0 * 1024.0 * 1024.0)) >= opts.FailThresholdGb.Value;

        int exitCode = thresholdExceeded ? 2 : 0;

        if (opts.WriteEventLog)
        {
            EventLogService.WriteEvent(
                thresholdExceeded ? EventLogService.EventIdThresholdWarning : EventLogService.EventIdAuditSuccess,
                thresholdExceeded ? EventLogEntryType.Warning : EventLogEntryType.Information,
                $"Storage Audit finished in {sw.Elapsed.TotalSeconds:N1}s. Recoverable: {CleanItemModel.FormatBytes(totalRecoverableBytes)} ({totalRecoverableFiles:N0} files). Protected by safety buffer: {CleanItemModel.FormatBytes(totalProtectedBytes)} ({totalProtectedFiles:N0} files). Profile: {engineOptions.Profile}.");
        }

        if (!string.IsNullOrWhiteSpace(opts.LogFile))
        {
            CliOutput.AppendLogFile(opts.LogFile!, "AUDIT", engineOptions, totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
        }

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "audit",
                version = Program.CliVersion,
                policyEnforced = policy.PolicyEnforced,
                computerName = Environment.MachineName,
                userName = Environment.UserName,
                isAdministrator = NativeMethods.IsRunningAsAdministrator(),
                profile = engineOptions.Profile.ToString(),
                allProfiles = engineOptions.AllProfiles,
                targetProfilesCount = UserProfileResolver.GetTargetUserProfiles(engineOptions.AllProfiles).Count,
                ageSafetyBufferHours = engineOptions.AgeSafetyBuffer.TotalHours,
                elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                totalRecoverableBytes,
                formattedRecoverableBytes = CleanItemModel.FormatBytes(totalRecoverableBytes),
                totalRecoverableFiles,
                totalProtectedBytes,
                formattedProtectedBytes = CleanItemModel.FormatBytes(totalProtectedBytes),
                totalProtectedFiles,
                thresholdExceeded,
                exitCode,
                modules = engine.Modules.Where(m => m.IsEnabled).Select(m => new
                {
                    id = m.Id,
                    name = m.Name,
                    requiresElevation = m.RequiresElevation,
                    elevationAvailable = m.IsElevationAvailable,
                    recoverableBytes = m.TotalSizeBytes,
                    formattedRecoverable = m.FormattedTotalSize,
                    recoverableFiles = m.ItemCount,
                    protectedBytes = m.SkippedSizeBytes,
                    protectedFiles = m.SkippedCount
                })
            };
            if (opts.SchemaVersion == SchemaV2.Version)
            {
                SchemaV2.Write(
                    "audit",
                    thresholdExceeded ? "threshold_exceeded" : "ok",
                    exitCode,
                    new
                    {
                        profile = engineOptions.Profile.ToString(),
                        allProfiles = engineOptions.AllProfiles,
                        targetProfilesCount = UserProfileResolver.GetTargetUserProfiles(engineOptions.AllProfiles).Count,
                        ageSafetyBufferHours = engineOptions.AgeSafetyBuffer.TotalHours,
                        elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                        totalRecoverableBytes,
                        formattedRecoverableBytes = CleanItemModel.FormatBytes(totalRecoverableBytes),
                        totalRecoverableFiles,
                        totalProtectedBytes,
                        formattedProtectedBytes = CleanItemModel.FormatBytes(totalProtectedBytes),
                        totalProtectedFiles,
                        thresholdExceeded,
                        modules = payload.modules
                    },
                    policyEnforced: policy.PolicyEnforced);
                return exitCode;
            }
            Console.WriteLine(JsonSerializer.Serialize(payload, CliOutput.JsonOptions));
            return exitCode;
        }

        CliOutput.RenderAuditTable(engine.Modules.Where(m => m.IsEnabled), totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed, opts.UseColor);

        if (thresholdExceeded)
        {
            Console.WriteLine();
            CliOutput.WriteColored($"  [ALERT] Recoverable storage ({CleanItemModel.FormatBytes(totalRecoverableBytes)}) exceeds threshold ({opts.FailThresholdGb:N1} GB). Returning exit code 2.\n", ConsoleColor.Yellow, opts.UseColor);
        }

        return exitCode;
    }

    internal static async Task<int> ExecuteCleanAsync(CliOptions opts, CancellationToken ct)
    {
        var engine = new EngineService();
        var policy = EnterprisePolicyService.Load();
        var engineOptions = CliOptionsParser.BuildEngineOptions(opts, policy);

        if (engineOptions.AllProfiles && !NativeMethods.IsRunningAsAdministrator())
        {
            CliOutput.WriteCliError(opts.Json, "Elevation Required: '--all-profiles' requires running from an elevated Administrator or SYSTEM shell.", 3, opts.UseColor, opts.SchemaVersion, "clean");
            return 3;
        }

        if (!CliOptionsParser.ConfigureModules(engine, opts, engineOptions, out string? modError, policy))
        {
            CliOutput.WriteCliError(opts.Json, modError!, 4, opts.UseColor, opts.SchemaVersion, "clean");
            return 4;
        }

        if (opts.MinFreeGb.HasValue)
        {
            string? sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (!string.IsNullOrEmpty(sysRoot))
            {
                double availableFreeGb = new DriveInfo(sysRoot).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                if (availableFreeGb >= opts.MinFreeGb.Value)
                {
                    if (opts.Json)
                    {
                        var skipData = new
                        {
                            dryRun = engineOptions.DryRun,
                            skippedDueToFreeSpace = true,
                            availableFreeGb = Math.Round(availableFreeGb, 2),
                            minFreeGbThreshold = opts.MinFreeGb.Value,
                            profile = engineOptions.Profile.ToString(),
                            allProfiles = engineOptions.AllProfiles,
                            elapsedSeconds = 0.0,
                            totalCleanedBytes = 0L,
                            formattedCleanedBytes = "0 B",
                            totalCleanedFiles = 0,
                            totalSkippedLockedFiles = 0,
                            totalProtectedFiles = 0,
                            totalFailedFiles = 0,
                            modules = Array.Empty<object>()
                        };
                        if (opts.SchemaVersion == SchemaV2.Version)
                        {
                            SchemaV2.Write("clean", "skipped_free_space", 0, skipData, policyEnforced: policy.PolicyEnforced);
                        }
                        else
                        {
                            Console.WriteLine(JsonSerializer.Serialize(new
                            {
                                schemaVersion = Program.JsonSchemaVersion,
                                command = "clean",
                                version = Program.CliVersion,
                                policyEnforced = policy.PolicyEnforced,
                                computerName = Environment.MachineName,
                                userName = Environment.UserName,
                                isAdministrator = NativeMethods.IsRunningAsAdministrator(),
                                dryRun = engineOptions.DryRun,
                                status = "skipped_free_space",
                                skippedDueToFreeSpace = true,
                                availableFreeGb = Math.Round(availableFreeGb, 2),
                                minFreeGbThreshold = opts.MinFreeGb.Value,
                                profile = engineOptions.Profile.ToString(),
                                allProfiles = engineOptions.AllProfiles,
                                elapsedSeconds = 0.0,
                                totalCleanedBytes = 0L,
                                formattedCleanedBytes = "0 B",
                                totalCleanedFiles = 0,
                                totalSkippedLockedFiles = 0,
                                totalProtectedFiles = 0,
                                totalFailedFiles = 0,
                                exitCode = 0,
                                modules = Array.Empty<object>()
                            }, CliOutput.JsonOptions));
                        }
                    }
                    else
                    {
                        CliOutput.WriteColored($"  [SKIPPED] System drive ({sysRoot}) has {availableFreeGb:N1} GB free (>= --min-free-gb {opts.MinFreeGb.Value:N1} GB). Cleanup not required.\n", ConsoleColor.Green, opts.UseColor);
                    }
                    return 0;
                }
            }
        }

        if (!opts.Json)
        {
            CliOutput.RenderBanner(engineOptions.DryRun ? "STORAGE CLEANUP (DRY-RUN SIMULATION)" : "STORAGE CLEANUP & PURGE", opts, engineOptions);
        }

        var scanProgress = new Progress<ScanProgressReport>(p =>
        {
            if (!opts.Json && !Console.IsOutputRedirected)
            {
                Console.Write($"\r  [PHASE 1/2: AUDIT] {p.ModuleName,-36} | Found: {p.ItemsFound,6:N0} files ({CleanItemModel.FormatBytes(p.TotalBytesFound),10})   ");
            }
        });

        var sw = Stopwatch.StartNew();
        var scanResults = await engine.ScanAllAsync(engineOptions, scanProgress, ct);
        ct.ThrowIfCancellationRequested();

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalRecoverableBytes = scanResults.Sum(r => r.TotalBytes);
        int totalRecoverableFiles = scanResults.Sum(r => r.Items.Count(i => i.Status == CleanItemStatus.Scanned));
        long totalProtectedBytes = scanResults.Sum(r => r.SkippedBytes);
        int totalProtectedFiles = scanResults.Sum(r => r.SkippedCount);

        if (!opts.Json)
        {
            CliOutput.RenderAuditTable(engine.Modules.Where(m => m.IsEnabled), totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed, opts.UseColor);
        }

        if (totalRecoverableBytes == 0 && totalRecoverableFiles == 0)
        {
            sw.Stop();
            if (opts.WriteEventLog)
            {
                EventLogService.WriteEvent(
                    EventLogService.EventIdCleanSuccess,
                    EventLogEntryType.Information,
                    $"Storage {(engineOptions.DryRun ? "Dry-Run" : "Cleanup")} finished in {sw.Elapsed.TotalSeconds:N1}s. System already clean (0 B, 0 files). Protected (<{engineOptions.AgeSafetyBuffer.TotalHours:N0}h): {totalProtectedFiles:N0}. Profile: {engineOptions.Profile}.");
            }

            if (!string.IsNullOrWhiteSpace(opts.LogFile))
            {
                CliOutput.AppendLogFile(opts.LogFile!, engineOptions.DryRun ? "DRY-RUN" : "CLEAN", engineOptions, 0L, 0, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
            }

            if (opts.Json)
            {
                var emptyPayload = new
                {
                    schemaVersion = Program.JsonSchemaVersion,
                    command = "clean",
                    version = Program.CliVersion,
                    policyEnforced = policy.PolicyEnforced,
                    computerName = Environment.MachineName,
                    userName = Environment.UserName,
                    isAdministrator = NativeMethods.IsRunningAsAdministrator(),
                    dryRun = engineOptions.DryRun,
                    status = "clean",
                    profile = engineOptions.Profile.ToString(),
                    allProfiles = engineOptions.AllProfiles,
                    elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                    totalCleanedBytes = 0L,
                    formattedCleanedBytes = "0 B",
                    totalCleanedFiles = 0,
                    totalSkippedLockedFiles = 0,
                    totalProtectedFiles,
                    totalFailedFiles = 0,
                    exitCode = 0,
                    modules = engine.Modules.Where(m => m.IsEnabled).Select(m => new
                    {
                        id = m.Id,
                        cleanedBytes = 0L,
                        formattedCleaned = "0 B",
                        cleanedFiles = 0,
                        skippedLockedFiles = 0,
                        failedFiles = 0,
                        elapsedMs = 0.0
                    })
                };
                if (opts.SchemaVersion == SchemaV2.Version)
                {
                    SchemaV2.Write(
                        "clean",
                        "clean",
                        0,
                        new
                        {
                            dryRun = engineOptions.DryRun,
                            profile = engineOptions.Profile.ToString(),
                            allProfiles = engineOptions.AllProfiles,
                            elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                            totalCleanedBytes = 0L,
                            formattedCleanedBytes = "0 B",
                            totalCleanedFiles = 0,
                            totalSkippedLockedFiles = 0,
                            totalProtectedFiles,
                            totalFailedFiles = 0,
                            modules = emptyPayload.modules
                        },
                        policyEnforced: policy.PolicyEnforced);
                }
                else
                {
                    Console.WriteLine(JsonSerializer.Serialize(emptyPayload, CliOutput.JsonOptions));
                }
            }
            else
            {
                Console.WriteLine();
                CliOutput.WriteColored("  [OK] System storage is already clean. No eligible files to purge.\n", ConsoleColor.Green, opts.UseColor);
            }
            return 0;
        }

        // Interactive confirmation unless --force / -y or --dry-run is specified.
        if (!opts.Force && !engineOptions.DryRun)
        {
            if (Console.IsInputRedirected || opts.Json)
            {
                CliOutput.WriteCliError(opts.Json, "Unattended or --json session detected without '--force' (-y) or '--dry-run'. Aborting to prevent unintended deletion.", 4, opts.UseColor, opts.SchemaVersion, "clean");
                return 4;
            }

            Console.WriteLine();
            CliOutput.WriteColored($"  Proceed with purging {totalRecoverableFiles:N0} files ({CleanItemModel.FormatBytes(totalRecoverableBytes)})? [y/N]: ", ConsoleColor.Yellow, opts.UseColor);
            string? response = Console.ReadLine()?.Trim();
            if (!string.Equals(response, "y", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(response, "yes", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("  [ABORTED] Cleanup cancelled by administrator. Zero files were modified.");
                return 0;
            }
        }

        var cleanProgress = new Progress<CleanProgressReport>(p =>
        {
            if (!opts.Json && !Console.IsOutputRedirected)
            {
                Console.Write($"\r  [PHASE 2/2: PURGE] {p.ModuleName,-36} | {p.Percentage,5:N1}% | Freed: {CleanItemModel.FormatBytes(p.CleanedBytes),10}   ");
            }
        });

        var cleanResults = await engine.CleanSelectedAsync(engineOptions, cleanProgress, ct);
        ct.ThrowIfCancellationRequested();
        sw.Stop();

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalCleanedBytes = cleanResults.Sum(r => r.CleanedBytes);
        int totalCleanedFiles = cleanResults.Sum(r => r.CleanedCount);
        int totalSkippedLocked = cleanResults.Sum(r => r.SkippedCount);
        int totalFailed = cleanResults.Sum(r => r.FailedCount);

        if (opts.WriteEventLog)
        {
            EventLogService.WriteEvent(
                EventLogService.EventIdCleanSuccess,
                EventLogEntryType.Information,
                $"Storage {(engineOptions.DryRun ? "Dry-Run" : "Cleanup")} finished in {sw.Elapsed.TotalSeconds:N1}s. Reclaimed: {CleanItemModel.FormatBytes(totalCleanedBytes)} ({totalCleanedFiles:N0} files). Locked/Skipped: {totalSkippedLocked:N0}. Protected (<{engineOptions.AgeSafetyBuffer.TotalHours:N0}h): {totalProtectedFiles:N0}. Profile: {engineOptions.Profile}.");
        }

        if (!string.IsNullOrWhiteSpace(opts.LogFile))
        {
            CliOutput.AppendLogFile(opts.LogFile!, engineOptions.DryRun ? "DRY-RUN" : "CLEAN", engineOptions, totalCleanedBytes, totalCleanedFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
        }

        int exitCode = opts.DetailedExitCode && totalCleanedBytes > 0 ? 1 : 0;

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "clean",
                version = Program.CliVersion,
                policyEnforced = policy.PolicyEnforced,
                computerName = Environment.MachineName,
                userName = Environment.UserName,
                isAdministrator = NativeMethods.IsRunningAsAdministrator(),
                dryRun = engineOptions.DryRun,
                profile = engineOptions.Profile.ToString(),
                allProfiles = engineOptions.AllProfiles,
                elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                totalCleanedBytes,
                formattedCleanedBytes = CleanItemModel.FormatBytes(totalCleanedBytes),
                totalCleanedFiles,
                totalSkippedLockedFiles = totalSkippedLocked,
                totalProtectedFiles,
                totalFailedFiles = totalFailed,
                exitCode,
                modules = cleanResults.Select(r => new
                {
                    id = r.ModuleId,
                    cleanedBytes = r.CleanedBytes,
                    formattedCleaned = CleanItemModel.FormatBytes(r.CleanedBytes),
                    cleanedFiles = r.CleanedCount,
                    skippedLockedFiles = r.SkippedCount,
                    failedFiles = r.FailedCount,
                    elapsedMs = Math.Round(r.Elapsed.TotalMilliseconds, 0)
                })
            };
            if (opts.SchemaVersion == SchemaV2.Version)
            {
                SchemaV2.Write(
                    "clean",
                    "ok",
                    exitCode,
                    new
                    {
                        dryRun = engineOptions.DryRun,
                        profile = engineOptions.Profile.ToString(),
                        allProfiles = engineOptions.AllProfiles,
                        elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                        totalCleanedBytes,
                        formattedCleanedBytes = CleanItemModel.FormatBytes(totalCleanedBytes),
                        totalCleanedFiles,
                        totalSkippedLockedFiles = totalSkippedLocked,
                        totalProtectedFiles,
                        totalFailedFiles = totalFailed,
                        modules = payload.modules
                    },
                    policyEnforced: policy.PolicyEnforced);
                return exitCode;
            }
            Console.WriteLine(JsonSerializer.Serialize(payload, CliOutput.JsonOptions));
            return exitCode;
        }

        Console.WriteLine();
        string modeTag = engineOptions.DryRun ? "[DRY-RUN COMPLETE]" : "[CLEANUP COMPLETE]";
        CliOutput.WriteColored($"  {modeTag} Reclaimed {CleanItemModel.FormatBytes(totalCleanedBytes)} across {totalCleanedFiles:N0} items in {sw.Elapsed.TotalSeconds:N1}s.\n", ConsoleColor.Green, opts.UseColor);
        if (totalSkippedLocked > 0)
        {
            CliOutput.WriteColored($"  [GUARDRAIL] Safely bypassed {totalSkippedLocked:N0} files currently locked by active processes/services.\n", ConsoleColor.Cyan, opts.UseColor);
        }

        return exitCode;
    }
}
