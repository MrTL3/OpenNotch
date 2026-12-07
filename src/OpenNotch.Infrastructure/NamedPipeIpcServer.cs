// SPDX-License-Identifier: MPL-2.0
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Current-user-only local Named Pipe IPC server (<c>OpenNotch.IPC.&lt;UserName&gt;</c>)
/// processing line-delimited JSON commands (<c>notify</c>, <c>ping</c>, <c>status</c>).
/// </summary>
public sealed class NamedPipeIpcServer : ILocalIpcServer
{
    private const int MaxCommandLineLength = 65_536;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IEventBus _eventBus;
    private readonly ISettingsStore? _settingsStore;
    private readonly ILogger<NamedPipeIpcServer>? _logger;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    private CancellationTokenSource? _cts;
    private Task? _acceptLoopTask;
    private volatile bool _isRunning;

    public NamedPipeIpcServer(
        IEventBus eventBus,
        ISettingsStore? settingsStore = null,
        ILogger<NamedPipeIpcServer>? logger = null,
        string? pipeNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _logger = logger;
        PipeName = string.IsNullOrWhiteSpace(pipeNameOverride)
            ? DefaultPipeName
            : pipeNameOverride.Trim();
    }

    public static string DefaultPipeName => $"OpenNotch.IPC.{Environment.UserName}";

    public string PipeName { get; }

    public bool IsRunning => _isRunning;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (_isRunning)
            {
                return;
            }

