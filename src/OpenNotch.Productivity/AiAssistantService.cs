// SPDX-License-Identifier: MPL-2.0
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using OpenNotch.Core;
using OpenNotch.PluginSdk;

namespace OpenNotch.Productivity;

/// <summary>
/// Local-first AI assistant prioritizing loopback Ollama inference (http://127.0.0.1:11434/api/generate),
/// with strictly opt-in remote BYOK (OpenAI chat completions compatible) using DPAPI <see cref="ISecretStore"/>.
/// Never sends automatic background requests.
/// </summary>
public sealed class AiAssistantService : IAiAssistantService
{
    public const string RemoteApiKeySecretName = "ai.remote.apikey";
    private const string DefaultLocalEndpoint = "http://127.0.0.1:11434";
    private const string DefaultLocalModel = "llama3.2";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly INetworkPolicyGateway _networkGateway;
    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly ILogger<AiAssistantService> _logger;

    public AiAssistantService(
        INetworkPolicyGateway networkGateway,
        ISettingsStore settingsStore,
        ISecretStore secretStore,
        ILogger<AiAssistantService> logger)
    {
        _networkGateway = networkGateway ?? throw new ArgumentNullException(nameof(networkGateway));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<(string? Response, string? Error)> AskAsync(
        string prompt,
        bool useRemoteByok = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return Task.FromResult<(string?, string?)>((null, "El prompt está vacío."));
        }

        string systemContext = BuildLocalTemporalContext();
        return useRemoteByok
            ? AskRemoteByokAsync(prompt.Trim(), systemContext, cancellationToken)
            : AskLocalOllamaAsync(prompt.Trim(), systemContext, cancellationToken);
    }

    public Task<(string? TranslatedText, string? Error)> TranslateAsync(
        string text,
        string targetLanguage,
        bool useRemoteByok = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult<(string?, string?)>((null, "No hay texto para traducir."));
        }

