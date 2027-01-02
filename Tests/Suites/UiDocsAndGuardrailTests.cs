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
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using LuminaCleaner.Modules;
using LuminaCleaner.Services;
using LuminaCleaner.ViewModels;
using static LuminaCleaner.Tests.TestHarness;

namespace LuminaCleaner.Tests;

internal static class UiDocsAndGuardrailTests
{
    internal static Task TestViewModelStateMachine()
    {
        var vm = new MainViewModel();

        Assert(vm.State == AppEngineState.Idle, $"Initial state should be Idle, got {vm.State}.");
        Assert(vm.CleanlinessScore >= 90, $"Initial cleanliness score should be high, got {vm.CleanlinessScore}.");
        Assert(vm.CanScan, "CanScan should be true initially.");
        Assert(!vm.CanClean, "CanClean should be false initially before scan.");
        Assert(!vm.IsBusy, "IsBusy should be false initially.");

        // Navigation check
        vm.NavigateCommand.Execute("Modules");
        Assert(vm.CurrentView == "Modules", $"CurrentView should be 'Modules', got '{vm.CurrentView}'.");

        vm.NavigateCommand.Execute("Dashboard");
        Assert(vm.CurrentView == "Dashboard", $"CurrentView should be 'Dashboard', got '{vm.CurrentView}'.");

        return Task.CompletedTask;
    }


    internal static Task TestStaticSafetyGuardrails()
    {
        string repoRoot = FindRepoRoot();
        string[] dirs = [Path.Combine(repoRoot, "Core", "Modules"), Path.Combine(repoRoot, "Core", "Services"), Path.Combine(repoRoot, "ViewModels"), Path.Combine(repoRoot, "cli"), Path.Combine(repoRoot, "cli", "Commands")];
        (string Label, Regex Pattern)[] forbidden =
        [
            ("File.Delete(", new Regex(@"\bFile\.Delete\s*\(", RegexOptions.Compiled)),
            ("Directory.Delete(", new Regex(@"\bDirectory\.Delete\s*\(", RegexOptions.Compiled)),
            ("SearchOption.AllDirectories", new Regex(@"SearchOption\.AllDirectories", RegexOptions.Compiled)),
            ("FileShare.None", new Regex(@"FileShare\.None", RegexOptions.Compiled)),
            ("bare \"powershell.exe\"", new Regex(@"""powershell\.exe", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("bare \"dism.exe\"", new Regex(@"""dism\.exe", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("bare \"cmd.exe\"", new Regex(@"""cmd\.exe", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("bare \"schtasks.exe\"", new Regex(@"""schtasks\.exe", RegexOptions.IgnoreCase | RegexOptions.Compiled))
        ];

        var violations = new List<string>();
        foreach (string dir in dirs)
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.TopDirectoryOnly))
            {
                string raw = File.ReadAllText(file);
                // Strip line and block comments so explanatory comments do not trigger false positives.
                string codeOnly = Regex.Replace(raw, @"//[^\r\n]*|/\*[\s\S]*?\*/", string.Empty);
                foreach (var (label, regex) in forbidden)
                {
                    if (regex.IsMatch(codeOnly))
                    {
                        violations.Add($"{Path.GetRelativePath(repoRoot, file)} contains forbidden pattern '{label}'");
                    }
                }
            }
        }

        Assert(violations.Count == 0, "Static safety guardrail violations:\n" + string.Join("\n", violations));
        return Task.CompletedTask;
    }

