using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Novelsoul;

/// <summary>Structured error categories returned by <see cref="OllamaClient"/>.</summary>
public enum AiErrorKind
{
    None,
    InvalidEndpoint,
    ConnectionRefused,
    Timeout,
    ModelNotFound,
    HttpError,
    InvalidResponse,
    Canceled,
    Unauthorized,
    RateLimited,
    CliNotFound,
    CliFailed
}

/// <summary>One message turn in an Ollama /api/chat conversation.</summary>
public sealed record AiChatMessage(string Role, string Content);

/// <summary>Parameters for an AI chat request (Ollama, OpenAI-compatible, DeepSeek, Gemini API, or local CLI).</summary>
public sealed class AiChatRequest
{
    public AiProviderKind Provider { get; set; } = AiProviderKind.Ollama;
    public string Endpoint { get; set; } = AiSettings.DefaultEndpoint;
    public bool AllowLanEndpoint { get; set; }
    public bool AllowPublicEndpoint { get; set; }
    public string Model { get; set; } = "qwen3:8b";
    public string? ApiKey { get; set; }
    public string? CliExecutablePath { get; set; }
    public List<AiChatMessage> Messages { get; set; } = new();
    public double Temperature { get; set; } = AiSettings.DefaultTemperature;
    public int NumCtx { get; set; } = 8192;
    public string? FormatJsonSchema { get; set; }

    public void ApplySettings(AiSettings settings, Func<string, string?>? envGetter = null)
    {
        if (settings == null) return;
        AiProfile profile = settings.GetActiveProfile();
        Provider = profile.Provider;
        Endpoint = profile.Endpoint;
        AllowLanEndpoint = profile.AllowLanEndpoint;
        AllowPublicEndpoint = profile.Provider != AiProviderKind.Ollama;
        Model = profile.Model;
        Temperature = profile.Temperature;
        NumCtx = profile.Provider == AiProviderKind.Ollama
            ? AiSettingsRules.GetPreset(profile.Tier).OllamaNumCtx
            : profile.EffectiveContextBudgetChars();
        ApiKey = SecretProtector.ResolveApiKey(profile, envGetter);
        CliExecutablePath = profile.CliExecutablePath;
    }

    public AiChatRequest CloneWithMessages(List<AiChatMessage> messages, string? formatJsonSchema = null) => new()
    {
        Provider = Provider,
        Endpoint = Endpoint,
        AllowLanEndpoint = AllowLanEndpoint,
        AllowPublicEndpoint = AllowPublicEndpoint,
        Model = Model,
        ApiKey = ApiKey,
        CliExecutablePath = CliExecutablePath,
        Messages = messages,
        Temperature = Temperature,
        NumCtx = NumCtx,
        FormatJsonSchema = formatJsonSchema
    };
}

/// <summary>Result of probing a local Ollama server via GET /api/tags.</summary>
public sealed record AiProbeResult(
    bool IsOnline,
    IReadOnlyList<string> Models,
    AiErrorKind ErrorKind,
    string Message);

/// <summary>Result of a streaming or structured /api/chat call.</summary>
public sealed record AiChatResult(
    bool Success,
    string Content,
    AiErrorKind ErrorKind,
    string ErrorMessage);

/// <summary>Result of a lightweight business/schema validation check on structured JSON output.</summary>
public sealed record AiStructuredValidationResult(bool IsValid, string? ErrorSummary = null)
{
    public static AiStructuredValidationResult Ok { get; } = new(true, null);
    public static AiStructuredValidationResult Fail(string error) => new(false, error);
}

/// <summary>Result of <see cref="OllamaClient.GenerateStructuredWithRetryAsync"/> including retry telemetry.</summary>
public sealed record AiStructuredRetryResult(
    bool Success,
    string Content,
    AiErrorKind ErrorKind,
    string ErrorMessage,
    int AttemptsUsed,
    bool ValidationPassed,
    IReadOnlyList<string> ValidationErrors);

