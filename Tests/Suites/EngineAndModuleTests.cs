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

internal static class EngineAndModuleTests
{
    internal static Task TestBrowserNonDestructiveTargets()
    {
        var module = new BrowserCacheCleanerModule();
        // Verify Module properties
        Assert(module.Category == CleanerCategory.BrowserCache, "Category must be BrowserCache.");
        Assert(!module.RequiresElevation, "Browser cache cleaning must not require elevation.");

        // Security notice check
        Assert(module.SecurityNotice.Contains("NEVER touched") || module.SecurityNotice.Contains("Cookies"),
            "Security notice must clearly state cookies/passwords/history are preserved.");

        // Running detection check
        bool chromeRunning = module.IsChromeRunning;
        bool edgeRunning = module.IsEdgeRunning;
        string warning = module.RunningWarningMessage;
        Assert(!string.IsNullOrEmpty(warning), "RunningWarningMessage should not be empty.");

        return Task.CompletedTask;
    }

    internal static Task TestThrottledProgress()
    {
        int callbackCount = 0;
        var throttler = new ThrottledProgress<int>(TimeSpan.FromMilliseconds(50), val =>
        {
            Interlocked.Increment(ref callbackCount);
        });

        // Fire 50 rapid events in 10ms
        for (int i = 0; i < 50; i++)
        {
            throttler.Report(i);
        }

        // Without flush, callbacks should be strongly throttled (much less than 50)
        Assert(callbackCount <= 5, $"Throttled callbacks should be <= 5, was {callbackCount}.");

        // Flush must guarantee the latest value was dispatched
        throttler.Flush();
        Assert(callbackCount >= 1, "At least 1 callback should have been dispatched after flush.");
        return Task.CompletedTask;
    }

    internal static async Task TestDryRunEngine()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "LuminaTest_DryRun_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);

        try
        {
            string testFile = Path.Combine(testDir, "test_target.tmp");
            await File.WriteAllTextAsync(testFile, "Target to dry run");
            DateTime oldDry = DateTime.UtcNow.AddDays(-3);
            File.SetCreationTimeUtc(testFile, oldDry);
            File.SetLastWriteTimeUtc(testFile, oldDry);

            var module = new TestFolderCleanerModule(testDir);
            var options = new EngineOptions
            {
                AgeSafetyBuffer = TimeSpan.FromHours(24),
                DryRun = true // DRY RUN
            };

            await module.ScanAsync(options, new Progress<ScanProgressReport>(), CancellationToken.None);
            var cleanResult = await module.CleanAsync(options, new Progress<CleanProgressReport>(), CancellationToken.None);

            Assert(cleanResult.CleanedCount == 1, $"Expected 1 item marked cleaned in dry run, got {cleanResult.CleanedCount}.");
            Assert(File.Exists(testFile), "File MUST NOT be deleted when DryRun is true!");
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }


    internal static async Task TestDeveloperCacheModule()
    {
        var module = new DeveloperCacheCleanerModule();
        Assert(module.Id == "developer_caches", "Expected Id 'developer_caches'.");
        Assert(module.Category == CleanerCategory.DeveloperCaches, "Expected DeveloperCaches category.");

        var options = new EngineOptions();
        var progress = new Progress<ScanProgressReport>();
        var result = await module.ScanAsync(options, progress, CancellationToken.None);

        Assert(result != null, "Developer cache scan result cannot be null.");
    }

    internal static async Task TestServerLogsModule()
    {
        var module = new ServerLogsCleanerModule();
        Assert(module.Id == "server_logs", "Expected Id 'server_logs'.");
        Assert(module.Category == CleanerCategory.ServerLogs, "Expected ServerLogs category.");
        Assert(module.RequiresElevation, "Server logs module must require elevation.");

        var options = new EngineOptions { DryRun = true };
        var progress = new Progress<ScanProgressReport>();
        var result = await module.ScanAsync(options, progress, CancellationToken.None);
        Assert(result != null, "Server logs scan result cannot be null.");
    }

