// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using OpenNotch.Core;
using OpenNotch.Infrastructure;
using OpenNotch.Plugins;
using Xunit;

namespace OpenNotch.IntegrationTests;

public sealed class InfrastructureAndSecurityIntegrationTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "OpenNotch_IntTests_" + Guid.NewGuid().ToString("N"));

    public InfrastructureAndSecurityIntegrationTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public async Task JsonSettingsStore_AtomicWriteAndCorruptRecovery_ContainsZeroSecrets_V04()
    {
        var paths = new AppPaths(_tempRoot);
        var store = new JsonSettingsStore(paths, NullLogger<JsonSettingsStore>.Instance);
        await store.LoadAsync();

        await store.UpdateAsync(s => s with { ProfileName = "WorkProfile", HoverDwellMs = 300 });
        Assert.True(File.Exists(paths.SettingsFilePath));
        string rawJson = await File.ReadAllTextAsync(paths.SettingsFilePath);
        Assert.Contains("WorkProfile", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("apiKey", rawJson, StringComparison.OrdinalIgnoreCase);

        // Simulate corruption and verify recovery creates backup and falls back to defaults
        await File.WriteAllTextAsync(paths.SettingsFilePath, "{ CORRUPT JSON !!!");
        var store2 = new JsonSettingsStore(paths, NullLogger<JsonSettingsStore>.Instance);
        await store2.LoadAsync();
        Assert.Equal("Default", store2.Current.ProfileName);
        Assert.NotEmpty(Directory.GetFiles(_tempRoot, "settings.json.corrupt.*.bak"));
    }

    [Fact]
    public async Task SqliteDataStore_InitializesWalModeAndAllTables()
    {
        var paths = new AppPaths(_tempRoot);
        var db = new SqliteDataStore(paths, NullLogger<SqliteDataStore>.Instance);
        await db.InitializeAsync();

        await using var conn = await db.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        string? mode = (await cmd.ExecuteScalarAsync())?.ToString();
        Assert.Equal("wal", mode, StringComparer.OrdinalIgnoreCase);

        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('tasks','notes','lyrics_cache','weather_cache','currency_cache','hydration_log','pomodoro_log','clipboard_items','shelf_items','kv_meta');";
        long tableCount = Convert.ToInt64(await cmd.ExecuteScalarAsync());
        Assert.Equal(10, tableCount);
    }

    [Fact]
    public async Task DpapiSecretStore_EncryptsOnDiskAndDecryptsRoundtrip_V04()
    {
        var paths = new AppPaths(_tempRoot);
        var secretStore = new DpapiSecretStore(paths, NullLogger<DpapiSecretStore>.Instance);

        const string secret = "sk-opennotch-super-secret-test-key-987654";
        await secretStore.SaveSecretAsync("ai.remote.apikey", secret);

        Assert.True(File.Exists(paths.SecretsFilePath));
        string diskContents = await File.ReadAllTextAsync(paths.SecretsFilePath);
        Assert.DoesNotContain(secret, diskContents, StringComparison.Ordinal);

        string? decrypted = await secretStore.ReadSecretAsync("ai.remote.apikey");
        Assert.Equal(secret, decrypted);

        await secretStore.DeleteSecretAsync("ai.remote.apikey");
        Assert.Null(await secretStore.ReadSecretAsync("ai.remote.apikey"));
    }

    [Fact]
    public async Task EventBus_IsolatesFaultingSubscriber()
    {
        var bus = new InProcessEventBus(NullLogger<InProcessEventBus>.Instance);
        bool healthyCalled = false;

        using var s1 = bus.Subscribe<LocalCliNotifyEvent>((_, _) => throw new InvalidOperationException("Boom"));
        using var s2 = bus.Subscribe<LocalCliNotifyEvent>((ev, _) =>
        {
            healthyCalled = ev.Title == "Hello";
            return ValueTask.CompletedTask;
        });

        await bus.PublishAsync(new LocalCliNotifyEvent("Hello", "World"));
        Assert.True(healthyCalled);
    }

    [Fact]
    public async Task NamedPipeIpcServer_ReceivesLocalNotifyCommandOverCurrentUserPipe()
    {
        var bus = new InProcessEventBus(NullLogger<InProcessEventBus>.Instance);
        var tcs = new TaskCompletionSource<LocalCliNotifyEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sub = bus.Subscribe<LocalCliNotifyEvent>((ev, _) =>
        {
            tcs.TrySetResult(ev);
            return ValueTask.CompletedTask;
        });

        string pipeName = "OpenNotch.IPC.Test." + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeIpcServer(bus, settingsStore: null, logger: NullLogger<NamedPipeIpcServer>.Instance, pipeNameOverride: pipeName);
        await server.StartAsync();

        string? pingReply = await NamedPipeIpcServer.SendCommandAsync("""{"cmd":"ping"}""", pipeName);
        Assert.NotNull(pingReply);
        Assert.Contains("pong", pingReply, StringComparison.OrdinalIgnoreCase);

        string? notifyReply = await NamedPipeIpcServer.SendNotifyAsync("Build OK", "All tests green", 2000, pipeName);
        Assert.NotNull(notifyReply);

        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Build OK", received.Title);
        Assert.Equal("All tests green", received.Body);
    }

    [Fact]
    public async Task PluginManager_VerifiesSha256ChecksumsAccurately()
    {
        var paths = new AppPaths(_tempRoot);
        var settings = new JsonSettingsStore(paths, NullLogger<JsonSettingsStore>.Instance);
        var bus = new InProcessEventBus(NullLogger<InProcessEventBus>.Instance);
        using var net = new NetworkPolicyGateway(settings, NullLogger<NetworkPolicyGateway>.Instance);
        await using var mgr = new PluginManager(settings, bus, net, NullLoggerFactory.Instance);

        string dummyPkg = Path.Combine(_tempRoot, "sample.onplugin");
        byte[] payload = "open-notch-plugin-bytes"u8.ToArray();
        await File.WriteAllBytesAsync(dummyPkg, payload);
        string realSha = Convert.ToHexString(SHA256.HashData(payload));

        Assert.True(await mgr.VerifyPackageChecksumAsync(dummyPkg, realSha));
        Assert.False(await mgr.VerifyPackageChecksumAsync(dummyPkg, new string('0', 64)));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }
}
