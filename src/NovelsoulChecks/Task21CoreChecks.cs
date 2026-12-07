using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 9 (DSH-Task-21) pure-logic checks:
/// - JSON Schema validity for Image Prompt &amp; Comic Storyboard Script
/// - Character (including attire/weapon custom attributes), 3-level Map Place, Codex Place, and Scene Excerpt prompt generation
/// - Think/fence stripping, malformed JSON fault tolerance, 6 art styles &amp; 6 composition presets (--ar formatting)
/// - On-demand Codex "视觉与改编" folder creation/reuse, provenance retention, failed-save rollback, zero manuscript mutation
/// - Comic storyboard generation: character visual anchor detection/injection, 9-field parsing &amp; shot-scale normalization
/// - Light-tier long-text auto-segmentation with continuous shot numbering &amp; progress callbacks
/// - Single-shot image prompt linkage, StatTable &amp; FormattedText Codex archival, TXT &amp; UTF-8 BOM RFC-4180 CSV export
/// - CancellationToken immediate abort &amp; strict cross-book isolation
/// </summary>
internal static class Task21CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        Console.WriteLine("[stage] task21 core checks (AI image prompts & comic storyboard)");

        string caseRoot = Path.Combine(root, "task21-core");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        // 1. Validate both JSON Schemas
        bool schemasValid = false;
        try
        {
            using JsonDocument imgSchema = JsonDocument.Parse(AiImagePromptGenerator.ImagePromptJsonSchema);
            using JsonDocument comicSchema = JsonDocument.Parse(AiComicScriptGenerator.ComicScriptJsonSchema);
            schemasValid =
                imgSchema.RootElement.GetProperty("properties").TryGetProperty("positive_prompt_en", out _) &&
                imgSchema.RootElement.GetProperty("properties").TryGetProperty("negative_prompt_en", out _) &&
                imgSchema.RootElement.GetProperty("properties").TryGetProperty("character_anchor", out _) &&
                comicSchema.RootElement.GetProperty("properties").GetProperty("shots").GetProperty("items")
                    .GetProperty("properties").TryGetProperty("duration_seconds", out _);
        }
        catch { schemasValid = false; }
        check(schemasValid && AiImagePromptGenerator.StylePresets.Count == 6 && AiImagePromptGenerator.CompositionPresets.Count == 6,
            "Task 21: ImagePrompt & ComicScript JSON Schemas and 6x6 style/composition presets are valid");

        // Build Book A (with rich character custom attributes, 3-level map, codex places, and chapters)
        var chapA1 = new Entry
        {
            Kind = "章节",
            Title = "第一章 雪夜拔剑",
            Text = "鹅毛大雪压弯松枝。青霜阁剑修陆离手握寒星剑站在冰崖边缘，玄色斗篷猎猎作响。" +
                   "远处雾港灯塔透出微光，他低声道：“今晚必须守住山门，绝不退半步。”"
        };
        var bookA = new Book { Title = "任务21·甲书", Entries = { chapA1 } };
        KbCard luLi = CharacterModel.Create(bookA, "陆离");
        CharacterModel.SetFaction(luLi, "青霜阁");
        CharacterModel.SetTags(luLi, new[] { "剑修", "主角" });
        KbType roleType = bookA.Knowledge!.FindType(luLi.TypeId)!;
        CharacterModel.WriteText(luLi, CharacterModel.EnsureBaseField(roleType, RoleFields.Alias, "别名", KbFieldKind.SingleLine), "寒星剑客");
        CharacterModel.WriteText(luLi, CharacterModel.EnsureBaseField(roleType, RoleFields.Appearance, "外貌", KbFieldKind.Multiline), "黑发束冠，眉目冷峻，左颊有浅疤");
        CharacterModel.WriteText(luLi, CharacterModel.EnsureBaseField(roleType, RoleFields.Personality, "性格", KbFieldKind.Multiline), "沉静克制，重诺守信");
        KbField attireField = CharacterModel.EnsureAttribute(roleType, "服饰", KbFieldKind.SingleLine);
        KbField weaponField = CharacterModel.EnsureAttribute(roleType, "兵器", KbFieldKind.SingleLine);
        CharacterModel.WriteText(luLi, attireField, "玄色暗纹长袍配银丝披风");
        CharacterModel.WriteText(luLi, weaponField, "寒星长剑（冰蓝剑穗）");
        CharacterModel.AddSource(luLi, chapA1, "青霜阁剑修陆离手握寒星剑", 9, 13);

        // Codex place card in system "places" folder
        List<CodexFolder> foldersA = CodexRules.EnsureDefaultFolders(bookA);
        CodexFolder placesFolder = CodexRules.FindSystemFolder(foldersA, CodexRules.PlacesKey)!;
        Memo cliffMemo = MemoModel.New(bookA, "冰崖山门", "终年积雪的峭壁古道，悬崖下是深不见底的云海。", "mist",
            new MemoSource { EntryId = chapA1.Id, EntryTitle = chapA1.Title, Excerpt = "站在冰崖边缘", StartOffset = 22, Length = 6 });
        cliffMemo.FolderId = placesFolder.Id;

        // 3-level map markers
        NovelMap rootMap = bookA.EnsureMap();
        var regionMarker = new MapMarker { Name = "北境雪域", Kind = MapMarkerKind.Region, X = 0.4, Y = 0.3, Notes = "常年冰封" };
        rootMap.Markers.Add(regionMarker);
        SubMapEntry sub2 = rootMap.CreateSubMap(rootMap.Id, regionMarker, name: "北境雪域");
        var sectMarker = new MapMarker { Name = "青霜山门", Kind = MapMarkerKind.Sect, X = 0.5, Y = 0.5, Notes = "雪崖古宗", MemoId = cliffMemo.Id };
        sub2.Map.Markers.Add(sectMarker);
        store.Save(bookA);

        // Build Book B (isolated)
        var chapB1 = new Entry { Kind = "章节", Title = "第一章 炽沙", Text = "烈日炙烤着黄金沙海，商队缓缓前行。" };
        var bookB = new Book { Title = "任务21·乙书", Entries = { chapB1 } };
        CharacterModel.Create(bookB, "沙狐");
        store.Save(bookB);

        string originalChapA1Text = chapA1.Text;
        var settings = new AiSettings { Tier = AiHardwareTier.Light, Model = "qwen3:4b", Temperature = 0.7 };

        // 2. Character prompt context extraction & Mock structured generation (<think> + ```json tolerance)
        string capturedPromptBody = "";
        var mockImgHandler = new MockTask21Handler(reqBody =>
        {
            capturedPromptBody = reqBody;
            return "<think>thinking about costume</think>\n```json\n" +
                   """
                   {
                     "visual_description_zh": "雪夜冰崖上的黑发剑修陆离，身披玄色暗纹长袍与银丝披风，手握冰蓝剑穗的寒星长剑。",
                     "positive_prompt_en": "masterpiece, best quality, Chinese ink wash painting, xianxia swordsman Lu Li, black hair tied with jade crown, subtle scar on left cheek, dark embroidered robe with silver-threaded cloak, holding frosty starlight sword with ice-blue tassel, snowy cliff at night, full body standing portrait",
                     "negative_prompt_en": "lowres, bad anatomy, extra fingers, watermark, text",
                     "character_anchor": "young male swordsman, black hair with jade crown, subtle left cheek scar, dark robe, silver cloak, ice-blue tassel sword"
                   }
                   """ + "\n```";
        });
        using var imgClient = new OllamaClient(mockImgHandler);

        var charInput = new AiImagePromptInput
        {
            Book = bookA,
            SubjectKind = AiImageSubjectKind.Character,
            CharacterCardId = luLi.Id,
            StylePreset = AiArtStylePreset.InkXianxia,
            CompositionPreset = AiCompositionPreset.FullBodyPortrait,
            CustomDetailNote = "风雪飘落、衣袂翻飞",
            Tier = settings.Tier
        };

        AiImagePromptResult charResult = AiImagePromptGenerator.GenerateAsync(imgClient, settings, charInput).GetAwaiter().GetResult();
        string mjFormatted = charResult.Data != null
            ? AiImagePromptGenerator.FormatMidjourneyPositive(charResult.Data, AiCompositionPreset.FullBodyPortrait)
            : "";
        check(charResult.Success && charResult.Data != null &&
              capturedPromptBody.Contains("玄色暗纹长袍配银丝披风") &&
              capturedPromptBody.Contains("寒星长剑") &&
              capturedPromptBody.Contains("青霜阁") &&
              !capturedPromptBody.Contains("沙狐") &&
              charResult.Data.PositivePromptEn.Contains("xianxia swordsman") &&
              charResult.Data.CharacterAnchor.Contains("ice-blue tassel") &&
              mjFormatted.EndsWith("--ar 2:3", StringComparison.Ordinal),
            "Task 21: character image prompt reads appearance/attire/weapon/faction, strips think+fence, formats --ar, and isolates books");

        // 3. Map place (multi-level breadcrumb), Codex place, and Scene excerpt collection & prompt building
        List<AiMapPlaceOption> mapPlaces = AiImagePromptGenerator.CollectMapPlaces(bookA);
        List<AiCodexPlaceOption> codexPlaces = AiImagePromptGenerator.CollectCodexPlaces(bookA);
        AiMapPlaceOption? deepSect = mapPlaces.FirstOrDefault(p => p.MarkerId == sectMarker.Id);
        string sceneCtx = AiImagePromptGenerator.BuildSubjectContextSummary(new AiImagePromptInput
        {
            Book = bookA,
            SubjectKind = AiImageSubjectKind.SceneExcerpt,
            SceneChapter = chapA1,
            SceneExcerpt = "陆离手握寒星剑站在冰崖边缘",
            StylePreset = AiArtStylePreset.CinematicRealistic,
            CompositionPreset = AiCompositionPreset.WideEstablishingScene
        }, out _);
        check(deepSect != null && deepSect.Depth == 2 && deepSect.BreadcrumbTitle.Contains("北境雪域") &&
              deepSect.LinkedDescription.Contains("冰崖山门") &&
              codexPlaces.Any(p => p.Id == cliffMemo.Id) &&
              sceneCtx.Contains("玄色暗纹长袍"),
            "Task 21: collects multi-level map places with linked codex text, codex places, and scene excerpt character anchors");

        // 4. Malformed JSON fault tolerance
        AiImagePromptResult badParse = AiImagePromptGenerator.ParseImagePromptResponse("{ broken json", AiArtStylePreset.Anime2D, AiCompositionPreset.HalfBodyPortrait);
        check(!badParse.Success && badParse.ErrorKind == AiErrorKind.InvalidResponse,
            "Task 21: malformed image prompt JSON degrades safely without crashing");

        // 5. Save image prompt to Codex "视觉与改编" folder (auto-create, idempotent reuse, provenance, failed-save rollback)
        bool failedRollbackOk = !AiImagePromptGenerator.SaveToCodex(
            bookA, charResult.Data!, charInput, () => "simulated IO lock", out _, out string? rollbackErr);
        bool noFolderAfterFailedSave = bookA.CodexFolders!.All(f => f.Name != AiImagePromptGenerator.VisualAdaptationFolderName);

        bool savedOk1 = AiImagePromptGenerator.SaveToCodex(
            bookA, charResult.Data!, charInput, () => { store.Save(bookA); return null; }, out Memo? savedPromptMemo1, out _);
        bool savedOk2 = AiImagePromptGenerator.SaveToCodex(
            bookA, charResult.Data!, charInput, () => { store.Save(bookA); return null; }, out Memo? savedPromptMemo2, out _);

        Book reloadedA = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        int visualFolderCount = reloadedA.CodexFolders!.Count(f => f.Name == AiImagePromptGenerator.VisualAdaptationFolderName);
        CodexFolder? visualFolder = reloadedA.CodexFolders!.FirstOrDefault(f => f.Name == AiImagePromptGenerator.VisualAdaptationFolderName);
        check(failedRollbackOk && !string.IsNullOrEmpty(rollbackErr) && noFolderAfterFailedSave &&
              savedOk1 && savedOk2 && savedPromptMemo1 != null && savedPromptMemo2 != null &&
              visualFolderCount == 1 && visualFolder != null &&
              savedPromptMemo1.FolderId == visualFolder.Id &&
              savedPromptMemo1.Source?.EntryId == chapA1.Id &&
              savedPromptMemo1.Text.Contains("【关联角色】陆离") &&
              !savedPromptMemo1.Text.Contains("## ") &&
              reloadedA.Entries.Single(e => e.Id == chapA1.Id).Text == originalChapA1Text,
            "Task 21: saving image prompt auto-creates & reuses '视觉与改编' folder, keeps provenance, rolls back on failure, and never touches chapter text");

        // 6. Comic Storyboard: Light-tier long-text auto-segmentation, character anchor injection, continuous shot numbering, progress
        string longText = string.Join("\n", Enumerable.Range(1, 45).Select(i =>
            $"第{i}段：鹅毛大雪中，陆离握紧寒星剑迈步前行，冰崖山门前风声呼啸，远方火光摇曳。"));
        List<string> lightChunks = AiComicScriptGenerator.SplitTextIntoChunks(longText, AiHardwareTier.Light);
        List<string> enhancedChunks = AiComicScriptGenerator.SplitTextIntoChunks(longText, AiHardwareTier.Enhanced);
        check(lightChunks.Count >= 2 && enhancedChunks.Count == 1 && AiComicScriptGenerator.NormalizeShotScale("Close-up") == "特写",
            "Task 21: Light tier splits long chapter into multiple chunks while Enhanced keeps single chunk and normalizes shot scales");

        int chunkCalls = 0;
        bool anchorInjectedInRequest = false;
        var progressSnapshots = new List<AiComicGenerationProgress>();
        var mockComicHandler = new MockTask21Handler(reqBody =>
        {
            if (reqBody.Contains("positive_prompt_en", StringComparison.Ordinal))
            {
                return """
                    {
                      "visual_description_zh": "单镜特写：陆离凝视雪夜远方，剑光映照眼眸。",
                      "positive_prompt_en": "close-up anime shot, Lu Li swordsman eyes reflecting sword light, falling snow, dramatic lighting",
                      "negative_prompt_en": "lowres, blurry, text",
                      "character_anchor": "Lu Li, black hair, subtle cheek scar, dark robe"
                    }
                    """;
            }

            int call = Interlocked.Increment(ref chunkCalls);
            if (reqBody.Contains("玄色暗纹长袍配银丝披风")) anchorInjectedInRequest = true;
            if (call == 1)
            {
                return """
                    {
                      "episode_title": "第一话·雪夜拔剑",
                      "shots": [
                        {
                          "shot_number": 1,
                          "shot_scale": "Wide establishing",
                          "camera_movement": "航拍缓推",
                          "visual_description": "暴雪笼罩的冰崖古道与远方雾港灯塔微光。",
                          "characters_and_action": "陆离独立崖边，玄袍猎猎。",
                          "dialogue": "",
                          "narration": "雪落无声，山门将倾。",
                          "sound_bgm": "寒风呼啸、低沉大提琴",
                          "duration_seconds": 5
                        },
                        {
                          "shot_number": 2,
                          "shot_scale": "特写",
                          "camera_movement": "快速推镜",
                          "visual_description": "寒星剑出鞘半寸，剑身映出冷峻双眸。",
                          "characters_and_action": "陆离拇指顶开剑格，神色坚毅。",
                          "dialogue": "今晚必须守住山门，绝不退半步。",
                          "narration": "",
                          "sound_bgm": "清越剑鸣",
                          "duration_seconds": 4
                        }
                      ]
                    }
                    """;
            }
            // Deliberately return shot_number=1 in chunk 2 to prove continuous renumbering works!
            return """
                {
                  "episode_title": "忽略续段标题",
                  "shots": [
                    {
                      "shot_number": 1,
                      "shot_scale": "中景",
                      "camera_movement": "横摇跟拍",
                      "visual_description": "山门石阶上雪尘飞扬，剑气划开雪幕。",
                      "characters_and_action": "陆离振剑立于门前，迎风而立。",
                      "dialogue": "来者何人？",
                      "narration": "决战序幕就此拉开。",
                      "sound_bgm": "战鼓渐起",
                      "duration_seconds": 6
                    }
                  ]
                }
                """;
        });
        using var comicClient = new OllamaClient(mockComicHandler);

        AiComicScriptResult comicResult = AiComicScriptGenerator.GenerateScriptAsync(
            comicClient,
            settings,
            bookA,
            chapA1,
            longText,
            AiComicSourceMode.Chapter,
            stylePreset: AiArtStylePreset.Anime2D,
            onProgress: p => progressSnapshots.Add(p),
            maxChunkCharsOverride: 600).GetAwaiter().GetResult();

        check(comicResult.Success && comicResult.Script != null &&
              chunkCalls >= 2 && anchorInjectedInRequest &&
              comicResult.Script.Title == "第一话·雪夜拔剑" &&
              comicResult.Script.Shots.Count == chunkCalls + 1 &&
              comicResult.Script.Shots.Select(s => s.ShotNumber).SequenceEqual(Enumerable.Range(1, comicResult.Script.Shots.Count)) &&
              comicResult.Script.Shots[0].ShotScale == "远景" &&
              comicResult.Script.CharacterAnchors.Any(a => a.CardId == luLi.Id) &&
              progressSnapshots.Any(p => p.IsCompleted && p.TotalChunks == chunkCalls),
            "Task 21: comic storyboard segments long text, injects character anchors, normalizes scales, and keeps continuous shot numbers");

        // 7. Single-shot image prompt linkage
        AiComicShot shot2 = comicResult.Script!.Shots[1];
        AiImagePromptResult shotPromptRes = AiComicScriptGenerator.GenerateShotImagePromptAsync(
            comicClient, settings, bookA, comicResult.Script, shot2, AiArtStylePreset.Anime2D).GetAwaiter().GetResult();
        check(shotPromptRes.Success && shot2.GeneratedImagePrompt != null &&
              shot2.GeneratedImagePrompt.PositivePromptEn.Contains("sword light"),
            "Task 21: single-shot image prompt generation populates shot.GeneratedImagePrompt");

        // 8. Save storyboard to Codex ("视觉与改编") as StatTable & FormattedText + disk round-trip
        bool savedTableOk = AiComicScriptGenerator.SaveScriptToCodex(
            bookA, comicResult.Script, AiComicCodexSaveFormat.StatTable,
            () => { store.Save(bookA); return null; }, out Memo? tableMemo, out _);
        bool savedTextOk = AiComicScriptGenerator.SaveScriptToCodex(
            bookA, comicResult.Script, AiComicCodexSaveFormat.FormattedText,
            () => { store.Save(bookA); return null; }, out Memo? textMemo, out _);

        Book reloadedAfterComic = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        Memo? loadedTableMemo = tableMemo != null ? MemoModel.Find(reloadedAfterComic, tableMemo.Id) : null;
        check(savedTableOk && savedTextOk && loadedTableMemo != null && textMemo != null &&
              loadedTableMemo.Structure?.Kind == CodexTemplateKind.StatTable &&
              loadedTableMemo.Structure.Columns?.Count == 10 &&
              loadedTableMemo.Structure.Rows?.Count == comicResult.Script.Shots.Count &&
              loadedTableMemo.Structure.Rows[1][9].Contains("sword light") &&
              loadedTableMemo.Source?.EntryId == chapA1.Id &&
              CodexRules.StructuralProblem(reloadedAfterComic) == null &&
              reloadedAfterComic.Entries.Single(e => e.Id == chapA1.Id).Text == originalChapA1Text,
            "Task 21: storyboard saves as valid Codex StatTable & FormattedText in '视觉与改编' with MemoSource and zero manuscript changes");

        // 9. Export TXT & UTF-8 BOM RFC-4180 CSV (including comma/quote/newline escaping)
        shot2.Dialogue = "“守住山门,”他说,\n\"绝不退缩\"";
        string txtPath = Path.Combine(caseRoot, "storyboard.txt");
        string csvPath = Path.Combine(caseRoot, "storyboard.csv");
        AiComicScriptGenerator.ExportPlainText(txtPath, comicResult.Script);
        AiComicScriptGenerator.ExportCsv(csvPath, comicResult.Script);
        string txtContent = File.ReadAllText(txtPath, Encoding.UTF8);
        byte[] csvBytes = File.ReadAllBytes(csvPath);
        string csvContent = File.ReadAllText(csvPath, Encoding.UTF8);
        bool hasUtf8Bom = csvBytes.Length >= 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF;
        check(txtContent.Contains("【第 2 镜】") && txtContent.Contains("sword light") &&
              hasUtf8Bom && csvContent.Contains("镜号,景别,运镜/转场") &&
              csvContent.Contains("\"\"绝不退缩\"\""),
            "Task 21: TXT and UTF-8 BOM RFC-4180 CSV export preserve all storyboard fields and escape quotes/commas/newlines");

        // 10. CancellationToken immediate abort & cross-book isolation
        using var cancelCts = new CancellationTokenSource();
        var gatedHandler = new GatedCancelHandler(cancelCts);
        using var cancelClient = new OllamaClient(gatedHandler);
        AiComicScriptResult cancelRes = AiComicScriptGenerator.GenerateScriptAsync(
            cancelClient, settings, bookA, chapA1, chapA1.Text, AiComicSourceMode.Chapter, ct: cancelCts.Token).GetAwaiter().GetResult();

        List<AiComicCharacterAnchor> bookBAnchors = AiComicScriptGenerator.DetectAppearingCharacters(bookB, chapA1.Text);
        check(!cancelRes.Success && cancelRes.ErrorKind == AiErrorKind.Canceled &&
              bookBAnchors.Count == 0 &&
              bookB.CodexFolders == null,
            "Task 21: CancellationToken cancels generation cleanly and Book B remains strictly isolated from Book A");
    }

    private sealed class MockTask21Handler : HttpMessageHandler
    {
        private readonly Func<string, string> responder;
        public MockTask21Handler(Func<string, string> responder) => this.responder = responder;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string rawBody = request.Content != null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : "";
            string decoded = DecodeMessagesText(rawBody);
            string content = responder(decoded);
            string envelope = JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = true });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(envelope, Encoding.UTF8, "application/json")
            };
        }

        private static string DecodeMessagesText(string rawJson)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(rawJson);
                var sb = new StringBuilder();
                if (doc.RootElement.TryGetProperty("format", out JsonElement fmt))
                    sb.AppendLine(fmt.GetRawText());
                if (doc.RootElement.TryGetProperty("messages", out JsonElement msgs) && msgs.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement m in msgs.EnumerateArray())
                    {
                        if (m.TryGetProperty("content", out JsonElement c) && c.ValueKind == JsonValueKind.String)
                            sb.AppendLine(c.GetString());
                    }
                }
                return sb.ToString();
            }
            catch
            {
                return rawJson;
            }
        }
    }

    private sealed class GatedCancelHandler : HttpMessageHandler
    {
        private readonly CancellationTokenSource ctsToCancel;
        public GatedCancelHandler(CancellationTokenSource ctsToCancel) => this.ctsToCancel = ctsToCancel;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ctsToCancel.Cancel();
            await Task.Delay(5000, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
