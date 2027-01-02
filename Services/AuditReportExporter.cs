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
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Modules;

namespace LuminaCleaner.Services;

public enum AuditReportFormat
{
    Json,
    Csv,
    Txt
}

/// <summary>
/// Exports non-destructive storage audit summaries to JSON, CSV (formula-injection safe),
/// or plain text without following NTFS junctions or symbolic links.
/// </summary>
public static class AuditReportExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Neutralizes spreadsheet formula injection (CSV/DDE) and quotes RFC 4180 cells safely.
    /// </summary>
    public static string SanitizeCsvCell(string? value)
    {
        string text = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        string trimmedStart = text.TrimStart();
        if (trimmedStart.Length > 0 && trimmedStart[0] is '=' or '+' or '-' or '@' or '\t' or '|')
        {
            text = "'" + text;
        }
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public static string FormatReport(IEnumerable<ICleanerModule> modules, AuditReportFormat format, string appVersion)
    {
        var enabled = modules.Where(m => m.IsEnabled).ToList();
        long totalRecoverableBytes = enabled.Sum(m => m.SelectedSizeBytes);
        int totalRecoverableFiles = enabled.Sum(m => m.SelectedCount);
        long totalProtectedBytes = enabled.Sum(m => m.SkippedSizeBytes);
        int totalProtectedFiles = enabled.Sum(m => m.SkippedCount);

        return format switch
        {
            AuditReportFormat.Csv => FormatCsv(enabled),
            AuditReportFormat.Txt => FormatTxt(enabled, appVersion, totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles),
            _ => FormatJson(enabled, appVersion, totalRecoverableBytes, totalRecoverableFiles, totalProtectedBytes, totalProtectedFiles)
        };
    }

    public static void ExportToFile(string filePath, IEnumerable<ICleanerModule> modules, AuditReportFormat format, string appVersion)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Export file path cannot be empty.", nameof(filePath));

        string fullPath = Path.GetFullPath(filePath);
        if (File.Exists(fullPath) && SafeFileOps.IsReparsePoint(fullPath))
            throw new IOException("Refusing to overwrite a junction or symbolic link.");

        string? parentDir = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(parentDir))
            throw new IOException("Refusing to export audit report without a valid parent directory.");

        if (!SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out string? reason))
        {
            throw new IOException($"Refusing to export audit report into an untrusted directory: {reason}");
        }

        string content = FormatReport(modules, format, appVersion);
        File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static string FormatJson(
        IReadOnlyList<ICleanerModule> modules,
        string appVersion,
        long totalRecoverableBytes,
        int totalRecoverableFiles,
        long totalProtectedBytes,
        int totalProtectedFiles)
    {
        var payload = new
        {
            schemaVersion = 1,
            exportedAtUtc = DateTime.UtcNow.ToString("O"),
            application = "Pilgrim Cleaner",
            version = appVersion,
            machineName = Environment.MachineName,
            totalRecoverableBytes,
            formattedRecoverableBytes = CleanItemModel.FormatBytes(totalRecoverableBytes),
            totalRecoverableFiles,
            totalProtectedBytes,
            formattedProtectedBytes = CleanItemModel.FormatBytes(totalProtectedBytes),
            totalProtectedFiles,
            modules = modules.Select(m => new
            {
                id = m.Id,
                name = m.Name,
                category = m.Category.ToString(),
                recoverableBytes = m.SelectedSizeBytes,
                formattedRecoverable = CleanItemModel.FormatBytes(m.SelectedSizeBytes),
                recoverableFiles = m.SelectedCount,
                protectedBytes = m.SkippedSizeBytes,
                protectedFiles = m.SkippedCount
            })
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    private static string FormatCsv(IReadOnlyList<ICleanerModule> modules)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ModuleId,ModuleName,Category,RecoverableFiles,RecoverableBytes,FormattedRecoverable,ProtectedFiles,ProtectedBytes");
        foreach (var m in modules)
        {
            sb.Append(SanitizeCsvCell(m.Id)).Append(',')
              .Append(SanitizeCsvCell(m.Name)).Append(',')
              .Append(SanitizeCsvCell(m.Category.ToString())).Append(',')
              .Append(m.SelectedCount).Append(',')
              .Append(m.SelectedSizeBytes).Append(',')
              .Append(SanitizeCsvCell(CleanItemModel.FormatBytes(m.SelectedSizeBytes))).Append(',')
              .Append(m.SkippedCount).Append(',')
              .Append(m.SkippedSizeBytes)
              .AppendLine();
        }
        return sb.ToString();
    }

    private static string FormatTxt(
        IReadOnlyList<ICleanerModule> modules,
        string appVersion,
        long totalRecoverableBytes,
        int totalRecoverableFiles,
        long totalProtectedBytes,
        int totalProtectedFiles)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Pilgrim Cleaner v{appVersion} — Storage Audit Report");
        sb.AppendLine($"Host      : {Environment.MachineName}");
        sb.AppendLine($"Generated : {DateTime.UtcNow:O}");
        sb.AppendLine(new string('-', 72));
        foreach (var m in modules)
        {
            sb.AppendLine($"{m.Id,-24} {m.SelectedCount,8:N0} files  {CleanItemModel.FormatBytes(m.SelectedSizeBytes),12}  ({m.Name})");
        }
        sb.AppendLine(new string('-', 72));
        sb.AppendLine($"Total Recoverable : {CleanItemModel.FormatBytes(totalRecoverableBytes)} ({totalRecoverableFiles:N0} files)");
        sb.AppendLine($"Total Protected   : {CleanItemModel.FormatBytes(totalProtectedBytes)} ({totalProtectedFiles:N0} files)");
        return sb.ToString();
    }
}
