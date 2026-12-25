using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novelsoul;

public sealed class ChapterSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BookId { get; set; }
    public Guid EntryId { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Note { get; set; } = "";
    public bool IsAuto { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public int WordCount { get; set; }
    [JsonIgnore] public string FilePath { get; set; } = "";
}

public enum DiffKind { Unchanged, Added, Removed, Modified }

public sealed record DiffRow(
    int? LeftLine,
    string LeftText,
    int? RightLine,
    string RightText,
    DiffKind Kind);

public sealed record DiffSummary(
    int AddedLines,
    int RemovedLines,
    int ModifiedLines,
    int UnchangedLines,
    int WordDelta);

/// <summary>
/// Manages per-chapter history snapshots stored strictly outside the Books shelf folder.
/// Layout: &lt;snapshotsRoot&gt;/&lt;bookId:N&gt;/&lt;entryId:N&gt;/&lt;timestamp&gt;-&lt;guid:N&gt;.json
/// </summary>
public static class ChapterSnapshotStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string ChapterFolder(string snapshotsRoot, Guid bookId, Guid entryId) =>
        Path.Combine(snapshotsRoot, bookId.ToString("N"), entryId.ToString("N"));

    public static ChapterSnapshot? CreateSnapshot(
        string snapshotsRoot,
        Guid bookId,
        Entry chapter,
        string note = "",
        bool isAuto = false,
        int maxAutoKeep = 30)
    {
        if (string.IsNullOrWhiteSpace(snapshotsRoot) || bookId == Guid.Empty || chapter.Id == Guid.Empty)
            return null;

        string text = chapter.Text ?? "";
        string title = chapter.Title ?? "";

        if (isAuto)
        {
            ChapterSnapshot? latest = ListSnapshots(snapshotsRoot, bookId, chapter.Id).FirstOrDefault();
            if (latest != null && latest.Title == title && latest.Text == text)
                return null;
        }

        string folder = ChapterFolder(snapshotsRoot, bookId, chapter.Id);
        Directory.CreateDirectory(folder);

        var snapshot = new ChapterSnapshot
        {
            Id = Guid.NewGuid(),
            BookId = bookId,
            EntryId = chapter.Id,
            Title = title,
            Text = text,
            Note = note?.Trim() ?? "",
            IsAuto = isAuto,
            CreatedAt = DateTimeOffset.Now,
            WordCount = text.Count(c => !char.IsWhiteSpace(c))
        };

        string stamp = snapshot.CreatedAt.ToUniversalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string filePath = Path.Combine(folder, $"{stamp}-{snapshot.Id:N}.json");
        string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, JsonOptions);
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(tempPath, filePath, overwrite: false);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }

        snapshot.FilePath = filePath;

        if (isAuto && maxAutoKeep > 0)
            TrimAutoSnapshots(snapshotsRoot, bookId, chapter.Id, maxAutoKeep);

        return snapshot;
    }

    public static List<ChapterSnapshot> ListSnapshots(string snapshotsRoot, Guid bookId, Guid entryId)
    {
        var list = new List<ChapterSnapshot>();
        if (string.IsNullOrWhiteSpace(snapshotsRoot) || bookId == Guid.Empty || entryId == Guid.Empty)
            return list;

        string folder = ChapterFolder(snapshotsRoot, bookId, entryId);
        if (!Directory.Exists(folder)) return list;

        foreach (string path in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                string raw = File.ReadAllText(path);
                var snap = JsonSerializer.Deserialize<ChapterSnapshot>(raw);
                if (snap == null || snap.BookId != bookId || snap.EntryId != entryId) continue;
                snap.FilePath = path;
                list.Add(snap);
            }
            catch
            {
                // Corrupt snapshot files are silently skipped without blocking healthy history.
            }
        }

        return list.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.FilePath, StringComparer.Ordinal).ToList();
    }

    public static bool DeleteSnapshot(string snapshotsRoot, ChapterSnapshot snapshot)
    {
        if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.FilePath) || string.IsNullOrWhiteSpace(snapshotsRoot))
            return false;

        string rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(snapshotsRoot)) + Path.DirectorySeparatorChar;
        string targetFull = Path.GetFullPath(snapshot.FilePath);
        if (!targetFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            throw new IOException("快照路径不在快照目录内。");

        if (!File.Exists(targetFull)) return false;
        File.Delete(targetFull);

        TryDeleteEmptyDir(Path.GetDirectoryName(targetFull));
        TryDeleteEmptyDir(Path.GetDirectoryName(Path.GetDirectoryName(targetFull)));
        return true;
    }

    public static ChapterSnapshot? RestoreSnapshot(
        string snapshotsRoot,
        Guid bookId,
        Entry chapter,
        ChapterSnapshot snapshot,
        string safetyBackupNote = "恢复前自动备份",
        bool restoreTitle = false)
    {
        if (snapshot.BookId != bookId || snapshot.EntryId != chapter.Id)
            throw new InvalidOperationException("快照与当前章节不匹配，已拒绝恢复。");

        ChapterSnapshot? safety = CreateSnapshot(
            snapshotsRoot, bookId, chapter, safetyBackupNote, isAuto: true);

        chapter.Text = snapshot.Text ?? "";
        if (restoreTitle && !string.IsNullOrWhiteSpace(snapshot.Title))
            chapter.Title = snapshot.Title;

        return safety;
    }

    private static void TrimAutoSnapshots(string snapshotsRoot, Guid bookId, Guid entryId, int maxAutoKeep)
    {
        List<ChapterSnapshot> autos = ListSnapshots(snapshotsRoot, bookId, entryId)
            .Where(s => s.IsAuto)
            .ToList();
        for (int i = maxAutoKeep; i < autos.Count; i++)
        {
            try { DeleteSnapshot(snapshotsRoot, autos[i]); }
            catch { }
        }
    }

    private static void TryDeleteEmptyDir(string? dir)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>
