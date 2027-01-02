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
using System.Linq;
using LuminaCleaner.Models;
using Microsoft.Win32;

namespace LuminaCleaner.Services;

/// <summary>
/// Immutable enterprise policy snapshot loaded strictly from HKLM (never HKCU).
/// A standard user cannot weaken or bypass administrator-enforced guardrails.
/// </summary>
public sealed class EnterprisePolicyModel
{
    public static readonly EnterprisePolicyModel None = new();

    public bool PolicyEnforced { get; init; }
    public bool DisableUpdateCheck { get; init; }
    public IReadOnlySet<string> DisabledModules { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public CleanupProfile? EnforcedProfile { get; init; }
    public double? MinAgeHoursFloor { get; init; }
    public IReadOnlyList<string> ExcludedPaths { get; init; } = [];
}

/// <summary>
/// Reads optional Group Policy / MDM settings from
/// <c>HKLM\SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner</c>.
/// </summary>
public static class EnterprisePolicyService
{
    public const string PolicyRegistryPath = @"SOFTWARE\Policies\PilgrimSoftware\PilgrimCleaner";

    /// <summary>
    /// Loads enterprise policy from HKEY_LOCAL_MACHINE only.
    /// Never reads HKEY_CURRENT_USER because HKCU is writable by any standard-user process.
    /// </summary>
    public static EnterprisePolicyModel Load()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(PolicyRegistryPath, writable: false);
            if (key is null)
                return EnterprisePolicyModel.None;

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in key.GetValueNames())
            {
                values[name] = key.GetValue(name);
            }

            return ParseValues(values);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"EnterprisePolicyService.Load warning: {ex.Message}");
            return EnterprisePolicyModel.None;
        }
    }

    /// <summary>
    /// Deterministic parser used by both <see cref="Load"/> and unit tests.
    /// </summary>
    public static EnterprisePolicyModel ParseValues(IReadOnlyDictionary<string, object?> values)
    {
        if (values is null || values.Count == 0)
            return EnterprisePolicyModel.None;

        var ciValues = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in values)
        {
            ciValues[kvp.Key] = kvp.Value;
        }

        bool enforced = false;
        bool disableUpdateCheck = false;
        var disabledModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CleanupProfile? enforcedProfile = null;
        double? minAgeFloor = null;
        var excludedPaths = new List<string>();

        if (ciValues.TryGetValue("DisableUpdateCheck", out object? rawDisableUpdate) &&
            TryParseBoolDword(rawDisableUpdate, out bool disableUpdate) && disableUpdate)
        {
            disableUpdateCheck = true;
            enforced = true;
        }

        if (ciValues.TryGetValue("DisabledModules", out object? rawDisabledMods))
        {
            foreach (string entry in ParseMultiStringOrCsv(rawDisabledMods, [',', ';']))
            {
                if (disabledModules.Add(entry))
                    enforced = true;
            }
        }

        if (ciValues.TryGetValue("EnforcedProfile", out object? rawProfile) &&
            rawProfile is string profStr && !string.IsNullOrWhiteSpace(profStr))
        {
            switch (profStr.Trim().ToLowerInvariant())
            {
                case "workstation":
                case "desktop":
                    enforcedProfile = CleanupProfile.Workstation;
                    enforced = true;
                    break;
                case "server-safe":
                case "server":
                    enforcedProfile = CleanupProfile.ServerSafe;
                    enforced = true;
                    break;
                case "rds":
                case "terminal-server":
                case "citrix":
                case "avd":
                    enforcedProfile = CleanupProfile.Rds;
                    enforced = true;
                    break;
            }
        }

        if (ciValues.TryGetValue("MinAgeHours", out object? rawMinAge) &&
            TryParseNonNegativeNumber(rawMinAge, out double parsedMinAge))
        {
            minAgeFloor = parsedMinAge;
            enforced = true;
        }

        if (ciValues.TryGetValue("ExcludedPaths", out object? rawExclusions))
        {
            foreach (string entry in ParseMultiStringOrCsv(rawExclusions, [';', ',']))
            {
                excludedPaths.Add(entry);
                enforced = true;
            }
        }

        return new EnterprisePolicyModel
        {
            PolicyEnforced = enforced,
            DisableUpdateCheck = disableUpdateCheck,
            DisabledModules = disabledModules,
            EnforcedProfile = enforcedProfile,
            MinAgeHoursFloor = minAgeFloor,
            ExcludedPaths = excludedPaths
        };
    }

    private static bool TryParseBoolDword(object? value, out bool result)
    {
        result = false;
        switch (value)
        {
            case int i:
                result = i != 0;
                return true;
            case long l:
                result = l != 0;
                return true;
            case bool b:
                result = b;
                return true;
            case string s when int.TryParse(s.Trim(), out int parsed):
                result = parsed != 0;
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseNonNegativeNumber(object? value, out double result)
    {
        result = 0;
        switch (value)
        {
            case int i when i >= 0:
                result = i;
                return true;
            case long l when l >= 0:
                result = l;
                return true;
            case double d when double.IsFinite(d) && d >= 0:
                result = d;
                return true;
            case string s when double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double parsed) &&
                    double.IsFinite(parsed) && parsed >= 0:
                result = parsed;
                return true;
            default:
                return false;
        }
    }

    private static IEnumerable<string> ParseMultiStringOrCsv(object? value, char[] separators)
    {
        if (value is string[] arr)
        {
            return arr
                .Select(s => s?.Trim() ?? string.Empty)
                .Where(s => !string.IsNullOrWhiteSpace(s));
        }

        if (value is string str && !string.IsNullOrWhiteSpace(str))
        {
            return str
                .Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => !string.IsNullOrWhiteSpace(s));
        }

        return [];
    }
}
