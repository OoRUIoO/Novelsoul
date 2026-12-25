using System.Text;

namespace Novelsoul;

/// <summary>Author-selected per-book context sources attached to local AI chat prompts.</summary>
public sealed record AiContextOptions(
    bool IncludeCurrentChapter = true,
    bool IncludeCharacters = false,
    bool IncludeCodex = false);

/// <summary>
/// Per-book AI prompt &amp; context builder. Only ever receives a single <see cref="Book"/> instance
/// (never <see cref="BookStore"/> or other books), strictly enforces the hardware tier character budget,
/// and instructs the model never to overwrite or rewrite the author's manuscript directly.
/// </summary>
public static class AiContextBuilder
{
    private const string SystemPreamble =
        "你是《书魂》（Novelsoul）本地小说创作与设定整理助手。" +
        "你只能基于作者当前打开的这一部作品的资料进行剧情讨论、角色梳理与设定建议；" +
        "严禁直接改写、替换或覆盖作者的正文原稿，所有建议均由作者自行采纳。";

    public static string BuildSystemPrompt(
        Book? book,
        Entry? currentChapter,
        AiContextOptions options,
        AiHardwareTier tier,
        string? activeQuery = null)
    {
        AiTierPreset preset = AiSettingsRules.GetPreset(tier);
        return BuildSystemPromptWithBudget(book, currentChapter, options, preset.ContextBudgetChars, activeQuery);
    }

    public static string BuildSystemPrompt(
        Book? book,
        Entry? currentChapter,
        AiContextOptions options,
        AiSettings settings,
        string? activeQuery = null)
    {
        int budget = settings != null
            ? settings.GetEffectiveContextBudgetChars()
            : AiSettingsRules.GetPreset(AiHardwareTier.Standard).ContextBudgetChars;
        return BuildSystemPromptWithBudget(book, currentChapter, options, budget, activeQuery);
    }

    public static string BuildSystemPromptWithBudget(
        Book? book,
        Entry? currentChapter,
        AiContextOptions options,
        int maxBudgetChars,
        string? activeQuery = null)
    {
        int maxBudget = Math.Max(512, maxBudgetChars);

        var sb = new StringBuilder(Math.Min(maxBudget, 2048));
        sb.Append(SystemPreamble);

        if (book == null)
            return ClampToBudget(sb.ToString(), maxBudget);

        sb.Append("\n\n【当前作品】《").Append(book.Title).Append('》');

        // Verify currentChapter actually belongs to this book before attaching.
        Entry? verifiedChapter = currentChapter != null &&
                                 currentChapter.Kind == "章节" &&
                                 book.Entries.Any(e => e.Id == currentChapter.Id)
            ? currentChapter
            : null;

        int enabledSections = (options.IncludeCurrentChapter && verifiedChapter != null ? 1 : 0) +
                              (options.IncludeCharacters ? 1 : 0) +
                              (options.IncludeCodex ? 1 : 0);

        if (enabledSections == 0)
            return ClampToBudget(sb.ToString(), maxBudget);

        string triggerText = ((verifiedChapter?.Text ?? "") + "\n" + (activeQuery ?? "")).Trim();

        int remaining = Math.Max(0, maxBudget - sb.Length - 16);
        int chapterShare = options.IncludeCurrentChapter && verifiedChapter != null
            ? (enabledSections == 1 ? remaining : (int)(remaining * 0.50))
            : 0;
        int charShare = options.IncludeCharacters
            ? (enabledSections == 1 ? remaining : (options.IncludeCodex ? (int)(remaining * 0.25) : remaining - chapterShare))
            : 0;
        int codexShare = options.IncludeCodex
            ? Math.Max(0, remaining - chapterShare - charShare)
            : 0;

        if (chapterShare > 40 && verifiedChapter != null)
        {
            string section = BuildChapterSection(verifiedChapter, chapterShare);
            if (section.Length > 0) sb.Append("\n\n").Append(section);
        }

        if (charShare > 40)
        {
            string section = BuildCharactersSection(book, charShare, triggerText);
            if (section.Length > 0) sb.Append("\n\n").Append(section);
        }

        if (codexShare > 40)
        {
            string section = BuildCodexSection(book, codexShare, triggerText);
            if (section.Length > 0) sb.Append("\n\n").Append(section);
        }

        return ClampToBudget(sb.ToString(), maxBudget);
    }

