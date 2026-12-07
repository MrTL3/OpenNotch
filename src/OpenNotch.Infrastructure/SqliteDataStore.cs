// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace OpenNotch.Infrastructure;

/// <summary>
/// Contract for local SQLite persistence (WAL mode) shared across productivity, media, clipboard, and shelf modules.
/// </summary>
public interface ISqliteDataStore : IAsyncDisposable
{
    string DatabasePath { get; }
    string ConnectionString { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);
    SqliteConnection CreateConnection();
    Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
    Task ClearAllLocalDataAsync(CancellationToken cancellationToken = default);
    Task<string?> GetMetaAsync(string key, CancellationToken cancellationToken = default);
    Task SetMetaAsync(string key, string value, CancellationToken cancellationToken = default);
}

/// <summary>
/// Local SQLite database store backed by Microsoft.Data.Sqlite.Core + SQLitePCLRaw (e_sqlite3) in WAL mode.
/// </summary>
public sealed class SqliteDataStore : ISqliteDataStore
{
    private const string SchemaVersion = "1";

    private static readonly Lock SqliteInitLock = new();
    private static bool s_sqliteInitialized;

    private static readonly string[] AllTables =
    [
        "tasks",
        "notes",
        "lyrics_cache",
        "weather_cache",
        "currency_cache",
        "hydration_log",
        "pomodoro_log",
        "clipboard_items",
        "shelf_items",
        "kv_meta"
    ];

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS tasks (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            is_completed INTEGER NOT NULL DEFAULT 0,
            priority INTEGER NOT NULL DEFAULT 1,
            due_date TEXT NULL,
            created_utc TEXT NOT NULL,
            completed_utc TEXT NULL
        );

        CREATE INDEX IF NOT EXISTS idx_tasks_due_date ON tasks(due_date);

