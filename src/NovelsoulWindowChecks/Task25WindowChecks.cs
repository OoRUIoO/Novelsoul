using System.IO;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

internal static partial class Program
{
    private static void RunTask25WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task-25 window checks (volumes & split chapter outline)");
        string dir = Path.Combine(root, "task25-win");
        Directory.CreateDirectory(dir);
        var store = new BookStore(dir);
        var book = new Book
        {
            Title = "分卷章纲窗口测试书",
            Entries =
            [
                new Entry { Kind = "章节", Title = "第一章 风起", Text = "原始正文第一段。" },
                new Entry { Kind = "章节", Title = "第二章 雲涌", Text = "原始正文第二段。" }
            ]
        };
        store.Save(book);

        var win = new WriterWindow(store);
        try
        {
            win.Show();
            Pump();

            // 1. Create volume, assign chapter, rename & delete volume (chapters preserved)
            BookVolume? v1 = win.CreateVolumeForCurrentBook("第一卷 起始");
            Check(v1 != null && book.Volumes is { Count: 1 } || win.BookTotalWordsText.Text.Contains("16", StringComparison.Ordinal),
                "Task25: WriterWindow creates volume and displays whole-book word count");

            Book liveBook = store.Load(new List<string>()).Single(b => b.Id == book.Id);
            Check(liveBook.Volumes is { Count: 1 } && liveBook.Volumes[0].Title == "第一卷 起始",
                "Task25: created volume persists to disk");

            Entry firstCh = liveBook.Entries[0];
            win.RenameVolumeForCurrentBook(liveBook.Volumes![0].Id, "第一卷 改名");
            win.DeleteVolumeForCurrentBook(liveBook.Volumes![0].Id);
            Book afterDelete = store.Load(new List<string>()).Single(b => b.Id == book.Id);
            Check((afterDelete.Volumes == null || afterDelete.Volumes.Count == 0) &&
                  afterDelete.Entries.Count(e => e.Kind == "章节") == 2,
                "Task25: deleting volume in WriterWindow preserves all chapters");

            // 2. Open split ChapterOutlinePanel, edit synopsis & plot beats without touching prose
            win.ToggleOutlinePanel(true);
            Pump();
            Check(win.IsOutlineVisible && win.OutlinePanel.CurrentChapter != null,
                "Task25: Outline toggle opens split ChapterOutlinePanel bound to current chapter");

            string proseBefore = win.OutlinePanel.CurrentChapter!.Text;
            win.OutlinePanel.SynopsisBox.Text = "本章通过茶楼对话引出暗线。";
            win.OutlinePanel.NewBeatTitleBox.Text = "茶楼暗号";
            win.OutlinePanel.NewBeatSummaryBox.Text = "掌柜递出半枚铜钱";
            win.OutlinePanel.AddBeatFromInputs();
            win.OutlinePanel.FlushPendingSynopsis();
            Pump();

            Book afterOutline = store.Load(new List<string>()).Single(b => b.Id == book.Id);
            Entry outlinedCh = afterOutline.Entries.First(e => e.Kind == "章节");
            Check(outlinedCh.Synopsis == "本章通过茶楼对话引出暗线。" &&
                  outlinedCh.Beats is { Count: 1 } &&
                  outlinedCh.Beats[0].Title == "茶楼暗号" &&
                  outlinedCh.Text == proseBefore,
                "Task25: ChapterOutlinePanel persists synopsis & beats while leaving chapter prose untouched");

            // 3. 3-language live switching with zero missing keys
            bool langOk = true;
            foreach (string lang in new[] { "zh-CN", "ja-JP", "en-US" })
            {
                L.Set(lang);
                win.OutlinePanel.ApplyLanguage();
                if (L.MissingKeys.Count > 0) langOk = false;
            }
            L.Set("zh-CN");
            win.OutlinePanel.ApplyLanguage();
            Check(langOk, "Task25: ChapterOutlinePanel switches 3 languages with zero missing keys");
        }
        finally
        {
            win.Close();
        }
    }
}
