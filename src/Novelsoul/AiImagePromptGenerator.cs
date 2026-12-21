using System.Text;
using System.Text.Json;

namespace Novelsoul;

/// <summary>Source category for AI image prompt generation (strictly within the active book).</summary>
public enum AiImageSubjectKind
{
    Character,
    MapPlace,
    CodexPlace,
    SceneExcerpt
}

/// <summary>Built-in visual art style presets for AI image prompt generation.</summary>
public enum AiArtStylePreset
{
    ClassicalChinese,
    InkXianxia,
    Anime2D,
    FantasyImpasto,
    CinematicRealistic,
    PixelRpg
}

/// <summary>Built-in framing and aspect ratio presets for AI image prompt generation.</summary>
public enum AiCompositionPreset
{
    FullBodyPortrait,
    HalfBodyPortrait,
    CloseUpHeadshot,
    ActionDynamic,
    WideEstablishingScene,
    VerticalComicFrame
}

/// <summary>Metadata descriptor for one art style preset.</summary>
public sealed record AiArtStyleInfo(
    AiArtStylePreset Preset,
    string NameKey,
    string EnglishTags,
    string StyleHintZh);

/// <summary>Metadata descriptor for one composition / aspect-ratio preset.</summary>
public sealed record AiCompositionInfo(
    AiCompositionPreset Preset,
    string NameKey,
    string AspectRatio,
    string EnglishTags);

/// <summary>One selectable map marker across depth 1~3 maps in the current book.</summary>
public sealed record AiMapPlaceOption(
    Guid MapId,
    Guid MarkerId,
    int Depth,
    string BreadcrumbTitle,
    string MarkerName,
    MapMarkerKind Kind,
    string Notes,
    string LinkedDescription,
    MemoSource? LinkedSource)
{
    public override string ToString() => BreadcrumbTitle;
}

/// <summary>One selectable geography card from the current book's Codex or legacy place settings.</summary>
public sealed record AiCodexPlaceOption(
    Guid Id,
    string Title,
    string Content,
    MemoSource? Source,
    bool IsLegacy)
{
    public override string ToString() => Title;
}

/// <summary>Input specification for generating an image prompt strictly for one book.</summary>
public sealed class AiImagePromptInput
{
    public required Book Book { get; init; }
    public AiImageSubjectKind SubjectKind { get; init; } = AiImageSubjectKind.Character;
    public Guid? CharacterCardId { get; init; }
    public AiMapPlaceOption? MapPlace { get; init; }
    public AiCodexPlaceOption? CodexPlace { get; init; }
    public Entry? SceneChapter { get; init; }
    public string? SceneExcerpt { get; init; }
    public int? SceneStartOffset { get; init; }
    public int? SceneLength { get; init; }
    public AiArtStylePreset StylePreset { get; init; } = AiArtStylePreset.ClassicalChinese;
    public AiCompositionPreset CompositionPreset { get; init; } = AiCompositionPreset.FullBodyPortrait;
    public string? CustomDetailNote { get; init; }
    public AiHardwareTier Tier { get; init; } = AiHardwareTier.Standard;
}

/// <summary>Structured bilingual AI image prompt output (SD / ComfyUI / Midjourney compatible).</summary>
public sealed class AiImagePromptData
{
    public string VisualDescriptionZh { get; set; } = "";
    public string PositivePromptEn { get; set; } = "";
    public string NegativePromptEn { get; set; } = "";
    public string CharacterAnchor { get; set; } = "";

    public AiImagePromptData Clone() => new()
    {
        VisualDescriptionZh = VisualDescriptionZh,
        PositivePromptEn = PositivePromptEn,
        NegativePromptEn = NegativePromptEn,
        CharacterAnchor = CharacterAnchor
    };
}

/// <summary>Result of invoking <see cref="AiImagePromptGenerator.GenerateAsync"/>.</summary>
public sealed record AiImagePromptResult(
    bool Success,
    AiImagePromptData? Data,
    AiErrorKind ErrorKind,
    string? WarningOrError);

/// <summary>
/// Pure-logic generator for Character &amp; Scene AI Image Prompts (DSH Task 21, Skill 1)
/// plus the shared on-demand Codex folder helper for "视觉与改编".
/// Zero WPF dependencies; strictly single-book isolated; never mutates chapter text.
/// </summary>
public static class AiImagePromptGenerator
{
    /// <summary>Custom top-level Codex folder name created on demand for visual &amp; adaptation artifacts.</summary>
    public const string VisualAdaptationFolderName = "视觉与改编";

    public const string DefaultNegativePromptEn =
        "lowres, bad anatomy, bad hands, extra fingers, missing fingers, deformed, blurry, watermark, signature, text, jpeg artifacts, worst quality, low quality";

