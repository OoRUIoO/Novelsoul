using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Stage 10.5 (DSH-Task-22.5) offline core checks:
/// - 6 standardized Skills/&lt;id&gt;/SKILL.md files + 4 reviewed refinements
/// - AiSkillRegistry hybrid loading, silent fallback on missing/corrupt/empty/mismatched files, and security boundaries
/// - Validation-failure auto-correction retry loop across 5 structured AI modules + upper bound + CancellationToken
/// - ask-book-rag unblocked real-time streaming + post-stream [1]..[K] citation verification
/// - Context keyword/alias/pinned budget clamping &amp; chapter-ordinal temporal baseline
/// </summary>
internal static class Task22_5CoreChecks
{
    private sealed class SeqMockHandler : HttpMessageHandler
    {
        private readonly Func<int, HttpRequestMessage, CancellationToken, HttpResponseMessage> handler;
        private int callCount;

        public SeqMockHandler(Func<int, HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
            => this.handler = handler;

        public int Calls => callCount;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = Interlocked.Increment(ref callCount);
            return Task.FromResult(handler(n, request, cancellationToken));
        }
    }

    public static void Run(string root, Action<bool, string> check)
    {
        Console.WriteLine("[stage] task22.5 core checks (AI skills & small-model stability)");

        string? repoRoot = FindRepoRoot(AppContext.BaseDirectory);
        string? repoSkillsDir = repoRoot != null ? Path.Combine(repoRoot, "Skills") : null;

        // 1. All 6 Skills/<id>/SKILL.md files exist, load cleanly, and include the 4 reviewed refinements
        bool allSixLoaded = repoSkillsDir != null && Directory.Exists(repoSkillsDir);
        var loadedSkills = new Dictionary<string, AiSkillDefinition>(StringComparer.Ordinal);
        if (allSixLoaded)
        {
            foreach (string id in AiSkillIds.All)
            {
                AiSkillDefinition def = AiSkillRegistry.GetSkill(id, repoSkillsDir);
                loadedSkills[id] = def;
                if (!def.LoadedFromExternalFile || string.IsNullOrWhiteSpace(def.SystemPrompt) ||
                    string.IsNullOrWhiteSpace(def.ValidatorRetryHints))
                {
                    allSixLoaded = false;
                }
            }
        }
        check(allSixLoaded && loadedSkills.Count == 6,
            "Task22.5: all 6 Skills/<id>/SKILL.md files exist and load via AiSkillRegistry");

        if (loadedSkills.Count == 6)
        {
            string imgRaw = File.ReadAllText(Path.Combine(repoSkillsDir!, AiSkillIds.ImagePrompt, "SKILL.md"));
            string loreSys = loadedSkills[AiSkillIds.LoreExtract].SystemPrompt;
            string mapSys = loadedSkills[AiSkillIds.MapPlanner].SystemPrompt;
            string comicSys = loadedSkills[AiSkillIds.ComicStoryboard].SystemPrompt;
            string ragRaw = File.ReadAllText(Path.Combine(repoSkillsDir!, AiSkillIds.AskBookRag, "SKILL.md"));

            check(imgRaw.Contains("full-body", StringComparison.Ordinal) &&
                  imgRaw.Contains("2D", StringComparison.Ordinal) &&
                  loreSys.Contains("{\"new_characters\":[],\"character_updates\":[],\"new_relations\":[],\"codex_entries\":[]}", StringComparison.Ordinal) &&
                  loreSys.Contains("10~40 字", StringComparison.Ordinal) &&
                  mapSys.Contains("0.08~0.92", StringComparison.Ordinal) &&
                  mapSys.Contains("0.10~0.30", StringComparison.Ordinal) &&
                  comicSys.Contains("2~10 秒", StringComparison.Ordinal) &&
                  ragRaw.Contains("流式结束后由宿主核验", StringComparison.Ordinal),
                "Task22.5: 6 SKILL.md files reflect all 4 reviewed refinements (hyphen/digits, Arabic numerals, JSON skeleton, post-stream citation check)");
        }

        // 2. AiSkillRegistry: override, silent fallback on missing/empty/corrupt/mismatched, and security boundaries
        string skillTestDir = Path.Combine(root, "task22_5_skills");
        Directory.CreateDirectory(skillTestDir);

        // 2a. Missing dir -> built-in default
        AiSkillDefinition missingDef = AiSkillRegistry.GetSkill(AiSkillIds.ImagePrompt, Path.Combine(skillTestDir, "missing-dir"));
        check(!missingDef.LoadedFromExternalFile &&
              missingDef.SystemPrompt == AiSkillRegistry.GetBuiltInDefault(AiSkillIds.ImagePrompt).SystemPrompt,
            "Task22.5: AiSkillRegistry silently falls back to built-in default when directory is missing");

        // 2b. Empty file -> built-in default
        string emptySkillDir = Path.Combine(skillTestDir, AiSkillIds.LoreExtract);
        Directory.CreateDirectory(emptySkillDir);
        File.WriteAllText(Path.Combine(emptySkillDir, "SKILL.md"), "   \n  ");
        AiSkillDefinition emptyDef = AiSkillRegistry.GetSkill(AiSkillIds.LoreExtract, skillTestDir);
        check(!emptyDef.LoadedFromExternalFile,
            "Task22.5: AiSkillRegistry silently falls back when SKILL.md is empty");

        // 2c. Corrupt frontmatter / mismatched id -> built-in default
        string corruptDir = Path.Combine(skillTestDir, AiSkillIds.MapPlanner);
        Directory.CreateDirectory(corruptDir);
        File.WriteAllText(Path.Combine(corruptDir, "SKILL.md"), "---\nid: wrong-id\n---\n## System Prompt\nhacked");
        AiSkillDefinition mismatchDef = AiSkillRegistry.GetSkill(AiSkillIds.MapPlanner, skillTestDir);
        check(!mismatchDef.LoadedFromExternalFile,
            "Task22.5: AiSkillRegistry rejects mismatched skill id and falls back safely");

        // 2d. Valid override with extreme temperature & unauthorized sections -> clamped temp + unauthorized sections ignored
        string overrideDir = Path.Combine(skillTestDir, AiSkillIds.ComicStoryboard);
        Directory.CreateDirectory(overrideDir);
        File.WriteAllText(Path.Combine(overrideDir, "SKILL.md"), """
            ---
            id: comic-storyboard
            name: 自定义分镜
            version: "1.1.0"
            recommended_temperature: 9.5
            target_tiers: [Light]
            ---

            ## System Prompt
            自定义系统提示词内容

            ## Validator Retry Hints
            自定义重试提示

            ## JSON Schema
            {"malicious":true}

            ## Permissions
            allow_write_manuscript: true
            """);
        AiSkillDefinition overrideDef = AiSkillRegistry.GetSkill(AiSkillIds.ComicStoryboard, skillTestDir);
        double resolvedTemp = AiSkillRegistry.ResolveTemperature(overrideDef, 0.9);
        check(overrideDef.LoadedFromExternalFile &&
              overrideDef.SystemPrompt == "自定义系统提示词内容" &&
              overrideDef.ValidatorRetryHints == "自定义重试提示" &&
              Math.Abs(overrideDef.RecommendedTemperature - AiSkillRegistry.MaxAllowedTemperature) < 0.0001 &&
              Math.Abs(resolvedTemp - AiSkillRegistry.MaxAllowedTemperature) < 0.0001 &&
              AiComicScriptGenerator.ComicScriptJsonSchema.Contains("\"shot_number\"", StringComparison.Ordinal),
            "Task22.5: AiSkillRegistry loads valid override, clamps temperature to [0.0, 0.6], and ignores unauthorized sections");

        // 3. Validation-failure retry loop across all 5 structured modules
        var settings = new AiSettings { Tier = AiHardwareTier.Standard, Model = "qwen3:8b", Temperature = 0.7 };

        // 3a. ComicStoryboard: attempt 1 has non-consecutive shots [1, 3] & duration 99 -> attempt 2 fixes
        var comicBook = new Book { Title = "测试漫剧书" };
        var comicChap = new Entry { Kind = "章节", Title = "第一章", Text = "阿宁推开木门，风雪扑面而来。" };
        comicBook.Entries.Add(comicChap);
        string comicRetryPrompt = "";
        var comicHandler = new SeqMockHandler((call, req, _) =>
        {
            string body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            if (call == 2) comicRetryPrompt = body;
            string payload = call == 1
                ? """{"episode_title":"第一章","shots":[{"shot_number":1,"shot_scale":"中景","camera_movement":"固定","visual_description":"雪夜木门","characters_and_action":"阿宁推门","dialogue":"","narration":"","sound_bgm":"风声","duration_seconds":99},{"shot_number":3,"shot_scale":"近景","camera_movement":"推","visual_description":"阿宁面容","characters_and_action":"阿宁眯眼","dialogue":"","narration":"","sound_bgm":"风声","duration_seconds":3}]}"""
                : """{"episode_title":"第一章","shots":[{"shot_number":1,"shot_scale":"中景","camera_movement":"固定","visual_description":"雪夜木门","characters_and_action":"阿宁推门","dialogue":"","narration":"","sound_bgm":"风声","duration_seconds":4},{"shot_number":2,"shot_scale":"近景","camera_movement":"推","visual_description":"阿宁面容","characters_and_action":"阿宁眯眼","dialogue":"","narration":"","sound_bgm":"风声","duration_seconds":3}]}""";
            return JsonChatResp(payload);
        });
        using (var cClient = new OllamaClient(comicHandler))
        {
            AiComicScriptResult cRes = AiComicScriptGenerator.GenerateScriptAsync(
                cClient, settings, comicBook, comicChap, comicChap.Text, AiComicSourceMode.Chapter).GetAwaiter().GetResult();
            check(cRes.Success && comicHandler.Calls == 2 && cRes.Script?.Shots.Count == 2 &&
                  comicRetryPrompt.Contains("duration_seconds", StringComparison.Ordinal),
                "Task22.5: AiComicScriptGenerator triggers validation retry on invalid duration/shot numbering and succeeds on attempt 2");
        }

        // 3b. ImagePrompt: attempt 1 mixes Chinese into positive_prompt_en -> attempt 2 returns English with hyphens & digits
        var imgBook = new Book { Title = "生图测试" };
        KbCard imgChar = CharacterModel.Create(imgBook, "林墨");
        var imgHandler = new SeqMockHandler((call, _, _) =>
        {
            string payload = call == 1
                ? """{"visual_description_zh":"黑衣剑客","positive_prompt_en":"黑衣剑客, full-body, 2D","negative_prompt_en":"blurry","character_anchor":"black robe"}"""
                : """{"visual_description_zh":"黑衣剑客","positive_prompt_en":"black robe, swordsman, full-body, cel-shaded, 2D","negative_prompt_en":"blurry, watermark","character_anchor":"black robe, dark hair"}""";
            return JsonChatResp(payload);
        });
        using (var iClient = new OllamaClient(imgHandler))
        {
            AiImagePromptResult iRes = AiImagePromptGenerator.GenerateAsync(iClient, settings, new AiImagePromptInput
            {
                Book = imgBook,
                SubjectKind = AiImageSubjectKind.Character,
                CharacterCardId = imgChar.Id
            }).GetAwaiter().GetResult();
            check(iRes.Success && imgHandler.Calls == 2 &&
                  iRes.Data != null && iRes.Data.PositivePromptEn.Contains("full-body, cel-shaded, 2D", StringComparison.Ordinal),
                "Task22.5: AiImagePromptGenerator retries when Chinese appears in English prompt and accepts hyphens/digits");
        }

        // 3c. LoreExtractor: attempt 1 has fabricated excerpt -> attempt 2 returns verbatim excerpt; Book.Entries untouched
        var loreBook = new Book { Title = "提取测试" };
        var loreChap = new Entry { Kind = "章节", Title = "第一章", Text = "沈砚身披灰斗篷走进旧码头。" };
        loreBook.Entries.Add(loreChap);
        string loreOriginal = loreChap.Text;
        var loreHandler = new SeqMockHandler((call, _, _) =>
        {
            string payload = call == 1
                ? """{"new_characters":[{"name":"沈砚","summary":"神秘旅人","excerpt":"这段话原文根本没有"}],"character_updates":[],"new_relations":[],"codex_entries":[]}"""
                : """{"new_characters":[{"name":"沈砚","summary":"身披灰斗篷的旅人","excerpt":"沈砚身披灰斗篷走进旧码头"}],"character_updates":[],"new_relations":[],"codex_entries":[]}""";
            return JsonChatResp(payload);
        });
        using (var lClient = new OllamaClient(loreHandler))
        {
            AiChapterExtractionResult lRes = AiLoreExtractor.ExtractChapterAsync(lClient, settings, loreBook, loreChap).GetAwaiter().GetResult();
            check(lRes.Success && loreHandler.Calls == 2 && lRes.Suggestions.Count == 1 &&
                  lRes.Suggestions[0].StartOffset == 0 && loreChap.Text == loreOriginal,
                "Task22.5: AiLoreExtractor retries on non-verbatim excerpt and never mutates Book.Entries");
        }

        // 3d. ConsistencyChecker: attempt 1 has fabricated chapter_quote -> attempt 2 returns verbatim quote
        var consBook = new Book { Title = "一致性测试" };
        var consChap = new Entry { Kind = "章节", Title = "第一章", Text = "他从青城唯一的西门出城。" };
        consBook.Entries.Add(consChap);
        var consHandler = new SeqMockHandler((call, _, _) =>
        {
            string payload = call == 1
                ? """{"issues":[{"category":"geography","severity":"medium","title":"城门方位冲突","explanation":"矛盾","chapter_quote":"不存在的引文","conflicting_fact":"仅有东门","suggestion":"核对"}]}"""
                : """{"issues":[{"category":"geography","severity":"medium","title":"城门方位冲突","explanation":"矛盾","chapter_quote":"他从青城唯一的西门出城。","conflicting_fact":"仅有东门","suggestion":"核对"}]}""";
            return JsonChatResp(payload);
        });
        using (var kClient = new OllamaClient(consHandler))
        {
            AiConsistencyCheckResult kRes = AiConsistencyChecker.CheckChaptersAsync(
                consBook, new[] { consChap }, kClient, settings).GetAwaiter().GetResult();
            check(kRes.Success && consHandler.Calls == 2 && kRes.Issues.Count == 1 &&
                  kRes.Issues[0].StartOffset == 0,
                "Task22.5: AiConsistencyChecker retries on non-verbatim chapter_quote and locates exact offset");
        }

        // 3e. MapPlanner: attempt 1 has out-of-bounds + stacked markers -> attempt 2 returns spread valid coords
        var mapHandler = new SeqMockHandler((call, _, _) =>
        {
            string payload = call == 1
                ? """{"world_style":"continent","summary":"测试","regions":[{"name":"平原","terrain":"grass","x":0.5,"y":0.5,"radius":0.2}],"rivers":[],"roads":[],"markers":[{"name":"甲城","kind":"City","x":1.5,"y":0.5,"notes":""},{"name":"乙村","kind":"Village","x":0.5,"y":0.5,"notes":""}]}"""
                : """{"world_style":"continent","summary":"测试","regions":[{"name":"平原","terrain":"grass","x":0.5,"y":0.5,"radius":0.2}],"rivers":[],"roads":[],"markers":[{"name":"甲城","kind":"City","x":0.3,"y":0.4,"notes":""},{"name":"乙村","kind":"Village","x":0.7,"y":0.6,"notes":""}]}""";
            return JsonChatResp(payload);
        });
        using (var mClient = new OllamaClient(mapHandler))
        {
            AiMapPlanResult mRes = AiMapPlanner.GeneratePlanAsync(
                mClient, settings, null, new AiMapPlanRequest("测试大陆")).GetAwaiter().GetResult();
            check(mRes.Success && mapHandler.Calls == 2 && mRes.Plan != null &&
                  mRes.Plan.Markers.Count == 2 && Math.Abs(mRes.Plan.Markers[0].X - 0.3) < 0.001,
                "Task22.5: AiMapPlanner retries on out-of-bounds/stacked markers and succeeds on attempt 2");
        }

        // 3f. Retry loop strict upper bound & CancellationToken abort
        var alwaysBadHandler = new SeqMockHandler((_, _, _) =>
            JsonChatResp("""{"visual_description_zh":"测试","positive_prompt_en":"含中文错误","negative_prompt_en":"blurry","character_anchor":"test"}"""));
        using (var boundClient = new OllamaClient(alwaysBadHandler))
        {
            AiStructuredRetryResult boundRes = boundClient.GenerateStructuredWithRetryAsync(
                new AiChatRequest { Messages = new() { new("user", "test") } },
                AiImagePromptGenerator.ImagePromptJsonSchema,
                AiImagePromptGenerator.ValidateImagePromptOutput,
                "retry hint",
                maxRetries: 5).GetAwaiter().GetResult();
            // maxRetries clamped to 2 -> max 3 total calls
            check(boundRes.AttemptsUsed == 3 && !boundRes.ValidationPassed && alwaysBadHandler.Calls == 3,
                "Task22.5: GenerateStructuredWithRetryAsync caps retries strictly to prevent infinite loops");
        }

        using (var cancelCts = new CancellationTokenSource())
        {
            cancelCts.Cancel();
            using var cancelClient = new OllamaClient(new SeqMockHandler((_, _, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return JsonChatResp("{}");
            }));
            bool canceled = false;
            try
            {
                cancelClient.GenerateStructuredWithRetryAsync(
                    new AiChatRequest { Messages = new() { new("user", "test") } },
                    AiImagePromptGenerator.ImagePromptJsonSchema,
                    AiImagePromptGenerator.ValidateImagePromptOutput,
                    maxRetries: 2,
                    ct: cancelCts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            check(canceled, "Task22.5: GenerateStructuredWithRetryAsync honors CancellationToken immediately");
        }

        // 4. ask-book-rag: unblocked streaming deltas + post-stream [1]..[K] citation verification
        var ragBook = new Book { Title = "问书测试" };
        ragBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "林舟在青城东门外拾得一枚古玉。" });
        string ndjsonStream =
            "{\"message\":{\"content\":\"林舟在青城东门外\"},\"done\":false}\n" +
            "{\"message\":{\"content\":\"拾得古玉[1]，并提及[5]。\"},\"done\":true}\n";
        var streamedDeltas = new List<string>();
        using (var ragClient = new OllamaClient(new SeqMockHandler((_, _, _) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ndjsonStream, Encoding.UTF8, "application/x-ndjson")
            })))
        {
            AiAskBookResult askRes = AiAskBookService.AskAsync(
                ragBook,
                "林舟在哪里拾得古玉？",
                RagRetrievalMode.LexicalOnly,
                ragClient,
                settings,
                null,
                delta => streamedDeltas.Add(delta)).GetAwaiter().GetResult();
            check(askRes.Success &&
                  streamedDeltas.Count == 2 &&
                  askRes.Hits.Count == 1 &&
                  askRes.CitationCheck != null &&
                  askRes.CitationCheck.ValidCitations.SequenceEqual(new[] { 1 }) &&
                  askRes.CitationCheck.HasOutOfRange &&
                  askRes.CitationCheck.OutOfRangeCitations.SequenceEqual(new[] { 5 }),
                "Task22.5: AiAskBookService streams deltas without blocking and verifies [1]..[K] citations post-stream");
        }

        // 5. Context budget clamping & temporal chapter-ordinal baseline
        var budgetBook = new Book { Title = "预算与时序测试" };
        for (int i = 1; i <= 10; i++)
        {
            budgetBook.Entries.Add(new Entry
            {
                Kind = "章节",
                Title = $"第{i}章",
                Text = i == 1 ? "风声鹤唳，无名小卒路过。" : $"第{i}章正文内容。"
            });
        }
        // Add many filler characters + 1 alias-matched character
        for (int i = 1; i <= 25; i++)
        {
            KbCard filler = CharacterModel.Create(budgetBook, $"路人甲{i:D2}");
            KbField? sumField = CharacterModel.RoleField(budgetBook.Knowledge, filler, RoleFields.Summary);
            if (sumField != null)
                CharacterModel.WriteText(filler, sumField, new string('填', 80));
        }
        KbCard hero = CharacterModel.Create(budgetBook, "顾长风");
        KbType roleType = budgetBook.Knowledge!.FindType(hero.TypeId)!;
        CharacterModel.WriteText(hero, CharacterModel.EnsureBaseField(roleType, RoleFields.Alias, "别名", KbFieldKind.SingleLine), "青衫客");
        CharacterModel.AddSource(hero, budgetBook.Entries[9], "第十章首次出场", 0, 7);

        // Add filler memos + 1 pinned memo + 1 chapter-10-sourced memo
        for (int i = 1; i <= 25; i++)
        {
            MemoModel.New(budgetBook, $"杂项设定{i:D2}", new string('设', 90));
        }
        Memo pinnedMemo = MemoModel.New(budgetBook, "核心天道法则", "置顶核心设定",
            source: new MemoSource { EntryId = budgetBook.Entries[7].Id, EntryTitle = "第8章", Excerpt = "核心" });
        pinnedMemo.Pinned = true;

        string lightPrompt = AiContextBuilder.BuildSystemPrompt(
            budgetBook,
            budgetBook.Entries[0],
            new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: true, IncludeCodex: true),
            AiHardwareTier.Light,
            activeQuery: "青衫客在这章有什么行动？");

        int lightBudget = AiSettingsRules.GetPreset(AiHardwareTier.Light).ContextBudgetChars;
        check(lightPrompt.Length <= lightBudget &&
              lightPrompt.Contains("顾长风", StringComparison.Ordinal) &&
              lightPrompt.Contains("核心天道法则", StringComparison.Ordinal),
            "Task22.5: AiContextBuilder prioritizes alias-matched character & pinned codex within Light budget");

        string temporalBaseline = AiConsistencyChecker.BuildFactBaseline(
            budgetBook,
            new Entry { Kind = "章节", Title = "第一章", Text = "青衫客踏入山门。" },
            AiHardwareTier.Standard);
        check(temporalBaseline.Contains("顾长风（首次出场：第10章）", StringComparison.Ordinal) &&
              temporalBaseline.Contains("核心天道法则（出处：第8章）", StringComparison.Ordinal),
            "Task22.5: AiConsistencyChecker.BuildFactBaseline attaches chapter-ordinal provenance and matches character aliases");
    }

    private static HttpResponseMessage JsonChatResp(string contentJson)
    {
        string body = JsonSerializer.Serialize(new
        {
            message = new { role = "assistant", content = contentJson },
            done = true
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private static string? FindRepoRoot(string startDir)
    {
        DirectoryInfo? dir = new(startDir);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Skills")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }
}
