using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Novelsoul;

/// <summary>Category of one AI-extracted lore suggestion awaiting author review.</summary>
public enum AiSuggestionKind
{
    NewCharacter,
    CharacterUpdate,
    NewRelation,
    CodexEntry
}

/// <summary>Review lifecycle state of an extracted suggestion.</summary>
public enum AiSuggestionStatus
{
    Pending,
    Applied,
    Ignored
}

/// <summary>Quick creative-discussion presets exposed in <see cref="AiPanel"/>.</summary>
public enum AiDiscussionPreset
{
    PlotForecast,
    CharacterCheck,
    Foreshadowing,
    NamingHelper
}

/// <summary>
/// One structured lore suggestion extracted from a single chapter. Kept strictly in memory per book
/// until explicitly accepted by the author (never persisted into book JSON while unconfirmed).
/// </summary>
public sealed class AiLoreSuggestion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BookId { get; set; }
    public AiSuggestionKind Kind { get; set; }
    public AiSuggestionStatus Status { get; set; } = AiSuggestionStatus.Pending;
    public bool IsSelected { get; set; } = true;

    // Provenance (chapter source)
    public Guid ChapterId { get; set; }
    public string ChapterTitle { get; set; } = "";
    public string Excerpt { get; set; } = "";
    public int? StartOffset { get; set; }
    public int? Length { get; set; }

    // Character / CharacterUpdate fields
    public string CharacterName { get; set; } = "";
    public string Alias { get; set; } = "";
    public string Faction { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public string Summary { get; set; } = "";
    public string Appearance { get; set; } = "";
    public string Personality { get; set; } = "";
    public string History { get; set; } = "";

    // Relation fields
    public string SourceName { get; set; } = "";
    public string TargetName { get; set; } = "";
    public string RelationName { get; set; } = "";
    public RelationCategory RelationCategory { get; set; } = RelationCategory.Neutral;
    public RelationStrength RelationStrength { get; set; } = RelationStrength.Medium;
    public string RelationNote { get; set; } = "";

    // CodexEntry fields
    public string CodexTitle { get; set; } = "";
    public string RecommendedFolderKey { get; set; } = CodexRules.IdeasKey;
    public Guid? CustomFolderId { get; set; }
    public string CodexContent { get; set; } = "";

    public AiLoreSuggestion Clone() => new()
    {
        Id = Id,
        BookId = BookId,
        Kind = Kind,
        Status = Status,
        IsSelected = IsSelected,
        ChapterId = ChapterId,
        ChapterTitle = ChapterTitle,
        Excerpt = Excerpt,
        StartOffset = StartOffset,
        Length = Length,
        CharacterName = CharacterName,
        Alias = Alias,
        Faction = Faction,
        Tags = new List<string>(Tags),
        Summary = Summary,
        Appearance = Appearance,
        Personality = Personality,
        History = History,
        SourceName = SourceName,
        TargetName = TargetName,
        RelationName = RelationName,
        RelationCategory = RelationCategory,
        RelationStrength = RelationStrength,
        RelationNote = RelationNote,
        CodexTitle = CodexTitle,
        RecommendedFolderKey = RecommendedFolderKey,
        CustomFolderId = CustomFolderId,
        CodexContent = CodexContent
    };

    public string DisplayTitle => Kind switch
    {
        AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate => CharacterName,
        AiSuggestionKind.NewRelation => $"{SourceName} → {RelationName} → {TargetName}",
        AiSuggestionKind.CodexEntry => CodexTitle,
        _ => ""
    };

    public string ResolveFolderDisplayName(Book? book)
    {
        if (book != null && CustomFolderId is { } customId &&
            CodexRules.FindFolder(book, customId) is { } customFolder)
        {
            return CodexRules.DisplayName(customFolder);
        }

        string key = NormalizeFolderKey(RecommendedFolderKey);
        if (book?.CodexFolders != null &&
            CodexRules.FindSystemFolder(book.CodexFolders, key) is { } existingSystem)
        {
            return CodexRules.DisplayName(existingSystem);
        }

        return key switch
        {
            CodexRules.FactionsKey => Localization.T("Codex.Folder.Factions"),
            CodexRules.WorldKey => Localization.T("Codex.Folder.World"),
            CodexRules.PlacesKey => Localization.T("Codex.Folder.Places"),
            _ => Localization.T("Codex.Folder.Ideas")
        };
    }

    public static string NormalizeFolderKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return CodexRules.IdeasKey;
        string s = raw.Trim().ToLowerInvariant();
        if (s is "factions" or "faction" or "势力" or "势力宗门" or "宗门" or "组织" or "派系")
            return CodexRules.FactionsKey;
        if (s is "world" or "worldbuilding" or "世界" or "世界设定" or "功法" or "体系" or "规则" or "物品" or "道具")
            return CodexRules.WorldKey;
        if (s is "places" or "place" or "location" or "locations" or "地理" or "地点" or "场景")
            return CodexRules.PlacesKey;
        return CodexRules.IdeasKey;
    }
}

/// <summary>Result of extracting structured lore suggestions from a single chapter.</summary>
public sealed record AiChapterExtractionResult(
    bool Success,
    IReadOnlyList<AiLoreSuggestion> Suggestions,
    AiErrorKind ErrorKind,
    string? WarningOrError);

/// <summary>Live progress snapshot for a chapter-range batch extraction job.</summary>
public sealed record AiBatchProgress(
    int CompletedChapters,
    int TotalChapters,
    string CurrentChapterTitle,
    int AddedSuggestions,
    int FailedChapters,
    bool IsPaused,
    bool IsCompleted,
    bool IsCanceled,
    AiErrorKind FatalErrorKind = AiErrorKind.None,
    string? Message = null);

/// <summary>
/// Atomic rollback snapshot captured right before applying one or more suggestions.
/// Deliberately excludes <see cref="Book.Entries"/> so undo can never touch manuscript chapters.
/// </summary>
public sealed class AiApplyUndoRecord
{
    public Guid BookId { get; init; }
    public KnowledgeBase? PreviousKnowledge { get; init; }
    public List<Memo>? PreviousMemos { get; init; }
    public List<CodexFolder>? PreviousCodexFolders { get; init; }
    public List<(Guid SuggestionId, AiSuggestionStatus PreviousStatus)> SuggestionStates { get; init; } = new();
}

/// <summary>
/// Per-book isolated review inbox, multi-step undo stack, and active background extraction job.
/// </summary>
public sealed class AiBookLoreSession
{
    public Guid BookId { get; }
    public List<AiLoreSuggestion> Suggestions { get; } = new();
    public Stack<AiApplyUndoRecord> UndoStack { get; } = new();
    public AiBatchExtractionJob? ActiveJob { get; set; }

    public AiBookLoreSession(Guid bookId)
    {
        BookId = bookId;
    }

    public int PendingCount => Suggestions.Count(s => s.Status == AiSuggestionStatus.Pending);
    public bool CanUndo => UndoStack.Count > 0;
    public int UndoCount => UndoStack.Count;

    public int AddSuggestions(IEnumerable<AiLoreSuggestion> incoming)
    {
        int added = 0;
        foreach (AiLoreSuggestion item in incoming)
        {
            if (item.BookId == Guid.Empty) item.BookId = BookId;
            if (item.BookId != BookId) continue;
            if (TryMergeIntoPending(item)) continue;
            Suggestions.Add(item);
            added++;
        }
        return added;
    }

    public int ClearResolved() =>
        Suggestions.RemoveAll(s => s.Status != AiSuggestionStatus.Pending);

    public void CancelActiveJob()
    {
        AiBatchExtractionJob? job = ActiveJob;
        if (job != null)
        {
            job.Cancel();
        }
    }

    private bool TryMergeIntoPending(AiLoreSuggestion candidate)
    {
        foreach (AiLoreSuggestion existing in Suggestions)
        {
            if (existing.Status != AiSuggestionStatus.Pending) continue;

            if (existing.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate &&
                candidate.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)
            {
                if (AiLoreEntityResolver.AreSameCharacter(
                    existing.CharacterName, existing.Alias,
                    candidate.CharacterName, candidate.Alias))
                {
                    AiLoreExtractor.MergeCharacterSuggestion(existing, candidate);
                    return true;
                }
                continue;
            }

            if (existing.Kind != candidate.Kind) continue;

            switch (candidate.Kind)
            {
                case AiSuggestionKind.NewRelation:
                    if (string.Equals(existing.SourceName, candidate.SourceName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.TargetName, candidate.TargetName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.RelationName, candidate.RelationName, StringComparison.OrdinalIgnoreCase))
                    {
                        existing.RelationNote = AiLoreExtractor.AppendUniqueLine(existing.RelationNote, candidate.RelationNote);
                        return true;
                    }
                    break;
                case AiSuggestionKind.CodexEntry:
                    if (string.Equals(existing.CodexTitle, candidate.CodexTitle, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.RecommendedFolderKey, candidate.RecommendedFolderKey, StringComparison.OrdinalIgnoreCase))
                    {
                        existing.CodexContent = AiLoreExtractor.AppendUniqueLine(existing.CodexContent, candidate.CodexContent);
                        return true;
                    }
                    break;
            }
        }
        return false;
    }
}

