using System.IO;
using System.Text;

namespace Novelsoul;

public static class ManuscriptText
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static bool Matches(Entry entry, string query) =>
        (entry.Title?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
        (entry.Text?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);

    public static Entry ReadChapter(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var content = bytes.AsSpan();
        if (content.StartsWith(Encoding.UTF8.Preamble))
            content = content[Encoding.UTF8.Preamble.Length..];
        string text = Utf8.GetString(content);
        if (text.Contains('\0'))
            throw new InvalidDataException("文本含有空字符，请先另存为 UTF-8 纯文本。");
        return new Entry { Kind = "章节", Title = Path.GetFileNameWithoutExtension(path), Text = text };
    }

    public static string FormatBook(IEnumerable<Entry> entries) =>
        string.Join(Environment.NewLine + Environment.NewLine,
            entries.Where(entry => entry.Kind == "章节").Select(entry =>
                entry.Title + Environment.NewLine + entry.Text));

    public static string FormatBook(Book book)
    {
        if (!VolumeOutlineModel.HasVolumes(book))
            return FormatBook(book.Entries);

        var blocks = new List<string>();
        Guid? lastVolId = null;
        bool sawUngroupedHeader = false;
        foreach (Entry entry in book.Entries.Where(e => e.Kind == "章节"))
        {
            BookVolume? vol = VolumeOutlineModel.FindVolume(book, entry.VolumeId);
            if (vol != null)
            {
                if (lastVolId != vol.Id)
                {
                    blocks.Add($"=== {vol.Title} ===");
                    lastVolId = vol.Id;
                }
            }
            else if (blocks.Count > 0 && !sawUngroupedHeader)
            {
                blocks.Add($"=== {Localization.T("Vol.Ungrouped")} ===");
                lastVolId = null;
                sawUngroupedHeader = true;
            }
            blocks.Add(entry.Title + Environment.NewLine + entry.Text);
        }
        return string.Join(Environment.NewLine + Environment.NewLine, blocks);
    }

    public static void WriteExport(string path, string text)
    {
        if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
            throw new IOException("请选择扩展名为 .txt 的导出文件。");
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(Utf8.GetBytes(text));
            stream.Flush(true);
        }
        File.Move(temporaryPath, path, overwrite: true);
    }

    /// <summary>
    /// Locates an excerpt inside a chapter body, preferring the recorded offset when it still
    /// matches, falling back to nearest text search if earlier paragraphs were edited, and finally
    /// clamping the offset if the excerpt was rewritten.
    /// </summary>
    public static (int Start, int Length) LocateExcerpt(string? body, string? excerpt, int? startOffset, int? length)
    {
        if (string.IsNullOrEmpty(body)) return (0, 0);

        if (startOffset is >= 0 && length is > 0 && startOffset.Value + length.Value <= body.Length)
        {
            if (string.IsNullOrEmpty(excerpt) ||
                string.Equals(body.Substring(startOffset.Value, length.Value), excerpt, StringComparison.Ordinal))
                return (startOffset.Value, length.Value);
        }

        if (!string.IsNullOrWhiteSpace(excerpt))
        {
            var hit = FindClosestOccurrence(body, excerpt, startOffset);
            if (hit != null) return hit.Value;

            string trimmed = excerpt.Trim();
            if (!string.Equals(trimmed, excerpt, StringComparison.Ordinal) && trimmed.Length > 0)
            {
                hit = FindClosestOccurrence(body, trimmed, startOffset);
                if (hit != null) return hit.Value;
            }
        }

        if (startOffset is >= 0)
            return (Math.Min(startOffset.Value, body.Length), 0);

        return (0, 0);
    }

    private static (int Start, int Length)? FindClosestOccurrence(string body, string needle, int? hintOffset)
    {
        int bestStart = -1;
        int bestDistance = int.MaxValue;
        int index = 0;
        while (index <= body.Length - needle.Length)
        {
            int found = body.IndexOf(needle, index, StringComparison.Ordinal);
            if (found < 0) break;
            if (hintOffset is not { } hint)
                return (found, needle.Length);

            int distance = Math.Abs(found - hint);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestStart = found;
                if (distance == 0) break;
            }
            index = found + 1;
        }
        return bestStart >= 0 ? (bestStart, needle.Length) : null;
    }
}