/// <summary>Parameters for a batch embedding request (Ollama, OpenAI-compatible, or Gemini API).</summary>
public sealed record AiEmbedRequest(
    string Endpoint,
    bool AllowLanEndpoint,
    string Model,
    IReadOnlyList<string> Inputs,
    int? NumCtx = null,
    AiProviderKind Provider = AiProviderKind.Ollama,
    string? ApiKey = null);

/// <summary>Result of an Ollama /api/embed call.</summary>
public sealed record AiEmbedResult(
    bool Success,
    IReadOnlyList<float[]> Embeddings,
    AiErrorKind ErrorKind,
    string ErrorMessage);

/// <summary>
/// Pure .NET 10 HttpClient wrapper for local Ollama (/api/tags and /api/chat).
/// Supports injectable <see cref="HttpMessageHandler"/> for 100% offline automated testing,
/// NDJSON streaming with immediate cancellation, and JSON Schema structured output.
/// </summary>
public sealed class OllamaClient : IDisposable
{
    private readonly HttpClient httpClient;
    private readonly bool disposeClient;
    private readonly IAiCliRunner cliRunner;

    public TimeSpan ProbeTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan ChatRequestTimeout { get; set; } = TimeSpan.FromMinutes(3);

    public OllamaClient(HttpMessageHandler? handler = null, bool disposeHandler = false, IAiCliRunner? cliRunner = null)
    {
        httpClient = handler == null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler);
        httpClient.Timeout = Timeout.InfiniteTimeSpan;
        disposeClient = true;
        this.cliRunner = cliRunner ?? DefaultAiCliRunner.Shared;
    }

    public Task<AiProbeResult> ProbeAsync(AiSettings settings, CancellationToken ct = default) =>
        ProbeProfileAsync(settings.GetActiveProfile(), envGetter: null, ct);

    public Task<AiProbeResult> ProbeProfileAsync(
        AiProfile profile,
        Func<string, string?>? envGetter = null,
        CancellationToken ct = default)
    {
        if (profile == null) throw new ArgumentNullException(nameof(profile));
        if (profile.Provider == AiProviderKind.Ollama)
            return ProbeAsync(profile.Endpoint, profile.AllowLanEndpoint, ct);
        if (AiSettingsRules.IsCliProvider(profile.Provider))
            return AiCliAdapter.ProbeAsync(cliRunner, profile, ct);

        string apiKey = SecretProtector.ResolveApiKey(profile, envGetter);
        if (profile.Provider == AiProviderKind.GeminiApi)
            return AiGeminiAdapter.ProbeAsync(httpClient, profile, apiKey, ProbeTimeout, ct);
        return AiOpenAiAdapter.ProbeAsync(httpClient, profile, apiKey, ProbeTimeout, ct);
    }

    public Task<AiProbeResult> ProbeAsync(string endpoint, CancellationToken ct = default) =>
        ProbeAsync(endpoint, allowLan: false, ct);

    public async Task<AiProbeResult> ProbeAsync(string endpoint, bool allowLan, CancellationToken ct = default)
    {
        if (!AiSettingsRules.ValidateEndpoint(endpoint, allowLan, out Uri? baseUri, out string validationError))
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidEndpoint, validationError);

        Uri tagsUri = new(baseUri!, "/api/tags");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(ProbeTimeout);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, tagsUri);
            using HttpResponseMessage resp = await httpClient
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new AiProbeResult(
                    false,
                    Array.Empty<string>(),
                    AiErrorKind.HttpError,
                    Localization.T("Ai.Err.HttpError", (int)resp.StatusCode, ExtractErrorDetail(body, resp.ReasonPhrase)));
            }

            List<string> models = ParseTagsModels(body);
            string okMsg = models.Count > 0
                ? Localization.T("Ai.Cfg.ProbeOk", models.Count)
                : Localization.T("Ai.Cfg.ProbeOkEmpty");
            return new AiProbeResult(true, models, AiErrorKind.None, okMsg);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        }
        catch (HttpRequestException)
        {
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused"));
        }
        catch (JsonException ex)
        {
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
        catch (Exception ex)
        {
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message));
        }
    }

    public async Task<AiChatResult> StreamChatAsync(
        AiChatRequest request,
        Action<string>? onDelta,
        CancellationToken ct = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Provider is AiProviderKind.OpenAiCompatible or AiProviderKind.DeepSeek)
            return await AiOpenAiAdapter.StreamChatAsync(httpClient, request, onDelta, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (request.Provider == AiProviderKind.GeminiApi)
            return await AiGeminiAdapter.StreamChatAsync(httpClient, request, onDelta, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (AiSettingsRules.IsCliProvider(request.Provider))
            return await AiCliAdapter.StreamChatAsync(cliRunner, request, onDelta, ChatRequestTimeout, ct).ConfigureAwait(false);

        if (!AiSettingsRules.ValidateEndpoint(request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string validationError))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, validationError);

        string payloadJson;
        try
        {
            payloadJson = BuildChatPayloadJson(request, stream: true);
        }
        catch (JsonException ex)
        {
            return new AiChatResult(false, "", AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }

        Uri chatUri = new(baseUri!, "/api/chat");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (ChatRequestTimeout != Timeout.InfiniteTimeSpan)
            timeoutCts.CancelAfter(ChatRequestTimeout);

        var full = new StringBuilder();
        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, chatUri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (!resp.IsSuccessStatusCode)
            {
                string errBody = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                return ClassifyHttpFailure(resp.StatusCode, resp.ReasonPhrase, errBody, request.Model);
            }

            await using Stream stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                using JsonDocument doc = JsonDocument.Parse(line);
                JsonElement root = doc.RootElement;

                if (root.TryGetProperty("error", out JsonElement errEl) && errEl.ValueKind == JsonValueKind.String)
                {
                    string errText = errEl.GetString() ?? "";
                    if (IsModelNotFoundText(errText))
                        return new AiChatResult(false, full.ToString(), AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", request.Model));
                    return new AiChatResult(false, full.ToString(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", (int)resp.StatusCode, errText));
                }

                string? delta = ExtractChunkText(root);
                if (!string.IsNullOrEmpty(delta))
                {
                    full.Append(delta);
                    onDelta?.Invoke(delta);
                    ct.ThrowIfCancellationRequested();
                }

                if (root.TryGetProperty("done", out JsonElement doneEl) &&
                    doneEl.ValueKind == JsonValueKind.True)
                {
                    break;
                }
            }

            return new AiChatResult(true, full.ToString(), AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new AiChatResult(false, full.ToString(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        }
        catch (HttpRequestException)
        {
            return new AiChatResult(false, full.ToString(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused"));
        }
        catch (JsonException ex)
        {
            return new AiChatResult(false, full.ToString(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
        catch (Exception ex)
        {
            return new AiChatResult(false, full.ToString(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message));
        }
    }

    public async Task<AiChatResult> GenerateStructuredAsync(
        AiChatRequest request,
        string jsonSchema,
        CancellationToken ct = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrWhiteSpace(jsonSchema))
            throw new ArgumentException("JSON schema cannot be empty.", nameof(jsonSchema));

        if (request.Provider is AiProviderKind.OpenAiCompatible or AiProviderKind.DeepSeek)
            return await AiOpenAiAdapter.GenerateStructuredAsync(httpClient, request, jsonSchema, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (request.Provider == AiProviderKind.GeminiApi)
            return await AiGeminiAdapter.GenerateStructuredAsync(httpClient, request, jsonSchema, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (AiSettingsRules.IsCliProvider(request.Provider))
            return await AiCliAdapter.GenerateStructuredAsync(cliRunner, request, jsonSchema, ChatRequestTimeout, ct).ConfigureAwait(false);

        if (!AiSettingsRules.ValidateEndpoint(request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string validationError))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, validationError);

        var copy = request.CloneWithMessages(request.Messages, jsonSchema);

        string payloadJson;
        try
        {
            payloadJson = BuildChatPayloadJson(copy, stream: false);
        }
        catch (JsonException ex)
        {
            return new AiChatResult(false, "", AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }

        Uri chatUri = new(baseUri!, "/api/chat");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (ChatRequestTimeout != Timeout.InfiniteTimeSpan)
            timeoutCts.CancelAfter(ChatRequestTimeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, chatUri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ClassifyHttpFailure(resp.StatusCode, resp.ReasonPhrase, body, request.Model);

            string content = ExtractStructuredContent(body);
            string normalized = AiLoreExtractor.UnwrapJsonText(content);
            // Verify structured content is valid JSON.
            using JsonDocument parsedContent = JsonDocument.Parse(normalized);
            _ = parsedContent.RootElement;
            return new AiChatResult(true, normalized, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new AiChatResult(false, "", AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        }
        catch (HttpRequestException)
        {
            return new AiChatResult(false, "", AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused"));
        }
        catch (JsonException ex)
        {
            return new AiChatResult(false, "", AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
        catch (Exception ex)
        {
            return new AiChatResult(false, "", AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message));
        }
    }

    /// <summary>
    /// Calls <see cref="GenerateStructuredAsync"/> and, if JSON parsing or business validation fails,
    /// feeds back the exact error and optional <paramref name="validatorRetryHints"/> up to
    /// <paramref name="maxRetries"/> times (clamped to [0, 2] to prevent infinite loops).
    /// </summary>
    public async Task<AiStructuredRetryResult> GenerateStructuredWithRetryAsync(
        AiChatRequest request,
        string jsonSchema,
        Func<string, AiStructuredValidationResult>? validator,
        string? validatorRetryHints = null,
        int maxRetries = 1,
        CancellationToken ct = default,
        bool retryOnParseFailure = false)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        int boundedRetries = Math.Clamp(maxRetries, 0, 2);
        var workingMessages = new List<AiChatMessage>(request.Messages ?? new List<AiChatMessage>());
        var validationErrors = new List<string>();

        for (int attempt = 0; attempt <= boundedRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            var attemptRequest = request.CloneWithMessages(workingMessages);

            AiChatResult raw = await GenerateStructuredAsync(attemptRequest, jsonSchema, ct).ConfigureAwait(false);
            if (!raw.Success)
            {
                if (!retryOnParseFailure ||
                    raw.ErrorKind is AiErrorKind.InvalidEndpoint or AiErrorKind.ConnectionRefused or
                    AiErrorKind.ModelNotFound or AiErrorKind.Timeout or AiErrorKind.Canceled or
                    AiErrorKind.Unauthorized or AiErrorKind.RateLimited or AiErrorKind.CliNotFound)
                {
                    return new AiStructuredRetryResult(
                        false, raw.Content, raw.ErrorKind, raw.ErrorMessage,
                        attempt + 1, false, validationErrors);
                }

                string parseErr = string.IsNullOrWhiteSpace(raw.ErrorMessage) ? "JSON 解析失败" : raw.ErrorMessage;
                validationErrors.Add(parseErr);

                if (attempt < boundedRetries)
                {
                    workingMessages.Add(new AiChatMessage("user", BuildValidationRetryMessage(parseErr, validatorRetryHints)));
                    continue;
                }

                return new AiStructuredRetryResult(
                    false, raw.Content, raw.ErrorKind, parseErr,
                    attempt + 1, false, validationErrors);
            }

            if (validator == null)
            {
                return new AiStructuredRetryResult(
                    true, raw.Content, AiErrorKind.None, "",
                    attempt + 1, true, validationErrors);
            }

            AiStructuredValidationResult val = validator(raw.Content);
            if (val.IsValid)
            {
                return new AiStructuredRetryResult(
                    true, raw.Content, AiErrorKind.None, "",
                    attempt + 1, true, validationErrors);
            }

            string errSummary = string.IsNullOrWhiteSpace(val.ErrorSummary)
                ? "结构化输出未通过业务规则校验。"
                : val.ErrorSummary.Trim();
            validationErrors.Add(errSummary);

            if (attempt < boundedRetries)
            {
                string compactPrev = raw.Content.Length > 1800 ? raw.Content[..1800] + "…" : raw.Content;
                workingMessages.Add(new AiChatMessage("assistant", compactPrev));
                workingMessages.Add(new AiChatMessage("user", BuildValidationRetryMessage(errSummary, validatorRetryHints)));
                continue;
            }

            return new AiStructuredRetryResult(
                true, raw.Content, AiErrorKind.None, errSummary,
                attempt + 1, false, validationErrors);
        }

        return new AiStructuredRetryResult(
            false, "", AiErrorKind.InvalidResponse, "重试次数已达上限。",
            boundedRetries + 1, false, validationErrors);
    }

    private static string BuildValidationRetryMessage(string errorSummary, string? validatorRetryHints)
    {
        var sb = new StringBuilder();
        sb.Append("你上一次输出的 JSON 未通过校验：\n").Append(errorSummary).Append('\n');
        if (!string.IsNullOrWhiteSpace(validatorRetryHints))
            sb.Append("\n【修正指引】\n").Append(validatorRetryHints.Trim()).Append('\n');
        sb.Append("\n请仅输出修正后的完整合法 JSON 对象，不要附加任何解释或代码围栏。");
        return sb.ToString();
    }

    public void Dispose()
    {
        if (disposeClient) httpClient.Dispose();
    }

    public async Task<AiEmbedResult> EmbedAsync(AiEmbedRequest request, CancellationToken ct = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Provider is AiProviderKind.OpenAiCompatible or AiProviderKind.DeepSeek)
            return await AiOpenAiAdapter.EmbedAsync(httpClient, request, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (request.Provider == AiProviderKind.GeminiApi)
            return await AiGeminiAdapter.EmbedAsync(httpClient, request, ChatRequestTimeout, ct).ConfigureAwait(false);
        if (AiSettingsRules.IsCliProvider(request.Provider))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", ""));

        if (!AiSettingsRules.ValidateEndpoint(request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string validationError))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidEndpoint, validationError);
        if (string.IsNullOrWhiteSpace(request.Model))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", ""));
        if (request.Inputs == null || request.Inputs.Count == 0)
            return new AiEmbedResult(true, Array.Empty<float[]>(), AiErrorKind.None, "");

        string payloadJson;
        try
        {
            payloadJson = BuildEmbedPayloadJson(request);
        }
        catch (JsonException ex)
        {
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }

        Uri embedUri = new(baseUri!, "/api/embed");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (ChatRequestTimeout != Timeout.InfiniteTimeSpan)
            timeoutCts.CancelAfter(ChatRequestTimeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, embedUri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                AiChatResult fail = ClassifyHttpFailure(resp.StatusCode, resp.ReasonPhrase, body, request.Model);
                return new AiEmbedResult(false, Array.Empty<float[]>(), fail.ErrorKind, fail.ErrorMessage);
            }

            List<float[]> vectors = ParseEmbeddingsResponse(body);
            return new AiEmbedResult(true, vectors, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        }
        catch (HttpRequestException)
        {
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused"));
        }
        catch (JsonException ex)
        {
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
        catch (Exception ex)
        {
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message));
        }
    }

    private static string BuildEmbedPayloadJson(AiEmbedRequest request)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WriteString("model", request.Model.Trim());
            writer.WriteBoolean("truncate", true);
            writer.WritePropertyName("input");
            writer.WriteStartArray();
            foreach (string item in request.Inputs)
                writer.WriteStringValue(item ?? "");
            writer.WriteEndArray();
            if (request.NumCtx is int numCtx && numCtx >= 256)
            {
                writer.WritePropertyName("options");
                writer.WriteStartObject();
                writer.WriteNumber("num_ctx", Math.Clamp(numCtx, 256, 65536));
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static List<float[]> ParseEmbeddingsResponse(string body)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected JSON object in /api/embed response.");
        if (!root.TryGetProperty("embeddings", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            throw new JsonException("Missing embeddings array in /api/embed response.");

        var result = new List<float[]>();
        foreach (JsonElement vecEl in arr.EnumerateArray())
        {
            if (vecEl.ValueKind != JsonValueKind.Array) continue;
            var vec = new float[vecEl.GetArrayLength()];
            int i = 0;
            foreach (JsonElement numEl in vecEl.EnumerateArray())
            {
                vec[i++] = numEl.ValueKind == JsonValueKind.Number && numEl.TryGetDouble(out double d)
                    ? (float)d
                    : 0f;
            }
            result.Add(vec);
        }
        return result;
    }

    private static string BuildChatPayloadJson(AiChatRequest request, bool stream)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WriteString("model", request.Model ?? "");
            writer.WriteBoolean("stream", stream);

            writer.WritePropertyName("messages");
            writer.WriteStartArray();
            foreach (AiChatMessage msg in request.Messages)
            {
                writer.WriteStartObject();
                writer.WriteString("role", msg.Role);
                writer.WriteString("content", msg.Content);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            if (!string.IsNullOrWhiteSpace(request.FormatJsonSchema))
            {
                using JsonDocument schemaDoc = JsonDocument.Parse(request.FormatJsonSchema);
                writer.WritePropertyName("format");
                schemaDoc.RootElement.WriteTo(writer);
            }

            writer.WritePropertyName("options");
            writer.WriteStartObject();
            writer.WriteNumber("num_ctx", Math.Clamp(request.NumCtx, 512, 65536));
            writer.WriteNumber("temperature", Math.Clamp(request.Temperature, 0.0, 2.0));
            writer.WriteEndObject();

            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static List<string> ParseTagsModels(string json)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
        if (!doc.RootElement.TryGetProperty("models", out JsonElement modelsEl) ||
            modelsEl.ValueKind != JsonValueKind.Array)
            return result;

        foreach (JsonElement item in modelsEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            string? name = null;
            if (item.TryGetProperty("name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String)
                name = nameEl.GetString();
            else if (item.TryGetProperty("model", out JsonElement modelEl) && modelEl.ValueKind == JsonValueKind.String)
                name = modelEl.GetString();

            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name.Trim()))
                result.Add(name.Trim());
        }
        return result;
    }

    private static string? ExtractChunkText(JsonElement root)
    {
        if (root.TryGetProperty("message", out JsonElement msgEl) &&
            msgEl.ValueKind == JsonValueKind.Object &&
            msgEl.TryGetProperty("content", out JsonElement contentEl) &&
            contentEl.ValueKind == JsonValueKind.String)
        {
            return contentEl.GetString();
        }
        if (root.TryGetProperty("response", out JsonElement respEl) &&
            respEl.ValueKind == JsonValueKind.String)
        {
            return respEl.GetString();
        }
        return null;
    }

    private static string ExtractStructuredContent(string body)
    {
        string trimmed = body.Trim();
        if (trimmed.Length == 0) throw new JsonException("Empty response body.");

        // Support both single JSON object (stream: false) and NDJSON lines.
        if (trimmed.Contains('\n'))
        {
            var sb = new StringBuilder();
            using var reader = new StringReader(trimmed);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                using JsonDocument lineDoc = JsonDocument.Parse(line);
                string? chunk = ExtractChunkText(lineDoc.RootElement);
                if (!string.IsNullOrEmpty(chunk)) sb.Append(chunk);
            }
            if (sb.Length > 0) return sb.ToString();
        }

        using JsonDocument doc = JsonDocument.Parse(trimmed);
        return ExtractChunkText(doc.RootElement) ?? throw new JsonException("Missing message.content in Ollama response.");
    }

    private static AiChatResult ClassifyHttpFailure(HttpStatusCode statusCode, string? reasonPhrase, string body, string model)
    {
        string detail = ExtractErrorDetail(body, reasonPhrase);
        if (statusCode == HttpStatusCode.NotFound || IsModelNotFoundText(detail))
        {
            return new AiChatResult(false, "", AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", model));
        }
        return new AiChatResult(false, "", AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", (int)statusCode, detail));
    }

    private static bool IsModelNotFoundText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return text.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("try pulling", StringComparison.OrdinalIgnoreCase);
    }

    private static string ExtractErrorDetail(string? body, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("error", out JsonElement errEl) &&
                    errEl.ValueKind == JsonValueKind.String)
                {
                    return errEl.GetString() ?? fallback ?? "";
                }
            }
            catch
            {
            }
            string compact = body.Trim();
            return compact.Length > 200 ? compact[..200] + "…" : compact;
        }
        return fallback ?? "";
    }
}