/// <summary>
/// Pure C# character entity resolution, honorific suffix stripping, and generic bystander filtering
/// so web-novel titles/nicknames (e.g., "冰茶" and "冰茶MM") merge into one canonical character.
/// </summary>
public static class AiLoreEntityResolver
{
    private static readonly string[] HonorificSuffixes =
    {
        "小姐姐", "小哥哥", "副会长", "老先生", "大小姐", "二小姐", "大少爷", "二少爷", "大公子",
        "MM", "mm", "GG", "gg",
        "前辈", "师兄", "师姐", "师弟", "师妹", "师父", "师傅", "长老", "大人",
        "队长", "会长", "团长", "经理", "主任", "老板", "公子", "小姐", "先生", "女士",
        "姑娘", "大姐", "大哥", "小哥", "大叔", "丫头", "同学", "老师",
        "哥", "姐", "弟", "妹", "叔", "姨", "爷", "奶", "兄", "总", "少"
    };

    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "我", "你", "他", "她", "它", "我们", "你们", "他们", "她们", "众人", "大家", "所有人", "人们",
        "两人", "三人", "几人", "自己", "某人", "男人", "女人", "男子", "女子", "少女", "少年",
        "青年", "中年人", "老者", "老人", "老头", "老太太", "大汉", "壮汉", "小孩", "孩子",
        "男孩", "女孩", "黑衣人", "蒙面人", "路人", "路人甲", "路人乙", "旁人", "围观者",
        "老板", "掌柜", "店小二", "服务员", "保安", "医生", "护士", "警察", "司机", "老师",
        "学生", "同学", "舍友", "室友", "同事", "邻居", "朋友", "敌人", "对手", "玩家",
        "玩家甲", "玩家乙", "群众", "NPC", "系统", "旁白", "声音", "神秘人", "未知"
    };

    private static readonly char[] SentencePunctuation = { '。', '，', '、', '？', '！', '“', '”', '"', '\'', '?', '!', '.', ',', ':', '：', '；' };
    private static readonly Regex TrailingParenRegex = new(@"\s*[（(][^）)]{1,12}[）)]\s*$", RegexOptions.Compiled);

    public static bool IsGenericNonCharacterName(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > 16) return true;
        if (trimmed.IndexOfAny(SentencePunctuation) >= 0) return true;
        if (trimmed.All(char.IsDigit)) return true;
        if (GenericNames.Contains(trimmed)) return true;

        string stripped = TrailingParenRegex.Replace(trimmed, "").Trim();
        if (stripped.Length == 0 || GenericNames.Contains(stripped)) return true;
        return false;
    }

    public static string ExtractCanonicalBaseName(string? name)
    {
        string current = (name ?? string.Empty).Trim();
        if (current.Length == 0) return string.Empty;

        current = TrailingParenRegex.Replace(current, "").Trim();
        if (current.Length <= 2) return current;

        foreach (string suffix in HonorificSuffixes)
        {
            StringComparison cmp = suffix.All(c => c <= 127)
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            if (current.EndsWith(suffix, cmp) && current.Length - suffix.Length >= 2)
            {
                string candidate = current[..^suffix.Length].Trim();
                if (candidate.Length >= 2)
                    return candidate;
            }
        }
        return current;
    }

    public static List<string> ParseAliases(string? aliasCsv)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(aliasCsv)) return result;
        foreach (string part in aliasCsv.Split(new[] { ',', '，', '、', ';', '；', '/' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = part.Trim();
            if (trimmed.Length > 0 && !result.Any(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase)))
                result.Add(trimmed);
        }
        return result;
    }

    public static bool AreSameCharacter(string? nameA, string? aliasA, string? nameB, string? aliasB)
    {
        string a = (nameA ?? string.Empty).Trim();
        string b = (nameB ?? string.Empty).Trim();
        if (a.Length == 0 || b.Length == 0) return false;
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;

        string baseA = ExtractCanonicalBaseName(a);
        string baseB = ExtractCanonicalBaseName(b);
        if (baseA.Length >= 2 && baseB.Length >= 2 && string.Equals(baseA, baseB, StringComparison.OrdinalIgnoreCase))
            return true;
        if (baseB.Length >= 2 && string.Equals(a, baseB, StringComparison.OrdinalIgnoreCase))
            return true;
        if (baseA.Length >= 2 && string.Equals(b, baseA, StringComparison.OrdinalIgnoreCase))
            return true;

        List<string> aliasesA = ParseAliases(aliasA);
        List<string> aliasesB = ParseAliases(aliasB);

        if (aliasesA.Any(x => string.Equals(x, b, StringComparison.OrdinalIgnoreCase) ||
                              (baseB.Length >= 2 && string.Equals(x, baseB, StringComparison.OrdinalIgnoreCase))))
            return true;

        if (aliasesB.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase) ||
                              (baseA.Length >= 2 && string.Equals(x, baseA, StringComparison.OrdinalIgnoreCase))))
            return true;

        return false;
    }

    public static string PickPreferredCanonicalName(string nameA, string nameB)
    {
        string a = (nameA ?? string.Empty).Trim();
        string b = (nameB ?? string.Empty).Trim();
        if (a.Length == 0) return b;
        if (b.Length == 0) return a;

        string baseA = ExtractCanonicalBaseName(a);
        string baseB = ExtractCanonicalBaseName(b);
        bool aIsPure = string.Equals(a, baseA, StringComparison.OrdinalIgnoreCase);
        bool bIsPure = string.Equals(b, baseB, StringComparison.OrdinalIgnoreCase);

        if (aIsPure && !bIsPure) return a;
        if (bIsPure && !aIsPure) return b;
        return a.Length <= b.Length ? a : b;
    }
}

/// <summary>Registry isolating AI lore sessions strictly by <see cref="Book.Id"/>.</summary>
public sealed class AiLoreSessionStore
{
    private readonly Dictionary<Guid, AiBookLoreSession> sessions = new();

    public AiBookLoreSession GetOrCreate(Guid bookId)
    {
        if (!sessions.TryGetValue(bookId, out AiBookLoreSession? session))
        {
            session = new AiBookLoreSession(bookId);
            sessions[bookId] = session;
        }
        return session;
    }

    public AiBookLoreSession? TryGet(Guid bookId) =>
        sessions.TryGetValue(bookId, out AiBookLoreSession? session) ? session : null;

    public int PendingCount(Guid? bookId) =>
        bookId is { } id && sessions.TryGetValue(id, out AiBookLoreSession? session) ? session.PendingCount : 0;

    public void CancelBookJob(Guid bookId)
    {
        if (sessions.TryGetValue(bookId, out AiBookLoreSession? session))
            session.CancelActiveJob();
    }

    public void CancelAllJobs()
    {
        foreach (AiBookLoreSession session in sessions.Values)
            session.CancelActiveJob();
    }

    public void RemoveBook(Guid bookId)
    {
        if (sessions.TryGetValue(bookId, out AiBookLoreSession? session))
        {
            session.CancelActiveJob();
            sessions.Remove(bookId);
        }
    }
}

/// <summary>
/// Step-by-step chapter-range batch extraction controller with deterministic Pause / Resume / Cancel.
/// </summary>
public sealed class AiBatchExtractionJob
{
    private readonly object sync = new();
    private CancellationTokenSource? cts;
    private TaskCompletionSource<bool>? pauseGate;
    private volatile bool isPaused;
    private volatile bool isRunning;

    public bool IsRunning => isRunning;
    public bool IsPaused => isPaused;

    public event Action<AiBatchProgress>? ProgressChanged;

