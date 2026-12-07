// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Media;

/// <summary>
/// Opt-in LRCLIB synced lyrics provider routed strictly through <see cref="INetworkPolicyGateway"/>,
/// with local file-path privacy redaction and two-tier (RAM + local JSON) caching.
/// </summary>
public sealed partial class LrclibLyricsProvider : ILyricsProvider
{
    private const string DefaultBaseUrl = "https://lrclib.net";
    private const int MaxMemoryCacheEntries = 256;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private static readonly HashSet<string> LocalMediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v",
        ".mp3", ".flac", ".wav", ".m4a", ".ogg", ".aac", ".opus", ".wma"
    };

    private readonly INetworkPolicyGateway _networkGateway;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<LrclibLyricsProvider> _logger;
    private readonly string _cacheDirectory;
    private readonly ConcurrentDictionary<string, CacheEntry> _memoryCache = new(StringComparer.Ordinal);

    public LrclibLyricsProvider(
        INetworkPolicyGateway networkGateway,
        ISettingsStore settingsStore,
        ILogger<LrclibLyricsProvider> logger,
        string? cacheDirectory = null)
    {
        _networkGateway = networkGateway ?? throw new ArgumentNullException(nameof(networkGateway));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _cacheDirectory = string.IsNullOrWhiteSpace(cacheDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch", "lyrics_cache")
            : cacheDirectory;
    }

    public async Task<SyncedLyrics?> GetLyricsAsync(
        string title,
        string artist,
        string? album,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        // Privacy filter: never transmit local file paths, UNC paths, or local video/audio file paths
        if (IsPrivateOrLocalPath(title) || IsPrivateOrLocalPath(artist) || IsPrivateOrLocalPath(album))
        {
            _logger.LogDebug("Skipping lyrics lookup because media metadata resembles a local file path.");
            return null;
        }

        var cleanTitle = SanitizeMetadata(title);
        var cleanArtist = SanitizeArtist(artist);
        var cleanAlbum = string.IsNullOrWhiteSpace(album) ? null : SanitizeMetadata(album);

        if (string.IsNullOrWhiteSpace(cleanTitle) || string.IsNullOrWhiteSpace(cleanArtist))
        {
            return null;
        }

        var durationSeconds = duration > TimeSpan.Zero ? (int)Math.Round(duration.TotalSeconds) : 0;
        var trackKey = BuildTrackKey(cleanArtist, cleanTitle, durationSeconds);

        if (_memoryCache.TryGetValue(trackKey, out var cached))
        {
            return cached.Lyrics;
        }

        var diskCached = await TryReadDiskCacheAsync(trackKey, cancellationToken);
        if (diskCached is not null)
        {
            StoreInMemoryCache(trackKey, diskCached.Lyrics);
            return diskCached.Lyrics;
        }

        var privacySettings = _settingsStore.Current.Privacy;
        if (!privacySettings.EnableSyncedLyricsOptIn ||
            !_networkGateway.IsCapabilityAllowed(NetworkCapability.LyricsLookup))
        {
            return null;
        }

        var baseUrl = string.IsNullOrWhiteSpace(privacySettings.LyricsBaseUrl)
            ? DefaultBaseUrl
            : privacySettings.LyricsBaseUrl.Trim().TrimEnd('/');

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps)
        {
            _logger.LogWarning("Rejected invalid or non-HTTPS LyricsBaseUrl: {BaseUrl}", baseUrl);
            return null;
        }

        var query = new StringBuilder();
        query.Append("track_name=").Append(Uri.EscapeDataString(cleanTitle));
        query.Append("&artist_name=").Append(Uri.EscapeDataString(cleanArtist));
        if (!string.IsNullOrWhiteSpace(cleanAlbum))
        {
            query.Append("&album_name=").Append(Uri.EscapeDataString(cleanAlbum));
        }

        if (durationSeconds > 0)
        {
            query.Append("&duration=").Append(durationSeconds.ToString(CultureInfo.InvariantCulture));
        }

        var requestUri = new Uri($"{baseUrl}/api/get?{query}");
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("OpenNotch/0.1 (https://github.com/opennotch)");

        try
        {
            using var response = await _networkGateway.SendAsync(
                NetworkCapability.LyricsLookup,
                "media.lyrics",
                request,
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                StoreInMemoryCache(trackKey, null);
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogDebug("LRCLIB returned HTTP {StatusCode} for track key {TrackKey}.", (int)response.StatusCode, trackKey);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<LrclibResponseDto>(stream, JsonOptions, cancellationToken);
            if (payload is null)
            {
                return null;
            }

            var parsedLines = LrcParser.Parse(payload.SyncedLyrics);
            var plainFallback = string.IsNullOrWhiteSpace(payload.PlainLyrics) ? null : payload.PlainLyrics.Trim();

            if (parsedLines.Count == 0 && plainFallback is null)
            {
                StoreInMemoryCache(trackKey, null);
                return null;
            }

            var lyrics = new SyncedLyrics(
                TrackKey: trackKey,
                Source: "LRCLIB",
                Lines: parsedLines,
                PlainTextFallback: plainFallback);

            StoreInMemoryCache(trackKey, lyrics);
            await TryWriteDiskCacheAsync(trackKey, lyrics, cancellationToken);
            return lyrics;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Lyrics lookup failed for track key {TrackKey}.", trackKey);
            return null;
        }
    }

    internal static bool IsPrivateOrLocalPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();

        // Drive letter paths (C:\..., D:/...), UNC paths (\\server\...), file URIs
        if (DrivePathRegex().IsMatch(trimmed) ||
            trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var hasFolderSeparator = trimmed.Contains('\\') || trimmed.Contains('/');
        var hasExtension = HasLocalMediaExtension(trimmed);

        // Reject any local media file extension with folder separators, or raw local media filename
        if (hasExtension)
        {
            return true;
        }

        if (hasFolderSeparator && (trimmed.Contains("..", StringComparison.Ordinal) || trimmed.StartsWith('/')))
        {
            return true;
        }

        return false;
    }

    private static bool HasLocalMediaExtension(string value)
    {
        var lastDot = value.LastIndexOf('.');
        if (lastDot < 0 || lastDot >= value.Length - 1)
        {
            return false;
        }

        var ext = value[lastDot..];
        // Strip trailing query/fragment or brackets if any
        var spaceIdx = ext.IndexOfAny([' ', '?', '#', ')', ']']);
        if (spaceIdx > 0)
        {
            ext = ext[..spaceIdx];
        }

        return LocalMediaExtensions.Contains(ext);
    }

    private static string SanitizeMetadata(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (!char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }

        var cleaned = NoiseSuffixRegex().Replace(sb.ToString(), string.Empty);
        cleaned = MultiWhitespaceRegex().Replace(cleaned, " ").Trim();
        return cleaned;
    }

    private static string SanitizeArtist(string? artist)
    {
        if (string.IsNullOrWhiteSpace(artist))
        {
            return string.Empty;
        }

        var cleaned = SanitizeMetadata(artist);
        if (cleaned.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^8].Trim();
        }

        return cleaned;
    }

    private static string BuildTrackKey(string artist, string title, int durationSeconds)
    {
        var bucket = durationSeconds > 0 ? durationSeconds : 0;
        return $"{artist.ToLowerInvariant()}|{title.ToLowerInvariant()}|{bucket}";
    }

    private string GetCacheFilePath(string trackKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trackKey))).ToLowerInvariant();
        return Path.Combine(_cacheDirectory, $"{hash}.json");
    }

    private void StoreInMemoryCache(string trackKey, SyncedLyrics? lyrics)
    {
        if (_memoryCache.Count >= MaxMemoryCacheEntries)
        {
            _memoryCache.Clear();
        }

        _memoryCache[trackKey] = new CacheEntry(lyrics);
    }

    private async Task<CacheEntry?> TryReadDiskCacheAsync(string trackKey, CancellationToken cancellationToken)
    {
        try
        {
            var path = GetCacheFilePath(trackKey);
            if (!File.Exists(path))
            {
                return null;
            }

            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var dto = await JsonSerializer.DeserializeAsync<DiskCacheDto>(stream, JsonOptions, cancellationToken);
            if (dto is null)
            {
                return null;
            }

            var lines = dto.Lines?.Select(l => new LyricLine(TimeSpan.FromMilliseconds(l.TimestampMs), l.Text)).ToList()
                ?? [];

            var lyrics = new SyncedLyrics(
                TrackKey: dto.TrackKey ?? trackKey,
                Source: dto.Source ?? "LRCLIB (Cache)",
                Lines: lines,
                PlainTextFallback: dto.PlainTextFallback);

            return new CacheEntry(lyrics);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to read lyrics disk cache for {TrackKey}.", trackKey);
            return null;
        }
    }

    private async Task TryWriteDiskCacheAsync(string trackKey, SyncedLyrics lyrics, CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(_cacheDirectory);
            var targetPath = GetCacheFilePath(trackKey);
            var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";

            var dto = new DiskCacheDto(
                lyrics.TrackKey,
                lyrics.Source,
                lyrics.PlainTextFallback,
                lyrics.Lines.Select(l => new DiskLyricLineDto(l.Timestamp.TotalMilliseconds, l.Text)).ToList(),
                DateTimeOffset.UtcNow);

            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, dto, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to write lyrics disk cache for {TrackKey}.", trackKey);
        }
    }

    [GeneratedRegex(@"^[a-zA-Z]:[\\/]", RegexOptions.Compiled)]
    private static partial Regex DrivePathRegex();

    [GeneratedRegex(@"\s*[\(\[](?:official\s+(?:music\s+)?(?:video|audio|lyric\s+video|visualizer)|lyrics?|hd|4k|remastered\s*\d*)[\)\]]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex NoiseSuffixRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();

    private sealed record CacheEntry(SyncedLyrics? Lyrics);

    private sealed record LrclibResponseDto(
        string? TrackName,
        string? ArtistName,
        string? AlbumName,
        double? Duration,
        bool? Instrumental,
        string? PlainLyrics,
        string? SyncedLyrics);

    private sealed record DiskLyricLineDto(double TimestampMs, string Text);

    private sealed record DiskCacheDto(
        string? TrackKey,
        string? Source,
        string? PlainTextFallback,
        List<DiskLyricLineDto>? Lines,
        DateTimeOffset CachedUtc);
}