        var lang = string.IsNullOrWhiteSpace(targetLanguage) ? "español" : targetLanguage.Trim();
        var prompt = $"Translate the following text to {lang}. Return only the translated text without explanations:\n\n{text.Trim()}";
        return useRemoteByok
            ? AskRemoteByokAsync(prompt, systemContext: null, cancellationToken)
            : AskLocalOllamaAsync(prompt, systemContext: null, cancellationToken);
    }

    private static string BuildLocalTemporalContext()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        return $"Contexto local actual: fecha {now:dddd dd/MM/yyyy}, hora local {now:HH:mm} (UTC{now:zzz}). Responde de forma clara, concisa y directa.";
    }

    private async Task<(string? Response, string? Error)> AskLocalOllamaAsync(string prompt, string? systemContext, CancellationToken cancellationToken)
    {
        var privacy = _settingsStore.Current.Privacy;
        if (!privacy.EnableLocalAiOptIn ||
            !_networkGateway.IsCapabilityAllowed(NetworkCapability.LocalAiLoopback))
        {
            return (null, "IA local desactivada. Habilítala en Ajustes -> Privacidad y Red.");
        }

        var endpointBase = string.IsNullOrWhiteSpace(privacy.LocalAiEndpoint)
            ? DefaultLocalEndpoint
            : privacy.LocalAiEndpoint.Trim().TrimEnd('/');

        if (!Uri.TryCreate(endpointBase, UriKind.Absolute, out var baseUri) || !IsLoopbackHost(baseUri))
        {
            return (null, "El endpoint de IA local debe apuntar estrictamente a loopback (127.0.0.1 / localhost).");
        }

        var model = string.IsNullOrWhiteSpace(privacy.LocalAiModel)
            ? DefaultLocalModel
            : privacy.LocalAiModel.Trim();

        var requestUri = new Uri($"{endpointBase}/api/generate");
        string finalPrompt = string.IsNullOrWhiteSpace(systemContext) ? prompt : $"{systemContext}\n\n{prompt}";
        var bodyJson = JsonSerializer.Serialize(new OllamaGenerateRequestDto(model, finalPrompt, Stream: false), JsonOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new StringContent(bodyJson, Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _networkGateway.SendAsync(
                NetworkCapability.LocalAiLoopback,
                "productivity.ai.local",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return (null, $"Ollama respondió con error HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<OllamaGenerateResponseDto>(stream, JsonOptions, cancellationToken);
            if (string.IsNullOrWhiteSpace(payload?.Response))
            {
                return (null, "El modelo local no devolvió respuesta.");
            }

            return (payload.Response.Trim(), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Local Ollama inference request failed.");
            return (null, "No se pudo conectar con Ollama local (127.0.0.1:11434).");
        }
    }

    private async Task<(string? Response, string? Error)> AskRemoteByokAsync(string prompt, string? systemContext, CancellationToken cancellationToken)
    {
        var privacy = _settingsStore.Current.Privacy;
        if (!privacy.EnableRemoteAiByokOptIn ||
            !_networkGateway.IsCapabilityAllowed(NetworkCapability.RemoteAiByok))
        {
            return (null, "IA remota BYOK desactivada. Habilítala explícitamente en Ajustes -> Privacidad y Red.");
        }

        var endpointRaw = privacy.RemoteAiEndpoint?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(endpointRaw, UriKind.Absolute, out var endpointUri) ||
            endpointUri.Scheme != Uri.UriSchemeHttps)
        {
            return (null, "El endpoint remoto BYOK debe ser una URL HTTPS válida.");
        }

        var model = privacy.RemoteAiModel?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(model))
        {
            return (null, "Configura el nombre del modelo remoto BYOK antes de enviar consultas.");
        }

        var apiKey = await _secretStore.ReadSecretAsync(RemoteApiKeySecretName, cancellationToken);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return (null, "No hay clave API remota almacenada en el almacén seguro.");
        }

        bool isGeminiNative = endpointUri.Host.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (isGeminiNative)
            {
                return await AskGeminiNativeAsync(endpointRaw, model, prompt, systemContext, apiKey.Trim(), cancellationToken);
            }

            var targetUri = endpointRaw.EndsWith("/completions", StringComparison.OrdinalIgnoreCase)
                ? endpointUri
                : new Uri($"{endpointRaw.TrimEnd('/')}/v1/chat/completions");

            List<OpenAiMessageDto> messages = [];
            if (!string.IsNullOrWhiteSpace(systemContext))
            {
                messages.Add(new OpenAiMessageDto("system", systemContext));
            }
            messages.Add(new OpenAiMessageDto("user", prompt));

            var requestPayload = new OpenAiChatRequestDto(
                Model: model,
                Messages: messages,
                Temperature: 0.3);

            var bodyJson = JsonSerializer.Serialize(requestPayload, JsonOptions);

            using var request = new HttpRequestMessage(HttpMethod.Post, targetUri)
            {
                Content = new StringContent(bodyJson, Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

            using var response = await _networkGateway.SendAsync(
                NetworkCapability.RemoteAiByok,
                "productivity.ai.remote",
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return (null, $"El proveedor remoto respondió con HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<OpenAiChatResponseDto>(stream, JsonOptions, cancellationToken);
            var content = payload?.Choices?.FirstOrDefault()?.Message?.Content;
            if (string.IsNullOrWhiteSpace(content))
            {
                return (null, "El proveedor remoto no devolvió contenido.");
            }

            return (content.Trim(), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Remote BYOK AI request failed.");
            return (null, "Error al comunicarse con el proveedor remoto BYOK.");
        }
    }

    private async Task<(string? Response, string? Error)> AskGeminiNativeAsync(
        string endpointRaw,
        string model,
        string prompt,
        string? systemContext,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var targetUri = endpointRaw.Contains(":generateContent", StringComparison.OrdinalIgnoreCase)
            ? new Uri(endpointRaw)
            : new Uri($"{endpointRaw.TrimEnd('/')}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent");

        string fullPrompt = string.IsNullOrWhiteSpace(systemContext) ? prompt : $"{systemContext}\n\n{prompt}";
        var geminiPayload = new GeminiGenerateRequestDto(
            Contents: [new GeminiContentDto([new GeminiPartDto(fullPrompt)])]);

        var bodyJson = JsonSerializer.Serialize(geminiPayload, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = new StringContent(bodyJson, Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

        using var response = await _networkGateway.SendAsync(
            NetworkCapability.RemoteAiByok,
            "productivity.ai.remote.gemini",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return (null, $"Gemini respondió con HTTP {(int)response.StatusCode}.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var payload = await JsonSerializer.DeserializeAsync<GeminiGenerateResponseDto>(stream, JsonOptions, cancellationToken);
        var text = payload?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, "Gemini no devolvió contenido.");
        }

        return (text.Trim(), null);
    }

    private static bool IsLoopbackHost(Uri uri) =>
        uri.IsLoopback ||
        uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        uri.Host.Equals("127.0.0.1", StringComparison.Ordinal) ||
        uri.Host.Equals("::1", StringComparison.Ordinal);

    private sealed record OllamaGenerateRequestDto(string Model, string Prompt, bool Stream);

    private sealed record OllamaGenerateResponseDto(string? Response);

    private sealed record OpenAiMessageDto(string Role, string Content);

    private sealed record OpenAiChatRequestDto(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] List<OpenAiMessageDto> Messages,
        [property: JsonPropertyName("temperature")] double Temperature);

    private sealed record OpenAiChatResponseDto(
        [property: JsonPropertyName("choices")] List<OpenAiChoiceDto>? Choices);

    private sealed record OpenAiChoiceDto(
        [property: JsonPropertyName("message")] OpenAiMessageDto? Message);

    private sealed record GeminiPartDto([property: JsonPropertyName("text")] string Text);

    private sealed record GeminiContentDto([property: JsonPropertyName("parts")] List<GeminiPartDto> Parts);

    private sealed record GeminiGenerateRequestDto([property: JsonPropertyName("contents")] List<GeminiContentDto> Contents);

    private sealed record GeminiCandidateDto([property: JsonPropertyName("content")] GeminiContentDto? Content);

    private sealed record GeminiGenerateResponseDto([property: JsonPropertyName("candidates")] List<GeminiCandidateDto>? Candidates);
}
