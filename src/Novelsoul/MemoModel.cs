using System.Text.Json.Serialization;

namespace Novelsoul;

/// <summary>One floral-notepaper colour theme stored as #RRGGBB hex strings (UI-independent).</summary>
public sealed record MemoColorStyle(
    string Key, string Background, string Border, string Accent, string NameKey);

/// <summary>Six soft stationery paper styles for per-book inspiration memos.</summary>
public static class MemoColors
{
    public static readonly IReadOnlyList<MemoColorStyle> All = new[]
    {
        new MemoColorStyle("paper", "#FFFDF8", "#E5E2D8", "#98A99A", "Memo.Color.Paper"),
        new MemoColorStyle("sakura", "#FDF2F4", "#ECCFD6", "#D98C9B", "Memo.Color.Sakura"),
        new MemoColorStyle("apricot", "#FEF9E7", "#EEDFA8", "#D6A942", "Memo.Color.Apricot"),
        new MemoColorStyle("sage", "#EFF7F1", "#C8DFCE", "#6E9F7C", "Memo.Color.Sage"),
        new MemoColorStyle("mist", "#EEF5FB", "#C6DCEF", "#6798C7", "Memo.Color.Mist"),
        new MemoColorStyle("lavender", "#F5F1FA", "#D9CDE8", "#967BC2", "Memo.Color.Lavender")
    };

    public static MemoColorStyle Default => All[0];

    public static string? Normalize(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        string trimmed = key.Trim().ToLowerInvariant();
        if (trimmed == Default.Key) return null;
        foreach (MemoColorStyle style in All)
        {
            if (style.Key == trimmed) return trimmed;
        }
        return key.Trim();
    }

    public static bool IsValid(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return true;
        string trimmed = key.Trim().ToLowerInvariant();
        foreach (MemoColorStyle style in All)
        {
            if (style.Key == trimmed) return true;
        }
        return false;
    }

    public static MemoColorStyle Resolve(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return Default;
        string trimmed = key.Trim().ToLowerInvariant();
        foreach (MemoColorStyle style in All)
        {
            if (style.Key == trimmed) return style;
        }
        return Default;
    }
}