    public void Pause()
    {
        lock (sync)
        {
            if (!isRunning || isPaused) return;
            isPaused = true;
            pauseGate ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void Resume()
    {
        TaskCompletionSource<bool>? gateToRelease = null;
        lock (sync)
        {
            if (!isPaused) return;
            isPaused = false;
            gateToRelease = pauseGate;
            pauseGate = null;
        }
        gateToRelease?.TrySetResult(true);
    }

    public void Cancel()
    {
        CancellationTokenSource? localCts;
        TaskCompletionSource<bool>? gateToRelease;
        lock (sync)
        {
            isPaused = false;
            localCts = cts;
            gateToRelease = pauseGate;
            pauseGate = null;
        }
        try { localCts?.Cancel(); } catch { }
        gateToRelease?.TrySetCanceled();
    }

    public async Task<AiBatchProgress> RunAsync(
        OllamaClient client,
        AiSettings settings,
        Book book,
        AiBookLoreSession session,
        IReadOnlyList<Entry> chapters,
        Action<AiBatchProgress>? onProgress = null)
    {
        if (chapters == null || chapters.Count == 0)
        {
            var empty = new AiBatchProgress(0, 0, "", 0, 0, false, true, false, AiErrorKind.None, Localization.T("AiRev.NoChapters"));
            Report(empty, onProgress);
            return empty;
        }

        // Verify all target chapters belong strictly to this book.
        var validChapters = chapters
            .Where(ch => ch.Kind == "章节" && book.Entries.Any(e => e.Id == ch.Id))
            .ToList();

        if (validChapters.Count == 0)
        {
            var empty = new AiBatchProgress(0, 0, "", 0, 0, false, true, false, AiErrorKind.None, Localization.T("AiRev.NoChapters"));
            Report(empty, onProgress);
            return empty;
        }

        var localCts = new CancellationTokenSource();
        lock (sync)
        {
            cts = localCts;
            isRunning = true;
            isPaused = false;
            pauseGate = null;
        }

        int total = validChapters.Count;
        int completed = 0;
        int addedTotal = 0;
        int failedChapters = 0;

        try
        {
            for (int i = 0; i < total; i++)
            {
                await WaitIfPausedAsync(completed, total, addedTotal, failedChapters, localCts.Token, onProgress)
                    .ConfigureAwait(false);
                localCts.Token.ThrowIfCancellationRequested();

                Entry chapter = validChapters[i];
                Report(new AiBatchProgress(
                    completed, total, chapter.Title, addedTotal, failedChapters,
                    IsPaused: false, IsCompleted: false, IsCanceled: false,
                    Message: Localization.T("AiRev.Prog.Running", i + 1, total, chapter.Title, addedTotal)),
                    onProgress);

                AiChapterExtractionResult result = await AiLoreExtractor
                    .ExtractChapterAsync(client, settings, book, chapter, localCts.Token, session.Suggestions)
                    .ConfigureAwait(false);

                if (result.Success)
                {
                    addedTotal += session.AddSuggestions(result.Suggestions);
                }
                else
                {
                    // Fatal transport / model errors abort the batch cleanly with a readable message.
                    if (result.ErrorKind is AiErrorKind.ConnectionRefused or AiErrorKind.InvalidEndpoint or AiErrorKind.ModelNotFound)
                    {
                        var fatal = new AiBatchProgress(
                            completed, total, chapter.Title, addedTotal, failedChapters + 1,
                            IsPaused: false, IsCompleted: true, IsCanceled: false,
                            FatalErrorKind: result.ErrorKind,
                            Message: Localization.T("AiRev.Prog.Failed", result.WarningOrError ?? ""));
                        Report(fatal, onProgress);
                        return fatal;
                    }

                    // Malformed/truncated JSON or single-chapter timeout: record warning and continue.
                    failedChapters++;
                }

                completed++;

                // Check pause right after a chapter completes so Pause takes effect before the next chapter.
                if (i + 1 < total)
                {
                    await WaitIfPausedAsync(completed, total, addedTotal, failedChapters, localCts.Token, onProgress)
                        .ConfigureAwait(false);
                }
            }

            string doneMsg = failedChapters > 0
                ? Localization.T("AiRev.Prog.DoneWithWarn", completed, addedTotal, failedChapters)
                : Localization.T("AiRev.Prog.Done", completed, addedTotal);

            var finalProgress = new AiBatchProgress(
                completed, total, "", addedTotal, failedChapters,
                IsPaused: false, IsCompleted: true, IsCanceled: false,
                Message: doneMsg);
            Report(finalProgress, onProgress);
            return finalProgress;
        }
        catch (OperationCanceledException)
        {
            var canceled = new AiBatchProgress(
                completed, total, "", addedTotal, failedChapters,
                IsPaused: false, IsCompleted: true, IsCanceled: true,
                FatalErrorKind: AiErrorKind.Canceled,
                Message: Localization.T("AiRev.Prog.Canceled", addedTotal));
            Report(canceled, onProgress);
            return canceled;
        }
        finally
        {
            lock (sync)
            {
                isRunning = false;
                isPaused = false;
                pauseGate = null;
                if (ReferenceEquals(cts, localCts))
                    cts = null;
            }
            localCts.Dispose();
        }
    }

    private async Task WaitIfPausedAsync(
        int completed,
        int total,
        int addedTotal,
        int failedChapters,
        CancellationToken ct,
        Action<AiBatchProgress>? onProgress)
    {
        Task<bool>? waitTask = null;
        lock (sync)
        {
            if (isPaused)
            {
                pauseGate ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                waitTask = pauseGate.Task;
            }
        }

        if (waitTask == null) return;

        Report(new AiBatchProgress(
            completed, total, "", addedTotal, failedChapters,
            IsPaused: true, IsCompleted: false, IsCanceled: false,
            Message: Localization.T("AiRev.Prog.Paused", completed, total, addedTotal)),
            onProgress);

        await waitTask.WaitAsync(ct).ConfigureAwait(false);
    }

    private void Report(AiBatchProgress progress, Action<AiBatchProgress>? onProgress)
    {
        onProgress?.Invoke(progress);
        ProgressChanged?.Invoke(progress);
    }
}

/// <summary>
/// Pure C# structured lore extractor, JSON Schema parser, chapter segmenter, and discussion preset builder.
/// Strictly isolated per <see cref="Book"/> and never modifies <see cref="Book.Entries"/>.
/// </summary>
public static class AiLoreExtractor
{
    private static readonly Regex ThinkBlockRegex = new(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Flat, lightweight-model-friendly JSON Schema passed to Ollama /api/chat "format".
    /// </summary>
    public const string ExtractionJsonSchema = """
        {
          "type": "object",
          "properties": {
            "new_characters": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "alias": { "type": "string" },
                  "faction": { "type": "string" },
                  "tags": { "type": "array", "items": { "type": "string" } },
                  "summary": { "type": "string" },
                  "appearance": { "type": "string" },
                  "personality": { "type": "string" },
                  "history": { "type": "string" },
                  "excerpt": { "type": "string" }
                },
                "required": ["name", "summary", "excerpt"]
              }
            },
            "character_updates": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "alias": { "type": "string" },
                  "faction": { "type": "string" },
                  "tags": { "type": "array", "items": { "type": "string" } },
                  "summary_add": { "type": "string" },
                  "appearance_add": { "type": "string" },
                  "personality_add": { "type": "string" },
                  "history_add": { "type": "string" },
                  "excerpt": { "type": "string" }
                },
                "required": ["name", "excerpt"]
              }
            },
            "new_relations": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "source_name": { "type": "string" },
                  "target_name": { "type": "string" },
                  "relation_name": { "type": "string" },
                  "category": { "type": "string", "enum": ["Neutral", "Friendly", "Faction", "Hostile"] },
                  "strength": { "type": "string", "enum": ["Light", "Medium", "Deep"] },
                  "note": { "type": "string" },
                  "excerpt": { "type": "string" }
                },
                "required": ["source_name", "target_name", "relation_name", "category", "strength", "excerpt"]
              }
            },
            "codex_entries": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "title": { "type": "string" },
                  "folder_key": { "type": "string", "enum": ["factions", "world", "places", "ideas"] },
                  "content": { "type": "string" },
                  "excerpt": { "type": "string" }
                },
                "required": ["title", "folder_key", "content", "excerpt"]
              }
            }
          },
          "required": ["new_characters", "character_updates", "new_relations", "codex_entries"]
        }
        """;

    public static int MaxSegmentCharsForTier(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => 2200,
        AiHardwareTier.Enhanced => 11000,
        _ => 5000
    };

    /// <summary>
    /// Strips Qwen3 &lt;think&gt;...&lt;/think&gt; reasoning tags and Markdown code fences if a model emits them around JSON.
    /// </summary>
    public static string UnwrapJsonText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string text = ThinkBlockRegex.Replace(raw, "").Trim();

        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            int firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0)
            {
                text = text[(firstNewline + 1)..];
                int closingFence = text.LastIndexOf("```", StringComparison.Ordinal);
                if (closingFence >= 0)
                    text = text[..closingFence];
                text = text.Trim();
            }
        }

        // If prose precedes or follows the JSON object, extract from first '{' to last '}' only if both exist.
        if (!text.StartsWith('{') && !text.StartsWith('['))
        {
            int firstBrace = text.IndexOf('{');
            int lastBrace = text.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
                text = text[firstBrace..(lastBrace + 1)].Trim();
        }

        return text;
    }

