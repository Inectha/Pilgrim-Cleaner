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
using System.Text.Json;
using LuminaCleaner.Interop;

namespace LuminaCleaner.Services;

/// <summary>
/// Stores strictly non-security GUI user preferences (currently interface language only)
/// under <c>%LOCALAPPDATA%\PilgrimCleaner\preferences.json</c>.
/// Completely isolated from HKLM <see cref="EnterprisePolicyService"/>.
/// </summary>
public sealed class UserPreferencesService
{
    public static readonly IReadOnlySet<string> AllowedLanguages =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "auto", "en", "nl" };

    public static string DefaultPreferencesPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PilgrimCleaner", "preferences.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _preferencesPath;

    public UserPreferencesService() : this(null) { }

    internal UserPreferencesService(string? overridePath)
    {
        _preferencesPath = string.IsNullOrWhiteSpace(overridePath)
            ? DefaultPreferencesPath
            : overridePath;
    }

    public static string NormalizeLanguage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "auto";
        string normalized = raw.Trim().ToLowerInvariant();
        return AllowedLanguages.Contains(normalized) ? normalized : "auto";
    }

    public static CultureInfo ResolveEffectiveCulture(string? preference)
    {
        string normalized = NormalizeLanguage(preference);
        if (normalized == "nl")
            return CultureInfo.GetCultureInfo("nl-NL");
        if (normalized == "en")
            return CultureInfo.GetCultureInfo("en-US");

        return CultureInfo.InstalledUICulture.TwoLetterISOLanguageName.Equals("nl", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("nl-NL")
            : CultureInfo.GetCultureInfo("en-US");
    }

    public string LoadLanguage()
    {
        try
        {
            if (!File.Exists(_preferencesPath))
                return "auto";

            string fullPath = Path.GetFullPath(_preferencesPath);
            if (SafeFileOps.IsReparsePoint(fullPath))
            {
                Debug.WriteLine($"UserPreferencesService refused reparse-point preferences file: {fullPath}");
                return "auto";
            }

            string? parentDir = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(parentDir) ||
                !SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out string? reason))
            {
                Debug.WriteLine($"UserPreferencesService refused untrusted preferences directory '{parentDir}': {reason}");
                return "auto";
            }

            if (new FileInfo(fullPath).Length > 4096)
            {
                Debug.WriteLine($"UserPreferencesService refused oversized preferences file: {fullPath}");
                return "auto";
            }

            string json = File.ReadAllText(fullPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("language", out var langEl) &&
                langEl.ValueKind == JsonValueKind.String)
            {
                return NormalizeLanguage(langEl.GetString());
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"UserPreferencesService.LoadLanguage warning: {ex.Message}");
        }

        return "auto";
    }

    public bool SaveLanguage(string? language, out string? error)
    {
        error = null;
        string normalized = NormalizeLanguage(language);

        try
        {
            string fullPath = Path.GetFullPath(_preferencesPath);
            if (File.Exists(fullPath) && SafeFileOps.IsReparsePoint(fullPath))
            {
                error = "Refusing to write preferences through a reparse point.";
                return false;
            }

            string? parentDir = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(parentDir))
            {
                error = "Invalid preferences directory path.";
                return false;
            }

            // Validate nearest existing ancestor before creating any folder.
            string? existingAncestor = parentDir;
            while (!string.IsNullOrEmpty(existingAncestor) && !Directory.Exists(existingAncestor))
            {
                existingAncestor = Path.GetDirectoryName(existingAncestor);
            }

            if (!string.IsNullOrEmpty(existingAncestor) &&
                !SafeFileOps.TryResolveTrustedDirectory(existingAncestor, out _, out string? ancestorReason))
            {
                error = $"Refusing to write preferences under untrusted directory: {ancestorReason}";
                return false;
            }

            if (!Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            if (!SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out string? dirReason))
            {
                error = $"Refusing to write preferences in untrusted directory: {dirReason}";
                return false;
            }

            if (File.Exists(fullPath) && SafeFileOps.IsReparsePoint(fullPath))
            {
                error = "Refusing to write preferences through a reparse point.";
                return false;
            }

            string json = JsonSerializer.Serialize(new { language = normalized }, JsonOptions);
            File.WriteAllText(fullPath, json);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Debug.WriteLine($"UserPreferencesService.SaveLanguage warning: {ex.Message}");
            return false;
        }
    }
}
