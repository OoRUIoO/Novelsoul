using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Novelsoul;

/// <summary>Source mode for AI comic storyboard generation.</summary>
public enum AiComicSourceMode
{
    Chapter,
    SelectedExcerpt
}

/// <summary>Codex archive representation for a generated comic storyboard script.</summary>
public enum AiComicCodexSaveFormat
{
    StatTable,
    FormattedText
}

/// <summary>One editable shot (panel/beat) in an AI comic storyboard script.</summary>
public sealed class AiComicShot
{
    public int ShotNumber { get; set; } = 1;
    public string ShotScale { get; set; } = "中景";
    public string CameraMovement { get; set; } = "固定";
    public string VisualDescription { get; set; } = "";
    public string CharactersAndAction { get; set; } = "";
    public string Dialogue { get; set; } = "";
    public string Narration { get; set; } = "";
    public string SoundBgm { get; set; } = "";
    public int DurationSeconds { get; set; } = 4;
    public AiImagePromptData? GeneratedImagePrompt { get; set; }

    public AiComicShot Clone() => new()
    {
        ShotNumber = ShotNumber,
        ShotScale = ShotScale,
        CameraMovement = CameraMovement,
        VisualDescription = VisualDescription,
        CharactersAndAction = CharactersAndAction,
        Dialogue = Dialogue,
        Narration = Narration,
        SoundBgm = SoundBgm,
        DurationSeconds = DurationSeconds,
        GeneratedImagePrompt = GeneratedImagePrompt?.Clone()
    };
}

/// <summary>One appearing character's visual consistency anchor detected from the current book.</summary>
public sealed record AiComicCharacterAnchor(Guid CardId, string Name, string Anchor);

/// <summary>Full editable AI comic storyboard script strictly scoped to a single book.</summary>
public sealed class AiComicScript
{
    public Guid BookId { get; set; }
    public string Title { get; set; } = "";
    public Guid? SourceEntryId { get; set; }
    public string SourceEntryTitle { get; set; } = "";
    public string SourceExcerpt { get; set; } = "";
    public int? SourceStartOffset { get; set; }
    public int? SourceLength { get; set; }
    public AiArtStylePreset PreferredStyle { get; set; } = AiArtStylePreset.Anime2D;
    public List<AiComicCharacterAnchor> CharacterAnchors { get; set; } = new();
    public List<AiComicShot> Shots { get; set; } = new();

    public int TotalDurationSeconds => Shots.Sum(s => Math.Clamp(s.DurationSeconds <= 0 ? 4 : s.DurationSeconds, 1, 120));

    public void RenumberShots()
    {
        for (int i = 0; i < Shots.Count; i++)
            Shots[i].ShotNumber = i + 1;
    }
}

/// <summary>Progress snapshot emitted during multi-chunk comic storyboard generation.</summary>
public sealed record AiComicGenerationProgress(
    int CompletedChunks,
    int TotalChunks,
    int ShotsGenerated,
    bool IsCompleted,
    bool IsCanceled,
    string? WarningOrError = null);

/// <summary>Result of generating a comic storyboard script.</summary>
public sealed record AiComicScriptResult(
    bool Success,
    AiComicScript? Script,
    AiErrorKind ErrorKind,
    string? WarningOrError);

/// <summary>
/// Pure-logic generator, archiver, and TXT/CSV exporter for AI Comic Storyboard Scripts (DSH Task 21, Skill 2).
/// Supports tier-based long-text auto-segmentation with continuous shot numbering, character visual anchor injection,
/// single-shot image prompt linkage, Codex StatTable/Text archival, and RFC-4180 UTF-8 BOM CSV export.
/// Zero WPF dependencies; strictly single-book isolated; never mutates chapter text.
/// </summary>
public static class AiComicScriptGenerator
{
    public static readonly IReadOnlyList<string> StandardShotScales = new[]
    {
        "特写", "近景", "中景", "全景", "远景"
    };

    /// <summary>Ollama JSON Schema constraining structured storyboard shot generation.</summary>
    public const string ComicScriptJsonSchema = """
        {
          "type": "object",
          "properties": {
            "episode_title": { "type": "string" },
            "shots": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "shot_number": { "type": "integer" },
                  "shot_scale": { "type": "string" },
                  "camera_movement": { "type": "string" },
                  "visual_description": { "type": "string" },
                  "characters_and_action": { "type": "string" },
                  "dialogue": { "type": "string" },
                  "narration": { "type": "string" },
                  "sound_bgm": { "type": "string" },
                  "duration_seconds": { "type": "number" }
                },
                "required": [
                  "shot_number",
                  "shot_scale",
                  "camera_movement",
                  "visual_description",
                  "characters_and_action",
                  "dialogue",
                  "narration",
                  "sound_bgm",
                  "duration_seconds"
                ]
              }
            }
          },
          "required": ["shots"]
        }
        """;