/// Line-level side-by-side diff engine using common prefix/suffix trimming plus exact LCS
/// for normal chapter sizes and a bounded sliding-window fallback for very large texts.
/// </summary>
public static class LineDiffEngine
{
    private const int MaxLcsCells = 1500 * 1500;

    public static (List<DiffRow> Rows, DiffSummary Summary) Compare(string leftText, string rightText)
    {
        string normLeft = leftText ?? "";
        string normRight = rightText ?? "";
        string[] left = SplitLines(normLeft);
        string[] right = SplitLines(normRight);

        int wordDelta = normRight.Count(c => !char.IsWhiteSpace(c)) - normLeft.Count(c => !char.IsWhiteSpace(c));
        var rows = new List<DiffRow>();

        int prefix = 0;
        int maxPrefix = Math.Min(left.Length, right.Length);
        while (prefix < maxPrefix && string.Equals(left[prefix], right[prefix], StringComparison.Ordinal))
            prefix++;

        int suffix = 0;
        int maxSuffix = Math.Min(left.Length - prefix, right.Length - prefix);
        while (suffix < maxSuffix &&
               string.Equals(left[left.Length - 1 - suffix], right[right.Length - 1 - suffix], StringComparison.Ordinal))
            suffix++;

        for (int i = 0; i < prefix; i++)
            rows.Add(new DiffRow(i + 1, left[i], i + 1, right[i], DiffKind.Unchanged));

        int leftMidLen = left.Length - prefix - suffix;
        int rightMidLen = right.Length - prefix - suffix;

        if (leftMidLen > 0 || rightMidLen > 0)
        {
            long cells = (long)leftMidLen * rightMidLen;
            if (cells <= MaxLcsCells)
                DiffCoreLcs(left, right, prefix, leftMidLen, rightMidLen, rows);
            else
                DiffCoreWindow(left, right, prefix, leftMidLen, rightMidLen, rows);
        }

        int leftSuffixStart = left.Length - suffix;
        int rightSuffixStart = right.Length - suffix;
        for (int i = 0; i < suffix; i++)
            rows.Add(new DiffRow(leftSuffixStart + i + 1, left[leftSuffixStart + i],
                rightSuffixStart + i + 1, right[rightSuffixStart + i], DiffKind.Unchanged));

        int added = 0, removed = 0, modified = 0, unchanged = 0;
        foreach (DiffRow r in rows)
        {
            switch (r.Kind)
            {
                case DiffKind.Added: added++; break;
                case DiffKind.Removed: removed++; break;
                case DiffKind.Modified: modified++; break;
                default: unchanged++; break;
            }
        }

        return (rows, new DiffSummary(added, removed, modified, unchanged, wordDelta));
    }