    internal static Task TestDocumentationConsistency()
    {
        string repoRoot = FindRepoRoot();
        var xamlContents = new List<string> { File.ReadAllText(Path.Combine(repoRoot, "MainWindow.xaml")) };
        string viewsDir = Path.Combine(repoRoot, "Views");
        if (Directory.Exists(viewsDir))
        {
            foreach (string viewFile in Directory.EnumerateFiles(viewsDir, "*.xaml", SearchOption.TopDirectoryOnly))
            {
                xamlContents.Add(File.ReadAllText(viewFile));
            }
        }
        var validTargets = xamlContents
            .SelectMany(x => Regex.Matches(x, @"(?:CommandParameter|Tag)=""([A-Za-z]+)""").Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var help = new HelpService();
        foreach (var article in help.GetAllArticles())
        {
            if (!string.IsNullOrWhiteSpace(article.NavigationTargetView))
            {
                Assert(validTargets.Contains(article.NavigationTargetView),
                    $"HelpService article '{article.Id}' references unknown NavigationTargetView '{article.NavigationTargetView}'.");
            }
        }

        string manualSource = File.ReadAllText(Path.Combine(repoRoot, "cli", "TerminalManual.cs"));
        foreach (string required in new[] { "audit", "clean", "status", "modules", "duplicates", "spacelens", "startup", "drivers", "apps", "--no-store", "--detailed-exit-code", "--min-size-mb", "--check-whql", "--timeout", "--min-free-gb", "schemaVersion" })
        {
            Assert(manualSource.Contains(required, StringComparison.OrdinalIgnoreCase),
                $"TerminalManual.cs is missing required documentation entry '{required}'.");
        }
        return Task.CompletedTask;
    }

    internal static Task TestIconKeyToSymbolConverterAndUiSync()
    {
        var converter = new LuminaCleaner.Converters.IconKeyToSymbolConverter();
        Assert(Equals(converter.Convert("FolderZip24", typeof(Wpf.Ui.Controls.SymbolRegular), null, CultureInfo.InvariantCulture),
                Wpf.Ui.Controls.SymbolRegular.FolderZip24), "Converter must map 'FolderZip24'.");
        Assert(Equals(converter.Convert("Globe24", typeof(Wpf.Ui.Controls.SymbolRegular), null, CultureInfo.InvariantCulture),
                Wpf.Ui.Controls.SymbolRegular.Globe24), "Converter must map 'Globe24'.");
        Assert(Equals(converter.Convert("NonExistentIcon", typeof(Wpf.Ui.Controls.SymbolRegular), null, CultureInfo.InvariantCulture),
                Wpf.Ui.Controls.SymbolRegular.Document24), "Unknown icon key must fall back to Document24.");

        foreach (var mod in new EngineService().Modules)
        {
            Assert(Enum.TryParse<Wpf.Ui.Controls.SymbolRegular>(mod.IconSymbol, ignoreCase: true, out _),
                $"Module '{mod.Id}' has invalid IconSymbol '{mod.IconSymbol}'.");
        }
        foreach (var article in new HelpService().GetAllArticles())
        {
            Assert(Enum.TryParse<Wpf.Ui.Controls.SymbolRegular>(article.IconSymbol, ignoreCase: true, out _),
                $"Help article '{article.Id}' has invalid IconSymbol '{article.IconSymbol}'.");
        }
        return Task.CompletedTask;
    }

    internal static Task TestSettingsViewModelPolicyDisplay()
    {
        var unmanaged = new SettingsViewModel(EnterprisePolicyModel.None, Path.Combine(Path.GetTempPath(), "PilgrimTest_MissingExcl_" + Guid.NewGuid().ToString("N") + ".txt"));
        Assert(!unmanaged.IsPolicyManaged, "Default policy must be unmanaged.");
        Assert(unmanaged.PolicyBadgeText.Contains("Unmanaged"), $"Expected Unmanaged badge, got '{unmanaged.PolicyBadgeText}'.");

        string tempDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_Settings_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string exclFile = Path.Combine(tempDir, "exclusions.txt");
        try
        {
            File.WriteAllText(exclFile, "# comment\nC:\\Keep\\Data\nnode_modules\n");
            var policy = new EnterprisePolicyModel
            {
                PolicyEnforced = true,
                DisableUpdateCheck = true,
                EnforcedProfile = CleanupProfile.ServerSafe,
                MinAgeHoursFloor = 48,
                DisabledModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "recycle_bin" },
                ExcludedPaths = [@"D:\Backups"]
            };

            var managed = new SettingsViewModel(policy, exclFile);
            Assert(managed.IsPolicyManaged, "Managed policy must set IsPolicyManaged=true.");
            Assert(managed.PolicyBadgeText.Contains("Managed by Organization Policy"), "Expected Managed badge.");
            Assert(managed.EnforcedProfileDisplay.Contains("ServerSafe"), "Expected ServerSafe profile display.");
            Assert(managed.MinAgeHoursDisplay.Contains("48"), "Expected 48h floor display.");
            Assert(managed.UpdateCheckPolicyDisplay.Contains("Disabled"), "Expected update checks Disabled.");
            Assert(managed.DisabledModulesDisplay.Contains("recycle_bin"), "Expected recycle_bin locked.");
            Assert(managed.IsMachineExclusionsTrusted, "Temp exclusions file should load cleanly.");
            Assert(managed.ActiveExclusions.Count == 3, $"Expected 3 exclusions (1 HKLM + 2 file), got {managed.ActiveExclusions.Count}.");
        }
        finally
        {
            DeleteTestTree(tempDir);
        }
        return Task.CompletedTask;
    }

    internal static Task TestMainWindowAndViewsXamlLoad()
    {
        string repoRoot = FindRepoRoot();
        string themePath = Path.Combine(repoRoot, "Themes", "CobaltTheme.xaml");
        Assert(File.Exists(themePath), "Themes/CobaltTheme.xaml must exist.");
        using (var fs = File.OpenRead(themePath))
        {
            var dict = System.Windows.Markup.XamlReader.Load(fs) as System.Windows.ResourceDictionary;
            Assert(dict != null && dict.Contains("PilgrimCardStyle"), "CobaltTheme.xaml must load and define PilgrimCardStyle.");
        }

        string[] expectedViews =
        [
            "DashboardView", "ModulesView", "SpaceLensView", "DuplicatesView", "ApplicationsView",
            "DriversView", "StartupView", "TelemetryView", "PrivacyView", "TerminalView",
            "SchedulerView", "HelpView", "SettingsView", "AboutView"
        ];
        string mainWindowXaml = File.ReadAllText(Path.Combine(repoRoot, "MainWindow.xaml"));
        foreach (string view in expectedViews)
        {
            Assert(File.Exists(Path.Combine(repoRoot, "Views", $"{view}.xaml")), $"Views/{view}.xaml missing.");
            Assert(mainWindowXaml.Contains($"<views:{view} "), $"MainWindow.xaml must host <views:{view} />.");
        }
        return Task.CompletedTask;
    }
}
