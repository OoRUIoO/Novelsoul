using System.IO;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novelsoul;
/// <summary>One deleted book version kept in the local recycle bin, outside the shelf folder.</summary>
public sealed record TrashEntry(
    Guid BookId, string BookPath, string Folder, string Title, int ChapterCount,
    DateTimeOffset DeletedAt, long Size);
/// <summary>One plot beat card attached to a chapter's outline.</summary>
public sealed class ChapterBeat
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public bool Done { get; set; }
}

/// <summary>One volume grouping chapters inside a book (optional, backward-compatible).</summary>
public sealed class BookVolume
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "第一卷";
    public bool Collapsed { get; set; }
}

public sealed class Entry : INotifyPropertyChanged
{
    private string title = "未命名";
    public event PropertyChangedEventHandler? PropertyChanged;
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Kind { get; set; } = "章节";
    [JsonRequired]
    public string Title
    {
        get => title;
        set
        {
            if (title == value) return;
            title = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }
    [JsonRequired] public string Text { get; set; } = "";
    /// <summary>Optional owning volume ID for two-level Volume -> Chapter organization.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? VolumeId { get; set; }
    /// <summary>Optional chapter synopsis/outline summary shown in the split outline panel.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Synopsis { get; set; }
    /// <summary>Optional ordered plot beat cards for this chapter.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ChapterBeat>? Beats { get; set; }
    public override string ToString() => $"[{Kind}] {Title}";
}
public sealed class Book : INotifyPropertyChanged
{
    private string title = "未命名小说";
    public event PropertyChangedEventHandler? PropertyChanged;
    [JsonRequired] public int SchemaVersion { get; set; } = 1;
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired]
    public string Title
    {
        get => title;
        set
        {
            if (title == value) return;
            title = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }
    [JsonRequired] public List<Entry> Entries { get; set; } = new();
    /// <summary>Per-book custom knowledge base. Null for old books that never created one.</summary>
    public KnowledgeBase? Knowledge { get; set; }
    /// <summary>Per-book map. Null until this book gets its first marker.</summary>
    public NovelMap? Map { get; set; }
    /// <summary>
    /// Per-book notes. Null for books written before day 16, so an old book that is merely read
    /// and re-saved without notes is never widened into the newer layout.
    /// </summary>
    public List<Memo>? Memos { get; set; }
    /// <summary>Per-book codex folder hierarchy. Null until the book uses custom/materialized folders.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CodexFolder>? CodexFolders { get; set; }
    /// <summary>Optional ordered list of volumes grouping chapters. Null for legacy flat books.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BookVolume>? Volumes { get; set; }
    /// <summary>Optional per-book global story timeline and character/relation evolution records.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorldTimeline? Timeline { get; set; }
    public KnowledgeBase EnsureKnowledge() => Knowledge ??= new KnowledgeBase();
    public NovelMap EnsureMap() => Map ??= new NovelMap();
    public List<Memo> EnsureMemos() => Memos ??= new List<Memo>();
    public List<CodexFolder> EnsureCodexFolders() => CodexFolders ??= new List<CodexFolder>();
    public List<BookVolume> EnsureVolumes() => Volumes ??= new List<BookVolume>();
    public WorldTimeline EnsureTimeline() => Timeline ??= new WorldTimeline();
    public Entry? AdjacentChapter(Entry chapter, int direction)
    {
        if (chapter.Kind != "章节" || direction is not (-1 or 1)) return null;
        int index = Entries.IndexOf(chapter);
        if (index < 0) return null;
        for (int i = index + direction; i >= 0 && i < Entries.Count; i += direction)
            if (Entries[i].Kind == "章节") return Entries[i];
        return null;
    }
    public void SwapChapters(Entry first, Entry second)
    {
        int a = Entries.IndexOf(first);
        int b = Entries.IndexOf(second);
        if (a < 0 || b < 0 || first.Kind != "章节" || second.Kind != "章节")
            throw new ArgumentException("只能移动本书的章节。");
        (Entries[a], Entries[b]) = (Entries[b], Entries[a]);
    }
    public override string ToString() => Title;
}
public sealed class BookStore
{
    public string Root { get; }
    /// <summary>Local recycle bin. It is deliberately a sibling of <see cref="Root"/>, never inside it.</summary>
    public string TrashRoot { get; }
    /// <summary>Shared local map template library, kept beside <see cref="Root"/> and created lazily.</summary>
    public string MapTemplateRoot { get; }
    /// <summary>Per-chapter history snapshots directory, deliberately kept beside <see cref="Root"/> and created lazily.</summary>
    public string SnapshotsRoot { get; }
    /// <summary>Workspace UI &amp; reading-position state file path, isolated per shelf.</summary>
    public string WorkspaceStatePath { get; }
    /// <summary>Local AI (Ollama) configuration file path, isolated per shelf and never stored inside books.</summary>
    public string AiSettingsPath { get; }
    /// <summary>Daily writing stats &amp; goals file path, isolated per shelf and never stored inside books.</summary>
    public string WritingStatsPath { get; }
    /// <summary>Path of the exact pre-upgrade copy written by the most recent version upgrade save.</summary>
    public string? LastUpgradeBackup { get; private set; }
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public BookStore(string? root = null, string? trashRoot = null)
    {
        Root = Path.TrimEndingDirectorySeparator(root ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Novelsoul", "Books"));
        Directory.CreateDirectory(Root);
        string parent = Path.GetDirectoryName(Root) ?? Root;
        TrashRoot = Path.TrimEndingDirectorySeparator(
            trashRoot ?? Path.Combine(parent, "Trash"));
        MapTemplateRoot = Path.TrimEndingDirectorySeparator(
            Path.Combine(parent, "MapTemplates"));
        SnapshotsRoot = Path.TrimEndingDirectorySeparator(
            Path.Combine(parent, "Snapshots"));
        bool isBooksFolder = string.Equals(Path.GetFileName(Root), "Books", StringComparison.OrdinalIgnoreCase);
        WorkspaceStatePath = isBooksFolder
            ? Path.Combine(parent, "workspace-state.json")
            : Path.Combine(Root, "workspace-state.json");
        AiSettingsPath = isBooksFolder
            ? Path.Combine(parent, "ai-settings.json")
            : Path.Combine(Root, "ai-settings.json");
        WritingStatsPath = isBooksFolder
            ? Path.Combine(parent, "writing-stats.json")
            : Path.Combine(Root, "writing-stats.json");
        // Create lazily in Delete/TemplateStore: unavailable sibling folders must not block
        // startup or normal reading/writing of the book shelf.
    }
    public string PathFor(Book book) => Path.Combine(Root, book.Id.ToString("N") + ".json");

    public void CheckWritable()
    {
        var probe = new Book();
        string target = PathFor(probe);
        // Use the regular create and replace operations in the shelf itself.
        Save(probe);
        try
        {
            probe.Title = "Novelsoul write check";
            Save(probe);
            if (ReadBackup(target).Title != probe.Title) throw new IOException(target);
        }
        finally
        {
            File.Delete(target);
            File.Delete(target + ".bak");
        }
    }

    /// <summary>
    /// Verifies that the shelf directory allows creating, replacing, and deleting book files.
    /// Returns false with a readable message when the target directory is read-only or blocked.
    /// </summary>
    public bool TryCheckWritable(out string? error)
    {
        error = null;
        try
        {
            CheckWritable();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Moves the current book file into Trash/&lt;bookId&gt;/&lt;timestamp-guid&gt;/. The move is a
    /// same-volume rename, so the book is never half-written or permanently erased. Existing backups
    /// stay where they were; this only takes the live file off the shelf.
    /// </summary>
    public TrashEntry Delete(Book book)
    {
        string source = PathFor(book);
        if (!File.Exists(source))
            throw new FileNotFoundException("找不到要删除的小说文件，可能已被移走。", source);
        string bookFolder = Path.Combine(TrashRoot, book.Id.ToString("N"));
        string folder = Path.Combine(bookFolder, TrashStamp());
        Directory.CreateDirectory(folder);
        string destination = Path.Combine(folder, Path.GetFileName(source));
        try
        {
            // File.Move never overwrites. A cross-volume move copies first, which is still safe:
            // the source only disappears after the copy is complete.
            File.Move(source, destination);
        }
        catch
        {
            TryDeleteEmpty(folder);
            TryDeleteEmpty(bookFolder);
            throw;
        }
        return Describe(book.Id, destination, folder);
    }

    public List<TrashEntry> ListTrash()
    {
        var entries = new List<TrashEntry>();
        if (!Directory.Exists(TrashRoot)) return entries;
        foreach (string bookFolder in Directory.GetDirectories(TrashRoot))
        {
            foreach (string folder in Directory.GetDirectories(bookFolder))
            {
                string? bookPath = Directory.GetFiles(folder, "*.json").FirstOrDefault();
                if (bookPath == null) continue;
                try
                {
                    var book = ReadBackup(bookPath);
                    if (!book.Id.ToString("N").Equals(Path.GetFileName(bookFolder), StringComparison.OrdinalIgnoreCase))
                        continue;
                    entries.Add(Describe(book.Id, bookPath, folder));
                }
                catch
                {
                    // A damaged item stays visible only as its folder; it is never deleted silently.
                }
            }
        }
        return entries.OrderByDescending(entry => entry.DeletedAt).ToList();
    }

    /// <summary>
    /// Reads a deleted book back to the shelf. A book with the same ID is never overwritten; the
    /// caller has to keep or remove it explicitly.
    /// </summary>
    public Book RestoreTrash(TrashEntry entry)
    {
        string trashRoot = Path.GetFullPath(TrashRoot) + Path.DirectorySeparatorChar;
        string source = Path.GetFullPath(entry.BookPath);
        if (!source.StartsWith(trashRoot, StringComparison.OrdinalIgnoreCase))
            throw new IOException("回收站条目不在回收站目录内。");
        var book = ReadBackup(source);
        string target = PathFor(book);
        if (File.Exists(target))
            throw new IOException("书架中已有编号相同的小说，未覆盖。");
        // File.Move refuses to overwrite, closing the gap between the check above and the move.
        File.Move(source, target);
        TryDeleteEmpty(entry.Folder);
        TryDeleteEmpty(Path.GetDirectoryName(entry.Folder) ?? "");
        return book;
    }

    private static TrashEntry Describe(Guid bookId, string bookPath, string folder)
    {
        var book = ReadBackup(bookPath);
        var info = new FileInfo(bookPath);
        return new TrashEntry(bookId, bookPath, folder, book.Title,
            book.Entries.Count(entry => entry.Kind == "章节"), DeletedAt(folder, info), info.Length);
    }

    private static string TrashStamp() =>
        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" +
        Guid.NewGuid().ToString("N");

    private static DateTimeOffset DeletedAt(string folder, FileInfo file)
    {
        string name = Path.GetFileName(folder);
        if (name.Length >= 19 && DateTime.TryParseExact(name[..19], "yyyyMMdd-HHmmss-fff",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var stamp))
            return new DateTimeOffset(stamp, TimeSpan.Zero).ToLocalTime();
        return new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero).ToLocalTime();
    }

    private static void TryDeleteEmpty(string folder)
    {
        try
        {
            if (folder.Length > 0 && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    public List<Book> Load(List<string> errors)
    {
        var books = new List<Book>();
        foreach (string path in Directory.GetFiles(Root, "*.json"))
        {
            // App preferences and workspace state are not manuscripts, even in a legacy/test directory
            // where settings and book files were accidentally placed together.
            string fileName = Path.GetFileName(path);
            if (string.Equals(fileName, "settings.json", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "workspace-state.json", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "ai-settings.json", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "writing-stats.json", StringComparison.OrdinalIgnoreCase))
                continue;
            try
            {
                var book = ReadBackup(path);
                if (!book.Id.ToString("N").Equals(Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("版本或编号不匹配");
                books.Add(book);
            }
            catch (Exception ex) { errors.Add(Path.GetFileName(path) + ": " + ex.Message); }
        }
        return books.OrderBy(b => b.Title).ToList();
    }
    public static Book ReadBackup(string path)
    {
        using var stream = File.OpenRead(path);
        var book = JsonSerializer.Deserialize<Book>(stream) ?? throw new InvalidDataException("备份没有小说数据。");
        Validate(book);
        return book;
    }
    private static void Validate(Book book)
    {
        if (book.SchemaVersion is not (1 or 2 or 3 or 4 or 5 or 6))
            throw new InvalidDataException("不支持此小说数据版本。");
        if (book.Id == Guid.Empty || string.IsNullOrWhiteSpace(book.Title) || book.Entries == null)
            throw new InvalidDataException("小说编号、标题或条目列表无效。");
        // Version 1 is exactly the sixth-generation layout and must stay untouched on read.
        if (book.SchemaVersion == 1 && book.Knowledge != null)
            throw new InvalidDataException("版本 1 的小说不能包含知识库数据。");
        if (book.SchemaVersion == 1 && book.Map != null)
            throw new InvalidDataException("版本 1 的小说不能包含地图数据。");
        // Version 2 introduced the knowledge base; maps only exist from version 3 onwards.
        if (book.SchemaVersion == 2 && book.Map != null)
            throw new InvalidDataException("版本 2 的小说不能包含地图数据，请重新打开后再保存地图。");
        // Terrain is the version 4 payload and must never hide in a version 3 file.
        if (book.SchemaVersion == 3 && book.Map?.Terrain != null)
            throw new InvalidDataException("版本 3 的小说不能包含地形数据，请使用本版本重新保存。");
        // Template application records are the version 5 payload. Day 15 already wrote them into
        // version 2-4 files, so they are read and kept as-is here; the next real save upgrades the
        // file to version 5 and stores an exact byte snapshot first. Only a damaged record (empty
        // template ID, impossible version, duplicate entry) is rejected, by StructureProblem below.
        //
        // Day 16 payloads (notes, character markers) are only ever written by this build, which
        // always stamps version 6, so finding them in an older container means the file was
        // hand-edited or truncated. Earlier builds did write two other day-16 fields without
        // bumping the version (tile asset keys and cross-category reference fields); those files
        // are legal history and are read here, then upgraded on the next save. They are therefore
        // deliberately not rejected below.
        if (book.SchemaVersion < 6)
        {
            if (book.Memos?.Count > 0)
                throw new InvalidDataException("版本 " + book.SchemaVersion + " 的小说不能包含便签数据，请使用本版本重新保存。");
            if (book.CodexFolders?.Count > 0)
                throw new InvalidDataException("版本 " + book.SchemaVersion + " 的小说不能包含设定集文件夹数据，请使用本版本重新保存。");
            if (book.Map?.SubMaps?.Count > 0 ||
                (book.Map?.Markers?.Any(m => m?.ChildMapId != null || m?.MemoId != null) == true))
                throw new InvalidDataException("版本 " + book.SchemaVersion + " 的小说不能包含多级地图或设定集关联数据，请使用本版本重新保存。");
            if (book.Knowledge?.Types.Any(type => type.IsCharacter) == true)
                throw new InvalidDataException("版本 " + book.SchemaVersion + " 的小说不能包含角色分类标记，请使用本版本重新保存。");
            if (book.Knowledge?.Types.Any(type => type.Fields.Any(field => field.RoleKey != null)) == true)
                throw new InvalidDataException("版本 " + book.SchemaVersion + " 的小说不能包含角色基础字段，请使用本版本重新保存。");
        }
        var ids = new HashSet<Guid>();
        foreach (var entry in book.Entries)
        {
            if (entry == null || entry.Id == Guid.Empty || !ids.Add(entry.Id) ||
                string.IsNullOrWhiteSpace(entry.Title) || string.IsNullOrWhiteSpace(entry.Kind) || entry.Text == null)
                throw new InvalidDataException("条目缺少内容字段、编号无效或编号重复。");
        }
        if (book.Knowledge != null && KnowledgeRules.StructuralProblem(book.Knowledge) is { } problem)
            throw new InvalidDataException("知识库数据无效：" + problem);
        if (MemoModel.StructuralProblem(book) is { } memoProblem)
            throw new InvalidDataException("便签数据无效：" + memoProblem);
        if (CodexRules.StructuralProblem(book) is { } codexProblem)
            throw new InvalidDataException("设定集数据无效：" + codexProblem);
        if (book.SchemaVersion >= 3 && MapRules.ValidationProblem(book) is { } mapProblem)
            throw new InvalidDataException("地图数据无效：" + mapProblem);
    }
    public void ExportBackup(Book book, string destination)
    {
        string relative = Path.GetRelativePath(Root, destination);
        if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("请选择小说数据目录以外的位置。");
        WriteBook(book, destination, null);
    }
    public string? RestoreBackup(Book book, bool replaceExisting)
    {
        Validate(book);
        string target = PathFor(book);
        if (!replaceExisting)
        {
            WriteBook(book, target, null);
            return null;
        }
        if (!File.Exists(target)) throw new FileNotFoundException("找不到需要替换的原文件。", target);
        string snapshot = target + ".before-restore-" + Guid.NewGuid().ToString("N") + ".bak";
        // Keep this snapshot separate from the rotating previous-save backup.
        WriteBook(book, target, snapshot, requireExisting: true);
        return snapshot;
    }
    public void Save(Book book)
    {
        string target = PathFor(book);
        LastUpgradeBackup = null;
        int previousVersion = book.SchemaVersion;
        var previousKnowledge = book.Knowledge;
        var previousMap = book.Map;
        if (book.Knowledge != null)
        {
            // A failed knowledge save must never reach the file: report every blocking problem.
            var problems = KnowledgeRules.Validate(book.Knowledge)
                .Where(issue => issue.Level == KbIssueLevel.Error).Select(issue => issue.Message).ToList();
            if (problems.Count > 0)
                throw new InvalidDataException("知识库还有 " + problems.Count + " 个问题，尚未保存：" +
                    string.Join("；", problems.Take(6)) + (problems.Count > 6 ? "；……" : ""));
        }
        try
        {
            bool hasKnowledge = book.Knowledge is { IsEmpty: false };
            bool hasSubMaps = book.Map?.SubMaps is { Count: > 0 };
            bool hasTerrain = book.Map?.Terrain != null || (book.Map?.SubMaps?.Any(s => s?.Map?.Terrain != null) == true);
            bool hasMap = hasTerrain || hasSubMaps || book.Map is { IsEmpty: false };
            bool hasTemplateUse = book.Knowledge?.AppliedTemplates.Count > 0;
            bool hasMemos = book.Memos?.Count > 0;
            bool hasCodexFolders = book.CodexFolders?.Count > 0;
            // Day 16 stores character categories inside the knowledge base and free-form notes on
            // the book. Version 5 readers would drop both, so any such payload forces version 6.
            bool hasRoleMarkers = book.Knowledge?.Types.Any(type =>
                type.IsCharacter || type.Fields.Any(field => field.RoleKey != null)) == true;
            // Two more day-16 additions are silently dropped by every older reader and used to be
            // written without a version bump (a v4 tile map, a v2 cross-category reference):
            // the stable tile asset key and a reference field that accepts any target type.
            bool hasAssetKeys = book.Map?.Terrain?.Definitions.Any(definition =>
                !string.IsNullOrWhiteSpace(definition.AssetKey)) == true;
            bool hasTask18Map = hasSubMaps || MapRules.HasV6Features(book.Map);
            bool hasAnyTarget = book.Knowledge?.Types.Any(type =>
                type.Fields.Any(field => field.AnyTarget)) == true;
            // A version 3/4 map stays attached even when every cell and marker is erased: dropping
            // the payload would silently downgrade a file that already used the newer layout.
            if (previousVersion <= 2 && !hasMap) book.Map = null;
            if (hasMemos || hasCodexFolders || hasRoleMarkers || hasAssetKeys || hasTask18Map || hasAnyTarget || previousVersion >= 6)
                book.SchemaVersion = 6;
            // Version 5 is the template-record layout. Only introduce it when a record exists, and
            // never lower an existing v5 file: old readers would silently drop the record.
            else if (hasTemplateUse || previousVersion == 5)
                book.SchemaVersion = 5;
            else if (previousVersion == 4)
                book.SchemaVersion = 4;
            else if (hasTerrain)
                book.SchemaVersion = 4;
            else if (previousVersion == 1)
            {
                if (!hasKnowledge) book.Knowledge = null;
                // The map is the newer layout: a book containing it must never be written as v1/v2,
                // otherwise an older reader would silently drop the marks on its next save.
                book.SchemaVersion = hasMap ? 3 : hasKnowledge ? 2 : 1;
            }
            else if (previousVersion == 2 && hasMap)
                book.SchemaVersion = 3;
            Validate(book);
            bool existingFile = File.Exists(target);
            bool day16Upgrade = (hasMemos || hasCodexFolders || hasRoleMarkers || hasAssetKeys || hasTask18Map || hasAnyTarget) && previousVersion < 6;
            bool templateUpgrade = !day16Upgrade && hasTemplateUse && previousVersion < 5;
            bool terrainUpgrade = hasTerrain && previousVersion < 4;
            bool mapUpgrade = hasMap && !terrainUpgrade && previousVersion < 3;
            bool knowledgeUpgrade = previousVersion == 1 && hasKnowledge && !mapUpgrade && !terrainUpgrade;
            string? upgradeSnapshot = existingFile && (day16Upgrade || templateUpgrade || terrainUpgrade || mapUpgrade || knowledgeUpgrade)
                ? target + (day16Upgrade ? ".before-day16-v" + previousVersion + "-"
                    : templateUpgrade ? ".before-template-v" + previousVersion + "-"
                    : terrainUpgrade ? ".before-terrain-v" + previousVersion + "-"
                    : mapUpgrade ? ".before-map-v" + previousVersion + "-" : ".before-kb-v1-") +
                  Guid.NewGuid().ToString("N") + ".bak"
                : null;
            // The replacement and its recovery copy are one operation on disk.
            WriteBook(book, target, upgradeSnapshot ?? target + ".bak", requireExisting: upgradeSnapshot != null);
            LastUpgradeBackup = upgradeSnapshot;
        }
        catch
        {
            book.SchemaVersion = previousVersion;
            book.Knowledge = previousKnowledge;
            book.Map = previousMap;
            throw;
        }
    }
    private static void WriteBook(Book book, string target, string? backup, bool requireExisting = false)
    {
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(book, Options);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            if (backup != null && File.Exists(backup))
            {
                FileAttributes attrs = File.GetAttributes(backup);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(backup, attrs & ~FileAttributes.ReadOnly);
            }
            // NTFS atomic replacement with brief backoff for transient AV/indexer locks.
            // A failed operation leaves the in-memory book intact.
            int[] delaysMs = { 40, 80, 150 };
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (backup != null && (requireExisting || File.Exists(target)))
                        File.Replace(temp, target, backup, true);
                    else
                        File.Move(temp, target);
                    break;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < delaysMs.Length)
                {
                    Thread.Sleep(delaysMs[attempt]);
                }
            }
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }
}
