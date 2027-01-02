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

internal static class WindowsSystemsTests
{
    internal static async Task TestAppManagerEnumeration()
    {
        var appService = new AppManagerService();
        var apps = await appService.GetInstalledApplicationsAsync();
        Assert(apps != null, "Installed applications list cannot be null.");

        // Guardrail verification: No KB updates or System Components
        foreach (var app in apps!)
        {
            Assert(!string.IsNullOrWhiteSpace(app.DisplayName), "Discovered app must have non-empty DisplayName.");
            Assert(!app.DisplayName.StartsWith("KB", StringComparison.OrdinalIgnoreCase) || !char.IsDigit(app.DisplayName.ElementAtOrDefault(2)),
                $"Security hotfix '{app.DisplayName}' was not properly excluded from uninstaller targets.");
            Assert(!app.IsSystemComponent, $"System component '{app.DisplayName}' must not be targeted for uninstallation.");
        }
    }

    internal static async Task TestLeftoverSafetyGuardrails()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "PilgrimTest_Leftovers_" + Guid.NewGuid().ToString("N"));
        string fakeLocal = Path.Combine(tempRoot, "Local");
        string fakeRoaming = Path.Combine(tempRoot, "Roaming");
        string fakeProgramData = Path.Combine(tempRoot, "ProgramData");
        Directory.CreateDirectory(fakeLocal);
        Directory.CreateDirectory(fakeRoaming);
        Directory.CreateDirectory(fakeProgramData);

        var appService = new AppManagerService(fakeLocal, fakeRoaming, fakeProgramData);
        var dummyApp = new AppItemModel
        {
            DisplayName = "TestDummySoftware_12345",
            Publisher = "PilgrimTests",
            InstallLocation = Path.Combine(fakeLocal, "TestDummySoftware_12345")
        };

        string testPath = dummyApp.InstallLocation;
        try
        {
            Directory.CreateDirectory(testPath);
            File.WriteAllText(Path.Combine(testPath, "dummy.dat"), "residual telemetry data");

            var leftovers = await appService.ScanLeftoversAsync(dummyApp);
            Assert(leftovers.Count > 0, "ScanLeftoversAsync should detect the dummy leftover folder.");
            Assert(leftovers.All(l => l.FolderPath.StartsWith(fakeLocal, StringComparison.OrdinalIgnoreCase)),
                "Leftover folder must reside strictly within isolated test AppData hierarchy.");

            // Purge leftover safely
            bool deleted = await appService.DeleteLeftoversAsync(leftovers);
            Assert(deleted, "DeleteLeftoversAsync should successfully purge candidate leftover directories.");
            Assert(!Directory.Exists(testPath), "Target leftover directory should be erased after purge.");
        }
        finally
        {
            DeleteTestTree(tempRoot);
        }
    }

    internal static async Task TestLeftoverSpoofingGuardrails()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "PilgrimTest_Spoof_" + Guid.NewGuid().ToString("N"));
        string fakeLocal = Path.Combine(tempRoot, "Local");
        string fakeRoaming = Path.Combine(tempRoot, "Roaming");
        string fakeProgramData = Path.Combine(tempRoot, "ProgramData");
        Directory.CreateDirectory(fakeLocal);
        Directory.CreateDirectory(fakeRoaming);
        Directory.CreateDirectory(fakeProgramData);

        var appService = new AppManagerService(fakeLocal, fakeRoaming, fakeProgramData);
        string id = Guid.NewGuid().ToString("N")[..8];

        string liveName = "PilgrimTest_Live_" + id;
        string liveDir = Path.Combine(fakeLocal, liveName);
        string sharedDir = Path.Combine(fakeProgramData, "PilgrimTest_Shared_" + id);

        try
        {
            Directory.CreateDirectory(liveDir);
            Directory.CreateDirectory(sharedDir);

            // 1. App is still registered (e.g. the uninstaller was cancelled): nothing may be pre-selected.
            var liveApp = new AppItemModel
            {
                DisplayName = liveName,
                InstallLocation = liveDir,
                RegistryHive = Microsoft.Win32.RegistryHive.CurrentUser,
                RegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion" // exists, so "still registered"
            };
            var liveLeftovers = await appService.ScanLeftoversAsync(liveApp);
            Assert(liveLeftovers.All(l => !l.IsSelected), "Folders of a still-installed app must never be pre-selected.");
            await appService.DeleteLeftoversAsync(liveLeftovers);
            Assert(Directory.Exists(liveDir), "Purging with default selection must not delete a still-installed app.");

            // 2. Registry values with path tricks must not produce candidates.
            var escapeApp = new AppItemModel { DisplayName = @"..\..\PilgrimTest_Escape" };
            Assert((await appService.ScanLeftoversAsync(escapeApp)).Count == 0, "A DisplayName with '..' must be ignored.");

            var sharedNameApp = new AppItemModel { DisplayName = "Microsoft" };
            Assert((await appService.ScanLeftoversAsync(sharedNameApp)).Count == 0, "Shared folder names must be ignored.");

            // 3. A per-user (HKCU) entry may not point its install folder at machine-wide data.
            var perUserApp = new AppItemModel
            {
                DisplayName = "PilgrimTest_PerUser_" + id,
                InstallLocation = sharedDir,
                IsPerUserEntry = true
            };
            var perUserLeftovers = await appService.ScanLeftoversAsync(perUserApp);
            Assert(perUserLeftovers.All(l => !l.FolderPath.Equals(sharedDir, StringComparison.OrdinalIgnoreCase)),
                "A per-user entry must not be able to target a ProgramData folder.");

            // 4. Shared install folders are never offered, even for per-machine entries.
            string commonFiles = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
            var commonApp = new AppItemModel { DisplayName = "PilgrimTest_Common_" + id, InstallLocation = commonFiles };
            var commonLeftovers = await appService.ScanLeftoversAsync(commonApp);
            Assert(commonLeftovers.All(l => !l.FolderPath.Equals(commonFiles, StringComparison.OrdinalIgnoreCase)),
                "'Common Files' must never be offered as a leftover.");
        }
        finally
        {
            DeleteTestTree(tempRoot);
        }
    }

    internal static async Task TestAppManagerOrphanGuardrails()
    {
        // 1. Verify ParseUninstallCommand
        var (quotedExe, quotedArgs) = AppManagerService.ParseUninstallCommand("\"C:\\Program Files\\App\\unins000.exe\" /SILENT");
        Assert(quotedExe == @"C:\Program Files\App\unins000.exe", "Quoted executable path should be parsed without quotes.");
        Assert(quotedArgs == "/SILENT", "Arguments should be parsed correctly.");

        var (bareExe, bareArgs) = AppManagerService.ParseUninstallCommand(@"C:\App\uninstall.exe -force");
        Assert(bareExe == @"C:\App\uninstall.exe", "Unquoted executable path should be parsed correctly.");
        Assert(bareArgs == "-force", "Arguments should be parsed correctly.");

        // 2. Verify IsUninstallerMissing
        var orphanApp = new AppItemModel
        {
            DisplayName = "Orphaned Game Launcher",
            UninstallString = "\"C:\\NonExistent_Fake_Dir_99999\\unins000.exe\" /SILENT",
            RegistryHive = Microsoft.Win32.RegistryHive.LocalMachine,
            RegistryView = Microsoft.Win32.RegistryView.Registry32,
            RegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OrphanGameLauncher_is1"
        };
        bool isMissing = AppManagerService.IsUninstallerMissing(orphanApp, out string? missingExe);
        Assert(isMissing, "IsUninstallerMissing should return true when the uninstaller executable does not exist on disk.");
        Assert(missingExe == @"C:\NonExistent_Fake_Dir_99999\unins000.exe", "Missing uninstaller path should match parsed target.");

        // Packaged apps and msiexec are not flagged as missing exe
        var msiApp = new AppItemModel
        {
            DisplayName = "Msi Installer App",
            UninstallString = "MsiExec.exe /X{12345678-ABCD-1234-ABCD-1234567890AB}"
        };
        Assert(!AppManagerService.IsUninstallerMissing(msiApp, out _), "MsiExec apps should never be flagged as missing local uninstaller.");

        var storeApp = new AppItemModel
        {
            DisplayName = "Store Package App",
            IsPackagedApp = true
        };
        Assert(!AppManagerService.IsUninstallerMissing(storeApp, out _), "Packaged store apps should never be flagged as missing uninstaller.");

        // 3. Verify GetOrphanCleanupCommand generates targeted, non-destructive PowerShell command
        string cleanupCmdHklm32 = AppManagerService.GetOrphanCleanupCommand(orphanApp);
        Assert(cleanupCmdHklm32.Contains(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\OrphanGameLauncher_is1"),
            "Generated command should target WOW6432Node for 32-bit HKLM entries.");
        Assert(cleanupCmdHklm32.StartsWith("Remove-Item -LiteralPath '", StringComparison.OrdinalIgnoreCase),
            "Generated command must use single-quoted Remove-Item -LiteralPath.");

        var hkcuApp = new AppItemModel
        {
            DisplayName = "Per User App",
            RegistryHive = Microsoft.Win32.RegistryHive.CurrentUser,
            RegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PerUserApp1"
        };
        string cleanupCmdHkcu = AppManagerService.GetOrphanCleanupCommand(hkcuApp);
        Assert(cleanupCmdHkcu.Contains(@"HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PerUserApp1"),
            "Generated command should target HKCU for per-user apps.");

        // 4. Verify ViewModel intercepts orphan uninstalls and opens drawer without launching process
        var vm = new LuminaCleaner.ViewModels.AppManagerViewModel();
        await vm.UninstallApplicationAsync(orphanApp);
        Assert(vm.IsOrphanDrawerOpen, "Orphan drawer should open when attempting to uninstall an app with missing uninstaller.");
        Assert(vm.CurrentOrphanApp == orphanApp, "CurrentOrphanApp should be set to the targeted orphan app.");
        Assert(vm.OrphanPowerShellCommand == cleanupCmdHklm32, "OrphanPowerShellCommand should be populated in the ViewModel.");

        vm.DismissOrphanDrawerCommand.Execute(null);
        Assert(!vm.IsOrphanDrawerOpen, "Dismissing orphan drawer should set IsOrphanDrawerOpen to false.");
    }

    internal static async Task TestDriverHealthClassification()
    {
        var driverService = new DriverHealthService();
        var drivers = await driverService.GetInstalledDriversAsync();
        Assert(drivers != null, "Drivers list cannot be null.");

        // Verify category mapping logic
        foreach (var d in drivers!)
        {
            Assert(!string.IsNullOrWhiteSpace(d.DeviceName), "Driver device name must not be blank.");
            Assert(Enum.IsDefined(typeof(DriverCategory), d.Category), "Driver category must be a recognized DriverCategory enum.");
        }
    }

    internal static async Task TestWindowsUpdateDriverSession()
    {
        var driverService = new DriverHealthService();
        // Native Windows Update session search test
        var updates = await driverService.CheckWhqlUpdatesAsync();
        Assert(updates != null, "Windows Update driver query returned null.");
        foreach (var u in updates!)
        {
            Assert(!string.IsNullOrWhiteSpace(u.Title), "Driver update package must contain a title.");
            Assert(u.IsWhqlCertified, "Updates discovered via native Windows Update session must be WHQL certified.");
        }
    }

    internal static Task TestDriverUpdateCorrelation()
    {
        var driverService = new DriverHealthService();
        var drivers = new System.Collections.Generic.List<DriverItemModel>
        {
            new() { DeviceName = "Intel(R) Watchdog Timer Driver", DeviceClass = "SYSTEM" },
            new() { DeviceName = "Standard SATA AHCI Controller", DeviceClass = "HDC" }
        };

        var updates = new System.Collections.Generic.List<DriverUpdateModel>
        {
            new()
            {
                Title = "Intel - System - 9/19/2017 - 11.7.0.1000",
                DriverModel = "Intel(R) Watchdog Timer Driver (Intel(R) WDT)",
                DriverVersion = "11.7.0.1000",
                DriverVerDate = "2017-09-19"
            }
        };

        driverService.CorrelateDriversWithUpdates(drivers, updates);

        var watchdog = drivers[0];
        Assert(watchdog.HasPendingUpdate, "Watchdog driver should have pending update detected.");
        Assert(!watchdog.IsUpToDate, "Watchdog driver should be marked as not up to date.");
        Assert(watchdog.MatchingUpdate == updates[0], "Watchdog driver should reference the matching update package.");

        var sata = drivers[1];
        Assert(!sata.HasPendingUpdate, "SATA driver without pending update should not be flagged.");
        Assert(sata.IsUpToDate, "SATA driver should be marked as up to date.");

        return Task.CompletedTask;
    }


    internal static async Task TestStartupAccelerator()
    {
        var service = new StartupService();
        var items = await service.GetStartupItemsAsync(CancellationToken.None);

        Assert(items != null, "Startup items collection cannot be null.");
        Console.Write($"({items!.Count} entries) ");
    }

    internal static async Task TestTelemetryService()
    {
        var service = new SystemTelemetryService();
        var telemetry = await service.SampleTelemetryAsync();

        Assert(telemetry.RamTotalBytes > 0, "Total RAM cannot be zero.");
        Assert(telemetry.RamAvailableBytes > 0, "Available RAM cannot be zero.");
        Assert(telemetry.RamUsagePercent > 0 && telemetry.RamUsagePercent <= 100, $"RAM usage percent must be 1-100% (got {telemetry.RamUsagePercent}%).");
        Assert(!string.IsNullOrWhiteSpace(telemetry.CpuName), "CPU Name must be detected.");
        Assert(telemetry.Drives != null, "Storage Drives collection cannot be null.");
        Console.Write($"(RAM={telemetry.FormattedRamUsed}/{telemetry.FormattedRamTotal}, CPU={telemetry.CpuName}) ");
    }

    internal static async Task TestPrivacyService()
    {
        var service = new PrivacyService();
        var targets = await service.AuditPrivacyAsync(CancellationToken.None);

        Assert(targets.Count >= 3, $"Expected at least 3 privacy targets, got {targets.Count}.");
        Assert(targets.Any(t => t.Id == "recent_items"), "Recent items target must be present.");
        Assert(targets.Any(t => t.Id == "clipboard_buffer"), "Clipboard buffer target must be present.");

        var recent = targets.First(t => t.Id == "recent_items");
        Assert(recent.DiscoveredTraces != null, "DiscoveredTraces collection must not be null.");

        // Verify PurgePrivacyAsync in PrivacyViewModel resets target UI state safely without cross-thread violations
        var vm = new LuminaCleaner.ViewModels.PrivacyViewModel(service);
        var dummyTarget = new LuminaCleaner.Models.PrivacyTargetModel
        {
            Id = "test_custom_target",
            Title = "Test Target",
            Description = "Testing Purge Behavior",
            Category = "Testing",
            IconSymbol = "Apps16",
            ItemCount = 1,
            SizeBytes = 256,
            IsSelected = true
        };
        dummyTarget.DiscoveredTraces.Add(new LuminaCleaner.Models.PrivacyTraceItemModel
        {
            FileName = "test_trace.tmp",
            FilePath = "C:\\test\\test_trace.tmp",
            SizeBytes = 256
        });
        vm.Targets.Add(dummyTarget);
        await vm.PurgePrivacyAsync();

        Assert(dummyTarget.IsCleaned, "Target should be marked cleaned after purge.");
        Assert(dummyTarget.ItemCount == 0, "Target item count should be 0 after purge.");
        Assert(dummyTarget.SizeBytes == 0, "Target size bytes should be 0 after purge.");
        Assert(dummyTarget.DiscoveredTraces.Count == 0, "DiscoveredTraces collection must be cleared on UI thread.");
    }

    internal static Task TestHelpService()
    {
        var service = new HelpService();
        var all = service.GetAllArticles();
        Assert(all.Count >= 12, $"Expected at least 12 documentation chapters, got {all.Count}.");

        // Test search query (English and alias)
        var bufferResults = service.SearchArticles("buffer", "All");
        Assert(bufferResults.Count > 0, "Expected search for 'buffer' to return results.");
        Assert(bufferResults.Any(a => a.Id == "safety_manifesto"), "Search for 'buffer' should return safety manifesto chapter.");

        // Test category filter (both English and legacy alias)
        var storageResults = service.SearchArticles("", "Storage & Cleanup");
        Assert(storageResults.Count >= 3, $"Expected at least 3 storage chapters, got {storageResults.Count}.");

        var storageAliasResults = service.SearchArticles("", "Opslag & Schoonmaken");
        Assert(storageAliasResults.Count >= 3, $"Expected at least 3 storage chapters via alias, got {storageAliasResults.Count}.");

        // Test keyword search
        var whqlResults = service.SearchArticles("whql", "All");
        Assert(whqlResults.Any(a => a.Id == "driver_health"), "Search for 'whql' should return driver health chapter.");

        Console.Write($"({all.Count} English chapters) ");
        return Task.CompletedTask;
    }


    internal static Task TestDriverAudioMatchingAndSchedulerXml()
    {
        // Regression test: an AudioProcessingObject driver must NOT match an unrelated GPU update.
        var audioDriver = new DriverItemModel
        {
            DeviceName = "Realtek AudioProcessingObject",
            Category = DriverCategory.Audio
        };
        var gpuUpdate = new DriverUpdateModel
        {
            Title = "NVIDIA Display Adapter Update",
            DriverModel = "RTX 4090"
        };
        var apoUpdate = new DriverUpdateModel
        {
            Title = "Realtek AudioProcessingObject Extension",
            DriverModel = "AudioProcessingObject"
        };
        Assert(!DriverHealthService.MatchesDriver(audioDriver, gpuUpdate),
            "AudioProcessingObject driver must NOT match an unrelated GPU update.");
        Assert(DriverHealthService.MatchesDriver(audioDriver, apoUpdate),
            "AudioProcessingObject driver should match a matching APO update.");

        // Locale-independent schtasks XML parsing
        const string sampleXml = @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>
    <CalendarTrigger>
      <StartBoundary>2027-01-03T03:30:00</StartBoundary>
      <ScheduleByWeek>
        <DaysOfWeek><Sunday /></DaysOfWeek>
      </ScheduleByWeek>
    </CalendarTrigger>
  </Triggers>
  <Settings><Enabled>true</Enabled></Settings>
</Task>";
        var model = new ScheduledTaskStatusModel();
        Assert(SchedulerService.ParseTaskXml(sampleXml, model), "ParseTaskXml should succeed on valid weekly XML.");
        Assert(model.IsScheduled && model.Status == "Ready", "Parsed XML status should be Ready.");
        Assert(model.ScheduleDetails.Contains("Sunday", StringComparison.OrdinalIgnoreCase) && model.ScheduleDetails.Contains("03:30"),
            $"Unexpected ScheduleDetails: {model.ScheduleDetails}");

        // DTD / XXE prohibition check
        const string dtdXml = "<!DOCTYPE task [<!ENTITY xxe 'evil'>]><Task><Settings><Enabled>true</Enabled></Settings></Task>";
        Assert(!SchedulerService.ParseTaskXml(dtdXml, new ScheduledTaskStatusModel()),
            "ParseTaskXml must reject XML containing a DTD declaration.");
        return Task.CompletedTask;
    }


}
