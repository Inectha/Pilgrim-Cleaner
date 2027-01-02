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

internal static class SecurityAndInteropTests
{
    internal static Task TestRecycleBinQuery()
    {
        bool success = NativeMethods.QueryRecycleBinTotal(out long bytes, out long items);
        Assert(success, "QueryRecycleBinTotal returned false.");
        Assert(bytes >= 0, $"Recycle bin bytes cannot be negative (got {bytes}).");
        Assert(items >= 0, $"Recycle bin items count cannot be negative (got {items}).");
        return Task.CompletedTask;
    }

    internal static Task TestRecycleBinStructLayout()
    {
        // With a wrong struct size Windows rejects the call (E_INVALIDARG) and the bin always looks empty.
        var info = new NativeMethods.SHQUERYRBINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        int hr = NativeMethods.SHQueryRecycleBin(Path.GetPathRoot(Environment.SystemDirectory), ref info);
        if (hr == unchecked((int)0x80070005)) // E_ACCESSDENIED on root drive in sandbox/standard user; fallback to global user bin
        {
            hr = NativeMethods.SHQueryRecycleBin(null, ref info);
        }
        Assert(hr == 0 || hr != unchecked((int)0x80070057), $"SHQueryRecycleBin rejected the struct (HRESULT 0x{hr:X8}, size {info.cbSize}).");
        return Task.CompletedTask;
    }

    internal static Task TestElevationCheck()
    {
        bool isElevated = NativeMethods.IsRunningAsAdministrator();
        // Just verify it evaluates without throwing exception
        Console.Write($"(Elevated={isElevated}) ");
        return Task.CompletedTask;
    }

    internal static async Task TestAgeSafetyBuffer()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "LuminaTest_AgeBuffer_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);

        try
        {
            string recentFile = Path.Combine(testDir, "recent.tmp");
            string oldFile = Path.Combine(testDir, "old.tmp");

            await File.WriteAllTextAsync(recentFile, "Recent temp data");
            await File.WriteAllTextAsync(oldFile, "Old temp data");

            // Set both creation and write times
            DateTime twoHoursAgo = DateTime.UtcNow.AddHours(-2);
            DateTime twoDaysAgo = DateTime.UtcNow.AddHours(-48);
            File.SetCreationTimeUtc(recentFile, twoHoursAgo);
            File.SetLastWriteTimeUtc(recentFile, twoHoursAgo); // 2 hours old (<24h)
            File.SetCreationTimeUtc(oldFile, twoDaysAgo);
            File.SetLastWriteTimeUtc(oldFile, twoDaysAgo);      // 48 hours old (>24h)

            var module = new TestFolderCleanerModule(testDir);
            var options = new EngineOptions
            {
                AgeSafetyBuffer = TimeSpan.FromHours(24)
            };

            var progress = new Progress<ScanProgressReport>();
            var result = await module.ScanAsync(options, progress, CancellationToken.None);

            Assert(result.Items.Count == 1, $"Expected exactly 1 file discovered, got {result.Items.Count}.");
            Assert(result.Items[0].FileName == "old.tmp", $"Expected 'old.tmp' to be targeted, got '{result.Items[0].FileName}'.");
            Assert(result.SkippedCount == 1, $"Expected 1 skipped file due to age safety buffer, got {result.SkippedCount}.");
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }

    internal static async Task TestLockedFileResilience()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "LuminaTest_Locked_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);

        try
        {
            string lockedFile = Path.Combine(testDir, "locked_app.log");
            await File.WriteAllTextAsync(lockedFile, "Log stream in use by active process");

            // Hold open lock
            using var fileStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var module = new TestFolderCleanerModule(testDir);
            // Deletion is only allowed below folders verified by a scan.
            await module.ScanAsync(new EngineOptions { AgeSafetyBuffer = TimeSpan.Zero }, new Progress<ScanProgressReport>(), CancellationToken.None);

            var item = new CleanItemModel
            {
                FullPath = lockedFile,
                FileName = "locked_app.log",
                SizeBytes = 100,
                LastModified = DateTime.Now.AddDays(-2),
                Category = CleanerCategory.SystemTemp,
                ModuleName = "TestModule",
                IsSelected = true
            };

            // Module clean should gracefully suppress IOException / lock and report SkippedLocked
            var options = new EngineOptions { DryRun = false };
            var progress = new Progress<CleanProgressReport>();

            var cleanResult = module.CleanSingleItemDirectly(item, options);

            Assert(!cleanResult.Success, "Expected delete to fail gracefully because file is locked.");
            Assert(cleanResult.SkipReason != null && cleanResult.SkipReason.Contains("locked"),
                $"Expected locked skip reason, got: {cleanResult.SkipReason}");
            Assert(File.Exists(lockedFile), "Locked file should still exist.");
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }

