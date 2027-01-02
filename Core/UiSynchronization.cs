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

namespace LuminaCleaner;

/// <summary>
/// Optional UI-thread synchronization hook that keeps <c>PilgrimCleaner.Core</c>
/// completely free of WPF / WindowsDesktop dependencies for headless CLI and Windows Server Core use.
/// </summary>
public static class UiSynchronization
{
    private static Action<object, object>? _enableCollectionSync;
    private static Action<Action>? _invokeOnUi;

    /// <summary>
    /// Gets whether a GUI synchronization context (e.g., WPF Dispatcher) has been registered.
    /// </summary>
    public static bool HasUiContext => _invokeOnUi != null;

    /// <summary>
    /// Configures UI synchronization delegates once during GUI startup.
    /// </summary>
    public static void Configure(Action<object, object> enableCollectionSync, Action<Action> invokeOnUi)
    {
        ArgumentNullException.ThrowIfNull(enableCollectionSync);
        ArgumentNullException.ThrowIfNull(invokeOnUi);
        _enableCollectionSync = enableCollectionSync;
        _invokeOnUi = invokeOnUi;
    }

    /// <summary>
    /// Enables cross-thread collection synchronization when a UI context is active; no-op in headless/CLI mode.
    /// </summary>
    public static void EnableCollectionSynchronization(object collection, object lockObject)
    {
        var handler = _enableCollectionSync;
        if (handler == null) return;

        try
        {
            handler(collection, lockObject);
        }
        catch
        {
            // Headless or unit-test context without an active UI dispatcher
        }
    }

    /// <summary>
    /// Marshals <paramref name="action"/> onto the UI thread when registered; otherwise runs it synchronously.
    /// </summary>
    public static void InvokeOnUi(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var handler = _invokeOnUi;
        if (handler != null)
        {
            handler(action);
        }
        else
        {
            action();
        }
    }
}
