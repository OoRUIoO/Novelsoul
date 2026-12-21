using System.Text;
using System.Text.Json;

namespace Novelsoul;

public enum ConsistencyCategory
{
    CharacterTrait,
    RelationConflict,
    Timeline,
    Geography,
    WorldRule,
    Other
}

public enum ConsistencySeverity
{
    High,
    Medium,
    Low
}

public enum ConsistencyIssueStatus
{
    Open,
    Resolved,
    Ignored
}

public sealed class AiConsistencyIssue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntryId { get; set; }
    public string EntryTitle { get; set; } = "";
    public ConsistencyCategory Category { get; set; } = ConsistencyCategory.Other;
    public ConsistencySeverity Severity { get; set; } = ConsistencySeverity.Medium;
    public string Title { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string ChapterQuote { get; set; } = "";
    public int StartOffset { get; set; }
    public int Length { get; set; }
    public string ConflictingFact { get; set; } = "";
    public string Suggestion { get; set; } = "";
    public ConsistencyIssueStatus Status { get; set; } = ConsistencyIssueStatus.Open;
}

public sealed record AiConsistencyProgress(
    int CompletedChapters,
    int TotalChapters,
    string CurrentChapterTitle,
    int FoundCount);

public sealed record AiConsistencyCheckResult(
    bool Success,
    IReadOnlyList<AiConsistencyIssue> Issues,
    int CheckedChapters,
    AiErrorKind ErrorKind,
    string ErrorMessage);

/// <summary>
/// Pure C# single-book consistency checker (zero WPF dependencies).
/// Compares chapter segments against the active book's characters, relations, and codex entries
/// using Ollama JSON Schema, locates exact quote offsets for jump-to-source, and never modifies manuscript text.
/// </summary>
public static class AiConsistencyChecker
{
    public const string ConsistencyJsonSchema = """
        {
          "type": "object",
          "properties": {
            "issues": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "category": {
                    "type": "string",
                    "enum": ["character_trait", "relation_conflict", "timeline", "geography", "world_rule", "other"]
                  },
                  "severity": {
                    "type": "string",
                    "enum": ["high", "medium", "low"]
                  },
                  "title": { "type": "string" },
                  "explanation": { "type": "string" },
                  "chapter_quote": { "type": "string" },
                  "conflicting_fact": { "type": "string" },
                  "suggestion": { "type": "string" }
                },
                "required": ["category", "severity", "title", "explanation", "chapter_quote", "conflicting_fact", "suggestion"]
              }
            }
          },
          "required": ["issues"]
        }
        """;

    public static string BuildFactBaseline(Book book, Entry chapter, AiHardwareTier tier)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(chapter);

        int budget = tier switch
        {
            AiHardwareTier.Light => 1200,
            AiHardwareTier.Enhanced => 4800,
            _ => 2400
        };

        string chapterText = chapter.Text ?? "";
        var chapterOrder = new Dictionary<Guid, int>();
        int chNum = 0;
        foreach (Entry e in book.Entries)
        {
            if (e.Kind == "章节")
                chapterOrder[e.Id] = ++chNum;
        }

        var sb = new StringBuilder();
        List<KbCard> allChars = CharacterModel.Characters(book);
        var presentChars = allChars
            .Where(c => AppearsIn(book.Knowledge, chapterText, c))
            .Take(16)
            .ToList();
        if (presentChars.Count == 0)
            presentChars = allChars.Take(8).ToList();

        if (presentChars.Count > 0)
        {
            sb.Append("【出场/已知角色设定】\n");
            foreach (KbCard c in presentChars)
            {
                sb.Append("- ").Append(c.Title);
                int? firstCh = FindEarliestChapterNumber(c.Sources, chapterOrder);
                if (firstCh.HasValue)
                    sb.Append("（首次出场：第").Append(firstCh.Value).Append("章）");
                string alias = CharacterModel.ReadText(c, CharacterModel.RoleField(book.Knowledge, c, RoleFields.Alias));
                if (!string.IsNullOrWhiteSpace(alias)) sb.Append("（别名：").Append(alias).Append('）');
                string faction = c.Faction ?? "";
                if (!string.IsNullOrWhiteSpace(faction)) sb.Append(" [").Append(faction).Append(']');
                string app = CharacterModel.ReadText(c, CharacterModel.RoleField(book.Knowledge, c, RoleFields.Appearance));
                if (!string.IsNullOrWhiteSpace(app)) sb.Append(" 外貌：").Append(TrimOneLine(app, 60));
                string pers = CharacterModel.ReadText(c, CharacterModel.RoleField(book.Knowledge, c, RoleFields.Personality));
                if (!string.IsNullOrWhiteSpace(pers)) sb.Append(" 性格：").Append(TrimOneLine(pers, 50));
                foreach (var attr in CharacterModel.Attributes(book.Knowledge, c).Take(4))
                    sb.Append(' ').Append(attr.Field.Name).Append(':').Append(TrimOneLine(attr.Text, 30));
                sb.Append('\n');
                if (sb.Length >= budget * 0.55) break;
            }
        }

