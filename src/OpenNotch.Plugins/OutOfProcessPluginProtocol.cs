// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenNotch.PluginSdk;

namespace OpenNotch.Plugins;

/// <summary>
/// Canonical JSON-RPC 2.0 method names for Phase 2 out-of-process plugin isolation (ADR-012:
/// <c>OpenNotch.App --plugin-host</c> over Named Pipes or StdIO).
/// </summary>
public static class PluginRpcMethods
{
    public const string Initialize = "plugin/initialize";
    public const string ListWidgets = "plugin/listWidgets";
    public const string BuildPresentation = "widget/buildPresentation";
    public const string InvokeAction = "widget/invokeAction";
    public const string PresentationInvalidated = "widget/presentationInvalidated";
    public const string Shutdown = "plugin/shutdown";
}

public sealed record PluginRpcRequest(
    [property: JsonPropertyName("jsonrpc")] string JsonRpc,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("params")] JsonElement? Params = null);

public sealed record PluginRpcError(
    [property: JsonPropertyName("code")] int Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("data")] string? Data = null);

public sealed record PluginRpcResponse(
    [property: JsonPropertyName("jsonrpc")] string JsonRpc,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("result")] JsonElement? Result = null,
    [property: JsonPropertyName("error")] PluginRpcError? Error = null);

public sealed record PluginInitializeParams(
    string PluginId,
    string AssemblyPath,
    string EntryType,
    string PluginDataDirectory,
    IReadOnlyList<string> GrantedPermissions);

public sealed record RemoteWidgetDescriptorDto(
    string WidgetId,
    string DisplayName,
    string Description,
    string ContractVersion,
    IReadOnlyList<WidgetRegion> SupportedRegions,
    NotchPanelTab PreferredTab,
    int DefaultPriority,
    IReadOnlyList<string> RequiredPermissions);

public sealed record BuildPresentationParams(string WidgetId, WidgetRegion Region);

public sealed record InvokeActionParams(
    string WidgetId,
    string ActionId,
    IReadOnlyDictionary<string, string>? Args);

public sealed record PresentationInvalidatedParams(string WidgetId);

/// <summary>
/// Content-Length framed JSON-RPC 2.0 wire protocol helper working identically over
/// <see cref="NamedPipeClientStream"/>, <see cref="NamedPipeServerStream"/>, and StdIO streams.
/// </summary>
public static class PluginRpcFraming
{
    private const int MaxFrameBytes = 4 * 1024 * 1024;

    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task WriteMessageAsync<T>(Stream stream, T payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var bodyBytes = JsonSerializer.SerializeToUtf8Bytes(payload, SerializerOptions);
        if (bodyBytes.Length > MaxFrameBytes)
        {
            throw new InvalidOperationException($"JSON-RPC message exceeds maximum frame size ({MaxFrameBytes} bytes).");
        }

        var headerBytes = Encoding.ASCII.GetBytes($"Content-Length: {bodyBytes.Length}\r\n\r\n");
        await stream.WriteAsync(headerBytes, cancellationToken);
        await stream.WriteAsync(bodyBytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task<string?> ReadRawMessageAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var contentLength = -1;
        var headerLine = new List<byte>(64);
        var singleByte = new byte[1];

        while (true)
        {
            var read = await stream.ReadAsync(singleByte.AsMemory(0, 1), cancellationToken);
            if (read == 0)
            {
                return null;
            }

            headerLine.Add(singleByte[0]);
            var count = headerLine.Count;
            if (count >= 2 && headerLine[count - 2] == '\r' && headerLine[count - 1] == '\n')
            {
                if (count == 2)
                {
                    // Empty CRLF line marks end of headers
                    break;
                }

                var line = Encoding.ASCII.GetString(headerLine.ToArray(), 0, count - 2);
                headerLine.Clear();

                const string prefix = "Content-Length:";
                if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var lenStr = line[prefix.Length..].Trim();
                    if (int.TryParse(lenStr, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLen))
                    {
                        contentLength = parsedLen;
                    }
                }
            }
            else if (count > 4096)
            {
                throw new InvalidDataException("JSON-RPC frame header exceeded limit.");
            }
        }

        if (contentLength <= 0 || contentLength > MaxFrameBytes)
        {
            throw new InvalidDataException($"Invalid JSON-RPC Content-Length: {contentLength}.");
        }

        var buffer = new byte[contentLength];
        var offset = 0;
        while (offset < contentLength)
        {
            var bytesRead = await stream.ReadAsync(buffer.AsMemory(offset, contentLength - offset), cancellationToken);
            if (bytesRead == 0)
            {
                return null;
            }

            offset += bytesRead;
        }

        return Encoding.UTF8.GetString(buffer);
    }
}

