using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 2 (DSH-Task-14) WPF window checks: floral-notepaper colour picking &amp; filtering,
/// minimum-window button visibility with long text, floating sticky tile lifecycle (singleton
/// activation, two-way sync, auto-close on delete, flush-and-close on book switch), quick idea
/// dialog validation &amp; capture, and three-language localization completeness.
/// </summary>
internal static partial class Program
{
    private static void RunTask14WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task14 floral memo");

        string caseRoot = Path.Combine(root, "task14-win");
        var localStore = new BookStore(Path.Combine(caseRoot, "Books"));

        var bookA = new Book
        {
            Title = "花笺窗口·甲书",
            Entries = { new Entry { Kind = "章节", Title = "第一章", Text = "夜雨落瓦。" } }
        };
        Memo m1 = MemoModel.New(bookA, "伏笔·古井", "井底刻着旧朝年号。");
        Memo m2 = MemoModel.New(bookA, "角色·红衣", "初次登场于茶肆。", "sakura");
        localStore.Save(bookA);

        var bookB = new Book
        {
            Title = "花笺窗口·乙书",
            Entries = { new Entry { Kind = "章节", Title = "序幕", Text = "海雾漫上堤岸。" } }
        };
        Memo b1 = MemoModel.New(bookB, "乙书独立灵感", "沉船遗物清单。", "mist");
        localStore.Save(bookB);

        var window = OpenWindow(localStore);
        string? lastMsg = null;
        SetPrivateField(window, "notice", (Action<string, string>)((msg, _) => lastMsg = msg));

        try
        {
            SelectBook(window, bookA.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "memoTab"));
            Settle(window);

            var panel = Field<MemoPanel>(window, "memoPanel");
            panel.SelectMemoById(m1.Id);
            Settle(window);

            // ------------------------------------------------ 1. Colour pick & filter
            InvokePrivate(panel, "PickEditorColor", "lavender");
            Settle(window);
            var editorFrame = Field<Border>(panel, "editorFrame");
            Color expectedBg = (Color)ColorConverter.ConvertFromString(MemoColors.Resolve("lavender").Background);
            Check(MemoModel.Find(panel.CurrentBook!, m1.Id)?.ColorKey == "lavender" &&
                  editorFrame.Background is SolidColorBrush bg && bg.Color == expectedBg &&
                  MemoModel.Find(BookStore.ReadBackup(localStore.PathFor(bookA)), m1.Id)?.ColorKey == "lavender",
                "picking lavender colour updates the model, editor paper background, and disk");

            panel.SetColorFilter("sakura");
            Settle(window);
            Check(panel.MemoList.Items.Count == 1 && panel.ActiveColorFilter == "sakura",
                "colour filter narrows the memo card list to matching notes");
            panel.SetColorFilter(null);
            Settle(window);
            Check(panel.MemoList.Items.Count == 2,
                "clearing colour filter restores all active memos");

