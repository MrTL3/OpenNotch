// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Runtime.Loader;

namespace OpenNotch.Plugins;

/// <summary>
/// Collectible <see cref="AssemblyLoadContext"/> isolating a third-party plugin's dependencies
/// while sharing host contract assemblies (<c>OpenNotch.PluginSdk</c>,
/// <c>Microsoft.Extensions.Logging.Abstractions</c>) from the Default ALC to guarantee single type identity.
/// </summary>
public sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly HashSet<string> SharedHostAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "OpenNotch.PluginSdk",
        "Microsoft.Extensions.Logging.Abstractions"
    };

    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginId, string pluginAssemblyPath)
        : base(name: $"OpenNotch.Plugin.{pluginId}", isCollectible: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginAssemblyPath);

        PluginId = pluginId;
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
    }

    public string PluginId { get; }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name is not null && SharedHostAssemblies.Contains(assemblyName.Name))
        {
            // Return null so the runtime resolves the host's Default ALC assembly (single type identity)
            return null;
        }

        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        if (!string.IsNullOrEmpty(assemblyPath))
        {
            return LoadFromAssemblyPath(assemblyPath);
        }

        return null;
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (!string.IsNullOrEmpty(libraryPath))
        {
            return LoadUnmanagedDllFromPath(libraryPath);
        }

        return nint.Zero;
    }
}
