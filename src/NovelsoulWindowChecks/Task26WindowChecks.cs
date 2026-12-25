using System.IO;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private static void RunTask26WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-26 window checks (find/replace, snapshots & diff, writing stats & focus timer)");
        string parent = Path.Combine(root, "task26-win");
        string booksDir = Path.Combine(parent, "Books");
        Directory.CreateDirectory(booksDir);
        var store = new BookStore(booksDir);

        var book = new Book
        {
            Title = "第十四阶段测试书",
            Entries =
            [
                new Entry { Kind = "章节", Title = "第一章 初逢", Text = "青云山风起。\n林渊踏入山门。" },
                new Entry { Kind = "章节", Title = "第二章 离别", Text = "林渊告别青云山。" },
                new Entry { Kind = "设定·角色", Title = "旧设定·林渊", Text = "林渊设定不变。" }
            ]
        };
        store.Save(book);

        var win = new WriterWindow(store);
        try
        {
            win.Show();
            Settle(win);
            var editor = Field<TextBox>(win, "editor");

            // 1. Find & Replace window: preview, whole-book replace, undo syncs editor
            var findWin = win.OpenFindReplaceWindow(focusReplace: false);
            Check(findWin != null, "Task26: FindReplaceWindow opens for active book");
            findWin!.WholeBookCheck.IsChecked = true;
            findWin.QueryBox.Text = "林渊";
            findWin.ReplaceBox.Text = "苏沉";
            findWin.RunPreview();
            Settle(findWin);
            Check(findWin.MatchCount == 2, "Task26: FindReplaceWindow previews 2 chapter matches (skips legacy setting)");

            findWin.ConfirmReplaceAll = _ => true;
            bool replaced = findWin.ReplaceAllMatches();
            Settle(win);
            Check(replaced && editor.Text.Contains("苏沉"),
                "Task26: ReplaceAll syncs active editor text");
            Check(findWin.UndoLastReplace() && editor.Text.Contains("林渊"),
                "Task26: UndoLastReplace restores active editor text");
            findWin.Close();
            Pump();

            // 2. Chapter Snapshot & Diff window
            var snapWin = win.OpenChapterSnapshotWindow();
            Check(snapWin != null, "Task26: ChapterSnapshotWindow opens for current chapter");
            int beforeSnapCount = snapWin!.SnapshotList.Items.Count;
            var createdSnap = snapWin.CreateManualSnapshot("改稿前");
            Check(createdSnap != null && snapWin.SnapshotList.Items.Count == beforeSnapCount + 1 &&
                  snapWin.SelectedSnapshot?.Id == createdSnap.Id,
                "Task26: Manual snapshot created and listed");
            Check(Directory.GetFiles(booksDir, "*.json").Length == 1,
                "Task26: Books directory stays clean with no snapshot files");

            editor.Text = "青云山风起。\n林渊独行山道。\n新增一行。";
            Settle(win);
            snapWin.RefreshDiff();
            Check(snapWin.SummaryText.Text.Contains("1") && snapWin.DiffRowsControl.Items.Count >= 2,
                "Task26: Snapshot Diff updates when editor text changes");

            snapWin.ConfirmRestore = _ => true;
            bool restored = snapWin.RestoreSelectedSnapshot();
            Settle(win);
            Check(restored && editor.Text == "青云山风起。\n林渊踏入山门。" && snapWin.SnapshotList.Items.Count >= 2,
                "Task26: Restoring snapshot reverts prose and creates automatic safety backup");
            snapWin.Close();
            Pump();

            // 3. Writing Stats & Focus Timer window
            var statsWin = win.OpenWritingStatsWindow();
            statsWin.DailyGoalBox.Text = "3000";
            statsWin.BookGoalBox.Text = "50000";
            Check(statsWin.SaveGoals() && statsWin.DailyGoalText.Text.Contains("3000"),
                "Task26: WritingStatsWindow saves daily and book goals");

            statsWin.SelectPreset(15);
            statsWin.ToggleStartPause();
            Check(statsWin.TimerDisplayText.Text == "15:00" && statsWin.StartPauseButton.Content?.ToString() == L.T("Stats.FocusPause"),
                "Task26: Focus timer starts with selected preset");
            statsWin.ToggleStartPause();
            Check(statsWin.StartPauseButton.Content?.ToString() == L.T("Stats.FocusResume"),
                "Task26: Focus timer pauses cleanly");

            // 4. 3-language switch check with zero missing keys
            bool langOk = true;
            foreach (string lang in new[] { "zh-CN", "ja-JP", "en-US" })
            {
                L.Set(lang);
                statsWin.ApplyLanguage();
                if (L.MissingKeys.Count > 0) langOk = false;
            }
            L.Set("zh-CN");
            statsWin.ApplyLanguage();
            Check(langOk, "Task26: Task26 UI switches across ZH/JA/EN with zero missing keys");
            statsWin.Close();
            Pump();

            // 5. Minimum 760x520 layout check with footer capsules visible
            win.Width = 760;
            win.Height = 520;
            Settle(win);
            var statsBtn = Field<Button>(win, "statsTodayButton");
            var focusBtn = Field<Button>(win, "focusTimerButton");
            Check(statsBtn.IsVisible && focusBtn.IsVisible && editor.ActualWidth > 180,
                "Task26: Footer stats capsules and editor remain usable at 760x520");
        }
        finally
        {
            win.Close();
            Pump();
        }
    }
}