/// <summary>
/// Headless JSON-RPC client communicating with an isolated out-of-process plugin host
/// (<c>OpenNotch.App --plugin-host</c>) over <see cref="NamedPipeClientStream"/> or StdIO.
/// </summary>
public sealed class OutOfProcessPluginClient : IAsyncDisposable
{
    private static readonly TimeSpan DefaultCallTimeout = TimeSpan.FromSeconds(5);

    private readonly Stream _readStream;
    private readonly Stream _writeStream;
    private readonly bool _ownsStreams;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PluginRpcResponse>> _pending = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _readerCts = new();
    private readonly Task _readLoopTask;
    private long _nextRequestId;
    private bool _disposed;

    private OutOfProcessPluginClient(Stream readStream, Stream writeStream, bool ownsStreams)
    {
        _readStream = readStream;
        _writeStream = writeStream;
        _ownsStreams = ownsStreams;
        _readLoopTask = RunReadLoopAsync(_readerCts.Token);
    }

    public event EventHandler<string>? WidgetPresentationInvalidated;

    public static async Task<OutOfProcessPluginClient> ConnectNamedPipeAsync(
        string pipeName,
        TimeSpan? connectTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);

        var pipe = new NamedPipeClientStream(
            serverName: ".",
            pipeName: pipeName,
            direction: PipeDirection.InOut,
            options: PipeOptions.Asynchronous);

