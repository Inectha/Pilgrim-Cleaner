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
using System.Threading.Tasks;
using static LuminaCleaner.Tests.TestHarness;

namespace LuminaCleaner.Tests;

public class Program
{
    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        ResetCounters();

        if (args.Length > 0 && args[0] == "--user-audit")
        {
            return await UserAuditSuite.RunUserMeticulousAudit();
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("===============================================================");
        Console.WriteLine("   PILGRIM CLEANER (PILGRIM SOFTWARE) - ARCHITECTURE TEST SUITE ");
        Console.WriteLine("===============================================================");
        Console.ResetColor();

        await RunTest("Native Methods: Query Recycle Bin", SecurityAndInteropTests.TestRecycleBinQuery);
        await RunTest("Native Methods: Recycle Bin Struct Accepted By Windows", SecurityAndInteropTests.TestRecycleBinStructLayout);
        await RunTest("Native Methods: Elevation Detection", SecurityAndInteropTests.TestElevationCheck);
        await RunTest("Safety Policy: 24h Age Safety Buffer", SecurityAndInteropTests.TestAgeSafetyBuffer);
        await RunTest("Safety Policy: Resilient Locked File Deletion", SecurityAndInteropTests.TestLockedFileResilience);
        await RunTest("Safety Policy: Junction Scan Root Is Refused", SecurityAndInteropTests.TestJunctionRootRefused);
        await RunTest("Safety Policy: Post-Scan Junction Swap Cannot Redirect Delete", SecurityAndInteropTests.TestJunctionSwapAfterScan);
        await RunTest("Module C: Browser Non-Destructive Target Verification", EngineAndModuleTests.TestBrowserNonDestructiveTargets);
        await RunTest("Engine Service: Throttled Progress Dispatching", EngineAndModuleTests.TestThrottledProgress);
        await RunTest("Engine Service: Dry-Run Architecture", EngineAndModuleTests.TestDryRunEngine);
        await RunTest("ViewModel: State Machine & Score Calculation", UiDocsAndGuardrailTests.TestViewModelStateMachine);
        await RunTest("App Manager: Application Enumeration & Safety Exclusions", WindowsSystemsTests.TestAppManagerEnumeration);
        await RunTest("App Manager: Post-Uninstall Residue Safety Guardrail", WindowsSystemsTests.TestLeftoverSafetyGuardrails);
        await RunTest("App Manager: Leftovers Ignore Live, Shared & Spoofed Folders", WindowsSystemsTests.TestLeftoverSpoofingGuardrails);
        await RunTest("App Manager: Orphan Registration & Zero Registry Policy", WindowsSystemsTests.TestAppManagerOrphanGuardrails);
        await RunTest("Driver Health: Device Classification & WHQL Verification", WindowsSystemsTests.TestDriverHealthClassification);
        await RunTest("Driver Health: Native Windows Update Session Integration", WindowsSystemsTests.TestWindowsUpdateDriverSession);
        await RunTest("Driver Health: Driver & WHQL Update Correlation", WindowsSystemsTests.TestDriverUpdateCorrelation);
        await RunTest("Driver Health: Install Script Is Injection-Safe & Parses", SecurityAndInteropTests.TestDriverInstallScriptSafety);
        await RunTest("Storage Module: Developer & Package Manager Caches", EngineAndModuleTests.TestDeveloperCacheModule);
        await RunTest("Storage Module: Server & CBS Archived Logs (IIS / CBS)", EngineAndModuleTests.TestServerLogsModule);
        await RunTest("Storage Module: Dism WinSxS Component Store", EngineAndModuleTests.TestDismComponentModule);
        await RunTest("Sysadmin Engine: Execution Profiles (ServerSafe / RDS)", EngineAndModuleTests.TestExecutionProfiles);
        await RunTest("Sysadmin Engine: Multi-Profile User Resolution", EngineAndModuleTests.TestUserProfileResolver);
        await RunTest("Space Lens: Large & Ancient Files Library Discovery", EngineAndModuleTests.TestSpaceLensScanner);
        await RunTest("Duplicates: Two-Tier Cryptographic SHA-256 Audit", EngineAndModuleTests.TestDuplicatesFinder);
        await RunTest("Duplicates: Overlapping Roots Never Make A File Its Own Copy", EngineAndModuleTests.TestDuplicatesOverlappingRoots);
        await RunTest("Startup Accelerator: Non-Destructive StartupApproved", WindowsSystemsTests.TestStartupAccelerator);
        await RunTest("System Telemetry: Hardware & Memory Integrity", WindowsSystemsTests.TestTelemetryService);
        await RunTest("Privacy Shield: Footprint & Activity Trace Audit", WindowsSystemsTests.TestPrivacyService);
        await RunTest("Help & Documentation: User Manual Search & Retrieval", WindowsSystemsTests.TestHelpService);
        await RunTest("In-App Updater: Release Parsing, URL & SHA-256 Guardrails", SecurityAndInteropTests.TestUpdateServiceSecurity);
        await RunTest("In-App Updater: Relaunch Script Is Injection-Safe & Parses", SecurityAndInteropTests.TestUpdateRelaunchScriptSafety);
        await RunTest("Scheduler: Toast Notification Script Is Injection-Safe & Parses", SecurityAndInteropTests.TestToastNotificationScriptSafety);
        await RunTest("Safety Policy: Backdated Mtime With Fresh Ctime Protected", SecurityAndInteropTests.TestAgeBufferCreationTimeProtection);
        await RunTest("Safety Policy: SafeFileOps Empty Dir & Recycle Bin Guardrails", SecurityAndInteropTests.TestEmptyDirAndRecycleBinGuardrails);
        await RunTest("Privacy Shield: Junction Traversal Refused (Audit & Purge)", SecurityAndInteropTests.TestPrivacyJunctionRefused);
        await RunTest("App Manager: Leftover Junction & AppX Script Guardrails", SecurityAndInteropTests.TestAppManagerRing1Security);
        await RunTest("DISM & Scheduler: Scripts Injection-Safe & Task Name Validation", SecurityAndInteropTests.TestDismAndSchedulerSecurity);
        await RunTest("Engine Service: --exclude-path Subtracts Excluded Bytes", EngineAndModuleTests.TestEngineExcludePathSubtractsBytes);
        await RunTest("Sysadmin CLI: Locale, Exclude Validation, JSON & Dry-Run", CliAndPolicyTests.TestCliRing1Contracts);
        await RunTest("Static Guardrail: No Forbidden File/Process APIs in Core", UiDocsAndGuardrailTests.TestStaticSafetyGuardrails);
        await RunTest("Docs Guardrail: Help Targets & CLI Manual Consistency", UiDocsAndGuardrailTests.TestDocumentationConsistency);
        await RunTest("Enterprise Policy: HKLM Parsing & CLI Precedence", CliAndPolicyTests.TestEnterprisePolicyParsingAndPrecedence);
        await RunTest("Exclusion Policy: Path-Boundary Matching & Junction Refusal", CliAndPolicyTests.TestExclusionPolicyBoundaryMatching);
        await RunTest("Browser Cache: Multi-Browser & Firefox Local-Only Safety", EngineAndModuleTests.TestBrowserCacheMultiBrowserAndFirefoxSafety);
        await RunTest("Duplicates: NTFS Hardlink Deduplication & Recycle Guard", EngineAndModuleTests.TestDuplicatesHardlinkDeduplication);
        await RunTest("Audit Export: JSON/CSV Formula-Safety & Junction Refusal", SecurityAndInteropTests.TestAuditReportExporterSafety);
        await RunTest("Driver & Scheduler: Audio Match Fix & Locale-Free XML Parse", WindowsSystemsTests.TestDriverAudioMatchingAndSchedulerXml);
        await RunTest("Sysadmin CLI Ring 2: Schema, Flags, Root Guard & RMM Scripts", CliAndPolicyTests.TestCliRing2ContractsAndRmmScripts);
        await RunTest("Ring 3 Core/CLI: Zero WPF Assembly References", CliAndPolicyTests.TestCoreAndCliAreWpfFree);
        await RunTest("Ring 3 CLI: Read-Only apps --json --no-store Contract", CliAndPolicyTests.TestCliAppsInventoryContract);
        await RunTest("Ring 3 UI: IconKeyToSymbolConverter & Module/Help Keys", UiDocsAndGuardrailTests.TestIconKeyToSymbolConverterAndUiSync);
        await RunTest("Ring 3 UI: SettingsViewModel HKLM Policy & Exclusions", UiDocsAndGuardrailTests.TestSettingsViewModelPolicyDisplay);
        await RunTest("Ring 3 UI: CobaltTheme & All 14 Modular Views Verified", UiDocsAndGuardrailTests.TestMainWindowAndViewsXamlLoad);
        await RunTest("Ring 4A Security: WinVerifyTrust Handle & Publisher Pin", SecurityAndInteropTests.TestAuthenticodeVerifierContracts);
        await RunTest("Ring 4A A11y: Contrast, Focus Rings & DonutGauge Peer", UiDocsAndGuardrailTests.TestAccessibilityGuardrails);
        await RunTest("Ring 4A i18n: .resx Parity, Prefs Junction & CLI EN Isolation", UiDocsAndGuardrailTests.TestLocalizationParityAndCliCultureIsolation);
        await RunTest("Ring 4A CLI v2: Schema Envelope, Policy Show & --limit", CliAndPolicyTests.TestCliSchemaV2AndPolicyCommand);

        Console.WriteLine();
        Console.WriteLine("---------------------------------------------------------------");
        if (Failed == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($" ALL TESTS PASSED SUCCESSFULLY! ({Passed} passed, 0 failed)");
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($" TEST FAILURES DETECTED: ({Passed} passed, {Failed} failed)");
        }
        Console.ResetColor();
        Console.WriteLine("---------------------------------------------------------------");

        return Failed == 0 ? 0 : 1;
    }
}