    public static int MaxChunkCharsForTier(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => 1200,
        AiHardwareTier.Enhanced => 6000,
        _ => 2800
    };

    /// <summary>Splits long chapter/excerpt text at paragraph and sentence boundaries according to hardware tier.</summary>
    public static List<string> SplitTextIntoChunks(string? text, AiHardwareTier tier, int? maxChunkCharsOverride = null)
    {
        var chunks = new List<string>();
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return chunks;

        int maxChars = Math.Max(120, maxChunkCharsOverride ?? MaxChunkCharsForTier(tier));
        if (trimmed.Length <= maxChars)
        {
            chunks.Add(trimmed);
            return chunks;
        }

        string[] paragraphs = trimmed.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var current = new StringBuilder();

        void FlushCurrent()
        {
            if (current.Length > 0)
            {
                chunks.Add(current.ToString().Trim());
                current.Clear();
            }
        }

        foreach (string rawPara in paragraphs)
        {
            string para = rawPara.Trim();
            if (para.Length == 0) continue;

            if (current.Length > 0 && current.Length + 1 + para.Length > maxChars)
                FlushCurrent();

            if (para.Length <= maxChars)
            {
                if (current.Length > 0) current.Append('\n');
                current.Append(para);
            }
            else
            {
                // Split an extra-long paragraph along sentence boundaries.
                int pos = 0;
                while (pos < para.Length)
                {
                    int remaining = para.Length - pos;
                    if (remaining <= maxChars)
                    {
                        chunks.Add(para[pos..].Trim());
                        break;
                    }

                    int cut = FindSentenceCut(para, pos, maxChars);
                    string piece = para.Substring(pos, cut - pos).Trim();
                    if (piece.Length > 0) chunks.Add(piece);
                    pos = cut;
                }
            }
        }

        FlushCurrent();
        return chunks;
    }

    private static int FindSentenceCut(string text, int start, int maxLen)
    {
        int endLimit = Math.Min(text.Length, start + maxLen);
        int minSearch = start + Math.Max(1, maxLen / 2);
        for (int i = endLimit - 1; i >= minSearch; i--)
        {
            char ch = text[i];
            if (ch is '。' or '！' or '？' or '.' or '!' or '?' or '；' or ';')
                return i + 1;
        }
        return endLimit;
    }

