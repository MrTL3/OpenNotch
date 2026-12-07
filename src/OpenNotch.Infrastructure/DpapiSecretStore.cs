// SPDX-License-Identifier: MPL-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Windows DPAPI (CurrentUser) secret store persisting an encrypted JSON dictionary atomically in secrets.dpapi.
/// </summary>
public sealed class DpapiSecretStore : ISecretStore, IDisposable
{
    private static readonly byte[] AppEntropy =
        Encoding.UTF8.GetBytes("OpenNotch.Secrets.DPAPI.v1::9F4B2A7C-6E31-4D88-B20A-5C1E8D7F3A01");

    private readonly AppPaths _paths;
    private readonly ILogger<DpapiSecretStore>? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DpapiSecretStore(AppPaths paths, ILogger<DpapiSecretStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
        _logger = logger;
    }

    public async Task SaveSecretAsync(string key, string plaintextValue, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(plaintextValue);
        EnsureWindowsPlatform();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var secrets = await ReadDictionaryLockedAsync(cancellationToken);
            secrets[key] = plaintextValue;
            await WriteDictionaryLockedAsync(secrets, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> ReadSecretAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureWindowsPlatform();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var secrets = await ReadDictionaryLockedAsync(cancellationToken);
            return secrets.TryGetValue(key, out var value) ? value : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteSecretAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureWindowsPlatform();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var secrets = await ReadDictionaryLockedAsync(cancellationToken);
            if (!secrets.Remove(key))
            {
                return;
            }

            if (secrets.Count == 0)
            {
                DeleteSecretsFilesLocked();
            }
            else
            {
                await WriteDictionaryLockedAsync(secrets, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAllSecretsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            DeleteSecretsFilesLocked();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, string>> ReadDictionaryLockedAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_paths.SecretsFilePath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        byte[] encrypted;
        try
        {
            encrypted = await File.ReadAllBytesAsync(_paths.SecretsFilePath, cancellationToken);
        }
        catch (IOException ex)
        {
            _logger?.LogWarning(ex, "Unable to read DPAPI secrets file.");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        if (encrypted.Length == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        byte[]? plaintext = null;
        try
        {
            plaintext = ProtectedData.Unprotect(encrypted, AppEntropy, DataProtectionScope.CurrentUser);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(plaintext);
            return parsed is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(parsed, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            _logger?.LogWarning(ex, "Failed to decrypt or deserialize DPAPI secrets store; returning empty dictionary.");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
        finally
        {
            if (plaintext is not null)
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
    }

    private async Task WriteDictionaryLockedAsync(
        Dictionary<string, string> secrets,
        CancellationToken cancellationToken)
    {
        _paths.EnsureDirectoriesExist();

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(secrets);
        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(plaintext, AppEntropy, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        var targetPath = _paths.SecretsFilePath;
        var tempPath = targetPath + ".tmp";

        await using (var stream = new FileStream(
            tempPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            useAsync: true))
        {
            await stream.WriteAsync(encrypted, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        if (File.Exists(targetPath))
        {
            try
            {
                File.Replace(tempPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }
        }
        else
        {
            File.Move(tempPath, targetPath, overwrite: true);
        }
    }

    private void DeleteSecretsFilesLocked()
    {
        TryDeleteFile(_paths.SecretsFilePath);
        TryDeleteFile(_paths.SecretsFilePath + ".tmp");
    }

    private static void TryDeleteFile(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void EnsureWindowsPlatform()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DpapiSecretStore requires Windows DPAPI.");
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}
