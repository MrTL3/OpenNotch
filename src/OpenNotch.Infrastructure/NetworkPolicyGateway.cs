// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Authentication;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Centralized outbound network policy gateway enforcing Offline-by-Default,
/// per-capability opt-in, strict host allowlists, TLS 1.3/1.2, safe manual redirects,
/// minimal non-fingerprinting User-Agent, and a local 500-entry Network Transparency Log.
/// </summary>
public sealed class NetworkPolicyGateway : INetworkPolicyGateway, IDisposable
{
    public const string MinimalUserAgent = "OpenNotch/1.0 (+https://github.com/OpenNotch/OpenNotch)";
    private const int MaxAuditEntries = 500;
    private const int MaxRedirects = 3;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private static readonly HashSet<string> WeatherAllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.open-meteo.com",
        "geocoding-api.open-meteo.com"
    };

    private static readonly HashSet<string> CurrencyAllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.frankfurter.app",
        "api.frankfurter.dev"
    };

    private static readonly HashSet<string> ReleaseUpdateAllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com"
    };

    private static readonly HashSet<string> LoopbackAllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "127.0.0.1",
        "localhost",
        "::1"
    };

    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<NetworkPolicyGateway>? _logger;
    private readonly HttpClient _httpClient;
    private readonly Lock _auditLock = new();
    private readonly Queue<NetworkAuditEntry> _auditBuffer = new(MaxAuditEntries);
    private readonly ConcurrentDictionary<string, HashSet<string>> _pluginHostAllowlists = new(StringComparer.OrdinalIgnoreCase);

    public NetworkPolicyGateway(
        ISettingsStore settingsStore,
        ILogger<NetworkPolicyGateway>? logger = null,
        HttpMessageHandler? innerHandler = null)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        _settingsStore = settingsStore;
        _logger = logger;

        var ownsHandler = innerHandler is null;
        var handler = innerHandler ?? CreateHardenedHandler();
        _httpClient = new HttpClient(handler, disposeHandler: ownsHandler)
        {
            Timeout = DefaultTimeout
        };
    }

    public bool IsOfflineModeEnabled => _settingsStore.Current.Privacy.StrictOfflineMode;

    public event EventHandler<NetworkAuditEntry>? AuditEntryRecorded;

    public void RegisterPluginAllowedHosts(string pluginId, IEnumerable<string> allowedHosts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(allowedHosts);

        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in allowedHosts)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var candidate = raw.Trim();
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.DnsSafeHost))
            {
                normalized.Add(NormalizeHost(uri));
            }
            else if (!candidate.Contains('*') && !candidate.Contains('/'))
            {
                normalized.Add(candidate.Trim('[', ']').ToLowerInvariant());
            }
        }

        _pluginHostAllowlists[pluginId] = normalized;
    }

    public void UnregisterPluginAllowedHosts(string pluginId)
    {
        if (!string.IsNullOrWhiteSpace(pluginId))
        {
            _pluginHostAllowlists.TryRemove(pluginId, out _);
        }
    }

    public bool IsCapabilityAllowed(NetworkCapability capability)
    {
        var settings = _settingsStore.Current;
        var privacy = settings.Privacy;

        if (privacy.StrictOfflineMode)
        {
            return false;
        }

        return capability switch
        {
            NetworkCapability.LyricsLookup => privacy.EnableSyncedLyricsOptIn,
            NetworkCapability.WeatherLookup => privacy.EnableWeatherOptIn,
            NetworkCapability.CurrencyRates => privacy.EnableCurrencyRatesOptIn,
            NetworkCapability.ReleaseUpdateCheck => privacy.EnableUpdateCheckOptIn,
            NetworkCapability.ExternalCalendar => false,
            NetworkCapability.LocalAiLoopback => privacy.EnableLocalAiOptIn,
            NetworkCapability.RemoteAiByok => privacy.EnableRemoteAiByokOptIn && !string.IsNullOrWhiteSpace(privacy.RemoteAiEndpoint),
            NetworkCapability.PluginRequest => settings.ApprovedPluginIds.Count > 0 || !_pluginHostAllowlists.IsEmpty,
            _ => false
        };
    }

    public IReadOnlyList<NetworkAuditEntry> GetAuditLogSnapshot()
    {
        lock (_auditLock)
        {
            return _auditBuffer.ToArray();
        }
    }

    public void ClearAuditLog()
    {
        lock (_auditLock)
        {
            _auditBuffer.Clear();
        }
    }

    public async Task<HttpResponseMessage> SendAsync(
        NetworkCapability capability,
        string featureId,
        HttpRequestMessage request,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        ArgumentNullException.ThrowIfNull(request);

        var initialUri = request.RequestUri;
        if (initialUri is null || !initialUri.IsAbsoluteUri)
        {
            throw new InvalidOperationException("Outbound network requests must specify an absolute URI.");
        }

        var method = request.Method.Method;
        var initialHost = NormalizeHost(initialUri);
        var initialPort = initialUri.Port;
        var initialSanitizedPath = SanitizePath(initialUri);

        // 1. Strict Offline-by-Default check (never opens a socket).
        if (IsOfflineModeEnabled)
        {
            const string reason = "Blocked by Strict Offline Mode.";
            RecordAudit(new NetworkAuditEntry(
                DateTimeOffset.UtcNow,
                featureId,
                capability,
                initialHost,
                initialPort,
                method,
                initialSanitizedPath,
                NetworkAuditDecision.BlockedOfflineMode,
                StatusCode: null,
                BytesSent: 0,
                BytesReceived: 0,
                DurationMs: 0,
                Reason: reason));
            throw new InvalidOperationException(reason);
        }

        // 2. Per-capability opt-in check.
        if (!IsCapabilityAllowed(capability))
        {
            var reason = $"Network capability '{capability}' is disabled in privacy settings.";
            RecordAudit(new NetworkAuditEntry(
                DateTimeOffset.UtcNow,
                featureId,
                capability,
                initialHost,
                initialPort,
                method,
                initialSanitizedPath,
                NetworkAuditDecision.BlockedCapabilityDisabled,
                StatusCode: null,
                BytesSent: 0,
                BytesReceived: 0,
                DurationMs: 0,
                Reason: reason));
            throw new InvalidOperationException(reason);
        }

        // 3. Protocol and host allowlist validation.
        ValidateTargetUri(capability, featureId, method, initialUri, isRedirect: false, previousUri: null);

        // 4. Enforce minimal non-fingerprinting User-Agent.
        ApplyMinimalUserAgent(request);

        var stopwatch = Stopwatch.StartNew();
        var currentRequest = request;
        var ownsCurrentRequest = false;
        var currentUri = initialUri;
        long totalBytesSent = request.Content?.Headers.ContentLength ?? 0;

        try
        {
            for (var redirectCount = 0; ; redirectCount++)
            {
                HttpResponseMessage response;
                try
                {
                    response = await _httpClient.SendAsync(
                        currentRequest,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    stopwatch.Stop();
                    RecordAudit(new NetworkAuditEntry(
                        DateTimeOffset.UtcNow,
                        featureId,
                        capability,
                        NormalizeHost(currentUri),
                        currentUri.Port,
                        currentRequest.Method.Method,
                        SanitizePath(currentUri),
                        NetworkAuditDecision.FailedTransport,
                        StatusCode: null,
                        BytesSent: totalBytesSent,
                        BytesReceived: 0,
                        DurationMs: stopwatch.ElapsedMilliseconds,
                        Reason: ex.GetType().Name));
                    throw;
                }

                if (IsRedirectStatusCode(response.StatusCode) && response.Headers.Location is { } location)
                {
                    if (redirectCount >= MaxRedirects)
                    {
                        var statusCode = (int)response.StatusCode;
                        response.Dispose();
                        stopwatch.Stop();
                        const string reason = "Exceeded maximum redirect limit (3).";
                        RecordAudit(new NetworkAuditEntry(
                            DateTimeOffset.UtcNow,
                            featureId,
                            capability,
                            NormalizeHost(currentUri),
                            currentUri.Port,
                            currentRequest.Method.Method,
                            SanitizePath(currentUri),
                            NetworkAuditDecision.BlockedRedirectOutOfScope,
                            StatusCode: statusCode,
                            BytesSent: totalBytesSent,
                            BytesReceived: 0,
                            DurationMs: stopwatch.ElapsedMilliseconds,
                            Reason: reason));
                        throw new InvalidOperationException(reason);
                    }

                    var nextUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                    var redirectStatus = response.StatusCode;
                    response.Dispose();

                    ValidateTargetUri(capability, featureId, currentRequest.Method.Method, nextUri, isRedirect: true, previousUri: currentUri);

                    var nextRequest = await CreateRedirectRequestAsync(currentRequest, nextUri, redirectStatus, cancellationToken);
                    if (ownsCurrentRequest)
                    {
                        currentRequest.Dispose();
                    }

                    currentRequest = nextRequest;
                    ownsCurrentRequest = true;
                    currentUri = nextUri;
                    totalBytesSent += currentRequest.Content?.Headers.ContentLength ?? 0;
                    continue;
                }

                stopwatch.Stop();
                var bytesReceived = response.Content?.Headers.ContentLength ?? 0;
                RecordAudit(new NetworkAuditEntry(
                    DateTimeOffset.UtcNow,
                    featureId,
                    capability,
                    NormalizeHost(currentUri),
                    currentUri.Port,
                    currentRequest.Method.Method,
                    SanitizePath(currentUri),
                    NetworkAuditDecision.Allowed,
                    StatusCode: (int)response.StatusCode,
                    BytesSent: totalBytesSent,
                    BytesReceived: bytesReceived,
                    DurationMs: stopwatch.ElapsedMilliseconds,
                    Reason: null));

                return response;
            }
        }
        finally
        {
            if (ownsCurrentRequest)
            {
                currentRequest.Dispose();
            }
        }
    }

    private void ValidateTargetUri(
        NetworkCapability capability,
        string featureId,
        string method,
        Uri targetUri,
        bool isRedirect,
        Uri? previousUri)
    {
        var host = NormalizeHost(targetUri);
        var sanitizedPath = SanitizePath(targetUri);

        // Never allow HTTPS -> HTTP downgrade on redirects.
        if (isRedirect &&
            previousUri is not null &&
            string.Equals(previousUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(targetUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            const string reason = "Redirect attempted HTTPS-to-HTTP downgrade.";
            RecordAudit(new NetworkAuditEntry(
                DateTimeOffset.UtcNow,
                featureId,
                capability,
                host,
                targetUri.Port,
                method,
                sanitizedPath,
                NetworkAuditDecision.BlockedRedirectOutOfScope,
                StatusCode: null,
                BytesSent: 0,
                BytesReceived: 0,
                DurationMs: 0,
                Reason: reason));
            throw new InvalidOperationException(reason);
        }

        // Enforce HTTPS for every capability except explicit loopback AI.
        var schemeAllowed = capability == NetworkCapability.LocalAiLoopback
            ? string.Equals(targetUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(targetUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            : string.Equals(targetUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

        if (!schemeAllowed)
        {
            var decision = isRedirect
                ? NetworkAuditDecision.BlockedRedirectOutOfScope
                : NetworkAuditDecision.BlockedInsecureProtocol;
            var reason = $"Insecure or unsupported URI scheme '{targetUri.Scheme}' for capability '{capability}'.";
            RecordAudit(new NetworkAuditEntry(
                DateTimeOffset.UtcNow,
                featureId,
                capability,
                host,
                targetUri.Port,
                method,
                sanitizedPath,
                decision,
                StatusCode: null,
                BytesSent: 0,
                BytesReceived: 0,
                DurationMs: 0,
                Reason: reason));
            throw new InvalidOperationException(reason);
        }

        if (!IsHostAllowedForCapability(capability, featureId, host))
        {
            var decision = isRedirect
                ? NetworkAuditDecision.BlockedRedirectOutOfScope
                : NetworkAuditDecision.BlockedHostNotAllowlisted;
            var reason = $"Host '{host}' is not allowlisted for capability '{capability}'.";
            RecordAudit(new NetworkAuditEntry(
                DateTimeOffset.UtcNow,
                featureId,
                capability,
                host,
                targetUri.Port,
                method,
                sanitizedPath,
                decision,
                StatusCode: null,
                BytesSent: 0,
                BytesReceived: 0,
                DurationMs: 0,
                Reason: reason));
            throw new InvalidOperationException(reason);
        }
    }

    private bool IsHostAllowedForCapability(NetworkCapability capability, string featureId, string normalizedHost)
    {
        var privacy = _settingsStore.Current.Privacy;

        return capability switch
        {
            NetworkCapability.LyricsLookup => IsLyricsHostAllowed(privacy, normalizedHost),
            NetworkCapability.WeatherLookup => WeatherAllowedHosts.Contains(normalizedHost),
            NetworkCapability.CurrencyRates => CurrencyAllowedHosts.Contains(normalizedHost),
            NetworkCapability.ReleaseUpdateCheck => ReleaseUpdateAllowedHosts.Contains(normalizedHost),
            NetworkCapability.ExternalCalendar => false,
            NetworkCapability.LocalAiLoopback => LoopbackAllowedHosts.Contains(normalizedHost),
            NetworkCapability.RemoteAiByok => IsConfiguredHttpsHostMatch(privacy.RemoteAiEndpoint, normalizedHost),
            NetworkCapability.PluginRequest => IsPluginHostAllowed(featureId, normalizedHost),
            _ => false
        };
    }

    private static bool IsLyricsHostAllowed(PrivacyNetworkSettings privacy, string normalizedHost)
    {
        if (string.Equals(normalizedHost, "lrclib.net", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IsConfiguredHttpsHostMatch(privacy.LyricsBaseUrl, normalizedHost);
    }

    private static bool IsConfiguredHttpsHostMatch(string? configuredUrl, string normalizedHost)
    {
        if (string.IsNullOrWhiteSpace(configuredUrl))
        {
            return false;
        }

        if (!Uri.TryCreate(configuredUrl.Trim(), UriKind.Absolute, out var configuredUri))
        {
            return false;
        }

        if (!string.Equals(configuredUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(NormalizeHost(configuredUri), normalizedHost, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsPluginHostAllowed(string featureId, string normalizedHost)
    {
        if (_pluginHostAllowlists.TryGetValue(featureId, out var hosts) && hosts.Contains(normalizedHost))
        {
            return true;
        }

        const string prefix = "plugin:";
        if (featureId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var strippedId = featureId[prefix.Length..];
            if (_pluginHostAllowlists.TryGetValue(strippedId, out var strippedHosts) &&
                strippedHosts.Contains(normalizedHost))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<HttpRequestMessage> CreateRedirectRequestAsync(
        HttpRequestMessage original,
        Uri nextUri,
        HttpStatusCode statusCode,
        CancellationToken cancellationToken)
    {
        var switchToGet =
            statusCode == HttpStatusCode.SeeOther ||
            ((statusCode == HttpStatusCode.MovedPermanently || statusCode == HttpStatusCode.Found) &&
             original.Method == HttpMethod.Post);

        var nextMethod = switchToGet ? HttpMethod.Get : original.Method;
        var clone = new HttpRequestMessage(nextMethod, nextUri)
        {
            Version = original.Version,
            VersionPolicy = original.VersionPolicy
        };

        var sameHost = original.RequestUri is not null &&
                       string.Equals(NormalizeHost(original.RequestUri), NormalizeHost(nextUri), StringComparison.OrdinalIgnoreCase);

        foreach (var header in original.Headers)
        {
            if (string.Equals(header.Key, "User-Agent", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!sameHost &&
                (string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(header.Key, "Cookie", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        ApplyMinimalUserAgent(clone);

        if (!switchToGet && original.Content is not null)
        {
            var payload = await original.Content.ReadAsByteArrayAsync(cancellationToken);
            var copiedContent = new ByteArrayContent(payload);
            foreach (var header in original.Content.Headers)
            {
                copiedContent.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            clone.Content = copiedContent;
        }

        return clone;
    }

    private static HttpClientHandler CreateHardenedHandler()
    {
        return new HttpClientHandler
        {
            SslProtocols = SslProtocols.Tls13 | SslProtocols.Tls12,
            UseCookies = false,
            AllowAutoRedirect = false,
            CheckCertificateRevocationList = true
        };
    }

    private static void ApplyMinimalUserAgent(HttpRequestMessage request)
    {
        request.Headers.Remove("User-Agent");
        request.Headers.TryAddWithoutValidation("User-Agent", MinimalUserAgent);
    }

    private static bool IsRedirectStatusCode(HttpStatusCode statusCode)
    {
        return statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;
    }

    private static string NormalizeHost(Uri uri)
    {
        return uri.DnsSafeHost.Trim('[', ']').ToLowerInvariant();
    }

    private static string SanitizePath(Uri uri)
    {
        // Strip query string and fragment so tokens or personal query parameters never reach audit logs.
        var path = uri.AbsolutePath;
        return string.IsNullOrEmpty(path) ? "/" : path;
    }

    private void RecordAudit(NetworkAuditEntry entry)
    {
        lock (_auditLock)
        {
            while (_auditBuffer.Count >= MaxAuditEntries)
            {
                _auditBuffer.Dequeue();
            }

            _auditBuffer.Enqueue(entry);
        }

        try
        {
            AuditEntryRecorded?.Invoke(this, entry);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Subscriber faulted while handling NetworkAuditEntry event.");
        }
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