    /// <summary>Splits an oversized chapter on paragraph boundaries so lightweight models never overflow num_ctx.</summary>
    public static List<string> SplitChapterIntoSegments(string? chapterText, AiHardwareTier tier)
    {
        string trimmed = (chapterText ?? "").Trim();
        if (trimmed.Length == 0) return new List<string>();

        int maxChars = Math.Max(400, MaxSegmentCharsForTier(tier));
        if (trimmed.Length <= maxChars)
            return new List<string> { trimmed };

        var segments = new List<string>();
        string[] paragraphs = trimmed.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var current = new StringBuilder();

        foreach (string para in paragraphs)
        {
            if (para.Length > maxChars)
            {
                if (current.Length > 0)
                {
                    segments.Add(current.ToString().Trim());
                    current.Clear();
                }
                for (int pos = 0; pos < para.Length; pos += maxChars)
                {
                    int len = Math.Min(maxChars, para.Length - pos);
                    segments.Add(para.Substring(pos, len));
                }
                continue;
            }

            if (current.Length > 0 && current.Length + para.Length + 1 > maxChars)
            {
                segments.Add(current.ToString().Trim());
                current.Clear();
            }

            if (current.Length > 0) current.Append('\n');
            current.Append(para);
        }

        if (current.Length > 0)
            segments.Add(current.ToString().Trim());

        return segments;
    }

    /// <summary>Builds per-book isolated extraction messages for one chapter segment.</summary>
    public static List<AiChatMessage> BuildExtractionMessages(
        Book book,
        Entry chapter,
        string segmentText,
        int segmentIndex,
        int totalSegments,
        AiHardwareTier tier,
        IReadOnlyList<AiLoreSuggestion>? pendingSuggestions = null)
    {
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.LoreExtract);
        var sys = new StringBuilder();
        sys.AppendLine(skill.SystemPrompt);

        sys.Append("\n【当前作品】《").Append(book.Title).Append('》');

