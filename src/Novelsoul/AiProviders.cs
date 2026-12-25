using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Novelsoul;

/// <summary>Result of probing a local CLI executable (codex / gemini).</summary>
public sealed record AiCliProbeResult(bool Found, string Executable, string VersionText, string ErrorMessage);

/// <summary>Specification for a non-interactive read-only CLI invocation.</summary>
public sealed record AiCliInvocation(
    string Executable,
    IReadOnlyList<string> Arguments,
    string StdinText,
    TimeSpan Timeout);

/// <summary>Outcome of a CLI invocation.</summary>
public sealed record AiCliRunResult(bool Started, int ExitCode, string Stdout, string Stderr, bool TimedOut, string ErrorMessage);

/// <summary>Injectable runner for local CLI AI providers so unit/window tests run 100% offline.</summary>
public interface IAiCliRunner
{
    Task<AiCliProbeResult> ProbeAsync(string executable, CancellationToken ct = default);
    Task<AiCliRunResult> RunAsync(AiCliInvocation invocation, Action<string>? onStdoutLine, CancellationToken ct = default);
}

/// <summary>
/// Default local CLI runner: executes inside an isolated empty temp directory, feeds long prompts via stdin,
/// suppresses console windows, and kills the entire process tree on cancel or timeout.
/// </summary>
public sealed class DefaultAiCliRunner : IAiCliRunner
{
    public static DefaultAiCliRunner Shared { get; } = new();

    public async Task<AiCliProbeResult> ProbeAsync(string executable, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(executable))
            return new AiCliProbeResult(false, "", "", Localization.T("Ai.Err.CliNotFound", ""));

        string tempDir = CreateIsolatedTempDir();
        try
        {
            var psi = CreateStartInfo(executable, ["--version"], tempDir);
            using Process? proc = Process.Start(psi);
            if (proc == null)
                return new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.CliNotFound", executable));

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            using var reg = timeoutCts.Token.Register(() => TryKillTree(proc));

            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            proc.StandardInput.Close();

            try
            {
                await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryKillTree(proc);
                throw;
            }
            catch (OperationCanceledException)
            {
                TryKillTree(proc);
                return new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.Timeout"));
            }

            string stdout = (await outTask.ConfigureAwait(false)).Trim();
            string stderr = (await errTask.ConfigureAwait(false)).Trim();
            string version = !string.IsNullOrEmpty(stdout) ? stdout.Split('\n')[0].Trim() : stderr.Split('\n')[0].Trim();
            if (proc.ExitCode != 0 && string.IsNullOrEmpty(version))
                return new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.CliFailed", proc.ExitCode, stderr));

            return new AiCliProbeResult(true, executable, string.IsNullOrEmpty(version) ? executable : version, "");
        }
        catch (Win32Exception)
        {
            return new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.CliNotFound", executable));
        }
        catch (FileNotFoundException)
        {
            return new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.CliNotFound", executable));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    public async Task<AiCliRunResult> RunAsync(
        AiCliInvocation invocation,
        Action<string>? onStdoutLine,
        CancellationToken ct = default)
    {
        string tempDir = CreateIsolatedTempDir();
        try
        {
            var psi = CreateStartInfo(invocation.Executable, invocation.Arguments, tempDir);
            using Process? proc = Process.Start(psi);
            if (proc == null)
                return new AiCliRunResult(false, -1, "", "", false, Localization.T("Ai.Err.CliNotFound", invocation.Executable));

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (invocation.Timeout != Timeout.InfiniteTimeSpan && invocation.Timeout > TimeSpan.Zero)
                timeoutCts.CancelAfter(invocation.Timeout);
            using var reg = timeoutCts.Token.Register(() => TryKillTree(proc));

            var stdoutSb = new StringBuilder();
            var stderrSb = new StringBuilder();

            Task stderrTask = Task.Run(async () =>
            {
                try
                {
                    string err = await proc.StandardError.ReadToEndAsync().ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(err))
                        stderrSb.Append(err);
                }
                catch { }
            });

            Task stdoutTask = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        string? line = await proc.StandardOutput.ReadLineAsync().ConfigureAwait(false);
                        if (line == null) break;
                        stdoutSb.AppendLine(line);
                        onStdoutLine?.Invoke(line);
                    }
                }
                catch { }
            });

            try
            {
                if (!string.IsNullOrEmpty(invocation.StdinText))
                    await proc.StandardInput.WriteAsync(invocation.StdinText.AsMemory(), timeoutCts.Token).ConfigureAwait(false);
                await proc.StandardInput.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                proc.StandardInput.Close();

                await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryKillTree(proc);
                throw;
            }
            catch (OperationCanceledException)
            {
                TryKillTree(proc);
                await Task.WhenAny(Task.WhenAll(stdoutTask, stderrTask), Task.Delay(300)).ConfigureAwait(false);
                return new AiCliRunResult(true, -1, stdoutSb.ToString(), stderrSb.ToString(), true, Localization.T("Ai.Err.Timeout"));
            }

            await Task.WhenAny(Task.WhenAll(stdoutTask, stderrTask), Task.Delay(1000)).ConfigureAwait(false);
            return new AiCliRunResult(true, proc.ExitCode, stdoutSb.ToString(), stderrSb.ToString(), false, "");
        }
        catch (Win32Exception)
        {
            return new AiCliRunResult(false, -1, "", "", false, Localization.T("Ai.Err.CliNotFound", invocation.Executable));
        }
        catch (FileNotFoundException)
        {
            return new AiCliRunResult(false, -1, "", "", false, Localization.T("Ai.Err.CliNotFound", invocation.Executable));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static ProcessStartInfo CreateStartInfo(string executable, IReadOnlyList<string> args, string workingDir)
    {
        var psi = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);
        return psi;
    }

    private static string CreateIsolatedTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "Novelsoul-Cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TryDeleteTempDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch { }
    }

    private static void TryKillTree(Process proc)
    {
        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch { }
    }
}