        var relations = new List<(string From, string To, string Name, string Note)>();
        foreach (KbCard c in presentChars)
        {
            foreach (CharacterRelation r in CharacterModel.Outgoing(book, c))
                relations.Add((c.Title, r.TargetName, r.Name, r.Note));
        }
        if (relations.Count > 0 && sb.Length < budget * 0.78)
        {
            sb.Append("【相关人物关系】\n");
            foreach (var r in relations.Take(18))
            {
                sb.Append("- ").Append(r.From).Append(" -> ").Append(r.To)
                  .Append("：").Append(r.Name);
                if (!string.IsNullOrWhiteSpace(r.Note)) sb.Append("（").Append(TrimOneLine(r.Note, 40)).Append('）');
                sb.Append('\n');
                if (sb.Length >= budget * 0.80) break;
            }
        }

        if (sb.Length < budget)
        {
            var codex = MemoModel.Active(book)
                .Where(m => !string.Equals(CodexRules.FindFolder(book, m.FolderId)?.SystemKey, CodexRules.CharactersKey, StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrWhiteSpace(m.Title))
                .OrderByDescending(m => m.Pinned)
                .ThenByDescending(m => m.Title.Trim().Length >= 2 &&
                                       chapterText.Contains(m.Title.Trim(), StringComparison.OrdinalIgnoreCase))
                .Take(12)
                .ToList();
            if (codex.Count > 0)
            {
                sb.Append("【本书设定集摘要】\n");
                foreach (Memo m in codex)
                {
                    sb.Append("- ");
                    if (m.Pinned) sb.Append("[置顶] ");
                    sb.Append(m.Title.Trim());
                    if (m.Source != null && chapterOrder.TryGetValue(m.Source.EntryId, out int srcCh))
                        sb.Append("（出处：第").Append(srcCh).Append("章）");
                    string body = TrimOneLine(m.Text ?? "", 80);
                    if (body.Length > 0) sb.Append("：").Append(body);
                    sb.Append('\n');
                    if (sb.Length >= budget) break;
                }
            }
        }

        string text = sb.ToString().Trim();
        return text.Length > budget ? text[..budget] + "…" : text;
    }

    public static async Task<AiConsistencyCheckResult> CheckChaptersAsync(
        Book book,
        IReadOnlyList<Entry> chapters,
        OllamaClient client,
        AiSettings settings,
        IProgress<AiConsistencyProgress>? progress = null,
        Func<Task>? pauseWaitAsync = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(chapters);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(settings);

        var targetChapters = chapters
            .Where(e => e.Kind == "章节" && book.Entries.Any(b => b.Id == e.Id))
            .ToList();

        var allIssues = new List<AiConsistencyIssue>();
        AiTierPreset preset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ConsistencyCheck);
        int checkedCount = 0;

        for (int idx = 0; idx < targetChapters.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            if (pauseWaitAsync != null) await pauseWaitAsync().ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            Entry chapter = targetChapters[idx];
            progress?.Report(new AiConsistencyProgress(idx, targetChapters.Count, chapter.Title, allIssues.Count));

            if (string.IsNullOrWhiteSpace(chapter.Text))
            {
                checkedCount++;
                continue;
            }

            string baseline = BuildFactBaseline(book, chapter, settings.Tier);
            List<string> segments = AiLoreExtractor.SplitChapterIntoSegments(chapter.Text, settings.Tier);

            foreach (string segment in segments)
            {
                ct.ThrowIfCancellationRequested();
                if (pauseWaitAsync != null) await pauseWaitAsync().ConfigureAwait(false);

                var messages = BuildMessages(book, chapter, segment, baseline);
                var req = new AiChatRequest
                {
                    Endpoint = settings.Endpoint,
                    AllowLanEndpoint = settings.AllowLanEndpoint,
                    Model = settings.Model,
                    Messages = messages,
                    Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature),
                    NumCtx = preset.OllamaNumCtx
                };

                AiStructuredRetryResult res = await client.GenerateStructuredWithRetryAsync(
                    req,
                    ConsistencyJsonSchema,
                    json => ValidateIssuesOutput(json, chapter.Text ?? ""),
                    skill.ValidatorRetryHints,
                    maxRetries: 1,
                    ct).ConfigureAwait(false);
                if (!res.Success)
                {
                    return new AiConsistencyCheckResult(false, allIssues, checkedCount, res.ErrorKind, res.ErrorMessage);
                }

                if (TryParseIssuesJson(res.Content, chapter, out List<AiConsistencyIssue> segIssues))
                {
                    allIssues.AddRange(segIssues);
                }
            }