    internal static Task TestExecutionProfiles()
    {
        var engine = new EngineService();
        Assert(engine.Modules.Count == 8, $"Expected 8 modules registered in EngineService, got {engine.Modules.Count}.");

        // Test ServerSafe profile
        var serverOpts = new EngineOptions { Profile = CleanupProfile.ServerSafe };
        engine.ApplyProfile(serverOpts);
        Assert(engine.Modules.First(m => m.Id == "system_temp").IsEnabled, "ServerSafe should enable system_temp.");
        Assert(engine.Modules.First(m => m.Id == "server_logs").IsEnabled, "ServerSafe should enable server_logs.");
        Assert(!engine.Modules.First(m => m.Id == "browser_cache").IsEnabled, "ServerSafe must disable browser_cache.");
        Assert(!engine.Modules.First(m => m.Id == "developer_caches").IsEnabled, "ServerSafe must disable developer_caches.");

        // Test RDS profile
        var rdsOpts = new EngineOptions { Profile = CleanupProfile.Rds };
        engine.ApplyProfile(rdsOpts);
        Assert(rdsOpts.AllProfiles, "RDS profile must automatically enable AllProfiles.");
        Assert(engine.Modules.First(m => m.Id == "browser_cache").IsEnabled, "RDS profile should enable browser_cache.");
        Assert(engine.Modules.First(m => m.Id == "server_logs").IsEnabled, "RDS profile should enable server_logs.");

        return Task.CompletedTask;
    }

    internal static Task TestUserProfileResolver()
    {
        var profiles = UserProfileResolver.GetTargetUserProfiles(includeAllProfiles: false);
        Assert(profiles.Count >= 1, "UserProfileResolver must return at least the current user profile.");
        Assert(!profiles.Any(p => p.EndsWith("\\Public", StringComparison.OrdinalIgnoreCase)), "Public profile must be excluded.");
        Assert(!profiles.Any(p => p.EndsWith("\\Default", StringComparison.OrdinalIgnoreCase)), "Default profile must be excluded.");
        return Task.CompletedTask;
    }

    internal static async Task TestDismComponentModule()
    {
        var module = new DismComponentCleanerModule();
        Assert(module.Id == "dism_component_store", "Expected Id 'dism_component_store'.");
        Assert(module.RequiresElevation, "DISM module must declare elevation requirement.");

        var options = new EngineOptions { DryRun = true };
        var progress = new Progress<ScanProgressReport>();
        var result = await module.ScanAsync(options, progress, CancellationToken.None);

        Assert(result.Items.Count > 0, "DISM scan should produce targeted component entry.");
    }

    internal static async Task TestSpaceLensScanner()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "LuminaTest_SpaceLens_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);

