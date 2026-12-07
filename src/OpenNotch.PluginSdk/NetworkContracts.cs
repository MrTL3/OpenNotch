// SPDX-License-Identifier: Apache-2.0
namespace OpenNotch.PluginSdk;

/// <summary>
/// Granular opt-in outbound network capabilities governed by INetworkPolicyGateway.
/// All capabilities default to disabled under Offline-by-Default policy.
/// </summary>
public enum NetworkCapability
{
    LyricsLookup,
    WeatherLookup,
    CurrencyRates,
    ReleaseUpdateCheck,
    ExternalCalendar,
    LocalAiLoopback,
    RemoteAiByok,
    PluginRequest
}

public enum NetworkAuditDecision
{
    Allowed,
    BlockedOfflineMode,
    BlockedCapabilityDisabled,
    BlockedHostNotAllowlisted,
    BlockedInsecureProtocol,
    BlockedRedirectOutOfScope,
    FailedTransport
}

/// <summary>
/// Local-only audit record displayed in Settings -> Privacidad y Red -> Registro de Conexiones.
/// Never transmitted off the device.
/// </summary>
public sealed record NetworkAuditEntry(
    DateTimeOffset TimestampUtc,
    string FeatureId,
    NetworkCapability Capability,
    string Host,
    int Port,
    string Method,
    string SanitizedPath,
    NetworkAuditDecision Decision,
    int? StatusCode,
    long BytesSent,
    long BytesReceived,
    long DurationMs,
    string? Reason = null);

/// <summary>
/// Single centralized outbound network gateway enforcing Offline-by-Default,
/// per-capability opt-in, domain allowlisting, TLS 1.3/1.2, and local transparency logging.
/// </summary>
public interface INetworkPolicyGateway
{
    bool IsOfflineModeEnabled { get; }
    bool IsCapabilityAllowed(NetworkCapability capability);
    IReadOnlyList<NetworkAuditEntry> GetAuditLogSnapshot();
    void ClearAuditLog();
    void RegisterPluginAllowedHosts(string pluginId, IEnumerable<string> allowedHosts);
    void UnregisterPluginAllowedHosts(string pluginId);
    event EventHandler<NetworkAuditEntry>? AuditEntryRecorded;

    Task<HttpResponseMessage> SendAsync(
        NetworkCapability capability,
        string featureId,
        HttpRequestMessage request,
        CancellationToken cancellationToken = default);
}