        List<KbCard> existingChars = CharacterModel.Characters(book);
        var knownNames = new List<(string Name, string Alias)>();
        foreach (KbCard card in existingChars)
        {
            string alias = CharacterModel.ReadText(card, CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias)).Trim();
            knownNames.Add((card.Title.Trim(), alias));
        }
        if (pendingSuggestions != null)
        {
            foreach (AiLoreSuggestion s in pendingSuggestions)
            {
                if (s.Status != AiSuggestionStatus.Pending) continue;
                if (s.Kind is not (AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)) continue;
                if (string.IsNullOrWhiteSpace(s.CharacterName)) continue;
                bool exists = knownNames.Any(k => AiLoreEntityResolver.AreSameCharacter(k.Name, k.Alias, s.CharacterName, s.Alias));
                if (!exists)
                    knownNames.Add((s.CharacterName.Trim(), (s.Alias ?? "").Trim()));
            }
        }

        if (knownNames.Count > 0)
        {
            int charListBudget = tier == AiHardwareTier.Light ? 500 : 1200;
            var charSb = new StringBuilder("\n【本书已有角色】");
            foreach ((string name, string alias) in knownNames)
            {
                string entry = alias.Length > 0 ? $"{name}（别名：{alias}）" : name;
                if (charSb.Length + entry.Length + 2 > charListBudget) break;
                if (charSb.Length > 10) charSb.Append("、");
                charSb.Append(entry);
            }
            sys.Append(charSb);
        }

        var user = new StringBuilder();
        user.Append("请梳理章节《").Append(chapter.Title).Append('》');
        if (totalSegments > 1)
            user.Append($"（第 {segmentIndex + 1}/{totalSegments} 段）");
        user.AppendLine("的正文并输出 JSON：");
        user.AppendLine();
        user.Append(segmentText);

        return new List<AiChatMessage>
        {
            new("system", sys.ToString()),
            new("user", user.ToString())
        };
    }

    /// <summary>Extracts structured suggestions from a single chapter (auto-segmenting long chapters by hardware tier).</summary>
    public static async Task<AiChapterExtractionResult> ExtractChapterAsync(
        OllamaClient client,
        AiSettings settings,
        Book book,
        Entry chapter,
        CancellationToken ct = default,
        IReadOnlyList<AiLoreSuggestion>? pendingSuggestions = null)
    {
        if (book == null) throw new ArgumentNullException(nameof(book));
        if (chapter == null || chapter.Kind != "章节" || book.Entries.All(e => e.Id != chapter.Id))
            return new AiChapterExtractionResult(false, Array.Empty<AiLoreSuggestion>(), AiErrorKind.InvalidResponse, Localization.T("AiRev.NoCurrentChapter"));

        List<string> segments = SplitChapterIntoSegments(chapter.Text, settings.Tier);
        if (segments.Count == 0)
            return new AiChapterExtractionResult(true, Array.Empty<AiLoreSuggestion>(), AiErrorKind.None, null);

        AiTierPreset preset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.LoreExtract);
        var collected = new List<AiLoreSuggestion>();
        string? lastWarning = null;
        int parsedSegments = 0;

        for (int i = 0; i < segments.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            string segmentText = segments[i];
            List<AiChatMessage> messages = BuildExtractionMessages(book, chapter, segmentText, i, segments.Count, settings.Tier, pendingSuggestions);
            var req = new AiChatRequest
            {
                Endpoint = settings.Endpoint,
                AllowLanEndpoint = settings.AllowLanEndpoint,
                Model = settings.Model,
                Messages = messages,
                Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature),
                NumCtx = preset.OllamaNumCtx
            };

            AiStructuredRetryResult chatResult = await client
                .GenerateStructuredWithRetryAsync(
                    req,
                    ExtractionJsonSchema,
                    json => ValidateExtractionOutput(json, chapter.Text ?? segmentText),
                    skill.ValidatorRetryHints,
                    maxRetries: 1,
                    ct)
                .ConfigureAwait(false);

            if (!chatResult.Success)
            {
                if (chatResult.ErrorKind is AiErrorKind.ConnectionRefused or AiErrorKind.InvalidEndpoint or AiErrorKind.ModelNotFound or AiErrorKind.Timeout)
                {
                    return new AiChapterExtractionResult(false, collected, chatResult.ErrorKind, chatResult.ErrorMessage);
                }

                lastWarning = string.IsNullOrWhiteSpace(chatResult.ErrorMessage)
                    ? Localization.T("AiRev.Parse.InvalidJson")
                    : chatResult.ErrorMessage;
                continue;
            }

            if (TryParseExtractionJson(chatResult.Content, book, chapter, out List<AiLoreSuggestion> segItems, out string? parseWarn))
            {
                parsedSegments++;
                MergeDeduplicated(collected, segItems);
            }
            else
            {
                lastWarning = parseWarn ?? Localization.T("AiRev.Parse.InvalidJson");
            }
        }

        if (parsedSegments == 0 && lastWarning != null)
            return new AiChapterExtractionResult(false, Array.Empty<AiLoreSuggestion>(), AiErrorKind.InvalidResponse, lastWarning);

        return new AiChapterExtractionResult(true, collected, AiErrorKind.None, lastWarning);
    }

    /// <summary>
    /// Validates structured extraction JSON and verifies every non-empty item excerpt matches verbatim in <paramref name="chapterText"/>.
    /// </summary>
    public static AiStructuredValidationResult ValidateExtractionOutput(string? rawContent, string chapterText)
    {
        string unwrapped = UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(unwrapped))
            return AiStructuredValidationResult.Fail("输出为空，缺少合法 JSON 对象。");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(unwrapped);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return AiStructuredValidationResult.Fail("根节点必须是 JSON 对象。");

            JsonElement root = doc.RootElement;
            string[] arrays = { "new_characters", "character_updates", "new_relations", "codex_entries" };
            var mismatched = new List<string>();

            foreach (string arrName in arrays)
            {
                if (!TryGetArray(root, arrName, out JsonElement arr))
                    return AiStructuredValidationResult.Fail($"缺少必填数组 '{arrName}'。");

                foreach (JsonElement item in arr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string excerpt = ReadString(item, "excerpt");
                    if (string.IsNullOrWhiteSpace(excerpt))
                    {
                        mismatched.Add($"{arrName} 存在空 excerpt");
                        continue;
                    }
                    if (!string.IsNullOrEmpty(chapterText) &&
                        chapterText.IndexOf(excerpt, StringComparison.Ordinal) < 0)
                    {
                        string preview = excerpt.Length > 24 ? excerpt[..24] + "…" : excerpt;
                        mismatched.Add($"'{preview}'");
                    }
                }
            }

            if (mismatched.Count > 0)
            {
                return AiStructuredValidationResult.Fail(
                    "以下 excerpt 未在当前章节原文中逐字匹配：" + string.Join("、", mismatched.Take(3)) +
                    "。请从原文逐字连续截取或删除无依据条目。");
            }

            return AiStructuredValidationResult.Ok;
        }
        catch (JsonException ex)
        {
            return AiStructuredValidationResult.Fail($"JSON 解析失败：{ex.Message}");
        }
    }

    /// <summary>
    /// Fault-tolerant JSON parser for chapter extraction output. Never throws on malformed or truncated JSON.
    /// Automatically reclassifies existing characters placed in new_characters to CharacterUpdate (and vice versa),
    /// normalizes enums (English + Chinese), and locates chapter provenance offsets via <see cref="ManuscriptText.LocateExcerpt"/>.
    /// </summary>
    public static bool TryParseExtractionJson(
        string? rawContent,
        Book book,
        Entry chapter,
        out List<AiLoreSuggestion> suggestions,
        out string? errorOrWarning)
    {
        suggestions = new List<AiLoreSuggestion>();
        errorOrWarning = null;

        string unwrapped = UnwrapJsonText(rawContent);
        if (string.IsNullOrWhiteSpace(unwrapped))
        {
            errorOrWarning = Localization.T("AiRev.Parse.InvalidJson");
            return false;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(unwrapped);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                errorOrWarning = Localization.T("AiRev.Parse.InvalidJson");
                return false;
            }

            JsonElement root = doc.RootElement;
            List<KbCard> existingChars = CharacterModel.Characters(book);

            // 1. new_characters (filter generic names, strip honorifics into alias, reclassify if already in book)
            if (TryGetArray(root, "new_characters", out JsonElement newCharsEl))
            {
                foreach (JsonElement item in newCharsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string rawName = ReadString(item, "name");
                    if (AiLoreEntityResolver.IsGenericNonCharacterName(rawName)) continue;

                    string alias = ReadString(item, "alias");
                    string canonical = AiLoreEntityResolver.ExtractCanonicalBaseName(rawName);
                    if (canonical.Length >= 2 && !string.Equals(canonical, rawName, StringComparison.OrdinalIgnoreCase))
                        alias = AppendUniqueCsv(alias, rawName);
                    else
                        canonical = rawName;

                    KbCard? existing = FindCharacterByNameOrAlias(book, existingChars, canonical)
                                       ?? FindCharacterByNameOrAlias(book, existingChars, rawName);
                    if (existing != null && !string.Equals(existing.Title, canonical, StringComparison.OrdinalIgnoreCase))
                        alias = AppendUniqueCsv(alias, canonical);

                    var suggestion = BuildCharacterSuggestion(
                        book,
                        chapter,
                        existing != null ? AiSuggestionKind.CharacterUpdate : AiSuggestionKind.NewCharacter,
                        existing?.Title ?? canonical,
                        alias,
                        ReadString(item, "faction"),
                        ReadStringArray(item, "tags"),
                        ReadString(item, "summary"),
                        ReadString(item, "appearance"),
                        ReadString(item, "personality"),
                        ReadString(item, "history"),
                        ReadString(item, "excerpt"));
                    MergeDeduplicated(suggestions, new[] { suggestion });
                }
            }

            // 2. character_updates (filter generic names, strip honorifics, reclassify if not yet in book)
            if (TryGetArray(root, "character_updates", out JsonElement updatesEl))
            {
                foreach (JsonElement item in updatesEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string rawName = ReadString(item, "name");
                    if (AiLoreEntityResolver.IsGenericNonCharacterName(rawName)) continue;

                    string alias = ReadString(item, "alias");
                    string faction = ReadString(item, "faction");
                    List<string> tags = ReadStringArray(item, "tags");
                    string summary = ReadFirstNonEmpty(item, "summary_add", "summary");
                    string appearance = ReadFirstNonEmpty(item, "appearance_add", "appearance");
                    string personality = ReadFirstNonEmpty(item, "personality_add", "personality");
                    string history = ReadFirstNonEmpty(item, "history_add", "history");

                    // Skip completely empty update entries
                    if (alias.Length == 0 && faction.Length == 0 && tags.Count == 0 &&
                        summary.Length == 0 && appearance.Length == 0 && personality.Length == 0 && history.Length == 0)
                        continue;

                    string canonical = AiLoreEntityResolver.ExtractCanonicalBaseName(rawName);
                    if (canonical.Length >= 2 && !string.Equals(canonical, rawName, StringComparison.OrdinalIgnoreCase))
                        alias = AppendUniqueCsv(alias, rawName);
                    else
                        canonical = rawName;

                    KbCard? existing = FindCharacterByNameOrAlias(book, existingChars, canonical)
                                       ?? FindCharacterByNameOrAlias(book, existingChars, rawName);
                    if (existing != null && !string.Equals(existing.Title, canonical, StringComparison.OrdinalIgnoreCase))
                        alias = AppendUniqueCsv(alias, canonical);

                    var suggestion = BuildCharacterSuggestion(
                        book,
                        chapter,
                        existing != null ? AiSuggestionKind.CharacterUpdate : AiSuggestionKind.NewCharacter,
                        existing?.Title ?? canonical,
                        alias, faction, tags, summary, appearance, personality, history,
                        ReadString(item, "excerpt"));
                    MergeDeduplicated(suggestions, new[] { suggestion });
                }
            }

            // 3. new_relations
            if (TryGetArray(root, "new_relations", out JsonElement relsEl))
            {
                foreach (JsonElement item in relsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string sourceName = ReadString(item, "source_name");
                    string targetName = ReadString(item, "target_name");
                    string relName = ReadString(item, "relation_name");
                    if (AiLoreEntityResolver.IsGenericNonCharacterName(sourceName) ||
                        AiLoreEntityResolver.IsGenericNonCharacterName(targetName) ||
                        relName.Length == 0) continue;
                    if (relName.Length > 40) relName = relName[..40];

                    // Resolve canonical character titles if they already exist in book or current segment
                    string resolvedSource = ResolveRelationEndpointName(book, existingChars, suggestions, sourceName);
                    string resolvedTarget = ResolveRelationEndpointName(book, existingChars, suggestions, targetName);
                    if (string.Equals(resolvedSource, resolvedTarget, StringComparison.OrdinalIgnoreCase)) continue;

                    (string excerpt, int? startOffset, int? length) = ResolveProvenance(chapter, ReadString(item, "excerpt"));
                    var suggestion = new AiLoreSuggestion
                    {
                        BookId = book.Id,
                        Kind = AiSuggestionKind.NewRelation,
                        ChapterId = chapter.Id,
                        ChapterTitle = chapter.Title,
                        Excerpt = excerpt,
                        StartOffset = startOffset,
                        Length = length,
                        SourceName = resolvedSource,
                        TargetName = resolvedTarget,
                        RelationName = relName,
                        RelationCategory = ParseRelationCategory(ReadString(item, "category")),
                        RelationStrength = ParseRelationStrength(ReadString(item, "strength")),
                        RelationNote = ReadString(item, "note")
                    };
                    MergeDeduplicated(suggestions, new[] { suggestion });
                }
            }

            // 4. codex_entries
            if (TryGetArray(root, "codex_entries", out JsonElement codexEl))
            {
                foreach (JsonElement item in codexEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string title = ReadString(item, "title");
                    string content = ReadString(item, "content");
                    if (title.Length == 0 || content.Length == 0) continue;

                    (string excerpt, int? startOffset, int? length) = ResolveProvenance(chapter, ReadString(item, "excerpt"));
                    var suggestion = new AiLoreSuggestion
                    {
                        BookId = book.Id,
                        Kind = AiSuggestionKind.CodexEntry,
                        ChapterId = chapter.Id,
                        ChapterTitle = chapter.Title,
                        Excerpt = excerpt,
                        StartOffset = startOffset,
                        Length = length,
                        CodexTitle = title,
                        RecommendedFolderKey = AiLoreSuggestion.NormalizeFolderKey(ReadString(item, "folder_key")),
                        CodexContent = content
                    };
                    MergeDeduplicated(suggestions, new[] { suggestion });
                }
            }

            return true;
        }
        catch (JsonException)
        {
            errorOrWarning = Localization.T("AiRev.Parse.InvalidJson");
            return false;
        }
    }

    /// <summary>Returns recommended context checkboxes for a creative discussion preset.</summary>
    public static AiContextOptions RecommendedContextForPreset(AiDiscussionPreset preset) => preset switch
    {
        AiDiscussionPreset.PlotForecast => new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: true, IncludeCodex: false),
        AiDiscussionPreset.CharacterCheck => new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: true, IncludeCodex: false),
        AiDiscussionPreset.Foreshadowing => new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: false, IncludeCodex: true),
        AiDiscussionPreset.NamingHelper => new AiContextOptions(IncludeCurrentChapter: false, IncludeCharacters: true, IncludeCodex: true),
        _ => new AiContextOptions(IncludeCurrentChapter: true, IncludeCharacters: false, IncludeCodex: false)
    };

    /// <summary>Builds a ready-to-send localized prompt for one of the 4 creative discussion presets.</summary>
    public static string BuildDiscussionPresetPrompt(
        AiDiscussionPreset preset,
        Book? book,
        Entry? currentChapter,
        string? userTopic = null)
    {
        string key = preset switch
        {
            AiDiscussionPreset.PlotForecast => "Ai.Preset.PlotPrompt",
            AiDiscussionPreset.CharacterCheck => "Ai.Preset.PersonaPrompt",
            AiDiscussionPreset.Foreshadowing => "Ai.Preset.ForeshadowPrompt",
            AiDiscussionPreset.NamingHelper => "Ai.Preset.NamingPrompt",
            _ => "Ai.Preset.PlotPrompt"
        };

        string basePrompt = Localization.T(key);
        var sb = new StringBuilder(basePrompt);

        if (book != null && currentChapter != null && currentChapter.Kind == "章节" &&
            book.Entries.Any(e => e.Id == currentChapter.Id) &&
            preset != AiDiscussionPreset.NamingHelper)
        {
            sb.Append($" 《{currentChapter.Title}》");
        }

        string trimmedTopic = (userTopic ?? "").Trim();
        if (trimmedTopic.Length > 0 && !trimmedTopic.StartsWith(basePrompt, StringComparison.Ordinal))
        {
            sb.Append('\n').Append(trimmedTopic);
        }

        return sb.ToString();
    }

    internal static KbCard? FindCharacterByNameOrAlias(Book book, IReadOnlyList<KbCard> characters, string? name)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return null;

        KbCard? byTitle = characters.FirstOrDefault(c =>
            string.Equals(c.Title.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
        if (byTitle != null) return byTitle;

        foreach (KbCard card in characters)
        {
            KbField? aliasField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias);
            string aliasRaw = aliasField != null ? CharacterModel.ReadText(card, aliasField) : "";
            if (!string.IsNullOrWhiteSpace(aliasRaw))
            {
                foreach (string part in AiLoreEntityResolver.ParseAliases(aliasRaw))
                {
                    if (string.Equals(part, trimmed, StringComparison.OrdinalIgnoreCase))
                        return card;
                }
            }
        }

        foreach (KbCard card in characters)
        {
            KbField? aliasField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Alias);
            string aliasRaw = aliasField != null ? CharacterModel.ReadText(card, aliasField) : "";
            if (AiLoreEntityResolver.AreSameCharacter(card.Title, aliasRaw, trimmed, ""))
                return card;
        }
        return null;
    }

    private static string ResolveRelationEndpointName(
        Book book,
        IReadOnlyList<KbCard> existingChars,
        IReadOnlyList<AiLoreSuggestion> segmentSuggestions,
        string rawName)
    {
        KbCard? existing = FindCharacterByNameOrAlias(book, existingChars, rawName);
        if (existing != null) return existing.Title;

        foreach (AiLoreSuggestion s in segmentSuggestions)
        {
            if (s.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate &&
                AiLoreEntityResolver.AreSameCharacter(s.CharacterName, s.Alias, rawName, ""))
            {
                return s.CharacterName;
            }
        }

        string canonical = AiLoreEntityResolver.ExtractCanonicalBaseName(rawName);
        return canonical.Length >= 2 ? canonical : rawName;
    }

    private static AiLoreSuggestion BuildCharacterSuggestion(
        Book book,
        Entry chapter,
        AiSuggestionKind kind,
        string name,
        string alias,
        string faction,
        List<string> tags,
        string summary,
        string appearance,
        string personality,
        string history,
        string rawExcerpt)
    {
        (string excerpt, int? startOffset, int? length) = ResolveProvenance(chapter, rawExcerpt);
        return new AiLoreSuggestion
        {
            BookId = book.Id,
            Kind = kind,
            ChapterId = chapter.Id,
            ChapterTitle = chapter.Title,
            Excerpt = excerpt,
            StartOffset = startOffset,
            Length = length,
            CharacterName = name,
            Alias = alias,
            Faction = faction,
            Tags = tags,
            Summary = summary,
            Appearance = appearance,
            Personality = personality,
            History = history
        };
    }

    private static (string Excerpt, int? StartOffset, int? Length) ResolveProvenance(Entry chapter, string? rawExcerpt)
    {
        string body = chapter.Text ?? "";
        string excerpt = (rawExcerpt ?? "").Trim();
        if (excerpt.Length == 0)
        {
            string fallback = body.Trim().Replace("\r\n", " ").Replace('\n', ' ');
            excerpt = fallback.Length > 60 ? fallback[..60] + "…" : fallback;
            if (excerpt.Length == 0) excerpt = chapter.Title;
            return (excerpt, null, null);
        }

        if (body.Length > 0)
        {
            (int start, int len) = ManuscriptText.LocateExcerpt(body, excerpt, null, null);
            if (len > 0)
                return (excerpt, start, len);
        }

        return (excerpt, null, null);
    }

    private static void MergeDeduplicated(List<AiLoreSuggestion> target, IEnumerable<AiLoreSuggestion> incoming)
    {
        foreach (AiLoreSuggestion item in incoming)
        {
            AiLoreSuggestion? dup = target.FirstOrDefault(existing =>
            {
                if (item.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate &&
                    existing.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)
                {
                    return AiLoreEntityResolver.AreSameCharacter(
                        existing.CharacterName, existing.Alias,
                        item.CharacterName, item.Alias);
                }
                if (existing.Kind != item.Kind) return false;
                return item.Kind switch
                {
                    AiSuggestionKind.NewRelation =>
                        string.Equals(existing.SourceName, item.SourceName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.TargetName, item.TargetName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.RelationName, item.RelationName, StringComparison.OrdinalIgnoreCase),
                    AiSuggestionKind.CodexEntry =>
                        string.Equals(existing.CodexTitle, item.CodexTitle, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.RecommendedFolderKey, item.RecommendedFolderKey, StringComparison.OrdinalIgnoreCase),
                    _ => false
                };
            });

            if (dup == null)
            {
                target.Add(item);
                continue;
            }

            if (item.Kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)
            {
                MergeCharacterSuggestion(dup, item);
            }
            else if (item.Kind == AiSuggestionKind.NewRelation)
            {
                dup.RelationNote = AppendUniqueLine(dup.RelationNote, item.RelationNote);
            }
            else if (item.Kind == AiSuggestionKind.CodexEntry)
            {
                dup.CodexContent = AppendUniqueLine(dup.CodexContent, item.CodexContent);
            }
        }
    }

    internal static void MergeCharacterSuggestion(AiLoreSuggestion target, AiLoreSuggestion incoming)
    {
        if (target.Kind == AiSuggestionKind.CharacterUpdate && incoming.Kind == AiSuggestionKind.NewCharacter)
            target.Kind = AiSuggestionKind.NewCharacter;

        if (!string.Equals(target.CharacterName, incoming.CharacterName, StringComparison.OrdinalIgnoreCase))
        {
            string preferred = target.Kind == AiSuggestionKind.CharacterUpdate
                ? target.CharacterName
                : AiLoreEntityResolver.PickPreferredCanonicalName(target.CharacterName, incoming.CharacterName);
            string other = string.Equals(preferred, target.CharacterName, StringComparison.OrdinalIgnoreCase)
                ? incoming.CharacterName
                : target.CharacterName;
            target.CharacterName = preferred;
            target.Alias = AppendUniqueCsv(target.Alias, other);
        }

        target.Alias = AppendUniqueCsv(target.Alias, incoming.Alias);
        if (string.IsNullOrWhiteSpace(target.Faction) && !string.IsNullOrWhiteSpace(incoming.Faction))
            target.Faction = incoming.Faction;
        foreach (string tag in incoming.Tags)
        {
            if (!target.Tags.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
                target.Tags.Add(tag);
        }
        target.Summary = AppendUniqueLine(target.Summary, incoming.Summary);
        target.Appearance = AppendUniqueLine(target.Appearance, incoming.Appearance);
        target.Personality = AppendUniqueLine(target.Personality, incoming.Personality);
        target.History = AppendUniqueLine(target.History, incoming.History);
    }

    internal static string AppendUniqueCsv(string existing, string addition)
    {
        string a = (existing ?? "").Trim();
        string b = (addition ?? "").Trim();
        if (b.Length == 0) return a;
        var merged = AiLoreEntityResolver.ParseAliases(a);
        foreach (string part in AiLoreEntityResolver.ParseAliases(b))
        {
            if (!merged.Any(x => string.Equals(x, part, StringComparison.OrdinalIgnoreCase)))
                merged.Add(part);
        }
        return string.Join("、", merged);
    }

    internal static string AppendUniqueLine(string existing, string addition)
    {
        string a = (existing ?? "").Trim();
        string b = (addition ?? "").Trim();
        if (b.Length == 0) return a;
        if (a.Length == 0) return b;
        if (a.Contains(b, StringComparison.OrdinalIgnoreCase)) return a;
        return a + "\n" + b;
    }

    private static bool TryGetArray(JsonElement root, string name, out JsonElement array)
    {
        if (root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.Array)
        {
            array = el;
            return true;
        }
        array = default;
        return false;
    }

    private static string ReadString(JsonElement obj, string prop)
    {
        if (obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String)
            return (el.GetString() ?? "").Trim();
        return "";
    }

    private static string ReadFirstNonEmpty(JsonElement obj, params string[] props)
    {
        foreach (string p in props)
        {
            string val = ReadString(obj, p);
            if (val.Length > 0) return val;
        }
        return "";
    }

    private static List<string> ReadStringArray(JsonElement obj, string prop)
    {
        var result = new List<string>();
        if (!obj.TryGetProperty(prop, out JsonElement el)) return result;

        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    string s = (item.GetString() ?? "").Trim();
                    if (s.Length > 0 && !result.Any(r => string.Equals(r, s, StringComparison.OrdinalIgnoreCase)))
                        result.Add(s);
                }
            }
        }
        else if (el.ValueKind == JsonValueKind.String)
        {
            result.AddRange(CharacterModel.ParseTags(el.GetString()));
        }
        return result;
    }

    public static RelationCategory ParseRelationCategory(string? raw)
    {
        string s = (raw ?? "").Trim().ToLowerInvariant();
        return s switch
        {
            "friendly" or "友好" or "亲友" or "盟友" or "恋爱" or "信任" => RelationCategory.Friendly,
            "faction" or "阵营" or "同门" or "师徒" or "上下级" or "组织" => RelationCategory.Faction,
            "hostile" or "敌对" or "仇敌" or "对手" or "宿敌" => RelationCategory.Hostile,
            _ => RelationCategory.Neutral
        };
    }

    public static RelationStrength ParseRelationStrength(string? raw)
    {
        string s = (raw ?? "").Trim().ToLowerInvariant();
        return s switch
        {
            "light" or "浅" or "弱" or "泛泛" => RelationStrength.Light,
            "deep" or "深" or "强" or "极深" => RelationStrength.Deep,
            _ => RelationStrength.Medium
        };
    }
}

