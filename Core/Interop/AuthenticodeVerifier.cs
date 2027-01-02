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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace LuminaCleaner.Interop;

public sealed record AuthenticodeVerificationResult(
    bool IsTrustedSignature,
    bool MatchesPublisherPin,
    bool HasCodeSigningEku,
    bool HasTimestamp,
    uint WinTrustStatus,
    string SignerSubject,
    string SignerThumbprint,
    string FailureReason)
{
    public bool IsFullyVerified => IsTrustedSignature && MatchesPublisherPin && HasCodeSigningEku;
}

public interface IAuthenticodeVerifier
{
    AuthenticodeVerificationResult VerifyFileStream(
        FileStream openReadStream,
        string displayPath,
        IReadOnlyList<string> allowedPublishers,
        bool allowOnlineRevocation = false);

    bool IsCurrentProcessAuthenticodeSigned(
        IReadOnlyList<string> allowedPublishers,
        out string? signerSubject);
}

/// <summary>
/// Handle-based Win32 <c>WinVerifyTrust</c> Authenticode verifier.
/// Verifies the already-open synchronous <see cref="FileStream"/> handle (eliminating TOCTOU races),
/// always releases state with <c>WTD_STATEACTION_CLOSE</c>, frees unmanaged strings cleanly,
/// enforces Code Signing EKU, and matches exact parsed X.509 RDN CN/O publisher values.
/// </summary>
public sealed class Win32AuthenticodeVerifier : IAuthenticodeVerifier
{
    public const string CodeSigningEkuOid = "1.3.6.1.5.5.7.3.3";

    private static readonly Guid WintrustActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WTD_UI_NONE = 2;
    private const uint WTD_REVOKE_WHOLECHAIN = 1;
    private const uint WTD_CHOICE_FILE = 1;
    private const uint WTD_STATEACTION_VERIFY = 1;
    private const uint WTD_STATEACTION_CLOSE = 2;
    internal const uint WTD_REVOCATION_CHECK_CHAIN = 0x00000040;
    internal const uint WTD_LIFETIME_SIGNING_FLAG = 0x00000800;
    internal const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 0x00001000;
    private const uint TRUST_E_NOSIGNATURE = 0x800B0100;
    private const uint CERT_E_REVOCATION_FAILURE = 0x800B010E;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    internal static int GetWinTrustDataStructSize() => Marshal.SizeOf<WINTRUST_DATA>();
    internal static int GetWinTrustFileInfoStructSize() => Marshal.SizeOf<WINTRUST_FILE_INFO>();

    internal static uint BuildProviderFlags(bool allowOnlineRevocation) =>
        allowOnlineRevocation
            ? WTD_REVOCATION_CHECK_CHAIN | WTD_LIFETIME_SIGNING_FLAG
            : WTD_REVOCATION_CHECK_CHAIN | WTD_LIFETIME_SIGNING_FLAG | WTD_CACHE_ONLY_URL_RETRIEVAL;