    public static readonly IReadOnlyList<AiArtStyleInfo> StylePresets = new[]
    {
        new AiArtStyleInfo(
            AiArtStylePreset.ClassicalChinese,
            "AiImg.Style.ClassicalChinese",
            "Chinese classical gongbi painting, intricate traditional eastern motifs, rich mineral pigments, delicate ink outlines, elegant aesthetic",
            "国风古典工笔重彩，东方传统纹样与精致服饰纹理"),
        new AiArtStyleInfo(
            AiArtStylePreset.InkXianxia,
            "AiImg.Style.InkXianxia",
            "Chinese ink wash painting, xianxia fantasy aesthetic, flowing sumi-e brushwork, ethereal mist, drifting clouds, luminous spiritual aura",
            "水墨仙侠丹青写意，云雾缥缈与飘逸仙气"),
        new AiArtStyleInfo(
            AiArtStylePreset.Anime2D,
            "AiImg.Style.Anime2D",
            "high quality anime illustration, Japanese light novel cover art, crisp clean lineart, vibrant cel shading, expressive anime eyes",
            "日系二次元轻小说精细插画，清透赛璐璐上色"),
        new AiArtStyleInfo(
            AiArtStylePreset.FantasyImpasto,
            "AiImg.Style.FantasyImpasto",
            "epic fantasy concept art, digital impasto oil painting, rich painterly brushstrokes, dramatic rim lighting, atmospheric depth",
            "奇幻史诗厚涂概念设计，强烈光影与厚重笔触质感"),
        new AiArtStyleInfo(
            AiArtStylePreset.CinematicRealistic,
            "AiImg.Style.CinematicRealistic",
            "cinematic film still, photorealistic, volumetric lighting, shallow depth of field, 35mm anamorphic lens, ultra-detailed skin and fabric texture",
            "电影级写实镜头感，体积光、浅景深与真实材质细节"),
        new AiArtStyleInfo(
            AiArtStylePreset.PixelRpg,
            "AiImg.Style.PixelRpg",
            "16-bit retro JRPG pixel art, crisp pixel clusters, dithered shading, richly detailed pixel sprite and fantasy environment",
            "复古精细像素 RPG 美术，清晰像素点阵与色彩层次")
    };

    public static readonly IReadOnlyList<AiCompositionInfo> CompositionPresets = new[]
    {
        new AiCompositionInfo(
            AiCompositionPreset.FullBodyPortrait,
            "AiImg.Comp.FullBody",
            "2:3",
            "full body standing character portrait, head to toe, complete outfit and silhouette visible"),
        new AiCompositionInfo(
            AiCompositionPreset.HalfBodyPortrait,
            "AiImg.Comp.HalfBody",
            "3:4",
            "upper body medium portrait, waist up, expressive face and posture focus"),
        new AiCompositionInfo(
            AiCompositionPreset.CloseUpHeadshot,
            "AiImg.Comp.CloseUp",
            "1:1",
            "close-up headshot portrait, face and shoulders, detailed eyes and facial expression"),
        new AiCompositionInfo(
            AiCompositionPreset.ActionDynamic,
            "AiImg.Comp.ActionDynamic",
            "16:9",
            "dynamic action pose, dramatic foreshortening, motion energy, cinematic battle framing"),
        new AiCompositionInfo(
            AiCompositionPreset.WideEstablishingScene,
            "AiImg.Comp.WideScene",
            "16:9",
            "wide establishing landscape shot, expansive environment, grand scale, atmospheric perspective"),
        new AiCompositionInfo(
            AiCompositionPreset.VerticalComicFrame,
            "AiImg.Comp.VerticalComic",
            "9:16",
            "vertical webtoon comic frame composition, cinematic vertical storytelling framing")
    };

    /// <summary>Ollama JSON Schema constraining structured output for image prompt generation.</summary>
    public const string ImagePromptJsonSchema = """
        {
          "type": "object",
          "properties": {
            "visual_description_zh": { "type": "string" },
            "positive_prompt_en": { "type": "string" },
            "negative_prompt_en": { "type": "string" },
            "character_anchor": { "type": "string" }
          },
          "required": [
            "visual_description_zh",
            "positive_prompt_en",
            "negative_prompt_en",
            "character_anchor"
          ]
        }
        """;

    public static AiArtStyleInfo GetStyleInfo(AiArtStylePreset preset) =>
        StylePresets.FirstOrDefault(s => s.Preset == preset) ?? StylePresets[0];

    public static AiCompositionInfo GetCompositionInfo(AiCompositionPreset preset) =>
        CompositionPresets.FirstOrDefault(c => c.Preset == preset) ?? CompositionPresets[0];