/// <summary>Provenance link back to the chapter and excerpt a memo was captured from.</summary>
public sealed class MemoSource
{
    [JsonRequired] public Guid EntryId { get; set; }
    [JsonRequired] public string EntryTitle { get; set; } = "";
    [JsonRequired] public string Excerpt { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StartOffset { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Length { get; set; }

    public MemoSource Clone() => new()
    {
        EntryId = EntryId, EntryTitle = EntryTitle, Excerpt = Excerpt,
        StartOffset = StartOffset, Length = Length
    };
}

/// <summary>
/// A per-book note. Memos are author content and are never localized or used as identity:
/// every memo is addressed by its generated <see cref="Id"/>, so equal titles are allowed.
/// Deleting a memo is a soft delete, which keeps it recoverable from the deleted list.
/// </summary>
public sealed class Memo
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Pinned { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ColorKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MemoSource? Source { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? FolderId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CodexStructure? Structure { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public bool Deleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Memo Clone() => new()
    {
        Id = Id, Title = Title, Text = Text, Pinned = Pinned, ColorKey = ColorKey,
        Source = Source?.Clone(), FolderId = FolderId, Structure = Structure?.Clone(),
        CreatedAt = CreatedAt, UpdatedAt = UpdatedAt, Deleted = Deleted, DeletedAt = DeletedAt
    };
    public override string ToString() => Title;
}

/// <summary>Where a memo-list row came from. Legacy text settings are read and edited in place.</summary>
public enum MemoOrigin { Note, LegacySetting }

/// <summary>Read-only projection of one memo-list row.</summary>
public sealed record MemoRow(
    Guid Id, MemoOrigin Origin, string Kind, string Title, string Text, bool Pinned,
    DateTimeOffset? UpdatedAt, string? ColorKey = null, MemoSource? Source = null,
    Guid? FolderId = null, CodexStructure? Structure = null)
{
    public bool Legacy => Origin == MemoOrigin.LegacySetting;
}

/// <summary>
/// Pure memo-list rules shared by the memo panel and the checks: selection, search, ordering,
/// soft delete and restore, and the read-only bridge to legacy text settings.
/// </summary>
public static class MemoModel
{
    /// <summary>Entries with any kind other than 章节 are the legacy free-text settings.</summary>
    public const string ChapterKind = "章节";

    public static List<Memo> Notes(Book book) => book.Memos ?? new List<Memo>();

    public static List<Memo> Active(Book book) =>
        Notes(book).Where(memo => !memo.Deleted).ToList();

    public static List<Memo> Deleted(Book book) =>
        Notes(book).Where(memo => memo.Deleted).ToList();

    public static Memo? Find(Book book, Guid id) =>
        Notes(book).FirstOrDefault(memo => memo.Id == id);

    public static Entry? FindLegacy(Book book, Guid id) =>
        book.Entries.FirstOrDefault(entry => entry.Id == id && entry.Kind != ChapterKind);

    public static Memo New(Book book, string title, string text, string? colorKey = null, MemoSource? source = null)
    {
        List<Memo> list = book.EnsureMemos();
        string? normalized = MemoColors.IsValid(colorKey) ? MemoColors.Normalize(colorKey) : null;
        var memo = new Memo { Title = title ?? "", Text = text ?? "", ColorKey = normalized, Source = source?.Clone() };
        list.Add(memo);
        return memo;
    }

    /// <summary>Builds a concise default memo title from selected text, falling back to the chapter title.</summary>
    public static string BuildDefaultTitle(string? selectedText, string? fallbackEntryTitle)
    {
        if (!string.IsNullOrWhiteSpace(selectedText))
        {
            foreach (string rawLine in selectedText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string collapsed = string.Join(" ", rawLine.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (collapsed.Length == 0) continue;
                return collapsed.Length > 20 ? collapsed[..20] + "…" : collapsed;
            }
        }
        return string.IsNullOrWhiteSpace(fallbackEntryTitle) ? "" : fallbackEntryTitle.Trim();
    }

    public static List<Memo> MemosForEntry(Book book, Guid entryId) =>
        Notes(book).Where(memo => !memo.Deleted && memo.Source?.EntryId == entryId).ToList();

    /// <summary>Moves a memo to the book's deleted list. The data stays in the book file.</summary>
    public static bool Remove(Book book, Guid id)
    {
        Memo? memo = Find(book, id);
        // Keep the original entry and its source ID. The same-ID deleted memo is a reversible
        // tombstone; its text is also recoverable by existing v6 readers.
        if (memo == null && FindLegacy(book, id) is { } legacy)
        {
            memo = new Memo { Id = id, Title = legacy.Title, Text = legacy.Text };
            book.EnsureMemos().Add(memo);
        }
        if (memo == null || memo.Deleted) return false;
        memo.Deleted = true;
        memo.DeletedAt = DateTimeOffset.Now;
        return true;
    }

    public static bool Restore(Book book, Guid id)
    {
        Memo? memo = Find(book, id);
        if (memo == null || !memo.Deleted) return false;
        if (FindLegacy(book, id) != null) return book.Memos!.Remove(memo);
        memo.Deleted = false;
        memo.DeletedAt = null;
        memo.UpdatedAt = DateTimeOffset.Now;
        return true;
    }

    /// <summary>Deletes a memo forever. Only used for already-deleted notes.</summary>
    public static bool Purge(Book book, Guid id)
    {
        Memo? memo = Find(book, id);
        if (memo is not { Deleted: true }) return false;
        if (FindLegacy(book, id) != null) return false;
        bool removed = book.Memos!.Remove(memo);
        if (removed) MapRules.ClearMemoReferences(book, id);
        return removed;
    }

    public static bool Matches(string? title, string? text, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        string needle = query.Trim();
        return (title ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase) ||
               (text ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    public static bool Matches(MemoRow row, string query) => Matches(row.Title, row.Text, query);

    /// <summary>
    /// New memos first (pinned, then most recently edited), legacy text settings after them.
    /// Search filters titles and bodies and optional colour filter, never dropping identity.
    /// </summary>
    public static List<MemoRow> List(Book book, string query, bool deletedToo = false, string? colorFilter = null)
    {
        string? normalizedFilter = string.IsNullOrWhiteSpace(colorFilter)
            ? null
            : colorFilter.Trim().ToLowerInvariant();
        bool MatchesColor(string? memoColorKey)
        {
            if (normalizedFilter == null) return true;
            if (normalizedFilter == MemoColors.Default.Key) return MemoColors.Normalize(memoColorKey) == null;
            return string.Equals(MemoColors.Normalize(memoColorKey), normalizedFilter, StringComparison.Ordinal);
        }

        var rows = new List<MemoRow>();
        foreach (Memo memo in Notes(book).Where(memo => deletedToo || !memo.Deleted))
        {
            if (FindLegacy(book, memo.Id) != null) continue;
            if (!Matches(memo.Title, memo.Text, query) &&
                !(memo.Structure?.MatchesQuery(query) ?? false))
                continue;
            if (!MatchesColor(memo.ColorKey)) continue;
            rows.Add(new MemoRow(memo.Id, MemoOrigin.Note, "memo", memo.Title, memo.Text,
                memo.Pinned, memo.UpdatedAt, memo.ColorKey, memo.Source, memo.FolderId, memo.Structure));
        }
        rows.Sort((left, right) =>
        {
            if (left.Pinned != right.Pinned) return left.Pinned ? -1 : 1;
            return (right.UpdatedAt ?? DateTimeOffset.MinValue)
                .CompareTo(left.UpdatedAt ?? DateTimeOffset.MinValue);
        });
        var legacy = book.Entries
            .Where(entry => entry.Kind != ChapterKind && Matches(entry.Title, entry.Text, query) &&
                MatchesColor(null) &&
                (deletedToo || Find(book, entry.Id)?.Deleted != true))
            .OrderBy(entry => entry.Title, StringComparer.CurrentCulture)
            .Select(entry => new MemoRow(entry.Id, MemoOrigin.LegacySetting, entry.Kind,
                entry.Title, entry.Text, false, null));
        rows.AddRange(legacy);
        return rows;
    }

    public static bool IsLegacy(Book book, Guid id) => FindLegacy(book, id) != null;

    public static List<MemoRow> ListDeleted(Book book, string query) =>
        List(book, query, deletedToo: true).Where(row => Find(book, row.Id)?.Deleted == true).ToList();

    /// <summary>Writes an edit either to the memo or back to the original legacy entry.</summary>
    public static bool SetText(Book book, Guid id, string? title, string? text)
    {
        if (Find(book, id) is { } memo)
        {
            memo.Title = title ?? memo.Title;
            memo.Text = text ?? memo.Text;
            memo.UpdatedAt = DateTimeOffset.Now;
            return true;
        }
        if (FindLegacy(book, id) is { } entry)
        {
            entry.Title = string.IsNullOrWhiteSpace(title) ? entry.Title : title;
            entry.Text = text ?? entry.Text;
            return true;
        }
        return false;
    }

    public static bool TogglePin(Book book, Guid id)
    {
        if (Find(book, id) is not { } memo || memo.Deleted) return false;
        memo.Pinned = !memo.Pinned;
        memo.UpdatedAt = DateTimeOffset.Now;
        return true;
    }

    public static bool SetColor(Book book, Guid id, string? colorKey)
    {
        if (!MemoColors.IsValid(colorKey)) return false;
        if (FindLegacy(book, id) != null) return false;
        if (Find(book, id) is not { } memo || memo.Deleted) return false;
        memo.ColorKey = MemoColors.Normalize(colorKey);
        memo.UpdatedAt = DateTimeOffset.Now;
        return true;
    }

    /// <summary>Structural check applied when a book file is read.</summary>
    public static string? StructuralProblem(Book book)
    {
        if (book.Memos == null) return null;
        var ids = new HashSet<Guid>();
        foreach (Memo? memo in book.Memos)
        {
            if (memo == null) return "便签列表包含空项";
            if (memo.Id == Guid.Empty) return "便签编号为空";
            if (!ids.Add(memo.Id)) return "便签编号重复";
            if (memo.Title == null || memo.Text == null) return "便签缺少标题或正文";
            if (memo.ColorKey != null && !MemoColors.IsValid(memo.ColorKey)) return "便签纸色无效";
            if (memo.Source != null)
            {
                if (memo.Source.EntryId == Guid.Empty) return "便签来源章节编号无效";
                if (memo.Source.EntryTitle == null || memo.Source.Excerpt == null) return "便签来源缺少标题或摘录";
                if (memo.Source.StartOffset is < 0 || memo.Source.Length is < 0) return "便签来源偏移或长度无效";
            }
        }
        return null;
    }
}
