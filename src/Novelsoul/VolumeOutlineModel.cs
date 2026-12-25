namespace Novelsoul;

/// <summary>Computed chapter count and non-whitespace character count for a volume or whole book.</summary>
public sealed record VolumeStats(int ChapterCount, int WordCount);

/// <summary>
/// Pure C# helpers for two-level Volume -> Chapter organization, cross-volume reordering,
/// word counting, and chapter outline/beat-sheet operations (zero WPF dependencies).
/// </summary>
public static class VolumeOutlineModel
{
    public const string ChapterKind = "章节";

    public static bool HasVolumes(Book? book) => book?.Volumes is { Count: > 0 };

    public static int CountWords(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int n = 0;
        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c)) n++;
        }
        return n;
    }

    public static int GetBookWordCount(Book? book)
    {
        if (book == null) return 0;
        int total = 0;
        foreach (Entry e in book.Entries)
        {
            if (e.Kind == ChapterKind)
                total += CountWords(e.Text);
        }
        return total;
    }

    public static VolumeStats GetVolumeStats(Book? book, Guid? volumeId)
    {
        if (book == null) return new VolumeStats(0, 0);
        int chapters = 0;
        int words = 0;
        foreach (Entry e in book.Entries)
        {
            if (e.Kind != ChapterKind) continue;
            bool matches = volumeId == null
                ? (e.VolumeId == null || !VolumeExists(book, e.VolumeId.Value))
                : e.VolumeId == volumeId.Value;
            if (!matches) continue;
            chapters++;
            words += CountWords(e.Text);
        }
        return new VolumeStats(chapters, words);
    }

    public static bool VolumeExists(Book? book, Guid volumeId) =>
        book?.Volumes?.Any(v => v.Id == volumeId) == true;

    public static BookVolume? FindVolume(Book? book, Guid? volumeId) =>
        volumeId == null || book?.Volumes == null
            ? null
            : book.Volumes.FirstOrDefault(v => v.Id == volumeId.Value);

    public static BookVolume CreateVolume(Book book, string? title)
    {
        List<BookVolume> vols = book.EnsureVolumes();
        string cleaned = string.IsNullOrWhiteSpace(title)
            ? Localization.T("Vol.DefaultTitle", vols.Count + 1)
            : title.Trim();
        var volume = new BookVolume { Title = cleaned };
        vols.Add(volume);
        return volume;
    }

    public static BookVolume FindOrCreateVolumeByTitle(Book book, string title)
    {
        string cleaned = title.Trim();
        List<BookVolume> vols = book.EnsureVolumes();
        BookVolume? existing = vols.FirstOrDefault(v => string.Equals(v.Title, cleaned, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing;
        var created = new BookVolume { Title = cleaned };
        vols.Add(created);
        return created;
    }

    public static bool RenameVolume(Book book, Guid volumeId, string? newTitle)
    {
        if (string.IsNullOrWhiteSpace(newTitle)) return false;
        BookVolume? vol = FindVolume(book, volumeId);
        if (vol == null) return false;
        vol.Title = newTitle.Trim();
        return true;
    }

    /// <summary>Deletes a volume without deleting any of its chapters; chapters move to ungrouped.</summary>
    public static bool DeleteVolume(Book book, Guid volumeId)
    {
        if (book.Volumes == null) return false;
        int idx = book.Volumes.FindIndex(v => v.Id == volumeId);
        if (idx < 0) return false;
        book.Volumes.RemoveAt(idx);
        foreach (Entry e in book.Entries)
        {
            if (e.Kind == ChapterKind && e.VolumeId == volumeId)
                e.VolumeId = null;
        }
        return true;
    }

    public static bool MoveVolume(Book book, Guid volumeId, int direction)
    {
        if (book.Volumes == null || direction is not (-1 or 1)) return false;
        int idx = book.Volumes.FindIndex(v => v.Id == volumeId);
        int targetIdx = idx + direction;
        if (idx < 0 || targetIdx < 0 || targetIdx >= book.Volumes.Count) return false;

        (book.Volumes[idx], book.Volumes[targetIdx]) = (book.Volumes[targetIdx], book.Volumes[idx]);
        NormalizeChapterOrderByVolume(book);
        return true;
    }

    public static bool AssignChapterToVolume(Book book, Entry chapter, Guid? volumeId)
    {
        if (chapter.Kind != ChapterKind || !book.Entries.Contains(chapter)) return false;
        if (volumeId != null && !VolumeExists(book, volumeId.Value)) return false;
        chapter.VolumeId = volumeId;
        NormalizeChapterOrderByVolume(book);
        return true;
    }

    /// <summary>
    /// Reorders <paramref name="source"/> relative to <paramref name="target"/> across or within volumes,
    /// adopting <paramref name="target"/>'s VolumeId while leaving non-chapter legacy entries in place.
    /// </summary>
    public static void ReorderChapter(Book book, Entry source, Entry target, bool insertAfter)
    {
        if (ReferenceEquals(source, target)) return;
        if (source.Kind != ChapterKind || target.Kind != ChapterKind) return;

        int srcIdx = book.Entries.IndexOf(source);
        int dstIdx = book.Entries.IndexOf(target);
        if (srcIdx < 0 || dstIdx < 0) return;

        source.VolumeId = target.VolumeId;
        book.Entries.RemoveAt(srcIdx);
        int newDstIdx = book.Entries.IndexOf(target);
        int insertAt = insertAfter ? newDstIdx + 1 : newDstIdx;
        book.Entries.Insert(Math.Clamp(insertAt, 0, book.Entries.Count), source);
    }

    /// <summary>
    /// Keeps chapters grouped consecutively by the order of <see cref="Book.Volumes"/>
    /// (ungrouped chapters placed last) while preserving non-chapter legacy entry positions.
    /// </summary>
    public static void NormalizeChapterOrderByVolume(Book book)
    {
        if (!HasVolumes(book)) return;

        var chapterSlots = new List<int>();
        var chapters = new List<Entry>();
        for (int i = 0; i < book.Entries.Count; i++)
        {
            if (book.Entries[i].Kind == ChapterKind)
            {
                chapterSlots.Add(i);
                chapters.Add(book.Entries[i]);
            }
        }
        if (chapters.Count <= 1) return;

        var volumeRank = new Dictionary<Guid, int>();
        for (int i = 0; i < book.Volumes!.Count; i++)
            volumeRank[book.Volumes[i].Id] = i;

        var ordered = chapters
            .Select((entry, originalIndex) => (
                Entry: entry,
                Rank: entry.VolumeId is { } vid && volumeRank.TryGetValue(vid, out int r) ? r : int.MaxValue,
                OriginalIndex: originalIndex))
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.OriginalIndex)
            .Select(x => x.Entry)
            .ToList();

        for (int i = 0; i < chapterSlots.Count; i++)
            book.Entries[chapterSlots[i]] = ordered[i];
    }

    public static string GetVolumeGroupKey(Book book, Entry chapter)
    {
        if (chapter.VolumeId is { } vid)
        {
            BookVolume? vol = FindVolume(book, vid);
            if (vol != null) return vol.Id.ToString("N");
        }
        return "__ungrouped__";
    }

    public static ChapterBeat AddBeat(Entry chapter, string? title, string? summary = "")
    {
        List<ChapterBeat> beats = chapter.Beats ??= new List<ChapterBeat>();
        var beat = new ChapterBeat
        {
            Title = string.IsNullOrWhiteSpace(title)
                ? Localization.T("Outline.DefaultBeatTitle", beats.Count + 1)
                : title.Trim(),
            Summary = (summary ?? "").Trim()
        };
        beats.Add(beat);
        return beat;
    }

    public static bool RemoveBeat(Entry chapter, Guid beatId)
    {
        if (chapter.Beats == null) return false;
        int idx = chapter.Beats.FindIndex(b => b.Id == beatId);
        if (idx < 0) return false;
        chapter.Beats.RemoveAt(idx);
        if (chapter.Beats.Count == 0)
            chapter.Beats = null;
        return true;
    }

    public static bool MoveBeat(Entry chapter, Guid beatId, int direction)
    {
        if (chapter.Beats == null || direction is not (-1 or 1)) return false;
        int idx = chapter.Beats.FindIndex(b => b.Id == beatId);
        int target = idx + direction;
        if (idx < 0 || target < 0 || target >= chapter.Beats.Count) return false;
        (chapter.Beats[idx], chapter.Beats[target]) = (chapter.Beats[target], chapter.Beats[idx]);
        return true;
    }

    public static bool ToggleBeatDone(Entry chapter, Guid beatId)
    {
        ChapterBeat? beat = chapter.Beats?.FirstOrDefault(b => b.Id == beatId);
        if (beat == null) return false;
        beat.Done = !beat.Done;
        return true;
    }

    public static bool HasOutlineContent(Entry? chapter) =>
        chapter != null && (!string.IsNullOrWhiteSpace(chapter.Synopsis) || chapter.Beats is { Count: > 0 });
}
