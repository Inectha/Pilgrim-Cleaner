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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Modules;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli;

public static class Program
{
    public static readonly string CliVersion = LuminaCleaner.AppInfo.Version;
    public const int JsonSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        bool wantsJson = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase) || a.Equals("-j", StringComparison.OrdinalIgnoreCase));
        bool wantsEventLog = args.Any(a => a.Equals("--event-log", StringComparison.OrdinalIgnoreCase));
        CancellationTokenSource? timeoutCts = null;

        try
        {
            if (args.Length == 0)
            {
                return TerminalManual.RenderManual("overview", !Console.IsOutputRedirected);
            }

            string command = args[0].Trim().ToLowerInvariant();
            if (command is "--version" or "-v" or "version")
            {
                Console.WriteLine($"Pilgrim Cleaner CLI v{CliVersion} (.NET {Environment.Version} / {RuntimeInformation.OSDescription})");
                return 0;
            }

            if (command is "--help" or "-h" or "/?" or "help")
            {
                string? topic = args.Length > 1 ? args[1] : "overview";
                return TerminalManual.RenderManual(topic, !Console.IsOutputRedirected);
            }

            if (command is "man" or "manual")
            {
                bool useColor = !Console.IsOutputRedirected && !args.Any(a => a.Equals("--no-color", StringComparison.OrdinalIgnoreCase));
                string? topic = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : "overview";
                return TerminalManual.RenderManual(topic, useColor);
            }

            if (!TryParseArguments(args, out var parsed, out string? parseError))
            {
                WriteCliError(parsed.Json || wantsJson, parseError ?? "Invalid command-line arguments.", 4, parsed.UseColor);
                if (!parsed.Json && !wantsJson)
                {
                    Console.Error.WriteLine("Run 'pilgrim man' or 'pilgrim --help' for usage instructions.");
                }
                return 4;
            }

            CancellationToken effectiveToken = cts.Token;
            if (parsed.TimeoutSeconds.HasValue)
            {
                timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(parsed.TimeoutSeconds.Value));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, timeoutCts.Token);
                effectiveToken = linked.Token;
                int result = await DispatchCommandAsync(parsed, effectiveToken);
                effectiveToken.ThrowIfCancellationRequested();
                return result;
            }

            return await DispatchCommandAsync(parsed, effectiveToken);
        }
        catch (OperationCanceledException) when (timeoutCts is not null && timeoutCts.IsCancellationRequested && !cts.IsCancellationRequested)
        {
            const string msg = "Operation timed out (--timeout limit exceeded).";
            if (wantsEventLog)
            {
                EventLogService.WriteEvent(EventLogService.EventIdExecutionError, EventLogEntryType.Error, msg);
            }
            WriteCliError(wantsJson, msg, 5, !Console.IsOutputRedirected);
            return 5;
        }
        catch (OperationCanceledException)
        {
            if (wantsJson)
            {
                WriteCliError(true, "Operation aborted by user signal (Ctrl+C).", 10, false);
            }
            else
            {
                Console.Error.WriteLine("\n[CANCELLED] Operation aborted by user signal (Ctrl+C).");
            }
            return 10;
        }
        catch (Exception ex)
        {
            if (wantsEventLog)
            {
                EventLogService.WriteEvent(
                    EventLogService.EventIdExecutionError,
                    EventLogEntryType.Error,
                    $"Unhandled CLI execution error: {ex.Message}");
            }

            if (wantsJson)
            {
                WriteCliError(true, ex.Message, 10, false);
            }
            else
            {
                Console.Error.WriteLine($"[FATAL ERROR] {ex.Message}");
            }
            return 10;
        }
        finally
        {
            timeoutCts?.Dispose();
        }
    }

    private static Task<int> DispatchCommandAsync(CliOptions parsed, CancellationToken ct) =>
        parsed.Command switch
        {
            "audit" or "scan" => ExecuteAuditAsync(parsed, ct),
            "clean" or "purge" => ExecuteCleanAsync(parsed, ct),
            "status" or "vitals" or "info" => ExecuteStatusAsync(parsed),
            "modules" or "list" => Task.FromResult(ExecuteModulesList(parsed)),
            "duplicates" or "dupes" => ExecuteDuplicatesAsync(parsed, ct),
            "spacelens" or "large" => ExecuteSpaceLensAsync(parsed, ct),
            "startup" or "boot" => ExecuteStartupAsync(parsed, ct),
            "drivers" or "whql" => ExecuteDriversAsync(parsed, ct),
            _ => Task.FromResult(UnknownCommand(parsed.Command, parsed.Json, parsed.UseColor))
        };

    private static async Task<int> ExecuteAuditAsync(CliOptions opts, CancellationToken ct)
    {
        var engine = new EngineService();
        var policy = EnterprisePolicyService.Load();
        var engineOptions = BuildEngineOptions(opts, policy);

        if (engineOptions.AllProfiles && !NativeMethods.IsRunningAsAdministrator())
        {
            WriteCliError(opts.Json, "Elevation Required: '--all-profiles' requires running from an elevated Administrator or SYSTEM shell.", 3, opts.UseColor);
            return 3;
        }

        if (!ConfigureModules(engine, opts, engineOptions, out string? modError, policy))
        {
            WriteCliError(opts.Json, modError!, 4, opts.UseColor);
            return 4;
        }

        if (!opts.Json)
        {
            RenderBanner("STORAGE AUDIT (NON-DESTRUCTIVE)", opts, engineOptions);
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
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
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
            AppendLogFile(opts.LogFile!, "AUDIT", engineOptions, totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
        }

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = JsonSchemaVersion,
                command = "audit",
                version = CliVersion,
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
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return exitCode;
        }

        RenderAuditTable(engine.Modules.Where(m => m.IsEnabled), totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed, opts.UseColor);

        if (thresholdExceeded)
        {
            Console.WriteLine();
            WriteColored($"  [ALERT] Recoverable storage ({CleanItemModel.FormatBytes(totalRecoverableBytes)}) exceeds threshold ({opts.FailThresholdGb:N1} GB). Returning exit code 2.\n", ConsoleColor.Yellow, opts.UseColor);
        }

        return exitCode;
    }

    private static async Task<int> ExecuteCleanAsync(CliOptions opts, CancellationToken ct)
    {
        var engine = new EngineService();
        var policy = EnterprisePolicyService.Load();
        var engineOptions = BuildEngineOptions(opts, policy);

        if (engineOptions.AllProfiles && !NativeMethods.IsRunningAsAdministrator())
        {
            WriteCliError(opts.Json, "Elevation Required: '--all-profiles' requires running from an elevated Administrator or SYSTEM shell.", 3, opts.UseColor);
            return 3;
        }

        if (!ConfigureModules(engine, opts, engineOptions, out string? modError, policy))
        {
            WriteCliError(opts.Json, modError!, 4, opts.UseColor);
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
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            schemaVersion = JsonSchemaVersion,
                            command = "clean",
                            version = CliVersion,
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
                        }, JsonOptions));
                    }
                    else
                    {
                        WriteColored($"  [SKIPPED] System drive ({sysRoot}) has {availableFreeGb:N1} GB free (>= --min-free-gb {opts.MinFreeGb.Value:N1} GB). Cleanup not required.\n", ConsoleColor.Green, opts.UseColor);
                    }
                    return 0;
                }
            }
        }

        if (!opts.Json)
        {
            RenderBanner(engineOptions.DryRun ? "STORAGE CLEANUP (DRY-RUN SIMULATION)" : "STORAGE CLEANUP & PURGE", opts, engineOptions);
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
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalRecoverableBytes = scanResults.Sum(r => r.TotalBytes);
        int totalRecoverableFiles = scanResults.Sum(r => r.Items.Count(i => i.Status == CleanItemStatus.Scanned));
        long totalProtectedBytes = scanResults.Sum(r => r.SkippedBytes);
        int totalProtectedFiles = scanResults.Sum(r => r.SkippedCount);

        if (!opts.Json)
        {
            RenderAuditTable(engine.Modules.Where(m => m.IsEnabled), totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed, opts.UseColor);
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
                AppendLogFile(opts.LogFile!, engineOptions.DryRun ? "DRY-RUN" : "CLEAN", engineOptions, 0L, 0, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
            }

            if (opts.Json)
            {
                var emptyPayload = new
                {
                    schemaVersion = JsonSchemaVersion,
                    command = "clean",
                    version = CliVersion,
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
                Console.WriteLine(JsonSerializer.Serialize(emptyPayload, JsonOptions));
            }
            else
            {
                Console.WriteLine();
                WriteColored("  [OK] System storage is already clean. No eligible files to purge.\n", ConsoleColor.Green, opts.UseColor);
            }
            return 0;
        }

        // Interactive confirmation unless --force / -y or --dry-run is specified.
        // --json alone used to skip this prompt, so a "machine-readable preview" deleted files.
        if (!opts.Force && !engineOptions.DryRun)
        {
            if (Console.IsInputRedirected || opts.Json)
            {
                WriteCliError(opts.Json, "Unattended or --json session detected without '--force' (-y) or '--dry-run'. Aborting to prevent unintended deletion.", 4, opts.UseColor);
                return 4;
            }

            Console.WriteLine();
            WriteColored($"  Proceed with purging {totalRecoverableFiles:N0} files ({CleanItemModel.FormatBytes(totalRecoverableBytes)})? [y/N]: ", ConsoleColor.Yellow, opts.UseColor);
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
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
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
            AppendLogFile(opts.LogFile!, engineOptions.DryRun ? "DRY-RUN" : "CLEAN", engineOptions, totalCleanedBytes, totalCleanedFiles, totalProtectedBytes, totalProtectedFiles, sw.Elapsed);
        }

        int exitCode = opts.DetailedExitCode && totalCleanedBytes > 0 ? 1 : 0;

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = JsonSchemaVersion,
                command = "clean",
                version = CliVersion,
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
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return exitCode;
        }

        Console.WriteLine();
        string modeTag = engineOptions.DryRun ? "[DRY-RUN COMPLETE]" : "[CLEANUP COMPLETE]";
        WriteColored($"  {modeTag} Reclaimed {CleanItemModel.FormatBytes(totalCleanedBytes)} across {totalCleanedFiles:N0} items in {sw.Elapsed.TotalSeconds:N1}s.\n", ConsoleColor.Green, opts.UseColor);
        if (totalSkippedLocked > 0)
        {
            WriteColored($"  [GUARDRAIL] Safely bypassed {totalSkippedLocked:N0} files currently locked by active processes/services.\n", ConsoleColor.Cyan, opts.UseColor);
        }

        return exitCode;
    }

    private static async Task<int> ExecuteStatusAsync(CliOptions opts)
    {
        var telemetryService = new SystemTelemetryService();
        var vitals = await telemetryService.SampleTelemetryAsync();
        bool isAdmin = NativeMethods.IsRunningAsAdministrator();
        var targetProfiles = UserProfileResolver.GetTargetUserProfiles(includeAllProfiles: isAdmin);

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = JsonSchemaVersion,
                command = "status",
                version = CliVersion,
                policyEnforced = EnterprisePolicyService.Load().PolicyEnforced,
                computerName = Environment.MachineName,
                osDescription = RuntimeInformation.OSDescription,
                userName = Environment.UserName,
                isAdministrator = isAdmin,
                discoveredUserProfiles = targetProfiles.Count,
                cpu = new
                {
                    name = vitals.CpuName,
                    cores = Environment.ProcessorCount,
                    coresDescription = vitals.CpuCoresDescription,
                    usagePercent = Math.Round(vitals.CpuUsagePercent, 1)
                },
                memory = new
                {
                    totalBytes = vitals.RamTotalBytes,
                    usedBytes = vitals.RamUsedBytes,
                    availableBytes = vitals.RamAvailableBytes,
                    usagePercent = vitals.RamUsagePercent,
                    formattedUsed = vitals.FormattedRamUsed,
                    formattedTotal = vitals.FormattedRamTotal
                },
                drives = vitals.Drives.Select(d => new
                {
                    name = d.DriveLetter,
                    label = d.VolumeLabel,
                    fileSystem = d.FileSystem,
                    totalBytes = d.TotalSizeBytes,
                    freeBytes = d.FreeSizeBytes,
                    usedBytes = d.UsedSizeBytes,
                    usagePercent = Math.Round(d.UsagePercent, 1),
                    formattedFree = d.FormattedFree,
                    formattedTotal = d.FormattedTotal
                })
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — SYSTEM & SERVER TELEMETRY\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  Host / OS        : {Environment.MachineName} ({RuntimeInformation.OSDescription})");
        Console.WriteLine($"  Execution Context: {Environment.UserDomainName}\\{Environment.UserName} ({(isAdmin ? "Administrator / Elevated" : "Standard User")})");
        Console.WriteLine($"  User Profiles    : {targetProfiles.Count} profile(s) accessible");
        Console.WriteLine($"  Processor (CPU)  : {vitals.CpuName} ({Environment.ProcessorCount} logical cores) @ {vitals.CpuUsagePercent:N1}% load");
        Console.WriteLine($"  Physical Memory  : {vitals.FormattedRamUsed} / {vitals.FormattedRamTotal} ({vitals.RamUsagePercent}% utilized)");
        Console.WriteLine();
        WriteColored("  LOGICAL STORAGE VOLUMES:\n", ConsoleColor.White, opts.UseColor);
        Console.WriteLine("  --------------------------------------------------------------------------------");
        Console.WriteLine($"  {"Drive",-8} {"Label",-18} {"FS",-8} {"Total Size",14} {"Free Space",14} {"Used %",10}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var d in vitals.Drives)
        {
            ConsoleColor rowColor = d.UsagePercent >= 90 ? ConsoleColor.Red : (d.UsagePercent >= 80 ? ConsoleColor.Yellow : ConsoleColor.Gray);
            WriteColored($"  {d.DriveLetter,-8} {Truncate(d.VolumeLabel, 17),-18} {d.FileSystem,-8} {d.FormattedTotal,14} {d.FormattedFree,14} {d.UsagePercent,9:N1}%\n", rowColor, opts.UseColor);
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        return 0;
    }

    private static int ExecuteModulesList(CliOptions opts)
    {
        var engine = new EngineService();
        if (opts.Json)
        {
            var payload = engine.Modules.Select(m => new
            {
                id = m.Id,
                name = m.Name,
                category = m.Category.ToString(),
                requiresElevation = m.RequiresElevation,
                elevationAvailable = m.IsElevationAvailable,
                description = m.Description,
                securityNotice = m.SecurityNotice
            });
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return 0;
        }

        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — AVAILABLE STORAGE MODULES\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  {"Module ID",-24} {"Admin Req",-11} {"Module Name"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var m in engine.Modules)
        {
            string adminTag = m.RequiresElevation ? "Yes" : "No";
            Console.WriteLine($"  {m.Id,-24} {adminTag,-11} {m.Name}");
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        Console.WriteLine("  Tip: Filter modules via '--modules system_temp,server_logs' or '--exclude browser_cache'");
        return 0;
    }

    internal static EngineOptions BuildEngineOptions(CliOptions opts, EnterprisePolicyModel? policy = null)
    {
        policy ??= EnterprisePolicyService.Load();
        double effectiveMinAge = policy.MinAgeHoursFloor.HasValue
            ? Math.Max(opts.MinAgeHours, policy.MinAgeHoursFloor.Value)
            : opts.MinAgeHours;

        var mergedExclusions = opts.ExcludedPaths.ToList();
        if (policy.ExcludedPaths.Count > 0)
        {
            mergedExclusions.AddRange(policy.ExcludedPaths);
        }

        CleanupProfile effectiveProfile = policy.EnforcedProfile ?? opts.Profile;
        return new EngineOptions
        {
            HeadlessMode = true,
            DryRun = opts.DryRun,
            AllProfiles = opts.AllProfiles || effectiveProfile == CleanupProfile.Rds,
            AgeSafetyBuffer = TimeSpan.FromHours(effectiveMinAge),
            ServerLogRetention = TimeSpan.FromDays(opts.ServerLogDays),
            Profile = effectiveProfile,
            ExcludedPaths = mergedExclusions
        };
    }

    internal static bool IsDriveRootPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return false;
            return string.Equals(
                Path.TrimEndingDirectorySeparator(full),
                Path.TrimEndingDirectorySeparator(root),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<int> ExecuteDuplicatesAsync(CliOptions opts, CancellationToken ct)
    {
        var service = new DuplicatesService();
        var roots = opts.TargetPaths.Count > 0
            ? opts.TargetPaths
            : [
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads",
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
              ];

        if (!opts.Json)
        {
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — SHA-256 DUPLICATE FILE AUDITOR\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            Console.WriteLine($"  Target Paths     : {string.Join(", ", roots)}");
            foreach (string r in roots.Where(IsDriveRootPath))
            {
                WriteColored($"  [WARNING] Scanning drive root '{r}' may take several minutes on large volumes.\n", ConsoleColor.DarkYellow, opts.UseColor);
            }
        }

        IProgress<int>? progress = (!opts.Json && !Console.IsOutputRedirected)
            ? new Progress<int>(count => Console.Write($"\r  [SCANNING] {count:N0} candidate files checked...   "))
            : null;

        var groups = await service.FindDuplicatesAsync(roots, progress, ct);

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
        }

        int recycledFiles = 0;
        long recycledBytes = 0;

        if (opts.RecycleDuplicates && groups.Count > 0 && !opts.DryRun && !opts.Force)
        {
            int toRecycle = groups.Sum(g => g.RedundantCopies);
            if (Console.IsInputRedirected || opts.Json)
            {
                WriteCliError(opts.Json, "Recycling duplicates needs confirmation. Add '--force' (-y) for unattended runs, or '--dry-run' to preview.", 4, opts.UseColor);
                return 4;
            }

            WriteColored($"  Move {toRecycle:N0} duplicate files ({CleanItemModel.FormatBytes(groups.Sum(g => g.WastedBytes))}) to the Recycle Bin, keeping the {opts.KeepStrategy} copy? [y/N]: ", ConsoleColor.Yellow, opts.UseColor);
            string? response = Console.ReadLine()?.Trim();
            if (!string.Equals(response, "y", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(response, "yes", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("  [ABORTED] No files were moved.");
                return 0;
            }
        }

        int plannedRecycleFiles = 0;
        long plannedRecycleBytes = 0;

        foreach (var group in groups)
        {
            var ordered = opts.KeepStrategy.Equals("newest", StringComparison.OrdinalIgnoreCase)
                ? group.Copies.OrderByDescending(c => c.LastModified).ToList()
                : group.Copies.OrderBy(c => c.LastModified).ToList();

            // Always sync IsOriginal with the selected --keep strategy for both JSON and table output.
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].IsOriginal = (i == 0);
            }

            if (opts.RecycleDuplicates)
            {
                for (int i = 1; i < ordered.Count; i++)
                {
                    if (opts.DryRun)
                    {
                        plannedRecycleFiles++;
                        plannedRecycleBytes += ordered[i].SizeBytes;
                    }
                    else if (service.RecycleDuplicate(ordered[i].FullPath, ordered[0].FullPath))
                    {
                        recycledFiles++;
                        recycledBytes += ordered[i].SizeBytes;
                    }
                }
            }
        }

        long totalWasted = groups.Sum(g => g.WastedBytes);
        int totalRedundant = groups.Sum(g => g.RedundantCopies);

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonSchemaVersion,
                command = "duplicates",
                version = CliVersion,
                scannedPaths = roots,
                duplicateGroups = groups.Count,
                totalRedundantFiles = totalRedundant,
                totalWastedBytes = totalWasted,
                formattedWastedBytes = CleanItemModel.FormatBytes(totalWasted),
                dryRun = opts.DryRun,
                recycled = opts.RecycleDuplicates && !opts.DryRun,
                keepStrategy = opts.KeepStrategy,
                recycledFiles,
                recycledBytes,
                plannedRecycleFiles,
                plannedRecycleBytes,
                groups = groups.Select(g => new
                {
                    sha256 = g.FileHash,
                    sizeBytes = g.SizeBytes,
                    wastedBytes = g.WastedBytes,
                    copies = g.Copies.Select(c => new
                    {
                        fullPath = c.FullPath,
                        lastModified = c.LastModified,
                        isOriginal = c.IsOriginal
                    })
                })
            }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"  Duplicate Groups : {groups.Count:N0} ({totalRedundant:N0} redundant copies | {CleanItemModel.FormatBytes(totalWasted)} wasted)");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var g in groups.Take(25))
        {
            WriteColored($"  [SHA256: {g.ShortHash}] {g.SampleFileName} ({g.TotalCopies} copies, {g.FormattedWastedBytes} wasted)\n", ConsoleColor.White, opts.UseColor);
            foreach (var c in g.Copies)
            {
                Console.WriteLine($"      {(c.IsOriginal ? "[KEEP]" : "[DUPE]")} {c.FullPath} ({c.FormattedDate})");
            }
        }
        if (opts.RecycleDuplicates)
        {
            if (opts.DryRun)
            {
                WriteColored($"\n  [DRY-RUN] Would send {plannedRecycleFiles:N0} duplicate files ({CleanItemModel.FormatBytes(plannedRecycleBytes)}) to Windows Recycle Bin (kept {opts.KeepStrategy}). Zero files were moved.\n", ConsoleColor.Cyan, opts.UseColor);
            }
            else
            {
                WriteColored($"\n  [RECYCLED] Sent {recycledFiles:N0} duplicate files ({CleanItemModel.FormatBytes(recycledBytes)}) to Windows Recycle Bin (kept {opts.KeepStrategy}).\n", ConsoleColor.Green, opts.UseColor);
            }
        }
        return 0;
    }

    private static async Task<int> ExecuteSpaceLensAsync(CliOptions opts, CancellationToken ct)
    {
        var service = new SpaceLensService();
        var roots = opts.TargetPaths.Count > 0
            ? opts.TargetPaths
            : [
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads",
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
              ];

        long minBytes = (long)(opts.MinSizeMb * 1024.0 * 1024.0);

        if (!opts.Json)
        {
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — SPACE LENS LARGE FILE EXPLORER (>={opts.MinSizeMb:N0} MB)\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            Console.WriteLine($"  Target Paths     : {string.Join(", ", roots)}");
            foreach (string r in roots.Where(IsDriveRootPath))
            {
                WriteColored($"  [WARNING] Scanning drive root '{r}' may take several minutes on large volumes.\n", ConsoleColor.DarkYellow, opts.UseColor);
            }
        }

        IProgress<int>? progress = (!opts.Json && !Console.IsOutputRedirected)
            ? new Progress<int>(count => Console.Write($"\r  [SCANNING] {count:N0} large files found so far...   "))
            : null;

        var items = (await service.ScanLibrariesAsync(roots, minBytes, progress, ct))
            .OrderByDescending(i => i.SizeBytes)
            .ToList();

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalBytes = items.Sum(i => i.SizeBytes);

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonSchemaVersion,
                command = "spacelens",
                version = CliVersion,
                scannedPaths = roots,
                minSizeMb = opts.MinSizeMb,
                filesFound = items.Count,
                totalBytes,
                formattedTotalBytes = CleanItemModel.FormatBytes(totalBytes),
                items = items.Take(100).Select(i => new
                {
                    fileName = i.FileName,
                    fullPath = i.FullPath,
                    sizeBytes = i.SizeBytes,
                    formattedSize = i.FormattedSize,
                    category = i.FileCategory,
                    ageDays = i.AgeDays,
                    lastModified = i.LastModified
                })
            }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"  {"Size",14}  {"Age (Days)",10}  {"Category",-20}  {"Full Path"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var item in items.Take(30))
        {
            Console.WriteLine($"  {item.FormattedSize,14}  {item.AgeDays,10:N0}  {Truncate(item.FileCategory, 19),-20}  {item.FullPath}");
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        WriteColored($"  Found {items.Count:N0} large files totaling {CleanItemModel.FormatBytes(totalBytes)}.\n", ConsoleColor.Green, opts.UseColor);
        return 0;
    }

    private static async Task<int> ExecuteStartupAsync(CliOptions opts, CancellationToken ct)
    {
        var service = new StartupService();
        var items = await service.GetStartupItemsAsync(ct);

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonSchemaVersion,
                command = "startup",
                version = CliVersion,
                totalItems = items.Count,
                enabledItems = items.Count(i => i.IsEnabled),
                items = items.Select(i => new
                {
                    name = i.Name,
                    publisher = i.Publisher,
                    source = i.SourceType,
                    enabled = i.IsEnabled,
                    impact = i.StartupImpact,
                    command = i.Command
                })
            }, JsonOptions));
            return 0;
        }

        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — STARTUP BOOT ACCELERATOR AUDIT\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  {"State",-10} {"Impact",-10} {"Source",-26} {"Name"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var i in items)
        {
            string state = i.IsEnabled ? "[ENABLED]" : "[DISABLED]";
            ConsoleColor c = i.IsEnabled ? (i.StartupImpact == "High" ? ConsoleColor.Yellow : ConsoleColor.Green) : ConsoleColor.DarkGray;
            WriteColored($"  {state,-10} {i.StartupImpact,-10} {Truncate(i.SourceType, 25),-26} {i.Name}\n", c, opts.UseColor);
        }
        return 0;
    }

    private static async Task<int> ExecuteDriversAsync(CliOptions opts, CancellationToken ct)
    {
        if (!opts.Json)
        {
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — CERTIFIED WHQL DRIVER INVENTORY\n", ConsoleColor.Cyan, opts.UseColor);
            WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            if (!Console.IsOutputRedirected)
            {
                Console.Write("\r  [SCANNING] Enumerating installed PnP drivers...   ");
            }
        }

        var service = new DriverHealthService();
        var drivers = await service.GetInstalledDriversAsync(ct);
        List<DriverUpdateModel> updates = [];

        if (opts.CheckWhql)
        {
            if (!opts.Json && !Console.IsOutputRedirected)
            {
                Console.Write("\r  [WHQL] Querying Microsoft Windows Update catalog for certified drivers...   ");
            }
            updates = await service.CheckWhqlUpdatesAsync(ct);
            service.CorrelateDriversWithUpdates(drivers, updates);
        }

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', GetSafeConsoleWidth() - 1) + "\r");
        }

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonSchemaVersion,
                command = "drivers",
                version = CliVersion,
                totalDrivers = drivers.Count,
                whqlCertifiedCount = drivers.Count(d => d.IsWhqlCertified),
                pendingWhqlUpdates = updates.Count,
                updates = updates.Select(u => new
                {
                    title = u.Title,
                    provider = u.DriverProvider,
                    version = u.DriverVersion,
                    releaseDate = u.DriverVerDate
                }),
                drivers = drivers.Select(d => new
                {
                    deviceName = d.DeviceName,
                    category = d.Category.ToString(),
                    version = d.DriverVersion,
                    date = d.DriverDate,
                    signer = d.Signer,
                    whqlCertified = d.IsWhqlCertified,
                    hasPendingUpdate = d.HasPendingUpdate
                })
            }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"  {"Category",-12} {"WHQL",-6} {"Version",-18} {"Date",-12} {"Device Name"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var d in drivers.Take(40))
        {
            string whql = d.IsWhqlCertified ? "Yes" : "No";
            Console.WriteLine($"  {d.Category,-12} {whql,-6} {Truncate(d.DriverVersion, 17),-18} {Truncate(d.DriverDate, 11),-12} {d.DeviceName}");
        }
        if (opts.CheckWhql)
        {
            Console.WriteLine("  --------------------------------------------------------------------------------");
            WriteColored($"  Pending Official Microsoft WHQL Driver Updates: {updates.Count}\n", updates.Count > 0 ? ConsoleColor.Yellow : ConsoleColor.Green, opts.UseColor);
        }
        return 0;
    }

    internal static bool ConfigureModules(EngineService engine, CliOptions opts, EngineOptions engineOptions, out string? error, EnterprisePolicyModel? policy = null)
    {
        error = null;
        policy ??= EnterprisePolicyService.Load();
        var validIds = engine.Modules.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 1. Apply profile defaults first (and capture enforced-profile allowlist if HKLM enforces a profile)
        HashSet<string>? enforcedProfileAllowed = null;
        if (engineOptions.Profile != CleanupProfile.Default)
        {
            engine.ApplyProfile(engineOptions);
            if (policy.EnforcedProfile.HasValue)
            {
                enforcedProfileAllowed = engine.Modules
                    .Where(m => m.IsEnabled)
                    .Select(m => m.Id)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
        }
        else
        {
            // By default in CLI, DISM component store is opt-in via --include-dism because it takes minutes
            foreach (var m in engine.Modules)
            {
                if (m.Id == "dism_component_store")
                    m.IsEnabled = opts.IncludeDism;
                else
                    m.IsEnabled = true;
            }
        }

        if (opts.IncludeDism && (enforcedProfileAllowed == null || enforcedProfileAllowed.Contains("dism_component_store")))
        {
            var dism = engine.Modules.FirstOrDefault(m => m.Id == "dism_component_store");
            if (dism != null) dism.IsEnabled = true;
        }

        // 2. Explicit --modules filter
        if (opts.IncludedModules.Count > 0)
        {
            foreach (var req in opts.IncludedModules)
            {
                if (!validIds.Contains(req))
                {
                    error = $"Unknown module ID '{req}'. Run 'pilgrim modules' to view valid IDs.";
                    return false;
                }
            }
            engine.SetEnabledModules(opts.IncludedModules);
        }

        // 3. Explicit --exclude filter (validate IDs so typos never leave a module silently enabled)
        if (opts.ExcludedModules.Count > 0)
        {
            foreach (var excl in opts.ExcludedModules)
            {
                if (!validIds.Contains(excl))
                {
                    error = $"Unknown module ID '{excl}' in --exclude. Run 'pilgrim modules' to view valid IDs.";
                    return false;
                }
            }

            foreach (var m in engine.Modules)
            {
                if (opts.ExcludedModules.Contains(m.Id))
                {
                    m.IsEnabled = false;
                }
            }
        }

        // 4. Enterprise HKLM policy always takes precedence over CLI flags (never widen enforced profile)
        foreach (var m in engine.Modules)
        {
            if (policy.DisabledModules.Contains(m.Id))
            {
                m.IsEnabled = false;
            }
            else if (enforcedProfileAllowed != null && !enforcedProfileAllowed.Contains(m.Id))
            {
                m.IsEnabled = false;
            }
        }

        return true;
    }

    private static void RenderBanner(string operationTitle, CliOptions opts, EngineOptions engineOptions)
    {
        bool isAdmin = NativeMethods.IsRunningAsAdministrator();
        var profiles = UserProfileResolver.GetTargetUserProfiles(engineOptions.AllProfiles);

        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored($"  PILGRIM CLEANER CLI v{CliVersion} — {operationTitle}\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  Host & Context   : {Environment.MachineName} | {Environment.UserName} ({(isAdmin ? "Elevated Admin" : "Standard User")})");
        Console.WriteLine($"  Active Profile   : {engineOptions.Profile} | Scope: {(engineOptions.AllProfiles ? $"All User Profiles ({profiles.Count} found)" : "Current User Profile")}");
        Console.WriteLine($"  Safety Guardrail : {engineOptions.AgeSafetyBuffer.TotalHours:N0}h temp buffer | {engineOptions.ServerLogRetention.TotalDays:N0}d server log retention");
        Console.WriteLine("----------------------------------------------------------------------------------");
    }

    private static void RenderAuditTable(
        IEnumerable<ICleanerModule> modules,
        long totalRecoverableBytes,
        int totalRecoverableFiles,
        long totalProtectedBytes,
        int totalProtectedFiles,
        TimeSpan elapsed,
        bool useColor)
    {
        Console.WriteLine($"  {"Module ID",-22} {"Module Name",-32} {"Files",8} {"Recoverable",14}");
        Console.WriteLine("  --------------------------------------------------------------------------------");

        foreach (var m in modules)
        {
            if (m.RequiresElevation && !m.IsElevationAvailable)
            {
                WriteColored($"  {m.Id,-22} {Truncate(m.Name, 31),-32} {"[SKIP]",8} {"Admin Required",14}\n", ConsoleColor.DarkYellow, useColor);
                continue;
            }

            ConsoleColor color = m.TotalSizeBytes > 0 ? ConsoleColor.White : ConsoleColor.Gray;
            WriteColored($"  {m.Id,-22} {Truncate(m.Name, 31),-32} {m.ItemCount,8:N0} {m.FormattedTotalSize,14}\n", color, useColor);
        }

        Console.WriteLine("  --------------------------------------------------------------------------------");
        WriteColored($"  {"TOTAL RECOVERABLE",-55} {totalRecoverableFiles,8:N0} {CleanItemModel.FormatBytes(totalRecoverableBytes),14}\n", ConsoleColor.Green, useColor);
        WriteColored($"  {"PROTECTED BY SAFETY BUFFER (<24h / Retention)",-55} {totalProtectedFiles,8:N0} {CleanItemModel.FormatBytes(totalProtectedBytes),14}\n", ConsoleColor.Cyan, useColor);
        Console.WriteLine($"  Completed in {elapsed.TotalSeconds:N2}s.");
    }

    private static void AppendLogFile(
        string logFilePath,
        string action,
        EngineOptions options,
        long bytes,
        int files,
        long protectedBytes,
        int protectedFiles,
        TimeSpan elapsed)
    {
        try
        {
            string fullLogPath = Path.GetFullPath(logFilePath);
            if (File.Exists(fullLogPath) && SafeFileOps.IsReparsePoint(fullLogPath))
            {
                Debug.WriteLine($"Refusing to append log file through reparse point: {fullLogPath}");
                return;
            }

            string? dir = Path.GetDirectoryName(fullLogPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                // Validate the nearest existing ancestor BEFORE creating directories so SYSTEM runs
                // cannot create subfolders behind a user-planted junction.
                string? existingAncestor = dir;
                while (!string.IsNullOrEmpty(existingAncestor) && !Directory.Exists(existingAncestor))
                {
                    existingAncestor = Path.GetDirectoryName(existingAncestor);
                }

                if (!string.IsNullOrEmpty(existingAncestor) &&
                    !SafeFileOps.TryResolveTrustedDirectory(existingAncestor, out _, out string? ancestorReason))
                {
                    Debug.WriteLine($"Refusing to create/write log file under untrusted directory '{existingAncestor}': {ancestorReason}");
                    return;
                }

                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                if (!SafeFileOps.TryResolveTrustedDirectory(dir, out _, out string? reason))
                {
                    Debug.WriteLine($"Refusing to write log file into untrusted directory '{dir}': {reason}");
                    return;
                }
            }

            string line = $"{DateTime.UtcNow:O} | {Environment.MachineName} | {action} | Profile={options.Profile} | AllProfiles={options.AllProfiles} | Reclaimed/Recoverable={CleanItemModel.FormatBytes(bytes)} ({files} files) | Protected={CleanItemModel.FormatBytes(protectedBytes)} ({protectedFiles} files) | Elapsed={elapsed.TotalSeconds:N2}s{Environment.NewLine}";
            File.AppendAllText(fullLogPath, line);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to append log file '{logFilePath}': {ex.Message}");
        }
    }

    internal static bool TryParseArguments(string[] args, out CliOptions options, out string? error)
    {
        options = new CliOptions
        {
            Command = args[0].Trim().ToLowerInvariant(),
            UseColor = !Console.IsOutputRedirected
        };
        error = null;

        for (int i = 1; i < args.Length; i++)
        {
            string arg = args[i].Trim();
            string lower = arg.ToLowerInvariant();

            switch (lower)
            {
                case "--json":
                case "-j":
                    options.Json = true;
                    options.UseColor = false;
                    break;

                case "--no-color":
                    options.UseColor = false;
                    break;

                case "--dry-run":
                case "--what-if":
                case "-n":
                    options.DryRun = true;
                    break;

                case "--force":
                case "--yes":
                case "-y":
                case "-f":
                    options.Force = true;
                    break;

                case "--all-profiles":
                case "--all-users":
                    options.AllProfiles = true;
                    break;

                case "--include-dism":
                    options.IncludeDism = true;
                    break;

                case "--event-log":
                    options.WriteEventLog = true;
                    break;

                case "--detailed-exit-code":
                    options.DetailedExitCode = true;
                    break;

                case "--profile":
                case "-p":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --profile (expected: workstation, server-safe, or rds).";
                        return false;
                    }
                    string profVal = args[++i].Trim().ToLowerInvariant();
                    switch (profVal)
                    {
                        case "workstation":
                        case "desktop":
                            options.Profile = CleanupProfile.Workstation;
                            break;
                        case "server-safe":
                        case "server":
                            options.Profile = CleanupProfile.ServerSafe;
                            break;
                        case "rds":
                        case "terminal-server":
                        case "citrix":
                        case "avd":
                            options.Profile = CleanupProfile.Rds;
                            options.AllProfiles = true;
                            break;
                        default:
                            error = $"Unknown profile '{profVal}'. Valid profiles: workstation, server-safe, rds.";
                            return false;
                    }
                    break;

                case "--modules":
                case "-m":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing comma-separated module IDs for --modules.";
                        return false;
                    }
                    foreach (var m in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        options.IncludedModules.Add(m);
                    }
                    break;

                case "--exclude":
                case "-e":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing comma-separated module IDs for --exclude.";
                        return false;
                    }
                    foreach (var m in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        options.ExcludedModules.Add(m);
                    }
                    break;

                case "--min-age":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double hours) || !double.IsFinite(hours) || hours < 0)
                    {
                        error = "Invalid value for --min-age. Expected non-negative finite number of hours (e.g. 24).";
                        return false;
                    }
                    options.MinAgeHours = hours;
                    break;

                case "--server-log-days":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double days) || !double.IsFinite(days) || days < 0)
                    {
                        error = "Invalid value for --server-log-days. Expected non-negative finite number of days (e.g. 14).";
                        return false;
                    }
                    options.ServerLogDays = days;
                    break;

                case "--fail-threshold-gb":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double threshGb) || !double.IsFinite(threshGb) || threshGb <= 0)
                    {
                        error = "Invalid value for --fail-threshold-gb. Expected positive finite number in GB (e.g. 10).";
                        return false;
                    }
                    options.FailThresholdGb = threshGb;
                    break;

                case "--log-file":
                case "-l":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing file path for --log-file.";
                        return false;
                    }
                    options.LogFile = args[++i];
                    break;

                case "--exclude-path":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing comma-separated path patterns for --exclude-path.";
                        return false;
                    }
                    foreach (var p in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        options.ExcludedPaths.Add(p);
                    }
                    break;

                case "--path":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing directory path for --path.";
                        return false;
                    }
                    options.TargetPaths.Add(args[++i]);
                    break;

                case "--keep":
                    if (i + 1 >= args.Length)
                    {
                        error = "Missing value for --keep (expected: oldest or newest).";
                        return false;
                    }
                    options.KeepStrategy = args[++i].Trim().ToLowerInvariant();
                    if (options.KeepStrategy is not ("oldest" or "newest"))
                    {
                        error = $"Invalid value for --keep: '{options.KeepStrategy}' (expected: oldest or newest).";
                        return false;
                    }
                    break;

                case "--recycle":
                    options.RecycleDuplicates = true;
                    break;

                case "--min-size-mb":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double minMb) || !double.IsFinite(minMb) || minMb <= 0)
                    {
                        error = "Invalid value for --min-size-mb. Expected positive finite number in MB (e.g. 50).";
                        return false;
                    }
                    options.MinSizeMb = minMb;
                    break;

                case "--check-whql":
                    options.CheckWhql = true;
                    break;

                case "--timeout":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double timeoutSec) || !double.IsFinite(timeoutSec) || timeoutSec <= 0)
                    {
                        error = "Invalid value for --timeout. Expected positive finite number of seconds (e.g. 300).";
                        return false;
                    }
                    options.TimeoutSeconds = timeoutSec;
                    break;

                case "--min-free-gb":
                    if (i + 1 >= args.Length || !double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out double minFreeGb) || !double.IsFinite(minFreeGb) || minFreeGb <= 0)
                    {
                        error = "Invalid value for --min-free-gb. Expected positive finite number in GB (e.g. 20).";
                        return false;
                    }
                    options.MinFreeGb = minFreeGb;
                    break;

                default:
                    if (!arg.StartsWith('-') && Directory.Exists(arg))
                    {
                        options.TargetPaths.Add(arg);
                        break;
                    }
                    error = $"Unrecognized option '{arg}'.";
                    return false;
            }
        }

        return true;
    }

    private static int UnknownCommand(string cmd, bool json, bool useColor)
    {
        WriteCliError(json, $"Unknown command '{cmd}'. Valid commands: audit, clean, status, modules, duplicates, spacelens, startup, drivers, man.", 4, useColor);
        return 4;
    }

    private static void WriteCliError(bool json, string msg, int exitCode, bool useColor)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonSchemaVersion,
                status = "error",
                exitCode,
                error = msg
            }, JsonOptions));
        }
        else
        {
            WriteError(msg, useColor);
        }
    }

    private static void WriteError(string msg, bool useColor)
    {
        if (useColor)
        {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine($"[ERROR] {msg}");
            Console.ForegroundColor = prev;
        }
        else
        {
            Console.Error.WriteLine($"[ERROR] {msg}");
        }
    }

    private static void WriteColored(string text, ConsoleColor color, bool useColor)
    {
        if (useColor)
        {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.Write(text);
            Console.ForegroundColor = prev;
        }
        else
        {
            Console.Write(text);
        }
    }

    private static int GetSafeConsoleWidth()
    {
        try
        {
            return Math.Max(85, Console.WindowWidth);
        }
        catch
        {
            return 90;
        }
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value[..(maxLength - 2)] + "..";
    }

    internal sealed class CliOptions
    {
        public string Command { get; set; } = "audit";
        public CleanupProfile Profile { get; set; } = CleanupProfile.Default;
        public HashSet<string> IncludedModules { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExcludedModules { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool AllProfiles { get; set; }
        public double MinAgeHours { get; set; } = 24.0;
        public double ServerLogDays { get; set; } = 14.0;
        public bool IncludeDism { get; set; }
        public bool DryRun { get; set; }
        public bool Force { get; set; }
        public bool Json { get; set; }
        public bool WriteEventLog { get; set; }
        public bool DetailedExitCode { get; set; }
        public bool UseColor { get; set; } = true;
        public double? FailThresholdGb { get; set; }
        public string? LogFile { get; set; }
        public List<string> ExcludedPaths { get; } = [];
        public List<string> TargetPaths { get; } = [];
        public string KeepStrategy { get; set; } = "oldest";
        public bool RecycleDuplicates { get; set; }
        public double MinSizeMb { get; set; } = 50.0;
        public bool CheckWhql { get; set; }
        public double? TimeoutSeconds { get; set; }
        public double? MinFreeGb { get; set; }
    }
}
