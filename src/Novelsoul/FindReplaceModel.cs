using System.Text.RegularExpressions;

namespace Novelsoul;

public sealed record FindReplaceOptions(
    string Query,
    string Replacement = "",
    bool MatchCase = false,
    bool UseRegex = false,
    bool WholeBook = false);

public sealed record FindMatch(
    Guid EntryId,
    string EntryTitle,
    int StartOffset,
    int Length,
    string MatchedText,
    string PreviewLine,
    int LineNumber);

public sealed record ReplacePreviewItem(FindMatch Match, string AfterText);

public sealed record ReplaceUndoBatch(
    Guid BookId,
    DateTimeOffset Timestamp,
    string Summary,
    Dictionary<Guid, string> OriginalTexts);

/// <summary>
/// Pure-logic find &amp; replace engine operating strictly on manuscript chapters (Kind == "章节")
/// inside a single book. Legacy setting entries are never searched or modified.
/// </summary>
public static class FindReplaceEngine
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(500);

    public static List<FindMatch> FindAll(Book book, Entry? currentChapter, FindReplaceOptions options, out string? error)
    {
        error = null;
        var results = new List<FindMatch>();
        if (string.IsNullOrEmpty(options.Query)) return results;

        Regex? regex = CompileRegex(options, out error);
        if (error != null) return results;

        foreach (Entry entry in TargetChapters(book, currentChapter, options.WholeBook))
        {
            string text = entry.Text ?? "";
            if (options.UseRegex && regex != null)
            {
                try
                {
                    foreach (Match match in regex.Matches(text))
                    {
                        if (match.Length == 0) continue; // skip zero-width matches to avoid infinite loops
                        results.Add(BuildMatch(entry, text, match.Index, match.Length, match.Value));
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    error = "正则表达式匹配超时，请简化表达式。";
                    return results;
                }
            }
            else
            {
                StringComparison cmp = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                int index = 0;
                while (index <= text.Length - options.Query.Length)
                {
                    int found = text.IndexOf(options.Query, index, cmp);
                    if (found < 0) break;
                    string matched = text.Substring(found, options.Query.Length);
                    results.Add(BuildMatch(entry, text, found, options.Query.Length, matched));
                    index = found + Math.Max(1, options.Query.Length);
                }
            }
        }
        return results;
    }

    public static List<ReplacePreviewItem> PreviewReplacements(
        Book book, Entry? currentChapter, FindReplaceOptions options, out string? error, int maxPreview = 200)
    {
        var items = new List<ReplacePreviewItem>();
        List<FindMatch> matches = FindAll(book, currentChapter, options, out error);
        if (error != null || matches.Count == 0) return items;

        Regex? regex = options.UseRegex ? CompileRegex(options, out error) : null;
        if (error != null) return items;

        var entryById = book.Entries.ToDictionary(e => e.Id);
        int limit = Math.Min(matches.Count, Math.Max(1, maxPreview));
        for (int i = 0; i < limit; i++)
        {
            FindMatch m = matches[i];
            string afterText = options.Replacement;
            if (options.UseRegex && regex != null && entryById.TryGetValue(m.EntryId, out Entry? entry))
            {
                try
                {
                    Match rxMatch = regex.Match(entry.Text, m.StartOffset, m.Length);
                    if (rxMatch.Success)
                        afterText = rxMatch.Result(options.Replacement);
                }
                catch (RegexMatchTimeoutException)
                {
                    error = "正则表达式匹配超时，请简化表达式。";
                    break;
                }
                catch (ArgumentException ex)
                {
                    error = ex.Message;
                    break;
                }
            }
            items.Add(new ReplacePreviewItem(m, afterText));
        }
        return items;
    }

    public static ReplaceUndoBatch? ReplaceSingle(
        Book book, Entry entry, FindMatch match, FindReplaceOptions options, out string? error)
    {
        error = null;
        if (entry.Kind != "章节")
        {
            error = "只能替换章节正文。";
            return null;
        }
        if (match.EntryId != entry.Id)
        {
            error = "目标章节不匹配。";
            return null;
        }
        string text = entry.Text ?? "";
        if (match.StartOffset < 0 || match.Length <= 0 || match.StartOffset + match.Length > text.Length)
        {
            error = "正文已发生变化，请重新查找。";
            return null;
        }
        string slice = text.Substring(match.StartOffset, match.Length);
        StringComparison cmp = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (!string.Equals(slice, match.MatchedText, cmp))
        {
            error = "正文已发生变化，请重新查找。";
            return null;
        }

        string replacementText = options.Replacement;
        if (options.UseRegex)
        {
            Regex? regex = CompileRegex(options, out error);
            if (error != null || regex == null) return null;
            try
            {
                Match rxMatch = regex.Match(text, match.StartOffset, match.Length);
                if (!rxMatch.Success)
                {
                    error = "正文已发生变化，请重新查找。";
                    return null;
                }
                replacementText = rxMatch.Result(options.Replacement);
            }
            catch (Exception ex) when (ex is RegexMatchTimeoutException or ArgumentException)
            {
                error = ex.Message;
                return null;
            }
        }

        var originals = new Dictionary<Guid, string> { [entry.Id] = text };
        entry.Text = text.Remove(match.StartOffset, match.Length).Insert(match.StartOffset, replacementText);
        return new ReplaceUndoBatch(book.Id, DateTimeOffset.Now, $"{entry.Title}: 1", originals);
    }

    public static ReplaceUndoBatch? ReplaceAll(
        Book book, Entry? currentChapter, FindReplaceOptions options,
        out int replacedCount, out int affectedChapters, out string? error)
    {
        replacedCount = 0;
        affectedChapters = 0;
        error = null;
        if (string.IsNullOrEmpty(options.Query)) return null;

        Regex? regex = CompileRegex(options, out error);
        if (error != null) return null;

        var originals = new Dictionary<Guid, string>();
        var pendingTexts = new List<(Entry Entry, string NewText)>();
        StringComparison cmp = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        foreach (Entry entry in TargetChapters(book, currentChapter, options.WholeBook))
        {
            string text = entry.Text ?? "";
            if (text.Length == 0) continue;

            if (options.UseRegex && regex != null)
            {
                int count = 0;
                string updated;
                try
                {
                    updated = regex.Replace(text, m =>
                    {
                        if (m.Length == 0) return m.Value;
                        count++;
                        return m.Result(options.Replacement);
                    });
                }
                catch (Exception ex) when (ex is RegexMatchTimeoutException or ArgumentException)
                {
                    error = ex.Message;
                    replacedCount = 0;
                    affectedChapters = 0;
                    return null;
                }

                if (count > 0 && updated != text)
                {
                    originals[entry.Id] = text;
                    pendingTexts.Add((entry, updated));
                    replacedCount += count;
                    affectedChapters++;
                }
                else if (count > 0)
                {
                    // Matched and replaced with identical text: still count replacements without dirtying unchanged text.
                    originals[entry.Id] = text;
                    pendingTexts.Add((entry, updated));
                    replacedCount += count;
                    affectedChapters++;
                }
            }
            else
            {
                var sb = new System.Text.StringBuilder(text.Length);
                int index = 0;
                int count = 0;
                while (index <= text.Length - options.Query.Length)
                {
                    int found = text.IndexOf(options.Query, index, cmp);
                    if (found < 0) break;
                    sb.Append(text, index, found - index);
                    sb.Append(options.Replacement);
                    count++;
                    index = found + Math.Max(1, options.Query.Length);
                }
                if (count > 0)
                {
                    sb.Append(text, index, text.Length - index);
                    originals[entry.Id] = text;
                    pendingTexts.Add((entry, sb.ToString()));
                    replacedCount += count;
                    affectedChapters++;
                }
            }
        }

        if (originals.Count == 0) return null;

        foreach ((Entry entry, string newText) in pendingTexts)
            entry.Text = newText;

        return new ReplaceUndoBatch(
            book.Id,
            DateTimeOffset.Now,
            $"{affectedChapters} / {replacedCount}",
            originals);
    }

    public static int UndoReplace(Book book, ReplaceUndoBatch batch)
    {
        if (batch == null || batch.BookId != book.Id || batch.OriginalTexts.Count == 0) return 0;
        int restored = 0;
        var entryById = book.Entries.ToDictionary(e => e.Id);
        foreach ((Guid entryId, string originalText) in batch.OriginalTexts)
        {
            if (entryById.TryGetValue(entryId, out Entry? entry) && entry.Kind == "章节")
            {
                entry.Text = originalText;
                restored++;
            }
        }
        return restored;
    }

    private static IEnumerable<Entry> TargetChapters(Book book, Entry? currentChapter, bool wholeBook)
    {
        if (wholeBook)
            return book.Entries.Where(e => e.Kind == "章节");
        if (currentChapter != null && currentChapter.Kind == "章节" && book.Entries.Contains(currentChapter))
            return [currentChapter];
        return [];
    }

    private static Regex? CompileRegex(FindReplaceOptions options, out string? error)
    {
        error = null;
        if (!options.UseRegex) return null;
        try
        {
            var rxOptions = RegexOptions.Multiline;
            if (!options.MatchCase) rxOptions |= RegexOptions.IgnoreCase;
            return new Regex(options.Query, rxOptions, RegexTimeout);
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static FindMatch BuildMatch(Entry entry, string text, int startOffset, int length, string matched)
    {
        int lineNumber = 1;
        for (int i = 0; i < startOffset && i < text.Length; i++)
        {
            if (text[i] == '\n') lineNumber++;
        }

        int lineStart = startOffset;
        while (lineStart > 0 && text[lineStart - 1] != '\n' && text[lineStart - 1] != '\r')
            lineStart--;

        int lineEnd = startOffset + length;
        while (lineEnd < text.Length && text[lineEnd] != '\n' && text[lineEnd] != '\r')
            lineEnd++;

        const int contextRadius = 28;
        int sliceStart = Math.Max(lineStart, startOffset - contextRadius);
        int sliceEnd = Math.Min(lineEnd, startOffset + length + contextRadius);
        string preview = text.Substring(sliceStart, sliceEnd - sliceStart).Replace('\t', ' ');
        if (sliceStart > lineStart) preview = "…" + preview;
        if (sliceEnd < lineEnd) preview += "…";

        return new FindMatch(entry.Id, entry.Title, startOffset, length, matched, preview, lineNumber);
    }
}
