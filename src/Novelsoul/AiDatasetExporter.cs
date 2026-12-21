using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Novelsoul;

/// <summary>Supported JSONL fine-tuning dataset formats aligned with LLaMA-Factory and Unsloth.</summary>
public enum AiDatasetFormat
{
    ShareGptJsonl,
    AlpacaJsonl
}

/// <summary>Confirmed single-book data sources eligible for training dataset export.</summary>
public enum AiDatasetCategory
{
    Characters,
    Relations,
    Codex,
    VisualAndStoryboard,
    Provenance
}

/// <summary>User-configurable export options for <see cref="AiDatasetExporter"/>.</summary>
public sealed class AiDatasetExportOptions
{
    public AiDatasetFormat Format { get; set; } = AiDatasetFormat.ShareGptJsonl;
    public bool IncludeCharacters { get; set; } = true;
    public bool IncludeRelations { get; set; } = true;
    public bool IncludeCodex { get; set; } = true;
    public bool IncludeVisualAndStoryboard { get; set; } = true;
    public bool IncludeProvenance { get; set; } = true;
    public string? SkillsRootDir { get; set; }

    public AiDatasetExportOptions Clone() => new()
    {
        Format = Format,
        IncludeCharacters = IncludeCharacters,
        IncludeRelations = IncludeRelations,
        IncludeCodex = IncludeCodex,
        IncludeVisualAndStoryboard = IncludeVisualAndStoryboard,
        IncludeProvenance = IncludeProvenance,
        SkillsRootDir = SkillsRootDir
    };
}

/// <summary>One clean, plain-text training sample built strictly from a single book.</summary>
public sealed record AiDatasetSample(
    AiDatasetCategory Category,
    string SkillId,
    string SystemPrompt,
    string Instruction,
    string Input,
    string AssistantOutput,
    string PreviewTitle)
{
    public string UserPrompt => string.IsNullOrWhiteSpace(Input)
        ? Instruction
        : $"{Instruction}\n\n{Input}";
}

/// <summary>Result of building training samples for a single book.</summary>
public sealed record AiDatasetBuildResult(
    Guid BookId,
    string BookTitle,
    IReadOnlyList<AiDatasetSample> Samples,
    IReadOnlyDictionary<AiDatasetCategory, int> CategoryCounts);

/// <summary>Options for generating an Ollama Modelfile template for fine-tuned GGUF weights.</summary>
public sealed record AiModelfileOptions(
    string BaseModel,
    string CustomModelName,
    string GgufPathPlaceholder,
    double Temperature = 0.2,
    int NumCtx = 8192,
    string? SystemPromptOverride = null);

/// <summary>Generated Ollama Modelfile text and ready-to-run create command.</summary>
public sealed record AiModelfileResult(
    string ModelfileContent,
    string CreateCommand,
    string SanitizedModelName);

