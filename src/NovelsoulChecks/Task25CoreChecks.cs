using System.Text;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

internal static class Task25CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        Console.WriteLine("[stage] task25 core checks (volumes, outline synopsis & plot beats)");
        string dir = Path.Combine(root, "task25-core");
        Directory.CreateDirectory(dir);
        var store = new BookStore(dir);

        // 1. Legacy book without volumes/outline stays clean (WhenWritingNull)
        var legacy = new Book
        {
            Title = "旧书兼容",
            Entries = [new Entry { Kind = "章节", Title = "第一章", Text = "正文内容" }]
        };
        store.Save(legacy);
        string legacyJson = File.ReadAllText(store.PathFor(legacy));
        check(!legacyJson.Contains("\"Volumes\"", StringComparison.Ordinal) &&
              !legacyJson.Contains("\"VolumeId\"", StringComparison.Ordinal) &&
              !legacyJson.Contains("\"Synopsis\"", StringComparison.Ordinal) &&
              !legacyJson.Contains("\"Beats\"", StringComparison.Ordinal),
              "Task25: legacy books omit Volumes/VolumeId/Synopsis/Beats fields when null");

        // 2. Volume CRUD, stats, move, assign, reorder & delete-keeps-chapters
        var book = new Book
        {
            Title = "长篇测试",
            Entries =
            [
                new Entry { Kind = "设定·角色", Title = "旧设定卡", Text = "保留位置" },
                new Entry { Kind = "章节", Title = "第一章", Text = "一二三 四五" },
                new Entry { Kind = "章节", Title = "第二章", Text = "六七八九" },
                new Entry { Kind = "章节", Title = "第三章", Text = "十" }
            ]
        };
        Entry ch1 = book.Entries[1];
        Entry ch2 = book.Entries[2];
        Entry ch3 = book.Entries[3];

        BookVolume v1 = VolumeOutlineModel.CreateVolume(book, "第一卷 起势");
        BookVolume v2 = VolumeOutlineModel.CreateVolume(book, "第二卷 风波");
        VolumeOutlineModel.AssignChapterToVolume(book, ch1, v1.Id);
        VolumeOutlineModel.AssignChapterToVolume(book, ch2, v1.Id);
        VolumeOutlineModel.AssignChapterToVolume(book, ch3, v2.Id);

        VolumeStats s1 = VolumeOutlineModel.GetVolumeStats(book, v1.Id);
        check(s1.ChapterCount == 2 && s1.WordCount == 9 && VolumeOutlineModel.GetBookWordCount(book) == 10,
              "Task25: volume and whole-book word counts count non-whitespace characters accurately");

        check(VolumeOutlineModel.RenameVolume(book, v1.Id, "第一卷 潜龙") && v1.Title == "第一卷 潜龙",
              "Task25: renaming a volume keeps its stable ID");

        check(VolumeOutlineModel.MoveVolume(book, v2.Id, -1) &&
              book.Volumes![0].Id == v2.Id &&
              book.Entries.Where(e => e.Kind == "章节").First().Id == ch3.Id &&
              book.Entries[0].Kind == "设定·角色",
              "Task25: moving a volume reorders chapters by volume while preserving legacy setting position");

        // Cross-volume drag reorder
        VolumeOutlineModel.ReorderChapter(book, ch1, ch3, insertAfter: true);
        check(ch1.VolumeId == v2.Id &&
              VolumeOutlineModel.GetVolumeStats(book, v2.Id).ChapterCount == 2,
              "Task25: cross-volume ReorderChapter transfers VolumeId cleanly");

        // Delete volume keeps all chapters intact
        check(VolumeOutlineModel.DeleteVolume(book, v2.Id) &&
              book.Entries.Count(e => e.Kind == "章节") == 3 &&
              ch3.VolumeId == null && ch1.VolumeId == null,
              "Task25: deleting a volume preserves all chapters and moves them to ungrouped");

        // 3. Chapter synopsis & beats CRUD + round-trip persistence
        ch1.Synopsis = "主角初入京城，暗中观察各方势力。";
        ChapterBeat b1 = VolumeOutlineModel.AddBeat(ch1, "入城", "盘缠见底");
        ChapterBeat b2 = VolumeOutlineModel.AddBeat(ch1, "遇险", "茶楼冲突");
        VolumeOutlineModel.ToggleBeatDone(ch1, b1.Id);
        VolumeOutlineModel.MoveBeat(ch1, b2.Id, -1);
        check(ch1.Beats![0].Id == b2.Id && ch1.Beats[1].Done && VolumeOutlineModel.HasOutlineContent(ch1),
              "Task25: chapter beat add/move/toggle operations work deterministically");

        store.Save(book);
        Book reloaded = store.Load(new List<string>()).Single(b => b.Id == book.Id);
        Entry reloadedCh1 = reloaded.Entries.Single(e => e.Id == ch1.Id);
        check(reloaded.Volumes is { Count: 1 } &&
              reloadedCh1.Synopsis == "主角初入京城，暗中观察各方势力。" &&
              reloadedCh1.Beats is { Count: 2 } &&
              reloadedCh1.Beats[0].Title == "遇险" &&
              reloadedCh1.Beats[1].Done,
              "Task25: volumes, synopsis, and plot beats persist through BookStore save/load");

        VolumeOutlineModel.RemoveBeat(reloadedCh1, reloadedCh1.Beats![0].Id);
        check(reloadedCh1.Beats.Count == 1, "Task25: RemoveBeat removes only target beat");

        // 4. AI context builder includes synopsis without modifying prose
        string origText = reloadedCh1.Text;
        string sysPrompt = AiContextBuilder.BuildSystemPrompt(
            reloaded, reloadedCh1, new AiContextOptions(IncludeCurrentChapter: true), AiHardwareTier.Standard);
        check(sysPrompt.Contains("【本章章纲】主角初入京城", StringComparison.Ordinal) &&
              reloadedCh1.Text == origText,
              "Task25: AiContextBuilder includes chapter synopsis read-only without mutating prose");

        // 5. TXT importer recognizes standalone volume lines & volume prefixes; exporter preserves volumes
        string txt = """
            第一卷 山雨欲来
            第1章 夜雨
            雨声渐密。
            第2章 灯火
            城门未关。

            第二卷 惊雷
            第3章 破局
            一声雷响。
            """;
        TxtImportPreview preview = TxtBookImporter.ParseBytes(Encoding.UTF8.GetBytes(txt), "分卷导入测试");
        Book imported = TxtBookImporter.CreateBook(preview);
        check(imported.Volumes is { Count: 2 } &&
              imported.Volumes[0].Title == "第一卷 山雨欲来" &&
              imported.Volumes[1].Title == "第二卷 惊雷" &&
              imported.Entries.Count == 3 &&
              imported.Entries[0].VolumeId == imported.Volumes[0].Id &&
              imported.Entries[2].VolumeId == imported.Volumes[1].Id,
              "Task25: TxtBookImporter auto-creates volumes and assigns chapters from standalone volume headings");

        string exported = ManuscriptText.FormatBook(imported);
        check(exported.Contains("=== 第一卷 山雨欲来 ===", StringComparison.Ordinal) &&
              exported.Contains("=== 第二卷 惊雷 ===", StringComparison.Ordinal) &&
              exported.IndexOf("=== 第一卷 山雨欲来 ===", StringComparison.Ordinal) < exported.IndexOf("第1章 夜雨", StringComparison.Ordinal),
              "Task25: ManuscriptText.FormatBook(Book) exports volume headers in order");

        // 6. Plain TXT without volumes never invents Volumes
        string plainTxt = "第1章 开始\n正文甲。\n第2章 继续\n正文乙。";
        Book plainImported = TxtBookImporter.CreateBook(TxtBookImporter.ParseBytes(Encoding.UTF8.GetBytes(plainTxt), "普通无卷书"));
        check(plainImported.Volumes == null &&
              ManuscriptText.FormatBook(plainImported) == ManuscriptText.FormatBook(plainImported.Entries),
              "Task25: plain TXT without volumes creates no Volumes and preserves legacy export output");
    }
}
