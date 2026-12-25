using System.Text.RegularExpressions;
using Novelsoul;

namespace NovelsoulChecks;

internal static class Task26CoreChecks
{
    public static void Run(Action<bool, string> check)
    {
        RunFindReplaceChecks(check);
        RunSnapshotAndDiffChecks(check);
        RunWritingStatsAndTimerChecks(check);
        RunLocalizationChecks(check);
    }

    private static void RunFindReplaceChecks(Action<bool, string> check)
    {
        var ch1 = new Entry { Kind = "章节", Title = "第一章", Text = "林渊走入青云宗。\nlinyuan抬头看天。" };
        var ch2 = new Entry { Kind = "章节", Title = "第二章", Text = "林渊再次回到青云宗。" };
        var setting = new Entry { Kind = "设定·角色", Title = "林渊", Text = "林渊是旧设定。" };
        var book = new Book { Title = "查找测试书", Entries = [ch1, setting, ch2] };

        // Current chapter only
        var hitsCh1 = FindReplaceEngine.FindAll(book, ch1, new("林渊", "", WholeBook: false), out string? err);
        check(err == null && hitsCh1.Count == 1 && hitsCh1[0].EntryId == ch1.Id && hitsCh1[0].LineNumber == 1,
            "Task26: FindAll current chapter returns exact match and line number");

        // Whole book ignores legacy settings
        var hitsAll = FindReplaceEngine.FindAll(book, ch1, new("林渊", "", WholeBook: true), out err);
        check(err == null && hitsAll.Count == 2 && hitsAll.All(h => h.EntryId != setting.Id),
            "Task26: FindAll whole book skips legacy setting entries");

        // Case-insensitive vs MatchCase
        var hitsNoCase = FindReplaceEngine.FindAll(book, ch1, new("LINYUAN", "", MatchCase: false), out err);
        var hitsCase = FindReplaceEngine.FindAll(book, ch1, new("LINYUAN", "", MatchCase: true), out err);
        check(err == null && hitsNoCase.Count == 1 && hitsCase.Count == 0,
            "Task26: FindAll respects MatchCase flag");

        // Regex capture group preview & invalid regex error
        var preview = FindReplaceEngine.PreviewReplacements(book, ch1, new(@"(青云)(宗)", "$1派", UseRegex: true, WholeBook: true), out err);
        check(err == null && preview.Count == 2 && preview[0].AfterText == "青云派",
            "Task26: PreviewReplacements supports regex capture groups without editing text");

        _ = FindReplaceEngine.FindAll(book, ch1, new("[unclosed", "", UseRegex: true), out string? rxErr);
        check(!string.IsNullOrWhiteSpace(rxErr),
            "Task26: Invalid regex returns readable error instead of throwing");

        // Zero-width regex must not hang
        var zeroHits = FindReplaceEngine.FindAll(book, ch1, new("^", "X", UseRegex: true), out err);
        check(err == null && zeroHits.Count == 0,
            "Task26: Zero-width regex matches are safely skipped");

        // ReplaceAll skips legacy setting and supports UndoReplace
        ReplaceUndoBatch? batch = FindReplaceEngine.ReplaceAll(
            book, ch1, new("林渊", "苏沉", WholeBook: true),
            out int replaced, out int affected, out err);
        check(err == null && batch != null && replaced == 2 && affected == 2 &&
              ch1.Text.StartsWith("苏沉") && ch2.Text.StartsWith("苏沉") &&
              setting.Text == "林渊是旧设定。",
            "Task26: ReplaceAll replaces only chapters and leaves legacy settings untouched");

        // Cross-book undo is rejected
        var otherBook = new Book { Title = "别册", Entries = [new Entry { Kind = "章节", Title = "甲", Text = "不动" }] };
        check(FindReplaceEngine.UndoReplace(otherBook, batch!) == 0,
            "Task26: UndoReplace rejects undo batch from a different book");

        int restored = FindReplaceEngine.UndoReplace(book, batch!);
        check(restored == 2 && ch1.Text.StartsWith("林渊") && ch2.Text.StartsWith("林渊"),
            "Task26: UndoReplace restores original text for all affected chapters");

        // Single replace
        var singleHit = FindReplaceEngine.FindAll(book, ch1, new("青云宗"), out _).Single();
        ReplaceUndoBatch? singleBatch = FindReplaceEngine.ReplaceSingle(book, ch1, singleHit, new("青云宗", "太虚门"), out err);
        check(err == null && singleBatch != null && ch1.Text.Contains("太虚门"),
            "Task26: ReplaceSingle updates only targeted match");
        FindReplaceEngine.UndoReplace(book, singleBatch!);
        check(ch1.Text.Contains("青云宗"), "Task26: UndoReplace reverts single replacement");
    }

