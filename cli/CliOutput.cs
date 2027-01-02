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
using System.IO;
using System.Text.Json;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Modules;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli;

internal static class CliOutput
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    internal static void RenderBanner(string operationTitle, CliOptions opts, EngineOptions engineOptions)
    {
        bool isAdmin = NativeMethods.IsRunningAsAdministrator();
        var profiles = UserProfileResolver.GetTargetUserProfiles(engineOptions.AllProfiles);

        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored($"  PILGRIM CLEANER CLI v{Program.CliVersion} — {operationTitle}\n", ConsoleColor.Cyan, opts.UseColor);
        WriteColored("==================================================================================\n", ConsoleColor.Cyan, opts.UseColor);
        Console.WriteLine($"  Host & Context   : {Environment.MachineName} | {Environment.UserName} ({(isAdmin ? "Elevated Admin" : "Standard User")})");
        Console.WriteLine($"  Active Profile   : {engineOptions.Profile} | Scope: {(engineOptions.AllProfiles ? $"All User Profiles ({profiles.Count} found)" : "Current User Profile")}");
        Console.WriteLine($"  Safety Guardrail : {engineOptions.AgeSafetyBuffer.TotalHours:N0}h temp buffer | {engineOptions.ServerLogRetention.TotalDays:N0}d server log retention");
        Console.WriteLine("----------------------------------------------------------------------------------");
    }

    internal static void RenderAuditTable(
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

    internal static void AppendLogFile(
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

    internal static int UnknownCommand(string cmd, bool json, bool useColor, int schemaVersion = 1)
    {
        WriteCliError(json, $"Unknown command '{cmd}'. Valid commands: audit, clean, status, modules, duplicates, spacelens, startup, drivers, apps, policy, man.", 4, useColor, schemaVersion, cmd);
        return 4;
    }

    internal static void WriteCliError(bool json, string msg, int exitCode, bool useColor, int schemaVersion = 1, string? command = null)
    {
        if (json)
        {
            if (schemaVersion == SchemaV2.Version)
            {
                SchemaV2.Write<object?>(
                    command ?? "cli",
                    "error",
                    exitCode,
                    null,
                    error: msg);
                return;
            }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = Program.JsonSchemaVersion,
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

    internal static void WriteError(string msg, bool useColor)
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

    internal static void WriteColored(string text, ConsoleColor color, bool useColor)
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

    internal static int GetSafeConsoleWidth()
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

    internal static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value[..(maxLength - 2)] + "..";
    }
}