    public static List<AiChatMessage> BuildMessages(
        Book? book,
        Entry? currentChapter,
        AiContextOptions options,
        AiHardwareTier tier,
        IReadOnlyList<AiChatMessage> history,
        string? newUserMessage = null)
    {
        var messages = new List<AiChatMessage>
        {
            new("system", BuildSystemPrompt(book, currentChapter, options, tier, newUserMessage))
        };

        int maxHistoryTurns = tier switch
        {
            AiHardwareTier.Light => 6,
            AiHardwareTier.Enhanced => 16,
            _ => 10
        };

        if (history != null && history.Count > 0)
        {
            int start = Math.Max(0, history.Count - maxHistoryTurns);
            for (int i = start; i < history.Count; i++)
            {
                AiChatMessage msg = history[i];
                if (msg.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(msg.Content))
                    messages.Add(msg);
            }
        }

        if (!string.IsNullOrWhiteSpace(newUserMessage))
            messages.Add(new AiChatMessage("user", newUserMessage.Trim()));

        return messages;
    }

    public static List<AiChatMessage> BuildMessages(
        Book? book,
        Entry? currentChapter,
        AiContextOptions options,
        AiSettings settings,
        IReadOnlyList<AiChatMessage> history,
        string? newUserMessage = null)
    {
        AiProfile active = settings.GetActiveProfile();
        var messages = new List<AiChatMessage>
        {
            new("system", BuildSystemPrompt(book, currentChapter, options, settings, newUserMessage))
        };

        int maxHistoryTurns = active.Provider != AiProviderKind.Ollama
            ? 24
            : active.Tier switch
            {
                AiHardwareTier.Light => 6,
                AiHardwareTier.Enhanced => 16,
                _ => 10
            };

        if (history != null && history.Count > 0)
        {
            int start = Math.Max(0, history.Count - maxHistoryTurns);
            for (int i = start; i < history.Count; i++)
            {
                AiChatMessage msg = history[i];
                if (msg.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(msg.Content))
                    messages.Add(msg);
            }
        }

        if (!string.IsNullOrWhiteSpace(newUserMessage))
            messages.Add(new AiChatMessage("user", newUserMessage.Trim()));

        return messages;
    }

    private static string BuildChapterSection(Entry chapter, int budget)
    {
        var sb = new StringBuilder();
        sb.Append("【当前章节】").Append(chapter.Title).Append('\n');
        if (!string.IsNullOrWhiteSpace(chapter.Synopsis))
        {
            sb.Append("【本章章纲】").Append(chapter.Synopsis.Trim()).Append('\n');
        }
        string text = (chapter.Text ?? "").Trim();
        if (text.Length == 0)
        {
            sb.Append("（本章暂无正文）");
            return ClampToBudget(sb.ToString(), budget);
        }

        int avail = budget - sb.Length;
        if (avail <= 20) return ClampToBudget(sb.ToString(), budget);

        if (text.Length <= avail)
        {
            sb.Append(text);
        }
        else
        {
            // Keep opening + latest tail so both scene setup and current writing frontier stay visible.
            int headLen = Math.Max(0, (avail - 8) / 3);
            int tailLen = Math.Max(0, avail - 8 - headLen);
            sb.Append(text.AsSpan(0, headLen));
            sb.Append("\n…\n");
            sb.Append(text.AsSpan(text.Length - tailLen));
        }

        return ClampToBudget(sb.ToString(), budget);
    }