        var timeoutMs = (int)Math.Clamp((connectTimeout ?? TimeSpan.FromSeconds(5)).TotalMilliseconds, 100, 60000);
        await pipe.ConnectAsync(timeoutMs, cancellationToken);
        return new OutOfProcessPluginClient(pipe, pipe, ownsStreams: true);
    }

    public static OutOfProcessPluginClient FromStdIo(Stream standardOutputFromHost, Stream standardInputToHost)
    {
        ArgumentNullException.ThrowIfNull(standardOutputFromHost);
        ArgumentNullException.ThrowIfNull(standardInputToHost);
        return new OutOfProcessPluginClient(standardOutputFromHost, standardInputToHost, ownsStreams: false);
    }

    public Task InitializeAsync(PluginInitializeParams parameters, CancellationToken cancellationToken = default) =>
        SendRequestAsync<PluginInitializeParams, bool>(PluginRpcMethods.Initialize, parameters, cancellationToken);

    public Task<IReadOnlyList<RemoteWidgetDescriptorDto>> ListWidgetsAsync(CancellationToken cancellationToken = default) =>
        SendRequestAsync<object, IReadOnlyList<RemoteWidgetDescriptorDto>>(PluginRpcMethods.ListWidgets, new { }, cancellationToken);

    public Task<WidgetPresentationModel> BuildPresentationAsync(string widgetId, WidgetRegion region, CancellationToken cancellationToken = default) =>
        SendRequestAsync<BuildPresentationParams, WidgetPresentationModel>(
            PluginRpcMethods.BuildPresentation,
            new BuildPresentationParams(widgetId, region),
            cancellationToken);

    public Task InvokeActionAsync(
        string widgetId,
        string actionId,
        IReadOnlyDictionary<string, string>? args,
        CancellationToken cancellationToken = default) =>
        SendRequestAsync<InvokeActionParams, bool>(
            PluginRpcMethods.InvokeAction,
            new InvokeActionParams(widgetId, actionId, args),
            cancellationToken);

    public Task ShutdownAsync(CancellationToken cancellationToken = default) =>
        SendRequestAsync<object, bool>(PluginRpcMethods.Shutdown, new { }, cancellationToken);

    public async Task<TResult> SendRequestAsync<TParams, TResult>(
        string method,
        TParams parameters,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var id = Interlocked.Increment(ref _nextRequestId).ToString(CultureInfo.InvariantCulture);
        var tcs = new TaskCompletionSource<PluginRpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        try
        {
            var paramsElement = JsonSerializer.SerializeToElement(parameters, PluginRpcFraming.SerializerOptions);
            var request = new PluginRpcRequest("2.0", id, method, paramsElement);

            await _writeLock.WaitAsync(cancellationToken);
            try
            {
                await PluginRpcFraming.WriteMessageAsync(_writeStream, request, cancellationToken);
            }
            finally
            {
                _writeLock.Release();
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(DefaultCallTimeout);

            var response = await tcs.Task.WaitAsync(timeoutCts.Token);
            if (response.Error is not null)
            {
                throw new InvalidOperationException($"Plugin RPC error ({response.Error.Code}): {response.Error.Message}");
            }

            if (response.Result is not { } resultElement)
            {
                return default!;
            }

            return resultElement.Deserialize<TResult>(PluginRpcFraming.SerializerOptions)!;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _readerCts.CancelAsync();

        foreach (var kvp in _pending)
        {
            kvp.Value.TrySetCanceled();
        }

        _pending.Clear();

        if (_ownsStreams)
        {
            await _readStream.DisposeAsync();
            if (!ReferenceEquals(_writeStream, _readStream))
            {
                await _writeStream.DisposeAsync();
            }
        }

        try
        {
            await _readLoopTask;
        }
        catch
        {
            // Ignore read loop cancellation/stream close errors during disposal
        }
        finally
        {
            _readerCts.Dispose();
            _writeLock.Dispose();
        }
    }

    private async Task RunReadLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var raw = await PluginRpcFraming.ReadRawMessageAsync(_readStream, cancellationToken);
                if (raw is null)
                {
                    break;
                }

                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;

                // Server notification (no "id", has "method")
                if (root.TryGetProperty("method", out var methodProp) && !root.TryGetProperty("id", out _))
                {
                    var method = methodProp.GetString();
                    if (string.Equals(method, PluginRpcMethods.PresentationInvalidated, StringComparison.Ordinal) &&
                        root.TryGetProperty("params", out var paramsProp))
                    {
                        var invalidated = paramsProp.Deserialize<PresentationInvalidatedParams>(PluginRpcFraming.SerializerOptions);
                        if (!string.IsNullOrWhiteSpace(invalidated?.WidgetId))
                        {
                            WidgetPresentationInvalidated?.Invoke(this, invalidated.WidgetId);
                        }
                    }

                    continue;
                }

                // RPC response
                var response = root.Deserialize<PluginRpcResponse>(PluginRpcFraming.SerializerOptions);
                if (response?.Id is not null && _pending.TryRemove(response.Id, out var tcs))
                {
                    tcs.TrySetResult(response);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            foreach (var kvp in _pending)
            {
                kvp.Value.TrySetException(ex);
            }
        }
    }
}

/// <summary>
/// Framework-agnostic proxy presenting an out-of-process plugin widget as a standard
/// <see cref="IDeclarativePluginWidget"/> without any WPF dependency.
/// </summary>
public sealed class OutOfProcessPluginWidgetProxy : IDeclarativePluginWidget
{
    private readonly OutOfProcessPluginClient _client;
    private readonly Lock _cacheGate = new();
    private readonly Dictionary<WidgetRegion, WidgetPresentationModel> _cachedPresentations = [];
    private bool _isActive;