    /// <summary>Collects all map markers across root map (depth 1) and SubMaps (depth 2~3) of a single book.</summary>
    public static List<AiMapPlaceOption> CollectMapPlaces(Book? book)
    {
        var results = new List<AiMapPlaceOption>();
        if (book?.Map is not { } rootMap) return results;

        void CollectFromMap(NovelMap map, Guid mapId, int depth)
        {
            if (map.Markers == null) return;
            List<(Guid MapId, string Name, int Depth)> crumbs = rootMap.GetBreadcrumbPath(mapId, book.Title);
            string prefix = string.Join(" › ", crumbs.Select(c => c.Name));
            foreach (MapMarker marker in map.Markers)
            {
                string markerName = string.IsNullOrWhiteSpace(marker.Name) ? Localization.T("M.Unnamed") : marker.Name.Trim();
                string display = string.IsNullOrWhiteSpace(prefix) ? markerName : $"{prefix}：{markerName}";
                string linkedDesc = "";
                MemoSource? linkedSource = null;

                if (marker.MemoId is { } memoId && MemoModel.Find(book, memoId) is { Deleted: false } linkedMemo)
                {
                    var desc = new StringBuilder();
                    if (!string.IsNullOrWhiteSpace(linkedMemo.Title)) desc.Append(linkedMemo.Title.Trim());
                    if (!string.IsNullOrWhiteSpace(linkedMemo.Text))
                    {
                        if (desc.Length > 0) desc.Append("：");
                        desc.Append(linkedMemo.Text.Trim());
                    }
                    linkedDesc = desc.ToString();
                    linkedSource = linkedMemo.Source?.Clone();
                }
                else if (marker.CardId is { } cardId && book.Knowledge?.FindCard(cardId) is { } linkedCard)
                {
                    var desc = new StringBuilder();
                    desc.Append(linkedCard.Title);
                    if (!string.IsNullOrWhiteSpace(linkedCard.Notes))
                        desc.Append("：").Append(linkedCard.Notes.Trim());
                    foreach (CharacterAttribute attr in CharacterModel.Attributes(book.Knowledge, linkedCard))
                        desc.Append("；").Append(attr.Field.Name).Append("：").Append(attr.Text);
                    linkedDesc = desc.ToString();
                    KbSource? kbSrc = linkedCard.Sources.FirstOrDefault(s => book.Entries.Any(e => e.Id == s.EntryId));
                    if (kbSrc != null)
                    {
                        linkedSource = new MemoSource
                        {
                            EntryId = kbSrc.EntryId,
                            EntryTitle = kbSrc.Title,
                            Excerpt = kbSrc.Text,
                            StartOffset = kbSrc.StartOffset,
                            Length = kbSrc.Length
                        };
                    }
                }

                results.Add(new AiMapPlaceOption(
                    mapId,
                    marker.Id,
                    depth,
                    display,
                    markerName,
                    marker.Kind,
                    (marker.Notes ?? "").Trim(),
                    linkedDesc,
                    linkedSource));
            }
        }

        CollectFromMap(rootMap, rootMap.Id, 1);
        if (rootMap.SubMaps != null)
        {
            foreach (SubMapEntry sub in rootMap.SubMaps.OrderBy(s => s.Depth).ThenBy(s => s.Name, StringComparer.CurrentCulture))
            {
                CollectFromMap(sub.Map, sub.Id, sub.Depth);
            }
        }
        return results;
    }

    /// <summary>Collects geography/place entries from the current book's Codex ("地理" folder subtree) and legacy place settings.</summary>
    public static List<AiCodexPlaceOption> CollectCodexPlaces(Book? book)
    {
        var results = new List<AiCodexPlaceOption>();
        if (book == null) return results;

        var seenIds = new HashSet<Guid>();
        List<CodexFolder> folders = book.CodexFolders is { Count: > 0 }
            ? book.CodexFolders
            : CodexRules.CreateDefaultFolders();
        CodexFolder? placesFolder = CodexRules.FindSystemFolder(folders, CodexRules.PlacesKey);

        if (placesFolder != null)
        {
            foreach (MemoRow row in MemoModel.List(book, "", deletedToo: false))
            {
                if (row.Legacy) continue;
                if (!CodexRules.MemoBelongsToFolder(folders, row, placesFolder, includeSubfolders: true))
                    continue;
                if (!seenIds.Add(row.Id)) continue;

                var body = new StringBuilder();
                string? summary = row.Structure?.BuildSummary();
                if (!string.IsNullOrWhiteSpace(summary)) body.Append(summary).Append('\n');
                if (!string.IsNullOrWhiteSpace(row.Text)) body.Append(row.Text.Trim());

                results.Add(new AiCodexPlaceOption(
                    row.Id,
                    string.IsNullOrWhiteSpace(row.Title) ? Localization.T("M.Unnamed") : row.Title.Trim(),
                    body.ToString().Trim(),
                    row.Source?.Clone(),
                    IsLegacy: false));
            }
        }

        // Legacy place entries (设定·地点 / 设定·地理)
        foreach (Entry entry in book.Entries)
        {
            if (entry.Kind == MemoModel.ChapterKind) continue;
            if (!entry.Kind.Contains("地点", StringComparison.Ordinal) && !entry.Kind.Contains("地理", StringComparison.Ordinal))
                continue;
            if (MemoModel.Find(book, entry.Id)?.Deleted == true) continue;
            if (!seenIds.Add(entry.Id)) continue;
            results.Add(new AiCodexPlaceOption(
                entry.Id,
                string.IsNullOrWhiteSpace(entry.Title) ? entry.Kind : entry.Title.Trim(),
                (entry.Text ?? "").Trim(),
                null,
                IsLegacy: true));
        }

        // Non-character KnowledgeBase cards under 地点/地理/场景 types
        if (book.Knowledge != null)
        {
            foreach (KbType type in book.Knowledge.Types)
            {
                if (type.IsCharacter) continue;
                if (!type.Name.Contains("地点", StringComparison.Ordinal) &&
                    !type.Name.Contains("地理", StringComparison.Ordinal) &&
                    !type.Name.Contains("场景", StringComparison.Ordinal))
                    continue;
                foreach (KbCard card in book.Knowledge.CardsOf(type.Id))
                {
                    if (!seenIds.Add(card.Id)) continue;
                    var sb = new StringBuilder();
                    if (!string.IsNullOrWhiteSpace(card.Notes)) sb.Append(card.Notes.Trim());
                    foreach (CharacterAttribute attr in CharacterModel.Attributes(book.Knowledge, card))
                    {
                        if (sb.Length > 0) sb.Append('\n');
                        sb.Append(attr.Field.Name).Append("：").Append(attr.Text);
                    }
                    MemoSource? src = null;
                    KbSource? kbSrc = card.Sources.FirstOrDefault(s => book.Entries.Any(e => e.Id == s.EntryId));
                    if (kbSrc != null)
                    {
                        src = new MemoSource
                        {
                            EntryId = kbSrc.EntryId,
                            EntryTitle = kbSrc.Title,
                            Excerpt = kbSrc.Text,
                            StartOffset = kbSrc.StartOffset,
                            Length = kbSrc.Length
                        };
                    }
                    results.Add(new AiCodexPlaceOption(card.Id, card.Title, sb.ToString().Trim(), src, IsLegacy: true));
                }
            }
        }

        return results;
    }

