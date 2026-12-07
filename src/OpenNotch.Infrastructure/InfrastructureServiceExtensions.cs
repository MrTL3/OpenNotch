// SPDX-License-Identifier: MPL-2.0
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Dependency injection registration extensions for OpenNotch.Infrastructure services.
/// </summary>
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddOpenNotchInfrastructure(
        this IServiceCollection services,
        string? customDataDir = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(_ => new AppPaths(customDataDir));

        services.TryAddSingleton<InProcessEventBus>();
        services.TryAddSingleton<IEventBus>(static sp => sp.GetRequiredService<InProcessEventBus>());

        services.TryAddSingleton<JsonSettingsStore>();
        services.TryAddSingleton<ISettingsStore>(static sp => sp.GetRequiredService<JsonSettingsStore>());

        services.TryAddSingleton<SqliteDataStore>();
        services.TryAddSingleton<ISqliteDataStore>(static sp => sp.GetRequiredService<SqliteDataStore>());

        services.TryAddSingleton<DpapiSecretStore>();
        services.TryAddSingleton<ISecretStore>(static sp => sp.GetRequiredService<DpapiSecretStore>());

        services.TryAddSingleton<NetworkPolicyGateway>(static sp =>
            new NetworkPolicyGateway(
                sp.GetRequiredService<ISettingsStore>(),
                sp.GetService<ILogger<NetworkPolicyGateway>>()));
        services.TryAddSingleton<INetworkPolicyGateway>(static sp => sp.GetRequiredService<NetworkPolicyGateway>());

        services.TryAddSingleton<LocalFileLoggerProvider>(static sp =>
            new LocalFileLoggerProvider(sp.GetRequiredService<AppPaths>()));
        services.AddSingleton<ILoggerProvider>(static sp => sp.GetRequiredService<LocalFileLoggerProvider>());

        services.TryAddSingleton<NamedPipeIpcServer>(static sp =>
            new NamedPipeIpcServer(
                sp.GetRequiredService<IEventBus>(),
                sp.GetService<ISettingsStore>(),
                sp.GetService<ILogger<NamedPipeIpcServer>>()));
        services.TryAddSingleton<ILocalIpcServer>(static sp => sp.GetRequiredService<NamedPipeIpcServer>());

        return services;
    }
}
