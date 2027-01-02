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
using System.Text.Json;
using LuminaCleaner.Interop;
using LuminaCleaner.Services;

namespace LuminaCleaner.Cli;

/// <summary>
/// Uniform, strongly typed CLI JSON envelope for opt-in <c>--schema-version 2</c>
/// (scheduled to become the default in <c>v2.0.0</c>).
/// Machine keys, status codes, and numeric formatting remain strictly English / InvariantCulture.
/// </summary>
internal sealed record CliV2Envelope<T>(
    int SchemaVersion,
    string Command,
    string Version,
    DateTime TimestampUtc,
    string ComputerName,
    bool IsAdministrator,
    bool PolicyEnforced,
    string Status,
    int ExitCode,
    string? Error,
    T Data);

internal static class SchemaV2
{
    internal const int Version = 2;

    internal static CliV2Envelope<T> Create<T>(
        string command,
        string status,
        int exitCode,
        T data,
        string? error = null,
        bool? policyEnforced = null) =>
        new(
            SchemaVersion: Version,
            Command: command,
            Version: Program.CliVersion,
            TimestampUtc: DateTime.UtcNow,
            ComputerName: Environment.MachineName,
            IsAdministrator: NativeMethods.IsRunningAsAdministrator(),
            PolicyEnforced: policyEnforced ?? EnterprisePolicyService.Load().PolicyEnforced,
            Status: status,
            ExitCode: exitCode,
            Error: error,
            Data: data);

    internal static void Write<T>(
        string command,
        string status,
        int exitCode,
        T data,
        string? error = null,
        bool? policyEnforced = null)
    {
        var envelope = Create(command, status, exitCode, data, error, policyEnforced);
        Console.WriteLine(JsonSerializer.Serialize(envelope, CliOutput.JsonOptions));
    }
}
