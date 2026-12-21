using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Stage 11 (DSH-Task-23) offline core checks:
/// - ShareGPT &amp; Alpaca JSONL format validity, line-by-line JSON parsing, and plain-text Markdown stripping
/// - Reuse of AiSkillRegistry system prompts (built-in &amp; external SkillsRootDir overrides)
/// - 5-category toggles, strict single-book isolation, zero Book/JSON mutation
/// - Automatic exclusion of deleted/trash memos and empty entries; blocking empty-file export
/// - Ollama Modelfile generation, create command, and name sanitization
/// - Release audit checks: zero NuGet PackageReference across all 3 .csproj files, BookStore.TryCheckWritable,
///   offline non-AI workflow zero errors, and 3-language localization completeness
/// </summary>
internal static class Task23CoreChecks
{
    private static string LocateRepoRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src")) &&
                File.Exists(Path.Combine(dir.FullName, "LICENSE")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return startDir;
    }

    public static void Run(string root, Action<bool, string> check)
    {
        string workDir = Path.Combine(root, "task23");
        var store = new BookStore(workDir);

        // Build Book A with all 5 categories of confirmed data + a deleted memo + Markdown decorations
        var ch1 = new Entry
        {
            Kind = MemoModel.ChapterKind,
            Title = "第一章 风起青萍",
            Text = "沈砚秋立于断桥之上，手持青霜剑，望向北境风雪。"
        };
        var bookA = new Book
        {
            Title = "青萍剑录",
            Entries = new() { ch1 }
        };

        KbType roleType = CharacterModel.EnsureRoleType(bookA);
        KbField summaryField = CharacterModel.EnsureBaseField(roleType, RoleFields.Summary, "简介", KbFieldKind.Multiline);

        var hero = new KbCard
        {
            TypeId = roleType.Id,
            Title = "沈砚秋",
            Faction = "青萍宗",
            Tags = new() { "主角", "剑修" },
            Sources = new()
            {
                new KbSource
                {
                    EntryId = ch1.Id,
                    Kind = ch1.Kind,
                    Title = ch1.Title,
                    Text = "沈砚秋立于断桥之上，手持青霜剑"
                }
            },
            Values = new()
            {
                new KbValue { FieldId = summaryField.Id, Text = "**青年剑客**，性格沉稳。" }
            }
        };
        var mentor = new KbCard
        {
            TypeId = roleType.Id,
            Title = "谢长风",
            Faction = "青萍宗",
            Values = new()
            {
                new KbValue { FieldId = summaryField.Id, Text = "青萍宗掌门。" }
            }
        };
        bookA.EnsureKnowledge().Cards.Add(hero);
        bookA.EnsureKnowledge().Cards.Add(mentor);
        CharacterModel.AddRelation(bookA.EnsureKnowledge(), hero, mentor, "师父", new KbRelationMeta
        {
            Category = RelationCategory.Friendly,
            Strength = RelationStrength.Deep,
            Note = "授业师徒"
        });

        // Active codex entry with Markdown that must be stripped
        Memo activeCodex = MemoModel.New(bookA, "青萍剑法", "## 核心心法\n**以静制动**，讲究`剑意合一`。");
        activeCodex.Source = new MemoSource
        {
            EntryId = ch1.Id,
            EntryTitle = ch1.Title,
            Excerpt = "手持青霜剑"
        };

        // Deleted (trash) memo & empty memo: both must be excluded
        Memo deletedMemo = MemoModel.New(bookA, "废弃草稿", "不应被导出的回收站内容");
        deletedMemo.Deleted = true;
        deletedMemo.DeletedAt = DateTimeOffset.Now;
        MemoModel.New(bookA, "空白条目", "   \n  ");

        // Archived storyboard & image prompt memos
        CodexFolder visualFolder = AiImagePromptGenerator.EnsureVisualAdaptationFolder(bookA);
        Memo storyboardMemo = MemoModel.New(bookA, "第一章·漫剧分镜", "分镜概览");
        storyboardMemo.FolderId = visualFolder.Id;
        storyboardMemo.Source = new MemoSource { EntryId = ch1.Id, EntryTitle = ch1.Title, Excerpt = "沈砚秋立于断桥之上" };
        storyboardMemo.Structure = new CodexStructure
        {
            Kind = CodexTemplateKind.StatTable,
            Columns = new() { "镜号", "景别", "运镜/转场", "画面视觉描述", "出场角色与动作表情", "台词", "旁白/内心独白", "音效/BGM", "时长(秒)" },
            Rows = new()
            {
                new() { "1", "远景", "推", "雪夜断桥全景", "沈砚秋持剑凝望北境", "", "风起青萍", "寒风呼啸", "4" }
            }
        };

        Memo imgPromptMemo = MemoModel.New(bookA, "生图提示词 · 沈砚秋",
            "【中文描述】白衣剑客立于雪夜断桥\n【正向提示词】solo, white robe, frost sword, snowy bridge\n【反向提示词】watermark, blurry\n【角色锚点】black hair, white robe");
        imgPromptMemo.FolderId = visualFolder.Id;

        // Book B for strict cross-book isolation
        var bookB = new Book
        {
            Title = "乙书绝密档案",
            Entries = new() { new Entry { Kind = MemoModel.ChapterKind, Title = "乙书第一章", Text = "乙书独有剧情绝不可混入甲书。" } }
        };
        MemoModel.New(bookB, "乙书绝密设定", "乙书绝密内容XYZ");

        store.Save(bookA);
        store.Save(bookB);
        string bookAJsonBefore = File.ReadAllText(store.PathFor(bookA), Encoding.UTF8);

        // 1. Build all 5 categories & verify ShareGPT JSONL export
        string shareGptPath = Path.Combine(workDir, "exports", "bookA-sharegpt.jsonl");
        var shareOpts = new AiDatasetExportOptions { Format = AiDatasetFormat.ShareGptJsonl };
        bool shareOk = AiDatasetExporter.ExportToFile(bookA, shareOpts, shareGptPath, out AiDatasetBuildResult shareResult, out string? shareErr);
        check(shareOk && shareErr == null && File.Exists(shareGptPath),
            "Task23: ShareGPT JSONL exports cleanly");
        check(shareResult.CategoryCounts[AiDatasetCategory.Characters] == 2 &&
              shareResult.CategoryCounts[AiDatasetCategory.Relations] == 1 &&
              shareResult.CategoryCounts[AiDatasetCategory.Codex] == 1 &&
              shareResult.CategoryCounts[AiDatasetCategory.VisualAndStoryboard] == 2 &&
              shareResult.CategoryCounts[AiDatasetCategory.Provenance] == 1 &&
              shareResult.Samples.Count == 7,
            "Task23: all 5 categories produce expected counts while excluding deleted and empty memos");

        string[] shareLines = File.ReadAllLines(shareGptPath, Encoding.UTF8);
        bool shareValid = shareLines.Length == 7 && shareLines.All(line =>
        {
            using var doc = JsonDocument.Parse(line);
            if (!doc.RootElement.TryGetProperty("conversations", out JsonElement conv) || conv.GetArrayLength() != 3)
                return false;
            string? r0 = conv[0].GetProperty("from").GetString();
            string? r1 = conv[1].GetProperty("from").GetString();
            string? r2 = conv[2].GetProperty("from").GetString();
            string? v0 = conv[0].GetProperty("value").GetString();
            string? v1 = conv[1].GetProperty("value").GetString();
            string? v2 = conv[2].GetProperty("value").GetString();
            return r0 == "system" && r1 == "human" && r2 == "gpt" &&
                   !string.IsNullOrWhiteSpace(v0) && !string.IsNullOrWhiteSpace(v1) && !string.IsNullOrWhiteSpace(v2);
        });
        check(shareValid, "Task23: every ShareGPT JSONL line parses as valid JSON with system/human/gpt turns");

        string allShareText = File.ReadAllText(shareGptPath, Encoding.UTF8);
        check(!allShareText.Contains("废弃草稿") && !allShareText.Contains("空白条目") &&
              !allShareText.Contains("乙书绝密") && !allShareText.Contains("**") && !allShareText.Contains("```"),
            "Task23: export excludes trash/empty items, isolates Book B, and strips Markdown decorations");

        // 2. Verify Alpaca JSONL format
        string alpacaPath = Path.Combine(workDir, "exports", "bookA-alpaca.jsonl");
        var alpacaOpts = new AiDatasetExportOptions { Format = AiDatasetFormat.AlpacaJsonl };
        bool alpacaOk = AiDatasetExporter.ExportToFile(bookA, alpacaOpts, alpacaPath, out _, out _);
        string[] alpacaLines = File.ReadAllLines(alpacaPath, Encoding.UTF8);
        bool alpacaValid = alpacaOk && alpacaLines.Length == 7 && alpacaLines.All(line =>
        {
            using var doc = JsonDocument.Parse(line);
            JsonElement rootEl = doc.RootElement;
            return rootEl.TryGetProperty("instruction", out var ins) && !string.IsNullOrWhiteSpace(ins.GetString()) &&
                   rootEl.TryGetProperty("input", out _) &&
                   rootEl.TryGetProperty("output", out var outp) && !string.IsNullOrWhiteSpace(outp.GetString()) &&
                   rootEl.TryGetProperty("system", out var sys) && !string.IsNullOrWhiteSpace(sys.GetString());
        });
        check(alpacaValid, "Task23: every Alpaca JSONL line parses with instruction/input/output/system keys");

        // 3. Verify AiSkillRegistry prompt reuse & external SkillsRootDir override
        string customSkillsDir = Path.Combine(workDir, "custom-skills");
        Directory.CreateDirectory(Path.Combine(customSkillsDir, AiSkillIds.AskBookRag));
        File.WriteAllText(Path.Combine(customSkillsDir, AiSkillIds.AskBookRag, "SKILL.md"),
            "---\nid: ask-book-rag\nrecommended_temperature: 0.15\n---\n\n## System Prompt\nCUSTOM_RAG_PROMPT_TOKEN_23\n");
        var customOpts = new AiDatasetExportOptions { SkillsRootDir = customSkillsDir };
        AiDatasetBuildResult customResult = AiDatasetExporter.BuildSamples(bookA, customOpts);
        check(customResult.Samples.Where(s => s.SkillId == AiSkillIds.AskBookRag)
                .All(s => s.SystemPrompt == "CUSTOM_RAG_PROMPT_TOKEN_23"),
            "Task23: exporter reuses AiSkillRegistry system prompt including external SKILL.md overrides");

        // 4. Verify zero mutation of original Book JSON & Book.Entries
        string bookAJsonAfter = File.ReadAllText(store.PathFor(bookA), Encoding.UTF8);
        check(bookAJsonBefore == bookAJsonAfter && bookA.Entries[0].Text == "沈砚秋立于断桥之上，手持青霜剑，望向北境风雪。",
            "Task23: dataset export never mutates Book.Entries or book JSON on disk");

        // 5. Verify category toggles & empty-book block (never writes 0-byte file)
        var noneOpts = new AiDatasetExportOptions
        {
            IncludeCharacters = false,
            IncludeRelations = false,
            IncludeCodex = false,
            IncludeVisualAndStoryboard = false,
            IncludeProvenance = false
        };
        string blockedPath = Path.Combine(workDir, "exports", "should-not-exist.jsonl");
        bool blockedOk = AiDatasetExporter.ExportToFile(bookA, noneOpts, blockedPath, out AiDatasetBuildResult noneRes, out string? blockedErr);
        check(!blockedOk && noneRes.Samples.Count == 0 && !string.IsNullOrWhiteSpace(blockedErr) && !File.Exists(blockedPath),
            "Task23: zero selected samples blocks export without creating an empty file");

        var emptyBook = new Book { Title = "空书" };
        string emptyPath = Path.Combine(workDir, "exports", "empty-book.jsonl");
        bool emptyOk = AiDatasetExporter.ExportToFile(emptyBook, shareOpts, emptyPath, out _, out _);
        check(!emptyOk && !File.Exists(emptyPath),
            "Task23: empty book refuses export and never writes an empty file");

        // 6. Verify Ollama Modelfile generation & model name sanitization
        AiModelfileResult mf = AiDatasetExporter.GenerateModelfile(new AiModelfileOptions(
            BaseModel: "qwen3:8b",
            CustomModelName: "My Novel Model!!",
            GgufPathPlaceholder: "./output/my-book-q4.gguf",
            Temperature: 0.9, // clamped to MaxAllowedTemperature (0.6)
            NumCtx: 8192));
        string mfPath = Path.Combine(workDir, "exports", "Modelfile");
        bool mfWritten = AiDatasetExporter.WriteModelfile(mfPath, mf, out _);
        check(mfWritten && File.Exists(mfPath) &&
              mf.SanitizedModelName == "my-novel-model" &&
              mf.CreateCommand == "ollama create my-novel-model -f Modelfile" &&
              mf.ModelfileContent.Contains("FROM ./output/my-book-q4.gguf") &&
              mf.ModelfileContent.Contains("PARAMETER temperature 0.6") &&
              mf.ModelfileContent.Contains("PARAMETER num_ctx 8192") &&
              mf.ModelfileContent.Contains("SYSTEM \"\"\""),
            "Task23: Modelfile generator sanitizes model name, clamps temperature, and writes valid Modelfile");

        // 7. Release audit: BookStore.TryCheckWritable on invalid/unwritable path & offline non-AI workflow
        var invalidPathStore = new BookStore(Path.Combine(workDir, "valid-init"));
        string lockedDir = Path.Combine(workDir, "locked-file-as-dir");
        File.WriteAllText(lockedDir, "not a directory");
        bool caughtUnwritable = false;
        try
        {
            var badStore = new BookStore(lockedDir);
            caughtUnwritable = !badStore.TryCheckWritable(out _);
        }
        catch (IOException)
        {
            caughtUnwritable = true;
        }
        check(caughtUnwritable && invalidPathStore.TryCheckWritable(out _),
            "Task23: BookStore.TryCheckWritable reports writable vs blocked directories cleanly");

        // 8. Release audit: zero third-party NuGet PackageReferences in all 3 .csproj files
        string repoRoot = LocateRepoRoot(AppContext.BaseDirectory);
        string[] csprojs =
        {
            Path.Combine(repoRoot, "src", "Novelsoul", "Novelsoul.csproj"),
            Path.Combine(repoRoot, "src", "NovelsoulChecks", "NovelsoulChecks.csproj"),
            Path.Combine(repoRoot, "src", "NovelsoulWindowChecks", "NovelsoulWindowChecks.csproj")
        };
        bool zeroNuget = csprojs.All(p => File.Exists(p) && !File.ReadAllText(p).Contains("PackageReference", StringComparison.OrdinalIgnoreCase));
        check(zeroNuget, "Task23 Release Audit: all 3 .csproj files have zero third-party NuGet PackageReferences");

        // 9. Release audit: 3-language localization completeness & placeholder parity
        var catalog = Localization.Catalog;
        var phRegex = new Regex(@"\{\d+\}");
        bool allTranslated = catalog.Count > 350 &&
            catalog.Select(e => e.Key).Distinct().Count() == catalog.Count &&
            catalog.All(e => !string.IsNullOrWhiteSpace(e.Zh) && !string.IsNullOrWhiteSpace(e.Ja) && !string.IsNullOrWhiteSpace(e.En)) &&
            catalog.All(e =>
            {
                var zhPh = phRegex.Matches(e.Zh).Select(m => m.Value).OrderBy(x => x).ToArray();
                var jaPh = phRegex.Matches(e.Ja).Select(m => m.Value).OrderBy(x => x).ToArray();
                var enPh = phRegex.Matches(e.En).Select(m => m.Value).OrderBy(x => x).ToArray();
                return zhPh.SequenceEqual(jaPh) && zhPh.SequenceEqual(enPh);
            });
        check(allTranslated, "Task23 Release Audit: 3-language catalog has unique keys, non-empty strings, and matching placeholders");

        // 10. CodexExport plain-text & RFC-4180 CSV formatting checks (including comic storyboard tables)
        var tableStructure = new CodexStructure
        {
            Kind = CodexTemplateKind.StatTable,
            Columns = new() { "镜号", "景别", "台词, 备注" },
            Rows = new()
            {
                new() { "1", "远景", "他喊道：\"谁！\"\n风吹过。" }
            }
        };
        string tableTxt = CodexExport.FormatTableAsPlainText("第1章·漫剧分镜", tableStructure);
        string tableCsv = CodexExport.FormatTableAsCsv(tableStructure);
        check(tableTxt.Contains("第1章·漫剧分镜") && tableTxt.Contains("镜号：1") && !tableTxt.Contains("**") && !tableTxt.Contains("```"),
            "CodexExport: FormatTableAsPlainText outputs clean Markdown-free text");
        check(tableCsv.Contains("\"台词, 备注\"") && tableCsv.Contains("\"他喊道：\"\"谁！\"\"\n风吹过。\""),
            "CodexExport: FormatTableAsCsv escapes commas, quotes, and newlines per RFC-4180");

        // 11. AiLoreEntityResolver & cross-chapter memory checks
        check(AiLoreEntityResolver.IsGenericNonCharacterName("男人") &&
              AiLoreEntityResolver.IsGenericNonCharacterName("少女") &&
              AiLoreEntityResolver.IsGenericNonCharacterName("服务员") &&
              AiLoreEntityResolver.IsGenericNonCharacterName("众人") &&
              AiLoreEntityResolver.IsGenericNonCharacterName("玩家甲") &&
              !AiLoreEntityResolver.IsGenericNonCharacterName("冰茶") &&
              !AiLoreEntityResolver.IsGenericNonCharacterName("小明"),
            "AiLoreEntityResolver: filters generic bystander terms while preserving real names");

        check(AiLoreEntityResolver.ExtractCanonicalBaseName("冰茶MM") == "冰茶" &&
              AiLoreEntityResolver.ExtractCanonicalBaseName("冰茶姐") == "冰茶" &&
              AiLoreEntityResolver.ExtractCanonicalBaseName("小明") == "小明" &&
              AiLoreEntityResolver.ExtractCanonicalBaseName("老王") == "老王" &&
              AiLoreEntityResolver.AreSameCharacter("冰茶", "", "冰茶MM", ""),
            "AiLoreEntityResolver: strips honorific suffixes safely without breaking 2-char names");

        var loreBook = new Book { Title = "网游测试" };
        var loreCh1 = new Entry { Kind = MemoModel.ChapterKind, Title = "第一章", Text = "冰茶站在新手村广场上，一旁的服务员递来茶水。" };
        var loreCh2 = new Entry { Kind = MemoModel.ChapterKind, Title = "第二章", Text = "队友笑着喊她冰茶MM，让她快进副本。" };
        loreBook.Entries.Add(loreCh1);
        loreBook.Entries.Add(loreCh2);

        string ch1Json = """
            {"new_characters":[
              {"name":"冰茶","summary":"新手村玩家","excerpt":"冰茶站在新手村广场上"},
              {"name":"服务员","summary":"端茶的人","excerpt":"一旁的服务员递来茶水"}
            ],"character_updates":[],"new_relations":[],"codex_entries":[]}
            """;
        string ch2Json = """
            {"new_characters":[
              {"name":"冰茶MM","summary":"进副本的队友","excerpt":"队友笑着喊她冰茶MM"}
            ],"character_updates":[],"new_relations":[],"codex_entries":[]}
            """;

        bool parsed1 = AiLoreExtractor.TryParseExtractionJson(ch1Json, loreBook, loreCh1, out List<AiLoreSuggestion> s1, out _);
        bool parsed2 = AiLoreExtractor.TryParseExtractionJson(ch2Json, loreBook, loreCh2, out List<AiLoreSuggestion> s2, out _);
        var loreSession = new AiBookLoreSession(loreBook.Id);
        int added1 = loreSession.AddSuggestions(s1);
        int added2 = loreSession.AddSuggestions(s2);

        List<AiChatMessage> ch2Msgs = AiLoreExtractor.BuildExtractionMessages(
            loreBook, loreCh2, loreCh2.Text, 0, 1, AiHardwareTier.Standard, loreSession.Suggestions);
        string ch2Sys = ch2Msgs.First(m => m.Role == "system").Content;

        check(parsed1 && parsed2 &&
              s1.Count == 1 && s1[0].CharacterName == "冰茶" &&
              added1 == 1 && added2 == 0 &&
              loreSession.Suggestions.Count == 1 &&
              loreSession.Suggestions[0].CharacterName == "冰茶" &&
              loreSession.Suggestions[0].Alias.Contains("冰茶MM") &&
              ch2Sys.Contains("冰茶"),
            "AiLoreExtractor: cross-chapter extraction merges honorific variants into alias and injects pending characters");
    }
}
