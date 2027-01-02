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
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Models;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli.Commands;

internal static class DiscoveryCommands
{
    internal static async Task<int> ExecuteDuplicatesAsync(CliOptions opts, CancellationToken ct)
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
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — SHA-256 DUPLICATE FILE AUDITOR\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            Console.WriteLine($"  Target Paths     : {string.Join(", ", roots)}");
            foreach (string r in roots.Where(CliOptionsParser.IsDriveRootPath))
            {
                CliOutput.WriteColored($"  [WARNING] Scanning drive root '{r}' may take several minutes on large volumes.\n", ConsoleColor.DarkYellow, opts.UseColor);
            }
        }

        IProgress<int>? progress = (!opts.Json && !Console.IsOutputRedirected)
            ? new Progress<int>(count => Console.Write($"\r  [SCANNING] {count:N0} candidate files checked...   "))
            : null;

        var groups = await service.FindDuplicatesAsync(roots, progress, ct);

        if (!opts.Json && !Console.IsOutputRedirected)
        {
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        int recycledFiles = 0;
        long recycledBytes = 0;

        if (opts.RecycleDuplicates && groups.Count > 0 && !opts.DryRun && !opts.Force)
        {
            int toRecycle = groups.Sum(g => g.RedundantCopies);
            if (Console.IsInputRedirected || opts.Json)
            {
                CliOutput.WriteCliError(opts.Json, "Recycling duplicates needs confirmation. Add '--force' (-y) for unattended runs, or '--dry-run' to preview.", 4, opts.UseColor, opts.SchemaVersion, "duplicates");
                return 4;
            }

            CliOutput.WriteColored($"  Move {toRecycle:N0} duplicate files ({CleanItemModel.FormatBytes(groups.Sum(g => g.WastedBytes))}) to the Recycle Bin, keeping the {opts.KeepStrategy} copy? [y/N]: ", ConsoleColor.Yellow, opts.UseColor);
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
            var dupData = new
            {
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
            };

            if (opts.SchemaVersion == SchemaV2.Version)
            {
                SchemaV2.Write("duplicates", "ok", 0, dupData);
                return 0;
            }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "duplicates",
                version = Program.CliVersion,
                scannedPaths = dupData.scannedPaths,
                duplicateGroups = dupData.duplicateGroups,
                totalRedundantFiles = dupData.totalRedundantFiles,
                totalWastedBytes = dupData.totalWastedBytes,
                formattedWastedBytes = dupData.formattedWastedBytes,
                dryRun = dupData.dryRun,
                recycled = dupData.recycled,
                keepStrategy = dupData.keepStrategy,
                recycledFiles,
                recycledBytes,
                plannedRecycleFiles,
                plannedRecycleBytes,
                groups = dupData.groups
            }, CliOutput.JsonOptions));
            return 0;
        }

        Console.WriteLine($"  Duplicate Groups : {groups.Count:N0} ({totalRedundant:N0} redundant copies | {CleanItemModel.FormatBytes(totalWasted)} wasted)");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var g in groups.Take(25))
        {
            CliOutput.WriteColored($"  [SHA256: {g.ShortHash}] {g.SampleFileName} ({g.TotalCopies} copies, {g.FormattedWastedBytes} wasted)\n", ConsoleColor.White, opts.UseColor);
            foreach (var c in g.Copies)
            {
                Console.WriteLine($"      {(c.IsOriginal ? "[KEEP]" : "[DUPE]")} {c.FullPath} ({c.FormattedDate})");
            }
        }
        if (opts.RecycleDuplicates)
        {
            if (opts.DryRun)
            {
                CliOutput.WriteColored($"\n  [DRY-RUN] Would send {plannedRecycleFiles:N0} duplicate files ({CleanItemModel.FormatBytes(plannedRecycleBytes)}) to Windows Recycle Bin (kept {opts.KeepStrategy}). Zero files were moved.\n", ConsoleColor.Cyan, opts.UseColor);
            }
            else
            {
                CliOutput.WriteColored($"\n  [RECYCLED] Sent {recycledFiles:N0} duplicate files ({CleanItemModel.FormatBytes(recycledBytes)}) to Windows Recycle Bin (kept {opts.KeepStrategy}).\n", ConsoleColor.Green, opts.UseColor);
            }
        }
        return 0;
    }

    internal static async Task<int> ExecuteSpaceLensAsync(CliOptions opts, CancellationToken ct)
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
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — SPACE LENS LARGE FILE EXPLORER (>={opts.MinSizeMb:N0} MB)\n", ConsoleColor.Cyan, opts.UseColor);
            CliOutput.WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
            Console.WriteLine($"  Target Paths     : {string.Join(", ", roots)}");
            foreach (string r in roots.Where(CliOptionsParser.IsDriveRootPath))
            {
                CliOutput.WriteColored($"  [WARNING] Scanning drive root '{r}' may take several minutes on large volumes.\n", ConsoleColor.DarkYellow, opts.UseColor);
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
            Console.Write("\r" + new string(' ', CliOutput.GetSafeConsoleWidth() - 1) + "\r");
        }

        long totalBytes = items.Sum(i => i.SizeBytes);

        if (opts.Json)
        {
            int effectiveLimit = opts.Limit ?? 100;
            var limited = items.Take(effectiveLimit).ToList();
            bool truncated = items.Count > limited.Count;
            var lensData = new
            {
                scannedPaths = roots,
                minSizeMb = opts.MinSizeMb,
                filesFound = items.Count,
                returnedCount = limited.Count,
                truncated,
                totalBytes,
                formattedTotalBytes = CleanItemModel.FormatBytes(totalBytes),
                items = limited.Select(i => new
                {
                    fileName = i.FileName,
                    fullPath = i.FullPath,
                    sizeBytes = i.SizeBytes,
                    formattedSize = i.FormattedSize,
                    category = i.FileCategory,
                    ageDays = i.AgeDays,
                    lastModified = i.LastModified
                })
            };

            if (opts.SchemaVersion == SchemaV2.Version)
            {
                SchemaV2.Write("spacelens", "ok", 0, lensData);
                return 0;
            }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
                command = "spacelens",
                version = Program.CliVersion,
                scannedPaths = lensData.scannedPaths,
                minSizeMb = lensData.minSizeMb,
                filesFound = lensData.filesFound,
                returnedCount = lensData.returnedCount,
                truncated = lensData.truncated,
                totalBytes = lensData.totalBytes,
                formattedTotalBytes = lensData.formattedTotalBytes,
                items = lensData.items
            }, CliOutput.JsonOptions));
            return 0;
        }

        Console.WriteLine($"  {"Size",14}  {"Age (Days)",10}  {"Category",-20}  {"Full Path"}");
        Console.WriteLine("  --------------------------------------------------------------------------------");
        foreach (var item in items.Take(30))
        {
            Console.WriteLine($"  {item.FormattedSize,14}  {item.AgeDays,10:N0}  {CliOutput.Truncate(item.FileCategory, 19),-20}  {item.FullPath}");
        }
        Console.WriteLine("  --------------------------------------------------------------------------------");
        CliOutput.WriteColored($"  Found {items.Count:N0} large files totaling {CleanItemModel.FormatBytes(totalBytes)}.\n", ConsoleColor.Green, opts.UseColor);
        return 0;
    }
}
