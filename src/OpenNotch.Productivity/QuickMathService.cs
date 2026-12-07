// SPDX-License-Identifier: MPL-2.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Offline recursive-descent math expression evaluator and unit converter,
/// plus opt-in currency conversion via Frankfurter API with 24-hour local offline cache.
/// </summary>
public sealed partial class QuickMathService : IQuickMathService, IDisposable
{
    private static readonly TimeSpan CurrencyCacheTtl = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly INetworkPolicyGateway _networkGateway;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<QuickMathService> _logger;
    private readonly string _currencyCachePath;
    private readonly ConcurrentDictionary<string, CachedRateEntry> _rateCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _cacheIoLock = new(1, 1);
    private bool _diskCacheLoaded;

    public QuickMathService(
        INetworkPolicyGateway networkGateway,
        ISettingsStore settingsStore,
        ILogger<QuickMathService> logger,
        string? baseDataDirectory = null)
    {
        _networkGateway = networkGateway ?? throw new ArgumentNullException(nameof(networkGateway));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var dataDir = string.IsNullOrWhiteSpace(baseDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenNotch")
            : Path.GetFullPath(baseDataDirectory);
        _currencyCachePath = Path.Combine(dataDir, "currency_rates_cache.json");
    }

    public void Dispose() => _cacheIoLock.Dispose();

    public bool TryEvaluate(string expression, out string formattedResult, out string? explanation)
    {
        formattedResult = string.Empty;
        explanation = null;

        if (string.IsNullOrWhiteSpace(expression))
        {
            return false;
        }

        var trimmed = expression.Trim();

        // 1. Try offline unit conversion first (e.g. "10 km to mi", "100 c -> f", "2.5 gb in mb")
        if (TryEvaluateUnitConversion(trimmed, out formattedResult, out explanation))
        {
            return true;
        }

        // 2. Recursive-descent arithmetic & scientific evaluator
        try
        {
            var parser = new RecursiveDescentParser(trimmed);
            var value = parser.ParseExpression();
            if (!parser.IsAtEnd || double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }

            formattedResult = FormatNumber(value);
            explanation = $"{trimmed} = {formattedResult}";
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(decimal? Result, DateTimeOffset? RatesUpdatedUtc, string? Error)> ConvertCurrencyAsync(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fromCurrency) || string.IsNullOrWhiteSpace(toCurrency))
        {
            return (null, null, "Códigos de divisa inválidos.");
        }

        var from = fromCurrency.Trim().ToUpperInvariant();
        var to = toCurrency.Trim().ToUpperInvariant();

        if (from.Length != 3 || to.Length != 3 || !from.All(char.IsAsciiLetter) || !to.All(char.IsAsciiLetter))
        {
            return (null, null, "Use códigos ISO de 3 letras (ej. EUR, USD, GBP).");
        }

        if (string.Equals(from, to, StringComparison.Ordinal))
        {
            return (Math.Round(amount, 4), DateTimeOffset.UtcNow, null);
        }

        await EnsureDiskCacheLoadedAsync(cancellationToken);

        var pairKey = $"{from}:{to}";
        var now = DateTimeOffset.UtcNow;

        if (_rateCache.TryGetValue(pairKey, out var cached) && now - cached.FetchedUtc < CurrencyCacheTtl)
        {
            return (Math.Round(amount * cached.Rate, 4), cached.RatesUpdatedUtc, null);
        }

        var privacy = _settingsStore.Current.Privacy;
        if (!privacy.EnableCurrencyRatesOptIn ||
            !_networkGateway.IsCapabilityAllowed(NetworkCapability.CurrencyRates))
        {
            if (cached is not null)
            {
                return (Math.Round(amount * cached.Rate, 4), cached.RatesUpdatedUtc, "Usando tasa en caché offline (actualización desactivada).");
            }

            return (null, null, "Conversión de divisas desactivada (modo offline).");
        }

        var uri = new Uri($"https://api.frankfurter.app/latest?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _networkGateway.SendAsync(
                NetworkCapability.CurrencyRates,
                "productivity.currency",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                if (cached is not null)
                {
                    return (Math.Round(amount * cached.Rate, 4), cached.RatesUpdatedUtc, $"Error HTTP {(int)response.StatusCode}; usando caché offline.");
                }

                return (null, null, $"Error al consultar tasas de cambio (HTTP {(int)response.StatusCode}).");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<FrankfurterResponseDto>(stream, JsonOptions, cancellationToken);
            if (payload?.Rates is null || !payload.Rates.TryGetValue(to, out var rate) || rate <= 0m)
            {
                return (null, null, $"Divisa no soportada: {from} -> {to}.");
            }

            var updatedUtc = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(payload.Date) &&
                DateOnly.TryParseExact(payload.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var rateDate))
            {
                updatedUtc = new DateTimeOffset(rateDate.Year, rateDate.Month, rateDate.Day, 16, 0, 0, TimeSpan.Zero);
            }

            var entry = new CachedRateEntry(rate, updatedUtc, now);
            _rateCache[pairKey] = entry;
            await PersistDiskCacheAsync(cancellationToken);

            return (Math.Round(amount * rate, 4), updatedUtc, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Currency conversion request failed for {From}->{To}.", from, to);
            if (cached is not null)
            {
                return (Math.Round(amount * cached.Rate, 4), cached.RatesUpdatedUtc, "Sin conexión; usando caché offline.");
            }

            return (null, null, "No se pudieron obtener las tasas de cambio.");
        }
    }

    private async Task EnsureDiskCacheLoadedAsync(CancellationToken cancellationToken)
    {
        if (_diskCacheLoaded)
        {
            return;
        }

        await _cacheIoLock.WaitAsync(cancellationToken);
        try
        {
            if (_diskCacheLoaded)
            {
                return;
            }

            _diskCacheLoaded = true;
            if (!File.Exists(_currencyCachePath))
            {
                return;
            }

            await using var stream = new FileStream(_currencyCachePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var loaded = await JsonSerializer.DeserializeAsync<Dictionary<string, CachedRateEntry>>(stream, JsonOptions, cancellationToken);
            if (loaded is not null)
            {
                foreach (var (k, v) in loaded)
                {
                    _rateCache[k] = v;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to read currency cache file.");
        }
        finally
        {
            _cacheIoLock.Release();
        }
    }

    private async Task PersistDiskCacheAsync(CancellationToken cancellationToken)
    {
        await _cacheIoLock.WaitAsync(cancellationToken);
        try
        {
            var dir = Path.GetDirectoryName(_currencyCachePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var snapshot = new Dictionary<string, CachedRateEntry>(_rateCache, StringComparer.OrdinalIgnoreCase);
            var tempPath = $"{_currencyCachePath}.{Guid.NewGuid():N}.tmp";

            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, _currencyCachePath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Failed to persist currency cache file.");
        }
        finally
        {
            _cacheIoLock.Release();
        }
    }

    private static bool TryEvaluateUnitConversion(string input, out string formattedResult, out string? explanation)
    {
        formattedResult = string.Empty;
        explanation = null;

        var match = UnitConversionRegex().Match(input);
        if (!match.Success)
        {
            return false;
        }

        if (!double.TryParse(match.Groups["val"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        var fromUnit = NormalizeUnit(match.Groups["from"].Value);
        var toUnit = NormalizeUnit(match.Groups["to"].Value);

        if (TryConvertTemperature(value, fromUnit, toUnit, out var tempResult))
        {
            formattedResult = $"{FormatNumber(tempResult)} {DisplayUnit(toUnit)}";
            explanation = $"{FormatNumber(value)} {DisplayUnit(fromUnit)} = {formattedResult}";
            return true;
        }

        if (TryConvertLinear(value, fromUnit, toUnit, out var linearResult))
        {
            formattedResult = $"{FormatNumber(linearResult)} {DisplayUnit(toUnit)}";
            explanation = $"{FormatNumber(value)} {DisplayUnit(fromUnit)} = {formattedResult}";
            return true;
        }

        return false;
    }

    private static string NormalizeUnit(string raw) =>
        raw.Trim().ToLowerInvariant().Replace("°", string.Empty, StringComparison.Ordinal);

    private static string DisplayUnit(string unit) => unit switch
    {
        "c" or "celsius" => "°C",
        "f" or "fahrenheit" => "°F",
        "k" or "kelvin" => "K",
        "kb" => "KB",
        "mb" => "MB",
        "gb" => "GB",
        "tb" => "TB",
        "b" => "B",
        _ => unit
    };

    private static bool TryConvertTemperature(double value, string from, string to, out double result)
    {
        result = 0;
        var f = from switch { "c" or "celsius" => 'c', "f" or "fahrenheit" => 'f', "k" or "kelvin" => 'k', _ => '\0' };
        var t = to switch { "c" or "celsius" => 'c', "f" or "fahrenheit" => 'f', "k" or "kelvin" => 'k', _ => '\0' };

        if (f == '\0' || t == '\0')
        {
            return false;
        }

        var celsius = f switch
        {
            'c' => value,
            'f' => (value - 32.0) * 5.0 / 9.0,
            'k' => value - 273.15,
            _ => value
        };

        result = t switch
        {
            'c' => celsius,
            'f' => (celsius * 9.0 / 5.0) + 32.0,
            'k' => celsius + 273.15,
            _ => celsius
        };

        return true;
    }

    private static readonly Dictionary<string, (string Category, double FactorToBase)> LinearUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        // Length (base: meter)
        ["mm"] = ("length", 0.001),
        ["cm"] = ("length", 0.01),
        ["m"] = ("length", 1.0),
        ["meter"] = ("length", 1.0),
        ["meters"] = ("length", 1.0),
        ["km"] = ("length", 1000.0),
        ["in"] = ("length", 0.0254),
        ["inch"] = ("length", 0.0254),
        ["inches"] = ("length", 0.0254),
        ["ft"] = ("length", 0.3048),
        ["feet"] = ("length", 0.3048),
        ["yd"] = ("length", 0.9144),
        ["mi"] = ("length", 1609.344),
        ["mile"] = ("length", 1609.344),
        ["miles"] = ("length", 1609.344),

        // Mass (base: kilogram)
        ["mg"] = ("mass", 0.000001),
        ["g"] = ("mass", 0.001),
        ["kg"] = ("mass", 1.0),
        ["t"] = ("mass", 1000.0),
        ["oz"] = ("mass", 0.028349523125),
        ["lb"] = ("mass", 0.45359237),
        ["lbs"] = ("mass", 0.45359237),

        // Digital Storage (base: byte, binary 1024)
        ["b"] = ("data", 1.0),
        ["byte"] = ("data", 1.0),
        ["bytes"] = ("data", 1.0),
        ["kb"] = ("data", 1024.0),
        ["kib"] = ("data", 1024.0),
        ["mb"] = ("data", 1024.0 * 1024.0),
        ["mib"] = ("data", 1024.0 * 1024.0),
        ["gb"] = ("data", 1024.0 * 1024.0 * 1024.0),
        ["gib"] = ("data", 1024.0 * 1024.0 * 1024.0),
        ["tb"] = ("data", 1024.0 * 1024.0 * 1024.0 * 1024.0),
        ["tib"] = ("data", 1024.0 * 1024.0 * 1024.0 * 1024.0),

        // Volume (base: liter)
        ["ml"] = ("volume", 0.001),
        ["l"] = ("volume", 1.0),
        ["gal"] = ("volume", 3.785411784),
        ["qt"] = ("volume", 0.946352946),
        ["pt"] = ("volume", 0.473176473),
        ["cup"] = ("volume", 0.2365882365),
        ["floz"] = ("volume", 0.0295735295625),

        // Speed (base: m/s)
        ["m/s"] = ("speed", 1.0),
        ["mps"] = ("speed", 1.0),
        ["km/h"] = ("speed", 1.0 / 3.6),
        ["kph"] = ("speed", 1.0 / 3.6),
        ["kmh"] = ("speed", 1.0 / 3.6),
        ["mph"] = ("speed", 0.44704),
        ["kn"] = ("speed", 0.5144444444444445),

        // Time (base: second)
        ["ms"] = ("time", 0.001),
        ["s"] = ("time", 1.0),
        ["sec"] = ("time", 1.0),
        ["min"] = ("time", 60.0),
        ["h"] = ("time", 3600.0),
        ["hr"] = ("time", 3600.0),
        ["d"] = ("time", 86400.0),
        ["day"] = ("time", 86400.0)
    };

    private static bool TryConvertLinear(double value, string from, string to, out double result)
    {
        result = 0;
        if (!LinearUnits.TryGetValue(from, out var src) || !LinearUnits.TryGetValue(to, out var dst))
        {
            return false;
        }

        if (!string.Equals(src.Category, dst.Category, StringComparison.Ordinal))
        {
            return false;
        }

        result = value * src.FactorToBase / dst.FactorToBase;
        return true;
    }

    private static string FormatNumber(double value)
    {
        if (Math.Abs(value) < 1e-12)
        {
            value = 0;
        }

        var rounded = Math.Round(value, 10, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded - Math.Truncate(rounded)) < 1e-10 && Math.Abs(rounded) < 1e15)
        {
            return Math.Truncate(rounded).ToString("0", CultureInfo.InvariantCulture);
        }

        return rounded.ToString("G12", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^\s*(?<val>[+-]?\d+(?:[\.,]\d+)?)\s*(?<from>°?[a-zA-Z/]+)\s+(?:to|in|en|a|->)\s+(?<to>°?[a-zA-Z/]+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex UnitConversionRegex();

    private sealed record CachedRateEntry(decimal Rate, DateTimeOffset RatesUpdatedUtc, DateTimeOffset FetchedUtc);

    private sealed record FrankfurterResponseDto(
        decimal Amount,
        string? Base,
        string? Date,
        Dictionary<string, decimal>? Rates);

    /// <summary>
    /// Recursive-descent arithmetic and scientific expression parser.
    /// Precedence (low to high): Add/Sub -> Mul/Div/Mod -> Power (right-assoc) -> Unary -> Primary.
    /// </summary>
    private sealed class RecursiveDescentParser(string text)
    {
        private readonly string _text = text;
        private int _pos;

        public bool IsAtEnd
        {
            get
            {
                SkipWhitespace();
                return _pos >= _text.Length;
            }
        }

        public double ParseExpression()
        {
            var left = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Match('+'))
                {
                    left += ParseTerm();
                }
                else if (Match('-'))
                {
                    left -= ParseTerm();
                }
                else
                {
                    return left;
                }
            }
        }

        private double ParseTerm()
        {
            var left = ParsePower();
            while (true)
            {
                SkipWhitespace();
                if (Match('*'))
                {
                    left *= ParsePower();
                }
                else if (Match('/'))
                {
                    var right = ParsePower();
                    if (right == 0.0)
                    {
                        throw new DivideByZeroException();
                    }

                    left /= right;
                }
                else if (Match('%'))
                {
                    var right = ParsePower();
                    if (right == 0.0)
                    {
                        throw new DivideByZeroException();
                    }

                    left %= right;
                }
                else if (_pos < _text.Length && (_text[_pos] == '(' || char.IsLetter(_text[_pos])))
                {
                    // Support implicit multiplication like "2pi" or "2(3+4)"
                    left *= ParsePower();
                }
                else
                {
                    return left;
                }
            }
        }

        private double ParsePower()
        {
            var baseValue = ParseUnary();
            SkipWhitespace();
            if (Match('^'))
            {
                var exponent = ParsePower();
                return Math.Pow(baseValue, exponent);
            }

            return baseValue;
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (Match('+'))
            {
                return ParseUnary();
            }

            if (Match('-'))
            {
                return -ParseUnary();
            }

            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (_pos >= _text.Length)
            {
                throw new FormatException("Unexpected end of expression.");
            }

            if (Match('('))
            {
                var inner = ParseExpression();
                SkipWhitespace();
                if (!Match(')'))
                {
                    throw new FormatException("Missing closing parenthesis.");
                }

                return inner;
            }

            var ch = _text[_pos];
            if (char.IsAsciiDigit(ch) || ch == '.')
            {
                return ParseNumber();
            }

            if (char.IsLetter(ch))
            {
                var ident = ParseIdentifier();
                SkipWhitespace();

                if (Match('('))
                {
                    var args = new List<double> { ParseExpression() };
                    while (true)
                    {
                        SkipWhitespace();
                        if (Match(','))
                        {
                            args.Add(ParseExpression());
                        }
                        else
                        {
                            break;
                        }
                    }

                    SkipWhitespace();
                    if (!Match(')'))
                    {
                        throw new FormatException("Missing closing parenthesis in function call.");
                    }

                    return EvaluateFunction(ident, args);
                }

                return EvaluateConstant(ident);
            }

            throw new FormatException($"Unexpected character '{ch}'.");
        }

        private double ParseNumber()
        {
            var start = _pos;
            var hasDot = false;
            while (_pos < _text.Length)
            {
                var c = _text[_pos];
                if (char.IsAsciiDigit(c))
                {
                    _pos++;
                }
                else if (c == '.' && !hasDot)
                {
                    hasDot = true;
                    _pos++;
                }
                else
                {
                    break;
                }
            }

            // Optional scientific notation (e.g., 1e-5, 2.5E3)
            if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
            {
                var expPos = _pos + 1;
                if (expPos < _text.Length && (_text[expPos] == '+' || _text[expPos] == '-'))
                {
                    expPos++;
                }

                if (expPos < _text.Length && char.IsAsciiDigit(_text[expPos]))
                {
                    _pos = expPos;
                    while (_pos < _text.Length && char.IsAsciiDigit(_text[_pos]))
                    {
                        _pos++;
                    }
                }
            }

            var slice = _text[start.._pos];
            return double.Parse(slice, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private string ParseIdentifier()
        {
            var start = _pos;
            while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] == '_'))
            {
                _pos++;
            }

            return _text[start.._pos];
        }

        private static double EvaluateConstant(string name) => name.ToLowerInvariant() switch
        {
            "pi" => Math.PI,
            "e" => Math.E,
            "tau" => Math.Tau,
            _ => throw new FormatException($"Unknown identifier '{name}'.")
        };

        private static double EvaluateFunction(string name, List<double> args)
        {
            var fn = name.ToLowerInvariant();
            return (fn, args.Count) switch
            {
                ("sqrt", 1) => Math.Sqrt(args[0]),
                ("sin", 1) => Math.Sin(args[0]),
                ("cos", 1) => Math.Cos(args[0]),
                ("tan", 1) => Math.Tan(args[0]),
                ("asin", 1) => Math.Asin(args[0]),
                ("acos", 1) => Math.Acos(args[0]),
                ("atan", 1) => Math.Atan(args[0]),
                ("log", 1) => Math.Log10(args[0]),
                ("log", 2) => Math.Log(args[0], args[1]),
                ("ln", 1) => Math.Log(args[0]),
                ("log2", 1) => Math.Log2(args[0]),
                ("exp", 1) => Math.Exp(args[0]),
                ("abs", 1) => Math.Abs(args[0]),
                ("floor", 1) => Math.Floor(args[0]),
                ("ceil", 1) => Math.Ceiling(args[0]),
                ("round", 1) => Math.Round(args[0], MidpointRounding.AwayFromZero),
                ("min", 2) => Math.Min(args[0], args[1]),
                ("max", 2) => Math.Max(args[0], args[1]),
                ("pow", 2) => Math.Pow(args[0], args[1]),
                _ => throw new FormatException($"Unsupported function '{name}' with {args.Count} argument(s).")
            };
        }

        private void SkipWhitespace()
        {
            while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos]))
            {
                _pos++;
            }
        }

        private bool Match(char expected)
        {
            if (_pos < _text.Length && _text[_pos] == expected)
            {
                _pos++;
                return true;
            }

            return false;
        }
    }
}
