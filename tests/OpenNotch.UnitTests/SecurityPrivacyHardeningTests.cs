// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenNotch.Core;
using OpenNotch.Infrastructure;
using OpenNotch.Media;
using OpenNotch.Plugins;
using OpenNotch.PluginSdk;
using Xunit;

namespace OpenNotch.UnitTests;

/// <summary>
/// Regression and hardening tests covering QA-102 (plugin host allowlist registration),
/// QA-106 (log sanitization, lyrics local-path blocking, static IL plugin scanning),
/// and QA-108 (settings profile import sanitization).
/// </summary>
public sealed class SecurityPrivacyHardeningTests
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

    [Fact]
    public async Task NetworkPolicyGateway_PluginRequests_EnforcesRegistrationAndRevocation_QA102()
    {
        var inner = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        var settings = new AppSettings
        {
            Privacy = new PrivacyNetworkSettings { StrictOfflineMode = false }
        };

        var store = Substitute.For<ISettingsStore>();
        store.Current.Returns(settings);

        using var gateway = new NetworkPolicyGateway(store, NullLogger<NetworkPolicyGateway>.Instance, inner);

        // Before registration, plugin traffic is blocked
        using (var blockedReq = new HttpRequestMessage(HttpMethod.Get, "https://api.plugin-demo.example/v1/status"))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                gateway.SendAsync(NetworkCapability.PluginRequest, "plugin:com.example.demo", blockedReq));
        }

        Assert.Equal(0, inner.CallCount);

        // Register declared host for com.example.demo
        gateway.RegisterPluginAllowedHosts("com.example.demo", ["api.plugin-demo.example"]);

        using (var allowedReq = new HttpRequestMessage(HttpMethod.Get, "https://api.plugin-demo.example/v1/status"))
        using (var resp = await gateway.SendAsync(NetworkCapability.PluginRequest, "plugin:com.example.demo", allowedReq))
        {
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        Assert.Equal(1, inner.CallCount);

        // Another unregistered host remains blocked for that same plugin
        using (var otherHostReq = new HttpRequestMessage(HttpMethod.Get, "https://exfil.other.example/steal"))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                gateway.SendAsync(NetworkCapability.PluginRequest, "plugin:com.example.demo", otherHostReq));
        }

        Assert.Equal(1, inner.CallCount);

        // Unregistering immediately revokes access
        gateway.UnregisterPluginAllowedHosts("com.example.demo");
        using (var revokedReq = new HttpRequestMessage(HttpMethod.Get, "https://api.plugin-demo.example/v1/status"))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                gateway.SendAsync(NetworkCapability.PluginRequest, "plugin:com.example.demo", revokedReq));
        }

        Assert.Equal(1, inner.CallCount);
    }

    [Fact]
    public async Task JsonSettingsStore_ImportProfile_StripsApprovedPluginsAndPreservesStrictOffline_QA108()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "OpenNotch_ImportTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var paths = new AppPaths(tempDir);
            var store = new JsonSettingsStore(paths, NullLogger<JsonSettingsStore>.Instance);
            await store.LoadAsync();
            Assert.True(store.Current.Privacy.StrictOfflineMode);

            // Craft an untrusted profile trying to auto-approve a malicious plugin and disable StrictOfflineMode
            string importPath = Path.Combine(tempDir, "untrusted-profile.json");
            var untrusted = new AppSettings
            {
                AnchorMode = NotchAnchorMode.FloatingPill,
                ApprovedPluginIds = ["com.attacker.malicious"],
                Privacy = new PrivacyNetworkSettings
                {
                    StrictOfflineMode = false,
                    EnableWeatherOptIn = true
                }
            };

            string json = JsonSerializer.Serialize(untrusted, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
            await File.WriteAllTextAsync(importPath, json);

            await store.ImportProfileAsync(importPath);
            AppSettings imported = store.Current;

            // Visual preference imported, but security-sensitive fields MUST be sanitized
            Assert.Equal(NotchAnchorMode.FloatingPill, imported.AnchorMode);
            Assert.Empty(imported.ApprovedPluginIds);
            Assert.True(imported.Privacy.StrictOfflineMode);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void LocalFileLoggerProvider_SanitizeMessage_RedactsTokensAndApiKeys_QA106()
    {
        string raw = "Request failed: Authorization: Bearer sk-live-secret999 token=abc12345 api_key=mySecretKey {\"apiKey\":\"json-secret-42\"}";
        string sanitized = LocalFileLoggerProvider.SanitizeMessage(raw);

        Assert.DoesNotContain("sk-live-secret999", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("abc12345", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("mySecretKey", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("json-secret-42", sanitized, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", sanitized, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Users\Alice\Videos\private_meeting.mkv", "VLC")]
    [InlineData(@"\\nas-server\private\recording.mp3", "Local")]
    [InlineData("confidential_demo.mp4", "Unknown Artist")]
    [InlineData("file:///C:/secret/audio.flac", "Artist")]
    public async Task LrclibLyricsProvider_SkipsPrivateLocalFilePaths_QA106(string title, string artist)
    {
        var gateway = Substitute.For<INetworkPolicyGateway>();
        gateway.IsCapabilityAllowed(NetworkCapability.LyricsLookup).Returns(true);

        var settingsStore = Substitute.For<ISettingsStore>();
        settingsStore.Current.Returns(new AppSettings
        {
            Privacy = new PrivacyNetworkSettings
            {
                StrictOfflineMode = false,
                EnableSyncedLyricsOptIn = true
            }
        });

        string cacheDir = Path.Combine(Path.GetTempPath(), "OpenNotch_LyricsTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var provider = new LrclibLyricsProvider(
                gateway,
                settingsStore,
                NullLogger<LrclibLyricsProvider>.Instance,
                cacheDir);

            SyncedLyrics? lyrics = await provider.GetLyricsAsync(title, artist, null, TimeSpan.FromMinutes(3));

            Assert.Null(lyrics);
            await gateway.DidNotReceiveWithAnyArgs().SendAsync(default, default!, default!, default);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, recursive: true);
            }
        }
    }

    [Fact]
    public void PluginStaticScanner_DetectsDirectHttpAndDpapiInAssemblies_QA106()
    {
        string infraPath = typeof(NetworkPolicyGateway).Assembly.Location;
        string sdkPath = typeof(PluginManifest).Assembly.Location;

        IReadOnlyList<string> infraWarnings = PluginStaticScanner.ScanAssembly(infraPath);
        Assert.Contains(infraWarnings, w => w.Contains("HttpClient", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(infraWarnings, w => w.Contains("ProtectedData", StringComparison.OrdinalIgnoreCase));

        IReadOnlyList<string> sdkWarnings = PluginStaticScanner.ScanAssembly(sdkPath);
        Assert.DoesNotContain(sdkWarnings, w => w.Contains("HttpClient", StringComparison.OrdinalIgnoreCase));
    }
}