            _cts = new CancellationTokenSource();
            var loopToken = _cts.Token;
            _isRunning = true;
            _acceptLoopTask = Task.Run(() => AcceptLoopAsync(loopToken), CancellationToken.None);
            if (_logger?.IsEnabled(LogLevel.Information) == true)
            {
                _logger.LogInformation("Started local Named Pipe IPC server on pipe {PipeName}.", PipeName);
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        Task? loopToAwait;
        CancellationTokenSource? ctsToDispose;

        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (!_isRunning && _acceptLoopTask is null)
            {
                return;
            }

            _isRunning = false;
            ctsToDispose = _cts;
            _cts = null;
            loopToAwait = _acceptLoopTask;
            _acceptLoopTask = null;

            if (ctsToDispose is not null)
            {
                await ctsToDispose.CancelAsync();
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }

        if (loopToAwait is not null)
        {
            try
            {
                await loopToAwait.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        ctsToDispose?.Dispose();
        if (_logger?.IsEnabled(LogLevel.Information) == true)
        {
            _logger.LogInformation("Stopped local Named Pipe IPC server on pipe {PipeName}.", PipeName);
        }
    }

    public static async Task<string> SendCommandAsync(
        string jsonCommand,
        string? pipeName = null,
        int timeoutMs = 3000,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonCommand);

        var targetPipe = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName.Trim();
        var singleLineCommand = jsonCommand.Replace('\r', ' ').Replace('\n', ' ').Trim();

        await using var client = new NamedPipeClientStream(
            serverName: ".",
            pipeName: targetPipe,
            direction: PipeDirection.InOut,
            options: PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);

        await client.ConnectAsync(timeoutMs, cancellationToken);

        await using var writer = new StreamWriter(client, Utf8NoBom, bufferSize: 4096, leaveOpen: true)
        {
            AutoFlush = true
        };
        using var reader = new StreamReader(client, Utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);

        await writer.WriteLineAsync(singleLineCommand.AsMemory(), cancellationToken);
        var response = await reader.ReadLineAsync(cancellationToken);
        return response ?? string.Empty;
    }

    public static Task<string> SendNotifyAsync(
        string title,
        string body,
        int dwellMs = 3000,
        string? pipeName = null,
        int timeoutMs = 3000,
        CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new
        {
            cmd = "notify",
            title,
            body,
            dwellMs
        });

        return SendCommandAsync(payload, pipeName, timeoutMs, cancellationToken);
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? serverStream = null;
            try
            {
                serverStream = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);

                await serverStream.WaitForConnectionAsync(cancellationToken);

                var connectedStream = serverStream;
                serverStream = null;
                _ = HandleClientConnectionAsync(connectedStream, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (serverStream is not null)
                {
                    await serverStream.DisposeAsync();
                }

                break;
            }
            catch (Exception ex)
            {
                if (serverStream is not null)
                {
                    await serverStream.DisposeAsync();
                }

                _logger?.LogWarning(ex, "Named Pipe IPC accept loop encountered an error on pipe {PipeName}.", PipeName);

                try
                {
                    await Task.Delay(250, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientConnectionAsync(NamedPipeServerStream stream, CancellationToken cancellationToken)
    {
        await using (stream)
        {
            try
            {
                using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Utf8NoBom, bufferSize: 4096, leaveOpen: true)
                {
                    AutoFlush = true
                };

                var line = await ReadBoundedLineAsync(reader, MaxCommandLineLength, cancellationToken);
                if (string.IsNullOrWhiteSpace(line))
                {
                    return;
                }

                var responseJson = await ProcessCommandJsonAsync(line, cancellationToken);
                await writer.WriteLineAsync(responseJson.AsMemory(), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Shutdown in progress.
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to process Named Pipe IPC client request.");
            }
        }
    }

    private async Task<string> ProcessCommandJsonAsync(string line, CancellationToken cancellationToken)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(new { ok = false, error = "Invalid JSON payload." });
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !TryGetPropertyIgnoreCase(doc.RootElement, "cmd", out var cmdProp) ||
                cmdProp.ValueKind != JsonValueKind.String)
            {
                return JsonSerializer.Serialize(new { ok = false, error = "Missing string 'cmd' field." });
            }

            var cmd = cmdProp.GetString()?.Trim().ToLowerInvariant();
            switch (cmd)
            {
                case "ping":
                    return JsonSerializer.Serialize(new
                    {
                        ok = true,
                        cmd = "ping",
                        message = "pong"
                    });

                case "status":
                    return JsonSerializer.Serialize(new
                    {
                        ok = true,
                        cmd = "status",
                        running = _isRunning,
                        pipe = PipeName,
                        strictOfflineMode = _settingsStore?.Current.Privacy.StrictOfflineMode ?? true,
                        timestampUtc = DateTimeOffset.UtcNow.ToString("O")
                    });

                case "notify":
                {
                    var title = TryGetStringProperty(doc.RootElement, "title") ?? string.Empty;
                    var body = TryGetStringProperty(doc.RootElement, "body") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
                    {
                        return JsonSerializer.Serialize(new { ok = false, cmd = "notify", error = "Notification requires title or body." });
                    }

                    var dwellMs = 3000;
                    if (TryGetPropertyIgnoreCase(doc.RootElement, "dwellMs", out var dwellProp) &&
                        dwellProp.ValueKind == JsonValueKind.Number &&
                        dwellProp.TryGetInt32(out var parsedDwell))
                    {
                        dwellMs = Math.Clamp(parsedDwell, 500, 15_000);
                    }

                    await _eventBus.PublishAsync(new LocalCliNotifyEvent(title, body, dwellMs), cancellationToken);
                    return JsonSerializer.Serialize(new
                    {
                        ok = true,
                        cmd = "notify"
                    });
                }

                default:
                    return JsonSerializer.Serialize(new
                    {
                        ok = false,
                        error = $"Unknown command '{cmd}'."
                    });
            }
        }
    }

    private static async Task<string?> ReadBoundedLineAsync(
        StreamReader reader,
        int maxLength,
        CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        var buffer = new char[1];

        while (sb.Length < maxLength)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(0, 1), cancellationToken);
            if (read == 0)
            {
                break;
            }

            var ch = buffer[0];
            if (ch == '\n')
            {
                break;
            }

            if (ch != '\r')
            {
                sb.Append(ch);
            }
        }

        return sb.Length == 0 ? null : sb.ToString();
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetStringProperty(JsonElement obj, string name)
    {
        return TryGetPropertyIgnoreCase(obj, name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _lifecycleGate.Dispose();
    }
}