/// <summary>
/// Non-destructive applier &amp; rollback engine for AI lore suggestions.
/// Never overwrites handwritten author lore and never touches <see cref="Book.Entries"/>.
/// </summary>
public static class AiLoreApplier
{
    public static bool ApplySuggestions(
        Book book,
        AiBookLoreSession session,
        IReadOnlyList<AiLoreSuggestion> targets,
        Func<string?>? saveBook,
        out int appliedCount,
        out string? error)
    {
        appliedCount = 0;
        error = null;

        if (book == null || session == null || book.Id != session.BookId)
        {
            error = Localization.T("W.SelectBookFirst");
            return false;
        }

        var pendingTargets = targets
            .Where(t => t.BookId == book.Id && t.Status == AiSuggestionStatus.Pending)
            .ToList();
        if (pendingTargets.Count == 0)
        {
            error = Localization.T("AiRev.Apply.NoneSelected");
            return false;
        }

        // Capture atomic pre-apply snapshot (Knowledge + Memos + CodexFolders only; Entries untouched).
        var undoRecord = new AiApplyUndoRecord
        {
            BookId = book.Id,
            PreviousKnowledge = book.Knowledge?.Clone(),
            PreviousMemos = book.Memos?.Select(m => m.Clone()).ToList(),
            PreviousCodexFolders = book.CodexFolders?.Select(f => f.Clone()).ToList(),
            SuggestionStates = pendingTargets.Select(s => (s.Id, s.Status)).ToList()
        };

        try
        {
            // Apply characters & updates first, then relations, then codex entries so newly created characters
            // are immediately available to relations in the same batch.
            var ordered = pendingTargets
                .OrderBy(s => s.Kind switch
                {
                    AiSuggestionKind.NewCharacter => 0,
                    AiSuggestionKind.CharacterUpdate => 1,
                    AiSuggestionKind.NewRelation => 2,
                    _ => 3
                })
                .ToList();

            foreach (AiLoreSuggestion item in ordered)
            {
                ApplyOne(book, item);
            }

            string? saveError = saveBook?.Invoke();
            if (saveError != null)
            {
                RestoreBookLoreState(book, undoRecord);
                error = saveError;
                return false;
            }

            foreach (AiLoreSuggestion item in pendingTargets)
            {
                item.Status = AiSuggestionStatus.Applied;
                item.IsSelected = false;
            }

            session.UndoStack.Push(undoRecord);
            appliedCount = pendingTargets.Count;
            return true;
        }
        catch (Exception ex)
        {
            RestoreBookLoreState(book, undoRecord);
            error = ex.Message;
            return false;
        }
    }

