// SPDX-License-Identifier: MPL-2.0
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace OpenNotch.Windows;

/// <summary>
/// Detects whether Open Notch is currently executing with MSIX / Sparse Package Identity
/// via <c>GetCurrentPackageFullName</c>, gracefully handling unpackaged execution
/// (<c>APPMODEL_ERROR_NO_PACKAGE = 15700</c>).
/// </summary>
public sealed class PackageIdentityService : IPackageIdentityService
{
    private const uint AppModelErrorNoPackage = 15700;

    public PackageIdentityService(ILogger<PackageIdentityService>? logger = null)
    {
        try
        {
            (HasPackageIdentity, PackageFullName) = QueryPackageIdentity();
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(
                    "Package identity detection complete: HasPackageIdentity={HasPackageIdentity}, PackageFullName={PackageFullName}",
                    HasPackageIdentity,
                    PackageFullName ?? "<unpackaged>");
            }
        }
        catch (Exception ex)
        {
            HasPackageIdentity = false;
            PackageFullName = null;
            logger?.LogWarning(ex, "Unable to query Windows package identity; assuming unpackaged mode.");
        }
    }

    public bool HasPackageIdentity { get; }

    public string? PackageFullName { get; }

    private static (bool HasIdentity, string? FullName) QueryPackageIdentity()
    {
        uint length = 0;
        WIN32_ERROR status = PInvoke.GetCurrentPackageFullName(ref length, Span<char>.Empty);

        if ((uint)status == AppModelErrorNoPackage)
        {
            return (false, null);
        }

        if (status != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER || length == 0)
        {
            return (false, null);
        }

        char[] buffer = new char[length];
        status = PInvoke.GetCurrentPackageFullName(ref length, buffer.AsSpan());
        if (status != WIN32_ERROR.ERROR_SUCCESS)
        {
            return (false, null);
        }

        int stringLen = length > 0 && buffer[length - 1] == '\0' ? (int)length - 1 : (int)length;
        string fullName = new string(buffer, 0, Math.Max(0, stringLen)).TrimEnd('\0');
        return (!string.IsNullOrWhiteSpace(fullName), string.IsNullOrWhiteSpace(fullName) ? null : fullName);
    }
}
