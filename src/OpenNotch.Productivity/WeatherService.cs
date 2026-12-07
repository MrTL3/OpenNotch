// SPDX-License-Identifier: MPL-2.0
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Opt-in weather provider using Open-Meteo via <see cref="INetworkPolicyGateway"/>,
/// rounding coordinates strictly to 2 decimal places for location privacy,
/// caching responses for 30 minutes, and mapping WMO weather codes to Spanish descriptions.
/// </summary>
public sealed class WeatherService : IWeatherService
{
    public const string OpenMeteoAttribution = "Open-Meteo (CC-BY 4.0)";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly INetworkPolicyGateway _networkGateway;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<WeatherService> _logger;
    private readonly IEventBus? _eventBus;
    private readonly Lock _gate = new();

    private WeatherSnapshot? _lastSnapshot;
    private string? _lastCacheKey;
    private string? _lastGeocodedCity;
    private (double Lat, double Lon, string DisplayName)? _lastGeocodedCoords;

    public WeatherService(
        INetworkPolicyGateway networkGateway,
        ISettingsStore settingsStore,
        ILogger<WeatherService> logger,
        IEventBus? eventBus = null)
    {
        _networkGateway = networkGateway ?? throw new ArgumentNullException(nameof(networkGateway));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _eventBus = eventBus;
    }

    public WeatherSnapshot? LastSnapshot
    {
        get
        {
            lock (_gate)
            {
                return _lastSnapshot;
            }
        }
    }

    public async Task<WeatherSnapshot?> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var privacy = _settingsStore.Current.Privacy;
        if (!privacy.EnableWeatherOptIn ||
            !_networkGateway.IsCapabilityAllowed(NetworkCapability.WeatherLookup))
        {
            return LastSnapshot;
        }

        double rawLat;
        double rawLon;
        string? resolvedCityLabel = string.IsNullOrWhiteSpace(privacy.WeatherCity) ? null : privacy.WeatherCity.Trim();

        if (privacy.WeatherLatitude is { } configuredLat && privacy.WeatherLongitude is { } configuredLon)
        {
            rawLat = configuredLat;
            rawLon = configuredLon;
        }
        else if (!string.IsNullOrWhiteSpace(resolvedCityLabel))
        {
            var geocoded = await ResolveCityCoordinatesAsync(resolvedCityLabel, cancellationToken);
            if (geocoded is null)
            {
                return null;
            }

            rawLat = geocoded.Value.Lat;
            rawLon = geocoded.Value.Lon;
            resolvedCityLabel = geocoded.Value.DisplayName;
        }
        else
        {
            return null;
        }

        // Strict privacy invariant: always round coordinates to 2 decimal places (~1.1 km granularity)
        var roundedLat = Math.Round(Math.Clamp(rawLat, -90.0, 90.0), 2, MidpointRounding.AwayFromZero);
        var roundedLon = Math.Round(Math.Clamp(rawLon, -180.0, 180.0), 2, MidpointRounding.AwayFromZero);
        var latStr = roundedLat.ToString("F2", CultureInfo.InvariantCulture);
        var lonStr = roundedLon.ToString("F2", CultureInfo.InvariantCulture);
        var cacheKey = $"{latStr},{lonStr}";

        lock (_gate)
        {
            if (_lastSnapshot is not null &&
                string.Equals(_lastCacheKey, cacheKey, StringComparison.Ordinal) &&
                DateTimeOffset.UtcNow - _lastSnapshot.FetchedUtc < CacheDuration)
            {
                return _lastSnapshot;
            }
        }

