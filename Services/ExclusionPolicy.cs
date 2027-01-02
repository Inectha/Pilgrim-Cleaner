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
using System.Linq;
using LuminaCleaner.Interop;

namespace LuminaCleaner.Services;

/// <summary>
/// Normalized, path-boundary-safe exclusion matcher shared between GUI, EngineService,
/// and the headless Sysadmin CLI. Eliminates naive substring collisions such as
/// <c>C:\Data</c> matching <c>C:\Data2</c> or <c>keep_me</c> matching <c>keep_me_not</c>.
/// </summary>
public sealed class ExclusionPolicy
{
    private readonly List<string> _rootedPrefixes = [];
    private readonly List<string> _segmentPatterns = [];

    public static string DefaultMachineExclusionsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PilgrimCleaner", "exclusions.txt");

    public ExclusionPolicy(IEnumerable<string>? patterns)
    {
        if (patterns is null) return;

        foreach (string raw in patterns)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string trimmed = raw.Trim();

            if (Path.IsPathRooted(trimmed))
            {
                try
                {
                    string normalized = Path.GetFullPath(trimmed).Replace('/', '\\').TrimEnd('\\');
                    if (!string.IsNullOrEmpty(normalized))
                    {
                        _rootedPrefixes.Add(normalized);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"ExclusionPolicy ignored invalid rooted pattern '{trimmed}': {ex.Message}");
                }
            }
            else
            {
                string segment = trimmed.Replace('/', '\\').Trim('\\');
                if (!string.IsNullOrEmpty(segment))
                {
                    _segmentPatterns.Add(segment);
                }
            }
        }
    }

    public bool HasRules => _rootedPrefixes.Count > 0 || _segmentPatterns.Count > 0;

    /// <summary>
    /// Returns true if <paramref name="filePath"/> matches any rooted directory prefix
    /// or full path-segment exclusion pattern.
    /// </summary>
    public bool IsExcluded(string? filePath)
    {
        if (!HasRules || string.IsNullOrWhiteSpace(filePath))
            return false;

        string normalized;
        try
        {
            normalized = Path.GetFullPath(filePath).Replace('/', '\\').TrimEnd('\\');
        }
        catch
        {
            return false;
        }

        foreach (string prefix in _rootedPrefixes)
        {
            if (normalized.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (string segment in _segmentPatterns)
        {
            string wrapped = "\\" + segment + "\\";
            string suffix = "\\" + segment;
            if (normalized.Contains(wrapped, StringComparison.OrdinalIgnoreCase) ||
                normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                normalized.Equals(segment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Loads administrator-managed machine-wide exclusions from
    /// <c>%ProgramData%\PilgrimCleaner\exclusions.txt</c>.
    /// Refuses junctions or symbolic links on both the parent directory and the file itself.
    /// When <paramref name="requirePrivilegedOwner"/> is true (default for the real ProgramData path),
    /// both the directory and the file must be owned by SYSTEM, Administrators, or TrustedInstaller
    /// so standard users cannot pre-create exclusions.txt to silence SYSTEM maintenance.
    /// Never reads user-writable AppData/HKCU exclusion lists.
    /// </summary>
    public static IReadOnlyList<string> LoadMachineExclusions(string? overrideFilePath = null, bool? requirePrivilegedOwner = null)
    {
        bool useOverride = !string.IsNullOrWhiteSpace(overrideFilePath);
        string path = useOverride ? overrideFilePath! : DefaultMachineExclusionsPath;
        bool enforceOwner = requirePrivilegedOwner ?? !useOverride;

        try
        {
            if (!File.Exists(path))
                return [];

            string fullPath = Path.GetFullPath(path);
            if (SafeFileOps.IsReparsePoint(fullPath))
            {
                Debug.WriteLine($"ExclusionPolicy refused reparse-point exclusions file: {fullPath}");
                return [];
            }

            string? parentDir = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(parentDir) ||
                !SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out string? reason))
            {
                Debug.WriteLine($"ExclusionPolicy refused untrusted exclusions directory '{parentDir}': {reason}");
                return [];
            }

            if (enforceOwner &&
                (!SafeFileOps.IsOwnedByPrivilegedAccount(parentDir) || !SafeFileOps.IsOwnedByPrivilegedAccount(fullPath)))
            {
                Debug.WriteLine($"ExclusionPolicy refused exclusions file not owned by a privileged account: {fullPath}");
                return [];
            }

            return File.ReadAllLines(fullPath)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith('#'))
                .ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ExclusionPolicy.LoadMachineExclusions warning: {ex.Message}");
            return [];
        }
    }
}