    internal static async Task TestJunctionRootRefused()
    {
        // A standard user points a cache folder (a scan root) at someone else's data.
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_JunctionRoot_" + Guid.NewGuid().ToString("N"));
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionRoot = Path.Combine(baseDir, "cache");
        Directory.CreateDirectory(victimDir);

        try
        {
            string victimFile = Path.Combine(victimDir, "important.docx");
            await File.WriteAllTextAsync(victimFile, "someone else's document");
            DateTime oldVictim = DateTime.UtcNow.AddDays(-3);
            File.SetCreationTimeUtc(victimFile, oldVictim);
            File.SetLastWriteTimeUtc(victimFile, oldVictim);
            Assert(TryCreateJunction(junctionRoot, victimDir, out string reason),
                $"Test setup failed: mklink /J is required for junction refusal verification ({reason}).");

            var module = new TestFolderCleanerModule(junctionRoot);
            var scan = await module.ScanAsync(new EngineOptions { AgeSafetyBuffer = TimeSpan.FromHours(24) }, new Progress<ScanProgressReport>(), CancellationToken.None);
            Assert(scan.Items.Count == 0, $"A user-created junction root must not be scanned, got {scan.Items.Count} items.");

            await module.CleanAsync(new EngineOptions { DryRun = false }, new Progress<CleanProgressReport>(), CancellationToken.None);
            Assert(File.Exists(victimFile), "File behind a junction root must never be deleted.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionRoot);
        }
    }

    internal static async Task TestJunctionSwapAfterScan()
    {
        // After the scan, a scanned subfolder is replaced by a junction to another folder
        // that contains a file with the same name (time-of-check/time-of-use attack).
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_JunctionSwap_" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(baseDir, "root");
        string sub = Path.Combine(root, "sub");
        string victimDir = Path.Combine(baseDir, "victim");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(victimDir);

        try
        {
            DateTime old = DateTime.UtcNow.AddDays(-3);
            string scannedFile = Path.Combine(sub, "old.log");
            string plainFile = Path.Combine(root, "plain.log");
            string victimFile = Path.Combine(victimDir, "old.log");
            await File.WriteAllTextAsync(scannedFile, "temp");
            await File.WriteAllTextAsync(plainFile, "temp");
            await File.WriteAllTextAsync(victimFile, "someone else's file");
            File.SetCreationTimeUtc(scannedFile, old);
            File.SetLastWriteTimeUtc(scannedFile, old);
            File.SetCreationTimeUtc(plainFile, old);
            File.SetLastWriteTimeUtc(plainFile, old);
            File.SetCreationTimeUtc(victimFile, old);
            File.SetLastWriteTimeUtc(victimFile, old);
            File.SetAttributes(plainFile, FileAttributes.ReadOnly); // read-only temp files must still be removed

            var module = new TestFolderCleanerModule(root);
            var scan = await module.ScanAsync(new EngineOptions { AgeSafetyBuffer = TimeSpan.FromHours(24) }, new Progress<ScanProgressReport>(), CancellationToken.None);
            Assert(scan.Items.Count == 2, $"Expected 2 scanned files, got {scan.Items.Count}.");

            Directory.Move(sub, sub + "_moved");
            Assert(TryCreateJunction(sub, victimDir, out string reason),
                $"Test setup failed: mklink /J is required for junction swap verification ({reason}).");

            await module.CleanAsync(new EngineOptions { DryRun = false }, new Progress<CleanProgressReport>(), CancellationToken.None);
            Assert(File.Exists(victimFile), "Delete must not follow a junction swapped in after the scan.");
            Assert(!File.Exists(plainFile), "A normal (read-only) file inside the verified root should still be deleted.");
        }
        finally
        {
            DeleteTestTree(baseDir, sub);
        }
    }

    internal static Task TestDriverInstallScriptSafety()
    {
        // A crafted update title (from Windows Update / WSUS) trying to break out with straight,
        // typographic and double quotes plus a subexpression.
        string hostileTitle = "Intel ' ‘ ’ \" ; $(New-Item C:\\pwned) ; Driver";
        string script = DriverHealthService.BuildDriverInstallScript(hostileTitle);
        Assert(!script.Contains("pwned"), "The update title must never appear in the script as code.");

        // Let PowerShell parse (not run) the script and report syntax errors.
        string scriptFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_DriverScript_" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(scriptFile, script);
        try
        {
            var psi = new ProcessStartInfo(SystemTools.PowerShell,
                $"-NoProfile -NonInteractive -Command \"$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile('{scriptFile}',[ref]$null,[ref]$e); exit $e.Count\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(30000);
            Assert(process.ExitCode == 0, $"Driver install script has {process.ExitCode} PowerShell syntax error(s).");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
        return Task.CompletedTask;
    }


    internal static async Task TestUpdateServiceSecurity()
    {
        const string validHash = "A1B2C3D4E5F60718293A4B5C6D7E8F90123456789ABCDEF0123456789ABCDEF0";
        string validReleaseJson = $@"{{
            ""tag_name"": ""v1.3.0"",
            ""draft"": false,
            ""prerelease"": false,
            ""html_url"": ""https://github.com/Inectha/Pilgrim-Cleaner/releases/tag/v1.3.0"",
            ""body"": ""Release notes for 1.3.0"",
            ""assets"": [
                {{
                    ""name"": ""PilgrimCleanerSetup.exe"",
                    ""size"": 4194304,
                    ""digest"": ""sha256:{validHash.ToLowerInvariant()}"",
                    ""browser_download_url"": ""https://github.com/Inectha/Pilgrim-Cleaner/releases/download/v1.3.0/PilgrimCleanerSetup.exe""
                }},
                {{
                    ""name"": ""SHA256SUMS.txt"",
                    ""size"": 192,
                    ""browser_download_url"": ""https://github.com/Inectha/Pilgrim-Cleaner/releases/download/v1.3.0/SHA256SUMS.txt""
                }}
            ]
        }}";

        // 1. Newer release detected
        var newer = UpdateService.ParseReleaseJson(validReleaseJson, "1.2.2");
        Assert(newer.IsUpdateAvailable, "v1.3.0 should be detected as newer than 1.2.2.");
        Assert(newer.LatestVersion == "1.3.0", $"Expected LatestVersion 1.3.0, got {newer.LatestVersion}.");
        Assert(newer.ExpectedSha256 == validHash, "Expected digest SHA-256 to be normalized to uppercase.");

        // 2. Same or newer local version -> no update
        var upToDate = UpdateService.ParseReleaseJson(validReleaseJson, "1.3.0");
        Assert(!upToDate.IsUpdateAvailable, "Same version must not report an update.");

        var ahead = UpdateService.ParseReleaseJson(validReleaseJson, "1.4.0");
        Assert(!ahead.IsUpdateAvailable, "Higher local version must not report an update.");

        // 3. Untrusted host or HTTP URL must be rejected
        string untrustedUrlJson = validReleaseJson.Replace(
            "https://github.com/Inectha/Pilgrim-Cleaner/releases/download/v1.3.0/PilgrimCleanerSetup.exe",
            "https://evil.example.com/PilgrimCleanerSetup.exe");
        var untrusted = UpdateService.ParseReleaseJson(untrustedUrlJson, "1.2.2");
        Assert(!untrusted.IsUpdateAvailable, "Release pointing to a non-GitHub download host must be refused.");
        Assert(string.IsNullOrEmpty(untrusted.InstallerDownloadUrl), "Untrusted installer URL must be cleared.");

        // 3b. GitHub URL on a DIFFERENT repository must be refused (repo-scoped pinning).
        Assert(!UpdateService.IsTrustedGitHubUrl("https://github.com/evil/other-repo/releases/download/v1.3.0/PilgrimCleanerSetup.exe"),
            "GitHub URL outside Inectha/Pilgrim-Cleaner must be refused.");
        Assert(!UpdateService.IsTrustedGitHubUrl("https://api.github.com/repos/evil/other-repo/releases/latest"),
            "GitHub API URL outside Inectha/Pilgrim-Cleaner must be refused.");
        Assert(!UpdateService.IsTrustedGitHubUrl("https://objects.githubusercontent.com/some/asset"),
            "CDN host must not be accepted directly as a primary trusted release URL.");
        Assert(UpdateService.IsTrustedGitHubDownloadRedirectUrl("https://objects.githubusercontent.com/some/asset"),
            "HTTPS objects.githubusercontent.com should be permitted as a validated redirect target.");
        Assert(UpdateService.IsTrustedGitHubDownloadRedirectUrl("https://release-assets.githubusercontent.com/some/asset"),
            "HTTPS release-assets.githubusercontent.com should be permitted as a validated redirect target.");
        Assert(!UpdateService.IsTrustedGitHubDownloadRedirectUrl("https://evil.example.com/asset"),
            "Untrusted redirect host must be refused.");

        // 3c. Cross-check API digest against SHA256SUMS.txt
        string otherHash = "00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF";
        bool threwOnDigestMismatch = false;
        try
        {
            UpdateService.ResolveAndCrossCheckExpectedHash(validHash, otherHash);
        }
        catch (InvalidDataException)
        {
            threwOnDigestMismatch = true;
        }
        Assert(threwOnDigestMismatch, "Mismatched API digest and SHA256SUMS.txt hash must throw InvalidDataException.");
        Assert(UpdateService.ResolveAndCrossCheckExpectedHash(validHash, validHash.ToLowerInvariant()) == validHash,
            "Matching API digest and SHA256SUMS.txt hash must succeed.");

        // 4. SHA256SUMS.txt parsing & stream verification
        string sumsText = $"{validHash}  PilgrimCleanerSetup.exe\r\n00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF  PilgrimCleaner-v1.3.0-Windows-x64.zip";
        string? parsedHash = UpdateService.ParseSha256ForAsset(sumsText, "PilgrimCleanerSetup.exe");
        Assert(parsedHash == validHash, $"Expected parsed hash {validHash}, got {parsedHash}.");

        byte[] payload = System.Text.Encoding.UTF8.GetBytes("Authentic installer binary payload");
        string realHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload));
        using (var ms = new MemoryStream(payload))
        {
            UpdateService.VerifyStreamSha256(ms, realHash);
        }