        try
        {
            string hugeFile = Path.Combine(testDir, "test_archive.zip");
            string smallFile = Path.Combine(testDir, "small.txt");

            // Write 5 KB and 100 bytes
            byte[] dummyData = new byte[5 * 1024];
            new Random().NextBytes(dummyData);
            await File.WriteAllBytesAsync(hugeFile, dummyData);
            await File.WriteAllTextAsync(smallFile, "small file");

            var service = new SpaceLensService();
            // Test with 1 KB threshold
            var results = await service.ScanLibrariesAsync([testDir], 1024, null, CancellationToken.None);

            Assert(results.Count == 1, $"Expected 1 file above threshold, got {results.Count}.");
            Assert(results[0].FileName == "test_archive.zip", "Expected 'test_archive.zip' to be found.");
            Assert(results[0].FileCategory == "Archives", $"Expected FileCategory 'Archives', got {results[0].FileCategory}.");
        }
        finally
        {
            try { Directory.Delete(testDir, true); } catch { }
        }
    }

    internal static async Task TestDuplicatesFinder()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "LuminaTest_Dupes_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);

        try
        {
            string file1 = Path.Combine(testDir, "document_copy1.bin");
            string file2 = Path.Combine(testDir, "document_copy2.bin");
            string file3 = Path.Combine(testDir, "distinct.bin");

            byte[] identicalBytes = new byte[2048];
            Array.Fill(identicalBytes, (byte)0xAB);

            byte[] distinctBytes = new byte[2048];
            Array.Fill(distinctBytes, (byte)0xCD);

            await File.WriteAllBytesAsync(file1, identicalBytes);
            await File.WriteAllBytesAsync(file2, identicalBytes);
            await File.WriteAllBytesAsync(file3, distinctBytes);

            var service = new DuplicatesService();
            var groups = await service.FindDuplicatesAsync([testDir], null, CancellationToken.None);

            Assert(groups.Count == 1, $"Expected 1 duplicate group, got {groups.Count}.");
            Assert(groups[0].Copies.Count == 2, $"Expected 2 copies in duplicate group, got {groups[0].Copies.Count}.");
            Assert(groups[0].WastedBytes == 2048, $"Expected 2048 wasted bytes, got {groups[0].WastedBytes}.");
            Assert(groups[0].Copies[0].IsOriginal, "First copy should be designated original.");
            Assert(groups[0].Copies[1].IsSelected, "Second copy should be pre-selected for cleanup.");
        }
        finally
        {
            try { Directory.Delete(testDir, true); } catch { }
        }
    }

    internal static async Task TestDuplicatesOverlappingRoots()
    {
        string root = Path.Combine(Path.GetTempPath(), "PilgrimTest_DupOverlap_" + Guid.NewGuid().ToString("N"));
        string photos = Path.Combine(root, "Photos");
        Directory.CreateDirectory(photos);

        try
        {
            var unique = new byte[4096];
            new Random(42).NextBytes(unique);
            string onlyCopy = Path.Combine(photos, "holiday.jpg");
            await File.WriteAllBytesAsync(onlyCopy, unique);

            var service = new DuplicatesService();

            // Same folder reached via three overlapping roots (like Pictures redirected into Documents).
            var groups = await service.FindDuplicatesAsync([root, photos, root + "\\"], null, CancellationToken.None);
            Assert(groups.Count == 0, $"A single file must not be reported as its own duplicate, got {groups.Count} group(s).");

            // A real duplicate is still found, with two different paths.
            string realCopy = Path.Combine(root, "holiday (1).jpg");
            await File.WriteAllBytesAsync(realCopy, unique);
            groups = await service.FindDuplicatesAsync([root, photos], null, CancellationToken.None);
            Assert(groups.Count == 1 && groups[0].Copies.Count == 2, "Expected exactly one group with two copies.");
            Assert(groups[0].Copies.Select(c => c.FullPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2,
                "Copies in a group must be different files.");

            // The recycle helper refuses to remove a file "in favour of" itself.
            Assert(!service.RecycleDuplicate(onlyCopy, onlyCopy), "RecycleDuplicate must refuse when copy and kept file are the same.");
            Assert(File.Exists(onlyCopy), "The only copy must still exist.");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }


    internal static async Task TestEngineExcludePathSubtractsBytes()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_ExcludePath_" + Guid.NewGuid().ToString("N"));
        string keepSub = Path.Combine(testDir, "keep_me");
        string dropSub = Path.Combine(testDir, "clean_me");
        Directory.CreateDirectory(keepSub);
        Directory.CreateDirectory(dropSub);

        try
        {
            DateTime old = DateTime.UtcNow.AddDays(-5);
            string keepFile = Path.Combine(keepSub, "a.tmp");
            string dropFile = Path.Combine(dropSub, "b.tmp");
            await File.WriteAllBytesAsync(keepFile, new byte[1024]);
            await File.WriteAllBytesAsync(dropFile, new byte[2048]);
            File.SetCreationTimeUtc(keepFile, old);
            File.SetLastWriteTimeUtc(keepFile, old);
            File.SetCreationTimeUtc(dropFile, old);
            File.SetLastWriteTimeUtc(dropFile, old);

            var engine = new EngineService([new TestFolderCleanerModule(testDir)]);
            var options = new EngineOptions
            {
                AgeSafetyBuffer = TimeSpan.FromHours(24),
                ExcludedPaths = ["keep_me"]
            };
            var results = await engine.ScanAllAsync(options, new Progress<ScanProgressReport>(), CancellationToken.None);
            Assert(results.Count == 1, $"Expected 1 module result, got {results.Count}.");
            Assert(results[0].TotalBytes == 2048, $"Expected TotalBytes 2048 after --exclude-path, got {results[0].TotalBytes}.");
            Assert(results[0].SkippedBytes >= 1024, $"Expected excluded bytes accounted in SkippedBytes, got {results[0].SkippedBytes}.");
        }
        finally
        {
            DeleteTestTree(testDir);
        }
    }


    internal static Task TestBrowserCacheMultiBrowserAndFirefoxSafety()
    {
        string profileRoot = Path.Combine(Path.GetTempPath(), "PilgrimTest_BrowserProf_" + Guid.NewGuid().ToString("N"));
        string local = Path.Combine(profileRoot, "AppData", "Local");
        string roaming = Path.Combine(profileRoot, "AppData", "Roaming");
        string victimDir = Path.Combine(profileRoot, "victim_cache");

        string chromeCache = Path.Combine(local, @"Google\Chrome\User Data\Default\Cache");
        string braveCache = Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data\Default\Code Cache");
        string vivaldiCache = Path.Combine(local, @"Vivaldi\User Data\Profile 1\GPUCache");
        string firefoxEntries = Path.Combine(local, @"Mozilla\Firefox\Profiles\abc.default\cache2\entries");
        string firefoxRoaming = Path.Combine(roaming, @"Mozilla\Firefox\Profiles\abc.default");
        string firefoxJunc = Path.Combine(local, @"Mozilla\Firefox\Profiles\junc.default");

        Directory.CreateDirectory(chromeCache);
        Directory.CreateDirectory(braveCache);
        Directory.CreateDirectory(vivaldiCache);
        Directory.CreateDirectory(firefoxEntries);
        Directory.CreateDirectory(firefoxRoaming);
        Directory.CreateDirectory(victimDir);
        Directory.CreateDirectory(Path.Combine(victimDir, "cache2", "entries"));

        try
        {
            File.WriteAllText(Path.Combine(firefoxRoaming, "logins.json"), "keep passwords safe");
            Assert(TryCreateJunction(firefoxJunc, victimDir, out string reason), $"mklink /J failed: {reason}");

            var module = new BrowserCacheCleanerModule();
            var found = module.ResolveCacheDirectoriesForProfileRoot(profileRoot).ToList();

            Assert(found.Contains(chromeCache, StringComparer.OrdinalIgnoreCase), "Chrome cache should be discovered.");
            Assert(found.Contains(braveCache, StringComparer.OrdinalIgnoreCase), "Brave cache should be discovered.");
            Assert(found.Contains(vivaldiCache, StringComparer.OrdinalIgnoreCase), "Vivaldi cache should be discovered.");
            Assert(found.Contains(firefoxEntries, StringComparer.OrdinalIgnoreCase), "Firefox Local cache2\\entries should be discovered.");
            Assert(found.All(p => !p.Contains("Roaming", StringComparison.OrdinalIgnoreCase)),
                "Browser cache scan must NEVER touch Roaming profiles/logins/cookies.");
            Assert(found.All(p => !p.Contains("junc.default", StringComparison.OrdinalIgnoreCase)),
                "Browser cache scan must skip junctioned Firefox profiles.");
        }
        finally
        {
            DeleteTestTree(profileRoot, firefoxJunc);
        }
        return Task.CompletedTask;
    }

    internal static async Task TestDuplicatesHardlinkDeduplication()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_Hardlink_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);
        try
        {
            string fileA = Path.Combine(testDir, "original.bin");
            string fileB = Path.Combine(testDir, "hardlink.bin");
            byte[] payload = new byte[4096];
            for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i % 241);
            await File.WriteAllBytesAsync(fileA, payload);

            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c mklink /H \"{fileB}\" \"{fileA}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var proc = Process.Start(psi)!)
            {
                proc.WaitForExit(10000);
                Assert(proc.ExitCode == 0 && File.Exists(fileB), "Test setup failed: could not create NTFS hardlink.");
            }

            var service = new DuplicatesService();
            var groups = await service.FindDuplicatesAsync([testDir], null, CancellationToken.None);
            Assert(groups.Count == 0, $"Two NTFS hardlinks to the same file must NOT be reported as duplicates (got {groups.Count} groups).");
            Assert(!service.RecycleDuplicate(fileB, fileA), "RecycleDuplicate must refuse recycling a hardlink of the kept file.");
            Assert(File.Exists(fileA) && File.Exists(fileB), "Both hardlink paths must remain untouched.");
        }
        finally
        {
            DeleteTestTree(testDir);
        }
    }
}
