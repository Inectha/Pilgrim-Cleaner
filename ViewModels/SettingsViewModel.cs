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
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LuminaCleaner.Interop;
using LuminaCleaner.Services;

namespace LuminaCleaner.ViewModels;

/// <summary>
/// Read-only Settings &amp; Enterprise Policy diagnostics view model.
/// Displays active HKLM Group Policy/MDM guardrails (never HKCU) and machine-wide exclusions.
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly string? _machineExclusionsPathOverride;
    private readonly EnterprisePolicyModel? _injectedPolicy;
    private readonly UserPreferencesService _preferencesService;
    private bool _suppressLanguageSave;

    public sealed record LanguageOption(string Code, string DisplayName);

    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
    [
        new("auto", "Auto (System)"),
        new("en", "English"),
        new("nl", "Nederlands")
    ];

    [ObservableProperty]
    private string _selectedLanguage = "auto";

    [ObservableProperty]
    private bool _isPolicyManaged;

    [ObservableProperty]
    private string _policyBadgeText = "Unmanaged (Local Defaults)";

    [ObservableProperty]
    private string _enforcedProfileDisplay = "Not enforced (User / CLI default)";

    [ObservableProperty]
    private string _minAgeHoursDisplay = "24 hours (Built-in safety buffer)";

    [ObservableProperty]
    private string _updateCheckPolicyDisplay = "Enabled (GitHub Releases HTTPS + SHA-256)";

    [ObservableProperty]
    private string _disabledModulesDisplay = "None";

    [ObservableProperty]
    private int _policyExclusionsCount;

    [ObservableProperty]
    private string _machineExclusionsPath = ExclusionPolicy.DefaultMachineExclusionsPath;

    [ObservableProperty]
    private string _machineExclusionsStatusText = "No machine exclusions file configured.";

    [ObservableProperty]
    private bool _isMachineExclusionsTrusted;

    public ObservableCollection<string> ActiveExclusions { get; } = [];

    [ObservableProperty]
    private string _updateVerificationChainDisplay = "HTTPS + SHA-256";

    public string PolicyRegistryKeyPath => $@"HKLM\{EnterprisePolicyService.PolicyRegistryPath}";
    public string AppVersion => AppInfo.Version;
    public string RuntimeDescription => $".NET {Environment.Version} ({RuntimeInformation.OSDescription})";
    public string ElevationDisplay => NativeMethods.IsRunningAsAdministrator()
        ? "Elevated Administrator"
        : "Standard User";

    public SettingsViewModel()
    {
        _injectedPolicy = null;
        _machineExclusionsPathOverride = null;
        _preferencesService = new UserPreferencesService();
        _suppressLanguageSave = true;
        SelectedLanguage = _preferencesService.LoadLanguage();
        _suppressLanguageSave = false;
        ApplySnapshot(EnterprisePolicyService.Load(), null);
    }

    internal SettingsViewModel(EnterprisePolicyModel policy, string? machineExclusionsPathOverride = null, string? preferencesPathOverride = null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _injectedPolicy = policy;
        _machineExclusionsPathOverride = machineExclusionsPathOverride;
        _preferencesService = new UserPreferencesService(preferencesPathOverride);
        _suppressLanguageSave = true;
        SelectedLanguage = _preferencesService.LoadLanguage();
        _suppressLanguageSave = false;
        ApplySnapshot(policy, machineExclusionsPathOverride);
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        if (_suppressLanguageSave) return;
        string normalized = UserPreferencesService.NormalizeLanguage(value);
        _preferencesService.SaveLanguage(normalized, out _);
        Localization.LocalizationManager.Instance.ApplyLanguage(normalized);
    }

    [RelayCommand]
    public void RefreshPolicyAndExclusions()
    {
        ApplySnapshot(_injectedPolicy ?? EnterprisePolicyService.Load(), _machineExclusionsPathOverride);
    }

    private void ApplySnapshot(EnterprisePolicyModel policy, string? exclusionsOverride)
    {
        UpdateVerificationChainDisplay = new UpdateService().IsAuthenticodeEnforced()
            ? "HTTPS + SHA-256 + Authenticode (Enforced)"
            : "HTTPS + SHA-256 (Authenticode verifier ready; enforces automatically on signed builds)";
        IsPolicyManaged = policy.PolicyEnforced;
        PolicyBadgeText = policy.PolicyEnforced
            ? "Managed by Organization Policy"
            : "Unmanaged (Local Defaults)";

        EnforcedProfileDisplay = policy.EnforcedProfile.HasValue
            ? $"{policy.EnforcedProfile.Value} (Locked by HKLM)"
            : "Not enforced (User / CLI default)";

        MinAgeHoursDisplay = policy.MinAgeHoursFloor.HasValue
            ? $"{policy.MinAgeHoursFloor.Value:N0} hours (HKLM minimum floor)"
            : "24 hours (Built-in safety buffer)";

        UpdateCheckPolicyDisplay = policy.DisableUpdateCheck
            ? "Disabled by Organization Policy (HKLM)"
            : "Enabled (GitHub Releases HTTPS + SHA-256)";

        DisabledModulesDisplay = policy.DisabledModules.Count > 0
            ? string.Join(", ", policy.DisabledModules.OrderBy(m => m, StringComparer.OrdinalIgnoreCase))
            : "None";

        PolicyExclusionsCount = policy.ExcludedPaths.Count;

        RefreshExclusionsOnly(exclusionsOverride, policy.ExcludedPaths);
    }

    private void RefreshExclusionsOnly(string? exclusionsOverride, System.Collections.Generic.IReadOnlyList<string> policyExclusions)
    {
        bool useOverride = !string.IsNullOrWhiteSpace(exclusionsOverride);
        string path = useOverride ? exclusionsOverride! : ExclusionPolicy.DefaultMachineExclusionsPath;
        MachineExclusionsPath = path;

        ActiveExclusions.Clear();
        foreach (string p in policyExclusions)
        {
            if (!string.IsNullOrWhiteSpace(p))
            {
                ActiveExclusions.Add($"[HKLM] {p}");
            }
        }

        if (!File.Exists(path))
        {
            IsMachineExclusionsTrusted = false;
            MachineExclusionsStatusText = "Not configured (file does not exist).";
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            IsMachineExclusionsTrusted = false;
            MachineExclusionsStatusText = $"Invalid path: {ex.Message}";
            return;
        }

        if (SafeFileOps.IsReparsePoint(fullPath))
        {
            IsMachineExclusionsTrusted = false;
            MachineExclusionsStatusText = "Ignored: file is a reparse point (junction/symlink).";
            return;
        }

        string? parentDir = Path.GetDirectoryName(fullPath);
        string? dirReason = null;
        if (string.IsNullOrWhiteSpace(parentDir) ||
            !SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out dirReason))
        {
            IsMachineExclusionsTrusted = false;
            MachineExclusionsStatusText = $"Ignored: untrusted parent directory ({dirReason ?? "invalid"}).";
            return;
        }

        bool enforceOwner = !useOverride;
        if (enforceOwner &&
            (!SafeFileOps.IsOwnedByPrivilegedAccount(parentDir) || !SafeFileOps.IsOwnedByPrivilegedAccount(fullPath)))
        {
            IsMachineExclusionsTrusted = false;
            MachineExclusionsStatusText = "Ignored: must be owned by SYSTEM, Administrators, or TrustedInstaller.";
            return;
        }

        var loaded = ExclusionPolicy.LoadMachineExclusions(useOverride ? path : null, requirePrivilegedOwner: enforceOwner);
        IsMachineExclusionsTrusted = true;
        MachineExclusionsStatusText = loaded.Count == 0
            ? "Trusted (0 active rules)."
            : $"Trusted ({loaded.Count} active rule(s) loaded).";

        foreach (string rule in loaded)
        {
            ActiveExclusions.Add($"[File] {rule}");
        }
    }
}