    private static string BuildCharactersSection(Book book, int budget, string triggerText)
    {
        List<KbCard> chars = CharacterModel.Characters(book);
        if (chars.Count == 0) return "";

        var ordered = chars
            .OrderByDescending(c => MatchesCharacterTrigger(book.Knowledge, c, triggerText))
            .ToList();

        var sb = new StringBuilder();
        sb.Append("【本书角色】");
        foreach (KbCard card in ordered)
        {
            var line = new StringBuilder();
            line.Append("\n- ").Append(card.Title);

            string faction = CharacterModel.GetFaction(card);
            if (faction.Length > 0) line.Append("（阵营：").Append(faction).Append('）');

            string tags = CharacterModel.FormatTags(card);
            if (tags.Length > 0) line.Append(" [").Append(tags).Append(']');

            KbField? summaryField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary);
            string summary = CharacterModel.ReadText(card, summaryField).Trim();
            if (summary.Length > 0)
            {
                if (summary.Length > 90) summary = summary[..90] + "…";
                line.Append("：").Append(summary.Replace('\r', ' ').Replace('\n', ' '));
            }

            List<CharacterRelation> relations = CharacterModel.Outgoing(book, card);
            if (relations.Count > 0)
            {
                string relText = string.Join("，", relations.Take(4).Select(r => $"{r.Name}:{r.TargetName}"));
                line.Append("；关系：").Append(relText);
            }

            if (sb.Length + line.Length > budget) break;
            sb.Append(line);
        }

        return ClampToBudget(sb.ToString(), budget);
    }

    private static string BuildCodexSection(Book book, int budget, string triggerText)
    {
        List<MemoRow> rows = MemoModel.List(book, "", deletedToo: false);
        if (rows.Count == 0) return "";

        var ordered = rows
            .OrderByDescending(r => r.Pinned)
            .ThenByDescending(r => !string.IsNullOrWhiteSpace(r.Title) &&
                                   r.Title.Trim().Length >= 2 &&
                                   !string.IsNullOrWhiteSpace(triggerText) &&
                                   triggerText.Contains(r.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        var sb = new StringBuilder();
        sb.Append("【本书设定集】");
        foreach (MemoRow row in ordered)
        {
            var line = new StringBuilder();
            line.Append("\n- ");
            if (row.Pinned) line.Append("[置顶] ");
            string title = string.IsNullOrWhiteSpace(row.Title) ? "未命名设定" : row.Title.Trim();
            line.Append(title);

            string? structSummary = row.Structure?.BuildSummary();
            string snippet = (row.Text ?? "").Trim().Replace('\r', ' ').Replace('\n', ' ');
            if (snippet.Length > 100) snippet = snippet[..100] + "…";

            if (!string.IsNullOrWhiteSpace(structSummary))
                line.Append("（").Append(structSummary).Append('）');
            if (snippet.Length > 0)
                line.Append("：").Append(snippet);

            if (sb.Length + line.Length > budget) break;
            sb.Append(line);
        }

        return ClampToBudget(sb.ToString(), budget);
    }

    private static bool MatchesCharacterTrigger(KnowledgeBase? kb, KbCard card, string triggerText)
    {
        if (string.IsNullOrWhiteSpace(triggerText)) return false;
        if (!string.IsNullOrWhiteSpace(card.Title) &&
            triggerText.Contains(card.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            return true;

        string aliasRaw = CharacterModel.ReadText(card, CharacterModel.RoleField(kb, card, RoleFields.Alias));
        if (!string.IsNullOrWhiteSpace(aliasRaw))
        {
            foreach (string part in aliasRaw.Split(new[] { '、', ',', '，', ';', '；', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string a = part.Trim();
                if (a.Length >= 2 && triggerText.Contains(a, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static string ClampToBudget(string text, int maxBudget)
    {
        if (text.Length <= maxBudget) return text;
        return maxBudget <= 1 ? text[..maxBudget] : text[..(maxBudget - 1)] + "…";
    }
}