    private static void RunSnapshotAndDiffChecks(Action<bool, string> check)
    {
        string tempParent = Path.Combine(Path.GetTempPath(), "novelsoul-t26-snap-" + Guid.NewGuid().ToString("N"));
        string booksDir = Path.Combine(tempParent, "Books");
        try
        {
            var store = new BookStore(booksDir);
            string expectedSnapRoot = Path.Combine(tempParent, "Snapshots");
            check(string.Equals(Path.GetFullPath(store.SnapshotsRoot), Path.GetFullPath(expectedSnapRoot), StringComparison.OrdinalIgnoreCase),
                "Task26: BookStore.SnapshotsRoot lives outside Books directory");

            var chapter = new Entry { Kind = "章节", Title = "第一章", Text = "第一行\n第二行\n第三行" };
            var book = new Book { Title = "快照测试书", Entries = [chapter] };
            store.Save(book);

            var manual1 = ChapterSnapshotStore.CreateSnapshot(store.SnapshotsRoot, book.Id, chapter, "初稿", isAuto: false);
            check(manual1 != null && Directory.GetFiles(booksDir, "*.json").Length == 1,
                "Task26: Creating snapshot writes outside Books shelf folder");

            // Auto snapshot deduplication
            var autoDup = ChapterSnapshotStore.CreateSnapshot(store.SnapshotsRoot, book.Id, chapter, "", isAuto: true);
            check(autoDup == null, "Task26: Auto snapshot skips identical content");

            // Auto snapshot trimming keeps manual snapshots
            for (int i = 0; i < 6; i++)
            {
                chapter.Text = $"版本 {i}\n第二行";
                ChapterSnapshotStore.CreateSnapshot(store.SnapshotsRoot, book.Id, chapter, $"auto-{i}", isAuto: true, maxAutoKeep: 3);
            }
            var listed = ChapterSnapshotStore.ListSnapshots(store.SnapshotsRoot, book.Id, chapter.Id);
            check(listed.Count(s => !s.IsAuto) == 1 && listed.Count(s => s.IsAuto) == 3,
                "Task26: Auto snapshot trimming preserves manual snapshots and caps auto count");

            // Corrupt JSON tolerance
            string chFolder = ChapterSnapshotStore.ChapterFolder(store.SnapshotsRoot, book.Id, chapter.Id);
            File.WriteAllText(Path.Combine(chFolder, "corrupt.json"), "{not-valid-json");
            var listedWithCorrupt = ChapterSnapshotStore.ListSnapshots(store.SnapshotsRoot, book.Id, chapter.Id);
            check(listedWithCorrupt.Count == 4, "Task26: Corrupt snapshot file is silently skipped");

            // Restore creates safety backup
            chapter.Text = "改写后的正文";
            var safety = ChapterSnapshotStore.RestoreSnapshot(store.SnapshotsRoot, book.Id, chapter, manual1!, "恢复前备份");
            check(safety != null && safety.Text == "改写后的正文" && chapter.Text == "第一行\n第二行\n第三行",
                "Task26: RestoreSnapshot creates safety backup before reverting prose");

            // Delete snapshot
            check(ChapterSnapshotStore.DeleteSnapshot(store.SnapshotsRoot, safety!),
                "Task26: DeleteSnapshot removes snapshot file");

            // Line diff engine
            var (rows, summary) = LineDiffEngine.Compare("甲\n乙\n丙", "甲\n乙改\n丙\n丁");
            check(summary.ModifiedLines == 1 && summary.AddedLines == 1 && summary.RemovedLines == 0 && summary.UnchangedLines == 2 &&
                  rows.Any(r => r.Kind == DiffKind.Modified && r.LeftText == "乙" && r.RightText == "乙改") &&
                  rows.Any(r => r.Kind == DiffKind.Added && r.RightText == "丁"),
                "Task26: LineDiffEngine accurately reports unchanged, modified, and added lines");

            var (_, emptyDiff) = LineDiffEngine.Compare("相同\n两行", "相同\n两行");
            check(emptyDiff.AddedLines == 0 && emptyDiff.RemovedLines == 0 && emptyDiff.ModifiedLines == 0 && emptyDiff.WordDelta == 0,
                "Task26: LineDiffEngine reports zero diff for identical texts");
        }
        finally
        {
            try { if (Directory.Exists(tempParent)) Directory.Delete(tempParent, true); } catch { }
        }
    }

