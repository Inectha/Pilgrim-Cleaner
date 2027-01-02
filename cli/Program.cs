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
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Cli.Commands;
using LuminaCleaner.Models;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli;

public static class Program
{
    public static readonly string CliVersion = LuminaCleaner.AppInfo.Version;
    public const int JsonSchemaVersion = 1;

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        bool wantsJson = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase) || a.Equals("-j", StringComparison.OrdinalIgnoreCase));
        bool wantsEventLog = args.Any(a => a.Equals("--event-log", StringComparison.OrdinalIgnoreCase));
        int requestedSchema = 1;
        string? rawCommand = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--schema-version", StringComparison.OrdinalIgnoreCase) && args[i + 1].Trim() == "2")
            {
                requestedSchema = 2;
            }
        }
        CancellationTokenSource? timeoutCts = null;

        try
        {
            if (args.Length == 0)
            {
                return TerminalManual.RenderManual("overview", !Console.IsOutputRedirected);
            }

            string command = args[0].Trim().ToLowerInvariant();
            if (command is "--version" or "-v" or "version")
            {
                Console.WriteLine($"Pilgrim Cleaner CLI v{CliVersion} (.NET {Environment.Version} / {RuntimeInformation.OSDescription})");
                return 0;
            }

            if (command is "--help" or "-h" or "/?" or "help")
            {
                string? topic = args.Length > 1 ? args[1] : "overview";
                return TerminalManual.RenderManual(topic, !Console.IsOutputRedirected);
            }

            if (command is "man" or "manual")
            {
                bool useColor = !Console.IsOutputRedirected && !args.Any(a => a.Equals("--no-color", StringComparison.OrdinalIgnoreCase));
                string? topic = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : "overview";
                return TerminalManual.RenderManual(topic, useColor);
            }

            if (!CliOptionsParser.TryParseArguments(args, out var parsed, out string? parseError))
            {
                CliOutput.WriteCliError(parsed.Json || wantsJson, parseError ?? "Invalid command-line arguments.", 4, parsed.UseColor, requestedSchema, parsed.Command);
                if (!parsed.Json && !wantsJson)
                {
                    Console.Error.WriteLine("Run 'pilgrim man' or 'pilgrim --help' for usage instructions.");
                }
                return 4;
            }

            CancellationToken effectiveToken = cts.Token;
            if (parsed.TimeoutSeconds.HasValue)
            {
                timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(parsed.TimeoutSeconds.Value));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, timeoutCts.Token);
                effectiveToken = linked.Token;
                int result = await DispatchCommandAsync(parsed, effectiveToken);
                effectiveToken.ThrowIfCancellationRequested();
                return result;
            }

            return await DispatchCommandAsync(parsed, effectiveToken);
        }
        catch (OperationCanceledException) when (timeoutCts is not null && timeoutCts.IsCancellationRequested && !cts.IsCancellationRequested)
        {
            const string msg = "Operation timed out (--timeout limit exceeded).";
            if (wantsEventLog)
            {
                EventLogService.WriteEvent(EventLogService.EventIdExecutionError, EventLogEntryType.Error, msg);
            }
            CliOutput.WriteCliError(wantsJson, msg, 5, !Console.IsOutputRedirected, requestedSchema, rawCommand);
            return 5;
        }
        catch (OperationCanceledException)
        {
            if (wantsJson)
            {
                CliOutput.WriteCliError(true, "Operation aborted by user signal (Ctrl+C).", 10, false, requestedSchema, rawCommand);
            }
            else
            {
                Console.Error.WriteLine("\n[CANCELLED] Operation aborted by user signal (Ctrl+C).");
            }
            return 10;
        }
        catch (Exception ex)
        {
            if (wantsEventLog)
            {
                EventLogService.WriteEvent(
                    EventLogService.EventIdExecutionError,
                    EventLogEntryType.Error,
                    $"Unhandled CLI execution error: {ex.Message}");
            }

            if (wantsJson)
            {
                CliOutput.WriteCliError(true, ex.Message, 10, false, requestedSchema, rawCommand);
            }
            else
            {
                Console.Error.WriteLine($"[FATAL ERROR] {ex.Message}");
            }
            return 10;
        }
        finally
        {
            timeoutCts?.Dispose();
        }
    }

    private static Task<int> DispatchCommandAsync(CliOptions parsed, CancellationToken ct) =>
        parsed.Command switch
        {
            "audit" or "scan" => AuditCleanCommands.ExecuteAuditAsync(parsed, ct),
            "clean" or "purge" => AuditCleanCommands.ExecuteCleanAsync(parsed, ct),
            "status" or "vitals" or "info" => SystemCommands.ExecuteStatusAsync(parsed),
            "modules" or "list" => Task.FromResult(SystemCommands.ExecuteModulesList(parsed)),
            "duplicates" or "dupes" => DiscoveryCommands.ExecuteDuplicatesAsync(parsed, ct),
            "spacelens" or "large" => DiscoveryCommands.ExecuteSpaceLensAsync(parsed, ct),
            "startup" or "boot" => SystemCommands.ExecuteStartupAsync(parsed, ct),
            "drivers" or "whql" => SystemCommands.ExecuteDriversAsync(parsed, ct),
            "apps" or "software" or "inventory" => SystemCommands.ExecuteAppsAsync(parsed, ct),
            "policy" => Task.FromResult(SystemCommands.ExecutePolicyShow(parsed)),
            _ => Task.FromResult(CliOutput.UnknownCommand(parsed.Command, parsed.Json, parsed.UseColor, parsed.SchemaVersion))
        };

    // Thin forwarding helpers preserving internal test entry points.
    internal static bool TryParseArguments(string[] args, out CliOptions options, out string? error) =>
        CliOptionsParser.TryParseArguments(args, out options, out error);

    internal static EngineOptions BuildEngineOptions(CliOptions opts, EnterprisePolicyModel? policy = null) =>
        CliOptionsParser.BuildEngineOptions(opts, policy);

    internal static bool ConfigureModules(EngineService engine, CliOptions opts, EngineOptions engineOptions, out string? error, EnterprisePolicyModel? policy = null) =>
        CliOptionsParser.ConfigureModules(engine, opts, engineOptions, out error, policy);

    internal static bool IsDriveRootPath(string path) =>
        CliOptionsParser.IsDriveRootPath(path);
}
