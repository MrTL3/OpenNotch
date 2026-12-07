// SPDX-License-Identifier: MPL-2.0
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using OpenNotch.Core;
using Windows.ApplicationModel;

namespace OpenNotch.Windows;

/// <summary>
/// Manages "Start with Windows" registration using <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>
/// in unpackaged mode, or WinRT <see cref="StartupTask"/> when running with Package Identity.
/// </summary>
public sealed class AutoStartService : IAutoStartService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "OpenNotch";
    private const string PackagedStartupTaskId = "OpenNotchStartup";

    private readonly IPackageIdentityService _packageIdentity;
    private readonly ILogger<AutoStartService>? _logger;
    private volatile bool _packagedEnabledCache;

    public AutoStartService(
        IPackageIdentityService packageIdentity,
        ILogger<AutoStartService>? logger = null)
    {
        _packageIdentity = packageIdentity ?? throw new ArgumentNullException(nameof(packageIdentity));
        _logger = logger;

        if (_packageIdentity.HasPackageIdentity)
        {
            try
            {
                StartupTask task = StartupTask.GetAsync(PackagedStartupTaskId).AsTask().GetAwaiter().GetResult();
                _packagedEnabledCache = task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }
            catch (Exception ex)
            {
                if (_logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    _logger.LogDebug(ex, "Unable to query StartupTask '{TaskId}' during initialization.", PackagedStartupTaskId);
                }
            }
        }
    }

    public bool IsEnabled
    {
        get
        {
            if (_packageIdentity.HasPackageIdentity)
            {
                return _packagedEnabledCache;
            }

            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
                object? value = key?.GetValue(RunValueName);
                return value is string s && !string.IsNullOrWhiteSpace(s);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to read HKCU Run registry key.");
                return false;
            }
        }
    }

    public async Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_packageIdentity.HasPackageIdentity)
        {
            try
            {
                StartupTask task = await StartupTask.GetAsync(PackagedStartupTaskId);
                if (enabled)
                {
                    StartupTaskState newState = await task.RequestEnableAsync();
                    _packagedEnabledCache = newState is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
                    return _packagedEnabledCache;
                }

                task.Disable();
                _packagedEnabledCache = false;
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to update StartupTask '{TaskId}'.", PackagedStartupTaskId);
                return false;
            }
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true);

            if (key is null)
            {
                return false;
            }

            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    return false;
                }

                key.SetValue(RunValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to update HKCU Run registry entry for OpenNotch.");
            return false;
        }
    }
}