        var uri = new Uri(
            $"https://api.open-meteo.com/v1/forecast?latitude={latStr}&longitude={lonStr}&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _networkGateway.SendAsync(
                NetworkCapability.WeatherLookup,
                "productivity.weather",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogDebug("Open-Meteo returned HTTP {StatusCode}.", (int)response.StatusCode);
                return LastSnapshot;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<OpenMeteoResponseDto>(stream, JsonOptions, cancellationToken);
            if (payload?.Current is null)
            {
                return LastSnapshot;
            }

            var locationLabel = string.IsNullOrWhiteSpace(resolvedCityLabel)
                ? $"{latStr}, {lonStr}"
                : resolvedCityLabel;

            var snapshot = new WeatherSnapshot(
                LocationLabel: locationLabel,
                TemperatureCelsius: payload.Current.Temperature2m,
                FeelsLikeCelsius: payload.Current.ApparentTemperature,
                WeatherCode: payload.Current.WeatherCode,
                ConditionSummary: MapWmoCodeToSpanish(payload.Current.WeatherCode),
                WindSpeedKmh: payload.Current.WindSpeed10m,
                FetchedUtc: DateTimeOffset.UtcNow,
                Attribution: OpenMeteoAttribution);

            lock (_gate)
            {
                _lastSnapshot = snapshot;
                _lastCacheKey = cacheKey;
            }

            if (_eventBus is not null)
            {
                try
                {
                    await _eventBus.PublishAsync(new WeatherUpdatedEvent(snapshot), cancellationToken);
                }
                catch
                {
                    // Best-effort event notification
                }
            }

            return snapshot;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Weather refresh failed.");
            return LastSnapshot;
        }
    }

    private async Task<(double Lat, double Lon, string DisplayName)?> ResolveCityCoordinatesAsync(
        string city,
        CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_lastGeocodedCoords.HasValue &&
                string.Equals(_lastGeocodedCity, city, StringComparison.OrdinalIgnoreCase))
            {
                return _lastGeocodedCoords.Value;
            }
        }

        var encodedCity = Uri.EscapeDataString(city);
        var geoUri = new Uri($"https://geocoding-api.open-meteo.com/v1/search?name={encodedCity}&count=1&language=es&format=json");
        using var request = new HttpRequestMessage(HttpMethod.Get, geoUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _networkGateway.SendAsync(
                NetworkCapability.WeatherLookup,
                "productivity.weather",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<OpenMeteoGeocodingResponseDto>(stream, JsonOptions, cancellationToken);
            var first = payload?.Results?.FirstOrDefault();
            if (first is null)
            {
                return null;
            }

            string display = string.IsNullOrWhiteSpace(first.CountryCode)
                ? first.Name
                : $"{first.Name}, {first.CountryCode}";

            var resolved = (first.Latitude, first.Longitude, display);
            lock (_gate)
            {
                _lastGeocodedCity = city;
                _lastGeocodedCoords = resolved;
            }

            return resolved;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Open-Meteo city geocoding failed for '{City}'.", city);
            return null;
        }
    }

    public static string MapWmoCodeToSpanish(int code) => code switch
    {
        0 => "Despejado",
        1 => "Mayormente despejado",
        2 => "Parcialmente nublado",
        3 => "Nublado",
        45 => "Niebla",
        48 => "Niebla con escarcha",
        51 => "Llovizna ligera",
        53 => "Llovizna moderada",
        55 => "Llovizna densa",
        56 => "Llovizna helada ligera",
        57 => "Llovizna helada densa",
        61 => "Lluvia ligera",
        63 => "Lluvia moderada",
        65 => "Lluvia intensa",
        66 => "Lluvia helada ligera",
        67 => "Lluvia helada intensa",
        71 => "Nevada ligera",
        73 => "Nevada moderada",
        75 => "Nevada intensa",
        77 => "Granos de nieve",
        80 => "Chubascos ligeros",
        81 => "Chubascos moderados",
        82 => "Chubascos violentos",
        85 => "Chubascos de nieve ligeros",
        86 => "Chubascos de nieve intensos",
        95 => "Tormenta eléctrica",
        96 => "Tormenta con granizo ligero",
        99 => "Tormenta con granizo intenso",
        _ => "Condición desconocida"
    };

    private sealed record OpenMeteoResponseDto(
        [property: JsonPropertyName("current")] OpenMeteoCurrentDto? Current);

    private sealed record OpenMeteoCurrentDto(
        [property: JsonPropertyName("temperature_2m")] double Temperature2m,
        [property: JsonPropertyName("apparent_temperature")] double ApparentTemperature,
        [property: JsonPropertyName("weather_code")] int WeatherCode,
        [property: JsonPropertyName("wind_speed_10m")] double WindSpeed10m);

    private sealed record OpenMeteoGeocodingResponseDto(
        [property: JsonPropertyName("results")] List<OpenMeteoGeocodingResultDto>? Results);

    private sealed record OpenMeteoGeocodingResultDto(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("latitude")] double Latitude,
        [property: JsonPropertyName("longitude")] double Longitude,
        [property: JsonPropertyName("country_code")] string? CountryCode);
}
