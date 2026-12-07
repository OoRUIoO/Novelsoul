using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 8 (DSH-Task-20) core checks:
/// - JSON Schema validity &amp; structured chapter extraction via Mock HttpMessageHandler
/// - &lt;think&gt; / markdown fence unwrapping, Chinese/case-insensitive enum normalization, exact provenance offset
/// - Malformed / truncated JSON fault tolerance (never throws; batch continues healthy chapters)
/// - Oversized chapter auto-segmentation for Light hardware tier &amp; cross-segment deduplication
/// - Batch chapter-range extraction: progress, Pause -&gt; Resume gate, mid-batch Cancel keeping completed items
/// - Non-destructive conflict merge (existing character faction/summary/tags &amp; handwritten memos untouched)
/// - Multi-step UndoLastApply rollback, failed-save rollback, manuscript zero-modification invariant
/// - Per-book isolation &amp; 4 creative discussion presets
/// </summary>
public static class Task20CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task20");
        Directory.CreateDirectory(folder);

        RunSchemaAndParsingChecks(check);
        RunSegmentationAndBatchChecks(check);
        RunConflictMergeAndUndoChecks(folder, check);
        RunIsolationAndPresetChecks(check);
    }

    private static void RunSchemaAndParsingChecks(Action<bool, string> check)
    {
        // 1. ExtractionJsonSchema is valid JSON Schema with all 4 required arrays
        using (JsonDocument schemaDoc = JsonDocument.Parse(AiLoreExtractor.ExtractionJsonSchema))
        {
            JsonElement props = schemaDoc.RootElement.GetProperty("properties");
            bool hasAllFour =
                props.TryGetProperty("new_characters", out _) &&
                props.TryGetProperty("character_updates", out _) &&
                props.TryGetProperty("new_relations", out _) &&
                props.TryGetProperty("codex_entries", out _);
            check(hasAllFour, "Task 20: ExtractionJsonSchema is valid JSON and defines all four lore arrays");
        }

        // 2. Single-chapter structured extraction with Mock HttpMessageHandler + <think>/fence unwrap + provenance offset
        var book = new Book { Title = "雾港异闻录" };
        var chap1 = new Entry
        {
            Kind = "章节",
            Title = "第一章 夜钟",
            Text = "夜雨拍打着旧码头的石阶。林岚推开灯塔铁门，见到了身披灰斗篷的沈砚。\n沈砚自称来自星轨阁，手中握着一枚刻有潮汐纹的青铜钥匙。"
        };
        book.Entries.Add(chap1);
        var existingLin = CharacterModel.Create(book, "林岚");
        CharacterModel.SetFaction(existingLin, "潮汐会");

        string mockStructuredPayload =
            "<think>先梳理出场人物与设定。</think>\n" +
            "```json\n" +
            """
            {
              "new_characters": [
                {
                  "name": "沈砚",
                  "alias": "灰袍客",
                  "faction": "星轨阁",
                  "tags": ["神秘", "来客"],
                  "summary": "持青铜钥匙登门灯塔的灰袍旅人。",
                  "appearance": "身披灰斗篷",
                  "personality": "沉静克制",
                  "history": "雨夜造访雾港旧码头",
                  "excerpt": "身披灰斗篷的沈砚"
                },
                {
                  "name": "林岚",
                  "faction": "未知阵营",
                  "summary": "雨夜仍在旧灯塔值守。",
                  "excerpt": "林岚推开灯塔铁门"
                }
              ],
              "character_updates": [
                {
                  "name": "林岚",
                  "history_add": "在旧码头灯塔会见了沈砚。",
                  "excerpt": "林岚推开灯塔铁门"
                }
              ],
              "new_relations": [
                {
                  "source_name": "林岚",
                  "target_name": "沈砚",
                  "relation_name": "旧识",
                  "category": "友好",
                  "strength": "深",
                  "note": "雨夜密谈青铜钥匙",
                  "excerpt": "见到了身披灰斗篷的沈砚"
                }
              ],
              "codex_entries": [
                {
                  "title": "星轨阁",
                  "folder_key": "势力宗门",
                  "content": "与雾港潮汐纹青铜钥匙相关的神秘组织。",
                  "excerpt": "沈砚自称来自星轨阁"
                },
                {
                  "title": "潮汐纹青铜钥匙",
                  "folder_key": "world",
                  "content": "刻有潮汐纹路的古老钥匙。",
                  "excerpt": "刻有潮汐纹的青铜钥匙"
                }
              ]
            }
            """ + "\n```";

        using var client = new OllamaClient(new FuncHttpHandler((req, _) =>
        {
            string resp = JsonSerializer.Serialize(new
            {
                message = new { role = "assistant", content = mockStructuredPayload },
                done = true
            });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resp, Encoding.UTF8, "application/json")
            });
        }));

        AiChapterExtractionResult extracted = AiLoreExtractor
            .ExtractChapterAsync(client, new AiSettings { Tier = AiHardwareTier.Standard, Model = "qwen3:8b" }, book, chap1)
            .GetAwaiter().GetResult();

        AiLoreSuggestion? shenNew = extracted.Suggestions.FirstOrDefault(s => s.Kind == AiSuggestionKind.NewCharacter && s.CharacterName == "沈砚");
        AiLoreSuggestion? linUpdate = extracted.Suggestions.FirstOrDefault(s => s.Kind == AiSuggestionKind.CharacterUpdate && s.CharacterName == "林岚");
        bool noDuplicateLinNew = extracted.Suggestions.All(s => !(s.Kind == AiSuggestionKind.NewCharacter && s.CharacterName == "林岚"));
        AiLoreSuggestion? rel = extracted.Suggestions.FirstOrDefault(s => s.Kind == AiSuggestionKind.NewRelation);
        AiLoreSuggestion? factionCodex = extracted.Suggestions.FirstOrDefault(s => s.Kind == AiSuggestionKind.CodexEntry && s.CodexTitle == "星轨阁");
        AiLoreSuggestion? worldCodex = extracted.Suggestions.FirstOrDefault(s => s.Kind == AiSuggestionKind.CodexEntry && s.CodexTitle == "潮汐纹青铜钥匙");

        int expectedOffset = chap1.Text.IndexOf("身披灰斗篷的沈砚", StringComparison.Ordinal);
        check(extracted.Success &&
              shenNew != null && shenNew.StartOffset == expectedOffset && shenNew.Length == "身披灰斗篷的沈砚".Length &&
              linUpdate != null && noDuplicateLinNew && linUpdate.History.Contains("会见了沈砚") &&
              rel != null && rel.RelationCategory == RelationCategory.Friendly && rel.RelationStrength == RelationStrength.Deep &&
              factionCodex != null && factionCodex.RecommendedFolderKey == CodexRules.FactionsKey &&
              worldCodex != null && worldCodex.RecommendedFolderKey == CodexRules.WorldKey,
            "Task 20: structured extraction unwraps <think>/fences, reclassifies existing character to update, normalizes enums, and locates exact excerpt offsets");

        // 3. Malformed / truncated JSON fault tolerance (never throws)
        bool parsedTruncated = AiLoreExtractor.TryParseExtractionJson(
            "{\"new_characters\":[{\"name\":\"半截角色\",\"summary\":\"截断了",
            book, chap1, out List<AiLoreSuggestion> badList, out string? badWarn);
        check(!parsedTruncated && badList.Count == 0 && !string.IsNullOrWhiteSpace(badWarn),
            "Task 20: truncated/malformed JSON is safely rejected with readable warning without throwing");
    }

    private static void RunSegmentationAndBatchChecks(Action<bool, string> check)
    {
        // 1. Long chapter auto-segmentation for Light hardware tier
        var longBook = new Book { Title = "长章分片书" };
        string para1 = "第一段登场新角色陆沉，他是北境剑客。" + new string('雪', 1500);
        string para2 = "第二段陆沉在霜月城外遇见旧友顾清。" + new string('风', 1500);
        var longChap = new Entry { Kind = "章节", Title = "第一章 长夜", Text = para1 + "\n\n" + para2 };
        longBook.Entries.Add(longChap);

        int segmentCalls = 0;
        using (var segClient = new OllamaClient(new FuncHttpHandler((req, _) =>
        {
            int callNo = Interlocked.Increment(ref segmentCalls);
            string payload = callNo == 1
                ? """{"new_characters":[{"name":"陆沉","summary":"北境剑客","excerpt":"陆沉"}],"character_updates":[],"new_relations":[],"codex_entries":[]}"""
                : """{"new_characters":[{"name":"陆沉","summary":"曾在霜月城外现身","excerpt":"霜月城"},{"name":"顾清","summary":"陆沉旧友","excerpt":"顾清"}],"character_updates":[],"new_relations":[],"codex_entries":[]}""";
            string resp = JsonSerializer.Serialize(new { message = new { role = "assistant", content = payload }, done = true });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resp, Encoding.UTF8, "application/json")
            });
        })))
        {
            AiChapterExtractionResult segResult = AiLoreExtractor
                .ExtractChapterAsync(segClient, new AiSettings { Tier = AiHardwareTier.Light, Model = "qwen3:4b" }, longBook, longChap)
                .GetAwaiter().GetResult();
            AiLoreSuggestion? lu = segResult.Suggestions.FirstOrDefault(s => s.CharacterName == "陆沉");
            check(segResult.Success && segmentCalls == 2 && segResult.Suggestions.Count == 2 &&
                  lu != null && lu.Summary.Contains("北境剑客") && lu.Summary.Contains("霜月城"),
                "Task 20: Light tier auto-segments oversized chapter and deduplicates/merges suggestions across segments");
        }

        // 2. Batch extraction: Pause -> Resume + resilient skip of malformed chapter
        var batchBook = new Book { Title = "批量梳理书" };
        var c1 = new Entry { Kind = "章节", Title = "第一章", Text = "甲角色苏明登场。" };
        var c2 = new Entry { Kind = "章节", Title = "第二章", Text = "这章模型返回半截畸形 JSON。" };
        var c3 = new Entry { Kind = "章节", Title = "第三章", Text = "丙地点青云崖出现。" };
        batchBook.Entries.AddRange(new[] { c1, c2, c3 });

        var session = new AiBookLoreSession(batchBook.Id);
        var job = new AiBatchExtractionJob();
        var ch1Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCh1 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int batchCallCount = 0;

        using (var batchClient = new OllamaClient(new FuncHttpHandler(async (req, ct) =>
        {
            int idx = Interlocked.Increment(ref batchCallCount);
            if (idx == 1)
            {
                ch1Started.TrySetResult(true);
                await releaseCh1.Task.WaitAsync(ct);
                string ok1 = """{"new_characters":[{"name":"苏明","summary":"第一章角色","excerpt":"苏明"}],"character_updates":[],"new_relations":[],"codex_entries":[]}""";
                return OkChatJson(ok1);
            }
            if (idx == 2)
            {
                // Truncated malformed JSON
                return OkChatJson("{\"new_characters\":[{\"name\":\"坏数据");
            }
            string ok3 = """{"new_characters":[],"character_updates":[],"new_relations":[],"codex_entries":[{"title":"青云崖","folder_key":"places","content":"险峻悬崖","excerpt":"青云崖"}]}""";
            return OkChatJson(ok3);
        })))
        {
            var pausedReached = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<AiBatchProgress> runTask = job.RunAsync(
                batchClient,
                new AiSettings { Tier = AiHardwareTier.Standard, Model = "qwen3:8b" },
                batchBook,
                session,
                new[] { c1, c2, c3 },
                prog =>
                {
                    if (prog.IsPaused) pausedReached.TrySetResult(true);
                });

            ch1Started.Task.Wait(2000);
            job.Pause();
            releaseCh1.TrySetResult(true);
            bool didPause = pausedReached.Task.Wait(2000);
            int callsWhilePaused = batchCallCount;
            job.Resume();
            AiBatchProgress finalProg = runTask.GetAwaiter().GetResult();

            check(didPause && callsWhilePaused == 1 &&
                  finalProg.IsCompleted && !finalProg.IsCanceled &&
                  finalProg.CompletedChapters == 3 && finalProg.FailedChapters == 1 &&
                  session.Suggestions.Count == 2 &&
                  session.Suggestions.Any(s => s.CharacterName == "苏明") &&
                  session.Suggestions.Any(s => s.CodexTitle == "青云崖"),
                "Task 20: batch job honors Pause/Resume gate, skips malformed chapter cleanly, and preserves healthy chapters");
        }

        // 3. Batch extraction: mid-batch Cancel aborts immediately and retains completed chapter suggestions
        var cancelSession = new AiBookLoreSession(batchBook.Id);
        var cancelJob = new AiBatchExtractionJob();
        var ch2Gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ch2Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int cancelCalls = 0;

        using (var cancelClient = new OllamaClient(new FuncHttpHandler(async (req, ct) =>
        {
            int idx = Interlocked.Increment(ref cancelCalls);
            if (idx == 1)
                return OkChatJson("""{"new_characters":[{"name":"苏明","summary":"已完成章节","excerpt":"苏明"}],"character_updates":[],"new_relations":[],"codex_entries":[]}""");
            ch2Started.TrySetResult(true);
            await ch2Gate.Task.WaitAsync(ct);
            return OkChatJson("""{"new_characters":[],"character_updates":[],"new_relations":[],"codex_entries":[]}""");
        })))
        {
            Task<AiBatchProgress> cancelTask = cancelJob.RunAsync(
                cancelClient,
                new AiSettings { Tier = AiHardwareTier.Standard, Model = "qwen3:8b" },
                batchBook,
                cancelSession,
                new[] { c1, c2, c3 });

            ch2Started.Task.Wait(2000);
            cancelJob.Cancel();
            AiBatchProgress canceledProg = cancelTask.GetAwaiter().GetResult();
            check(canceledProg.IsCanceled && cancelCalls == 2 &&
                  cancelSession.Suggestions.Count == 1 &&
                  cancelSession.Suggestions[0].CharacterName == "苏明",
                "Task 20: mid-batch Cancel aborts active HTTP request immediately and keeps suggestions from completed chapters");
        }
    }

    private static void RunConflictMergeAndUndoChecks(string folder, Action<bool, string> check)
    {
        var store = new BookStore(Path.Combine(folder, "Books"));
        var chap = new Entry { Kind = "章节", Title = "第一章 初逢", Text = "林岚站在旧灯塔下，与沈砚立下盟约，提及星轨阁。" };
        var book = new Book { Title = "冲突合并测试书", Entries = { chap } };

        // Author's handwritten character & handwritten memo (must NEVER be silently overwritten!)
        KbCard authorLin = CharacterModel.Create(book, "林岚");
        KbType roleType = book.Knowledge!.FindType(authorLin.TypeId)!;
        CharacterModel.SetFaction(authorLin, "潮汐会");
        CharacterModel.SetTags(authorLin, new[] { "主角" });
        KbField summaryField = CharacterModel.EnsureBaseField(roleType, RoleFields.Summary, "简介", KbFieldKind.Multiline);
        CharacterModel.WriteText(authorLin, summaryField, "作者手写简介：守灯十年。");

        Memo authorMemo = MemoModel.New(book, "星轨阁", "作者手写设定：古老天文组织。");
        List<CodexFolder> folders = CodexRules.EnsureDefaultFolders(book);
        Guid factionsId = CodexRules.FindSystemFolder(folders, CodexRules.FactionsKey)!.Id;
        authorMemo.FolderId = factionsId;
        store.Save(book);

        string manuscriptSnapshotBefore = JsonSerializer.Serialize(book.Entries);
        var session = new AiBookLoreSession(book.Id);

        // Batch 1: Update existing Lin + New Shen + Relation + Conflicting Codex title
        var sUpdateLin = new AiLoreSuggestion
        {
            BookId = book.Id,
            Kind = AiSuggestionKind.CharacterUpdate,
            ChapterId = chap.Id,
            ChapterTitle = chap.Title,
            Excerpt = "林岚站在旧灯塔下",
            CharacterName = "林岚",
            Faction = "星轨阁", // different from author's 潮汐会 -> must NOT overwrite Faction!
            Tags = new List<string> { "守夜人" },
            Summary = "在雨夜与来客会面。"
        };
        var sNewShen = new AiLoreSuggestion
        {
            BookId = book.Id,
            Kind = AiSuggestionKind.NewCharacter,
            ChapterId = chap.Id,
            ChapterTitle = chap.Title,
            Excerpt = "与沈砚立下盟约",
            CharacterName = "沈砚",
            Faction = "星轨阁",
            Summary = "神秘来客。"
        };
        var sRel = new AiLoreSuggestion
        {
            BookId = book.Id,
            Kind = AiSuggestionKind.NewRelation,
            ChapterId = chap.Id,
            ChapterTitle = chap.Title,
            Excerpt = "与沈砚立下盟约",
            SourceName = "林岚",
            TargetName = "沈砚",
            RelationName = "盟友",
            RelationCategory = RelationCategory.Friendly,
            RelationStrength = RelationStrength.Deep,
            RelationNote = "灯塔盟约"
        };
        var sCodexConflict = new AiLoreSuggestion
        {
            BookId = book.Id,
            Kind = AiSuggestionKind.CodexEntry,
            ChapterId = chap.Id,
            ChapterTitle = chap.Title,
            Excerpt = "提及星轨阁",
            CodexTitle = "星轨阁",
            RecommendedFolderKey = CodexRules.FactionsKey,
            CodexContent = "AI 提取补充：与青铜钥匙有关。"
        };
        session.AddSuggestions(new[] { sUpdateLin, sNewShen, sRel, sCodexConflict });

        // First test failed disk save rollback: must leave memory & statuses untouched
        bool failedSaveResult = AiLoreApplier.ApplySuggestions(
            book, session, new[] { sNewShen },
            saveBook: () => "模拟磁盘只读错误",
            out int failedApplied, out string? saveErr);
        check(!failedSaveResult && failedApplied == 0 && !string.IsNullOrWhiteSpace(saveErr) &&
              CharacterModel.Characters(book).Count == 1 &&
              sNewShen.Status == AiSuggestionStatus.Pending && !session.CanUndo,
            "Task 20: failed save during Apply rolls back memory state and keeps suggestions Pending");

        // Now apply Batch 1 cleanly to disk
        string? SaveBook() { try { store.Save(book); return null; } catch (Exception ex) { return ex.Message; } }
        bool applied1 = AiLoreApplier.ApplySuggestions(book, session, new[] { sUpdateLin, sNewShen, sRel, sCodexConflict }, SaveBook, out int count1, out _);

        Book reloadedAfterApply = store.Load(new List<string>()).Single(b => b.Id == book.Id);
        KbCard reloadedLin = CharacterModel.Characters(reloadedAfterApply).Single(c => c.Title == "林岚");
        KbType reloadedRoleType = reloadedAfterApply.Knowledge!.FindType(reloadedLin.TypeId)!;
        string linSummaryAfter = CharacterModel.ReadText(reloadedLin, CharacterModel.RoleField(reloadedAfterApply.Knowledge, reloadedLin, RoleFields.Summary));
        string linHistoryAfter = CharacterModel.ReadText(reloadedLin, CharacterModel.RoleField(reloadedAfterApply.Knowledge, reloadedLin, RoleFields.History));
        List<CharacterRelation> linOutgoing = CharacterModel.Outgoing(reloadedAfterApply, reloadedLin);
        Memo reloadedAuthorMemo = MemoModel.Find(reloadedAfterApply, authorMemo.Id)!;
        List<Memo> factionMemos = MemoModel.Active(reloadedAfterApply).Where(m => m.FolderId == factionsId).ToList();

        check(applied1 && count1 == 4 &&
              CharacterModel.GetFaction(reloadedLin) == "潮汐会" &&
              linHistoryAfter.Contains("星轨阁") &&
              CharacterModel.GetTags(reloadedLin).Contains("主角") && CharacterModel.GetTags(reloadedLin).Contains("守夜人") &&
              linSummaryAfter.Contains("作者手写简介：守灯十年。") && linSummaryAfter.Contains("【第一章 初逢补充】在雨夜与来客会面。") &&
              reloadedLin.Sources.Any(src => src.EntryId == chap.Id) &&
              linOutgoing.Any(r => r.TargetName == "沈砚" && r.Name == "盟友" && r.Category == RelationCategory.Friendly && r.Strength == RelationStrength.Deep && r.Note == "灯塔盟约") &&
              reloadedAuthorMemo.Text == "作者手写设定：古老天文组织。" &&
              factionMemos.Count == 2 && factionMemos.Any(m => m.Title == "星轨阁（第一章 初逢）" && m.Source?.EntryId == chap.Id),
            "Task 20: non-destructive apply preserves handwritten faction/summary/tags/memo, appends incremental traits, creates relation & separate codex entry with provenance");

        // Simulate author editing manuscript AFTER Apply, then clicking UndoLastApply: manuscript edit MUST survive!
        chap.Text += "\n作者采纳后又续写了一句正文。";
        string manuscriptAfterAuthorEdit = JsonSerializer.Serialize(book.Entries);

        bool undone = AiLoreApplier.UndoLastApply(book, session, SaveBook, out int restoredCount, out _);
        Book reloadedAfterUndo = store.Load(new List<string>()).Single(b => b.Id == book.Id);
        KbCard linAfterUndo = CharacterModel.Characters(reloadedAfterUndo).Single(c => c.Title == "林岚");
        string linSummaryUndo = CharacterModel.ReadText(linAfterUndo, CharacterModel.RoleField(reloadedAfterUndo.Knowledge, linAfterUndo, RoleFields.Summary));

        check(undone && restoredCount == 4 && !session.CanUndo &&
              CharacterModel.Characters(reloadedAfterUndo).Count == 1 &&
              linSummaryUndo == "作者手写简介：守灯十年。" &&
              MemoModel.Active(reloadedAfterUndo).Count == 1 &&
              session.Suggestions.All(s => s.Status == AiSuggestionStatus.Pending) &&
              JsonSerializer.Serialize(reloadedAfterUndo.Entries) == manuscriptAfterAuthorEdit &&
              manuscriptSnapshotBefore != manuscriptAfterAuthorEdit,
            "Task 20: UndoLastApply restores Knowledge/Memos/CodexFolders and Pending statuses while leaving post-apply manuscript edits 100% untouched");
    }

    private static void RunIsolationAndPresetChecks(Action<bool, string> check)
    {
        var bookA = new Book { Title = "甲书·雾港" };
        var chapA = new Entry { Kind = "章节", Title = "第一章", Text = "甲书独有正文。" };
        bookA.Entries.Add(chapA);
        CharacterModel.Create(bookA, "甲角林岚");

        var bookB = new Book { Title = "乙书·星海" };
        var chapB = new Entry { Kind = "章节", Title = "第一章", Text = "乙书独有正文_SECRET_B。" };
        bookB.Entries.Add(chapB);
        CharacterModel.Create(bookB, "乙角卡洛斯");

        // Extraction prompt for Book A must never contain Book B data
        List<AiChatMessage> msgsA = AiLoreExtractor.BuildExtractionMessages(bookA, chapA, chapA.Text, 0, 1, AiHardwareTier.Standard);
        string combinedA = string.Join("\n", msgsA.Select(m => m.Content));
        check(combinedA.Contains("甲角林岚") && !combinedA.Contains("乙角卡洛斯") && !combinedA.Contains("SECRET_B"),
            "Task 20: extraction prompt strictly isolates Book A from Book B");

        // Session store isolates suggestions and undo stacks by BookId
        var store = new AiLoreSessionStore();
        AiBookLoreSession sessA = store.GetOrCreate(bookA.Id);
        AiBookLoreSession sessB = store.GetOrCreate(bookB.Id);
        sessA.AddSuggestions(new[]
        {
            new AiLoreSuggestion { BookId = bookA.Id, Kind = AiSuggestionKind.NewCharacter, CharacterName = "甲新角色", ChapterId = chapA.Id }
        });
        // Attempting to add a Book B suggestion into Book A session is ignored
        sessA.AddSuggestions(new[]
        {
            new AiLoreSuggestion { BookId = bookB.Id, Kind = AiSuggestionKind.NewCharacter, CharacterName = "越权角色", ChapterId = chapB.Id }
        });
        check(sessA.PendingCount == 1 && sessB.PendingCount == 0,
            "Task 20: AiLoreSessionStore strictly isolates pending suggestions per book");

        // All 4 discussion presets build non-empty prompts and expected context recommendations
        string pPlot = AiLoreExtractor.BuildDiscussionPresetPrompt(AiDiscussionPreset.PlotForecast, bookA, chapA);
        string pPersona = AiLoreExtractor.BuildDiscussionPresetPrompt(AiDiscussionPreset.CharacterCheck, bookA, chapA);
        string pFore = AiLoreExtractor.BuildDiscussionPresetPrompt(AiDiscussionPreset.Foreshadowing, bookA, chapA);
        string pName = AiLoreExtractor.BuildDiscussionPresetPrompt(AiDiscussionPreset.NamingHelper, bookA, chapA, "寒冰剑法");
        check(pPlot.Contains("第一章") && pPersona.Contains("第一章") && pFore.Contains("第一章") && pName.Contains("寒冰剑法") &&
              AiLoreExtractor.RecommendedContextForPreset(AiDiscussionPreset.CharacterCheck).IncludeCharacters &&
              AiLoreExtractor.RecommendedContextForPreset(AiDiscussionPreset.Foreshadowing).IncludeCodex &&
              AiLoreExtractor.RecommendedContextForPreset(AiDiscussionPreset.NamingHelper).IncludeCodex,
            "Task 20: all four creative discussion presets generate localized prompts and recommended context flags");
    }

    private static HttpResponseMessage OkChatJson(string content)
    {
        string resp = JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = true });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(resp, Encoding.UTF8, "application/json")
        };
    }

    private sealed class FuncHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
