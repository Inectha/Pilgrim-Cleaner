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
        foreach (string required in new[] { "audit", "clean", "status", "modules", "duplicates", "spacelens", "startup", "drivers", "apps", "policy", "--no-store", "--limit", "--schema-version", "--detailed-exit-code", "--min-size-mb", "--check-whql", "--timeout", "--min-free-gb", "schemaVersion" })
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

    internal static Task TestAccessibilityGuardrails()
    {
        string repoRoot = FindRepoRoot();
        string themeXaml = File.ReadAllText(Path.Combine(repoRoot, "Themes", "CobaltTheme.xaml"));
        Assert(themeXaml.Contains("x:Key=\"PilgrimFocusVisualStyle\""), "CobaltTheme.xaml must define PilgrimFocusVisualStyle.");
        Assert(themeXaml.Contains("x:Key=\"BrushTextMuted\""), "CobaltTheme.xaml must define BrushTextMuted.");

        var xamlFiles = new List<string>
        {
            Path.Combine(repoRoot, "App.xaml"),
            Path.Combine(repoRoot, "Themes", "CobaltTheme.xaml"),
            Path.Combine(repoRoot, "MainWindow.xaml")
        };
        xamlFiles.AddRange(Directory.EnumerateFiles(Path.Combine(repoRoot, "Views"), "*.xaml", SearchOption.TopDirectoryOnly));

        var buttonRegex = new Regex(@"<Button\b(.*?)(?:/>|>(.*?)</Button>)", RegexOptions.Singleline | RegexOptions.Compiled);
        var violations = new List<string>();
        foreach (string file in xamlFiles)
        {
            string rel = Path.GetRelativePath(repoRoot, file);
            string text = File.ReadAllText(file);
            if (text.Contains("FocusVisualStyle=\"{x:Null}\"", StringComparison.OrdinalIgnoreCase))
                violations.Add($"{rel} disables focus ring with FocusVisualStyle=\"{{x:Null}}\".");
            if (text.Contains("IsDefault=\"True\"", StringComparison.OrdinalIgnoreCase))
                violations.Add($"{rel} sets IsDefault=\"True\" (unsafe default focus).");
            if (Regex.IsMatch(text, @"Foreground=""#(?:475569|64748B)""", RegexOptions.IgnoreCase))
                violations.Add($"{rel} contains low-contrast #475569/#64748B foreground.");

            foreach (Match m in buttonRegex.Matches(text))
            {
                string attrs = m.Groups[1].Value;
                string body = m.Groups[2].Value;
                bool hasName = attrs.Contains("AutomationProperties.Name=", StringComparison.Ordinal) ||
                               Regex.IsMatch(attrs, @"\bContent\s*=\s*""[^""]+""") ||
                               body.Contains("<TextBlock", StringComparison.Ordinal) ||
                               body.Contains("Text=", StringComparison.Ordinal);
                if (!hasName)
                    violations.Add($"{rel} has an icon-only Button missing AutomationProperties.Name.");
            }
        }
        Assert(violations.Count == 0, "Accessibility guardrail violations:\n" + string.Join("\n", violations));

        // Verify DonutGaugeAutomationPeer exposes readable progress telemetry (dedicated STA thread)
        Exception? staError = null;
        string peerName = string.Empty;
        System.Windows.Automation.Peers.AutomationControlType peerType = default;
        var staThread = new Thread(() =>
        {
            try
            {
                var gauge = new LuminaCleaner.Controls.DonutGaugeControl
                {
                    Value = 0.75,
                    PrimaryText = "4.20 GB",
                    SecondaryText = "Recoverable Storage",
                    StatusBadgeText = "Ready"
                };
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(gauge);
                Assert(peer != null, "DonutGaugeControl must expose an AutomationPeer.");
                peerType = peer!.GetAutomationControlType();
                peerName = peer.GetName();
            }
            catch (Exception ex)
            {
                staError = ex;
            }
        });
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();
        if (staError != null) throw staError;

        Assert(peerType == System.Windows.Automation.Peers.AutomationControlType.ProgressBar,
            "DonutGaugeAutomationPeer must report ProgressBar control type.");
        Assert(peerName.Contains("4.20 GB") && peerName.Contains("75%"), $"Unexpected DonutGaugeAutomationPeer name: '{peerName}'.");
        return Task.CompletedTask;
    }

    internal static async Task TestLocalizationParityAndCliCultureIsolation()
    {
        string repoRoot = FindRepoRoot();
        string enPath = Path.Combine(repoRoot, "Resources", "Strings.resx");
        string nlPath = Path.Combine(repoRoot, "Resources", "Strings.nl.resx");
        Assert(File.Exists(enPath) && File.Exists(nlPath), "Both Strings.resx and Strings.nl.resx must exist.");

        static Dictionary<string, string> LoadResx(string path)
        {
            var doc = System.Xml.Linq.XDocument.Load(path);
            return doc.Root!.Elements("data")
                .ToDictionary(
                    e => e.Attribute("name")!.Value,
                    e => e.Element("value")?.Value ?? string.Empty,
                    StringComparer.Ordinal);
        }

        var en = LoadResx(enPath);
        var nl = LoadResx(nlPath);
        Assert(en.Count >= 50, $"Expected at least 50 localization keys, got {en.Count}.");

        var missingInNl = en.Keys.Except(nl.Keys).ToList();
        var extraInNl = nl.Keys.Except(en.Keys).ToList();
        Assert(missingInNl.Count == 0, "Keys missing in Strings.nl.resx: " + string.Join(", ", missingInNl));
        Assert(extraInNl.Count == 0, "Extra keys in Strings.nl.resx: " + string.Join(", ", extraInNl));

        var placeholderRegex = new Regex(@"\{\d+\}", RegexOptions.Compiled);
        foreach (var kvp in en)
        {
            Assert(!string.IsNullOrWhiteSpace(kvp.Value), $"Empty EN value for '{kvp.Key}'.");
            Assert(!string.IsNullOrWhiteSpace(nl[kvp.Key]), $"Empty NL value for '{kvp.Key}'.");
            var enPh = placeholderRegex.Matches(kvp.Value).Select(m => m.Value).OrderBy(x => x).ToList();
            var nlPh = placeholderRegex.Matches(nl[kvp.Key]).Select(m => m.Value).OrderBy(x => x).ToList();
            Assert(enPh.SequenceEqual(nlPh), $"Placeholder mismatch for '{kvp.Key}': EN=[{string.Join(",", enPh)}] vs NL=[{string.Join(",", nlPh)}].");
        }

        // Verify live switching & fr-FR -> EN fallback
        var loc = LuminaCleaner.Localization.LocalizationManager.Instance;
        loc.ApplyCultureForTest(CultureInfo.GetCultureInfo("fr-FR"));
        Assert(loc.GetString("Nav_Modules") == "Storage Modules", $"fr-FR must fall back to EN, got '{loc.GetString("Nav_Modules")}'.");
        loc.ApplyCultureForTest(CultureInfo.GetCultureInfo("nl-NL"));
        Assert(loc.GetString("Nav_Modules") == "Opslagmodules", $"nl-NL must resolve NL value, got '{loc.GetString("Nav_Modules")}'.");
        loc.ApplyCultureForTest(CultureInfo.GetCultureInfo("en-US"));

        // Verify UserPreferencesService allowlist + junction refusal
        Assert(UserPreferencesService.NormalizeLanguage("NL") == "nl", "NormalizeLanguage must accept 'NL'.");
        Assert(UserPreferencesService.NormalizeLanguage("../../evil") == "auto", "Invalid language must normalize to 'auto'.");
        Assert(UserPreferencesService.NormalizeLanguage("de-DE") == "auto", "Unsupported language must normalize to 'auto'.");

        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_Prefs_" + Guid.NewGuid().ToString("N"));
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionDir = Path.Combine(baseDir, "junction");
        Directory.CreateDirectory(victimDir);
        try
        {
            string prefsFile = Path.Combine(victimDir, "preferences.json");
            var prefs = new UserPreferencesService(prefsFile);
            Assert(prefs.SaveLanguage("nl", out string? saveErr), $"SaveLanguage failed: {saveErr}");
            Assert(prefs.LoadLanguage() == "nl", "Expected saved preference 'nl'.");

            File.WriteAllText(prefsFile, new string(' ', 5000) + "{\"language\":\"nl\"}");
            Assert(prefs.LoadLanguage() == "auto", "Oversized (>4 KB) preferences.json must fall back to 'auto'.");

            Assert(TryCreateJunction(junctionDir, victimDir, out string jReason), $"mklink /J failed: {jReason}");
            var junctionPrefs = new UserPreferencesService(Path.Combine(junctionDir, "preferences.json"));
            Assert(!junctionPrefs.SaveLanguage("en", out _), "SaveLanguage must refuse writing through a junction.");
            Assert(junctionPrefs.LoadLanguage() == "auto", "LoadLanguage must refuse reading through a junction.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionDir);
        }

        // Verify HelpService has 14 chapters (incl. settings_policy) and canonical CategoryId filtering works in NL
        var help = new HelpService(key => loc.TryGetStringForCulture(key, CultureInfo.GetCultureInfo("nl-NL")));
        Assert(help.GetAllArticles().Count == 14, $"Expected 14 help chapters, got {help.GetAllArticles().Count}.");
        Assert(help.GetAllArticles().Any(a => a.Id == "settings_policy"), "Chapter 14 'settings_policy' must exist.");
        Assert(help.SearchArticles("", "safety").Any(a => a.Id == "settings_policy"), "Canonical CategoryId 'safety' must return settings_policy.");
        Assert(help.SearchArticles("uitsluitingen", "Alles").Any(a => a.Id == "settings_policy"), "NL keyword search must match settings_policy.");

        // Verify CLI JSON stays English & InvariantCulture regardless of UI culture env vars
        string cliExe = FindCliExecutable();
        var psi = new ProcessStartInfo(cliExe, "status --json")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["DOTNET_CLI_UI_LANGUAGE"] = "nl-NL";
        using var proc = Process.Start(psi)!;
        string stdout = await proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        Assert(proc.ExitCode == 0, $"CLI status --json failed under nl-NL UI env ({proc.ExitCode}).");
        using var doc = JsonDocument.Parse(stdout);
        Assert(doc.RootElement.GetProperty("command").GetString() == "status", "CLI JSON command must stay English.");
        Assert(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "Default CLI schemaVersion must stay 1.");
    }
}
