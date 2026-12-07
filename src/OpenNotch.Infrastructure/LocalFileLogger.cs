// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Local rolling file <see cref="ILoggerProvider"/> that sanitizes sensitive credentials
/// and rotates log files automatically (default: 5 MB x 3 files).
/// </summary>
public sealed partial class LocalFileLoggerProvider : ILoggerProvider
{
    public const long DefaultMaxFileSizeBytes = 5L * 1024 * 1024;
    public const int DefaultMaxFiles = 3;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _logFilePath;
    private readonly long _maxFileSizeBytes;
    private readonly int _maxFiles;
    private readonly LogLevel _minimumLevel;
    private readonly Lock _writeLock = new();
    private readonly ConcurrentDictionary<string, LocalFileLogger> _loggers = new(StringComparer.Ordinal);
    private bool _disposed;

    public LocalFileLoggerProvider(
        AppPaths paths,
        LogLevel minimumLevel = LogLevel.Information,
        long maxFileSizeBytes = DefaultMaxFileSizeBytes,
        int maxFiles = DefaultMaxFiles)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (maxFileSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFileSizeBytes), "Max file size must be positive.");
        }

        if (maxFiles < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFiles), "Max file count must be at least 1.");
        }

        paths.EnsureDirectoriesExist();
        _logFilePath = paths.LogFilePath;
        _minimumLevel = minimumLevel;
        _maxFileSizeBytes = maxFileSizeBytes;
        _maxFiles = maxFiles;
    }

    public string LogFilePath => _logFilePath;

    public ILogger CreateLogger(string categoryName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _loggers.GetOrAdd(categoryName, name => new LocalFileLogger(this, name, _minimumLevel));
    }

    public static string SanitizeMessage(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var result = BearerTokenRegex().Replace(input, "Bearer [REDACTED]");
        result = AuthorizationHeaderRegex().Replace(result, "$1: [REDACTED]");
        result = QueryOrAssignmentSecretRegex().Replace(result, "$1[REDACTED]");
        result = JsonSecretRegex().Replace(result, "$1[REDACTED]$3");
        return result;
    }

    internal void WriteEntry(LogLevel level, string categoryName, string message, Exception? exception)
    {
        if (_disposed)
        {
            return;
        }

        var sanitizedMessage = SanitizeMessage(message);
        var sb = new StringBuilder(sanitizedMessage.Length + 96);
        sb.Append('[').Append(DateTimeOffset.UtcNow.ToString("O")).Append("] ");
        sb.Append('[').Append(FormatLevel(level)).Append("] ");
        sb.Append('[').Append(categoryName).Append("] ");
        sb.AppendLine(sanitizedMessage);

        if (exception is not null)
        {
            sb.AppendLine(SanitizeMessage(exception.ToString()));
        }

        var bytes = Utf8NoBom.GetBytes(sb.ToString());

        lock (_writeLock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                var directory = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                RotateIfNeededLocked(bytes.Length);

                using var stream = new FileStream(
                    _logFilePath,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch
            {
                // Logging must never crash host or application workflows.
            }
        }
    }

    private void RotateIfNeededLocked(int incomingBytes)
    {
        if (!File.Exists(_logFilePath))
        {
            return;
        }

        var fileInfo = new FileInfo(_logFilePath);
        if (fileInfo.Length + incomingBytes <= _maxFileSizeBytes)
        {
            return;
        }

        if (_maxFiles == 1)
        {
            File.Delete(_logFilePath);
            return;
        }

        var oldestPath = $"{_logFilePath}.{_maxFiles - 1}";
        if (File.Exists(oldestPath))
        {
            File.Delete(oldestPath);
        }

        for (var i = _maxFiles - 1; i >= 1; i--)
        {
            var source = i == 1 ? _logFilePath : $"{_logFilePath}.{i - 1}";
            var destination = $"{_logFilePath}.{i}";
            if (File.Exists(source))
            {
                File.Move(source, destination, overwrite: true);
            }
        }
    }

    private static string FormatLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "NON"
    };

    public void Dispose()
    {
        lock (_writeLock)
        {
            _disposed = true;
            _loggers.Clear();
        }
    }

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"\b(Authorization|Proxy-Authorization|X-API-Key|Api-Key)\s*:\s*[^\r\n,;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationHeaderRegex();

    [GeneratedRegex(@"\b((?:api[_-]?key|access[_-]?token|refresh[_-]?token|auth[_-]?token|secret|password|passwd|pwd|token)\s*=\s*)([^\s&;,""\'\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QueryOrAssignmentSecretRegex();

    [GeneratedRegex(@"(""(?:api[_-]?key|access[_-]?token|refresh[_-]?token|secret|password|token)""\s*:\s*"")([^""]*)("")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretRegex();

    private sealed class LocalFileLogger(
        LocalFileLoggerProvider provider,
        string categoryName,
        LogLevel minimumLevel) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(formatter);
            var formatted = formatter(state, exception);
            if (string.IsNullOrEmpty(formatted) && exception is null)
            {
                return;
            }

            provider.WriteEntry(logLevel, categoryName, formatted, exception);
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