    /// <summary>
    /// Exact, case-insensitive X.509 RDN match on <c>CN</c> or <c>O</c>.
    /// Fails closed on null/empty allowlists and rejects arbitrary substring/OU spoofing.
    /// </summary>
    internal static bool MatchesAllowedPublisher(X500DistinguishedName subjectName, IReadOnlyList<string>? allowedPublishers)
    {
        if (subjectName is null || allowedPublishers is null || allowedPublishers.Count == 0)
            return false;

        var expectedSet = new HashSet<string>(
            allowedPublishers.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (expectedSet.Count == 0)
            return false;

        foreach (var rdn in subjectName.EnumerateRelativeDistinguishedNames())
        {
            string? oid = rdn.GetSingleElementType()?.Value;
            // Only accept Subject Common Name (2.5.4.3) or Organization (2.5.4.10) — never OU/L/ST.
            if (oid is "2.5.4.3" or "2.5.4.10")
            {
                string? value = rdn.GetSingleElementValue()?.Trim();
                if (!string.IsNullOrEmpty(value) && expectedSet.Contains(value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool MatchesAllowedPublisher(string? distinguishedName, IReadOnlyList<string>? allowedPublishers)
    {
        if (string.IsNullOrWhiteSpace(distinguishedName))
            return false;

        try
        {
            return MatchesAllowedPublisher(new X500DistinguishedName(distinguishedName), allowedPublishers);
        }
        catch
        {
            return false;
        }
    }

    public AuthenticodeVerificationResult VerifyFileStream(
        FileStream openReadStream,
        string displayPath,
        IReadOnlyList<string> allowedPublishers,
        bool allowOnlineRevocation = false)
    {
        ArgumentNullException.ThrowIfNull(openReadStream);

        // Windows PE SIPs perform synchronous ReadFile without OVERLAPPED; overlapped handles fail with 0x80096010.
        if (openReadStream.IsAsync)
        {
            return new AuthenticodeVerificationResult(
                IsTrustedSignature: false,
                MatchesPublisherPin: false,
                HasCodeSigningEku: false,
                HasTimestamp: false,
                WinTrustStatus: 0,
                SignerSubject: string.Empty,
                SignerThumbprint: string.Empty,
                FailureReason: "Authenticode verification requires a synchronous (useAsync: false) FileStream handle.");
        }

        if (openReadStream.CanWrite)
        {
            openReadStream.Flush();
        }

        bool addRefSuccess = false;
        IntPtr fileInfoPtr = IntPtr.Zero;
        IntPtr stateData = IntPtr.Zero;
        Guid actionGuid = WintrustActionGenericVerifyV2;

        try
        {
            openReadStream.SafeFileHandle.DangerousAddRef(ref addRefSuccess);
            IntPtr hFile = openReadStream.SafeFileHandle.DangerousGetHandle();

            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
                pcwszFilePath = string.IsNullOrWhiteSpace(displayPath) ? openReadStream.Name : displayPath,
                hFile = hFile,
                pgKnownSubject = IntPtr.Zero
            };

            fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, fDeleteOld: false);

            var trustData = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                pPolicyCallbackData = IntPtr.Zero,
                pSIPClientData = IntPtr.Zero,
                dwUIChoice = WTD_UI_NONE,
                fdwRevocationChecks = WTD_REVOKE_WHOLECHAIN,
                dwUnionChoice = WTD_CHOICE_FILE,
                pFile = fileInfoPtr,
                dwStateAction = WTD_STATEACTION_VERIFY,
                hWVTStateData = IntPtr.Zero,
                pwszURLReference = null,
                dwProvFlags = BuildProviderFlags(allowOnlineRevocation),
                dwUIContext = 0
            };

            uint status = WinVerifyTrust(InvalidHandleValue, ref actionGuid, ref trustData);
            stateData = trustData.hWVTStateData;

            if (status != 0)
            {
                string reason = status switch
                {
                    TRUST_E_NOSIGNATURE => "File is not Authenticode-signed.",
                    CERT_E_REVOCATION_FAILURE => "Certificate revocation status could not be verified (CERT_E_REVOCATION_FAILURE).",
                    _ => $"WinVerifyTrust failed with status 0x{status:X8}."
                };

                return new AuthenticodeVerificationResult(
                    IsTrustedSignature: false,
                    MatchesPublisherPin: false,
                    HasCodeSigningEku: false,
                    HasTimestamp: false,
                    WinTrustStatus: status,
                    SignerSubject: string.Empty,
                    SignerThumbprint: string.Empty,
                    FailureReason: reason);
            }

            string subject = string.Empty;
            string thumbprint = string.Empty;
            bool hasCodeSigningEku = false;
            bool hasTimestamp = false;
            bool matchesPin = false;

            if (stateData != IntPtr.Zero)
            {
                IntPtr provDataPtr = WTHelperProvDataFromStateData(stateData);
                if (provDataPtr != IntPtr.Zero)
                {
                    IntPtr provSignerPtr = WTHelperGetProvSignerFromChain(provDataPtr, 0, fCounterSigner: false, 0);
                    if (provSignerPtr != IntPtr.Zero)
                    {
                        var provSigner = Marshal.PtrToStructure<CRYPT_PROVIDER_SGNR>(provSignerPtr);
                        hasTimestamp = provSigner.csCounterSigners > 0;

                        IntPtr provCertPtr = WTHelperGetProvCertFromChain(provSignerPtr, 0);
                        if (provCertPtr != IntPtr.Zero)
                        {
                            var provCert = Marshal.PtrToStructure<CRYPT_PROVIDER_CERT>(provCertPtr);
                            if (provCert.pCert != IntPtr.Zero)
                            {
                                using var cert = new X509Certificate2(provCert.pCert);
                                subject = cert.Subject ?? string.Empty;
                                thumbprint = cert.Thumbprint ?? string.Empty;
                                hasCodeSigningEku = HasRequiredCodeSigningEku(cert);
                                matchesPin = MatchesAllowedPublisher(cert.SubjectName, allowedPublishers);
                            }
                        }
                    }
                }
            }

            string failureReason = string.Empty;
            if (!hasCodeSigningEku)
            {
                failureReason = $"Signer certificate lacks Code Signing EKU ({CodeSigningEkuOid}).";
            }
            else if (!matchesPin)
            {
                failureReason = $"Signer subject '{subject}' does not match expected publisher pin.";
            }

            return new AuthenticodeVerificationResult(
                IsTrustedSignature: true,
                MatchesPublisherPin: matchesPin,
                HasCodeSigningEku: hasCodeSigningEku,
                HasTimestamp: hasTimestamp,
                WinTrustStatus: 0,
                SignerSubject: subject,
                SignerThumbprint: thumbprint,
                FailureReason: failureReason);
        }
        finally
        {
            if (stateData != IntPtr.Zero && fileInfoPtr != IntPtr.Zero)
            {
                var closeData = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_WHOLECHAIN,
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pFile = fileInfoPtr,
                    dwStateAction = WTD_STATEACTION_CLOSE,
                    hWVTStateData = stateData
                };
                _ = WinVerifyTrust(InvalidHandleValue, ref actionGuid, ref closeData);
            }

            if (fileInfoPtr != IntPtr.Zero)
            {
                // Release the unmanaged LPWSTR buffer allocated by StructureToPtr before freeing the struct.
                Marshal.DestroyStructure<WINTRUST_FILE_INFO>(fileInfoPtr);
                Marshal.FreeHGlobal(fileInfoPtr);
            }

            if (addRefSuccess)
            {
                openReadStream.SafeFileHandle.DangerousRelease();
            }
        }
    }

    public bool IsCurrentProcessAuthenticodeSigned(
        IReadOnlyList<string> allowedPublishers,
        out string? signerSubject)
    {
        signerSubject = null;
        string? processPath = Environment.ProcessPath;
        return IsBinarySignedByExpectedPublisher(processPath, allowedPublishers, out signerSubject);
    }

    internal bool IsBinarySignedByExpectedPublisher(
        string? binaryPath,
        IReadOnlyList<string> allowedPublishers,
        out string? signerSubject)
    {
        signerSubject = null;
        if (string.IsNullOrWhiteSpace(binaryPath) || !File.Exists(binaryPath))
            return false;

        try
        {
            using var stream = new FileStream(binaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: false);
            var result = VerifyFileStream(stream, binaryPath, allowedPublishers, allowOnlineRevocation: false);
            if (result.IsFullyVerified)
            {
                signerSubject = result.SignerSubject;
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool HasRequiredCodeSigningEku(X509Certificate2 cert)
    {
        foreach (var ext in cert.Extensions)
        {
            if (ext is X509EnhancedKeyUsageExtension eku)
            {
                foreach (var oid in eku.EnhancedKeyUsages)
                {
                    if (string.Equals(oid.Value, CodeSigningEkuOid, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern uint WinVerifyTrust(
        IntPtr hwnd,
        ref Guid pgActionID,
        ref WINTRUST_DATA pWVTData);

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern IntPtr WTHelperProvDataFromStateData(IntPtr hStateData);

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern IntPtr WTHelperGetProvSignerFromChain(
        IntPtr pProvData,
        uint idxSigner,
        [MarshalAs(UnmanagedType.Bool)] bool fCounterSigner,
        uint idxCounterSigner);

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern IntPtr WTHelperGetProvCertFromChain(
        IntPtr pSgnr,
        uint idxCert);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public string? pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public string? pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CRYPT_PROVIDER_SGNR
    {
        public uint cbStruct;
        public System.Runtime.InteropServices.ComTypes.FILETIME sftVerifyAsOf;
        public uint csCertChain;
        public IntPtr pasCertChain;
        public uint dwSignerType;
        public IntPtr psSigner;
        public uint dwError;
        public uint csCounterSigners;
        public IntPtr pasCounterSigners;
        public IntPtr pChainContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CRYPT_PROVIDER_CERT
    {
        public uint cbStruct;
        public IntPtr pCert;
        [MarshalAs(UnmanagedType.Bool)] public bool fCommercial;
        [MarshalAs(UnmanagedType.Bool)] public bool fTrustedRoot;
        [MarshalAs(UnmanagedType.Bool)] public bool fSelfSigned;
        [MarshalAs(UnmanagedType.Bool)] public bool fTestCert;
        public uint dwRevokedReason;
        public uint dwConfidence;
        public uint dwError;
        public IntPtr pTrustListContext;
        [MarshalAs(UnmanagedType.Bool)] public bool fTrustListSignerCert;
        public IntPtr pCtlContext;
        public uint dwCtlError;
        [MarshalAs(UnmanagedType.Bool)] public bool fIsCyclic;
        public IntPtr pChainElement;
    }
}
