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
using System.Globalization;
using System.IO;
using System.Linq;
using LuminaCleaner.Models;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli;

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
    public bool NoStore { get; set; }
    public int SchemaVersion { get; set; } = 1;
    public int? Limit { get; set; }
    public double? TimeoutSeconds { get; set; }
    public double? MinFreeGb { get; set; }
}

internal static class CliOptionsParser
{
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
                    if (!TryParseNonNegativeFinite(args, ref i, out double hours))
                    {
                        error = "Invalid value for --min-age. Expected non-negative finite number of hours (e.g. 24).";
                        return false;
                    }
                    options.MinAgeHours = hours;
                    break;

                case "--server-log-days":
                    if (!TryParseNonNegativeFinite(args, ref i, out double days))
                    {
                        error = "Invalid value for --server-log-days. Expected non-negative finite number of days (e.g. 14).";
                        return false;
                    }
                    options.ServerLogDays = days;
                    break;

                case "--fail-threshold-gb":
                    if (!TryParsePositiveFinite(args, ref i, out double threshGb))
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
                    if (!TryParsePositiveFinite(args, ref i, out double minMb))
                    {
                        error = "Invalid value for --min-size-mb. Expected positive finite number in MB (e.g. 50).";
                        return false;
                    }
                    options.MinSizeMb = minMb;
                    break;

                case "--check-whql":
                    options.CheckWhql = true;
                    break;

                case "--no-store":
                    options.NoStore = true;
                    break;

                case "--schema-version":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int schemaVer) || schemaVer is not (1 or 2))
                    {
                        error = "Invalid value for --schema-version. Expected 1 or 2.";
                        return false;
                    }
                    options.SchemaVersion = schemaVer;
                    break;

                case "--limit":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit) || limit <= 0)
                    {
                        error = "Invalid value for --limit. Expected a positive integer (e.g. 50).";
                        return false;
                    }
                    options.Limit = limit;
                    break;

                case "--timeout":
                    if (!TryParsePositiveFinite(args, ref i, out double timeoutSec))
                    {
                        error = "Invalid value for --timeout. Expected positive finite number of seconds (e.g. 300).";
                        return false;
                    }
                    options.TimeoutSeconds = timeoutSec;
                    break;

                case "--min-free-gb":
                    if (!TryParsePositiveFinite(args, ref i, out double minFreeGb))
                    {
                        error = "Invalid value for --min-free-gb. Expected positive finite number in GB (e.g. 20).";
                        return false;
                    }
                    options.MinFreeGb = minFreeGb;
                    break;

                default:
                    if (options.Command == "policy" && lower == "show")
                    {
                        break;
                    }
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

    private static bool TryParseNonNegativeFinite(string[] args, ref int index, out double value)
    {
        value = 0;
        if (index + 1 >= args.Length) return false;
        return double.TryParse(args[++index], NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) && value >= 0;
    }

    private static bool TryParsePositiveFinite(string[] args, ref int index, out double value)
    {
        value = 0;
        if (index + 1 >= args.Length) return false;
        return double.TryParse(args[++index], NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) && value > 0;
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
                m.IsEnabled = m.Id != "dism_component_store" || opts.IncludeDism;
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
}