    private static void DiffCoreLcs(string[] left, string[] right, int offset, int m, int n, List<DiffRow> output)
    {
        var dp = new int[m + 1, n + 1];
        for (int i = m - 1; i >= 0; i--)
        {
            for (int j = n - 1; j >= 0; j--)
            {
                if (string.Equals(left[offset + i], right[offset + j], StringComparison.Ordinal))
                    dp[i, j] = dp[i + 1, j + 1] + 1;
                else
                    dp[i, j] = Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        var pendingRemoved = new List<(int Line, string Text)>();
        var pendingAdded = new List<(int Line, string Text)>();

        void FlushPending()
        {
            int paired = Math.Min(pendingRemoved.Count, pendingAdded.Count);
            for (int k = 0; k < paired; k++)
                output.Add(new DiffRow(pendingRemoved[k].Line, pendingRemoved[k].Text,
                    pendingAdded[k].Line, pendingAdded[k].Text, DiffKind.Modified));
            for (int k = paired; k < pendingRemoved.Count; k++)
                output.Add(new DiffRow(pendingRemoved[k].Line, pendingRemoved[k].Text,
                    null, "", DiffKind.Removed));
            for (int k = paired; k < pendingAdded.Count; k++)
                output.Add(new DiffRow(null, "",
                    pendingAdded[k].Line, pendingAdded[k].Text, DiffKind.Added));
            pendingRemoved.Clear();
            pendingAdded.Clear();
        }

        int li = 0, rj = 0;
        while (li < m && rj < n)
        {
            if (string.Equals(left[offset + li], right[offset + rj], StringComparison.Ordinal))
            {
                FlushPending();
                output.Add(new DiffRow(offset + li + 1, left[offset + li], offset + rj + 1, right[offset + rj], DiffKind.Unchanged));
                li++;
                rj++;
            }
            else if (dp[li + 1, rj] >= dp[li, rj + 1])
            {
                pendingRemoved.Add((offset + li + 1, left[offset + li]));
                li++;
            }
            else
            {
                pendingAdded.Add((offset + rj + 1, right[offset + rj]));
                rj++;
            }
        }
        while (li < m) { pendingRemoved.Add((offset + li + 1, left[offset + li])); li++; }
        while (rj < n) { pendingAdded.Add((offset + rj + 1, right[offset + rj])); rj++; }
        FlushPending();
    }

    private static void DiffCoreWindow(string[] left, string[] right, int offset, int m, int n, List<DiffRow> output)
    {
        int paired = Math.Min(m, n);
        for (int k = 0; k < paired; k++)
        {
            string l = left[offset + k];
            string r = right[offset + k];
            output.Add(new DiffRow(
                offset + k + 1, l,
                offset + k + 1, r,
                string.Equals(l, r, StringComparison.Ordinal) ? DiffKind.Unchanged : DiffKind.Modified));
        }
        for (int k = paired; k < m; k++)
            output.Add(new DiffRow(offset + k + 1, left[offset + k], null, "", DiffKind.Removed));
        for (int k = paired; k < n; k++)
            output.Add(new DiffRow(null, "", offset + k + 1, right[offset + k], DiffKind.Added));
    }

    private static string[] SplitLines(string text)
    {
        if (text.Length == 0) return [];
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }
}
