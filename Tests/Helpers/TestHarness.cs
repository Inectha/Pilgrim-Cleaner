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

namespace LuminaCleaner.Tests;

internal static class TestHarness
{
    internal static int Passed { get; private set; }
    internal static int Failed { get; private set; }

    internal static void ResetCounters()
    {
        Passed = 0;
        Failed = 0;
    }

    internal static async Task RunTest(string name, Func<Task> test)
    {
        Console.Write($"[TEST] {name,-55} ... ");
        try
        {
            await test();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[PASS]");
            Console.ResetColor();
            Passed++;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FAIL]: {ex.Message}");
            Console.ResetColor();
            Failed++;
        }
    }

    internal static async Task AuditFeature(string name, Func<Task> test)
    {
        Console.Write($"[AUDIT] {name,-58} ... ");
        try
        {
            await test();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[VERIFIED OK]");
            Console.ResetColor();
            Passed++;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[ISSUE FOUND]: {ex.Message}");
            Console.ResetColor();
            Failed++;
        }
    }

        internal static void SetOwnerToCurrentUser(string path)
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var userSid = identity.User!;
        byte[] sid = new byte[userSid.BinaryLength];
        userSid.GetBinaryForm(sid, 0);

        const uint WRITE_OWNER = 0x00080000;
        const uint FILE_SHARE_ALL = 0x7;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;

        // Open the junction itself, not its target.
        using var handle = TestNative.CreateFileW(@"\\?\" + Path.GetFullPath(path), WRITE_OWNER, FILE_SHARE_ALL, IntPtr.Zero,
            OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new Exception($"Test setup failed: cannot open junction to set owner (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}).");

        uint result = TestNative.SetSecurityInfo(handle, 1 /* SE_FILE_OBJECT */, 1 /* OWNER_SECURITY_INFORMATION */,
            sid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (result != 0)
            throw new Exception($"Test setup failed: cannot set junction owner (error {result}).");
    }

    private static class TestNative
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        public static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(
            string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
            uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [System.Runtime.InteropServices.DllImport("advapi32.dll")]
        public static extern uint SetSecurityInfo(
            Microsoft.Win32.SafeHandles.SafeFileHandle handle, int objectType, uint securityInfo,
            byte[] psidOwner, IntPtr psidGroup, IntPtr pDacl, IntPtr pSacl);
    }

    internal static void DeleteTestTree(string baseDir, string? junction = null)
    {
        // Remove the junction itself first so cleanup can never touch its target.
        if (!string.IsNullOrEmpty(junction))
        {
            try { if (Directory.Exists(junction)) Directory.Delete(junction, false); } catch { }
        }
        try
        {
            foreach (var file in Directory.EnumerateFiles(baseDir, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(baseDir, true);
        }
        catch { }
    }


        internal static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }


        internal static void AssertPowerShellScriptParses(string script, string label)
    {
        string scriptFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_Script_" + Guid.NewGuid().ToString("N") + ".ps1");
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
            Assert(process.ExitCode == 0, $"{label} has {process.ExitCode} PowerShell syntax error(s).");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
    }


        internal static void AssertPowerShellSingleCommandStatement(string command, string label)
    {
        string scriptFile = Path.Combine(Path.GetTempPath(), "PilgrimTest_SingleCmd_" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(scriptFile, command, System.Text.Encoding.UTF8);
        try
        {
            var psi = new ProcessStartInfo(SystemTools.PowerShell,
                $"-NoProfile -NonInteractive -Command \"$e=$null; $ast=[System.Management.Automation.Language.Parser]::ParseFile('{scriptFile}',[ref]$null,[ref]$e); if ($e.Count -ne 0) {{ exit 1 }}; $cmds=$ast.FindAll({{param($n) $n -is [System.Management.Automation.Language.CommandAst]}},$true); if ($cmds.Count -ne 1) {{ exit 2 }}; exit 0\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(30000);
            Assert(process.ExitCode == 0, $"{label} failed single-command AST check (exit {process.ExitCode}): {command}");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
    }


    internal static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PilgrimCleaner.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root (PilgrimCleaner.csproj).");
    }

    internal static string FindCliExecutable()
    {
        string repoRoot = FindRepoRoot();
        string config = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Debug{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            ? "Debug"
            : "Release";
        string cliPath = Path.Combine(repoRoot, "cli", "bin", config, "net10.0-windows", "pilgrim.exe");
        if (File.Exists(cliPath)) return cliPath;
        return Path.Combine(AppContext.BaseDirectory, "pilgrim.exe");
    }

    internal static bool TryCreateJunction(string link, string target, out string reason)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(psi)!;
        process.WaitForExit(10000);
        string output = (process.StandardOutput.ReadToEnd() + " " + process.StandardError.ReadToEnd()).Trim();
        if (!Directory.Exists(link) || (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
        {
            reason = string.IsNullOrWhiteSpace(output) ? "Access is denied or not supported" : output;
            return false;
        }

        SetOwnerToCurrentUser(link);
        reason = string.Empty;
        return true;
    }
}

internal sealed class TestFolderCleanerModule : CleanerModuleBase
{
    private readonly string _path;

    public TestFolderCleanerModule(string path) => _path = path;

    public override string Id => "test_module";
    public override string Name => "Test Cleaner Module";
    public override string Description => "Test module for safety buffer verification.";
    public override string SecurityNotice => "Test safety buffer.";
    public override CleanerCategory Category => CleanerCategory.SystemTemp;
    public override string IconSymbol => "Folder24";

    public (bool Success, string? SkipReason) CleanSingleItemDirectly(CleanItemModel item, EngineOptions options)
    {
        return SafeDeleteFile(item.FullPath, options.DryRun);
    }

    public override Task<ModuleScanResult> ScanAsync(EngineOptions options, IProgress<ScanProgressReport> progress, CancellationToken ct)
    {
        ClearResults();
        var discovered = new List<CleanItemModel>();
        int skipped = 0;
        long totalBytes = 0;

        DateTime now = DateTime.UtcNow;
        foreach (var fi in SafeEnumerateFiles(_path))
        {
            if (now - GetNewestTimestampUtc(fi) < options.AgeSafetyBuffer)
            {
                skipped++;
                continue;
            }

            var item = new CleanItemModel
            {
                FullPath = fi.FullName,
                FileName = fi.Name,
                SizeBytes = fi.Length,
                LastModified = fi.LastWriteTime,
                Category = Category,
                ModuleName = Name,
                IsSelected = true
            };
            discovered.Add(item);
            totalBytes += fi.Length;
            AddDiscoveredItem(item);
        }

        return Task.FromResult(new ModuleScanResult(Id, discovered, totalBytes, 0, skipped, TimeSpan.Zero));
    }

    public override Task<ModuleCleanResult> CleanAsync(EngineOptions options, IProgress<CleanProgressReport> progress, CancellationToken ct)
    {
        int cleaned = 0;
        long bytes = 0;
        foreach (var item in DiscoveredItems.Where(i => i.IsSelected))
        {
            var (success, _) = SafeDeleteFile(item.FullPath, options.DryRun);
            if (success)
            {
                cleaned++;
                bytes += item.SizeBytes;
            }
        }
        return Task.FromResult(new ModuleCleanResult(Id, bytes, cleaned, 0, 0, TimeSpan.Zero));
    }
}