        CREATE TABLE IF NOT EXISTS notes (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            markdown_content TEXT NOT NULL,
            is_pinned INTEGER NOT NULL DEFAULT 0,
            updated_utc TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS idx_notes_updated_utc ON notes(updated_utc DESC);

        CREATE TABLE IF NOT EXISTS lyrics_cache (
            track_key TEXT PRIMARY KEY,
            source TEXT NOT NULL,
            lines_json TEXT NOT NULL,
            plain_text_fallback TEXT NULL,
            cached_utc TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS weather_cache (
            cache_key TEXT PRIMARY KEY,
            location_label TEXT NOT NULL,
            temperature_celsius REAL NOT NULL,
            feels_like_celsius REAL NOT NULL,
            weather_code INTEGER NOT NULL,
            condition_summary TEXT NOT NULL,
            wind_speed_kmh REAL NOT NULL,
            fetched_utc TEXT NOT NULL,
            attribution TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS currency_cache (
            base_currency TEXT PRIMARY KEY,
            rates_json TEXT NOT NULL,
            updated_utc TEXT NOT NULL,
            source TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS hydration_log (
            day_iso TEXT PRIMARY KEY,
            cups_count INTEGER NOT NULL DEFAULT 0,
            daily_goal INTEGER NOT NULL DEFAULT 8,
            updated_utc TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS pomodoro_log (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            day_iso TEXT NOT NULL,
            phase TEXT NOT NULL,
            duration_seconds INTEGER NOT NULL,
            completed_utc TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS idx_pomodoro_log_day ON pomodoro_log(day_iso);

        CREATE TABLE IF NOT EXISTS clipboard_items (
            id TEXT PRIMARY KEY,
            category TEXT NOT NULL,
            preview_text TEXT NOT NULL,
            full_text TEXT NULL,
            image_blob BLOB NULL,
            image_width INTEGER NULL,
            image_height INTEGER NULL,
            file_paths_json TEXT NULL,
            source_process_name TEXT NULL,
            captured_utc TEXT NOT NULL,
            is_pinned INTEGER NOT NULL DEFAULT 0
        );

        CREATE INDEX IF NOT EXISTS idx_clipboard_items_captured ON clipboard_items(captured_utc DESC);

        CREATE TABLE IF NOT EXISTS shelf_items (
            id TEXT PRIMARY KEY,
            display_name TEXT NOT NULL,
            file_path TEXT NOT NULL,
            extension TEXT NOT NULL,
            size_bytes INTEGER NOT NULL,
            storage_mode TEXT NOT NULL,
            added_utc TEXT NOT NULL,
            expires_utc TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS kv_meta (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL,
            updated_utc TEXT NOT NULL
        );
        """;

    private readonly AppPaths _paths;
    private readonly ILogger<SqliteDataStore>? _logger;
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private bool _initialized;

    public SqliteDataStore(AppPaths paths, ILogger<SqliteDataStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        EnsureSqliteProviderInitialized();

        _paths = paths;
        _logger = logger;
        DatabasePath = paths.DatabaseFilePath;

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        };
        ConnectionString = builder.ToString();
    }

    public string DatabasePath { get; }
    public string ConnectionString { get; }

    public SqliteConnection CreateConnection()
    {
        EnsureSqliteProviderInitialized();
        return new SqliteConnection(ConnectionString);
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken);
        }

        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var pragmaCmd = connection.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
            await pragmaCmd.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken);
        try
        {
            if (_initialized)
            {
                return;
            }

            _paths.EnsureDirectoriesExist();

            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);

            await using (var walCmd = connection.CreateCommand())
            {
                walCmd.CommandText = """
                    PRAGMA journal_mode=WAL;
                    PRAGMA synchronous=NORMAL;
                    PRAGMA foreign_keys=ON;
                    PRAGMA busy_timeout=5000;
                    """;
                await walCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var schemaCmd = connection.CreateCommand())
            {
                schemaCmd.CommandText = SchemaSql;
                await schemaCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await UpsertMetaCoreAsync(connection, "schema_version", SchemaVersion, cancellationToken);
            _initialized = true;
            if (_logger?.IsEnabled(LogLevel.Information) == true)
            {
                _logger.LogInformation("Initialized SQLite data store in WAL mode at {DatabasePath}.", DatabasePath);
            }
        }
        finally
        {
            _initGate.Release();
        }
    }

    public async Task ClearAllLocalDataAsync(CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using (var tx = await connection.BeginTransactionAsync(cancellationToken))
        {
            foreach (var table in AllTables)
            {
                await using var deleteCmd = connection.CreateCommand();
                deleteCmd.Transaction = (SqliteTransaction)tx;
                deleteCmd.CommandText = $"DELETE FROM {table};";
                await deleteCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var metaCmd = connection.CreateCommand())
            {
                metaCmd.Transaction = (SqliteTransaction)tx;
                metaCmd.CommandText = """
                    INSERT INTO kv_meta (key, value, updated_utc)
                    VALUES ($key, $value, $updatedUtc)
                    ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_utc = excluded.updated_utc;
                    """;
                metaCmd.Parameters.AddWithValue("$key", "schema_version");
                metaCmd.Parameters.AddWithValue("$value", SchemaVersion);
                metaCmd.Parameters.AddWithValue("$updatedUtc", DateTimeOffset.UtcNow.ToString("O"));
                await metaCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);
        }

        await using var compactCmd = connection.CreateCommand();
        compactCmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE); VACUUM;";
        await compactCmd.ExecuteNonQueryAsync(cancellationToken);

        if (_logger?.IsEnabled(LogLevel.Information) == true)
        {
            _logger.LogInformation("Cleared all local SQLite data tables and compacted {DatabasePath}.", DatabasePath);
        }
    }

    public async Task<string?> GetMetaAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM kv_meta WHERE key = $key LIMIT 1;";
        cmd.Parameters.AddWithValue("$key", key);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is DBNull or null ? null : Convert.ToString(result, CultureInfo.InvariantCulture);
    }

    public async Task SetMetaAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await UpsertMetaCoreAsync(connection, key, value, cancellationToken);
    }

    private static async Task UpsertMetaCoreAsync(
        SqliteConnection connection,
        string key,
        string value,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO kv_meta (key, value, updated_utc)
            VALUES ($key, $value, $updatedUtc)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_utc = excluded.updated_utc;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        cmd.Parameters.AddWithValue("$updatedUtc", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void EnsureSqliteProviderInitialized()
    {
        if (s_sqliteInitialized)
        {
            return;
        }

        lock (SqliteInitLock)
        {
            if (s_sqliteInitialized)
            {
                return;
            }

            SQLitePCL.Batteries_V2.Init();
            s_sqliteInitialized = true;
        }
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            using var connection = new SqliteConnection(ConnectionString);
            SqliteConnection.ClearPool(connection);
        }
        catch
        {
            // Ignore pool cleanup errors during shutdown.
        }

        _initGate.Dispose();
        return ValueTask.CompletedTask;
    }
}
