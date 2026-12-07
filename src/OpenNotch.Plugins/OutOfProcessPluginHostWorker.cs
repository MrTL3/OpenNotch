// SPDX-License-Identifier: MPL-2.0
using System.IO.Pipes;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenNotch.PluginSdk;

namespace OpenNotch.Plugins;

/// <summary>
/// Out-of-process JSON-RPC 2.0 plugin host worker invoked via <c>OpenNotch.exe --plugin-host &lt;pipeName&gt; &lt;pluginDir&gt;</c>.
/// Executes declarative plugins in a separate OS process communicating strictly via Content-Length framed JSON-RPC over a CurrentUserOnly Named Pipe (ADR-012 / QA-101).
/// </summary>
public static class OutOfProcessPluginHostWorker
{
    public static async Task<int> RunAsync(
        string pipeName,
        string pluginDir,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pipeName) || string.IsNullOrWhiteSpace(pluginDir))
        {
            return 2;
        }

        string manifestPath = Path.Combine(pluginDir, "plugin.json");
        if (!File.Exists(manifestPath))
        {
            return 3;
        }

        PluginManifest? manifest;
        await using (var fs = File.OpenRead(manifestPath))
        {
            manifest = await JsonSerializer.DeserializeAsync<PluginManifest>(fs, PluginRpcFraming.SerializerOptions, cancellationToken);
        }

        if (manifest is null || string.IsNullOrWhiteSpace(manifest.EntryAssembly) || string.IsNullOrWhiteSpace(manifest.EntryType))
        {
            return 4;
        }

        string assemblyPath = Path.GetFullPath(Path.Combine(pluginDir, manifest.EntryAssembly));
        if (!assemblyPath.StartsWith(Path.GetFullPath(pluginDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(assemblyPath))
        {
            return 5;
        }

        var alc = new PluginLoadContext(manifest.Id, assemblyPath);
        IOpenNotchPlugin? plugin = null;
        var widgets = new Dictionary<string, IDeclarativePluginWidget>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var asm = alc.LoadFromAssemblyPath(assemblyPath);
            var type = asm.GetType(manifest.EntryType, throwOnError: false, ignoreCase: false);
            if (type is null || !typeof(IOpenNotchPlugin).IsAssignableFrom(type))
            {
                return 6;
            }

            plugin = Activator.CreateInstance(type) as IOpenNotchPlugin;
            if (plugin is null)
            {
                return 7;
            }

            await using var pipe = new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            await pipe.WaitForConnectionAsync(cancellationToken);

            var context = new IsolatedWorkerPluginContext(manifest.Id, pluginDir, manifest.Permissions);
            await plugin.InitializeAsync(context, cancellationToken);
            foreach (var w in plugin.CreateWidgets())
            {
                await w.ActivateAsync(context, cancellationToken);
                widgets[w.Descriptor.WidgetId] = w;
            }

            while (pipe.IsConnected && !cancellationToken.IsCancellationRequested)
            {
                string? raw = await PluginRpcFraming.ReadRawMessageAsync(pipe, cancellationToken);
                if (raw is null)
                {
                    break;
                }

                var req = JsonSerializer.Deserialize<PluginRpcRequest>(raw, PluginRpcFraming.SerializerOptions);
                if (req is null)
                {
                    continue;
                }

                PluginRpcResponse response = await HandleRequestAsync(req, manifest, widgets, cancellationToken);
                await PluginRpcFraming.WriteMessageAsync(pipe, response, cancellationToken);

                if (string.Equals(req.Method, PluginRpcMethods.Shutdown, StringComparison.Ordinal))
                {
                    break;
                }
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        finally
        {
            foreach (var w in widgets.Values)
            {
                try { await w.DeactivateAsync(); await w.DisposeAsync(); } catch { }
            }

            if (plugin is not null)
            {
                try { await plugin.DisposeAsync(); } catch { }
            }

            alc.Unload();
        }
    }

    private static async Task<PluginRpcResponse> HandleRequestAsync(
        PluginRpcRequest req,
        PluginManifest manifest,
        Dictionary<string, IDeclarativePluginWidget> widgets,
        CancellationToken ct)
    {
        try
        {
            switch (req.Method)
            {
                case PluginRpcMethods.Initialize:
                    return new PluginRpcResponse("2.0", req.Id, JsonSerializer.SerializeToElement(new { ok = true, pluginId = manifest.Id }, PluginRpcFraming.SerializerOptions), null);

                case PluginRpcMethods.ListWidgets:
                    var list = widgets.Values.Select(w => new RemoteWidgetDescriptorDto(
                        w.Descriptor.WidgetId,
                        w.Descriptor.DisplayName,
                        w.Descriptor.Description,
                        w.Descriptor.ContractVersion.ToString(),
                        w.Descriptor.SupportedRegions.ToArray(),
                        w.Descriptor.PreferredTab,
                        w.Descriptor.DefaultPriority,
                        w.Descriptor.RequiredPermissions.ToArray())).ToArray();
                    return new PluginRpcResponse("2.0", req.Id, JsonSerializer.SerializeToElement(list, PluginRpcFraming.SerializerOptions), null);

                case PluginRpcMethods.BuildPresentation:
                {
                    string widgetId = req.Params?.GetProperty("widgetId").GetString() ?? string.Empty;
                    WidgetRegion region = req.Params is { } p && p.TryGetProperty("region", out var rProp)
                        ? Enum.Parse<WidgetRegion>(rProp.GetString() ?? nameof(WidgetRegion.ExpandedPanel), ignoreCase: true)
                        : WidgetRegion.ExpandedPanel;

                    if (!widgets.TryGetValue(widgetId, out var widget))
                    {
                        return new PluginRpcResponse("2.0", req.Id, null, new PluginRpcError(-32602, $"Unknown widget '{widgetId}'"));
                    }

                    WidgetPresentationModel model = widget.BuildPresentation(region);
                    return new PluginRpcResponse("2.0", req.Id, JsonSerializer.SerializeToElement(model, PluginRpcFraming.SerializerOptions), null);
                }

                case PluginRpcMethods.InvokeAction:
                {
                    string widgetId = req.Params?.GetProperty("widgetId").GetString() ?? string.Empty;
                    string actionId = req.Params?.GetProperty("actionId").GetString() ?? string.Empty;
                    Dictionary<string, string>? args = null;
                    if (req.Params is { } p && p.TryGetProperty("args", out var aProp) && aProp.ValueKind == JsonValueKind.Object)
                    {
                        args = JsonSerializer.Deserialize<Dictionary<string, string>>(aProp.GetRawText(), PluginRpcFraming.SerializerOptions);
                    }

                    if (!widgets.TryGetValue(widgetId, out var widget))
                    {
                        return new PluginRpcResponse("2.0", req.Id, null, new PluginRpcError(-32602, $"Unknown widget '{widgetId}'"));
                    }

                    await widget.InvokeActionAsync(actionId, args, ct);
                    return new PluginRpcResponse("2.0", req.Id, JsonSerializer.SerializeToElement(new { ok = true }, PluginRpcFraming.SerializerOptions), null);
                }

                case PluginRpcMethods.Shutdown:
                    return new PluginRpcResponse("2.0", req.Id, JsonSerializer.SerializeToElement(new { ok = true }, PluginRpcFraming.SerializerOptions), null);

                default:
                    return new PluginRpcResponse("2.0", req.Id, null, new PluginRpcError(-32601, $"Unknown method '{req.Method}'"));
            }
        }
        catch (Exception ex)
        {
            return new PluginRpcResponse("2.0", req.Id, null, new PluginRpcError(-32000, ex.Message));
        }
    }

    private sealed class IsolatedWorkerPluginContext(string pluginId, string pluginDir, IReadOnlyList<string> permissions) : IOpenNotchPluginContext
    {
        public string PluginId => pluginId;
        public IEventBus EventBus { get; } = new NoOpEventBus();
        public ILogger Logger => NullLogger.Instance;
        public IPluginStorage Storage { get; } = new WorkerStorage(Path.Combine(pluginDir, "data"));
        public IPluginNetworkClient? NetworkClient => null; // Out-of-process workers have zero direct network by default
        public IReadOnlySet<string> GrantedPermissions { get; } = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);

        private sealed class NoOpEventBus : IEventBus
        {
            public ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default) where TEvent : notnull => ValueTask.CompletedTask;
            public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler) where TEvent : notnull => new Dummy();
            private sealed class Dummy : IDisposable { public void Dispose() { } }
        }

        private sealed class WorkerStorage(string root) : IPluginStorage
        {
            public string PluginDataDirectory => root;
            public async Task<string?> ReadTextAsync(string relativePath, CancellationToken ct = default)
            {
                string full = ResolveSafe(relativePath);
                return File.Exists(full) ? await File.ReadAllTextAsync(full, ct) : null;
            }
            public async Task WriteTextAsync(string relativePath, string content, CancellationToken ct = default)
            {
                string full = ResolveSafe(relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                await File.WriteAllTextAsync(full, content, ct);
            }
            private string ResolveSafe(string rel)
            {
                string fullRoot = Path.GetFullPath(root);
                string full = Path.GetFullPath(Path.Combine(fullRoot, rel));
                if (!full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new UnauthorizedAccessException("Path escapes isolated plugin data directory.");
                }
                return full;
            }
        }
    }
}
