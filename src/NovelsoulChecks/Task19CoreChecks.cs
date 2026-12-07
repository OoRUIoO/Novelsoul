using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 7 (DSH-Task-19) core checks:
/// - Multi-encoding TXT smart import (UTF-8 BOM, strict UTF-8, UTF-16 LE/BE, GB18030/GBK, Shift-JIS)
/// - Stray '\0' cleanup &amp; binary rejection (while legacy ManuscriptText.ReadChapter stays strict)
/// - Multi-format webnovel chapter splitting (volume prefixes, 第X章, 序章/番外, Chapter N, prelude, fallback)
/// - 3-tier hardware presets, nvidia-smi parsing, endpoint security validation, atomic AiSettingsStore
/// - OllamaClient (Mock HttpMessageHandler): /api/tags, /api/chat streaming, JSON Schema format, mid-stream cancel, errors
/// - AiContextBuilder per-book isolation &amp; strict character budget enforcement
/// </summary>
public static class Task19CoreChecks
{
    static Task19CoreChecks()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task19");
        Directory.CreateDirectory(folder);

        RunTxtImporterChecks(folder, check);
        RunAiSettingsAndHardwareChecks(folder, check);
        RunOllamaClientChecks(check);
        RunAiContextIsolationChecks(check);
    }

    private static void RunTxtImporterChecks(string folder, Action<bool, string> check)
    {
        // 1. Legacy ManuscriptText.ReadChapter still rejects '\0' and malformed UTF-8
        string nullFile = Path.Combine(folder, "legacy-null.txt");
        File.WriteAllText(nullFile, "第一章\n有空字符\0正文", new UTF8Encoding(false));
        bool legacyRejectedNull = false;
        try { ManuscriptText.ReadChapter(nullFile); }
        catch (InvalidDataException) { legacyRejectedNull = true; }
        check(legacyRejectedNull, "Task 19: legacy ManuscriptText.ReadChapter still rejects files with null characters");

        // 2. Multi-encoding auto-detection: UTF-8 BOM, strict UTF-8, UTF-16 LE, UTF-16 BE, GB18030(GBK), Shift-JIS
        string sampleZh = "卷一 卷土重来 第1章 人生无常\r\n风从街角吹过，少年握紧木剑。\r\n\r\n卷一 卷土重来 第2章 来龙去脉\r\n旧城灯火渐起。";
        string sampleJa = "プロローグ\r\n春の風が静かに吹いていた。\r\n\r\n第1話 旅立ちの朝\r\n少年は古い地図を手に取った。";

        var utf8BomPreview = TxtBookImporter.ParseBytes(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sampleZh)).ToArray(), "测试书");
        check(utf8BomPreview.DetectedEncoding == "UTF-8 (BOM)" &&
              utf8BomPreview.Chapters.Count == 2 &&
              utf8BomPreview.Chapters[0].Title == "卷一 卷土重来 第1章 人生无常" &&
              utf8BomPreview.Chapters[1].Text.Contains("旧城灯火渐起"),
            "Task 19: UTF-8 BOM decodes cleanly and splits volume-prefixed webnovel chapters");

        var strictUtf8Preview = TxtBookImporter.ParseBytes(Encoding.UTF8.GetBytes(sampleZh), "测试书");
        check(strictUtf8Preview.DetectedEncoding == "UTF-8" && strictUtf8Preview.Chapters.Count == 2,
            "Task 19: strict UTF-8 without BOM decodes cleanly");

        byte[] utf16LeBytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(sampleZh)).ToArray();
        var utf16LePreview = TxtBookImporter.ParseBytes(utf16LeBytes, "测试书");
        check(utf16LePreview.DetectedEncoding == "UTF-16 LE" &&
              utf16LePreview.Chapters.Count == 2 &&
              utf16LePreview.Chapters[0].Text.Contains("少年握紧木剑"),
            "Task 19: UTF-16 LE with BOM decodes cleanly");

        byte[] utf16BeBytes = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(sampleZh)).ToArray();
        var utf16BePreview = TxtBookImporter.ParseBytes(utf16BeBytes, "测试书");
        check(utf16BePreview.DetectedEncoding == "UTF-16 BE" && utf16BePreview.Chapters.Count == 2,
            "Task 19: UTF-16 BE with BOM decodes cleanly");

        byte[] gbkBytes = Encoding.GetEncoding("GB18030").GetBytes(sampleZh);
        var gbkPreview = TxtBookImporter.ParseBytes(gbkBytes, "测试书");
        check(gbkPreview.DetectedEncoding == "GB18030" &&
              gbkPreview.Chapters.Count == 2 &&
              gbkPreview.Chapters[0].Title == "卷一 卷土重来 第1章 人生无常" &&
              gbkPreview.Chapters[1].Text.Contains("旧城灯火渐起"),
            "Task 19: GB18030 (GBK) auto-detects and decodes Chinese webnovel cleanly");

        byte[] sjisBytes = Encoding.GetEncoding(932).GetBytes(sampleJa);
        var sjisPreview = TxtBookImporter.ParseBytes(sjisBytes, "異世界記");
        check(sjisPreview.DetectedEncoding == "Shift-JIS" &&
              sjisPreview.Chapters.Count == 2 &&
              sjisPreview.Chapters[0].Title == "プロローグ" &&
              sjisPreview.Chapters[1].Title == "第1話 旅立ちの朝" &&
              sjisPreview.Chapters[1].Text.Contains("古い地図"),
            "Task 19: Shift-JIS auto-detects without GB18030 mojibake and splits Japanese chapters");

        // 3. Stray '\0' cleanup & reporting
        byte[] dirtyUtf8 = Encoding.UTF8.GetBytes("第1章 初遇\r\n少年推开\0旧门，\0看见\0火光。");
        var cleanedPreview = TxtBookImporter.ParseBytes(dirtyUtf8, "脏字符测试");
        check(cleanedPreview.CleanedNullCount == 3 &&
              cleanedPreview.Chapters.Count == 1 &&
              !cleanedPreview.Chapters[0].Text.Contains('\0') &&
              cleanedPreview.Chapters[0].Text == "少年推开旧门，看见火光。",
            "Task 19: stray null bytes are stripped cleanly and reported via CleanedNullCount");

        // 4. Binary file rejection (PNG magic, PE magic, high control-byte binary blob)
        bool pngRejected = false;
        try { TxtBookImporter.ParseBytes(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 }, "img.txt"); }
        catch (InvalidDataException) { pngRejected = true; }

        bool ctrlRejected = false;
        byte[] binaryBlob = Enumerable.Range(0, 128).Select(i => (byte)(i % 32)).ToArray();
        try { TxtBookImporter.ParseBytes(binaryBlob, "bin.txt"); }
        catch (InvalidDataException) { ctrlRejected = true; }
        check(pngRejected && ctrlRejected, "Task 19: binary files (magic headers and control-byte blobs) are rejected");

        // 5. Chapter splitting edge cases: prelude text, special chapters, English chapters, no-heading fallback
        string mixedNovel =
            "这是一段放在全书最前面的作者寄语与世界观简介，绝不能丢失。\r\n\r\n" +
            "楔子 寒夜\r\n雪落无声。\r\n\r\n" +
            "第一章 启程\r\n他背上行囊。\r\n\r\n" +
            "Chapter 2: The Harbor\r\nMist rolled across the pier.\r\n\r\n" +
            "番外一 旧信\r\n泛黄的信纸。";
        var mixedPreview = TxtBookImporter.ParseBytes(Encoding.UTF8.GetBytes(mixedNovel), "混合卷");
        check(mixedPreview.Chapters.Count == 5 &&
              mixedPreview.Chapters[0].Title == "序章 / 引言" &&
              mixedPreview.Chapters[0].Text.Contains("绝不能丢失") &&
              mixedPreview.Chapters[1].Title == "楔子 寒夜" &&
              mixedPreview.Chapters[2].Title == "第一章 启程" &&
              mixedPreview.Chapters[3].Title == "Chapter 2: The Harbor" &&
              mixedPreview.Chapters[4].Title == "番外一 旧信",
            "Task 19: prelude text, special chapters, Chinese/English chapters all split accurately without dropping text");

        string noHeadingText = "这是一篇没有章节标题的短篇小说。\r\n第二段依然属于正文。";
        var singlePreview = TxtBookImporter.ParseBytes(Encoding.UTF8.GetBytes(noHeadingText), "短篇集");
        check(singlePreview.Chapters.Count == 1 &&
              singlePreview.Chapters[0].Title == "短篇集" &&
              singlePreview.Chapters[0].Text.Contains("第二段依然属于正文"),
            "Task 19: TXT without chapter headings falls back to a single chapter named after the file");

        // 6. Self-contained synthetic 50-chapter volume-prefixed webnovel check with 8 stray null bytes
        string syntheticSample = Path.Combine(folder, "synthetic-50ch-webnovel.txt");
        var sb = new StringBuilder();
        for (int ch = 1; ch <= 50; ch++)
        {
            int vol = ((ch - 1) / 25) + 1;
            string volName = vol == 1 ? "卷一 风起云涌" : "卷二 长风破浪";
            sb.AppendLine($"{volName} 第{ch}章 旅途见闻{ch}");
            sb.Append($"第{ch}章正文第一段，风雪夜行至青石渡口。");
            if (ch <= 8) sb.Append('\0');
            sb.AppendLine($"第{ch}章正文第二段，灯火摇曳映长街。");
            sb.AppendLine();
        }
        byte[] syntheticBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
        File.WriteAllBytes(syntheticSample, syntheticBytes);

        var syntheticPreview = TxtBookImporter.ParseFile(syntheticSample);
        check(syntheticPreview.CleanedNullCount == 8 &&
              syntheticPreview.Chapters.Count == 50 &&
              syntheticPreview.Chapters[0].Title.Contains("第1章") &&
              syntheticPreview.Chapters[^1].Title.Contains("第50章"),
            "Task 19: synthetic 50-chapter webnovel sample cleans 8 stray nulls and splits all 50 volume-prefixed chapters");
    }

    private static void RunAiSettingsAndHardwareChecks(string folder, Action<bool, string> check)
    {
        // 1. 3-tier presets
        var light = AiSettingsRules.GetPreset(AiHardwareTier.Light);
        var std = AiSettingsRules.GetPreset(AiHardwareTier.Standard);
        var enh = AiSettingsRules.GetPreset(AiHardwareTier.Enhanced);
        check(light.RecommendedModel == "qwen3:4b" && light.FallbackModel == "qwen3:1.7b" && light.ContextBudgetChars == 4096 &&
              std.RecommendedModel == "qwen3:8b" && std.ContextBudgetChars == 8192 &&
              enh.RecommendedModel == "qwen3:14b" && enh.ContextBudgetChars == 16384,
            "Task 19: Light/Standard/Enhanced hardware presets map to exact Qwen3 models and context budgets");

        // 2. nvidia-smi parser & tier recommendation
        (string? gpuName, int? vram) = AiHardwareDetector.ParseNvidiaSmiOutput("NVIDIA GeForce RTX 4060 Laptop GPU, 8188\n");
        check(gpuName == "NVIDIA GeForce RTX 4060 Laptop GPU" && vram == 8188 &&
              AiHardwareDetector.RecommendTier(vram, 16384) == AiHardwareTier.Standard &&
              AiHardwareDetector.RecommendTier(4096, 16384) == AiHardwareTier.Light &&
              AiHardwareDetector.RecommendTier(null, 16384) == AiHardwareTier.Light &&
              AiHardwareDetector.RecommendTier(16384, 32768) == AiHardwareTier.Enhanced,
            "Task 19: hardware detector parses nvidia-smi output and recommends accurate tiers");

        // 3. Endpoint security validation
        bool loopbackOk = AiSettingsRules.ValidateEndpoint("http://127.0.0.1:11434", false, out _, out _) &&
                          AiSettingsRules.ValidateEndpoint("http://localhost:11434", false, out _, out _) &&
                          AiSettingsRules.ValidateEndpoint("http://[::1]:11434", false, out _, out _);
        bool lanBlockedByDefault = !AiSettingsRules.ValidateEndpoint("http://192.168.1.50:11434", false, out _, out _);
        bool lanAllowedWhenOptIn = AiSettingsRules.ValidateEndpoint("http://192.168.1.50:11434", true, out _, out _);
        bool publicAlwaysBlocked = !AiSettingsRules.ValidateEndpoint("https://api.openai.com", false, out _, out _) &&
                                   !AiSettingsRules.ValidateEndpoint("https://api.openai.com", true, out _, out _) &&
                                   !AiSettingsRules.ValidateEndpoint("http://8.8.8.8:11434", true, out _, out _);
        bool badSchemeBlocked = !AiSettingsRules.ValidateEndpoint("ftp://127.0.0.1:11434", true, out _, out _) &&
                                !AiSettingsRules.ValidateEndpoint("file:///C:/Windows", true, out _, out _);
        check(loopbackOk && lanBlockedByDefault && lanAllowedWhenOptIn && publicAlwaysBlocked && badSchemeBlocked,
            "Task 19: endpoint validator allows loopback, gates LAN on opt-in, and blocks public/non-http(s) URLs");

        // 4. Atomic persistence & BookStore ignores ai-settings.json
        string shelfDir = Path.Combine(folder, "shelf-flat");
        var flatStore = new BookStore(shelfDir);
        var cfg = new AiSettings { Tier = AiHardwareTier.Enhanced, Model = "qwen3:14b", Temperature = 0.5, AllowLanEndpoint = true };
        AiSettingsStore.Save(flatStore.AiSettingsPath, cfg);
        var reloadedCfg = AiSettingsStore.Load(flatStore.AiSettingsPath);
        var loadErrors = new List<string>();
        flatStore.Load(loadErrors);
        check(reloadedCfg.Tier == AiHardwareTier.Enhanced && reloadedCfg.Model == "qwen3:14b" &&
              Math.Abs(reloadedCfg.Temperature - 0.5) < 0.001 && reloadedCfg.AllowLanEndpoint &&
              loadErrors.Count == 0,
            "Task 19: AiSettingsStore persists cleanly and BookStore.Load ignores ai-settings.json");
    }

    private static void RunOllamaClientChecks(Action<bool, string> check)
    {
        // 1. /api/tags probe
        using (var probeClient = new OllamaClient(new FuncHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/tags")
            {
                const string json = """{"models":[{"name":"qwen3:8b"},{"name":"qwen3:4b"}]}""";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        })))
        {
            AiProbeResult res = probeClient.ProbeAsync("http://127.0.0.1:11434").GetAwaiter().GetResult();
            check(res.IsOnline && res.ErrorKind == AiErrorKind.None &&
                  res.Models.SequenceEqual(new[] { "qwen3:8b", "qwen3:4b" }),
                "Task 19: OllamaClient.ProbeAsync parses /api/tags online status and installed models");
        }

        // 2. /api/chat NDJSON streaming
        using (var streamClient = new OllamaClient(new FuncHttpHandler((req, _) =>
        {
            string ndjson =
                "{\"message\":{\"role\":\"assistant\",\"content\":\"北境\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\"风雪\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\"渐起。\"},\"done\":true}\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
            });
        })))
        {
            var chunks = new List<string>();
            var req = new AiChatRequest
            {
                Model = "qwen3:8b",
                Messages = { new AiChatMessage("user", "描述北境") }
            };
            AiChatResult res = streamClient.StreamChatAsync(req, d => chunks.Add(d)).GetAwaiter().GetResult();
            check(res.Success && chunks.Count == 3 && res.Content == "北境风雪渐起。",
                "Task 19: OllamaClient.StreamChatAsync streams NDJSON chunks and concatenates full reply");
        }

        // 3. JSON Schema structured output
        string? capturedPayload = null;
        using (var structClient = new OllamaClient(new FuncHttpHandler(async (req, ct) =>
        {
            capturedPayload = await req.Content!.ReadAsStringAsync(ct);
            const string respJson = """{"message":{"role":"assistant","content":"{\"name\":\"林岚\",\"role\":\"守夜人\"}"},"done":true}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respJson, Encoding.UTF8, "application/json")
            };
        })))
        {
            const string schema = """{"type":"object","properties":{"name":{"type":"string"},"role":{"type":"string"}},"required":["name"]}""";
            var req = new AiChatRequest { Model = "qwen3:8b", Messages = { new AiChatMessage("user", "提取角色") } };
            AiChatResult res = structClient.GenerateStructuredAsync(req, schema).GetAwaiter().GetResult();
            bool hasFormatInPayload = false;
            if (capturedPayload != null)
            {
                using JsonDocument sent = JsonDocument.Parse(capturedPayload);
                hasFormatInPayload = sent.RootElement.TryGetProperty("format", out JsonElement fmt) &&
                                     fmt.TryGetProperty("type", out JsonElement t) && t.GetString() == "object";
            }
            check(res.Success && hasFormatInPayload && res.Content.Contains("林岚") && res.Content.Contains("守夜人"),
                "Task 19: OllamaClient.GenerateStructuredAsync transmits JSON Schema format and validates JSON content");
        }

        // 4. Mid-stream CancellationToken cancels immediately and throws OperationCanceledException
        using (var cancelClient = new OllamaClient(new FuncHttpHandler((req, _) =>
        {
            string ndjson =
                "{\"message\":{\"role\":\"assistant\",\"content\":\"第一段\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\"第二段\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\"不应到达\"},\"done\":true}\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
            });
        })))
        {
            using var cts = new CancellationTokenSource();
            var received = new List<string>();
            bool threwCanceled = false;
            try
            {
                cancelClient.StreamChatAsync(
                    new AiChatRequest { Model = "qwen3:8b", Messages = { new AiChatMessage("user", "测试取消") } },
                    delta =>
                    {
                        received.Add(delta);
                        if (received.Count == 1) cts.Cancel();
                    },
                    cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                threwCanceled = true;
            }
            check(threwCanceled && received.Count == 1 && received[0] == "第一段",
                "Task 19: mid-stream CancellationToken aborts immediately and throws OperationCanceledException");
        }

        // 5. Error classifications: ConnectionRefused, 404 ModelNotFound, Timeout
        using (var refusedClient = new OllamaClient(new FuncHttpHandler((_, _) =>
            throw new HttpRequestException("Connection refused", new SocketException((int)SocketError.ConnectionRefused)))))
        {
            AiProbeResult res = refusedClient.ProbeAsync("http://127.0.0.1:11434").GetAwaiter().GetResult();
            check(!res.IsOnline && res.ErrorKind == AiErrorKind.ConnectionRefused && !string.IsNullOrWhiteSpace(res.Message),
                "Task 19: ConnectionRefused returns readable offline error classification");
        }

        using (var notFoundClient = new OllamaClient(new FuncHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""{"error":"model 'qwen3:8b' not found, try pulling it first"}""", Encoding.UTF8, "application/json")
            }))))
        {
            AiChatResult res = notFoundClient.StreamChatAsync(
                new AiChatRequest { Model = "qwen3:8b", Messages = { new AiChatMessage("user", "hi") } },
                null).GetAwaiter().GetResult();
            check(!res.Success && res.ErrorKind == AiErrorKind.ModelNotFound &&
                  res.ErrorMessage.Contains("ollama pull qwen3:8b", StringComparison.Ordinal),
                "Task 19: HTTP 404 returns ModelNotFound with actionable ollama pull command");
        }

        using (var timeoutClient = new OllamaClient(new FuncHttpHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }))
        { ProbeTimeout = TimeSpan.FromMilliseconds(80) })
        {
            AiProbeResult res = timeoutClient.ProbeAsync("http://127.0.0.1:11434").GetAwaiter().GetResult();
            check(!res.IsOnline && res.ErrorKind == AiErrorKind.Timeout && !string.IsNullOrWhiteSpace(res.Message),
                "Task 19: stalled endpoint returns readable Timeout classification");
        }
    }

    private static void RunAiContextIsolationChecks(Action<bool, string> check)
    {
        var bookA = new Book { Title = "甲书·雾港编年" };
        var chapA = new Entry { Kind = "章节", Title = "第一章 潮汐灯塔", Text = "雾港灯塔亮起，林岚走向码头。" + new string('风', 9000) };
        bookA.Entries.Add(chapA);
        var charA = CharacterModel.Create(bookA, "林岚");
        CharacterModel.SetFaction(charA, "潮汐会");
        MemoModel.New(bookA, "雾港禁忌", "涨潮时不得鸣钟。");

        var bookB = new Book { Title = "乙书·星海远征" };
        var chapB = new Entry { Kind = "章节", Title = "第一章 曲率跃迁", Text = "乙书独有密语_SECRET_B_999。" };
        bookB.Entries.Add(chapB);
        var charB = CharacterModel.Create(bookB, "乙书舰长卡洛斯");
        MemoModel.New(bookB, "乙书机密设定", "曲率核心_SECRET_CODEX_B。");

        var opts = new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: true, IncludeCodex: true);
        string promptLight = AiContextBuilder.BuildSystemPrompt(bookA, chapA, opts, AiHardwareTier.Light);
        string promptStd = AiContextBuilder.BuildSystemPrompt(bookA, chapA, opts, AiHardwareTier.Standard);
        string promptWrongChapter = AiContextBuilder.BuildSystemPrompt(bookA, chapB, opts, AiHardwareTier.Standard);

        check(promptLight.Length <= 4096 && promptStd.Length <= 8192 &&
              promptLight.Contains("雾港编年") && promptLight.Contains("林岚") && promptLight.Contains("雾港禁忌") &&
              !promptLight.Contains("星海远征") && !promptLight.Contains("SECRET_B_999") && !promptLight.Contains("卡洛斯") &&
              !promptWrongChapter.Contains("SECRET_B_999"),
            "Task 19: AiContextBuilder strictly isolates book A from book B (even if a foreign chapter is passed) and enforces tier char budgets");
    }

    private sealed class FuncHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
