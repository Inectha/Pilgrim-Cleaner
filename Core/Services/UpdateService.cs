// Lumina Cleaner - Enterprise Windows Disk Cleaner & Optimizer
// Copyright (C) 2026 Pilgrim Software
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
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;

namespace LuminaCleaner.Services;

/// <summary>
/// Queries the official GitHub Releases API for newer Pilgrim Cleaner releases,
/// verifies the downloaded Inno Setup installer against SHA256SUMS.txt before execution,
/// and coordinates a silent update + application restart.
/// </summary>
public sealed class UpdateService : IUpdateService
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/Inectha/Pilgrim-Cleaner/releases/latest";
    public const string RepositoryReleasesPathPrefix = "/Inectha/Pilgrim-Cleaner/";
    public const string RepositoryApiPathPrefix = "/repos/Inectha/Pilgrim-Cleaner/";
    public const string InstallerAssetName = "PilgrimCleanerSetup.exe";
    public const string ChecksumsAssetName = "SHA256SUMS.txt";

    /// <summary>
    /// Allowed Authenticode publisher substrings once SignPath code signing is active.
    /// Rejects arbitrary third-party or unrelated CA-signed binaries.
    /// </summary>
    public static readonly string[] ExpectedPublisherSubjects = ["SignPath Foundation", "Pilgrim Software"];

    // Flipped to true in Ring 4B after SignPath OSS signing goes live.
    // Even while false, signed builds automatically enforce Authenticode (anti-downgrade).
    // No HKCU, environment-variable, or CLI bypass exists.
    internal const bool RequireAuthenticodeByDefault = false;

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();
    private static readonly ConcurrentDictionary<string, string> VerifiedInstallerHashes = new(StringComparer.OrdinalIgnoreCase);

    private readonly IAuthenticodeVerifier _authenticodeVerifier;
    private readonly bool? _requireAuthenticodeOverride;

    public UpdateService() : this(new Win32AuthenticodeVerifier(), null) { }

    internal UpdateService(IAuthenticodeVerifier authenticodeVerifier, bool? requireAuthenticodeOverride = null)
    {
        ArgumentNullException.ThrowIfNull(authenticodeVerifier);
        _authenticodeVerifier = authenticodeVerifier;
        _requireAuthenticodeOverride = requireAuthenticodeOverride;
    }

    public bool IsAuthenticodeEnforced() =>
        _requireAuthenticodeOverride ??
        (RequireAuthenticodeByDefault || _authenticodeVerifier.IsCurrentProcessAuthenticodeSigned(ExpectedPublisherSubjects, out _));

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PilgrimCleaner", AppInfo.Version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static async Task<HttpResponseMessage> SendWithValidatedRedirectsAsync(
        string initialUrl,
        HttpCompletionOption completionOption,
        CancellationToken cancellationToken,
        int maxRedirects = 5)
    {
        if (!IsTrustedGitHubUrl(initialUrl))
        {
            throw new InvalidOperationException("Refusing to connect to an untrusted URL outside Inectha/Pilgrim-Cleaner.");
        }

        string currentUrl = initialUrl;
        for (int redirectCount = 0; redirectCount <= maxRedirects; redirectCount++)
        {
            var response = await SharedHttpClient.GetAsync(currentUrl, completionOption, cancellationToken);
            if (!IsRedirectStatus(response.StatusCode))
            {
                return response;
            }

            Uri? location = response.Headers.Location;
            response.Dispose();

            if (location is null)
            {
                throw new InvalidOperationException("GitHub returned a redirect response without a Location header.");
            }

            Uri nextUri = location.IsAbsoluteUri ? location : new Uri(new Uri(currentUrl), location);
            string nextUrl = nextUri.AbsoluteUri;
            if (!IsTrustedGitHubUrl(nextUrl) && !IsTrustedGitHubDownloadRedirectUrl(nextUrl))
            {
                throw new InvalidOperationException($"Refusing to follow redirect to untrusted host or path: {nextUri.Host}");
            }

            currentUrl = nextUrl;
        }

        throw new InvalidOperationException("Too many redirects while contacting GitHub Releases.");
    }

    private static bool IsRedirectStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (EnterprisePolicyService.Load().DisableUpdateCheck)
        {
            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                CurrentVersion = AppInfo.Version,
                ErrorMessage = "Update checks are disabled by enterprise policy (HKLM)."
            };
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(15));

            using var response = await SendWithValidatedRedirectsAsync(LatestReleaseApiUrl, HttpCompletionOption.ResponseContentRead, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    IsUpdateAvailable = false,
                    ErrorMessage = $"GitHub Releases API returned HTTP {(int)response.StatusCode}."
                };
            }

            string json = await response.Content.ReadAsStringAsync(cts.Token);
            return ParseReleaseJson(json, AppInfo.Version);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                ErrorMessage = $"Could not check for updates: {ex.Message}"
            };
        }
    }

    public static UpdateCheckResult ParseReleaseJson(string json, string currentVersionString)
    {
        if (!TryParseSemanticVersion(currentVersionString, out Version? currentVersion) || currentVersion is null)
        {
            currentVersion = new Version(0, 0, 0);
        }

        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("draft", out JsonElement draftEl) && draftEl.ValueKind == JsonValueKind.True)
        {
            return new UpdateCheckResult { IsUpdateAvailable = false, CurrentVersion = currentVersion.ToString(3) };
        }

        if (root.TryGetProperty("prerelease", out JsonElement preEl) && preEl.ValueKind == JsonValueKind.True)
        {
            return new UpdateCheckResult { IsUpdateAvailable = false, CurrentVersion = currentVersion.ToString(3) };
        }

        string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) && tagEl.ValueKind == JsonValueKind.String
            ? tagEl.GetString() ?? string.Empty
            : string.Empty;

        if (!TryParseSemanticVersion(tagName, out Version? latestVersion) || latestVersion is null)
        {
            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                CurrentVersion = currentVersion.ToString(3),
                ErrorMessage = "Latest release tag is not a valid semantic version."
            };
        }

        string releaseUrl = root.TryGetProperty("html_url", out JsonElement urlEl) && urlEl.ValueKind == JsonValueKind.String
            ? urlEl.GetString() ?? string.Empty
            : string.Empty;

        string releaseNotes = root.TryGetProperty("body", out JsonElement bodyEl) && bodyEl.ValueKind == JsonValueKind.String
            ? bodyEl.GetString() ?? string.Empty
            : string.Empty;

        string installerUrl = string.Empty;
        string checksumsUrl = string.Empty;
        string digestSha256 = string.Empty;
        long installerSize = 0;

        if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement asset in assetsEl.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString() ?? string.Empty
                    : string.Empty;

                string downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement dlEl) && dlEl.ValueKind == JsonValueKind.String
                    ? dlEl.GetString() ?? string.Empty
                    : string.Empty;

                if (string.Equals(name, InstallerAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    if (IsTrustedGitHubUrl(downloadUrl))
                    {
                        installerUrl = downloadUrl;
                    }

                    if (asset.TryGetProperty("size", out JsonElement sizeEl) && sizeEl.TryGetInt64(out long sz))
                    {
                        installerSize = sz;
                    }

                    if (asset.TryGetProperty("digest", out JsonElement digestEl) && digestEl.ValueKind == JsonValueKind.String)
                    {
                        string rawDigest = digestEl.GetString() ?? string.Empty;
                        if (rawDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        {
                            string candidate = rawDigest["sha256:".Length..].Trim();
                            if (IsValidSha256Hex(candidate))
                            {
                                digestSha256 = candidate.ToUpperInvariant();
                            }
                        }
                    }
                }
                else if (string.Equals(name, ChecksumsAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    if (IsTrustedGitHubUrl(downloadUrl))
                    {
                        checksumsUrl = downloadUrl;
                    }
                }
            }
        }

        bool isNewer = latestVersion > currentVersion && !string.IsNullOrEmpty(installerUrl);

        return new UpdateCheckResult
        {
            IsUpdateAvailable = isNewer,
            CurrentVersion = currentVersion.ToString(3),
            LatestVersion = latestVersion.ToString(3),
            LatestTag = $"v{latestVersion.ToString(3)}",
            ReleaseNotes = releaseNotes,
            ReleaseUrl = IsTrustedGitHubUrl(releaseUrl) ? releaseUrl : string.Empty,
            InstallerDownloadUrl = installerUrl,
            ChecksumsDownloadUrl = checksumsUrl,
            ExpectedSha256 = digestSha256,
            InstallerSizeBytes = installerSize
        };
    }

    public async Task<string> DownloadAndVerifyInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (EnterprisePolicyService.Load().DisableUpdateCheck)
        {
            throw new InvalidOperationException("Update downloads are disabled by enterprise policy (HKLM).");
        }

        if (update is null || !IsTrustedGitHubUrl(update.InstallerDownloadUrl))
        {
            throw new InvalidOperationException("Refusing to download update from an untrusted or missing URL.");
        }

        string apiHash = IsValidSha256Hex(update.ExpectedSha256) ? update.ExpectedSha256.Trim().ToUpperInvariant() : string.Empty;
        string expectedHash = apiHash;

        // Cross-check GitHub API digest against SHA256SUMS.txt when available.
        if (IsTrustedGitHubUrl(update.ChecksumsDownloadUrl))
        {
            using var sumsResponse = await SendWithValidatedRedirectsAsync(
                update.ChecksumsDownloadUrl,
                HttpCompletionOption.ResponseContentRead,
                cancellationToken);
            sumsResponse.EnsureSuccessStatusCode();
            string sumsContent = await sumsResponse.Content.ReadAsStringAsync(cancellationToken);
            string? parsedHash = ParseSha256ForAsset(sumsContent, InstallerAssetName);
            expectedHash = ResolveAndCrossCheckExpectedHash(apiHash, parsedHash);
        }

        if (!IsValidSha256Hex(expectedHash))
        {
            throw new InvalidDataException("Refusing to install update without a valid 64-character SHA-256 checksum.");
        }

        string updateDir = Path.Combine(Path.GetTempPath(), $"PilgrimCleaner-Update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(updateDir);

        if (!SafeFileOps.TryResolveTrustedDirectory(updateDir, out _, out string? trustReason))
        {
            throw new IOException($"Refusing to use untrusted update staging directory: {trustReason}");
        }

        string destinationPath = Path.Combine(updateDir, InstallerAssetName);

        try
        {
            using var response = await SendWithValidatedRedirectsAsync(
                update.InstallerDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength ?? (update.InstallerSizeBytes > 0 ? update.InstallerSizeBytes : null);

            // Hold an exclusive write lock for downloading, SHA-256 verification, and WinVerifyTrust.
            // useAsync must stay false because WinVerifyTrust PE SIPs require a synchronous file handle.
            using (var fileStream = new FileStream(
                destinationPath,
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: false))
            {
                await using (var networkStream = await response.Content.ReadAsStreamAsync(cancellationToken))
                {
                    byte[] buffer = new byte[81920];
                    long totalRead = 0;
                    int bytesRead;

                    while ((bytesRead = await networkStream.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                        totalRead += bytesRead;

                        if (totalBytes is > 0)
                        {
                            double pct = Math.Clamp((double)totalRead / totalBytes.Value * 95.0, 0.0, 95.0);
                            progress?.Report(pct);
                        }
                    }
                }

                await fileStream.FlushAsync(cancellationToken);
                try
                {
                    VerifyStreamSha256(fileStream, expectedHash);
                }
                catch (Exception ex)
                {
                    EventLogService.WriteEvent(
                        EventLogService.EventIdExecutionError,
                        EventLogEntryType.Error,
                        $"In-app update SHA-256 verification failed: {ex.Message}");
                    throw;
                }

                if (!VerifyAuthenticodeIfRequired(fileStream, destinationPath, out string? authError))
                {
                    EventLogService.WriteEvent(
                        EventLogService.EventIdExecutionError,
                        EventLogEntryType.Error,
                        $"In-app update Authenticode verification failed: {authError}");
                    throw new InvalidDataException(authError ?? "Authenticode verification failed.");
                }
            }

            VerifiedInstallerHashes[Path.GetFullPath(destinationPath)] = expectedHash;
            progress?.Report(100.0);
            return destinationPath;
        }
        catch
        {
            TryCleanupStagingFile(destinationPath, updateDir);
            throw;
        }
    }

    public static string ResolveAndCrossCheckExpectedHash(string? apiDigestSha256, string? checksumsSha256)
    {
        bool hasApi = IsValidSha256Hex(apiDigestSha256);
        bool hasSums = IsValidSha256Hex(checksumsSha256);

        if (hasApi && hasSums &&
            !string.Equals(apiDigestSha256!.Trim(), checksumsSha256!.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "SHA-256 checksum mismatch between GitHub API release digest and SHA256SUMS.txt. Update aborted.");
        }

        if (hasSums) return checksumsSha256!.Trim().ToUpperInvariant();
        if (hasApi) return apiDigestSha256!.Trim().ToUpperInvariant();
        return string.Empty;
    }

    public static void VerifyStreamSha256(Stream stream, string expectedSha256Hex)
    {
        if (!IsValidSha256Hex(expectedSha256Hex))
        {
            throw new InvalidDataException("Expected SHA-256 checksum is invalid.");
        }

        stream.Position = 0;
        byte[] actualBytes = SHA256.HashData(stream);
        byte[] expectedBytes = Convert.FromHexString(expectedSha256Hex.Trim());

        if (!CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
        {
            string actualHex = Convert.ToHexString(actualBytes);
            throw new InvalidDataException(
                $"SHA-256 checksum mismatch for downloaded installer (expected {expectedSha256Hex.ToUpperInvariant()}, got {actualHex}). Update aborted.");
        }
    }

    public bool LaunchInstallerAndRequestRestart(string verifiedInstallerPath, out string? errorMessage)
    {
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(verifiedInstallerPath) || !File.Exists(verifiedInstallerPath))
        {
            errorMessage = "Verified installer file was not found.";
            return false;
        }

        string fullInstallerPath = Path.GetFullPath(verifiedInstallerPath);
        string? parentDir = Path.GetDirectoryName(fullInstallerPath);
        if (string.IsNullOrEmpty(parentDir))
        {
            errorMessage = "Invalid installer directory.";
            return false;
        }

        if (!SafeFileOps.TryResolveTrustedDirectory(parentDir, out _, out string? parentTrustReason) ||
            SafeFileOps.IsReparsePoint(fullInstallerPath))
        {
            errorMessage = $"Refusing to launch installer from an untrusted directory or reparse point: {parentTrustReason}";
            return false;
        }

        try
        {
            // Keep a non-writable share handle open across re-verification and Process.Start
            // to close the TOCTOU window in the staging directory.
            using var lockStream = new FileStream(
                fullInstallerPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            if (!VerifiedInstallerHashes.TryGetValue(fullInstallerPath, out string? expectedHash))
            {
                errorMessage = "Refusing to launch installer: no verified SHA-256 hash is registered for this path.";
                return false;
            }

            try
            {
                VerifyStreamSha256(lockStream, expectedHash);
            }
            catch (Exception ex)
            {
                EventLogService.WriteEvent(
                    EventLogService.EventIdExecutionError,
                    EventLogEntryType.Error,
                    $"In-app update pre-launch SHA-256 verification failed: {ex.Message}");
                throw;
            }

            if (!VerifyAuthenticodeIfRequired(lockStream, fullInstallerPath, out string? authError))
            {
                VerifiedInstallerHashes.TryRemove(fullInstallerPath, out _);
                EventLogService.WriteEvent(
                    EventLogService.EventIdExecutionError,
                    EventLogEntryType.Error,
                    $"In-app update pre-launch Authenticode verification failed: {authError}");
                errorMessage = authError;
                return false;
            }

            var setupPsi = new ProcessStartInfo
            {
                FileName = fullInstallerPath,
                Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /relaunch=1",
                UseShellExecute = true
            };

            using Process? setupProcess = Process.Start(setupPsi);
            if (setupProcess is null)
            {
                errorMessage = "Installer process could not be started.";
                return false;
            }

            // Start a background watcher using SystemTools.PowerShell (-EncodedCommand with Base64 data)
            // so the temporary setup folder is cleaned up and Pilgrim Cleaner is guaranteed to restart
            // once the Inno Setup process finishes.
            try
            {
                string installedExe = ResolveRelaunchExecutablePath();

                string script = BuildRelaunchScript(setupProcess.Id, parentDir, installedExe);
                var watcherPsi = new ProcessStartInfo
                {
                    FileName = SystemTools.PowerShell,
                    Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " +
                                Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using Process? watcher = Process.Start(watcherPsi);
            }
            catch (Exception watcherEx)
            {
                Debug.WriteLine($"Update cleanup/relaunch watcher warning: {watcherEx.Message}");
            }

            VerifiedInstallerHashes.TryRemove(fullInstallerPath, out _);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED (UAC prompt declined)
        {
            VerifiedInstallerHashes.TryRemove(fullInstallerPath, out _);
            errorMessage = "Administrator permission (UAC) was declined. Update cancelled.";
            return false;
        }
        catch (Exception ex)
        {
            VerifiedInstallerHashes.TryRemove(fullInstallerPath, out _);
            errorMessage = $"Failed to launch installer: {ex.Message}";
            return false;
        }
    }

    internal bool VerifyStreamForTest(FileStream openReadStream, string displayPath, out string? errorMessage) =>
        VerifyAuthenticodeIfRequired(openReadStream, displayPath, out errorMessage);

    private bool VerifyAuthenticodeIfRequired(FileStream openReadStream, string displayPath, out string? errorMessage)
    {
        errorMessage = null;
        if (!IsAuthenticodeEnforced())
        {
            return true;
        }

        AuthenticodeVerificationResult result = _authenticodeVerifier.VerifyFileStream(
            openReadStream,
            displayPath,
            ExpectedPublisherSubjects,
            allowOnlineRevocation: true);

        if (result.IsFullyVerified)
        {
            return true;
        }

        errorMessage = string.IsNullOrWhiteSpace(result.FailureReason)
            ? "Update blocked: installer failed Authenticode signature verification."
            : $"Update blocked: {result.FailureReason}";
        return false;
    }

    private static string ResolveRelaunchExecutablePath()
    {
        // Inno Setup always installs machine-wide under Program Files. Never relaunch an arbitrary
        // user-writable portable path from an elevated watcher process.
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Pilgrim Cleaner",
            "PilgrimCleaner.exe");
    }

    /// <summary>
    /// Builds an injection-safe PowerShell script that waits for the installer PID to finish,
    /// cleans up the staging folder without following reparse points, and starts PilgrimCleaner.exe
    /// if Inno Setup did not already relaunch it. External strings are passed exclusively as Base64 literals.
    /// </summary>
    public static string BuildRelaunchScript(int setupProcessId, string stagingDirectory, string installedExePath)
    {
        string dirB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(stagingDirectory ?? string.Empty));
        string exeB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(installedExePath ?? string.Empty));
        string assetB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(InstallerAssetName));

        return $@"
$ErrorActionPreference = 'SilentlyContinue'
$setupPid = {setupProcessId}
$stagingDir = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{dirB64}'))
$exePath = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{exeB64}'))
$assetName = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{assetB64}'))

Wait-Process -Id $setupPid -Timeout 600 -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

if ($stagingDir) {{
    $di = [System.IO.DirectoryInfo]::new($stagingDir)
    if ($di.Exists -and -not ($di.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {{
        $installerFile = [System.IO.FileInfo]::new([System.IO.Path]::Combine($di.FullName, $assetName))
        if ($installerFile.Exists -and -not ($installerFile.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {{
            $installerFile.Delete()
        }}
        $di.Delete($false)
    }}
}}

if (-not (Get-Process -Name 'PilgrimCleaner' -ErrorAction SilentlyContinue)) {{
    if ($exePath -and (Test-Path -LiteralPath $exePath)) {{
        Start-Process -FilePath $exePath
    }}
}}
";
    }

    public static string? ParseSha256ForAsset(string sha256SumsContent, string assetFileName)
    {
        if (string.IsNullOrWhiteSpace(sha256SumsContent) || string.IsNullOrWhiteSpace(assetFileName))
        {
            return null;
        }

        string[] lines = sha256SumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length < 66)
            {
                continue;
            }

            // Format produced by build-and-release.yml: "<64-hex-sha256>  PilgrimCleanerSetup.exe"
            Match match = Regex.Match(line, @"^(?<hash>[0-9a-fA-F]{64})\s+\*?(?<file>.+)$");
            if (!match.Success)
            {
                continue;
            }

            string file = Path.GetFileName(match.Groups["file"].Value.Trim());
            if (string.Equals(file, assetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return match.Groups["hash"].Value.ToUpperInvariant();
            }
        }

        return null;
    }

    public static bool TryParseSemanticVersion(string? raw, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string cleaned = raw.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
        {
            cleaned = cleaned[1..];
        }

        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0)
        {
            // Pre-release suffix (e.g. 1.2.3-beta1) is not treated as a stable release version.
            return false;
        }

        if (!Version.TryParse(cleaned, out Version? parsed) || parsed is null)
        {
            return false;
        }

        int major = Math.Max(0, parsed.Major);
        int minor = Math.Max(0, parsed.Minor);
        int build = Math.Max(0, parsed.Build);
        version = new Version(major, minor, build);
        return true;
    }

    public static bool IsTrustedGitHubUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        string path = uri.AbsolutePath;

        return host switch
        {
            "github.com" => path.StartsWith(RepositoryReleasesPathPrefix, StringComparison.OrdinalIgnoreCase),
            "api.github.com" => path.StartsWith(RepositoryApiPathPrefix, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    public static bool IsTrustedGitHubDownloadRedirectUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        return host is "objects.githubusercontent.com" or "release-assets.githubusercontent.com";
    }

    public static bool IsValidSha256Hex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Trim().Length != 64)
        {
            return false;
        }

        foreach (char c in hex.Trim())
        {
            bool isHex = (c >= '0' && c <= '9') ||
                         (c >= 'a' && c <= 'f') ||
                         (c >= 'A' && c <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    private static void TryCleanupStagingFile(string filePath, string dirPath)
    {
        try
        {
            if (SafeFileOps.TryResolveTrustedDirectory(dirPath, out string? dirFinal, out _) && dirFinal != null)
            {
                string expectedFileFinal = Path.Combine(dirFinal, Path.GetFileName(filePath));
                SafeFileOps.DeleteFileIfAt(filePath, expectedFileFinal);
                SafeFileOps.DeleteEmptyDirectoryIfAt(dirPath, dirFinal);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to clean up staging update file: {ex.Message}");
        }
    }
}