    /// <summary>Detects existing characters from the current book that appear by name or alias in the source text.</summary>
    public static List<AiComicCharacterAnchor> DetectAppearingCharacters(Book? book, string? text)
    {
        var result = new List<AiComicCharacterAnchor>();
        if (book == null || string.IsNullOrWhiteSpace(text)) return result;

        var seen = new HashSet<Guid>();
        foreach (KbCard card in CharacterModel.Characters(book))
        {
            if (string.IsNullOrWhiteSpace(card.Title)) continue;
            bool matched = text.Contains(card.Title.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!matched)
            {
                string aliasRaw = CharacterModel.ReadText(card, CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias));
                if (!string.IsNullOrWhiteSpace(aliasRaw))
                {
                    foreach (string alias in aliasRaw.Split(new[] { '、', ',', '，', '/', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string a = alias.Trim();
                        if (a.Length >= 2 && text.Contains(a, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                            break;
                        }
                    }
                }
            }

            if (matched && seen.Add(card.Id))
            {
                result.Add(new AiComicCharacterAnchor(
                    card.Id,
                    card.Title.Trim(),
                    AiImagePromptGenerator.BuildCharacterAnchorHint(book, card)));
            }
        }

        return result;
    }

    /// <summary>Normalizes zh/ja/en shot-scale aliases to standard Chinese cinematic scale terms.</summary>
    public static string NormalizeShotScale(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "中景";
        string s = raw.Trim();
        string lower = s.ToLowerInvariant();

        if (lower.Contains("特写") || lower.Contains("close-up") || lower.Contains("closeup") ||
            lower.Contains("ecu") || lower.Contains("cu") && lower.Length <= 4 || lower.Contains("クローズアップ"))
            return "特写";
        if (lower.Contains("近景") || lower.Contains("medium close") || lower.Contains("mcu") || lower.Contains("バスト"))
            return "近景";
        if (lower.Contains("中景") || lower.Contains("medium") || lower.Contains("ms") && lower.Length <= 4 || lower.Contains("ミディアム"))
            return "中景";
        if (lower.Contains("全景") || lower.Contains("full shot") || lower.Contains("full") || lower.Contains("フル"))
            return "全景";
        if (lower.Contains("远景") || lower.Contains("大远景") || lower.Contains("wide") ||
            lower.Contains("establishing") || lower.Contains("long shot") || lower.Contains("遠景") || lower.Contains("ロング"))
            return "远景";

        return s;
    }

    /// <summary>Infers an appropriate image composition preset from a shot's scale.</summary>
    public static AiCompositionPreset InferCompositionForShotScale(string? shotScale) => NormalizeShotScale(shotScale) switch
    {
        "特写" => AiCompositionPreset.CloseUpHeadshot,
        "近景" or "中景" => AiCompositionPreset.HalfBodyPortrait,
        "全景" => AiCompositionPreset.FullBodyPortrait,
        "远景" => AiCompositionPreset.WideEstablishingScene,
        _ => AiCompositionPreset.VerticalComicFrame
    };

    /// <summary>Builds chat messages for one storyboard generation chunk.</summary>
    public static List<AiChatMessage> BuildChunkMessages(
        Book book,
        string chapterTitle,
        string chunkText,
        int chunkIndex,
        int totalChunks,
        int nextShotNumber,
        string? previousShotSummary,
        IReadOnlyList<AiComicCharacterAnchor> anchors,
        AiArtStylePreset stylePreset)
    {
        AiArtStyleInfo styleInfo = AiImagePromptGenerator.GetStyleInfo(stylePreset);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ComicStoryboard);
        string systemPrompt = skill.SystemPrompt;

        var user = new StringBuilder();
        user.Append("【作品】《").Append(book.Title).Append("》\n");
        user.Append("【来源】").Append(chapterTitle);
        if (totalChunks > 1)
            user.Append($"（第 {chunkIndex + 1}/{totalChunks} 分段）");
        user.Append('\n');
        user.Append("【目标画风】").Append(Localization.T(styleInfo.NameKey))
            .Append("（").Append(styleInfo.StyleHintZh).Append("）\n");
        user.Append("【起始镜号】请从第 ").Append(nextShotNumber).Append(" 镜开始连续编号。\n");

        if (!string.IsNullOrWhiteSpace(previousShotSummary))
            user.Append("【上一段末镜衔接】").Append(previousShotSummary).Append('\n');

        if (anchors.Count > 0)
        {
            user.Append("\n【出场角色外貌一致性锚点（画面描写务必保持一致）】");
            foreach (AiComicCharacterAnchor anchor in anchors.Take(12))
                user.Append("\n- ").Append(anchor.Name).Append("：").Append(anchor.Anchor);
            user.Append('\n');
        }

        user.Append("\n【待改编小说正文】\n").Append(chunkText);

        return new List<AiChatMessage>
        {
            new("system", systemPrompt),
            new("user", user.ToString())
        };
    }

    /// <summary>Generates a structured comic storyboard script with automatic tier-based segmentation and shot continuity.</summary>
    public static async Task<AiComicScriptResult> GenerateScriptAsync(
        OllamaClient client,
        AiSettings settings,
        Book book,
        Entry? sourceChapter,
        string? sourceText,
        AiComicSourceMode mode,
        int? startOffset = null,
        int? length = null,
        AiArtStylePreset stylePreset = AiArtStylePreset.Anime2D,
        Action<AiComicGenerationProgress>? onProgress = null,
        int? maxChunkCharsOverride = null,
        CancellationToken ct = default)
    {
        if (client == null) throw new ArgumentNullException(nameof(client));
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        if (book == null) throw new ArgumentNullException(nameof(book));

        string effectiveText = !string.IsNullOrWhiteSpace(sourceText)
            ? sourceText.Trim()
            : (sourceChapter?.Text ?? "").Trim();

        if (effectiveText.Length == 0)
            return new AiComicScriptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("AiComic.StatusNoSource"));

        Entry? verifiedChapter = sourceChapter != null && book.Entries.Any(e => e.Id == sourceChapter.Id)
            ? sourceChapter
            : null;
        string chapterTitle = verifiedChapter?.Title ?? book.Title;

        List<string> chunks = SplitTextIntoChunks(effectiveText, settings.Tier, maxChunkCharsOverride);
        List<AiComicCharacterAnchor> anchors = DetectAppearingCharacters(book, effectiveText);

        int? resolvedOffset = startOffset;
        int? resolvedLength = length;
        if (verifiedChapter != null && resolvedOffset == null)
        {
            string probe = effectiveText.Length > 60 ? effectiveText[..60] : effectiveText;
            (int locStart, int locLen) = ManuscriptText.LocateExcerpt(verifiedChapter.Text, probe, null, null);
            resolvedOffset = locStart;
            resolvedLength = mode == AiComicSourceMode.SelectedExcerpt ? effectiveText.Length : locLen;
        }

        var script = new AiComicScript
        {
            BookId = book.Id,
            Title = mode == AiComicSourceMode.SelectedExcerpt
                ? $"{chapterTitle}（选段分镜）"
                : $"{chapterTitle} · 漫剧分镜",
            SourceEntryId = verifiedChapter?.Id,
            SourceEntryTitle = chapterTitle,
            SourceExcerpt = effectiveText.Length > 120 ? effectiveText[..120] + "…" : effectiveText,
            SourceStartOffset = resolvedOffset,
            SourceLength = resolvedLength,
            PreferredStyle = stylePreset,
            CharacterAnchors = anchors
        };

        AiTierPreset tierPreset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ComicStoryboard);
        var warnings = new List<string>();
        AiErrorKind lastErrorKind = AiErrorKind.None;
        string? lastShotSummary = null;