    public static bool UndoLastApply(
        Book book,
        AiBookLoreSession session,
        Func<string?>? saveBook,
        out int restoredCount,
        out string? error)
    {
        restoredCount = 0;
        error = null;

        if (book == null || session == null || book.Id != session.BookId)
        {
            error = Localization.T("W.SelectBookFirst");
            return false;
        }

        if (session.UndoStack.Count == 0)
        {
            error = Localization.T("AiRev.Undo.Empty");
            return false;
        }

        AiApplyUndoRecord record = session.UndoStack.Peek();
        // Backup current state in case disk save fails during undo.
        KnowledgeBase? beforeUndoKb = book.Knowledge?.Clone();
        List<Memo>? beforeUndoMemos = book.Memos?.Select(m => m.Clone()).ToList();
        List<CodexFolder>? beforeUndoFolders = book.CodexFolders?.Select(f => f.Clone()).ToList();
        NovelMap? beforeUndoMap = book.Map?.Clone();

        try
        {
            RestoreBookLoreState(book, record);
            CleanDanglingMapReferences(book);

            string? saveError = saveBook?.Invoke();
            if (saveError != null)
            {
                book.Knowledge = beforeUndoKb;
                book.Memos = beforeUndoMemos;
                book.CodexFolders = beforeUndoFolders;
                book.Map = beforeUndoMap;
                error = saveError;
                return false;
            }

            session.UndoStack.Pop();
            foreach ((Guid suggestionId, AiSuggestionStatus prevStatus) in record.SuggestionStates)
            {
                AiLoreSuggestion? match = session.Suggestions.FirstOrDefault(s => s.Id == suggestionId);
                if (match != null)
                {
                    match.Status = prevStatus;
                    match.IsSelected = prevStatus == AiSuggestionStatus.Pending;
                    restoredCount++;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            book.Knowledge = beforeUndoKb;
            book.Memos = beforeUndoMemos;
            book.CodexFolders = beforeUndoFolders;
            book.Map = beforeUndoMap;
            error = ex.Message;
            return false;
        }
    }

    private static void RestoreBookLoreState(Book book, AiApplyUndoRecord record)
    {
        book.Knowledge = record.PreviousKnowledge?.Clone();
        book.Memos = record.PreviousMemos?.Select(m => m.Clone()).ToList();
        book.CodexFolders = record.PreviousCodexFolders?.Select(f => f.Clone()).ToList();
    }

    private static void CleanDanglingMapReferences(Book book)
    {
        if (book.Map == null) return;
        HashSet<Guid> validCards = book.Knowledge?.Cards.Select(c => c.Id).ToHashSet() ?? new HashSet<Guid>();
        HashSet<Guid> validMemos = book.Memos?.Select(m => m.Id).ToHashSet() ?? new HashSet<Guid>();

        static void ScrubMap(NovelMap map, HashSet<Guid> cards, HashSet<Guid> memos)
        {
            foreach (MapMarker marker in map.Markers)
            {
                if (marker.CardId is { } cid && !cards.Contains(cid))
                    marker.CardId = null;
                if (marker.MemoId is { } mid && !memos.Contains(mid))
                    marker.MemoId = null;
            }
            if (map.SubMaps != null)
            {
                foreach (SubMapEntry sub in map.SubMaps)
                {
                    if (sub?.Map != null) ScrubMap(sub.Map, cards, memos);
                }
            }
        }

        ScrubMap(book.Map, validCards, validMemos);
    }

    private static void ApplyOne(Book book, AiLoreSuggestion item)
    {
        Entry? chapter = book.Entries.FirstOrDefault(e => e.Id == item.ChapterId);
        switch (item.Kind)
        {
            case AiSuggestionKind.NewCharacter:
                ApplyNewOrUpdateCharacter(book, item, chapter);
                break;
            case AiSuggestionKind.CharacterUpdate:
                ApplyNewOrUpdateCharacter(book, item, chapter);
                break;
            case AiSuggestionKind.NewRelation:
                ApplyRelation(book, item, chapter);
                break;
            case AiSuggestionKind.CodexEntry:
                ApplyCodexEntry(book, item, chapter);
                break;
        }
    }

    private static void ApplyNewOrUpdateCharacter(Book book, AiLoreSuggestion item, Entry? chapter)
    {
        string name = (item.CharacterName ?? "").Trim();
        if (name.Length == 0) return;

        List<KbCard> chars = CharacterModel.Characters(book);
        KbCard? existing = AiLoreExtractor.FindCharacterByNameOrAlias(book, chars, name);
        KbType roleType;
        KbCard card;

        if (existing != null)
        {
            card = existing;
            roleType = book.EnsureKnowledge().FindType(card.TypeId) ?? CharacterModel.EnsureRoleType(book);
        }
        else
        {
            roleType = CharacterModel.EnsureRoleType(book);
            card = CharacterModel.Create(book, name, roleType);
        }

        // Faction: never overwrite an existing author-written faction!
        string suggestedFaction = (item.Faction ?? "").Trim();
        string existingFaction = CharacterModel.GetFaction(card);
        string extraHistoryNote = "";
        if (suggestedFaction.Length > 0)
        {
            if (existingFaction.Length == 0)
            {
                CharacterModel.SetFaction(card, suggestedFaction);
            }
            else if (!string.Equals(existingFaction, suggestedFaction, StringComparison.OrdinalIgnoreCase))
            {
                extraHistoryNote = $"阵营/身份线索：{suggestedFaction}";
            }
        }

        // Tags: union existing tags with suggested tags (never remove existing tags).
        if (item.Tags.Count > 0)
        {
            var mergedTags = CharacterModel.GetTags(card).Concat(item.Tags).ToList();
            CharacterModel.SetTags(card, mergedTags);
        }

        // Alias: non-destructive append
        if (!string.IsNullOrWhiteSpace(item.Alias))
        {
            KbField aliasField = CharacterModel.EnsureBaseField(roleType, RoleFields.Alias, "别名", KbFieldKind.SingleLine);
            string curAlias = CharacterModel.ReadText(card, aliasField).Trim();
            string newAlias = item.Alias.Trim();
            if (curAlias.Length == 0)
                CharacterModel.WriteText(card, aliasField, newAlias);
            else if (!curAlias.Contains(newAlias, StringComparison.OrdinalIgnoreCase))
                CharacterModel.WriteText(card, aliasField, curAlias + "、" + newAlias);
        }

        string chapterLabel = string.IsNullOrWhiteSpace(item.ChapterTitle) ? "章节" : item.ChapterTitle;
        MergeMultilineBaseField(roleType, card, RoleFields.Summary, "简介", item.Summary, chapterLabel);
        MergeMultilineBaseField(roleType, card, RoleFields.Appearance, "外貌", item.Appearance, chapterLabel);
        MergeMultilineBaseField(roleType, card, RoleFields.Personality, "性格", item.Personality, chapterLabel);

        string historyToAdd = (item.History ?? "").Trim();
        if (extraHistoryNote.Length > 0)
            historyToAdd = historyToAdd.Length > 0 ? historyToAdd + "\n" + extraHistoryNote : extraHistoryNote;
        MergeMultilineBaseField(roleType, card, RoleFields.History, "经历备注", historyToAdd, chapterLabel);

        AttachCharacterSource(card, item, chapter);
    }

    private static void MergeMultilineBaseField(
        KbType roleType,
        KbCard card,
        string roleKey,
        string defaultName,
        string? addition,
        string chapterLabel)
    {
        string trimmed = (addition ?? "").Trim();
        if (trimmed.Length == 0) return;

        KbField field = CharacterModel.EnsureBaseField(roleType, roleKey, defaultName, KbFieldKind.Multiline);
        string existing = CharacterModel.ReadText(card, field).Trim();
        if (existing.Length == 0)
        {
            CharacterModel.WriteText(card, field, trimmed);
            return;
        }
        if (existing.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            return;

        CharacterModel.WriteText(card, field, $"{existing}\n【{chapterLabel}补充】{trimmed}");
    }

    private static void ApplyRelation(Book book, AiLoreSuggestion item, Entry? chapter)
    {
        string sourceName = (item.SourceName ?? "").Trim();
        string targetName = (item.TargetName ?? "").Trim();
        string relName = (item.RelationName ?? "").Trim();
        if (sourceName.Length == 0 || targetName.Length == 0 || relName.Length == 0) return;
        if (relName.Length > 40) relName = relName[..40];

        KnowledgeBase kb = book.EnsureKnowledge();
        List<KbCard> chars = CharacterModel.Characters(book);

        KbCard? source = AiLoreExtractor.FindCharacterByNameOrAlias(book, chars, sourceName);
        if (source == null)
        {
            KbType roleType = CharacterModel.EnsureRoleType(book);
            source = CharacterModel.Create(book, sourceName, roleType);
            AttachCharacterSource(source, item, chapter);
            chars.Add(source);
        }

        KbCard? target = AiLoreExtractor.FindCharacterByNameOrAlias(book, chars, targetName);
        if (target == null)
        {
            KbType roleType = CharacterModel.EnsureRoleType(book);
            target = CharacterModel.Create(book, targetName, roleType);
            AttachCharacterSource(target, item, chapter);
            chars.Add(target);
        }

        if (source.Id == target.Id) return;

        KbRelationMeta? meta = CharacterModel.NormalizeMeta(item.RelationCategory, item.RelationStrength, item.RelationNote);
        RelationAddResult check = CharacterModel.CheckRelation(kb, source, target, relName);

        if (check == RelationAddResult.Added)
        {
            CharacterModel.AddRelation(kb, source, target, relName, meta);
        }
        else if (check == RelationAddResult.Duplicate)
        {
            // Never overwrite author's existing non-empty relation note or custom category/strength.
            KbType? sourceType = kb.FindType(source.TypeId);
            KbField? existingField = sourceType?.Fields.FirstOrDefault(f => string.Equals(f.Name, relName, StringComparison.Ordinal));
            if (existingField != null && !string.IsNullOrWhiteSpace(item.RelationNote))
            {
                KbRelationMeta currentMeta = CharacterModel.GetRelationMeta(source, existingField.Id, target.Id);
                if (string.IsNullOrWhiteSpace(currentMeta.Note))
                {
                    CharacterModel.SetRelationMeta(source, existingField.Id, target.Id,
                        CharacterModel.NormalizeMeta(currentMeta.Category, currentMeta.EffectiveStrength, item.RelationNote));
                }
            }
        }
        else if (check is RelationAddResult.NameConflict or RelationAddResult.LimitReached or RelationAddResult.WrongType)
        {
            string safeName = relName.Length <= 36 ? relName + "（关系）" : relName[..36] + "（关系）";
            if (CharacterModel.CheckRelation(kb, source, target, safeName) == RelationAddResult.Added)
                CharacterModel.AddRelation(kb, source, target, safeName, meta);
        }

        AttachCharacterSource(source, item, chapter);
    }

    private static void ApplyCodexEntry(Book book, AiLoreSuggestion item, Entry? chapter)
    {
        string title = (item.CodexTitle ?? "").Trim();
        string content = (item.CodexContent ?? "").Trim();
        if (title.Length == 0 || content.Length == 0) return;

        Guid? targetFolderId = null;
        if (item.CustomFolderId is { } customId &&
            CodexRules.FindFolder(book, customId) is { } customFolder &&
            CodexRules.CanAcceptMemos(customFolder))
        {
            targetFolderId = string.Equals(customFolder.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal)
                ? null
                : customFolder.Id;
        }
        else
        {
            string key = AiLoreSuggestion.NormalizeFolderKey(item.RecommendedFolderKey);
            if (!string.Equals(key, CodexRules.IdeasKey, StringComparison.Ordinal))
            {
                List<CodexFolder> folders = CodexRules.EnsureDefaultFolders(book);
                targetFolderId = CodexRules.FindSystemFolder(folders, key)?.Id;
            }
        }

        // Check existing active memos in the same folder: never overwrite an author's handwritten memo!
        List<Memo> sameFolderMemos = MemoModel.Active(book)
            .Where(m => m.FolderId == targetFolderId)
            .ToList();

        Memo? exactTitleMatch = sameFolderMemos.FirstOrDefault(m =>
            string.Equals(m.Title.Trim(), title, StringComparison.OrdinalIgnoreCase));

        if (exactTitleMatch != null)
        {
            // Idempotent skip if both title and body already match.
            if (string.Equals(exactTitleMatch.Text.Trim(), content, StringComparison.Ordinal))
                return;

            string chapterLabel = string.IsNullOrWhiteSpace(item.ChapterTitle) ? "补充" : item.ChapterTitle;
            title = $"{title}（{chapterLabel}）";
        }

        MemoSource? source = null;
        if (item.ChapterId != Guid.Empty)
        {
            source = new MemoSource
            {
                EntryId = item.ChapterId,
                EntryTitle = chapter?.Title ?? item.ChapterTitle,
                Excerpt = item.Excerpt ?? "",
                StartOffset = item.StartOffset,
                Length = item.Length
            };
        }

        Memo created = MemoModel.New(book, title, content, colorKey: null, source: source);
        created.FolderId = targetFolderId;
    }

    private static void AttachCharacterSource(KbCard card, AiLoreSuggestion item, Entry? chapter)
    {
        if (chapter != null)
        {
            CharacterModel.AddSource(card, chapter, item.Excerpt ?? "", item.StartOffset, item.Length);
        }
        else if (item.ChapterId != Guid.Empty)
        {
            string text = item.Excerpt ?? "";
            bool dup = card.Sources.Any(s =>
                s.EntryId == item.ChapterId &&
                string.Equals(s.Text, text, StringComparison.Ordinal) &&
                s.StartOffset == item.StartOffset &&
                s.Length == item.Length);
            if (!dup)
            {
                card.Sources.Add(new KbSource
                {
                    EntryId = item.ChapterId,
                    Kind = "章节",
                    Title = item.ChapterTitle ?? "",
                    Text = text,
                    StartOffset = item.StartOffset,
                    Length = item.Length
                });
            }
        }
    }
}