/// <summary>
/// Pure C# (zero WPF, zero third-party NuGet) single-book training dataset exporter.
/// Reads only confirmed data from the active <see cref="Book"/>, strips Markdown decoration,
/// reuses <see cref="AiSkillRegistry"/> system prompts, and never mutates book entries or JSON files.
/// </summary>
public static class AiDatasetExporter
{
    private static readonly JsonSerializerOptions JsonLineOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly Regex HeadingPrefixRegex = new(@"^\s{0,3}#{1,6}\s+", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex BlockquotePrefixRegex = new(@"^\s{0,3}>\s?", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex HorizontalRuleRegex = new(@"^\s*([-*_])\1{2,}\s*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex CodeFenceRegex = new(@"```[a-zA-Z0-9_\-]*", RegexOptions.Compiled);
    private static readonly Regex BoldItalicRegex = new(@"(\*\*|__|~~)", RegexOptions.Compiled);
    private static readonly Regex MultiBlankLinesRegex = new(@"\n{3,}", RegexOptions.Compiled);

    /// <summary>
    /// Strips Markdown syntax decorations while keeping natural punctuation and line breaks.
    /// </summary>
    public static string StripMarkdown(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string s = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        s = CodeFenceRegex.Replace(s, string.Empty);
        s = HeadingPrefixRegex.Replace(s, string.Empty);
        s = BlockquotePrefixRegex.Replace(s, string.Empty);
        s = HorizontalRuleRegex.Replace(s, string.Empty);
        s = BoldItalicRegex.Replace(s, string.Empty);
        s = s.Replace("`", string.Empty);
        s = MultiBlankLinesRegex.Replace(s, "\n\n");
        return s.Trim();
    }

    /// <summary>
    /// Collects confirmed, non-deleted, plain-text training samples from a single <see cref="Book"/>.
    /// </summary>
    public static AiDatasetBuildResult BuildSamples(Book book, AiDatasetExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        AiDatasetExportOptions opts = options ?? new AiDatasetExportOptions();

        var counts = new Dictionary<AiDatasetCategory, int>
        {
            [AiDatasetCategory.Characters] = 0,
            [AiDatasetCategory.Relations] = 0,
            [AiDatasetCategory.Codex] = 0,
            [AiDatasetCategory.VisualAndStoryboard] = 0,
            [AiDatasetCategory.Provenance] = 0
        };
        var samples = new List<AiDatasetSample>();

        string askRagSystem = StripMarkdown(AiSkillRegistry.GetSkill(AiSkillIds.AskBookRag, opts.SkillsRootDir).SystemPrompt);
        string loreSystem = StripMarkdown(AiSkillRegistry.GetSkill(AiSkillIds.LoreExtract, opts.SkillsRootDir).SystemPrompt);
        string comicSystem = StripMarkdown(AiSkillRegistry.GetSkill(AiSkillIds.ComicStoryboard, opts.SkillsRootDir).SystemPrompt);
        string imageSystem = StripMarkdown(AiSkillRegistry.GetSkill(AiSkillIds.ImagePrompt, opts.SkillsRootDir).SystemPrompt);

        if (opts.IncludeCharacters)
        {
            int added = CollectCharacterSamples(book, askRagSystem, samples);
            counts[AiDatasetCategory.Characters] = added;
        }

        if (opts.IncludeRelations)
        {
            int added = CollectRelationSamples(book, askRagSystem, samples);
            counts[AiDatasetCategory.Relations] = added;
        }

        if (opts.IncludeCodex)
        {
            int added = CollectCodexSamples(book, askRagSystem, samples);
            counts[AiDatasetCategory.Codex] = added;
        }

        if (opts.IncludeVisualAndStoryboard)
        {
            int added = CollectVisualSamples(book, comicSystem, imageSystem, samples);
            counts[AiDatasetCategory.VisualAndStoryboard] = added;
        }

        if (opts.IncludeProvenance)
        {
            int added = CollectProvenanceSamples(book, loreSystem, samples);
            counts[AiDatasetCategory.Provenance] = added;
        }

        return new AiDatasetBuildResult(book.Id, book.Title, samples, counts);
    }

    /// <summary>Formats all samples into JSONL lines according to <see cref="AiDatasetFormat"/>.</summary>
    public static IReadOnlyList<string> FormatJsonlLines(IReadOnlyList<AiDatasetSample> samples, AiDatasetFormat format)
    {
        var lines = new List<string>(samples.Count);
        foreach (AiDatasetSample sample in samples)
        {
            if (format == AiDatasetFormat.ShareGptJsonl)
            {
                var payload = new
                {
                    conversations = new[]
                    {
                        new { from = "system", value = sample.SystemPrompt },
                        new { from = "human", value = sample.UserPrompt },
                        new { from = "gpt", value = sample.AssistantOutput }
                    }
                };
                lines.Add(JsonSerializer.Serialize(payload, JsonLineOptions));
            }
            else
            {
                var payload = new
                {
                    instruction = sample.Instruction,
                    input = sample.Input,
                    output = sample.AssistantOutput,
                    system = sample.SystemPrompt
                };
                lines.Add(JsonSerializer.Serialize(payload, JsonLineOptions));
            }
        }
        return lines;
    }

    /// <summary>
    /// Exports samples atomically to a JSONL file. Blocks empty exports and never creates a 0-byte file.
    /// </summary>
    public static bool ExportToFile(
        Book book,
        AiDatasetExportOptions options,
        string outputPath,
        out AiDatasetBuildResult result,
        out string? error)
    {
        result = BuildSamples(book, options);
        error = null;

        if (result.Samples.Count == 0)
        {
            error = Localization.T("Ai23.Export.NoSamples");
            return false;
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            error = "Invalid output path.";
            return false;
        }

        IReadOnlyList<string> lines = FormatJsonlLines(result.Samples, options.Format);
        try
        {
            string fullPath = Path.GetFullPath(outputPath);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllLines(tempPath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Normalizes a custom Ollama model name to safe lowercase characters.</summary>
    public static string SanitizeModelName(string? customName, string? fallbackBookTitle = null)
    {
        string raw = string.IsNullOrWhiteSpace(customName)
            ? (string.IsNullOrWhiteSpace(fallbackBookTitle) ? "novelsoul-custom" : fallbackBookTitle)
            : customName;

        var sb = new StringBuilder(raw.Length);
        foreach (char ch in raw.Trim().ToLowerInvariant())
        {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch is '-' or '_' or '.' or ':')
            {
                sb.Append(ch);
            }
            else if (char.IsWhiteSpace(ch))
            {
                if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            }
        }

        string cleaned = sb.ToString().Trim('-', '_', '.', ':');
        return string.IsNullOrWhiteSpace(cleaned) ? "novelsoul-custom" : cleaned;
    }

    /// <summary>Generates a compliant Ollama Modelfile template and `ollama create` command.</summary>
    public static AiModelfileResult GenerateModelfile(AiModelfileOptions options)
    {
        string baseModel = string.IsNullOrWhiteSpace(options.BaseModel) ? "qwen3:8b" : options.BaseModel.Trim();
        string modelName = SanitizeModelName(options.CustomModelName, null);
        string ggufPath = string.IsNullOrWhiteSpace(options.GgufPathPlaceholder)
            ? "./novelsoul-lora-q4_k_m.gguf"
            : options.GgufPathPlaceholder.Trim();
        double temp = Math.Clamp(
            double.IsNaN(options.Temperature) || double.IsInfinity(options.Temperature) ? 0.2 : options.Temperature,
            AiSkillRegistry.MinAllowedTemperature,
            AiSkillRegistry.MaxAllowedTemperature);
        int numCtx = Math.Clamp(options.NumCtx <= 0 ? 8192 : options.NumCtx, 2048, 32768);

        string systemText = string.IsNullOrWhiteSpace(options.SystemPromptOverride)
            ? StripMarkdown(AiSkillRegistry.GetSkill(AiSkillIds.AskBookRag).SystemPrompt)
            : StripMarkdown(options.SystemPromptOverride);
        systemText = systemText.Replace("\"\"\"", "'''");

        var sb = new StringBuilder();
        sb.AppendLine("# Novelsoul Custom Model Template (Ollama Modelfile)");
        sb.AppendLine($"# Reference Base Model: {baseModel}");
        sb.AppendLine("# Replace the GGUF path below with your exported fine-tuned GGUF file before running:");
        sb.AppendLine($"#   ollama create {modelName} -f Modelfile");
        sb.AppendLine("# Or if importing a LoRA adapter directory directly over the base model:");
        sb.AppendLine($"#   FROM {baseModel}");
        sb.AppendLine("#   ADAPTER ./adapter");
        sb.AppendLine();
        sb.AppendLine($"FROM {ggufPath}");
        sb.AppendLine();
        sb.AppendLine($"PARAMETER temperature {temp.ToString("0.##", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"PARAMETER num_ctx {numCtx.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine();
        sb.AppendLine("SYSTEM \"\"\"");
        sb.AppendLine(systemText);
        sb.AppendLine("\"\"\"");

        string command = $"ollama create {modelName} -f Modelfile";
        return new AiModelfileResult(sb.ToString(), command, modelName);
    }

    /// <summary>Writes a generated Modelfile atomically to disk.</summary>
    public static bool WriteModelfile(string outputPath, AiModelfileResult modelfile, out string? error)
    {
        error = null;
        try
        {
            string fullPath = Path.GetFullPath(outputPath);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(tempPath, modelfile.ModelfileContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static int CollectCharacterSamples(Book book, string askRagSystem, List<AiDatasetSample> samples)
    {
        int count = 0;
        List<KbCard> characters = CharacterModel.Characters(book);
        if (characters.Count == 0) return 0;

        Dictionary<Guid, Entry> chaptersById = book.Entries
            .Where(e => e.Kind == MemoModel.ChapterKind)
            .ToDictionary(e => e.Id);

        foreach (KbCard card in characters)
        {
            string name = StripMarkdown(card.Title);
            if (string.IsNullOrWhiteSpace(name)) continue;

            var facts = new List<string>();
            string faction = StripMarkdown(CharacterModel.GetFaction(card));
            if (!string.IsNullOrWhiteSpace(faction))
                facts.Add($"阵营：{faction}");

            string tags = StripMarkdown(CharacterModel.FormatTags(card));
            if (!string.IsNullOrWhiteSpace(tags))
                facts.Add($"标签：{tags}");

            foreach (CharacterAttribute attr in CharacterModel.Attributes(book.Knowledge, card))
            {
                string val = StripMarkdown(attr.Text);
                if (!string.IsNullOrWhiteSpace(val))
                    facts.Add($"{StripMarkdown(attr.Field.Name)}：{val}");
            }

            if (facts.Count == 0) continue;

            var evidenceSb = new StringBuilder();
            evidenceSb.Append($"[1] 角色卡「{name}」：{string.Join("；", facts)}");

            KbSource? validSrc = card.Sources.FirstOrDefault(s => chaptersById.ContainsKey(s.EntryId) && !string.IsNullOrWhiteSpace(s.Text));
            if (validSrc != null)
            {
                string srcTitle = StripMarkdown(chaptersById[validSrc.EntryId].Title);
                string excerpt = StripMarkdown(validSrc.Text);
                evidenceSb.Append($"\n[2] 章节出处《{srcTitle}》：{excerpt}");
            }

            string answer = $"角色「{name}」在本书中的已确认设定如下：{string.Join("；", facts)}[1]。";
            if (validSrc != null)
            {
                string srcTitle = StripMarkdown(chaptersById[validSrc.EntryId].Title);
                answer += $"\n相关章节出处见《{srcTitle}》[2]。";
            }

            samples.Add(new AiDatasetSample(
                AiDatasetCategory.Characters,
                AiSkillIds.AskBookRag,
                askRagSystem,
                $"请根据本书《{StripMarkdown(book.Title)}》的已检索证据，整理角色「{name}」的核心档案。",
                $"证据：\n{evidenceSb}",
                answer,
                $"角色 · {name}"));
            count++;
        }

        return count;
    }

    private static int CollectRelationSamples(Book book, string askRagSystem, List<AiDatasetSample> samples)
    {
        int count = 0;
        List<KbCard> characters = CharacterModel.Characters(book);
        if (characters.Count == 0) return 0;

        HashSet<Guid> localCharIds = characters.Select(c => c.Id).ToHashSet();

        foreach (KbCard card in characters)
        {
            string name = StripMarkdown(card.Title);
            if (string.IsNullOrWhiteSpace(name)) continue;

            List<CharacterRelation> outgoing = CharacterModel.Outgoing(book, card)
                .Where(r => localCharIds.Contains(r.TargetId) && !string.IsNullOrWhiteSpace(r.TargetName))
                .ToList();

            if (outgoing.Count == 0) continue;

            var relDescriptions = new List<string>();
            foreach (CharacterRelation rel in outgoing)
            {
                string relName = StripMarkdown(rel.Name);
                string target = StripMarkdown(rel.TargetName);
                string cat = rel.Category.ToString();
                string strength = rel.Strength.ToString();
                string note = StripMarkdown(rel.Note);
                string desc = $"{name}对{target}的关系为「{relName}」（类别：{cat}，强度：{strength}）";
                if (!string.IsNullOrWhiteSpace(note))
                    desc += $"，备注：{note}";
                relDescriptions.Add(desc);
            }

            string evidence = $"[1] 角色「{name}」人物关系记录：{string.Join("；", relDescriptions)}";
            string answer = $"在本书《{StripMarkdown(book.Title)}》中，角色「{name}」的已确认人物关系包括：{string.Join("；", relDescriptions)}[1]。";

            samples.Add(new AiDatasetSample(
                AiDatasetCategory.Relations,
                AiSkillIds.AskBookRag,
                askRagSystem,
                $"请根据本书《{StripMarkdown(book.Title)}》的关系证据，说明「{name}」的主要人物关系。",
                $"证据：\n{evidence}",
                answer,
                $"关系 · {name}"));
            count++;
        }

        return count;
    }

    private static int CollectCodexSamples(Book book, string askRagSystem, List<AiDatasetSample> samples)
    {
        int count = 0;
        foreach (Memo memo in MemoModel.Active(book))
        {
            if (IsVisualOrStoryboardMemo(book, memo)) continue;

            string title = StripMarkdown(memo.Title);
            string body = StripMarkdown(memo.Text);
            string structSummary = StripMarkdown(memo.Structure?.BuildSummary());

            string combined = string.Join("\n", new[] { body, structSummary }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(combined)) continue;

            string evidence = $"[1] 设定集条目「{title}」：\n{combined}";
            string answer = $"关于设定「{title}」，本书已确认记录如下：\n{combined}[1]";

            samples.Add(new AiDatasetSample(
                AiDatasetCategory.Codex,
                AiSkillIds.AskBookRag,
                askRagSystem,
                $"请根据本书《{StripMarkdown(book.Title)}》的设定集证据，说明「{title}」的内容。",
                $"证据：\n{evidence}",
                answer,
                $"设定 · {title}"));
            count++;
        }

        return count;
    }

    private static int CollectVisualSamples(Book book, string comicSystem, string imageSystem, List<AiDatasetSample> samples)
    {
        int count = 0;
        Dictionary<Guid, Entry> chaptersById = book.Entries
            .Where(e => e.Kind == MemoModel.ChapterKind)
            .ToDictionary(e => e.Id);

        foreach (Memo memo in MemoModel.Active(book))
        {
            if (!IsVisualOrStoryboardMemo(book, memo)) continue;

            string title = StripMarkdown(memo.Title);
            string body = StripMarkdown(memo.Text);
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body)) continue;

            string sourceContext = "";
            if (memo.Source is { } src && chaptersById.TryGetValue(src.EntryId, out Entry? ch))
            {
                string excerpt = StripMarkdown(string.IsNullOrWhiteSpace(src.Excerpt) ? ch.Text : src.Excerpt);
                if (excerpt.Length > 600) excerpt = excerpt[..600];
                sourceContext = $"来源章节：《{StripMarkdown(ch.Title)}》\n原文摘录：{excerpt}";
            }

            if (IsStoryboardMemo(memo))
            {
                string outputJson = BuildStoryboardJsonFromMemo(title, memo, body);
                samples.Add(new AiDatasetSample(
                    AiDatasetCategory.VisualAndStoryboard,
                    AiSkillIds.ComicStoryboard,
                    comicSystem,
                    $"请将本书《{StripMarkdown(book.Title)}》中的「{title}」拆解为 9 字段漫剧分镜 JSON。",
                    sourceContext.Length > 0 ? sourceContext : $"标题：{title}",
                    outputJson,
                    $"分镜 · {title}"));
                count++;
            }
            else
            {
                string outputJson = BuildImagePromptJsonFromMemo(title, body);
                samples.Add(new AiDatasetSample(
                    AiDatasetCategory.VisualAndStoryboard,
                    AiSkillIds.ImagePrompt,
                    imageSystem,
                    $"请根据本书《{StripMarkdown(book.Title)}》的「{title}」资料生成生图提示词 JSON。",
                    sourceContext.Length > 0 ? sourceContext : $"资料标题：{title}",
                    outputJson,
                    $"生图 · {title}"));
                count++;
            }
        }

        return count;
    }

    private static int CollectProvenanceSamples(Book book, string loreSystem, List<AiDatasetSample> samples)
    {
        int count = 0;
        Dictionary<Guid, Entry> chaptersById = book.Entries
            .Where(e => e.Kind == MemoModel.ChapterKind && !string.IsNullOrWhiteSpace(e.Text))
            .ToDictionary(e => e.Id);
        if (chaptersById.Count == 0) return 0;

        var byChapter = new Dictionary<Guid, (List<object> chars, List<object> codex)>();

        foreach (KbCard card in CharacterModel.Characters(book))
        {
            string name = StripMarkdown(card.Title);
            if (string.IsNullOrWhiteSpace(name)) continue;

            foreach (KbSource src in card.Sources)
            {
                if (!chaptersById.TryGetValue(src.EntryId, out Entry? ch)) continue;
                string excerpt = StripMarkdown(src.Text);
                if (string.IsNullOrWhiteSpace(excerpt)) continue;

                if (!byChapter.TryGetValue(ch.Id, out var bucket))
                {
                    bucket = (new List<object>(), new List<object>());
                    byChapter[ch.Id] = bucket;
                }

                string summary = StripMarkdown(
                    CharacterModel.Attributes(book.Knowledge, card)
                        .FirstOrDefault(a => a.Field.RoleKey == RoleFields.Summary)?.Text);
                if (string.IsNullOrWhiteSpace(summary))
                    summary = $"{name}于《{StripMarkdown(ch.Title)}》出场。";

                bucket.chars.Add(new
                {
                    name,
                    summary,
                    excerpt
                });
                break;
            }
        }

        foreach (Memo memo in MemoModel.Active(book))
        {
            if (IsVisualOrStoryboardMemo(book, memo)) continue;
            if (memo.Source is not { } src || !chaptersById.TryGetValue(src.EntryId, out Entry? ch)) continue;
            string title = StripMarkdown(memo.Title);
            string content = StripMarkdown(memo.Text);
            string excerpt = StripMarkdown(src.Excerpt);
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(excerpt))
                continue;

            if (!byChapter.TryGetValue(ch.Id, out var bucket))
            {
                bucket = (new List<object>(), new List<object>());
                byChapter[ch.Id] = bucket;
            }

            bucket.codex.Add(new
            {
                title,
                folder_key = "ideas",
                content,
                excerpt
            });
        }

        foreach (var pair in byChapter)
        {
            Entry ch = chaptersById[pair.Key];
            string chTitle = StripMarkdown(ch.Title);
            string chText = StripMarkdown(ch.Text);
            if (chText.Length > 1500) chText = chText[..1500];

            var outputObj = new
            {
                new_characters = pair.Value.chars,
                character_updates = Array.Empty<object>(),
                new_relations = Array.Empty<object>(),
                codex_entries = pair.Value.codex
            };
            string outputJson = JsonSerializer.Serialize(outputObj, JsonLineOptions);

            samples.Add(new AiDatasetSample(
                AiDatasetCategory.Provenance,
                AiSkillIds.LoreExtract,
                loreSystem,
                $"请从本书《{StripMarkdown(book.Title)}》章节《{chTitle}》提取已确认角色与设定资料，保留原文引文。",
                $"章节正文：\n{chText}",
                outputJson,
                $"溯源 · {chTitle}"));
            count++;
        }

        return count;
    }

    private static bool IsVisualOrStoryboardMemo(Book book, Memo memo)
    {
        if (memo.FolderId is { } fid && book.CodexFolders != null)
        {
            CodexFolder? folder = book.CodexFolders.FirstOrDefault(f => f.Id == fid);
            if (folder != null &&
                (folder.Name.Contains(AiImagePromptGenerator.VisualAdaptationFolderName, StringComparison.OrdinalIgnoreCase) ||
                 folder.Name.Contains("视觉", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return IsStoryboardMemo(memo) || IsImagePromptMemo(memo);
    }

    private static bool IsStoryboardMemo(Memo memo)
    {
        if (memo.Structure?.Kind == CodexTemplateKind.StatTable &&
            memo.Structure.Columns != null &&
            memo.Structure.Columns.Any(c => c.Contains("镜号", StringComparison.Ordinal) || c.Contains("画面", StringComparison.Ordinal)))
        {
            return true;
        }
        return memo.Title.Contains("漫剧分镜", StringComparison.OrdinalIgnoreCase) ||
               memo.Title.Contains("分镜脚本", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsImagePromptMemo(Memo memo) =>
        memo.Title.Contains("生图提示词", StringComparison.OrdinalIgnoreCase) ||
        memo.Text.Contains("正向提示词", StringComparison.OrdinalIgnoreCase);

    private static string BuildStoryboardJsonFromMemo(string title, Memo memo, string plainBody)
    {
        if (memo.Structure?.Kind == CodexTemplateKind.StatTable && memo.Structure.Rows is { Count: > 0 } rows)
        {
            var shots = new List<object>();
            int seq = 1;
            foreach (List<string> row in rows)
            {
                int shotNum = row.Count > 0 && int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedNum)
                    ? parsedNum
                    : seq;
                int dur = row.Count > 8 && int.TryParse(row[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedDur)
                    ? Math.Clamp(parsedDur, 2, 10)
                    : 4;
                shots.Add(new
                {
                    shot_number = shotNum,
                    shot_scale = row.Count > 1 ? StripMarkdown(row[1]) : "",
                    camera_movement = row.Count > 2 ? StripMarkdown(row[2]) : "",
                    visual_description = row.Count > 3 ? StripMarkdown(row[3]) : "",
                    characters_and_action = row.Count > 4 ? StripMarkdown(row[4]) : "",
                    dialogue = row.Count > 5 ? StripMarkdown(row[5]) : "",
                    narration = row.Count > 6 ? StripMarkdown(row[6]) : "",
                    sound_bgm = row.Count > 7 ? StripMarkdown(row[7]) : "",
                    duration_seconds = dur
                });
                seq++;
            }

            return JsonSerializer.Serialize(new { episode_title = title, shots }, JsonLineOptions);
        }

        return JsonSerializer.Serialize(new
        {
            episode_title = title,
            shots = new[]
            {
                new
                {
                    shot_number = 1,
                    shot_scale = "中景",
                    camera_movement = "固定",
                    visual_description = plainBody,
                    characters_and_action = "",
                    dialogue = "",
                    narration = "",
                    sound_bgm = "",
                    duration_seconds = 4
                }
            }
        }, JsonLineOptions);
    }

    private static string BuildImagePromptJsonFromMemo(string title, string plainBody)
    {
        string zh = "";
        string posEn = "";
        string negEn = "";
        string anchor = "";

        foreach (string rawLine in plainBody.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("【中文描述】", StringComparison.Ordinal))
                zh = line["【中文描述】".Length..].Trim();
            else if (line.StartsWith("【正向提示词】", StringComparison.Ordinal) || line.StartsWith("正向提示词：", StringComparison.Ordinal))
                posEn = line.Split(new[] { '】', '：' }, 2).Last().Trim();
            else if (line.StartsWith("【反向提示词】", StringComparison.Ordinal) || line.StartsWith("反向提示词：", StringComparison.Ordinal))
                negEn = line.Split(new[] { '】', '：' }, 2).Last().Trim();
            else if (line.StartsWith("【角色锚点】", StringComparison.Ordinal) || line.StartsWith("角色一致性锚点：", StringComparison.Ordinal))
                anchor = line.Split(new[] { '】', '：' }, 2).Last().Trim();
        }

        if (string.IsNullOrWhiteSpace(zh))
            zh = string.IsNullOrWhiteSpace(plainBody) ? title : plainBody;

        return JsonSerializer.Serialize(new
        {
            visual_description_zh = zh,
            positive_prompt_en = posEn,
            negative_prompt_en = negEn,
            character_anchor = anchor
        }, JsonLineOptions);
    }
}