        for (int i = 0; i < chunks.Count; i++)
        {
            if (ct.IsCancellationRequested)
            {
                script.RenumberShots();
                onProgress?.Invoke(new AiComicGenerationProgress(i, chunks.Count, script.Shots.Count, false, true));
                return new AiComicScriptResult(false, script.Shots.Count > 0 ? script : null, AiErrorKind.Canceled,
                    Localization.T("AiComic.ProgressCanceled", script.Shots.Count));
            }

            onProgress?.Invoke(new AiComicGenerationProgress(i, chunks.Count, script.Shots.Count, false, false));

            int nextShotNumber = script.Shots.Count + 1;
            List<AiChatMessage> messages = BuildChunkMessages(
                book, chapterTitle, chunks[i], i, chunks.Count, nextShotNumber, lastShotSummary, anchors, stylePreset);

            var request = new AiChatRequest
            {
                Endpoint = settings.Endpoint,
                AllowLanEndpoint = settings.AllowLanEndpoint,
                Model = settings.Model,
                Messages = messages,
                Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature),
                NumCtx = tierPreset.OllamaNumCtx
            };

            AiStructuredRetryResult raw;
            try
            {
                raw = await client.GenerateStructuredWithRetryAsync(
                    request,
                    ComicScriptJsonSchema,
                    ValidateChunkOutput,
                    skill.ValidatorRetryHints,
                    maxRetries: 1,
                    ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                script.RenumberShots();
                onProgress?.Invoke(new AiComicGenerationProgress(i, chunks.Count, script.Shots.Count, false, true));
                return new AiComicScriptResult(false, script.Shots.Count > 0 ? script : null, AiErrorKind.Canceled,
                    Localization.T("AiComic.ProgressCanceled", script.Shots.Count));
            }

            if (!raw.Success)
            {
                lastErrorKind = raw.ErrorKind;
                if (raw.ErrorKind is AiErrorKind.ConnectionRefused or AiErrorKind.InvalidEndpoint or AiErrorKind.ModelNotFound)
                {
                    script.RenumberShots();
                    onProgress?.Invoke(new AiComicGenerationProgress(i, chunks.Count, script.Shots.Count, false, false, raw.ErrorMessage));
                    return new AiComicScriptResult(false, script.Shots.Count > 0 ? script : null, raw.ErrorKind, raw.ErrorMessage);
                }
                warnings.Add($"第 {i + 1} 段：{raw.ErrorMessage}");
                continue;
            }

            if (!raw.ValidationPassed && !string.IsNullOrWhiteSpace(raw.ErrorMessage))
                warnings.Add($"第 {i + 1} 段校验提示：{raw.ErrorMessage}");

            (List<AiComicShot> parsedShots, string? epTitle, string? parseErr) = ParseChunkResponse(raw.Content);
            if (parseErr != null)
            {
                lastErrorKind = AiErrorKind.InvalidResponse;
                warnings.Add($"第 {i + 1} 段：{parseErr}");
                continue;
            }

            if (i == 0 && !string.IsNullOrWhiteSpace(epTitle))
                script.Title = epTitle.Trim();

            foreach (AiComicShot shot in parsedShots)
                script.Shots.Add(shot);

            script.RenumberShots();
            if (script.Shots.Count > 0)
            {
                AiComicShot tail = script.Shots[^1];
                lastShotSummary = $"第 {tail.ShotNumber} 镜（{tail.ShotScale}/{tail.CameraMovement}）：{tail.VisualDescription}";
                if (lastShotSummary.Length > 120) lastShotSummary = lastShotSummary[..120] + "…";
            }

            onProgress?.Invoke(new AiComicGenerationProgress(i + 1, chunks.Count, script.Shots.Count, false, false));
        }

        script.RenumberShots();
        if (script.Shots.Count == 0)
        {
            string err = warnings.Count > 0 ? string.Join("；", warnings) : Localization.T("Ai.Err.InvalidResponse", "no shots");
            onProgress?.Invoke(new AiComicGenerationProgress(chunks.Count, chunks.Count, 0, true, false, err));
            return new AiComicScriptResult(false, null, lastErrorKind == AiErrorKind.None ? AiErrorKind.InvalidResponse : lastErrorKind, err);
        }