    private static void RunWritingStatsAndTimerChecks(Action<bool, string> check)
    {
        string tempParent = Path.Combine(Path.GetTempPath(), "novelsoul-t26-stats-" + Guid.NewGuid().ToString("N"));
        string booksDir = Path.Combine(tempParent, "Books");
        try
        {
            var store = new BookStore(booksDir);
            var data = new WritingStatsData();
            Guid bookA = Guid.NewGuid();
            Guid bookB = Guid.NewGuid();
            DateOnly today = new(2026, 12, 23);

            WritingStatsStore.RecordDelta(data, bookA, 500, today.AddDays(-2));
            WritingStatsStore.RecordDelta(data, bookA, 800, today.AddDays(-1));
            WritingStatsStore.RecordDelta(data, bookA, 1200, today);
            WritingStatsStore.RecordDelta(data, bookA, -200, today); // delete does not reduce AddedWords
            WritingStatsStore.RecordDelta(data, bookB, 300, today);
            WritingStatsStore.RecordFocusSeconds(data, 600, today);
            WritingStatsStore.SetDailyGoal(data, 2000);
            WritingStatsStore.SetBookGoal(data, bookA, 10000);
            WritingStatsStore.Save(store.WritingStatsPath, data);

            // Also save a writing-stats.json inside a non-Books folder to ensure BookStore.Load skips it
            string flatDir = Path.Combine(tempParent, "FlatShelf");
            var flatStore = new BookStore(flatDir);
            WritingStatsStore.Save(flatStore.WritingStatsPath, data);
            var loadErrors = new List<string>();
            flatStore.Load(loadErrors);
            check(loadErrors.Count == 0, "Task26: BookStore.Load ignores writing-stats.json without error");

            var loaded = WritingStatsStore.Load(store.WritingStatsPath);
            var summary = WritingStatsStore.GetSummary(loaded, bookA, 2500, today);
            check(summary.TodayAddedWords == 1500 && summary.TodayNetDelta == 1300 &&
                  summary.StreakDays == 3 && summary.TodayFocusMinutes == 10 &&
                  summary.DailyGoalWords == 2000 && summary.BookGoalWords == 10000 &&
                  Math.Abs(summary.DailyProgress - 0.75) < 0.001 &&
                  Math.Abs(summary.BookProgress - 0.25) < 0.001,
                "Task26: WritingStatsStore persists deltas, non-negative added words, streak, focus, and goals");

            var recent = WritingStatsStore.GetRecentDays(loaded, 14, today);
            check(recent.Count == 14 && recent.Last().AddedWords == 1500 && recent.First().AddedWords == 0,
                "Task26: GetRecentDays pads missing dates with zero records");

            // Focus timer state machine
            var timer = new FocusTimerState();
            timer.Start(1, 100, FocusTimerMode.Countdown);
            timer.RecordWordsAdded(45);
            timer.Pause();
            timer.RecordWordsAdded(99); // ignored while paused
            check(timer.Status == FocusTimerStatus.Paused && timer.SessionWordsAdded == 45,
                "Task26: FocusTimerState ignores word additions while paused");
            timer.Resume();
            check(!timer.Tick(30) && timer.FormatDisplay() == "00:30",
                "Task26: FocusTimerState formats remaining countdown accurately");
            check(timer.Tick(30) && timer.Status == FocusTimerStatus.Completed,
                "Task26: FocusTimerState transitions to Completed when countdown hits zero");
            timer.Reset(25);
            check(timer.Status == FocusTimerStatus.Idle && timer.FormatDisplay() == "25:00" && timer.SessionWordsAdded == 0,
                "Task26: FocusTimerState Reset restores preset duration");
        }
        finally
        {
            try { if (Directory.Exists(tempParent)) Directory.Delete(tempParent, true); } catch { }
        }
    }

    private static void RunLocalizationChecks(Action<bool, string> check)
    {
        var placeholderRx = new Regex(@"\{\d+\}");
        var t26Keys = Strings.All.Where(e =>
            e.Key.StartsWith("Find.", StringComparison.Ordinal) ||
            e.Key.StartsWith("Snap.", StringComparison.Ordinal) ||
            e.Key.StartsWith("Stats.", StringComparison.Ordinal)).ToList();

        bool allOk = t26Keys.Count >= 60;
        foreach (var entry in t26Keys)
        {
            if (string.IsNullOrWhiteSpace(entry.Zh) || string.IsNullOrWhiteSpace(entry.Ja) || string.IsNullOrWhiteSpace(entry.En))
            {
                allOk = false;
                break;
            }
            var zhP = placeholderRx.Matches(entry.Zh).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            var jaP = placeholderRx.Matches(entry.Ja).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            var enP = placeholderRx.Matches(entry.En).Select(m => m.Value).Distinct().OrderBy(x => x).ToList();
            if (!zhP.SequenceEqual(jaP) || !zhP.SequenceEqual(enP))
            {
                allOk = false;
                break;
            }
        }
        check(allOk, $"Task26: All {t26Keys.Count} Task26 strings are non-empty with matching placeholders across ZH/JA/EN");
    }
}