        // Tampered payload must throw InvalidDataException
        bool threwOnTamper = false;
        byte[] tampered = (byte[])payload.Clone();
        tampered[0] ^= 0xFF;
        using (var tamperedStream = new MemoryStream(tampered))
        {
            try
            {
                UpdateService.VerifyStreamSha256(tamperedStream, realHash);
            }
            catch (InvalidDataException)
            {
                threwOnTamper = true;
            }
        }
        Assert(threwOnTamper, "VerifyStreamSha256 must throw InvalidDataException when payload bytes do not match SHA-256.");

        // 5. LaunchInstallerAndRequestRestart must fail-closed for unregistered installer paths
        string fakeExe = Path.Combine(Path.GetTempPath(), "PilgrimTest_Unverified_" + Guid.NewGuid().ToString("N") + ".exe");
        await File.WriteAllTextAsync(fakeExe, "not a verified installer");
        try
        {
            var realUpdater = new UpdateService();
            bool launched = realUpdater.LaunchInstallerAndRequestRestart(fakeExe, out string? launchError);
            Assert(!launched, "LaunchInstallerAndRequestRestart must fail closed for an unregistered installer path.");
            Assert(launchError != null && launchError.Contains("no verified SHA-256 hash", StringComparison.OrdinalIgnoreCase),
                $"Expected fail-closed hash error, got: {launchError}");
        }
        finally
        {
            try { File.Delete(fakeExe); } catch { }
        }

