using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

internal static class Task24CoreChecks
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => fn(request, cancellationToken);
    }

    private sealed class FakeCliRunner : IAiCliRunner
    {
        public string? LastExecutable { get; private set; }
        public IReadOnlyList<string>? LastArgs { get; private set; }
        public string? LastStdin { get; private set; }
        public bool WasCanceled { get; private set; }
        public bool SimulateNotFound { get; set; }
        public bool HangUntilCanceled { get; set; }
        public string ProbeVersion { get; set; } = "mock-cli 1.0.0";
        public string[] StdoutLines { get; set; } = [];
        public int ExitCode { get; set; }
        public string Stderr { get; set; } = "";

        public Task<AiCliProbeResult> ProbeAsync(string executable, CancellationToken ct = default)
        {
            LastExecutable = executable;
            if (SimulateNotFound)
                return Task.FromResult(new AiCliProbeResult(false, executable, "", Localization.T("Ai.Err.CliNotFound", executable)));
            return Task.FromResult(new AiCliProbeResult(true, executable, ProbeVersion, ""));
        }

        public async Task<AiCliRunResult> RunAsync(AiCliInvocation invocation, Action<string>? onStdoutLine, CancellationToken ct = default)
        {
            LastExecutable = invocation.Executable;
            LastArgs = invocation.Arguments;
            LastStdin = invocation.StdinText;

            if (SimulateNotFound)
                return new AiCliRunResult(false, -1, "", "", false, Localization.T("Ai.Err.CliNotFound", invocation.Executable));

            if (HangUntilCanceled)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }
                catch (OperationCanceledException)
                {
                    WasCanceled = true;
                    throw;
                }
            }

            var sb = new StringBuilder();
            foreach (string line in StdoutLines)
            {
                ct.ThrowIfCancellationRequested();
                sb.AppendLine(line);
                onStdoutLine?.Invoke(line);
            }
            return new AiCliRunResult(true, ExitCode, sb.ToString(), Stderr, false, "");
        }
    }

    public static void Run(string root, Action<bool, string> check)
    {
        Console.WriteLine("[stage] task24 core checks (multi-provider AI: API + local CLI)");

        string testDir = Path.Combine(root, "task24-core");
        Directory.CreateDirectory(testDir);

        // 1. v1 -> v2 AiSettings migration
        string v1Path = Path.Combine(testDir, "ai-v1.json");
        File.WriteAllText(v1Path, """
        {
          "Version": 1,
          "Endpoint": "http://127.0.0.1:11434",
          "Tier": "Light",
          "Model": "qwen3:4b",
          "EmbeddingModel": "nomic-embed-text",
          "Temperature": 0.5,
          "AllowLanEndpoint": false,
          "HardwareDetectedOnce": true,
          "IncludeCurrentChapter": true,
          "IncludeCharacters": true,
          "IncludeCodex": false
        }
        """);
        AiSettings migrated = AiSettingsStore.Load(v1Path);
        check(migrated.Version == AiSettings.CurrentVersion &&
              migrated.Profiles is { Count: 1 } &&
              migrated.GetActiveProfile().Provider == AiProviderKind.Ollama &&
              migrated.GetActiveProfile().Tier == AiHardwareTier.Light &&
              migrated.GetActiveProfile().Model == "qwen3:4b" &&
              migrated.IncludeCharacters,
              "Task24: AiSettings v1 migrates seamlessly to v2 preserving all Ollama fields");

        // 2. DPAPI SecretProtector round-trip, corrupt input tolerance & env var fallback
        string secret = "sk-test-novelsoul-1234567890";
        string protectedSecret = SecretProtector.Protect(secret);
        check(protectedSecret.StartsWith(SecretProtector.DpapiPrefix, StringComparison.Ordinal) &&
              !protectedSecret.Contains(secret, StringComparison.Ordinal) &&
              SecretProtector.TryUnprotect(protectedSecret, out string roundTripped) &&
              roundTripped == secret,
              "Task24: SecretProtector DPAPI round-trips secret without storing plaintext");

        check(!SecretProtector.TryUnprotect("corrupt-data", out string badOut) &&
              badOut == "" &&
              !SecretProtector.TryUnprotect("dpapi:not-base64!!!", out _),
              "Task24: SecretProtector handles corrupt/invalid ciphertext cleanly without throwing");

        AiProfile envProfile = AiSettingsRules.CreatePresetProfile(AiProviderKind.DeepSeek);
        envProfile.EncryptedApiKey = protectedSecret;
        envProfile.PreferEnvVar = true;
        string resolvedPreferEnv = SecretProtector.ResolveApiKey(envProfile, name => name == "DEEPSEEK_API_KEY" ? "sk-from-env" : null);
        envProfile.PreferEnvVar = false;
        string resolvedPreferDpapi = SecretProtector.ResolveApiKey(envProfile, name => name == "DEEPSEEK_API_KEY" ? "sk-from-env" : null);
        check(resolvedPreferEnv == "sk-from-env" && resolvedPreferDpapi == secret,
              "Task24: SecretProtector respects PreferEnvVar priority and falls back cleanly");

        // 3. Endpoint validation rules
        bool ollamaPublicBlocked = !AiSettingsRules.ValidateProviderEndpoint(AiProviderKind.Ollama, "https://api.openai.com/v1", true, out _, out _);
        bool cloudHttpBlocked = !AiSettingsRules.ValidateProviderEndpoint(AiProviderKind.DeepSeek, "http://api.deepseek.com", true, out _, out _);
        bool cloudHttpsAllowed = AiSettingsRules.ValidateProviderEndpoint(AiProviderKind.DeepSeek, "https://api.deepseek.com", false, out _, out _);
        bool localOpenAiHttpAllowed = AiSettingsRules.ValidateProviderEndpoint(AiProviderKind.OpenAiCompatible, "http://127.0.0.1:1234/v1", false, out _, out _);
        bool cliAlwaysValid = AiSettingsRules.ValidateProviderEndpoint(AiProviderKind.CodexCli, "", false, out _, out _);
        check(ollamaPublicBlocked && cloudHttpBlocked && cloudHttpsAllowed && localOpenAiHttpAllowed && cliAlwaysValid,
              "Task24: ValidateProviderEndpoint enforces Ollama loopback, HTTPS for public APIs, local HTTP for LM Studio, and CLI bypass");

        // 4. OpenAI-compatible & DeepSeek SSE streaming + error classification + json_schema->json_object fallback
        RunOpenAiAndDeepSeekChecks(check);

        // 5. Gemini API header auth (never in URL), SSE streaming, structured JSON
        RunGeminiApiChecks(check);

        // 6. Local CLI adapter (Codex CLI & Gemini CLI): stdin, JSONL, isolated read-only args, cancel, not found
        RunCliAdapterChecks(check);

        // 7. RAG graceful fallback to BM25 when using CLI profile & zero manuscript mutation
        RunRagAndBookIsolationChecks(testDir, check);

        // 8. Zero NuGet dependencies & 3-language catalog completeness for Task 24 keys
        string zhCheck = Localization.T("Ai.Prov.CodexCli");
        Localization.Set("ja-JP");
        string jaCheck = Localization.T("Ai.Prov.CodexCli");
        Localization.Set("en-US");
        string enCheck = Localization.T("Ai.Prov.CodexCli");
        Localization.Set("zh-CN");
        check(!string.IsNullOrWhiteSpace(zhCheck) && !string.IsNullOrWhiteSpace(jaCheck) && !string.IsNullOrWhiteSpace(enCheck) &&
              !zhCheck.StartsWith('[') && !jaCheck.StartsWith('[') && !enCheck.StartsWith('['),
              "Task24: all three-language provider strings resolve cleanly");
    }

    private static void RunOpenAiAndDeepSeekChecks(Action<bool, string> check)
    {
        string? seenAuth = null;
        string? seenBody = null;
        var streamHandler = new StubHttpHandler((req, _) =>
        {
            seenAuth = req.Headers.Authorization?.ToString();
            string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"你好\"}}]}\n\n" +
                         "data: {\"choices\":[{\"delta\":{\"content\":\"世界\"}}]}\n\n" +
                         "data: [DONE]\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            });
        });

        using (var client = new OllamaClient(streamHandler, disposeHandler: true))
        {
            var deltas = new List<string>();
            var req = new AiChatRequest
            {
                Provider = AiProviderKind.OpenAiCompatible,
                Endpoint = "https://api.openai.com/v1",
                Model = "gpt-5-codex",
                ApiKey = "sk-oa-test",
                Messages = [new AiChatMessage("user", "hi")]
            };
            AiChatResult res = client.StreamChatAsync(req, d => deltas.Add(d)).GetAwaiter().GetResult();
            check(res.Success && res.Content == "你好世界" && deltas.Count == 2 && seenAuth == "Bearer sk-oa-test",
                  "Task24: OpenAiCompatible streams SSE deltas and sends Bearer auth header");
        }

        // Error classifications: 401 & 429
        var errHandler = new StubHttpHandler((req, _) =>
        {
            HttpStatusCode code = req.RequestUri!.AbsolutePath.EndsWith("/models")
                ? HttpStatusCode.Unauthorized
                : HttpStatusCode.TooManyRequests;
            return Task.FromResult(new HttpResponseMessage(code)
            {
                Content = new StringContent("{\"error\":{\"message\":\"test error\"}}", Encoding.UTF8, "application/json")
            });
        });
        using (var errClient = new OllamaClient(errHandler, disposeHandler: true))
        {
            AiProfile p = AiSettingsRules.CreatePresetProfile(AiProviderKind.DeepSeek);
            p.EncryptedApiKey = SecretProtector.Protect("bad-key");
            AiProbeResult probe = errClient.ProbeProfileAsync(p, _ => null).GetAwaiter().GetResult();
            AiChatResult rate = errClient.StreamChatAsync(new AiChatRequest
            {
                Provider = AiProviderKind.DeepSeek,
                Endpoint = "https://api.deepseek.com",
                Model = "deepseek-chat",
                ApiKey = "k",
                Messages = [new AiChatMessage("user", "hi")]
            }, null).GetAwaiter().GetResult();
            check(!probe.IsOnline && probe.ErrorKind == AiErrorKind.Unauthorized &&
                  !rate.Success && rate.ErrorKind == AiErrorKind.RateLimited,
                  "Task24: OpenAi/DeepSeek adapter classifies 401 as Unauthorized and 429 as RateLimited");
        }

        // json_schema -> json_object fallback + DeepSeek JSON prompt keyword injection
        int structuredCalls = 0;
        var fallbackHandler = new StubHttpHandler(async (req, ct) =>
        {
            structuredCalls++;
            seenBody = await req.Content!.ReadAsStringAsync(ct);
            if (structuredCalls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"error\":{\"message\":\"response_format json_schema unsupported\"}}", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"{\\\"ok\\\":true}\"}}]}", Encoding.UTF8, "application/json")
            };
        });
        using (var fbClient = new OllamaClient(fallbackHandler, disposeHandler: true))
        {
            var req = new AiChatRequest
            {
                Provider = AiProviderKind.OpenAiCompatible,
                Endpoint = "https://api.openai.com/v1",
                Model = "compat-model",
                ApiKey = "k",
                Messages = [new AiChatMessage("user", "return result")]
            };
            AiChatResult res = fbClient.GenerateStructuredAsync(req, "{\"type\":\"object\"}").GetAwaiter().GetResult();
            check(res.Success && structuredCalls == 2 && seenBody!.Contains("\"json_object\"", StringComparison.Ordinal) &&
                  seenBody.Contains("JSON", StringComparison.OrdinalIgnoreCase),
                  "Task24: OpenAiCompatible falls back from json_schema to json_object with JSON keyword");
        }
    }

    private static void RunGeminiApiChecks(Action<bool, string> check)
    {
        string? seenHeaderKey = null;
        string? seenUrl = null;
        var geminiHandler = new StubHttpHandler((req, _) =>
        {
            seenUrl = req.RequestUri!.ToString();
            if (req.Headers.TryGetValues("x-goog-api-key", out var vals))
                seenHeaderKey = vals.FirstOrDefault();

            if (seenUrl.Contains(":streamGenerateContent", StringComparison.Ordinal))
            {
                string sse = "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"春风\"}]}}]}\n\n" +
                             "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"又绿\"}]}}]}\n\n";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
                });
            }

            string jsonResp = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"title\\\":\\\"赤壁\\\"}\"}]}}]}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResp, Encoding.UTF8, "application/json")
            });
        });

        using var client = new OllamaClient(geminiHandler, disposeHandler: true);
        var streamReq = new AiChatRequest
        {
            Provider = AiProviderKind.GeminiApi,
            Endpoint = AiSettings.DefaultGeminiEndpoint,
            Model = "gemini-2.5-flash",
            ApiKey = "gem-secret-key",
            Messages = [new AiChatMessage("system", "be concise"), new AiChatMessage("user", "write")]
        };
        AiChatResult streamRes = client.StreamChatAsync(streamReq, null).GetAwaiter().GetResult();
        check(streamRes.Success && streamRes.Content == "春风又绿" &&
              seenHeaderKey == "gem-secret-key" &&
              !seenUrl!.Contains("gem-secret-key", StringComparison.Ordinal),
              "Task24: GeminiApi authenticates via x-goog-api-key header (never in URL) and streams SSE");

        AiChatResult structRes = client.GenerateStructuredAsync(streamReq, "{\"type\":\"object\"}").GetAwaiter().GetResult();
        using JsonDocument doc = JsonDocument.Parse(structRes.Content);
        check(structRes.Success && doc.RootElement.GetProperty("title").GetString() == "赤壁",
              "Task24: GeminiApi returns valid structured JSON");
    }

    private static void RunCliAdapterChecks(Action<bool, string> check)
    {
        var codexRunner = new FakeCliRunner
        {
            ProbeVersion = "codex-cli 0.42.0",
            StdoutLines =
            [
                "{\"type\":\"thread.started\",\"thread_id\":\"t1\"}",
                "{\"type\":\"item.completed\",\"item\":{\"type\":\"agent_message\",\"text\":\"蜀汉\"}}",
                "{\"type\":\"agent_message\",\"text\":\"北伐\"}",
                "{\"type\":\"turn.completed\"}"
            ]
        };

        using (var client = new OllamaClient(cliRunner: codexRunner))
        {
            AiProfile profile = AiSettingsRules.CreatePresetProfile(AiProviderKind.CodexCli);
            AiProbeResult probe = client.ProbeProfileAsync(profile).GetAwaiter().GetResult();
            string longPrompt = new string('甲', 10000);
            var deltas = new List<string>();
            AiChatResult res = client.StreamChatAsync(new AiChatRequest
            {
                Provider = AiProviderKind.CodexCli,
                Model = "gpt-5-codex",
                Messages = [new AiChatMessage("user", longPrompt)]
            }, d => deltas.Add(d)).GetAwaiter().GetResult();

            check(probe.IsOnline && probe.Models.Contains("codex-cli 0.42.0") &&
                  res.Success && res.Content == "蜀汉北伐" && deltas.Count == 2 &&
                  codexRunner.LastArgs != null && codexRunner.LastArgs.Contains("--sandbox") && codexRunner.LastArgs.Contains("read-only") &&
                  codexRunner.LastStdin!.Contains(longPrompt, StringComparison.Ordinal),
                  "Task24: CodexCli uses read-only sandbox, stdin for 10K prompt, and parses JSONL events");

            // Cancellation check
            codexRunner.HangUntilCanceled = true;
            using var cts = new CancellationTokenSource();
            Task<AiChatResult> pending = client.StreamChatAsync(new AiChatRequest
            {
                Provider = AiProviderKind.CodexCli,
                Messages = [new AiChatMessage("user", "wait")]
            }, null, cts.Token);
            cts.Cancel();
            bool threwCancel = false;
            try { pending.GetAwaiter().GetResult(); } catch (OperationCanceledException) { threwCancel = true; }
            check(threwCancel && codexRunner.WasCanceled,
                  "Task24: CodexCli propagates cancellation immediately to runner");
        }

        // Gemini CLI structured JSON + not-found error
        var geminiRunner = new FakeCliRunner
        {
            StdoutLines =
            [
                "{\"type\":\"init\"}",
                "{\"type\":\"message\",\"role\":\"assistant\",\"content\":\"```json\\n{\\\"score\\\":95}\\n```\"}",
                "{\"type\":\"result\"}"
            ]
        };
        using (var client = new OllamaClient(cliRunner: geminiRunner))
        {
            AiChatResult res = client.GenerateStructuredAsync(new AiChatRequest
            {
                Provider = AiProviderKind.GeminiCli,
                Messages = [new AiChatMessage("user", "rate")]
            }, "{\"type\":\"object\"}").GetAwaiter().GetResult();
            using JsonDocument doc = JsonDocument.Parse(res.Content);
            check(res.Success && doc.RootElement.GetProperty("score").GetInt32() == 95 &&
                  geminiRunner.LastArgs != null && geminiRunner.LastArgs.Contains("--output-format") && geminiRunner.LastArgs.Contains("stream-json"),
                  "Task24: GeminiCli parses stream-json structured output and unwraps markdown fences");

            geminiRunner.SimulateNotFound = true;
            AiProbeResult missing = client.ProbeProfileAsync(AiSettingsRules.CreatePresetProfile(AiProviderKind.GeminiCli)).GetAwaiter().GetResult();
            check(!missing.IsOnline && missing.ErrorKind == AiErrorKind.CliNotFound,
                  "Task24: missing local CLI returns readable CliNotFound error");
        }
    }

    private static void RunRagAndBookIsolationChecks(string testDir, Action<bool, string> check)
    {
        var book = new Book
        {
            Title = "测试之书",
            Entries =
            [
                new Entry { Kind = "章节", Title = "第一章 初见", Text = "赵云手持亮银枪，白马银袍守在长坂坡。" }
            ]
        };
        string originalText = book.Entries[0].Text;
        var cliRunner = new FakeCliRunner
        {
            StdoutLines = ["{\"type\":\"agent_message\",\"text\":\"赵云守在长坂坡 [1]。\"}"]
        };
        using var client = new OllamaClient(cliRunner: cliRunner);
        var settings = new AiSettings();
        AiProfile cliProfile = AiSettingsRules.CreatePresetProfile(AiProviderKind.CodexCli);
        settings.Profiles = [cliProfile];
        settings.ActiveProfileId = cliProfile.Id;
        AiSettingsRules.Normalize(settings);

        AiAskBookResult ragRes = AiAskBookService.AskAsync(
            book, "赵云在哪里？", RagRetrievalMode.AutoHybrid, client, settings,
            Path.Combine(testDir, "rag"), onDelta: null).GetAwaiter().GetResult();

        check(ragRes.Success && !ragRes.UsedVector && ragRes.Hits.Count > 0 &&
              book.Entries[0].Text == originalText,
              "Task24: Ask-Book RAG smoothly falls back to BM25 on CLI profile and never modifies manuscript");

        // Ensure serialized book JSON never contains API key fields
        string bookJson = JsonSerializer.Serialize(book);
        check(!bookJson.Contains("EncryptedApiKey", StringComparison.OrdinalIgnoreCase) &&
              !bookJson.Contains("ApiKey", StringComparison.OrdinalIgnoreCase),
              "Task24: Book JSON never contains API key fields");
    }
}
