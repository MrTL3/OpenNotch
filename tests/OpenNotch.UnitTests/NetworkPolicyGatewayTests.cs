// SPDX-License-Identifier: MPL-2.0
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenNotch.Core;
using OpenNotch.Infrastructure;
using OpenNotch.PluginSdk;
using Xunit;

namespace OpenNotch.UnitTests;

public sealed class NetworkPolicyGatewayTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(request));
        }
    }

    private static ISettingsStore CreateMockSettings(AppSettings settings)
    {
        var store = Substitute.For<ISettingsStore>();
        store.Current.Returns(settings);
        return store;
    }

    [Fact]
    public async Task StrictOfflineMode_Default_BlocksAllOutboundRequests_V01()
    {
        var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var gateway = new NetworkPolicyGateway(
            CreateMockSettings(new AppSettings()),
            NullLogger<NetworkPolicyGateway>.Instance,
            inner);

        Assert.True(gateway.IsOfflineModeEnabled);
        Assert.False(gateway.IsCapabilityAllowed(NetworkCapability.LyricsLookup));

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://lrclib.net/api/get?track_name=test&secret=123");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.SendAsync(NetworkCapability.LyricsLookup, "media.lyrics", req));

        Assert.Equal(0, inner.CallCount);
        var log = gateway.GetAuditLogSnapshot();
        Assert.Single(log);
        Assert.Equal(NetworkAuditDecision.BlockedOfflineMode, log[0].Decision);
        // Query string must be sanitized out of transparency log
        Assert.DoesNotContain("secret=123", log[0].SanitizedPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AllowlistAndProtocolEnforcement_AllowsOnlyConfiguredHostAndHttps()
    {
        var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        var settings = new AppSettings
        {
            Privacy = new PrivacyNetworkSettings
            {
                StrictOfflineMode = false,
                EnableWeatherOptIn = true,
                EnableLocalAiOptIn = true
            }
        };

        using var gateway = new NetworkPolicyGateway(
            CreateMockSettings(settings),
            NullLogger<NetworkPolicyGateway>.Instance,
            inner);

        // Allowed HTTPS Open-Meteo
        using var okReq = new HttpRequestMessage(HttpMethod.Get, "https://api.open-meteo.com/v1/forecast?latitude=40.42&longitude=-3.70");
        using var resp = await gateway.SendAsync(NetworkCapability.WeatherLookup, "weather", okReq);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(1, inner.CallCount);

        // Blocked non-allowlisted host
        using var evilReq = new HttpRequestMessage(HttpMethod.Get, "https://evil.example.com/exfil");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.SendAsync(NetworkCapability.WeatherLookup, "weather", evilReq));
        Assert.Equal(1, inner.CallCount);

        // Allowed HTTP loopback ONLY for LocalAiLoopback
        using var ollamaReq = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:11434/api/generate");
        using var aiResp = await gateway.SendAsync(NetworkCapability.LocalAiLoopback, "ai.local", ollamaReq);
        Assert.Equal(HttpStatusCode.OK, aiResp.StatusCode);
        Assert.Equal(2, inner.CallCount);

        // Blocked HTTP non-loopback
        using var httpReq = new HttpRequestMessage(HttpMethod.Get, "http://api.open-meteo.com/v1/forecast");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.SendAsync(NetworkCapability.WeatherLookup, "weather", httpReq));
        Assert.Equal(2, inner.CallCount);
    }

    [Fact]
    public async Task RedirectOutOfAllowlist_IsBlocked()
    {
        var inner = new StubHandler(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Found);
            r.Headers.Location = new Uri("https://attacker.example.org/payload");
            return r;
        });

        var settings = new AppSettings
        {
            Privacy = new PrivacyNetworkSettings { StrictOfflineMode = false, EnableWeatherOptIn = true }
        };

        using var gateway = new NetworkPolicyGateway(
            CreateMockSettings(settings),
            NullLogger<NetworkPolicyGateway>.Instance,
            inner);

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.open-meteo.com/v1/forecast");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.SendAsync(NetworkCapability.WeatherLookup, "weather", req));

        var log = gateway.GetAuditLogSnapshot();
        Assert.Contains(log, e => e.Decision == NetworkAuditDecision.BlockedRedirectOutOfScope);
    }
}
