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
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli.Commands;

internal static class SystemCommands
{
    internal static async Task<int> ExecuteStatusAsync(CliOptions opts)
    {
        var telemetryService = new SystemTelemetryService();
        var vitals = await telemetryService.SampleTelemetryAsync();
        bool isAdmin = NativeMethods.IsRunningAsAdministrator();
        var targetProfiles = UserProfileResolver.GetTargetUserProfiles(includeAllProfiles: isAdmin);

        if (opts.Json)
        {
            var payload = new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "status",
                version = Program.CliVersion,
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
            Console.WriteLine(JsonSerializer.Serialize(payload, CliOutput.JsonOptions));
            return 0;
        }

        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — SYSTEM & SERVER TELEMETRY\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  Host / OS        : {Environment.MachineName} ({RuntimeInformation.OSDescription})");
        Console.WriteLine($"  Execution Context: {Environment.UserDomainName}\\{Environment.UserName} ({(isAdmin ? "Administrator / Elevated" : "Standard User")})");
        Console.WriteLine($"  User Profiles    : {targetProfiles.Count} profile(s) accessible");
        Console.WriteLine($"  Processor (CPU)  : {vitals.CpuName} ({Environment.ProcessorCount} logical cores) @ {vitals.CpuUsagePercent:N1}% load");
        Console.WriteLine($"  Physical Memory  : {vitals.FormattedRamUsed} / {vitals.FormattedRamTotal} ({vitals.RamUsagePercent}% utilized)");
        Console.WriteLine();
        CliOutput.WriteColored("  LOGICAL STORAGE VOLUMES:\n", ConsoleColor.White, opts.UseColor);
        Console.WriteLine("  --------------------------------------------------------------------------------");
        Console.WriteLine($"  {"Drive",-8} {"Label",-18} {"FS",-8} {"Total Size",14} {"Free Space",14} {"Used %",10}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var d in vitals.Drives)
        {
            ConsoleColor rowColor = d.UsagePercent >= 90 ? ConsoleColor.Red : (d.UsagePercent >= 80 ? ConsoleColor.Yellow : ConsoleColor.Gray);
            CliOutput.WriteColored($"  {d.DriveLetter,-8} {CliOutput.Truncate(d.VolumeLabel, 17),-18} {d.FileSystem,-8} {d.FormattedTotal,14} {d.FormattedFree,14} {d.UsagePercent,9:N1}%\n", rowColor, opts.UseColor);
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        return 0;
    }

    internal static int ExecuteModulesList(CliOptions opts)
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
            Console.WriteLine(JsonSerializer.Serialize(payload, CliOutput.JsonOptions));
            return 0;
        }

        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — AVAILABLE STORAGE MODULES\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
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

    internal static async Task<int> ExecuteStartupAsync(CliOptions opts, CancellationToken ct)
    {
        var service = new StartupService();
        var items = await service.GetStartupItemsAsync(ct);

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "startup",
                version = Program.CliVersion,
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
            }, CliOutput.JsonOptions));
            return 0;
        }

        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — STARTUP BOOT ACCELERATOR AUDIT\n", ConsoleColor.Cyan, opts.UseColor);
        CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  {"State",-10} {"Impact",-10} {"Source",-26} {"Name"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var i in items)
        {
            string state = i.IsEnabled ? "[ENABLED]" : "[DISABLED]";
            ConsoleColor c = i.IsEnabled ? (i.StartupImpact == "High" ? ConsoleColor.Yellow : ConsoleColor.Green) : ConsoleColor.DarkGray;
            CliOutput.WriteColored($"  {state,-10} {i.StartupImpact,-10} {CliOutput.Truncate(i.SourceType, 25),-26} {i.Name}\n", c, opts.UseColor);
        }
        return 0;
    }

    internal static async Task<int> ExecuteDriversAsync(CliOptions opts, CancellationToken ct)
    {
        if (!opts.Json)
        {
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — CERTIFIED WHQL DRIVER INVENTORY\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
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
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "drivers",
                version = Program.CliVersion,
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
            }, CliOutput.JsonOptions));
            return 0;
        }

        Console.WriteLine($"  {"Category",-12} {"WHQL",-6} {"Version",-18} {"Date",-12} {"Device Name"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var d in drivers.Take(40))
        {
            string whql = d.IsWhqlCertified ? "Yes" : "No";
            Console.WriteLine($"  {d.Category,-12} {whql,-6} {CliOutput.Truncate(d.DriverVersion, 17),-18} {CliOutput.Truncate(d.DriverDate, 11),-12} {d.DeviceName}");
        }
        if (opts.CheckWhql)
        {
            Console.WriteLine("  --------------------------------------------------------------------------------");
            CliOutput.WriteColored($"  Pending Official Microsoft WHQL Driver Updates: {updates.Count}\n", updates.Count > 0 ? ConsoleColor.Yellow : ConsoleColor.Green, opts.UseColor);
        }
        return 0;
    }

    /// <summary>
    /// Strictly read-only software inventory (Win32 registry + optional Store/AppX).
    /// Never executes uninstall strings or mutates registry/filesystem state.
    /// </summary>
    internal static async Task<int> ExecuteAppsAsync(CliOptions opts, CancellationToken ct)
    {
        bool isSystem = false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            isSystem = identity.IsSystem;
        }
        catch
        {
            isSystem = false;
        }

        bool includeStoreApps = !opts.NoStore && !isSystem;

        if (!opts.Json)
        {
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — READ-ONLY SOFTWARE INVENTORY\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            if (!Console.IsOutputRedirected)
            {
                Console.Write("\r  [SCANNING] Enumerating installed software...   ");
            }
        }

        var service = new AppManagerService();
        var apps = await service.GetInstalledApplicationsAsync(includeStoreApps, ct);
        ct.ThrowIfCancellationRequested();

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalEstimatedBytes = apps.Sum(a => Math.Max(0L, a.EstimatedSizeBytes));

        if (opts.Json)
        {
            // Intentionally omits raw UninstallString/QuietUninstallString so inventory output is never passed to elevated execution.
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "apps",
                version = Program.CliVersion,
                timestampUtc = DateTime.UtcNow,
                machineName = Environment.MachineName,
                isElevated = NativeMethods.IsRunningAsAdministrator(),
                includeStoreApps,
                totalApps = apps.Count,
                totalEstimatedBytes,
                formattedEstimatedBytes = CleanItemModel.FormatBytes(totalEstimatedBytes),
                applications = apps.Select(a => new
                {
                    displayName = a.DisplayName,
                    displayVersion = a.DisplayVersion,
                    publisher = a.Publisher,
                    installDate = a.InstallDate,
                    estimatedSizeBytes = a.EstimatedSizeBytes,
                    formattedSize = a.FormattedSize,
                    category = a.Category,
                    isPackagedApp = a.IsPackagedApp,
                    isPerUserEntry = a.IsPerUserEntry,
                    installLocation = a.InstallLocation
                })
            }, CliOutput.JsonOptions));
            return 0;
        }

        Console.WriteLine($"  {"Name",-34} {"Version",-14} {"Scope",-10} {"Size",12}  {"Publisher"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var app in apps.Take(60))
        {
            string scope = app.IsPackagedApp ? "Store" : (app.IsPerUserEntry ? "User" : "Machine");
            Console.WriteLine($"  {CliOutput.Truncate(app.DisplayName, 33),-34} {CliOutput.Truncate(app.DisplayVersion, 13),-14} {scope,-10} {app.FormattedSize,12}  {CliOutput.Truncate(app.Publisher, 22)}");
        }
        if (apps.Count > 60)
        {
            Console.WriteLine($"  ... and {apps.Count - 60:N0} more application(s). Use '--json' for the complete inventory.");
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        CliOutput.WriteColored($"  Total: {apps.Count:N0} application(s) (~{CleanItemModel.FormatBytes(totalEstimatedBytes)}) | Store Apps: {(includeStoreApps ? "Included" : "Skipped")}\n", ConsoleColor.Green, opts.UseColor);
        return 0;
    }
}