    public OutOfProcessPluginWidgetProxy(OutOfProcessPluginClient client, RemoteWidgetDescriptorDto descriptor)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        ArgumentNullException.ThrowIfNull(descriptor);

        Descriptor = new RemoteWidgetDescriptor(descriptor);
        _client.WidgetPresentationInvalidated += OnRemotePresentationInvalidated;
    }

    public IWidgetDescriptor Descriptor { get; }

    public event EventHandler? PresentationInvalidated;

    public IWidgetViewModel CreateViewModel(WidgetRegion region) =>
        new DeclarativeProxyViewModel(Descriptor.WidgetId, region, _isActive);

    public async ValueTask ActivateAsync(IOpenNotchPluginContext context, CancellationToken cancellationToken = default)
    {
        _isActive = true;
        foreach (var region in Descriptor.SupportedRegions)
        {
            await RefreshPresentationAsync(region, cancellationToken);
        }
    }

    public ValueTask DeactivateAsync(CancellationToken cancellationToken = default)
    {
        _isActive = false;
        return ValueTask.CompletedTask;
    }

    public WidgetPresentationModel BuildPresentation(WidgetRegion region)
    {
        lock (_cacheGate)
        {
            if (_cachedPresentations.TryGetValue(region, out var model))
            {
                return model;
            }
        }

        return new WidgetPresentationModel(
            WidgetId: Descriptor.WidgetId,
            Region: region,
            Title: Descriptor.DisplayName,
            IsActive: _isActive,
            Nodes: [],
            UpdatedAtUtc: DateTimeOffset.UtcNow);
    }

    public async Task<WidgetPresentationModel> RefreshPresentationAsync(WidgetRegion region, CancellationToken cancellationToken = default)
    {
        var model = await _client.BuildPresentationAsync(Descriptor.WidgetId, region, cancellationToken);
        lock (_cacheGate)
        {
            _cachedPresentations[region] = model;
        }

        PresentationInvalidated?.Invoke(this, EventArgs.Empty);
        return model;
    }

    public async ValueTask InvokeActionAsync(
        string actionId,
        IReadOnlyDictionary<string, string>? args,
        CancellationToken cancellationToken = default)
    {
        await _client.InvokeActionAsync(Descriptor.WidgetId, actionId, args, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _client.WidgetPresentationInvalidated -= OnRemotePresentationInvalidated;
        return ValueTask.CompletedTask;
    }

    private void OnRemotePresentationInvalidated(object? sender, string widgetId)
    {
        if (string.Equals(widgetId, Descriptor.WidgetId, StringComparison.OrdinalIgnoreCase))
        {
            PresentationInvalidated?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class RemoteWidgetDescriptor(RemoteWidgetDescriptorDto dto) : IWidgetDescriptor
    {
        public string WidgetId { get; } = dto.WidgetId;
        public string DisplayName { get; } = dto.DisplayName;
        public string Description { get; } = dto.Description;
        public Version ContractVersion { get; } = Version.TryParse(dto.ContractVersion, out var v) ? v : new Version(1, 0, 0);
        public IReadOnlySet<WidgetRegion> SupportedRegions { get; } = dto.SupportedRegions.ToHashSet();
        public NotchPanelTab PreferredTab { get; } = dto.PreferredTab;
        public int DefaultPriority { get; } = dto.DefaultPriority;
        public IReadOnlySet<string> RequiredPermissions { get; } = dto.RequiredPermissions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        public bool IsBuiltIn => false;
    }

    private sealed class DeclarativeProxyViewModel(string widgetId, WidgetRegion region, bool isActive) : IWidgetViewModel
    {
        public string WidgetId { get; } = widgetId;
        public WidgetRegion ActiveRegion { get; } = region;
        public bool IsActive { get; } = isActive;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }
}