    /// <summary>Builds a complete visual profile of a character card including all custom attire/weapon attributes.</summary>
    public static string BuildCharacterVisualProfile(Book book, KbCard card)
    {
        var sb = new StringBuilder();
        sb.Append("姓名：").Append(card.Title);

        KbField? aliasField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias);
        string alias = CharacterModel.ReadText(card, aliasField).Trim();
        if (alias.Length > 0) sb.Append("（别名：").Append(alias).Append('）');

        string faction = CharacterModel.GetFaction(card);
        if (faction.Length > 0) sb.Append("\n阵营：").Append(faction);

        string tags = CharacterModel.FormatTags(card);
        if (tags.Length > 0) sb.Append("\n标签：").Append(tags);

        KbField? appearanceField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Appearance);
        string appearance = CharacterModel.ReadText(card, appearanceField).Trim();
        if (appearance.Length > 0) sb.Append("\n外貌特征：").Append(appearance);

        // Include ALL custom extended attributes (clothing, weapons, armor, mount, realm, age, etc.)
        List<CharacterAttribute> customAttrs = CharacterModel.Attributes(book.Knowledge, card);
        if (customAttrs.Count > 0)
        {
            sb.Append("\n扩展属性（服饰/兵器/特征）：");
            foreach (CharacterAttribute attr in customAttrs)
            {
                sb.Append("\n- ").Append(attr.Field.Name).Append("：").Append(attr.Text.Trim());
            }
        }

        KbField? personalityField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Personality);
        string personality = CharacterModel.ReadText(card, personalityField).Trim();
        if (personality.Length > 0) sb.Append("\n性格气质：").Append(personality);

        KbField? summaryField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary);
        string summary = CharacterModel.ReadText(card, summaryField).Trim();
        if (summary.Length > 0) sb.Append("\n角色简介：").Append(summary);

        if (!string.IsNullOrWhiteSpace(card.Notes))
            sb.Append("\n补充备注：").Append(card.Notes.Trim());

        return sb.ToString();
    }

    /// <summary>Builds a concise single-line visual consistency anchor hint for a character.</summary>
    public static string BuildCharacterAnchorHint(Book book, KbCard card)
    {
        var parts = new List<string> { card.Title };

        string faction = CharacterModel.GetFaction(card);
        if (faction.Length > 0) parts.Add($"阵营:{faction}");

        string appearance = CharacterModel.ReadText(card, CharacterModel.RoleField(book.Knowledge, card, RoleFields.Appearance)).Trim();
        if (appearance.Length > 0) parts.Add(ClampInline(appearance, 110));

        foreach (CharacterAttribute attr in CharacterModel.Attributes(book.Knowledge, card).Take(5))
        {
            parts.Add($"{attr.Field.Name}:{ClampInline(attr.Text, 40)}");
        }

        if (parts.Count <= 2)
        {
            string summary = CharacterModel.ReadText(card, CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary)).Trim();
            if (summary.Length > 0) parts.Add(ClampInline(summary, 80));
        }

        return string.Join("；", parts);
    }

    /// <summary>Builds a human-readable context preview for the UI and prompt builder.</summary>
    public static string BuildSubjectContextSummary(AiImagePromptInput input, out string subjectDisplayName)
    {
        subjectDisplayName = "";
        if (input.Book == null) return "";

        switch (input.SubjectKind)
        {
            case AiImageSubjectKind.Character:
            {
                KbCard? card = input.CharacterCardId is { } cid
                    ? CharacterModel.Characters(input.Book).FirstOrDefault(c => c.Id == cid)
                    : null;
                if (card == null) return "";
                subjectDisplayName = card.Title;
                return BuildCharacterVisualProfile(input.Book, card);
            }
            case AiImageSubjectKind.MapPlace:
            {
                if (input.MapPlace is not { } place) return "";
                subjectDisplayName = place.MarkerName;
                var sb = new StringBuilder();
                sb.Append("地图地点：").Append(place.BreadcrumbTitle);
                sb.Append("\n地点类型：").Append(MapIcons.Label(place.Kind));
                if (!string.IsNullOrWhiteSpace(place.Notes))
                    sb.Append("\n地点备注：").Append(place.Notes);
                if (!string.IsNullOrWhiteSpace(place.LinkedDescription))
                    sb.Append("\n关联设定：").Append(place.LinkedDescription);
                return sb.ToString();
            }
            case AiImageSubjectKind.CodexPlace:
            {
                if (input.CodexPlace is not { } place) return "";
                subjectDisplayName = place.Title;
                var sb = new StringBuilder();
                sb.Append("地理设定：").Append(place.Title);
                if (!string.IsNullOrWhiteSpace(place.Content))
                    sb.Append('\n').Append(place.Content);
                return sb.ToString();
            }
            case AiImageSubjectKind.SceneExcerpt:
            {
                string excerpt = (input.SceneExcerpt ?? "").Trim();
                if (excerpt.Length == 0) return "";
                subjectDisplayName = input.SceneChapter != null
                    ? $"{input.SceneChapter.Title}·场景"
                    : MemoModel.BuildDefaultTitle(excerpt, input.Book.Title);
                var sb = new StringBuilder();
                if (input.SceneChapter != null)
                    sb.Append("出处章节：").Append(input.SceneChapter.Title).Append('\n');
                sb.Append("正文场景片段：\n").Append(excerpt);

                List<AiComicCharacterAnchor> appearing =
                    AiComicScriptGenerator.DetectAppearingCharacters(input.Book, excerpt);
                if (appearing.Count > 0)
                {
                    sb.Append("\n\n【片段出场角色外貌锚点】");
                    foreach (AiComicCharacterAnchor a in appearing.Take(6))
                        sb.Append("\n- ").Append(a.Name).Append("：").Append(a.Anchor);
                }
                return sb.ToString();
            }
            default:
                return "";
        }
    }

    /// <summary>Builds strict single-book chat messages for Ollama structured image prompt generation.</summary>
    public static List<AiChatMessage> BuildPromptMessages(AiImagePromptInput input)
    {
        AiTierPreset tierPreset = AiSettingsRules.GetPreset(input.Tier);
        int budget = Math.Max(1024, tierPreset.ContextBudgetChars);
        AiArtStyleInfo style = GetStyleInfo(input.StylePreset);
        AiCompositionInfo comp = GetCompositionInfo(input.CompositionPreset);
        string contextText = BuildSubjectContextSummary(input, out string subjectName);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ImagePrompt);
        string systemPrompt = skill.SystemPrompt;

        var user = new StringBuilder();
        user.Append("【当前作品】《").Append(input.Book.Title).Append("》\n");
        user.Append("【对象类型】").Append(input.SubjectKind).Append(" / ").Append(subjectName).Append('\n');
        user.Append("【指定画风】").Append(Localization.T(style.NameKey))
            .Append("（").Append(style.StyleHintZh).Append("；英文参考：").Append(style.EnglishTags).Append("）\n");
        user.Append("【指定构图与比例】").Append(Localization.T(comp.NameKey))
            .Append("（比例 ").Append(comp.AspectRatio).Append("；英文参考：").Append(comp.EnglishTags).Append("）\n\n");

        int contextMax = Math.Max(400, budget - user.Length - 420);
        user.Append("【当前书提取资料】\n").Append(ClampBlock(contextText, contextMax));

        if (!string.IsNullOrWhiteSpace(input.CustomDetailNote))
        {
            user.Append("\n\n【作者补充画面要求】\n").Append(ClampBlock(input.CustomDetailNote.Trim(), 300));
        }

        user.Append("\n\n请严格按 JSON Schema 输出 visual_description_zh、positive_prompt_en、negative_prompt_en、character_anchor。");

        return new List<AiChatMessage>
        {
            new("system", systemPrompt),
            new("user", user.ToString())
        };
    }

    /// <summary>Generates a structured bilingual image prompt via local Ollama.</summary>
    public static async Task<AiImagePromptResult> GenerateAsync(
        OllamaClient client,
        AiSettings settings,
        AiImagePromptInput input,
        CancellationToken ct = default)
    {
        if (client == null) throw new ArgumentNullException(nameof(client));
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        if (input == null) throw new ArgumentNullException(nameof(input));

        string contextText = BuildSubjectContextSummary(input, out _);
        if (string.IsNullOrWhiteSpace(contextText))
            return new AiImagePromptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("AiImg.NoTarget"));

        AiTierPreset tierPreset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ImagePrompt);
        var request = new AiChatRequest
        {
            Endpoint = settings.Endpoint,
            AllowLanEndpoint = settings.AllowLanEndpoint,
            Model = settings.Model,
            Messages = BuildPromptMessages(input),
            Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature),
            NumCtx = tierPreset.OllamaNumCtx
        };

        try
        {
            AiStructuredRetryResult raw = await client.GenerateStructuredWithRetryAsync(
                request,
                ImagePromptJsonSchema,
                ValidateImagePromptOutput,
                skill.ValidatorRetryHints,
                maxRetries: 1,
                ct).ConfigureAwait(false);
            if (!raw.Success)
                return new AiImagePromptResult(false, null, raw.ErrorKind, raw.ErrorMessage);

            AiImagePromptResult parsed = ParseImagePromptResponse(raw.Content, input.StylePreset, input.CompositionPreset);
            if (parsed.Success && !raw.ValidationPassed && !string.IsNullOrWhiteSpace(raw.ErrorMessage))
                return parsed with { WarningOrError = raw.ErrorMessage };
            return parsed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new AiImagePromptResult(false, null, AiErrorKind.Canceled, Localization.T("AiImg.StatusCanceled"));
        }
    }

    /// <summary>
    /// Validates image prompt JSON: 4 required keys present, and English fields contain no CJK or garbled characters
    /// (reasonable hyphens '-' and digits like 'full-body', 'cel-shaded', '2D' are allowed).
    /// </summary>
    public static AiStructuredValidationResult ValidateImagePromptOutput(string? rawContent)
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
            string[] keys = { "visual_description_zh", "positive_prompt_en", "negative_prompt_en", "character_anchor" };
            foreach (string k in keys)
            {
                if (!root.TryGetProperty(k, out JsonElement el) || el.ValueKind != JsonValueKind.String)
                    return AiStructuredValidationResult.Fail($"缺少字符串字段 '{k}'。");
            }

            string zh = ReadString(root, "visual_description_zh");
            string pos = ReadString(root, "positive_prompt_en");
            string neg = ReadString(root, "negative_prompt_en");
            string anchor = ReadString(root, "character_anchor");

            if (string.IsNullOrWhiteSpace(zh) || string.IsNullOrWhiteSpace(pos))
                return AiStructuredValidationResult.Fail("visual_description_zh 与 positive_prompt_en 均不能为空。");

            if (ContainsDisallowedNonEnglishOrGarbled(pos))
                return AiStructuredValidationResult.Fail("positive_prompt_en 混入了中文或乱码字符，请改用英文词组（允许连字符 - 与数字如 full-body、2D）。");
            if (ContainsDisallowedNonEnglishOrGarbled(neg))
                return AiStructuredValidationResult.Fail("negative_prompt_en 混入了中文或乱码字符，请改用英文词组。");
            if (ContainsDisallowedNonEnglishOrGarbled(anchor))
                return AiStructuredValidationResult.Fail("character_anchor 混入了中文或乱码字符，请改用英文词组。");

            return AiStructuredValidationResult.Ok;
        }
        catch (JsonException ex)
        {
            return AiStructuredValidationResult.Fail($"JSON 解析失败：{ex.Message}");
        }
    }

    private static bool ContainsDisallowedNonEnglishOrGarbled(string text)
    {
        foreach (char ch in text)
        {
            if (ch == '\uFFFD') return true;
            if (char.IsControl(ch) && ch is not ('\t' or ' ')) return true;
            if ((ch >= '\u4E00' && ch <= '\u9FFF') ||
                (ch >= '\u3400' && ch <= '\u4DBF') ||
                (ch >= '\u3000' && ch <= '\u303F') ||
                (ch >= '\u3040' && ch <= '\u30FF') ||
                (ch >= '\uFF00' && ch <= '\uFFEF'))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Fault-tolerant parser for Ollama structured image prompt JSON (strips &lt;think&gt; and code fences).</summary>
    public static AiImagePromptResult ParseImagePromptResponse(
        string? rawContent,
        AiArtStylePreset stylePreset,
        AiCompositionPreset compositionPreset)
    {
        string unwrapped = AiLoreExtractor.UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(unwrapped))
            return new AiImagePromptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", "empty"));

        try
        {
            using JsonDocument doc = JsonDocument.Parse(unwrapped);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return new AiImagePromptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", "not object"));

            JsonElement root = doc.RootElement;
            string zh = ReadString(root, "visual_description_zh", "visual_description", "description_zh", "chinese_description");
            string pos = ReadString(root, "positive_prompt_en", "positive_prompt", "positive", "prompt");
            string neg = ReadString(root, "negative_prompt_en", "negative_prompt", "negative");
            string anchor = ReadString(root, "character_anchor", "consistency_anchor", "anchor_tags", "anchor");

            if (string.IsNullOrWhiteSpace(zh) && string.IsNullOrWhiteSpace(pos))
                return new AiImagePromptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", "missing prompt fields"));

            AiArtStyleInfo style = GetStyleInfo(stylePreset);
            AiCompositionInfo comp = GetCompositionInfo(compositionPreset);

            if (string.IsNullOrWhiteSpace(pos))
                pos = $"{style.EnglishTags}, {comp.EnglishTags}";
            if (string.IsNullOrWhiteSpace(neg))
                neg = DefaultNegativePromptEn;

            var data = new AiImagePromptData
            {
                VisualDescriptionZh = zh.Trim(),
                PositivePromptEn = pos.Trim(),
                NegativePromptEn = neg.Trim(),
                CharacterAnchor = anchor.Trim()
            };
            return new AiImagePromptResult(true, data, AiErrorKind.None, null);
        }
        catch (JsonException ex)
        {
            return new AiImagePromptResult(false, null, AiErrorKind.InvalidResponse, Localization.T("Ai.Err.InvalidResponse", ex.Message));
        }
    }

    /// <summary>Returns the English positive prompt formatted with Midjourney aspect ratio flag (--ar W:H).</summary>
    public static string FormatMidjourneyPositive(AiImagePromptData data, AiCompositionPreset composition)
    {
        string pos = (data.PositivePromptEn ?? "").Trim();
        if (pos.Length == 0) return "";
        if (pos.Contains("--ar ", StringComparison.OrdinalIgnoreCase)) return pos;
        AiCompositionInfo comp = GetCompositionInfo(composition);
        return $"{pos} --ar {comp.AspectRatio}";
    }

    /// <summary>Formats all four prompt sections as a clean plain-text package (no Markdown) for copying.</summary>
    public static string FormatCopyAllText(
        AiImagePromptData data,
        AiArtStylePreset style,
        AiCompositionPreset composition,
        string? subjectLabel = null)
    {
        AiArtStyleInfo styleInfo = GetStyleInfo(style);
        AiCompositionInfo compInfo = GetCompositionInfo(composition);
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(subjectLabel))
            sb.Append("【生成对象】").Append(subjectLabel.Trim()).Append('\n');
        sb.Append("【画风与构图】").Append(Localization.T(styleInfo.NameKey))
          .Append(" · ").Append(Localization.T(compInfo.NameKey))
          .Append("（").Append(compInfo.AspectRatio).Append("）\n");

        if (!string.IsNullOrWhiteSpace(data.CharacterAnchor))
            sb.Append("\n【角色一致性锚点 Character Anchor】\n").Append(data.CharacterAnchor.Trim()).Append('\n');
        if (!string.IsNullOrWhiteSpace(data.VisualDescriptionZh))
            sb.Append("\n【中文画面描述】\n").Append(data.VisualDescriptionZh.Trim()).Append('\n');
        if (!string.IsNullOrWhiteSpace(data.PositivePromptEn))
            sb.Append("\n【英文正向提示词 Positive Prompt】\n").Append(data.PositivePromptEn.Trim()).Append('\n');
        if (!string.IsNullOrWhiteSpace(data.NegativePromptEn))
            sb.Append("\n【英文反向提示词 Negative Prompt】\n").Append(data.NegativePromptEn.Trim()).Append('\n');

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Ensures the custom top-level Codex folder "视觉与改编" exists in the target book.
    /// Reuses an existing folder if already present; never modifies the 5 default system folders.
    /// </summary>
    public static CodexFolder EnsureVisualAdaptationFolder(Book book)
    {
        List<CodexFolder> folders = CodexRules.EnsureDefaultFolders(book);
        CodexFolder? existing = folders.FirstOrDefault(f =>
            f.ParentId == null &&
            f.SystemKey == null &&
            (string.Equals(f.Name.Trim(), VisualAdaptationFolderName, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(f.Name.Trim(), "📁 " + VisualAdaptationFolderName, StringComparison.OrdinalIgnoreCase)));
        if (existing != null) return existing;

        return CodexRules.CreateFolder(book, VisualAdaptationFolderName)
            ?? throw new InvalidOperationException("Failed to create Visual & Adaptation folder.");
    }

    /// <summary>
    /// Saves the generated image prompt as a plain-text Codex entry in the book's "视觉与改编" folder,
    /// preserving character/chapter provenance and rolling back atomically if disk save fails.
    /// </summary>
    public static bool SaveToCodex(
        Book book,
        AiImagePromptData data,
        AiImagePromptInput input,
        Func<string?>? saveBook,
        out Memo? savedMemo,
        out string? error,
        string? customTitle = null)
    {
        savedMemo = null;
        error = null;

        if (book == null || data == null ||
            (string.IsNullOrWhiteSpace(data.PositivePromptEn) && string.IsNullOrWhiteSpace(data.VisualDescriptionZh)))
        {
            error = Localization.T("AiImg.NothingToSave");
            return false;
        }

        List<CodexFolder>? prevFolders = book.CodexFolders?.Select(f => f.Clone()).ToList();

        string subjectDisplay;
        string provenanceHeader = "";
        MemoSource? source = null;

        switch (input.SubjectKind)
        {
            case AiImageSubjectKind.Character:
            {
                KbCard? card = input.CharacterCardId is { } cid
                    ? CharacterModel.Characters(book).FirstOrDefault(c => c.Id == cid)
                    : null;
                subjectDisplay = card?.Title ?? Localization.T("AiImg.Kind.Character");
                if (card != null)
                {
                    string faction = CharacterModel.GetFaction(card);
                    provenanceHeader = faction.Length > 0
                        ? $"【关联角色】{card.Title}（阵营：{faction}）"
                        : $"【关联角色】{card.Title}";
                    KbSource? kbSrc = card.Sources.FirstOrDefault(s => book.Entries.Any(e => e.Id == s.EntryId));
                    if (kbSrc != null)
                    {
                        source = new MemoSource
                        {
                            EntryId = kbSrc.EntryId,
                            EntryTitle = kbSrc.Title,
                            Excerpt = string.IsNullOrWhiteSpace(kbSrc.Text) ? card.Title : kbSrc.Text,
                            StartOffset = kbSrc.StartOffset,
                            Length = kbSrc.Length
                        };
                    }
                }
                break;
            }
            case AiImageSubjectKind.MapPlace:
            {
                subjectDisplay = input.MapPlace?.MarkerName ?? Localization.T("AiImg.Kind.MapPlace");
                if (input.MapPlace != null)
                {
                    provenanceHeader = $"【关联地图地点】{input.MapPlace.BreadcrumbTitle}";
                    source = ValidateMemoSource(book, input.MapPlace.LinkedSource);
                }
                break;
            }
            case AiImageSubjectKind.CodexPlace:
            {
                subjectDisplay = input.CodexPlace?.Title ?? Localization.T("AiImg.Kind.CodexPlace");
                if (input.CodexPlace != null)
                {
                    provenanceHeader = $"【关联地理设定】{input.CodexPlace.Title}";
                    source = ValidateMemoSource(book, input.CodexPlace.Source);
                }
                break;
            }
            default:
            {
                subjectDisplay = input.SceneChapter != null
                    ? $"{input.SceneChapter.Title}·场景"
                    : MemoModel.BuildDefaultTitle(input.SceneExcerpt, book.Title);
                if (input.SceneChapter != null && book.Entries.Any(e => e.Id == input.SceneChapter.Id))
                {
                    string excerpt = (input.SceneExcerpt ?? "").Trim();
                    int? start = input.SceneStartOffset;
                    int? len = input.SceneLength;
                    if (start == null && excerpt.Length > 0)
                    {
                        (int locatedStart, int locatedLen) = ManuscriptText.LocateExcerpt(input.SceneChapter.Text, excerpt, null, null);
                        start = locatedStart;
                        len = locatedLen;
                    }
                    source = new MemoSource
                    {
                        EntryId = input.SceneChapter.Id,
                        EntryTitle = input.SceneChapter.Title,
                        Excerpt = excerpt.Length > 120 ? excerpt[..120] + "…" : (excerpt.Length > 0 ? excerpt : input.SceneChapter.Title),
                        StartOffset = start,
                        Length = len
                    };
                    provenanceHeader = $"【关联章节】{input.SceneChapter.Title}";
                }
                break;
            }
        }

        string title = string.IsNullOrWhiteSpace(customTitle)
            ? $"生图提示词 · {subjectDisplay}（{Localization.T(GetStyleInfo(input.StylePreset).NameKey)}）"
            : customTitle.Trim();

        string body = FormatCopyAllText(data, input.StylePreset, input.CompositionPreset, subjectDisplay);
        if (!string.IsNullOrWhiteSpace(provenanceHeader))
            body = provenanceHeader + "\n" + body;

        CodexFolder folder = EnsureVisualAdaptationFolder(book);
        Memo memo = MemoModel.New(book, title, body, colorKey: "lavender", source: source);
        memo.FolderId = folder.Id;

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

    internal static MemoSource? ValidateMemoSource(Book book, MemoSource? candidate)
    {
        if (candidate == null || candidate.EntryId == Guid.Empty) return null;
        if (book.Entries.All(e => e.Id != candidate.EntryId)) return null;
        return candidate.Clone();
    }

    internal static string ReadString(JsonElement obj, params string[] keys)
    {
        foreach (string key in keys)
        {
            foreach (JsonProperty prop in obj.EnumerateObject())
            {
                if (!string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (prop.Value.ValueKind == JsonValueKind.String)
                    return prop.Value.GetString() ?? "";
                if (prop.Value.ValueKind == JsonValueKind.Array)
                {
                    var items = prop.Value.EnumerateArray()
                        .Where(el => el.ValueKind == JsonValueKind.String)
                        .Select(el => el.GetString()?.Trim())
                        .Where(s => !string.IsNullOrEmpty(s));
                    return string.Join(", ", items);
                }
            }
        }
        return "";
    }

    private static string ClampInline(string text, int maxLen)
    {
        string single = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return single.Length <= maxLen ? single : single[..maxLen] + "…";
    }

    private static string ClampBlock(string text, int maxLen)
    {
        if (text.Length <= maxLen) return text;
        return maxLen <= 1 ? text[..Math.Max(0, maxLen)] : text[..(maxLen - 1)] + "…";
    }
}