            // ------------------------------------------------ 2. Minimum window long text hit-test
            window.Width = 760;
            window.Height = 520;
            panel.SelectMemoById(m1.Id);
            panel.MemoBodyBox.Text = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"第 {i} 行超长灵感记录内容"));
            panel.FlushNow();
            Settle(window);

            var deleteBtn = Field<Button>(panel, "deleteButton");
            var floatBtn = panel.FloatButton;
            var delPt = deleteBtn.TranslatePoint(new Point(deleteBtn.ActualWidth / 2, deleteBtn.ActualHeight / 2), window);
            var floatPt = floatBtn.TranslatePoint(new Point(floatBtn.ActualWidth / 2, floatBtn.ActualHeight / 2), window);
            var delHit = window.InputHitTest(delPt) as DependencyObject;
            var floatHit = window.InputHitTest(floatPt) as DependencyObject;
            Check(deleteBtn.IsVisible && deleteBtn.IsEnabled && delHit != null &&
                  (delHit == deleteBtn || deleteBtn.IsAncestorOf(delHit)) &&
                  floatBtn.IsVisible && floatBtn.IsEnabled && floatHit != null &&
                  (floatHit == floatBtn || floatBtn.IsAncestorOf(floatHit)),
                "delete and pop-out buttons stay visible and hit-testable with long memo text at 760x520");

            window.Width = 1150;
            window.Height = 760;
            Settle(window);

            // ------------------------------------------------ 3. Floating sticky tile lifecycle
            InvokePrivate(window, "OpenMemoTile", m1.Id);
            Settle(window);
            var tiles = Application.Current.Windows.OfType<MemoTileWindow>().Where(t => t.Owner == window).ToList();
            Check(tiles.Count == 1 && tiles[0].MemoId == m1.Id && tiles[0].Topmost,
                "opening a floating tile opens one topmost sticky window for the memo");

            InvokePrivate(window, "OpenMemoTile", m1.Id);
            Settle(window);
            tiles = Application.Current.Windows.OfType<MemoTileWindow>().Where(t => t.Owner == window).ToList();
            Check(tiles.Count == 1,
                "popping out the same memo twice activates the existing tile without duplicating");

            MemoTileWindow tile = tiles[0];
            tile.TileBodyBox.Text = "磁贴窗口修改后的最新伏笔。";
            Check(tile.FlushNow(), "flushing a tile persists its edit to disk");
            Settle(window);
            Check(panel.MemoBodyBox.Text == "磁贴窗口修改后的最新伏笔。" &&
                  MemoModel.Find(BookStore.ReadBackup(localStore.PathFor(bookA)), m1.Id)?.Text == "磁贴窗口修改后的最新伏笔。",
                "tile edits sync back to MemoPanel and survive reload");

            // Main-panel delete automatically closes the floating tile for that memo
            panel.ConfirmHook = _ => true;
            panel.SelectMemoById(m1.Id);
            InvokePrivate(panel, "DeleteCurrent");
            Settle(window);
            Check(!Application.Current.Windows.OfType<MemoTileWindow>().Any(t => t.Owner == window && t.MemoId == m1.Id),
                "deleting a memo in the panel closes its floating tile automatically");

            // Book switch flushes and closes open tiles of the previous book
            panel.SelectMemoById(m2.Id);
            InvokePrivate(window, "OpenMemoTile", m2.Id);
            Settle(window);
            var m2Tile = Application.Current.Windows.OfType<MemoTileWindow>().Single(t => t.Owner == window && t.MemoId == m2.Id);
            m2Tile.TileBodyBox.Text = "切书前在贴片里写的最后一句";
            SelectBook(window, bookB.Id);
            Settle(window);
            Check(!Application.Current.Windows.OfType<MemoTileWindow>().Any(t => t.Owner == window) &&
                  MemoModel.Find(BookStore.ReadBackup(localStore.PathFor(bookA)), m2.Id)?.Text == "切书前在贴片里写的最后一句" &&
                  panel.CurrentBook?.Id == bookB.Id &&
                  MemoModel.Active(panel.CurrentBook!).Single().Id == b1.Id,
                "switching books flushes and closes old-book tiles without leaking across books");

            // ------------------------------------------------ 4. Quick memo capture dialog
            var blankCheckDialog = new QuickMemoDialog();
            RaiseClick(blankCheckDialog.SaveButton);
            Check(blankCheckDialog.Result == null,
                "QuickMemoDialog rejects empty title and body without creating a blank note");
            blankCheckDialog.Close();

            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                var qd = Application.Current.Windows.OfType<QuickMemoDialog>().Single(w => w.Owner == window);
                qd.SelectColor("apricot");
                qd.QuickTitleBox.Text = "乙书闪现灵感";
                qd.QuickBodyBox.Text = "灯塔每夜三更熄灭一次。";
                RaiseClick(qd.SaveButton);
            }));
            InvokePrivate(window, "OpenQuickMemo");
            Settle(window);

            var savedBookB = BookStore.ReadBackup(localStore.PathFor(bookB));
            Memo? captured = MemoModel.Active(savedBookB).FirstOrDefault(m => m.Title == "乙书闪现灵感");
            Check(captured != null &&
                  captured.Text == "灯塔每夜三更熄灭一次。" &&
                  captured.ColorKey == "apricot" &&
                  panel.CurrentMemoId == captured.Id,
                "QuickMemoDialog saves a coloured inspiration note to the current book and selects it");

            // ------------------------------------------------ 5. Three-language switching
            L.ClearMissingKeys();
            L.Set("ja-JP");
            Settle(window);
            string jaFloat = panel.FloatButton.Content as string ?? "";
            string expectedJa = L.T("Memo.Float");
            L.Set("en-US");
            Settle(window);
            string enFloat = panel.FloatButton.Content as string ?? "";
            L.Set("zh-CN");
            Settle(window);
            Check(L.MissingKeys.Count == 0 &&
                  jaFloat == expectedJa && jaFloat != enFloat &&
                  enFloat == "Pop out",
                "floral memo UI switches across zh-CN, ja-JP, and en-US with zero missing keys");
        }
        finally
        {
            foreach (var openTile in Application.Current.Windows.OfType<MemoTileWindow>().Where(t => t.Owner == window).ToArray())
            {
                openTile.CloseWithoutFlush();
            }
            window.Close();
            Pump();
            _ = lastMsg;
        }
    }
}