/// <summary>Shared OpenAI-compatible HTTP adapter (covers OpenAI/Codex, DeepSeek, LM Studio, llama.cpp, vLLM).</summary>
internal static class AiOpenAiAdapter
{
    public static async Task<AiProbeResult> ProbeAsync(
        HttpClient httpClient,
        AiProfile profile,
        string apiKey,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(profile.Provider, profile.Endpoint, profile.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidEndpoint, err);

        Uri modelsUri = BuildApiUri(baseUri!, "models");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, modelsUri);
            AttachBearer(req, apiKey);
            using HttpResponseMessage resp = await httpClient
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                AiChatResult classified = ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, profile.Model);
                return new AiProbeResult(false, Array.Empty<string>(), classified.ErrorKind, classified.ErrorMessage);
            }

            List<string> models = ParseModelList(body);
            string msg = models.Count > 0
                ? Localization.T("Ai.Cfg.ProbeOk", models.Count)
                : Localization.T("Ai.Cfg.ProbeOkEmpty");
            return new AiProbeResult(true, models, AiErrorKind.None, msg);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiChatResult> StreamChatAsync(
        HttpClient httpClient,
        AiChatRequest request,
        Action<string>? onDelta,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, err);

        Uri chatUri = BuildApiUri(baseUri!, "chat/completions");
        string payloadJson = BuildChatPayload(request, stream: true, responseFormatMode: null, jsonSchema: null);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        var full = new StringBuilder();
        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, chatUri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };
            AttachBearer(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (!resp.IsSuccessStatusCode)
            {
                string errBody = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                return ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, errBody, request.Model);
            }

            await using Stream stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (line == null) break;
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(":", StringComparison.Ordinal)) continue;

                string data = trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                    ? trimmed[5..].Trim()
                    : trimmed;
                if (data == "[DONE]") break;

                using JsonDocument doc = JsonDocument.Parse(data);
                JsonElement root = doc.RootElement;
                if (root.TryGetProperty("error", out JsonElement errEl))
                {
                    string msg = ExtractErrorMessage(errEl);
                    return new AiChatResult(false, full.ToString(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", (int)resp.StatusCode, msg));
                }

                string? delta = ExtractStreamDelta(root);
                if (!string.IsNullOrEmpty(delta))
                {
                    full.Append(delta);
                    onDelta?.Invoke(delta);
                    ct.ThrowIfCancellationRequested();
                }
            }

            return new AiChatResult(true, full.ToString(), AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiChatResult(false, full.ToString(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiChatResult(false, full.ToString(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiChatResult(false, full.ToString(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiChatResult(false, full.ToString(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiChatResult> GenerateStructuredAsync(
        HttpClient httpClient,
        AiChatRequest request,
        string jsonSchema,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, err);

        Uri chatUri = BuildApiUri(baseUri!, "chat/completions");
        string preferredMode = request.Provider == AiProviderKind.DeepSeek ? "json_object" : "json_schema";

        AiChatResult first = await SendStructuredOnceAsync(httpClient, chatUri, request, preferredMode, jsonSchema, timeout, ct).ConfigureAwait(false);
        if (first.Success || preferredMode != "json_schema" || first.ErrorKind != AiErrorKind.HttpError)
            return first;

        // Many OpenAI-compatible servers accept json_object but reject json_schema with HTTP 400.
        if (first.ErrorMessage.Contains("400", StringComparison.Ordinal) ||
            first.ErrorMessage.Contains("response_format", StringComparison.OrdinalIgnoreCase) ||
            first.ErrorMessage.Contains("json_schema", StringComparison.OrdinalIgnoreCase))
        {
            return await SendStructuredOnceAsync(httpClient, chatUri, request, "json_object", jsonSchema, timeout, ct).ConfigureAwait(false);
        }

        return first;
    }

    private static async Task<AiChatResult> SendStructuredOnceAsync(
        HttpClient httpClient,
        Uri chatUri,
        AiChatRequest request,
        string mode,
        string jsonSchema,
        TimeSpan timeout,
        CancellationToken ct)
    {
        string payloadJson = BuildChatPayload(request, stream: false, responseFormatMode: mode, jsonSchema: jsonSchema);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, chatUri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };
            AttachBearer(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, request.Model);

            string content = ExtractMessageContent(body);
            string normalized = AiLoreExtractor.UnwrapJsonText(content);
            using JsonDocument parsed = JsonDocument.Parse(normalized);
            _ = parsed.RootElement;
            return new AiChatResult(true, normalized, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiChatResult(false, "", AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiChatResult(false, "", AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiChatResult(false, "", AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiChatResult(false, "", AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiEmbedResult> EmbedAsync(
        HttpClient httpClient,
        AiEmbedRequest request,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidEndpoint, err);
        if (string.IsNullOrWhiteSpace(request.Model))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", ""));
        if (request.Inputs == null || request.Inputs.Count == 0)
            return new AiEmbedResult(true, Array.Empty<float[]>(), AiErrorKind.None, "");

        Uri embedUri = BuildApiUri(baseUri!, "embeddings");
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("model", request.Model);
            w.WritePropertyName("input");
            w.WriteStartArray();
            foreach (string input in request.Inputs)
                w.WriteStringValue(input ?? "");
            w.WriteEndArray();
            w.WriteEndObject();
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, embedUri)
            {
                Content = new StringContent(Encoding.UTF8.GetString(ms.ToArray()), Encoding.UTF8, "application/json")
            };
            AttachBearer(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                AiChatResult classified = ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, request.Model);
                return new AiEmbedResult(false, Array.Empty<float[]>(), classified.ErrorKind, classified.ErrorMessage);
            }

            List<float[]> vectors = ParseEmbeddings(body);
            return new AiEmbedResult(true, vectors, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (Exception ex) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
    }

    internal static Uri BuildApiUri(Uri baseUri, string relativePath)
    {
        string baseStr = baseUri.ToString().TrimEnd('/');
        if (!baseStr.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) &&
            !baseStr.Contains("/v1/", StringComparison.OrdinalIgnoreCase) &&
            !baseStr.Contains("api.deepseek.com", StringComparison.OrdinalIgnoreCase))
        {
            // Keep explicit custom versioned paths untouched; append /v1 for bare hosts if needed.
        }
        return new Uri($"{baseStr}/{relativePath.TrimStart('/')}", UriKind.Absolute);
    }

    private static void AttachBearer(HttpRequestMessage req, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
    }

    private static string BuildChatPayload(AiChatRequest request, bool stream, string? responseFormatMode, string? jsonSchema)
    {
        var messages = new List<AiChatMessage>(request.Messages ?? new List<AiChatMessage>());
        if (responseFormatMode == "json_object")
        {
            // DeepSeek docs require the prompt to explicitly contain the word "json".
            bool hasJsonKeyword = messages.Any(m => m.Content.Contains("json", StringComparison.OrdinalIgnoreCase));
            string schemaHint = !string.IsNullOrWhiteSpace(jsonSchema)
                ? $"\nReturn ONLY a valid JSON object matching this schema:\n{jsonSchema}"
                : "\nReturn ONLY a valid JSON object.";
            if (!hasJsonKeyword || !string.IsNullOrWhiteSpace(jsonSchema))
            {
                if (messages.Count > 0 && messages[0].Role == "system")
                    messages[0] = new AiChatMessage("system", messages[0].Content + schemaHint);
                else
                    messages.Insert(0, new AiChatMessage("system", "You are a helpful assistant designed to output JSON." + schemaHint));
            }
        }

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("model", request.Model);
            w.WriteBoolean("stream", stream);
            w.WriteNumber("temperature", Math.Clamp(request.Temperature, 0.0, 2.0));
            w.WritePropertyName("messages");
            w.WriteStartArray();
            foreach (AiChatMessage msg in messages)
            {
                w.WriteStartObject();
                w.WriteString("role", string.IsNullOrWhiteSpace(msg.Role) ? "user" : msg.Role);
                w.WriteString("content", msg.Content ?? "");
                w.WriteEndObject();
            }
            w.WriteEndArray();

            if (responseFormatMode == "json_schema" && !string.IsNullOrWhiteSpace(jsonSchema))
            {
                w.WritePropertyName("response_format");
                w.WriteStartObject();
                w.WriteString("type", "json_schema");
                w.WritePropertyName("json_schema");
                w.WriteStartObject();
                w.WriteString("name", "novelsoul_output");
                w.WriteBoolean("strict", false);
                w.WritePropertyName("schema");
                using JsonDocument schemaDoc = JsonDocument.Parse(jsonSchema);
                schemaDoc.RootElement.WriteTo(w);
                w.WriteEndObject();
                w.WriteEndObject();
            }
            else if (responseFormatMode == "json_object")
            {
                w.WritePropertyName("response_format");
                w.WriteStartObject();
                w.WriteString("type", "json_object");
                w.WriteEndObject();
            }

            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static List<string> ParseModelList(string body)
    {
        var list = new List<string>();
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in data.EnumerateArray())
            {
                if (item.TryGetProperty("id", out JsonElement idEl) && idEl.ValueKind == JsonValueKind.String)
                {
                    string id = idEl.GetString()?.Trim() ?? "";
                    if (id.Length > 0 && !list.Contains(id, StringComparer.OrdinalIgnoreCase))
                        list.Add(id);
                }
            }
        }
        return list;
    }

    private static string? ExtractStreamDelta(JsonElement root)
    {
        if (root.TryGetProperty("choices", out JsonElement choices) &&
            choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
        {
            JsonElement first = choices[0];
            if (first.TryGetProperty("delta", out JsonElement delta) && delta.ValueKind == JsonValueKind.Object)
            {
                if (delta.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.String)
                    return content.GetString();
            }
        }
        return null;
    }

    private static string ExtractMessageContent(string body)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("choices", out JsonElement choices) &&
            choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
        {
            JsonElement first = choices[0];
            if (first.TryGetProperty("message", out JsonElement msg) &&
                msg.TryGetProperty("content", out JsonElement content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return content.GetString() ?? "";
            }
        }
        return "";
    }

    private static List<float[]> ParseEmbeddings(string body)
    {
        var result = new List<float[]>();
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in data.EnumerateArray())
            {
                if (item.TryGetProperty("embedding", out JsonElement emb) && emb.ValueKind == JsonValueKind.Array)
                {
                    var vec = new float[emb.GetArrayLength()];
                    int i = 0;
                    foreach (JsonElement v in emb.EnumerateArray())
                        vec[i++] = v.GetSingle();
                    result.Add(vec);
                }
            }
        }
        return result;
    }

    internal static AiChatResult ClassifyStatus(HttpStatusCode status, string? reasonPhrase, string body, string model)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return new AiChatResult(false, "", AiErrorKind.Unauthorized, Localization.T("Ai.Err.Unauthorized"));
        if (status == HttpStatusCode.TooManyRequests)
            return new AiChatResult(false, "", AiErrorKind.RateLimited, Localization.T("Ai.Err.RateLimited"));
        if (status == HttpStatusCode.NotFound)
            return new AiChatResult(false, "", AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", model));

        string detail = ExtractErrorDetail(body, reasonPhrase);
        return new AiChatResult(false, "", AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", (int)status, detail));
    }

    private static string ExtractErrorMessage(JsonElement errEl)
    {
        if (errEl.ValueKind == JsonValueKind.String) return errEl.GetString() ?? "";
        if (errEl.ValueKind == JsonValueKind.Object && errEl.TryGetProperty("message", out JsonElement m) && m.ValueKind == JsonValueKind.String)
            return m.GetString() ?? "";
        return errEl.ToString();
    }

    private static string ExtractErrorDetail(string body, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out JsonElement errEl))
                    return ExtractErrorMessage(errEl);
            }
            catch { }
            string trimmed = body.Trim();
            return trimmed.Length > 200 ? trimmed[..200] : trimmed;
        }
        return fallback ?? "";
    }
}

/// <summary>Google Gemini REST API adapter using x-goog-api-key header (never exposing key in URL).</summary>
internal static class AiGeminiAdapter
{
    private const string ApiKeyHeader = "x-goog-api-key";

    public static async Task<AiProbeResult> ProbeAsync(
        HttpClient httpClient,
        AiProfile profile,
        string apiKey,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(profile.Provider, profile.Endpoint, profile.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidEndpoint, err);

        Uri modelsUri = new($"{baseUri!.ToString().TrimEnd('/')}/models", UriKind.Absolute);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, modelsUri);
            AttachKey(req, apiKey);
            using HttpResponseMessage resp = await httpClient
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                AiChatResult classified = AiOpenAiAdapter.ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, profile.Model);
                return new AiProbeResult(false, Array.Empty<string>(), classified.ErrorKind, classified.ErrorMessage);
            }

            List<string> models = ParseModelList(body);
            string msg = models.Count > 0
                ? Localization.T("Ai.Cfg.ProbeOk", models.Count)
                : Localization.T("Ai.Cfg.ProbeOkEmpty");
            return new AiProbeResult(true, models, AiErrorKind.None, msg);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiChatResult> StreamChatAsync(
        HttpClient httpClient,
        AiChatRequest request,
        Action<string>? onDelta,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, err);

        string model = NormalizeModelName(request.Model);
        Uri uri = new($"{baseUri!.ToString().TrimEnd('/')}/models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse", UriKind.Absolute);
        string payloadJson = BuildPayload(request, structuredJson: false, jsonSchema: null);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        var full = new StringBuilder();
        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };
            AttachKey(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                string errBody = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                return AiOpenAiAdapter.ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, errBody, request.Model);
            }

            await using Stream stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (line == null) break;
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(":", StringComparison.Ordinal)) continue;

                string data = trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                    ? trimmed[5..].Trim()
                    : trimmed;
                if (data == "[DONE]") break;

                using JsonDocument doc = JsonDocument.Parse(data);
                string delta = ExtractCandidateText(doc.RootElement);
                if (!string.IsNullOrEmpty(delta))
                {
                    full.Append(delta);
                    onDelta?.Invoke(delta);
                    ct.ThrowIfCancellationRequested();
                }
            }

            return new AiChatResult(true, full.ToString(), AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiChatResult(false, full.ToString(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiChatResult(false, full.ToString(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiChatResult(false, full.ToString(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiChatResult(false, full.ToString(), AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiChatResult> GenerateStructuredAsync(
        HttpClient httpClient,
        AiChatRequest request,
        string jsonSchema,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiChatResult(false, "", AiErrorKind.InvalidEndpoint, err);

        string model = NormalizeModelName(request.Model);
        Uri uri = new($"{baseUri!.ToString().TrimEnd('/')}/models/{Uri.EscapeDataString(model)}:generateContent", UriKind.Absolute);
        string payloadJson = BuildPayload(request, structuredJson: true, jsonSchema: jsonSchema);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };
            AttachKey(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AiOpenAiAdapter.ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, request.Model);

            using JsonDocument doc = JsonDocument.Parse(body);
            string raw = ExtractCandidateText(doc.RootElement);
            string normalized = AiLoreExtractor.UnwrapJsonText(raw);
            using JsonDocument parsed = JsonDocument.Parse(normalized);
            _ = parsed.RootElement;
            return new AiChatResult(true, normalized, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiChatResult(false, "", AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiChatResult(false, "", AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (JsonException ex) { return new AiChatResult(false, "", AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
        catch (Exception ex) { return new AiChatResult(false, "", AiErrorKind.HttpError, Localization.T("Ai.Err.HttpError", 0, ex.Message)); }
    }

    public static async Task<AiEmbedResult> EmbedAsync(
        HttpClient httpClient,
        AiEmbedRequest request,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!AiSettingsRules.ValidateProviderEndpoint(request.Provider, request.Endpoint, request.AllowLanEndpoint, out Uri? baseUri, out string err))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidEndpoint, err);
        if (string.IsNullOrWhiteSpace(request.Model))
            return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ModelNotFound, Localization.T("Ai.Err.ModelNotFound", ""));
        if (request.Inputs == null || request.Inputs.Count == 0)
            return new AiEmbedResult(true, Array.Empty<float[]>(), AiErrorKind.None, "");

        string model = NormalizeModelName(request.Model);
        Uri uri = new($"{baseUri!.ToString().TrimEnd('/')}/models/{Uri.EscapeDataString(model)}:batchEmbedContents", UriKind.Absolute);

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WritePropertyName("requests");
            w.WriteStartArray();
            foreach (string input in request.Inputs)
            {
                w.WriteStartObject();
                w.WriteString("model", $"models/{model}");
                w.WritePropertyName("content");
                w.WriteStartObject();
                w.WritePropertyName("parts");
                w.WriteStartArray();
                w.WriteStartObject();
                w.WriteString("text", input ?? "");
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout != Timeout.InfiniteTimeSpan) timeoutCts.CancelAfter(timeout);

        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                Content = new StringContent(Encoding.UTF8.GetString(ms.ToArray()), Encoding.UTF8, "application/json")
            };
            AttachKey(httpReq, request.ApiKey);

            using HttpResponseMessage resp = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                AiChatResult classified = AiOpenAiAdapter.ClassifyStatus(resp.StatusCode, resp.ReasonPhrase, body, request.Model);
                return new AiEmbedResult(false, Array.Empty<float[]>(), classified.ErrorKind, classified.ErrorMessage);
            }

            var vectors = new List<float[]>();
            using JsonDocument doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("embeddings", out JsonElement embs) && embs.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in embs.EnumerateArray())
                {
                    if (item.TryGetProperty("values", out JsonElement vals) && vals.ValueKind == JsonValueKind.Array)
                    {
                        var vec = new float[vals.GetArrayLength()];
                        int i = 0;
                        foreach (JsonElement v in vals.EnumerateArray())
                            vec[i++] = v.GetSingle();
                        vectors.Add(vec);
                    }
                }
            }
            return new AiEmbedResult(true, vectors, AiErrorKind.None, "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout")); }
        catch (HttpRequestException) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.ConnectionRefused, Localization.T("Ai.Err.ConnectionRefused")); }
        catch (Exception ex) { return new AiEmbedResult(false, Array.Empty<float[]>(), AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message)); }
    }

    private static string NormalizeModelName(string model)
    {
        string trimmed = string.IsNullOrWhiteSpace(model) ? "gemini-2.5-flash" : model.Trim();
        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? trimmed[7..] : trimmed;
    }

    private static void AttachKey(HttpRequestMessage req, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.TryAddWithoutValidation(ApiKeyHeader, apiKey.Trim());
    }

    private static string BuildPayload(AiChatRequest request, bool structuredJson, string? jsonSchema)
    {
        var systemParts = new List<string>();
        var turns = new List<AiChatMessage>();
        foreach (AiChatMessage msg in request.Messages ?? new List<AiChatMessage>())
        {
            if (string.Equals(msg.Role, "system", StringComparison.OrdinalIgnoreCase))
                systemParts.Add(msg.Content ?? "");
            else
                turns.Add(msg);
        }

        if (structuredJson && !string.IsNullOrWhiteSpace(jsonSchema))
            systemParts.Add($"Return ONLY a valid JSON object matching this schema (no markdown fences):\n{jsonSchema}");

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            if (systemParts.Count > 0)
            {
                w.WritePropertyName("systemInstruction");
                w.WriteStartObject();
                w.WritePropertyName("parts");
                w.WriteStartArray();
                w.WriteStartObject();
                w.WriteString("text", string.Join("\n\n", systemParts));
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WritePropertyName("contents");
            w.WriteStartArray();
            if (turns.Count == 0)
                turns.Add(new AiChatMessage("user", ""));
            foreach (AiChatMessage msg in turns)
            {
                string role = string.Equals(msg.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
                w.WriteStartObject();
                w.WriteString("role", role);
                w.WritePropertyName("parts");
                w.WriteStartArray();
                w.WriteStartObject();
                w.WriteString("text", msg.Content ?? "");
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WritePropertyName("generationConfig");
            w.WriteStartObject();
            w.WriteNumber("temperature", Math.Clamp(request.Temperature, 0.0, 2.0));
            if (structuredJson)
                w.WriteString("responseMimeType", "application/json");
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static List<string> ParseModelList(string body)
    {
        var list = new List<string>();
        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("models", out JsonElement models) && models.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in models.EnumerateArray())
            {
                if (item.TryGetProperty("name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String)
                {
                    string name = nameEl.GetString()?.Trim() ?? "";
                    if (name.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                        name = name[7..];
                    if (name.Length > 0 && !list.Contains(name, StringComparer.OrdinalIgnoreCase))
                        list.Add(name);
                }
            }
        }
        return list;
    }

    private static string ExtractCandidateText(JsonElement root)
    {
        if (!root.TryGetProperty("candidates", out JsonElement candidates) ||
            candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() == 0)
            return "";
        JsonElement first = candidates[0];
        if (!first.TryGetProperty("content", out JsonElement content) ||
            !content.TryGetProperty("parts", out JsonElement parts) ||
            parts.ValueKind != JsonValueKind.Array)
            return "";

        var sb = new StringBuilder();
        foreach (JsonElement part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out JsonElement t) && t.ValueKind == JsonValueKind.String)
                sb.Append(t.GetString());
        }
        return sb.ToString();
    }
}

/// <summary>Local non-interactive CLI adapter for OpenAI Codex CLI and Google Gemini CLI.</summary>
internal static class AiCliAdapter
{
    public static string DefaultExecutable(AiProviderKind provider) => provider switch
    {
        AiProviderKind.CodexCli => "codex",
        AiProviderKind.GeminiCli => "gemini",
        _ => ""
    };

    public static async Task<AiProbeResult> ProbeAsync(
        IAiCliRunner runner,
        AiProfile profile,
        CancellationToken ct)
    {
        string exe = string.IsNullOrWhiteSpace(profile.CliExecutablePath)
            ? DefaultExecutable(profile.Provider)
            : profile.CliExecutablePath.Trim();

        AiCliProbeResult res = await runner.ProbeAsync(exe, ct).ConfigureAwait(false);
        if (!res.Found)
            return new AiProbeResult(false, Array.Empty<string>(), AiErrorKind.CliNotFound, res.ErrorMessage);

        return new AiProbeResult(true, [res.VersionText], AiErrorKind.None, Localization.T("Ai.Profile.ProbeCliOk", res.VersionText));
    }

    public static async Task<AiChatResult> StreamChatAsync(
        IAiCliRunner runner,
        AiChatRequest request,
        Action<string>? onDelta,
        TimeSpan timeout,
        CancellationToken ct)
    {
        string exe = string.IsNullOrWhiteSpace(request.CliExecutablePath)
            ? DefaultExecutable(request.Provider)
            : request.CliExecutablePath.Trim();

        var args = BuildArguments(request.Provider, request.Model);
        string stdinPrompt = FormatMessagesForStdin(request.Messages, jsonSchema: null);
        var invocation = new AiCliInvocation(exe, args, stdinPrompt, timeout);

        var full = new StringBuilder();
        string? streamError = null;

        AiCliRunResult run = await runner.RunAsync(invocation, line =>
        {
            string? chunk = ExtractEventText(request.Provider, line, out string? err);
            if (!string.IsNullOrEmpty(err))
                streamError = err;
            if (!string.IsNullOrEmpty(chunk))
            {
                full.Append(chunk);
                onDelta?.Invoke(chunk);
            }
        }, ct).ConfigureAwait(false);

        if (!run.Started)
            return new AiChatResult(false, "", AiErrorKind.CliNotFound, run.ErrorMessage);
        if (run.TimedOut)
            return new AiChatResult(false, full.ToString(), AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        if (run.ExitCode != 0)
        {
            string detail = !string.IsNullOrWhiteSpace(streamError)
                ? streamError
                : (!string.IsNullOrWhiteSpace(run.Stderr) ? run.Stderr.Trim() : run.Stdout.Trim());
            if (detail.Length > 300) detail = detail[..300];
            return new AiChatResult(false, full.ToString(), AiErrorKind.CliFailed, Localization.T("Ai.Err.CliFailed", run.ExitCode, detail));
        }

        if (full.Length == 0 && !string.IsNullOrWhiteSpace(run.Stdout))
        {
            string fallback = run.Stdout.Trim();
            full.Append(fallback);
            onDelta?.Invoke(fallback);
        }

        return new AiChatResult(true, full.ToString(), AiErrorKind.None, "");
    }

    public static async Task<AiChatResult> GenerateStructuredAsync(
        IAiCliRunner runner,
        AiChatRequest request,
        string jsonSchema,
        TimeSpan timeout,
        CancellationToken ct)
    {
        string exe = string.IsNullOrWhiteSpace(request.CliExecutablePath)
            ? DefaultExecutable(request.Provider)
            : request.CliExecutablePath.Trim();

        var args = BuildArguments(request.Provider, request.Model);
        string stdinPrompt = FormatMessagesForStdin(request.Messages, jsonSchema);
        var invocation = new AiCliInvocation(exe, args, stdinPrompt, timeout);

        var full = new StringBuilder();
        string? streamError = null;

        AiCliRunResult run = await runner.RunAsync(invocation, line =>
        {
            string? chunk = ExtractEventText(request.Provider, line, out string? err);
            if (!string.IsNullOrEmpty(err))
                streamError = err;
            if (!string.IsNullOrEmpty(chunk))
                full.Append(chunk);
        }, ct).ConfigureAwait(false);

        if (!run.Started)
            return new AiChatResult(false, "", AiErrorKind.CliNotFound, run.ErrorMessage);
        if (run.TimedOut)
            return new AiChatResult(false, "", AiErrorKind.Timeout, Localization.T("Ai.Err.Timeout"));
        if (run.ExitCode != 0)
        {
            string detail = !string.IsNullOrWhiteSpace(streamError)
                ? streamError
                : (!string.IsNullOrWhiteSpace(run.Stderr) ? run.Stderr.Trim() : run.Stdout.Trim());
            if (detail.Length > 300) detail = detail[..300];
            return new AiChatResult(false, "", AiErrorKind.CliFailed, Localization.T("Ai.Err.CliFailed", run.ExitCode, detail));
        }

        string raw = full.Length > 0 ? full.ToString() : run.Stdout;
        string normalized = AiLoreExtractor.UnwrapJsonText(raw);
        try
        {
            using JsonDocument parsed = JsonDocument.Parse(normalized);
            _ = parsed.RootElement;
            return new AiChatResult(true, normalized, AiErrorKind.None, "");
        }
        catch (JsonException ex)
        {
            return new AiChatResult(false, normalized, AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
    }

    internal static IReadOnlyList<string> BuildArguments(AiProviderKind provider, string? model)
    {
        var args = new List<string>();
        if (provider == AiProviderKind.CodexCli)
        {
            args.Add("exec");
            args.Add("--json");
            args.Add("--sandbox");
            args.Add("read-only");
            if (!string.IsNullOrWhiteSpace(model))
            {
                args.Add("-m");
                args.Add(model.Trim());
            }
            args.Add("-");
            return args;
        }

        // Gemini CLI headless mode: read long context via stdin, stream JSON events, no file writes.
        args.Add("-p");
        args.Add("Please respond strictly based on the input provided via stdin.");
        args.Add("--output-format");
        args.Add("stream-json");
        if (!string.IsNullOrWhiteSpace(model))
        {
            args.Add("-m");
            args.Add(model.Trim());
        }
        return args;
    }

    internal static string FormatMessagesForStdin(IReadOnlyList<AiChatMessage>? messages, string? jsonSchema)
    {
        var sb = new StringBuilder();
        if (messages != null)
        {
            foreach (AiChatMessage msg in messages)
            {
                string label = msg.Role?.ToLowerInvariant() switch
                {
                    "system" => "[SYSTEM]",
                    "assistant" => "[ASSISTANT]",
                    _ => "[USER]"
                };
                sb.AppendLine(label);
                sb.AppendLine(msg.Content ?? "");
                sb.AppendLine();
            }
        }

        if (!string.IsNullOrWhiteSpace(jsonSchema))
        {
            sb.AppendLine("[OUTPUT FORMAT REQUIREMENT]");
            sb.AppendLine("Return ONLY one valid JSON object matching the schema below. Do not add markdown code fences or extra commentary.");
            sb.AppendLine(jsonSchema);
        }
        return sb.ToString();
    }

    internal static string? ExtractEventText(AiProviderKind provider, string? rawLine, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrWhiteSpace(rawLine))
            return null;

        string trimmed = rawLine.Trim();
        if (!trimmed.StartsWith("{", StringComparison.Ordinal))
            return trimmed + "\n";

        try
        {
            using JsonDocument doc = JsonDocument.Parse(trimmed);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("type", out JsonElement typeEl) && typeEl.ValueKind == JsonValueKind.String)
            {
                string type = typeEl.GetString() ?? "";
                if (type.Equals("error", StringComparison.OrdinalIgnoreCase))
                {
                    if (root.TryGetProperty("message", out JsonElement m) && m.ValueKind == JsonValueKind.String)
                        errorMessage = m.GetString();
                    return null;
                }

                // Codex CLI: {"type":"item.completed","item":{"type":"agent_message","text":"..."}}
                if (type.Equals("item.completed", StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("item", out JsonElement item) &&
                    item.ValueKind == JsonValueKind.Object)
                {
                    if (item.TryGetProperty("type", out JsonElement itemType) &&
                        itemType.ValueKind == JsonValueKind.String &&
                        itemType.GetString()!.Equals("agent_message", StringComparison.OrdinalIgnoreCase) &&
                        item.TryGetProperty("text", out JsonElement itemText) &&
                        itemText.ValueKind == JsonValueKind.String)
                    {
                        return itemText.GetString();
                    }
                    return null;
                }

                // Codex CLI alternate: {"type":"agent_message","text":"..."}
                if (type.Equals("agent_message", StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("text", out JsonElement amText) &&
                    amText.ValueKind == JsonValueKind.String)
                {
                    return amText.GetString();
                }

                // Gemini CLI stream-json: {"type":"message","role":"assistant","content":"...","delta":true}
                if (type.Equals("message", StringComparison.OrdinalIgnoreCase))
                {
                    if (root.TryGetProperty("role", out JsonElement roleEl) &&
                        roleEl.ValueKind == JsonValueKind.String &&
                        roleEl.GetString()!.Equals("user", StringComparison.OrdinalIgnoreCase))
                        return null;
                    if (root.TryGetProperty("content", out JsonElement c) && c.ValueKind == JsonValueKind.String)
                        return c.GetString();
                }

                // Non-text lifecycle events are ignored cleanly.
                if (type is "thread.started" or "turn.started" or "turn.completed" or "init" or "result")
                {
                    if (type == "result" &&
                        root.TryGetProperty("response", out JsonElement resText) &&
                        resText.ValueKind == JsonValueKind.String)
                        return resText.GetString();
                    return null;
                }
            }

            // Gemini CLI single JSON: {"response":"..."}
            if (root.TryGetProperty("response", out JsonElement respEl) && respEl.ValueKind == JsonValueKind.String)
                return respEl.GetString();

            if (root.TryGetProperty("delta", out JsonElement deltaEl) && deltaEl.ValueKind == JsonValueKind.String)
                return deltaEl.GetString();

            return null;
        }
        catch (JsonException)
        {
            return trimmed + "\n";
        }
    }
}
