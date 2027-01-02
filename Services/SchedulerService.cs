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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using LuminaCleaner.Interop;
using LuminaCleaner.Models;
using Microsoft.Win32;

namespace LuminaCleaner.Services;

public class SchedulerService : ISchedulerService
{
    private const string LegacyTaskName = "LuminaSuiteAutoMaintenance";

    private static void RemoveLegacyTaskIfPresent()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = $"/delete /tn \"{LegacyTaskName}\" /f",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(2000);
        }
        catch { }
    }

    private static readonly Regex ValidTaskNameRegex = new(@"^[A-Za-z0-9_\- ]{1,128}$", RegexOptions.Compiled);
    private static readonly Regex ValidTimeRegex = new(@"^([01][0-9]|2[0-3]):[0-5][0-9]$", RegexOptions.Compiled);
    private static readonly HashSet<string> ValidDaysOfWeek = new(StringComparer.OrdinalIgnoreCase)
    {
        "MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"
    };

    public static bool IsValidTaskName(string? taskName) =>
        !string.IsNullOrWhiteSpace(taskName) &&
        ValidTaskNameRegex.IsMatch(taskName) &&
        !taskName.Contains("..", StringComparison.Ordinal);

    public static bool IsValidTime(string? time) =>
        !string.IsNullOrWhiteSpace(time) && ValidTimeRegex.IsMatch(time.Trim());

    public bool IsTaskScheduled(string taskName = "PilgrimCleanerAutoMaintenance")
    {
        if (!IsValidTaskName(taskName))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = $"/query /tn \"{taskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"IsTaskScheduled failed for '{taskName}': {ex.Message}");
            return false;
        }
    }

    public bool RegisterWeeklyMaintenanceTask(string exePath, string taskName = "PilgrimCleanerAutoMaintenance")
    {
        return RegisterCustomMaintenanceTask(exePath, "WEEKLY", "SUN", "02:00", taskName);
    }

    public bool RegisterCustomMaintenanceTask(
        string exePath,
        string scheduleType,
        string dayOfWeek,
        string time,
        string taskName = "PilgrimCleanerAutoMaintenance")
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return false;

        if (!IsValidTaskName(taskName) || !IsValidTime(time))
            return false;

        string sched = scheduleType.ToUpperInvariant().Trim();
        string day = dayOfWeek.ToUpperInvariant().Trim();
        if (day.Length > 3) day = day[..3]; // e.g. "Sunday" -> "SUN"
        if (sched != "DAILY" && !ValidDaysOfWeek.Contains(day))
            return false;

        string cleanTime = time.Trim();

        try
        {
            RemoveLegacyTaskIfPresent();

            string arguments;
            if (sched == "DAILY")
            {
                arguments = $"/create /tn \"{taskName}\" /tr \"\\\"{exePath}\\\" --silent-audit\" /sc daily /st {cleanTime} /f";
            }
            else
            {
                arguments = $"/create /tn \"{taskName}\" /tr \"\\\"{exePath}\\\" --silent-audit\" /sc weekly /d {day} /st {cleanTime} /f";
            }

            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);
            return proc?.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RegisterCustomMaintenanceTask failed for '{taskName}': {ex.Message}");
            return false;
        }
    }

    public bool RemoveMaintenanceTask(string taskName = "PilgrimCleanerAutoMaintenance")
    {
        if (!IsValidTaskName(taskName))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = $"/delete /tn \"{taskName}\" /f",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);
            if (proc?.ExitCode == 0 || !IsTaskScheduled(taskName))
            {
                return true;
            }

            // Fallback via PowerShell using Base64 -EncodedCommand
            string script = BuildUnregisterTaskScript(taskName);
            var psPsi = new ProcessStartInfo
            {
                FileName = SystemTools.PowerShell,
                Arguments = "-NoProfile -NonInteractive -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var psProc = Process.Start(psPsi);
            psProc?.WaitForExit(5000);

            return !IsTaskScheduled(taskName);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RemoveMaintenanceTask failed for '{taskName}': {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Builds an injection-safe PowerShell script for unregistering a scheduled task.
    /// The task name is passed exclusively as a Base64 literal.
    /// </summary>
    public static string BuildUnregisterTaskScript(string taskName)
    {
        string nameB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(taskName ?? string.Empty));
        return $@"
$name = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{nameB64}'))
Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
";
    }

    /// <summary>
    /// Locale-independent parser for `schtasks /query /tn "..." /xml` output.
    /// Avoids fragile localized CSV/list label matching (e.g., Dutch/German Windows).
    /// </summary>
    internal static bool ParseTaskXml(string xml, ScheduledTaskStatusModel model)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return false;

        try
        {
            var xmlSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using var reader = XmlReader.Create(new StringReader(xml), xmlSettings);
            var doc = XDocument.Load(reader);
            XNamespace ns = doc.Root?.Name.Namespace ?? XNamespace.None;

            model.IsScheduled = true;

            string? enabledText = doc.Descendants(ns + "Settings").Elements(ns + "Enabled").FirstOrDefault()?.Value;
            model.Status = string.Equals(enabledText, "false", StringComparison.OrdinalIgnoreCase)
                ? "Disabled"
                : "Ready";

            XElement? trigger = doc.Descendants(ns + "CalendarTrigger").FirstOrDefault();
            string startBoundary = trigger?.Element(ns + "StartBoundary")?.Value ?? string.Empty;
            string startTime = "02:00";
            if (DateTimeOffset.TryParse(startBoundary, out var dto))
            {
                startTime = dto.ToString("HH:mm");
            }
            else if (startBoundary.Contains('T'))
            {
                string timePart = startBoundary.Split('T')[1];
                startTime = timePart.Length >= 5 ? timePart[..5] : timePart;
            }

            if (trigger?.Element(ns + "ScheduleByDay") != null)
            {
                model.ScheduleDetails = $"Daily at {startTime}";
            }
            else if (trigger?.Element(ns + "ScheduleByWeek") is XElement weekly)
            {
                var days = weekly.Element(ns + "DaysOfWeek")?.Elements()
                    .Select(e => e.Name.LocalName)
                    .ToList() ?? [];
                string dayText = days.Count > 0 ? string.Join(", ", days) : "Sunday";
                model.ScheduleDetails = $"Weekly on {dayText} at {startTime}";
            }
            else
            {
                model.ScheduleDetails = $"Scheduled at {startTime}";
            }

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ParseTaskXml failed: {ex.Message}");
            return false;
        }
    }

    public ScheduledTaskStatusModel GetTaskStatusInfo(string taskName = "PilgrimCleanerAutoMaintenance")
    {
        var model = new ScheduledTaskStatusModel
        {
            TaskPath = $"\\{taskName}"
        };
        if (!IsValidTaskName(taskName))
            return model;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = $"/query /tn \"{taskName}\" /xml",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                string xmlOutput = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(3000);

                if (proc.ExitCode == 0 && ParseTaskXml(xmlOutput, model))
                {
                    return model;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"GetTaskStatusInfo failed for '{taskName}': {ex.Message}");
        }

        return model;
    }

    public bool RunTaskImmediately(string taskName = "PilgrimCleanerAutoMaintenance")
    {
        if (!IsValidTaskName(taskName))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.Schtasks,
                Arguments = $"/run /tn \"{taskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public void OpenWindowsTaskScheduler()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SystemTools.TaskScheduler,
                UseShellExecute = true
            });
        }
        catch { }
    }

    public const string ToastAppUserModelId = "PilgrimSoftware.PilgrimCleaner";

    public void ShowWindowsNotification(string title, string message)
    {
        try
        {
            EnsureToastAppUserModelIdRegistered();

            string script = BuildToastNotificationScript(title, message, ToastAppUserModelId);
            var psi = new ProcessStartInfo
            {
                FileName = SystemTools.PowerShell,
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Toast notification dispatch failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Registers an AppUserModelId under HKCU\Software\Classes\AppUserModelId so Windows 10/11
    /// Action Center displays native toast notifications for an unpackaged Win32/WPF app.
    /// </summary>
    private static void EnsureToastAppUserModelIdRegistered()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\AppUserModelId\{ToastAppUserModelId}");
            if (key is null) return;

            key.SetValue("DisplayName", "Pilgrim Cleaner", RegistryValueKind.String);

            string iconPng = Path.Combine(AppContext.BaseDirectory, "Assets", "PilgrimIconP.png");
            if (File.Exists(iconPng))
            {
                key.SetValue("IconUri", iconPng, RegistryValueKind.String);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to register AppUserModelId for toast notifications: {ex.Message}");
        }
    }

    /// <summary>
    /// Builds an injection-safe PowerShell script for displaying a Windows 10/11 toast notification.
    /// External strings are passed exclusively as Base64 literals.
    /// </summary>
    public static string BuildToastNotificationScript(string title, string message, string appUserModelId)
    {
        string titleB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(title ?? string.Empty));
        string msgB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(message ?? string.Empty));
        string aumidB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(appUserModelId ?? ToastAppUserModelId));

        return $@"
$title = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{titleB64}'))
$msg = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{msgB64}'))
$aumid = [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{aumidB64}'))

[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null

$template = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent([Windows.UI.Notifications.ToastTemplateType]::ToastText02)
$textNodes = $template.GetElementsByTagName('text')
$textNodes.Item(0).AppendChild($template.CreateTextNode($title)) | Out-Null
$textNodes.Item(1).AppendChild($template.CreateTextNode($msg)) | Out-Null

$toast = [Windows.UI.Notifications.ToastNotification]::new($template)
[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($aumid).Show($toast)
";
    }
}