            checkedCount++;
            progress?.Report(new AiConsistencyProgress(idx + 1, targetChapters.Count, chapter.Title, allIssues.Count));
        }

        return new AiConsistencyCheckResult(true, allIssues, checkedCount, AiErrorKind.None, "");
    }

    public static List<AiChatMessage> BuildMessages(Book book, Entry chapter, string segment, string baseline)
    {
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.ConsistencyCheck);
        string sys = skill.SystemPrompt;

        int chOrder = 0;
        int idx = 0;
        foreach (Entry e in book.Entries)
        {
            if (e.Kind != "章节") continue;
            idx++;
            if (e.Id == chapter.Id)
            {
                chOrder = idx;
                break;
            }
        }

        var user = new StringBuilder();
        user.Append("【当前作品】《").Append(book.Title).Append("》\n");
        user.Append(chOrder > 0
            ? $"【章节】第 {chOrder} 章：{chapter.Title}\n\n"
            : $"【章节】{chapter.Title}\n\n");
        if (!string.IsNullOrWhiteSpace(baseline))
            user.Append(baseline).Append("\n\n");
        user.Append("【待核对章节正文片段】\n").Append(segment);

        return new List<AiChatMessage>
        {
            new("system", sys),
            new("user", user.ToString())
        };
    }

    /// <summary>
    /// Validates consistency-check JSON: 7 required fields per issue, valid category/severity enums,
    /// and verbatim <c>chapter_quote</c> match in <paramref name="chapterText"/>.
    /// </summary>
    public static AiStructuredValidationResult ValidateIssuesOutput(string? rawContent, string chapterText)
    {
        string cleaned = AiLoreExtractor.UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(cleaned))
            return AiStructuredValidationResult.Fail("输出为空，缺少合法 JSON 对象。");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(cleaned);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("issues", out JsonElement arr) ||
                arr.ValueKind != JsonValueKind.Array)
            {
                return AiStructuredValidationResult.Fail("缺少 issues 数组。");
            }

            string[] requiredKeys = { "category", "severity", "title", "explanation", "chapter_quote", "conflicting_fact", "suggestion" };
            var mismatchedQuotes = new List<string>();
            int issueIdx = 0;

            foreach (JsonElement item in arr.EnumerateArray())
            {
                issueIdx++;
                if (item.ValueKind != JsonValueKind.Object)
                    return AiStructuredValidationResult.Fail($"第 {issueIdx} 条 issue 不是 JSON 对象。");

                foreach (string key in requiredKeys)
                {
                    if (string.IsNullOrWhiteSpace(ReadString(item, key)))
                        return AiStructuredValidationResult.Fail($"第 {issueIdx} 条 issue 缺少非空字段 '{key}'。");
                }

                string cat = ReadString(item, "category").ToLowerInvariant();
                if (cat is not ("character_trait" or "relation_conflict" or "timeline" or "geography" or "world_rule" or "other"))
                    return AiStructuredValidationResult.Fail($"第 {issueIdx} 条 issue 的 category '{cat}' 非法。");

                string sev = ReadString(item, "severity").ToLowerInvariant();
                if (sev is not ("high" or "medium" or "low"))
                    return AiStructuredValidationResult.Fail($"第 {issueIdx} 条 issue 的 severity '{sev}' 非法。");

                string quote = ReadString(item, "chapter_quote");
                if (!string.IsNullOrEmpty(chapterText) &&
                    chapterText.IndexOf(quote, StringComparison.Ordinal) < 0)
                {
                    string preview = quote.Length > 24 ? quote[..24] + "…" : quote;
                    mismatchedQuotes.Add($"'{preview}'");
                }
            }

            if (mismatchedQuotes.Count > 0)
            {
                return AiStructuredValidationResult.Fail(
                    "以下 chapter_quote 未在当前章节原文中逐字匹配：" + string.Join("、", mismatchedQuotes.Take(3)) +
                    "。请从当前原文重新逐字截取，无法定位则删除该项。");
            }

            return AiStructuredValidationResult.Ok;
        }
        catch (JsonException ex)
        {
            return AiStructuredValidationResult.Fail($"JSON 解析失败：{ex.Message}");
        }
    }

    public static bool TryParseIssuesJson(string? rawJson, Entry chapter, out List<AiConsistencyIssue> issues)
    {
        issues = new List<AiConsistencyIssue>();
        string cleaned = AiLoreExtractor.UnwrapJsonText(rawJson);
        if (string.IsNullOrWhiteSpace(cleaned)) return false;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(cleaned);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("issues", out JsonElement arr) ||
                arr.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (JsonElement item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string title = ReadString(item, "title");
                string explanation = ReadString(item, "explanation");
                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(explanation)) continue;

                string quote = ReadString(item, "chapter_quote");
                (int start, int len) = LocateQuote(chapter.Text ?? "", quote);

                issues.Add(new AiConsistencyIssue
                {
                    EntryId = chapter.Id,
                    EntryTitle = chapter.Title,
                    Category = ParseCategory(ReadString(item, "category")),
                    Severity = ParseSeverity(ReadString(item, "severity")),
                    Title = string.IsNullOrWhiteSpace(title) ? "潜在设定矛盾" : title,
                    Explanation = explanation,
                    ChapterQuote = quote,
                    StartOffset = start,
                    Length = len,
                    ConflictingFact = ReadString(item, "conflicting_fact"),
                    Suggestion = ReadString(item, "suggestion"),
                    Status = ConsistencyIssueStatus.Open
                });
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static (int StartOffset, int Length) LocateQuote(string chapterText, string quote)
    {
        if (string.IsNullOrEmpty(chapterText) || string.IsNullOrWhiteSpace(quote))
            return (0, 0);

        string trimmed = quote.Trim();
        int idx = chapterText.IndexOf(trimmed, StringComparison.Ordinal);
        if (idx >= 0) return (idx, trimmed.Length);

        if (trimmed.Length > 14)
        {
            string head = trimmed[..14];
            idx = chapterText.IndexOf(head, StringComparison.Ordinal);
            if (idx >= 0) return (idx, Math.Min(trimmed.Length, chapterText.Length - idx));
        }

        return (0, 0);
    }

    public static string FormatPlainTextReport(Book book, IReadOnlyList<AiConsistencyIssue> issues)
    {
        var sb = new StringBuilder();
        sb.Append("【作品】《").Append(book.Title).Append("》\n");
        sb.Append("【一致性检查结果】共 ").Append(issues.Count).Append(" 条\n\n");
        for (int i = 0; i < issues.Count; i++)
        {
            AiConsistencyIssue issue = issues[i];
            sb.Append(i + 1).Append(". [").Append(issue.Severity).Append(" / ").Append(issue.Category).Append("] ")
              .Append(issue.Title).Append("（").Append(issue.EntryTitle).Append("）\n");
            if (!string.IsNullOrWhiteSpace(issue.Explanation))
                sb.Append("   说明：").Append(issue.Explanation).Append('\n');
            if (!string.IsNullOrWhiteSpace(issue.ChapterQuote))
                sb.Append("   原文摘录：").Append(issue.ChapterQuote).Append('\n');
            if (!string.IsNullOrWhiteSpace(issue.ConflictingFact))
                sb.Append("   冲突设定：").Append(issue.ConflictingFact).Append('\n');
            if (!string.IsNullOrWhiteSpace(issue.Suggestion))
                sb.Append("   建议：").Append(issue.Suggestion).Append('\n');
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    private static int? FindEarliestChapterNumber(IReadOnlyList<KbSource> sources, Dictionary<Guid, int> chapterOrder)
    {
        int? min = null;
        foreach (KbSource src in sources)
        {
            if (chapterOrder.TryGetValue(src.EntryId, out int chNum))
            {
                if (!min.HasValue || chNum < min.Value)
                    min = chNum;
            }
        }
        return min;
    }

    private static bool AppearsIn(KnowledgeBase? kb, string text, KbCard character)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!string.IsNullOrWhiteSpace(character.Title) &&
            text.Contains(character.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            return true;

        string aliasRaw = CharacterModel.ReadText(character, CharacterModel.RoleField(kb, character, RoleFields.Alias));
        if (!string.IsNullOrWhiteSpace(aliasRaw))
        {
            foreach (string part in aliasRaw.Split(new[] { '、', ',', '，', ';', '；', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string a = part.Trim();
                if (a.Length >= 2 && text.Contains(a, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static string TrimOneLine(string text, int maxLen)
    {
        string s = text.Replace("\r", "").Replace("\n", " ").Trim();
        return s.Length > maxLen ? s[..maxLen] + "…" : s;
    }

    private static string ReadString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? "").Trim()
            : "";

    private static ConsistencyCategory ParseCategory(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "character_trait" => ConsistencyCategory.CharacterTrait,
        "relation_conflict" => ConsistencyCategory.RelationConflict,
        "timeline" => ConsistencyCategory.Timeline,
        "geography" => ConsistencyCategory.Geography,
        "world_rule" => ConsistencyCategory.WorldRule,
        _ => ConsistencyCategory.Other
    };

    private static ConsistencySeverity ParseSeverity(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "high" => ConsistencySeverity.High,
        "low" => ConsistencySeverity.Low,
        _ => ConsistencySeverity.Medium
    };
}