        // 6. ViewModel integration with mock IUpdateService
        var fakeUpdateService = new FakeUpdateService(newer);
        var vm = new MainViewModel(new EngineService(), fakeUpdateService);
        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        Assert(vm.IsUpdateAvailable, "MainViewModel.IsUpdateAvailable should be true after detecting v1.3.0.");
        Assert(vm.LatestVersionText == "v1.3.0", $"Expected LatestVersionText 'v1.3.0', got '{vm.LatestVersionText}'.");
    }

    internal static Task TestUpdateRelaunchScriptSafety()
    {
        string hostileDir = @"C:\Temp\Pilgrim ' "" ; $(New-Item C:\pwned_update) ; Dir";
        string hostileExe = @"C:\Program Files\Pilgrim ' $(calc.exe) \PilgrimCleaner.exe";
        string script = UpdateService.BuildRelaunchScript(4242, hostileDir, hostileExe);

        Assert(!script.Contains("pwned_update"), "Hostile staging directory path must never appear as raw PowerShell code.");
        Assert(!script.Contains("calc.exe"), "Hostile executable path must never appear as raw PowerShell code.");
        Assert(script.Contains("ReparsePoint", StringComparison.Ordinal), "Update relaunch script must guard against reparse points before cleanup.");
        Assert(!script.Contains("Remove-Item -LiteralPath $stagingDir -Recurse", StringComparison.OrdinalIgnoreCase),
            "Update relaunch script must not recursively delete staging directory.");

        string scriptFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_UpdateScript_" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(scriptFile, script);
        try
        {
            var psi = new ProcessStartInfo(SystemTools.PowerShell,
                $"-NoProfile -NonInteractive -Command \"$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile('{scriptFile}',[ref]$null,[ref]$e); exit $e.Count\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(30000);
            Assert(process.ExitCode == 0, $"Update relaunch script has {process.ExitCode} PowerShell syntax error(s).");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
        return Task.CompletedTask;
    }

    internal static Task TestToastNotificationScriptSafety()
    {
        string hostileTitle = "Alert ' \" ; $(New-Item C:\\pwned_toast)";
        string hostileMsg = "Body ' $(calc.exe) > 2.0 GB";
        string script = SchedulerService.BuildToastNotificationScript(hostileTitle, hostileMsg, SchedulerService.ToastAppUserModelId);

        Assert(!script.Contains("pwned_toast"), "Hostile toast title must never appear as raw PowerShell code.");
        Assert(!script.Contains("calc.exe"), "Hostile toast message must never appear as raw PowerShell code.");

        string scriptFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_ToastScript_" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(scriptFile, script);
        try
        {
            var psi = new ProcessStartInfo(SystemTools.PowerShell,
                $"-NoProfile -NonInteractive -Command \"$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile('{scriptFile}',[ref]$null,[ref]$e); exit $e.Count\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(30000);
            Assert(process.ExitCode == 0, $"Toast notification script has {process.ExitCode} PowerShell syntax error(s).");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
        return Task.CompletedTask;
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        private readonly UpdateCheckResult _result;
        public FakeUpdateService(UpdateCheckResult result) => _result = result;
        public Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default) => Task.FromResult(_result);
        public Task<string> DownloadAndVerifyInstallerAsync(UpdateCheckResult update, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            progress?.Report(100.0);
            return Task.FromResult(@"C:\Temp\PilgrimCleanerSetup.exe");
        }
        public bool LaunchInstallerAndRequestRestart(string verifiedInstallerPath, out string? errorMessage)
        {
            errorMessage = "Dry-run test: restart suppressed.";
            return false;
        }
    }


    internal static async Task TestAgeBufferCreationTimeProtection()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_CtimeBuffer_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);
        try
        {
            string backdatedFile = Path.Combine(testDir, "extracted_fresh.tmp");
            await File.WriteAllTextAsync(backdatedFile, "freshly extracted with old mtime");
            File.SetLastWriteTimeUtc(backdatedFile, DateTime.UtcNow.AddDays(-5));
            File.SetCreationTimeUtc(backdatedFile, DateTime.UtcNow);

            var module = new TestFolderCleanerModule(testDir);
            var scan = await module.ScanAsync(new EngineOptions { AgeSafetyBuffer = TimeSpan.FromHours(24) }, new Progress<ScanProgressReport>(), CancellationToken.None);
            Assert(scan.Items.Count == 0, "A newly created file with backdated LastWriteTimeUtc must be protected by the 24h buffer.");
            Assert(scan.SkippedCount == 1, $"Expected 1 skipped file, got {scan.SkippedCount}.");
        }
        finally
        {
            DeleteTestTree(testDir);
        }
    }

    internal static Task TestEmptyDirAndRecycleBinGuardrails()
    {
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_SafeOps_" + Guid.NewGuid().ToString("N"));
        string victimDir = Path.Combine(baseDir, "victim");
        string realDir = Path.Combine(baseDir, "real_empty");
        string junctionDir = Path.Combine(baseDir, "junction_dir");
        Directory.CreateDirectory(victimDir);
        Directory.CreateDirectory(realDir);

        try
        {
            string victimFile = Path.Combine(victimDir, "keep.txt");
            File.WriteAllText(victimFile, "do not recycle or delete");
            Assert(TryCreateJunction(junctionDir, victimDir, out string reason), $"mklink /J failed: {reason}");

            // DeleteEmptyDirectoryIfAt must refuse a junction even if it points to victimDir.
            var (juncOk, _) = SafeFileOps.DeleteEmptyDirectoryIfAt(junctionDir, victimDir);
            Assert(!juncOk, "DeleteEmptyDirectoryIfAt must refuse a junction.");
            Assert(Directory.Exists(victimDir), "Victim directory must survive junction delete attempt.");

            // DeleteEmptyDirectoryIfAt must refuse a wrong expected final path.
            var (mismatchOk, _) = SafeFileOps.DeleteEmptyDirectoryIfAt(realDir, victimDir);
            Assert(!mismatchOk, "DeleteEmptyDirectoryIfAt must refuse mismatched final path.");
            Assert(Directory.Exists(realDir), "Real dir must survive mismatched expected path.");

            // SendToRecycleBin must refuse UNC paths and junctions.
            Assert(!NativeMethods.SendToRecycleBin(@"\\server\share\file.txt"), "SendToRecycleBin must refuse UNC paths.");
            Assert(!NativeMethods.SendToRecycleBin(junctionDir), "SendToRecycleBin must refuse a junction directory.");
            Assert(!NativeMethods.SendToRecycleBin(Path.Combine(junctionDir, "keep.txt")), "SendToRecycleBin must refuse a file inside a junction.");
            Assert(File.Exists(victimFile), "Victim file behind junction must remain untouched.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionDir);
        }
        return Task.CompletedTask;
    }

    internal static Task TestPrivacyJunctionRefused()
    {
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_PrivacyJunc_" + Guid.NewGuid().ToString("N"));
        string scanRoot = Path.Combine(baseDir, "recent");
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionSub = Path.Combine(scanRoot, "linked");
        Directory.CreateDirectory(scanRoot);
        Directory.CreateDirectory(victimDir);

        try
        {
            string victimFile = Path.Combine(victimDir, "secret.txt");
            File.WriteAllText(victimFile, "sensitive user data");
            Assert(TryCreateJunction(junctionSub, victimDir, out string reason), $"mklink /J failed: {reason}");

            var (count, _, _) = PrivacyService.AuditFolder(scanRoot, recursive: true);
            Assert(count == 0, $"PrivacyService.AuditFolder must skip junction contents, got {count} files.");

            int purged = PrivacyService.PurgeFolder(scanRoot, recursive: true);
            Assert(purged == 0, $"PrivacyService.PurgeFolder must skip junction contents, purged {purged} files.");
            Assert(File.Exists(victimFile), "Victim file behind junction must never be purged by PrivacyService.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionSub);
        }
        return Task.CompletedTask;
    }

    internal static async Task TestAppManagerRing1Security()
    {
        // 1. DeleteLeftoversAsync refuses junction inside leftover folder
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_AppJunc_" + Guid.NewGuid().ToString("N"));
        string fakeLocal = Path.Combine(baseDir, "Local");
        string fakeRoaming = Path.Combine(baseDir, "Roaming");
        string fakeProgramData = Path.Combine(baseDir, "ProgramData");
        string leftoverDir = Path.Combine(fakeLocal, "OldApp");
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionSub = Path.Combine(leftoverDir, "data_link");
        Directory.CreateDirectory(leftoverDir);
        Directory.CreateDirectory(fakeRoaming);
        Directory.CreateDirectory(fakeProgramData);
        Directory.CreateDirectory(victimDir);

        try
        {
            string victimFile = Path.Combine(victimDir, "keep_me.dat");
            File.WriteAllText(victimFile, "outside leftover");
            Assert(TryCreateJunction(junctionSub, victimDir, out string reason), $"mklink /J failed: {reason}");

            var svc = new AppManagerService(fakeLocal, fakeRoaming, fakeProgramData);
            var target = new LeftoverFolderModel { FolderPath = leftoverDir, IsSelected = true };
            bool ok = await svc.DeleteLeftoversAsync([target]);
            Assert(!ok, "DeleteLeftoversAsync must report failure when encountering a junction inside leftover directory.");
            Assert(File.Exists(victimFile), "Victim file behind nested leftover junction must remain untouched.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionSub);
        }

        // 2. BuildRemoveAppxScript injection safety
        string hostilePkg = "Pkg ' \" ; $(calc.exe)";
        string appxScript = AppManagerService.BuildRemoveAppxScript(hostilePkg);
        Assert(!appxScript.Contains("calc.exe"), "Hostile AppX package name must never appear raw in PowerShell script.");
        AssertPowerShellScriptParses(appxScript, "Remove-AppxPackage script");

        // 3. GetOrphanCleanupCommand neutralizes PowerShell 5.1 typographic single-quote injection & control chars
        var hostileOrphan = new AppItemModel
        {
            RegistryHive = Microsoft.Win32.RegistryHive.CurrentUser,
            RegistryKeyPath = @"SOFTWARE\Evil\App’ ; $(calc.exe) ; ‘"
        };
        string orphanCmd = AppManagerService.GetOrphanCleanupCommand(hostileOrphan);
        Assert(orphanCmd.Contains("\u2019\u2019", StringComparison.Ordinal) && orphanCmd.Contains("\u2018\u2018", StringComparison.Ordinal),
            "GetOrphanCleanupCommand must double typographic single quotes for PowerShell 5.1 safety.");
        AssertPowerShellSingleCommandStatement(orphanCmd, "Orphan cleanup command");

        var ctrlOrphan = new AppItemModel
        {
            RegistryHive = Microsoft.Win32.RegistryHive.CurrentUser,
            RegistryKeyPath = "SOFTWARE\\Evil\\Line1\nRemove-Item C:\\"
        };
        Assert(AppManagerService.GetOrphanCleanupCommand(ctrlOrphan) == string.Empty,
            "GetOrphanCleanupCommand must refuse registry paths containing control characters.");

        // Untrusted registry DisplayIcon values pointing to UNC shares must never be probed (SMB/NTLMv2 leak defense).
        Assert(AppManagerService.CleanIconPath(@"\\127.0.0.1\share\evil.ico,0") == string.Empty,
            "CleanIconPath must reject UNC paths.");
        Assert(AppManagerService.CleanIconPath("\"\\\\attacker.example\\share\\icon.exe\",0") == string.Empty,
            "CleanIconPath must reject quoted UNC paths.");
    }


    internal static Task TestDismAndSchedulerSecurity()
    {
        string dismScript = DismComponentCleanerModule.BuildElevatedDismScript();
        Assert(!dismScript.Contains("Start-Process dism.exe", StringComparison.OrdinalIgnoreCase),
            "DISM script must not reference bare dism.exe.");
        Assert(dismScript.Contains("if (-not $p)", StringComparison.Ordinal),
            "DISM script must handle declined UAC ($p is $null) with non-zero exit.");
        AssertPowerShellScriptParses(dismScript, "DISM elevated script");

        string hostileTask = "Task ' \" ; $(calc.exe)";
        string schedScript = SchedulerService.BuildUnregisterTaskScript(hostileTask);
        Assert(!schedScript.Contains("calc.exe"), "Hostile task name must never appear raw in unregister script.");
        AssertPowerShellScriptParses(schedScript, "Scheduler unregister script");

        var scheduler = new SchedulerService();
        Assert(!scheduler.IsTaskScheduled("foo\" & calc"), "IsTaskScheduled must reject invalid task names.");
        Assert(!SchedulerService.IsValidTime("25:99"), "IsValidTime must reject invalid times.");
        Assert(SchedulerService.IsValidTime("03:30"), "IsValidTime must accept valid HH:mm times.");
        return Task.CompletedTask;
    }


    internal static Task TestAuditReportExporterSafety()
    {
        string sanitized = AuditReportExporter.SanitizeCsvCell("=CMD|'/C calc'!A0");
        Assert(sanitized == "\"'=CMD|'/C calc'!A0\"", $"Unexpected CSV formula sanitization: {sanitized}");
        string sanitizedNewline = AuditReportExporter.SanitizeCsvCell("\n=CMD|'/C calc'!A0");
        Assert(sanitizedNewline.StartsWith("\"'", StringComparison.Ordinal),
            $"Leading newline before formula must still be neutralized: {sanitizedNewline}");

        var modules = new ICleanerModule[] { new TempCleanerModule() };
        string json = AuditReportExporter.FormatReport(modules, AuditReportFormat.Json, "1.3.0");
        using (var doc = JsonDocument.Parse(json))
        {
            Assert(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "Export JSON must include schemaVersion=1.");
        }
        string csv = AuditReportExporter.FormatReport(modules, AuditReportFormat.Csv, "1.3.0");
        Assert(csv.StartsWith("ModuleId,ModuleName,", StringComparison.Ordinal), "CSV header mismatch.");
        string txt = AuditReportExporter.FormatReport(modules, AuditReportFormat.Txt, "1.3.0");
        Assert(txt.Contains("Pilgrim Cleaner v1.3.0", StringComparison.Ordinal), "TXT header mismatch.");

        // Refuse exporting through a junction
        string baseDir = Path.Combine(Path.GetTempPath(), "PilgrimTest_ExportJunc_" + Guid.NewGuid().ToString("N"));
        string victimDir = Path.Combine(baseDir, "victim");
        string junctionDir = Path.Combine(baseDir, "export_link");
        Directory.CreateDirectory(victimDir);
        try
        {
            Assert(TryCreateJunction(junctionDir, victimDir, out string reason), $"mklink /J failed: {reason}");
            bool threw = false;
            try
            {
                AuditReportExporter.ExportToFile(Path.Combine(junctionDir, "report.json"), modules, AuditReportFormat.Json, "1.3.0");
            }
            catch (IOException)
            {
                threw = true;
            }
            Assert(threw, "AuditReportExporter must refuse writing through a junction directory.");
        }
        finally
        {
            DeleteTestTree(baseDir, junctionDir);
        }
        return Task.CompletedTask;
    }

    internal static Task TestAuthenticodeVerifierContracts()
    {
        // 1. x64/x86 Marshal.SizeOf sanity + online/offline revocation flag split
        Assert(Win32AuthenticodeVerifier.GetWinTrustDataStructSize() > 0, "WINTRUST_DATA struct size must be > 0.");
        Assert(Win32AuthenticodeVerifier.GetWinTrustFileInfoStructSize() > 0, "WINTRUST_FILE_INFO struct size must be > 0.");
        uint offlineFlags = Win32AuthenticodeVerifier.BuildProviderFlags(allowOnlineRevocation: false);
        uint onlineFlags = Win32AuthenticodeVerifier.BuildProviderFlags(allowOnlineRevocation: true);
        Assert((offlineFlags & Win32AuthenticodeVerifier.WTD_CACHE_ONLY_URL_RETRIEVAL) != 0,
            "Offline self-check must set WTD_CACHE_ONLY_URL_RETRIEVAL.");
        Assert((onlineFlags & Win32AuthenticodeVerifier.WTD_CACHE_ONLY_URL_RETRIEVAL) == 0 &&
               (onlineFlags & Win32AuthenticodeVerifier.WTD_REVOCATION_CHECK_CHAIN) != 0 &&
               (onlineFlags & Win32AuthenticodeVerifier.WTD_LIFETIME_SIGNING_FLAG) != 0,
            "Online update verification must check revocation chain and lifetime signing without cache-only lock.");

        // 2. Exact X.509 RDN CN/O publisher matching (rejects substring spoofs, OU spoofs, and empty allowlists)
        Assert(Win32AuthenticodeVerifier.MatchesAllowedPublisher("CN=SignPath Foundation, O=SignPath Foundation, C=AT", UpdateService.ExpectedPublisherSubjects),
            "Exact CN/O SignPath DN must match.");
        Assert(Win32AuthenticodeVerifier.MatchesAllowedPublisher("CN=Pilgrim Cleaner, O=Pilgrim Software, C=NL", UpdateService.ExpectedPublisherSubjects),
            "Exact O=Pilgrim Software DN must match.");
        Assert(!Win32AuthenticodeVerifier.MatchesAllowedPublisher("CN=Evil SignPath Foundation LLC, O=Other, C=US", UpdateService.ExpectedPublisherSubjects),
            "Substring spoof in CN must NOT match publisher pin.");
        Assert(!Win32AuthenticodeVerifier.MatchesAllowedPublisher("CN=Attacker, OU=Pilgrim Software, C=US", UpdateService.ExpectedPublisherSubjects),
            "OU spoof must NOT match publisher pin.");
        Assert(!Win32AuthenticodeVerifier.MatchesAllowedPublisher("CN=SignPath Foundation, O=SignPath Foundation, C=AT", []),
            "Empty publisher allowlist must fail closed.");

        var verifier = new Win32AuthenticodeVerifier();

        // 3. Real Win32 check on unsigned temp file must fail closed + useAsync:true must be explicitly rejected
        string tempFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_Unsigned_" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            File.WriteAllBytes(tempFile, [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]);
            using (var asyncStream = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
            {
                var asyncRes = verifier.VerifyFileStream(asyncStream, tempFile, UpdateService.ExpectedPublisherSubjects);
                Assert(!asyncRes.IsFullyVerified && asyncRes.FailureReason.Contains("synchronous", StringComparison.OrdinalIgnoreCase),
                    $"useAsync:true handle must be rejected cleanly with synchronous reason (got '{asyncRes.FailureReason}').");
            }

            using var unsignedStream = new FileStream(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: false);
            var unsignedRes = verifier.VerifyFileStream(unsignedStream, tempFile, UpdateService.ExpectedPublisherSubjects);
            Assert(!unsignedRes.IsTrustedSignature, "Unsigned file must NOT be treated as trusted.");
            Assert(!unsignedRes.IsFullyVerified, "Unsigned file must NOT be fully verified.");

            var enforcedUpdater = new UpdateService(verifier, requireAuthenticodeOverride: true);
            Assert(!enforcedUpdater.VerifyStreamForTest(unsignedStream, tempFile, out string? unsignedErr) && !string.IsNullOrWhiteSpace(unsignedErr),
                "Enforced UpdateService must reject unsigned installer stream.");
        }
        finally
        {
            try { File.Delete(tempFile); } catch { }
        }

        // 4. Real Win32 check on genuinely embedded Authenticode-signed binary (dotnet.exe):
        //    - Works after SHA-256 read to EOF on a synchronous ReadWrite/Share.Read stream (mirrors DownloadAndVerifyInstallerAsync)
        //    - MUST fail SignPath/Pilgrim publisher pin (proves no "any-signed" bypass)
        //    - IsBinarySignedByExpectedPublisher MUST return false (prevents dotnet.exe host false self-enforcement)
        string msSignedBinary = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (!File.Exists(msSignedBinary))
        {
            string? runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDir))
            {
                string candidate = Path.GetFullPath(Path.Combine(runtimeDir, "..", "..", "..", "dotnet.exe"));
                if (File.Exists(candidate)) msSignedBinary = candidate;
            }
        }
        Assert(File.Exists(msSignedBinary), $"Expected embedded Authenticode-signed dotnet.exe at '{msSignedBinary}'.");
        using (var msStream = new FileStream(msSignedBinary, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: false))
        {
            // Simulate reading stream to EOF via SHA-256 before WinVerifyTrust
            _ = System.Security.Cryptography.SHA256.HashData(msStream);
            var msRes = verifier.VerifyFileStream(msStream, msSignedBinary, UpdateService.ExpectedPublisherSubjects);
            Assert(msRes.IsTrustedSignature, $"Expected binary '{msSignedBinary}' to carry a valid embedded Authenticode signature (got 0x{msRes.WinTrustStatus:X8}: {msRes.FailureReason}).");
            Assert(!msRes.MatchesPublisherPin, $"Microsoft binary '{msRes.SignerSubject}' must NOT match Pilgrim/SignPath publisher pin!");
            Assert(!msRes.IsFullyVerified, "Wrong-publisher signed binary must NOT pass IsFullyVerified.");

            var enforcedUpdater = new UpdateService(verifier, requireAuthenticodeOverride: true);
            Assert(!enforcedUpdater.VerifyStreamForTest(msStream, msSignedBinary, out string? pinErr) &&
                   pinErr != null && pinErr.Contains("publisher", StringComparison.OrdinalIgnoreCase),
                $"Enforced UpdateService must reject wrong publisher (got '{pinErr}').");
        }
        Assert(!verifier.IsBinarySignedByExpectedPublisher(msSignedBinary, UpdateService.ExpectedPublisherSubjects, out _),
            "Microsoft-signed dotnet.exe must NOT trigger self-signature enforcement.");

        // 5. Verify build-release.ps1 checks all managed 1st-party DLLs + timestamp + publisher when -RequireSigned
        string buildScript = File.ReadAllText(Path.Combine(FindRepoRoot(), "build-release.ps1"));
        foreach (string required in new[] { "PilgrimCleaner.dll", "pilgrim.dll", "PilgrimCleaner.Core.dll", "PilgrimCleaner.resources.dll", "TimeStamperCertificate", "VerifyInstaller" })
        {
            Assert(buildScript.Contains(required, StringComparison.Ordinal),
                $"build-release.ps1 is missing required signature-gate entry '{required}'.");
        }

        // 6. Verify a synchronous ReadWrite/FileShare.Read stream (matching DownloadAndVerifyInstallerAsync) succeeds on a real signed copy
        string tempSignedCopy = Path.Combine(Path.GetTempPath(), "PilgrimTest_SignedCopy_" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            File.Copy(msSignedBinary, tempSignedCopy, overwrite: true);
            using var rwStream = new FileStream(tempSignedCopy, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 81920, useAsync: false);
            _ = System.Security.Cryptography.SHA256.HashData(rwStream);
            var rwRes = verifier.VerifyFileStream(rwStream, tempSignedCopy, ["Microsoft Corporation"]);
            Assert(rwRes.IsTrustedSignature && rwRes.MatchesPublisherPin && rwRes.HasCodeSigningEku,
                $"Synchronous ReadWrite stream failed WinVerifyTrust: 0x{rwRes.WinTrustStatus:X8} {rwRes.FailureReason}");
        }
        finally
        {
            try { File.Delete(tempSignedCopy); } catch { }
        }

        // 7. Self-signature anti-downgrade: a signed running executable automatically enforces Authenticode without any flag
        var fakeSignedProcessVerifier = new FakeSignedProcessVerifier();
        var autoEnforcedUpdater = new UpdateService(fakeSignedProcessVerifier, requireAuthenticodeOverride: null);
        Assert(autoEnforcedUpdater.IsAuthenticodeEnforced(), "Signed process must automatically enforce Authenticode (anti-downgrade).");

        return Task.CompletedTask;
    }

    private sealed class FakeSignedProcessVerifier : IAuthenticodeVerifier
    {
        public AuthenticodeVerificationResult VerifyFileStream(
            FileStream openReadStream,
            string displayPath,
            IReadOnlyList<string> allowedPublishers,
            bool allowOnlineRevocation = false) =>
            new(false, false, false, false, 0x800B0100, "", "", "Unsigned mock");

        public bool IsCurrentProcessAuthenticodeSigned(IReadOnlyList<string> allowedPublishers, out string? signerSubject)
        {
            signerSubject = "CN=SignPath Foundation";
            return true;
        }
    }
}
