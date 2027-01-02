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
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;
using LuminaCleaner.Services;

namespace LuminaCleaner.Localization;

/// <summary>
/// Live WPF localization manager backed by <c>Resources/Strings.resx</c> (EN) and <c>Strings.nl.resx</c> (NL).
/// Strictly WPF-side so <c>PilgrimCleaner.Core</c> and the Server Core CLI-ZIP carry zero satellite DLLs.
/// </summary>
public sealed class LocalizationManager : INotifyPropertyChanged
{
    public static LocalizationManager Instance { get; } = new();

    private readonly ResourceManager _resourceManager =
        new("LuminaCleaner.Resources.Strings", typeof(LocalizationManager).Assembly);

    private CultureInfo _currentCulture = CultureInfo.GetCultureInfo("en-US");
    private string _currentPreference = "en";

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? LanguageChanged;

    public CultureInfo CurrentCulture => _currentCulture;
    public string CurrentPreference => _currentPreference;

    public string this[string key] => GetString(key);

    public string GetString(string key) => TryGetString(key) ?? key;

    public string? TryGetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        try
        {
            string? value = _resourceManager.GetString(key, _currentCulture);
            if (!string.IsNullOrEmpty(value)) return value;

            // Automatic English fallback when a culture has no matching entry (e.g. fr-FR or incomplete translation).
            return _resourceManager.GetString(key, CultureInfo.GetCultureInfo("en-US"));
        }
        catch
        {
            return null;
        }
    }

    public string? TryGetStringForCulture(string key, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        try
        {
            string? value = _resourceManager.GetString(key, culture);
            if (!string.IsNullOrEmpty(value)) return value;
            return _resourceManager.GetString(key, CultureInfo.GetCultureInfo("en-US"));
        }
        catch
        {
            return null;
        }
    }

    public void ApplyLanguage(string? languagePreference)
    {
        string normalized = UserPreferencesService.NormalizeLanguage(languagePreference);
        _currentPreference = normalized;
        _currentCulture = UserPreferencesService.ResolveEffectiveCulture(normalized);

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentCulture)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentPreference)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void ApplyCultureForTest(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        _currentCulture = culture;
        _currentPreference = culture.TwoLetterISOLanguageName.Equals("nl", StringComparison.OrdinalIgnoreCase) ? "nl" : "en";
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentCulture)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Live XAML markup extension (<c>{loc:Loc Nav_Dashboard}</c>) supporting instant EN/NL switching without restart.
/// </summary>
[MarkupExtensionReturnType(typeof(BindingExpression))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension() { }
    public LocExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]")
        {
            Source = LocalizationManager.Instance,
            Mode = BindingMode.OneWay
        };
        return binding.ProvideValue(serviceProvider);
    }
}