        string? warningSummary = warnings.Count > 0 ? string.Join("；", warnings) : null;
        onProgress?.Invoke(new AiComicGenerationProgress(chunks.Count, chunks.Count, script.Shots.Count, true, false, warningSummary));
        return new AiComicScriptResult(true, script, AiErrorKind.None, warningSummary);
    }

    /// <summary>Validates storyboard chunk JSON for 9-field completeness, duration [2..10], and consecutive shot numbers.</summary>
    public static AiStructuredValidationResult ValidateChunkOutput(string? rawContent)
    {
        string unwrapped = AiLoreExtractor.UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(unwrapped))
            return AiStructuredValidationResult.Fail("输出为空，缺少合法 JSON 对象。");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(unwrapped);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return AiStructuredValidationResult.Fail("根节点必须是 JSON 对象。");

            JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("shots", out JsonElement shotsEl) || shotsEl.ValueKind != JsonValueKind.Array)
                return AiStructuredValidationResult.Fail("缺少 shots 数组。");
            if (shotsEl.GetArrayLength() == 0)
                return AiStructuredValidationResult.Fail("shots 数组为空，至少需要 1 个分镜。");

            string[] requiredKeys =
            {
                "shot_number", "shot_scale", "camera_movement", "visual_description",
                "characters_and_action", "dialogue", "narration", "sound_bgm", "duration_seconds"
            };

            int? prevShot = null;
            int idx = 0;
            foreach (JsonElement item in shotsEl.EnumerateArray())
            {
                idx++;
                if (item.ValueKind != JsonValueKind.Object)
                    return AiStructuredValidationResult.Fail($"第 {idx} 个分镜不是 JSON 对象。");

                foreach (string key in requiredKeys)
                {
                    if (!item.TryGetProperty(key, out _))
                        return AiStructuredValidationResult.Fail($"第 {idx} 镜缺少必填字段 '{key}'。");
                }

                string visual = AiImagePromptGenerator.ReadString(item, "visual_description");
                string action = AiImagePromptGenerator.ReadString(item, "characters_and_action");
                if (string.IsNullOrWhiteSpace(visual) && string.IsNullOrWhiteSpace(action))
                    return AiStructuredValidationResult.Fail($"第 {idx} 镜的 visual_description 与 characters_and_action 不能同时为空。");

                if (!item.TryGetProperty("shot_number", out JsonElement numEl) ||
                    numEl.ValueKind != JsonValueKind.Number || !numEl.TryGetInt32(out int shotNum) || shotNum < 1)
                {
                    return AiStructuredValidationResult.Fail($"第 {idx} 镜的 shot_number 必须是 >= 1 的整数。");
                }

                if (prevShot.HasValue && shotNum != prevShot.Value + 1)
                    return AiStructuredValidationResult.Fail($"镜号不连续：第 {prevShot.Value} 镜之后出现第 {shotNum} 镜，应连续递增。");
                prevShot = shotNum;

                if (!item.TryGetProperty("duration_seconds", out JsonElement durEl) ||
                    durEl.ValueKind != JsonValueKind.Number || !durEl.TryGetDouble(out double dur) ||
                    dur < 2.0 || dur > 10.0)
                {
                    return AiStructuredValidationResult.Fail($"第 {shotNum} 镜的 duration_seconds 必须在 2~10 秒之间。");
                }
            }

            return AiStructuredValidationResult.Ok;
        }
        catch (JsonException ex)
        {
            return AiStructuredValidationResult.Fail($"JSON 解析失败：{ex.Message}");
        }
    }

    /// <summary>Parses a single chunk's JSON response into normalized <see cref="AiComicShot"/> entries.</summary>
    public static (List<AiComicShot> Shots, string? EpisodeTitle, string? Error) ParseChunkResponse(string? rawContent)
    {
        var shots = new List<AiComicShot>();
        string unwrapped = AiLoreExtractor.UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(unwrapped))
            return (shots, null, Localization.T("Ai.Err.InvalidResponse", "empty"));

        try
        {
            using JsonDocument doc = JsonDocument.Parse(unwrapped);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return (shots, null, Localization.T("Ai.Err.InvalidResponse", "not object"));

            JsonElement root = doc.RootElement;
            string epTitle = AiImagePromptGenerator.ReadString(root, "episode_title", "title");

            JsonElement shotsEl = default;
            bool foundShots = false;
            foreach (JsonProperty prop in root.EnumerateObject())
            {
                if (string.Equals(prop.Name, "shots", StringComparison.OrdinalIgnoreCase) &&
                    prop.Value.ValueKind == JsonValueKind.Array)
                {
                    shotsEl = prop.Value;
                    foundShots = true;
                    break;
                }
            }
            if (!foundShots)
                return (shots, epTitle, Localization.T("Ai.Err.InvalidResponse", "missing shots array"));

            int seq = 1;
            foreach (JsonElement item in shotsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string visual = AiImagePromptGenerator.ReadString(item, "visual_description", "visual", "scene");
                string action = AiImagePromptGenerator.ReadString(item, "characters_and_action", "action", "characters");
                if (string.IsNullOrWhiteSpace(visual) && string.IsNullOrWhiteSpace(action))
                    continue;

                int shotNum = ReadInt(item, seq, "shot_number", "shot_no", "number");
                int duration = Math.Clamp(ReadInt(item, 4, "duration_seconds", "duration"), 1, 120);
                string scale = NormalizeShotScale(AiImagePromptGenerator.ReadString(item, "shot_scale", "scale"));
                string camera = AiImagePromptGenerator.ReadString(item, "camera_movement", "camera", "transition");
                if (string.IsNullOrWhiteSpace(camera)) camera = "固定";

                shots.Add(new AiComicShot
                {
                    ShotNumber = shotNum > 0 ? shotNum : seq,
                    ShotScale = scale,
                    CameraMovement = camera.Trim(),
                    VisualDescription = visual.Trim(),
                    CharactersAndAction = action.Trim(),
                    Dialogue = AiImagePromptGenerator.ReadString(item, "dialogue", "lines").Trim(),
                    Narration = AiImagePromptGenerator.ReadString(item, "narration", "monologue", "voiceover").Trim(),
                    SoundBgm = AiImagePromptGenerator.ReadString(item, "sound_bgm", "sound", "bgm", "audio").Trim(),
                    DurationSeconds = duration
                });
                seq++;
            }

            return (shots, string.IsNullOrWhiteSpace(epTitle) ? null : epTitle.Trim(), null);
        }
        catch (JsonException ex)
        {
            return (shots, null, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
    }

    /// <summary>Generates a bilingual image prompt for a single storyboard shot and attaches it to the shot.</summary>
    public static async Task<AiImagePromptResult> GenerateShotImagePromptAsync(
        OllamaClient client,
        AiSettings settings,
        Book book,
        AiComicScript script,
        AiComicShot shot,
        AiArtStylePreset stylePreset,
        AiCompositionPreset? compositionOverride = null,
        CancellationToken ct = default)
    {
        if (client == null) throw new ArgumentNullException(nameof(client));
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        if (book == null) throw new ArgumentNullException(nameof(book));
        if (shot == null) throw new ArgumentNullException(nameof(shot));

        AiCompositionPreset comp = compositionOverride ?? InferCompositionForShotScale(shot.ShotScale);
        var sceneBuilder = new StringBuilder();
        sceneBuilder.Append($"分镜第 {shot.ShotNumber} 镜 | 景别：{shot.ShotScale} | 运镜：{shot.CameraMovement}\n");
        if (!string.IsNullOrWhiteSpace(shot.VisualDescription))
            sceneBuilder.Append("画面描述：").Append(shot.VisualDescription.Trim()).Append('\n');
        if (!string.IsNullOrWhiteSpace(shot.CharactersAndAction))
            sceneBuilder.Append("角色与动作表情：").Append(shot.CharactersAndAction.Trim()).Append('\n');
        if (!string.IsNullOrWhiteSpace(shot.SoundBgm))
            sceneBuilder.Append("氛围参考：").Append(shot.SoundBgm.Trim()).Append('\n');

        // Include script-level anchors for characters referenced in this shot.
        if (script?.CharacterAnchors is { Count: > 0 } anchors)
        {
            string combined = shot.VisualDescription + " " + shot.CharactersAndAction + " " + shot.Dialogue;
            List<AiComicCharacterAnchor> matched = anchors
                .Where(a => combined.Contains(a.Name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matched.Count > 0)
            {
                sceneBuilder.Append("本镜出场角色外貌锚点：\n");
                foreach (AiComicCharacterAnchor a in matched)
                    sceneBuilder.Append("- ").Append(a.Name).Append("：").Append(a.Anchor).Append('\n');
            }
        }

        Entry? sourceEntry = script?.SourceEntryId is { } eid
            ? book.Entries.FirstOrDefault(e => e.Id == eid)
            : null;

        var input = new AiImagePromptInput
        {
            Book = book,
            SubjectKind = AiImageSubjectKind.SceneExcerpt,
            SceneChapter = sourceEntry,
            SceneExcerpt = sceneBuilder.ToString().Trim(),
            SceneStartOffset = script?.SourceStartOffset,
            SceneLength = script?.SourceLength,
            StylePreset = stylePreset,
            CompositionPreset = comp,
            Tier = settings.Tier
        };

        AiImagePromptResult result = await AiImagePromptGenerator.GenerateAsync(client, settings, input, ct).ConfigureAwait(false);
        if (result.Success && result.Data != null)
            shot.GeneratedImagePrompt = result.Data.Clone();
        return result;
    }

    /// <summary>
    /// Saves the entire storyboard script into the current book's Codex "视觉与改编" folder
    /// as either a structured StatTable or a clean formatted plain-text card, preserving MemoSource provenance.
    /// </summary>
    public static bool SaveScriptToCodex(
        Book book,
        AiComicScript script,
        AiComicCodexSaveFormat format,
        Func<string?>? saveBook,
        out Memo? savedMemo,
        out string? error,
        string? customTitle = null)
    {
        savedMemo = null;
        error = null;

        if (book == null || script == null || script.Shots.Count == 0)
        {
            error = Localization.T("AiComic.NoShotsToSave");
            return false;
        }

        script.RenumberShots();
        List<CodexFolder>? prevFolders = book.CodexFolders?.Select(f => f.Clone()).ToList();

        MemoSource? source = null;
        if (script.SourceEntryId is { } entryId && book.Entries.Any(e => e.Id == entryId))
        {
            source = new MemoSource
            {
                EntryId = entryId,
                EntryTitle = string.IsNullOrWhiteSpace(script.SourceEntryTitle) ? book.Title : script.SourceEntryTitle,
                Excerpt = string.IsNullOrWhiteSpace(script.SourceExcerpt) ? script.Title : script.SourceExcerpt,
                StartOffset = script.SourceStartOffset,
                Length = script.SourceLength
            };
        }

        string title = string.IsNullOrWhiteSpace(customTitle)
            ? (string.IsNullOrWhiteSpace(script.Title) ? $"{script.SourceEntryTitle} · 漫剧分镜" : script.Title.Trim())
            : customTitle.Trim();

        CodexFolder folder = AiImagePromptGenerator.EnsureVisualAdaptationFolder(book);

        string memoBody;
        CodexStructure? structure = null;
        if (format == AiComicCodexSaveFormat.StatTable)
        {
            var overview = new StringBuilder();
            overview.Append("【分镜脚本概览】").Append(title)
                .Append($"（共 {script.Shots.Count} 镜，预计总时长 {script.TotalDurationSeconds} 秒）");
            if (!string.IsNullOrWhiteSpace(script.SourceEntryTitle))
                overview.Append("\n【来源章节】").Append(script.SourceEntryTitle);
            if (script.CharacterAnchors.Count > 0)
            {
                overview.Append("\n【角色一致性锚点】");
                foreach (AiComicCharacterAnchor a in script.CharacterAnchors)
                    overview.Append("\n- ").Append(a.Name).Append("：").Append(a.Anchor);
            }
            memoBody = overview.ToString();

            var columns = new List<string>
            {
                "镜号", "景别", "运镜/转场", "画面视觉描述", "出场角色与动作表情",
                "台词", "旁白/内心独白", "音效/BGM", "时长(秒)", "英文生图提示词"
            };
            var rows = new List<List<string>>();
            foreach (AiComicShot s in script.Shots)
            {
                rows.Add(new List<string>
                {
                    s.ShotNumber.ToString(CultureInfo.InvariantCulture),
                    s.ShotScale ?? "",
                    s.CameraMovement ?? "",
                    s.VisualDescription ?? "",
                    s.CharactersAndAction ?? "",
                    s.Dialogue ?? "",
                    s.Narration ?? "",
                    s.SoundBgm ?? "",
                    Math.Clamp(s.DurationSeconds <= 0 ? 4 : s.DurationSeconds, 1, 120).ToString(CultureInfo.InvariantCulture),
                    s.GeneratedImagePrompt?.PositivePromptEn ?? ""
                });
            }
            structure = new CodexStructure
            {
                Kind = CodexTemplateKind.StatTable,
                Columns = columns,
                Rows = rows
            };
        }
        else
        {
            memoBody = FormatPlainText(script);
        }

        Memo memo = MemoModel.New(book, title, memoBody, colorKey: "mist", source: source);
        memo.FolderId = folder.Id;
        memo.Structure = structure;

        string? saveErr = saveBook?.Invoke();
        if (saveErr != null)
        {
            book.Memos?.Remove(memo);
            book.CodexFolders = prevFolders;
            error = saveErr;
            return false;
        }

        savedMemo = memo;
        return true;
    }

    /// <summary>Formats the storyboard script as clean plain text (no Markdown) suitable for external tools or reading.</summary>
    public static string FormatPlainText(AiComicScript script)
    {
        script.RenumberShots();
        var sb = new StringBuilder();
        sb.Append("【漫剧分镜脚本】").Append(script.Title).Append('\n');
        if (!string.IsNullOrWhiteSpace(script.SourceEntryTitle))
            sb.Append("【来源章节】").Append(script.SourceEntryTitle).Append('\n');
        sb.Append("【分镜统计】共 ").Append(script.Shots.Count).Append(" 镜 · 预计总时长 ")
          .Append(script.TotalDurationSeconds).Append(" 秒\n");

        if (script.CharacterAnchors.Count > 0)
        {
            sb.Append("\n【角色外貌一致性锚点】\n");
            foreach (AiComicCharacterAnchor a in script.CharacterAnchors)
                sb.Append("- ").Append(a.Name).Append("：").Append(a.Anchor).Append('\n');
        }

        foreach (AiComicShot s in script.Shots)
        {
            sb.Append("\n----------------------------------------\n");
            sb.Append($"【第 {s.ShotNumber} 镜】景别：{s.ShotScale} | 运镜/转场：{s.CameraMovement} | 时长：{s.DurationSeconds} 秒\n");
            sb.Append("画面描述：").Append(s.VisualDescription).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.CharactersAndAction))
                sb.Append("角色与动作：").Append(s.CharactersAndAction).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.Dialogue))
                sb.Append("台词：").Append(s.Dialogue).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.Narration))
                sb.Append("旁白/独白：").Append(s.Narration).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.SoundBgm))
                sb.Append("音效/BGM：").Append(s.SoundBgm).Append('\n');
            if (s.GeneratedImagePrompt != null)
            {
                if (!string.IsNullOrWhiteSpace(s.GeneratedImagePrompt.CharacterAnchor))
                    sb.Append("单镜角色锚点：").Append(s.GeneratedImagePrompt.CharacterAnchor).Append('\n');
                if (!string.IsNullOrWhiteSpace(s.GeneratedImagePrompt.PositivePromptEn))
                    sb.Append("英文正向提示词：").Append(s.GeneratedImagePrompt.PositivePromptEn).Append('\n');
                if (!string.IsNullOrWhiteSpace(s.GeneratedImagePrompt.NegativePromptEn))
                    sb.Append("英文反向提示词：").Append(s.GeneratedImagePrompt.NegativePromptEn).Append('\n');
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Formats the storyboard script as RFC-4180 CSV.</summary>
    public static string FormatCsv(AiComicScript script)
    {
        script.RenumberShots();
        var sb = new StringBuilder();
        sb.AppendLine("镜号,景别,运镜/转场,画面视觉描述,出场角色与动作表情,台词,旁白/内心独白,音效/BGM建议,建议时长(秒),英文正向提示词,英文反向提示词,角色一致性锚点");
        foreach (AiComicShot s in script.Shots)
        {
            string[] fields =
            {
                s.ShotNumber.ToString(CultureInfo.InvariantCulture),
                s.ShotScale ?? "",
                s.CameraMovement ?? "",
                s.VisualDescription ?? "",
                s.CharactersAndAction ?? "",
                s.Dialogue ?? "",
                s.Narration ?? "",
                s.SoundBgm ?? "",
                Math.Clamp(s.DurationSeconds <= 0 ? 4 : s.DurationSeconds, 1, 120).ToString(CultureInfo.InvariantCulture),
                s.GeneratedImagePrompt?.PositivePromptEn ?? "",
                s.GeneratedImagePrompt?.NegativePromptEn ?? "",
                s.GeneratedImagePrompt?.CharacterAnchor ?? ""
            };
            sb.AppendLine(string.Join(",", fields.Select(EscapeCsvCell)));
        }
        return sb.ToString();
    }

    public static void ExportPlainText(string path, AiComicScript script)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, FormatPlainText(script), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static void ExportCsv(string path, AiComicScript script)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // UTF-8 with BOM so Excel on Windows displays Chinese/Japanese storyboard text cleanly.
        File.WriteAllText(path, FormatCsv(script), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string EscapeCsvCell(string? value)
    {
        string text = value ?? "";
        bool mustQuote = text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
        if (!mustQuote) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static int ReadInt(JsonElement obj, int fallback, params string[] keys)
    {
        foreach (string key in keys)
        {
            foreach (JsonProperty prop in obj.EnumerateObject())
            {
                if (!string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (prop.Value.ValueKind == JsonValueKind.Number)
                {
                    if (prop.Value.TryGetInt32(out int i)) return i;
                    if (prop.Value.TryGetDouble(out double d) && !double.IsNaN(d) && !double.IsInfinity(d))
                        return (int)Math.Round(d);
                }
                else if (prop.Value.ValueKind == JsonValueKind.String &&
                         double.TryParse(prop.Value.GetString()?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                {
                    return (int)Math.Round(parsed);
                }
            }
        }
        return fallback;
    }
}
