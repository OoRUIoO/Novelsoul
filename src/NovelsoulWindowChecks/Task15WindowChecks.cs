using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 3 (DSH-Task-15) WPF window checks: selection-to-memo &amp; selection-to-character linking,
/// bidirectional provenance jumping (panel, tile, character list, character modal, return button),
/// per-book isolation, workspace state persistence across restarts (book/chapter/scroll/caret/
/// rail/navigation/font size), corrupt/deleted fallbacks, non-mutation on read-only close, and
/// three-language completeness.
/// </summary>
internal static partial class Program
{
    private static void RunTask15WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task15 workspace link & state");

        string caseRoot = Path.Combine(root, "task15-win");
        var localStore = new BookStore(Path.Combine(caseRoot, "Books"));

        string longParagraphs = string.Join("\n", Enumerable.Range(1, 140).Select(i => $"第 {i} 段雨夜长街上的脚步声与雾灯回响。"));
        var bookA = new Book
        {
            Title = "联动窗口·甲书",
            Entries =
            {
                new Entry
                {
                    Kind = "章节",
                    Title = "第一章 雾夜",
                    Text = "序言第一行。\n青石桥边站着一位披风客，手中提着一盏幽蓝风灯。\n" + longParagraphs
                },
                new Entry
                {
                    Kind = "章节",
                    Title = "第二章 驿站",
                    Text = "第二章的壁炉火光摇曳。"
                }
            }
        };
        KbCard existingHero = CharacterModel.Create(bookA, "沈砚");
        localStore.Save(bookA);

        var bookB = new Book
        {
            Title = "联动窗口·乙书",
            Entries =
            {
                new Entry
                {
                    Kind = "章节",
                    Title = "乙书序章",
                    Text = "海港钟声响起。\n" + longParagraphs
                },
                new Entry
                {
                    Kind = "章节",
                    Title = "乙书第二章",
                    Text = "另一段长正文。\n" + longParagraphs
                }
            }
        };
        localStore.Save(bookB);

        Entry aCh1 = bookA.Entries[0];
        Entry aCh2 = bookA.Entries[1];
        Entry bCh2 = bookB.Entries[1];

        var window = OpenWindow(localStore);
        string? lastMsg = null;
        SetPrivateField(window, "notice", (Action<string, string>)((msg, _) => lastMsg = msg));

        try
        {
            SelectBook(window, bookA.Id);
            Settle(window);

            var editor = Field<TextBox>(window, "editor");
            var memoPanel = Field<MemoPanel>(window, "memoPanel");
            var charPanel = Field<CharacterPanel>(window, "characterHost");
            var toMemoBtn = Field<Button>(window, "selectionToMemoButton");
            var linkCharBtn = Field<Button>(window, "selectionLinkCharButton");
            var returnBtn = Field<Button>(window, "returnToSourceButton");
            var chapters = Field<ListBox>(window, "chapters");

            // ------------------------------------------------ 1. Selection state & context menu
            editor.Select(0, 0);
            Settle(window);
            Check(!toMemoBtn.IsEnabled && !linkCharBtn.IsEnabled && returnBtn.Visibility == Visibility.Collapsed,
                "selection action buttons stay disabled without selected text and return button stays hidden");
            Check(editor.ContextMenu != null && editor.ContextMenu.Items.Count >= 6,
                "manuscript editor provides a context menu including selection linking actions");

            // ------------------------------------------------ 2. Save selection as memo & jump round-trip
            string memoExcerpt = "一盏幽蓝风灯";
            int memoOffset = editor.Text.IndexOf(memoExcerpt, StringComparison.Ordinal);
            editor.Focus();
            editor.Select(memoOffset, memoExcerpt.Length);
            Settle(window);
            Check(toMemoBtn.IsEnabled && linkCharBtn.IsEnabled,
                "selecting non-blank manuscript text enables both selection linking buttons");

            string chapterBeforeLink = editor.Text;
            RaiseClick(toMemoBtn);
            Settle(window);

            Memo? savedMemo = memoPanel.CurrentBook?.Memos?.FirstOrDefault(m => !m.Deleted && m.Source != null);
            Check(savedMemo != null &&
                  savedMemo.Source!.EntryId == aCh1.Id &&
                  savedMemo.Source.Excerpt == memoExcerpt &&
                  savedMemo.Source.StartOffset == memoOffset &&
                  editor.Text == chapterBeforeLink &&
                  !Field<bool>(window, "toolsCollapsed") &&
                  memoPanel.IsVisible &&
                  memoPanel.CurrentMemoId == savedMemo.Id &&
                  memoPanel.JumpSourceButton.Visibility == Visibility.Visible,
                "SaveSelectionAsMemo persists MemoSource without modifying manuscript text and focuses the new memo");

            // Switch to chapter 2, then jump back from MemoPanel
            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == aCh2.Id);
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry")?.Id == aCh2.Id,
                "switched away to chapter 2 before testing jump-to-source");

            RaiseClick(memoPanel.JumpSourceButton);
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry")?.Id == aCh1.Id &&
                  editor.SelectedText == memoExcerpt &&
                  returnBtn.Visibility == Visibility.Visible &&
                  Equals(returnBtn.Content, L.T("W.ReturnToMemo")),
                "MemoPanel JumpSource switches back to source chapter, selects the excerpt, and shows Return to Note");

            // Click Return to Note
            RaiseClick(returnBtn);
            Settle(window);
            Check(returnBtn.Visibility == Visibility.Collapsed &&
                  memoPanel.IsVisible &&
                  memoPanel.CurrentMemoId == savedMemo!.Id,
                "clicking Return to Note selects the origin memo and hides the return button");

            // Floating MemoTileWindow also jumps to source
            InvokePrivate(window, "OpenMemoTile", savedMemo!.Id);
            Settle(window);
            var tile = Application.Current.Windows.OfType<MemoTileWindow>()
                .Single(t => t.Owner == window && t.MemoId == savedMemo.Id);
            Check(tile.JumpSourceButton.Visibility == Visibility.Visible,
                "MemoTileWindow exposes the Jump to Source button for linked memos");
            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == aCh2.Id);
            Settle(window);
            RaiseClick(tile.JumpSourceButton);
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry")?.Id == aCh1.Id &&
                  editor.SelectedText == memoExcerpt,
                "MemoTileWindow Jump to Source locates the source chapter and highlights the excerpt");
            tile.CloseWithoutFlush();
            Settle(window);

            // Insert text before the excerpt -> fuzzy relocation still highlights the exact phrase
            editor.Text = "临时插入在最前面的新段落。\n" + editor.Text;
            InvokePrivate(window, "Save");
            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == aCh2.Id);
            Settle(window);
            RaiseClick(memoPanel.JumpSourceButton);
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry")?.Id == aCh1.Id &&
                  editor.SelectedText == memoExcerpt,
                "jumping to source still highlights the exact excerpt after earlier paragraphs are edited");

            // Minimum window size 760x520 with long memo + source bar keeps delete/float hit-testable
            window.Width = 760;
            window.Height = 520;
            memoPanel.MemoBodyBox.Text = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"第 {i} 行来源长便签"));
            memoPanel.FlushNow();
            Settle(window);
            var memoDeleteBtn = Field<Button>(memoPanel, "deleteButton");
            var memoFloatBtn = memoPanel.FloatButton;
            var delPt = memoDeleteBtn.TranslatePoint(new Point(memoDeleteBtn.ActualWidth / 2, memoDeleteBtn.ActualHeight / 2), window);
            var floatPt = memoFloatBtn.TranslatePoint(new Point(memoFloatBtn.ActualWidth / 2, memoFloatBtn.ActualHeight / 2), window);
            var delHit = window.InputHitTest(delPt) as DependencyObject;
            var floatHit = window.InputHitTest(floatPt) as DependencyObject;
            Check(memoDeleteBtn.IsVisible && delHit != null && (delHit == memoDeleteBtn || memoDeleteBtn.IsAncestorOf(delHit)) &&
                  memoFloatBtn.IsVisible && floatHit != null && (floatHit == memoFloatBtn || memoFloatBtn.IsAncestorOf(floatHit)),
                "delete and pop-out buttons stay visible and hit-testable with Source bar + long text at 760x520");

            window.Width = 1150;
            window.Height = 760;
            Settle(window);

            // ------------------------------------------------ 3. Link selection to existing & new character
            string heroExcerpt = "青石桥边站着一位披风客";
            int heroOffset = editor.Text.IndexOf(heroExcerpt, StringComparison.Ordinal);
            editor.Select(heroOffset, heroExcerpt.Length);
            Settle(window);

            LinkCharacterDialog.Override = (_, _) => new LinkCharacterChoice(existingHero.Id, null);
            try { RaiseClick(linkCharBtn); }
            finally { LinkCharacterDialog.Override = null; }
            Settle(window);

            KbCard? reloadedHero = BookStore.ReadBackup(localStore.PathFor(bookA)).Knowledge?.FindCard(existingHero.Id);
            Check(reloadedHero != null &&
                  reloadedHero.Sources.Any(s => s.EntryId == aCh1.Id && s.Text == heroExcerpt && s.StartOffset == heroOffset) &&
                  charPanel.IsVisible &&
                  charPanel.SourceJumpButton.Visibility == Visibility.Visible,
                "linking selection to an existing character saves KbSource and shows CharacterPanel source jump");

            // Create new character via LinkCharacterDialog
            string newCharExcerpt = "白袍书生";
            int newCharOffset = 0;
            editor.Text = editor.Text + "\n尾声：" + newCharExcerpt + "。";
            InvokePrivate(window, "Save");
            newCharOffset = editor.Text.IndexOf(newCharExcerpt, StringComparison.Ordinal);
            editor.Select(newCharOffset, newCharExcerpt.Length);
            Settle(window);

            LinkCharacterDialog.Override = (_, _) => new LinkCharacterChoice(null, "白袍书生");
            try { RaiseClick(linkCharBtn); }
            finally { LinkCharacterDialog.Override = null; }
            Settle(window);

            KbCard? createdChar = CharacterModel.Characters(BookStore.ReadBackup(localStore.PathFor(bookA)))
                .FirstOrDefault(c => c.Title == "白袍书生");
            Check(createdChar != null &&
                  createdChar.Sources.Count == 1 &&
                  createdChar.Sources[0].Text == newCharExcerpt,
                "linking selection can create a new character and persist its manuscript source");

            // Jump from CharacterPanel -> source -> Return to Character
            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == aCh2.Id);
            Settle(window);
            charPanel.Select(existingHero.Id);
            Settle(window);
            RaiseClick(charPanel.SourceJumpButton);
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry")?.Id == aCh1.Id &&
                  editor.SelectedText == heroExcerpt &&
                  returnBtn.Visibility == Visibility.Visible &&
                  Equals(returnBtn.Content, L.T("W.ReturnToCharacter")),
                "CharacterPanel SourceJumpButton jumps to source chapter, highlights excerpt, and shows Return to Character");

            RaiseClick(returnBtn);
            Settle(window);
            Check(returnBtn.Visibility == Visibility.Collapsed && charPanel.IsVisible,
                "clicking Return to Character hides return button and returns to CharacterPanel");

            // CharacterWindow shows Sources pane and blocks jumping with unsaved edits
            var charWin = new CharacterWindow(charPanel.CurrentBook!, existingHero.Id);
            try
            {
                charWin.Show();
                Settle(charWin);
                var jumpButtons = Descendants<Button>(charWin)
                    .Where(b => Equals(b.Content, L.T("Char.JumpSource"))).ToList();
                Check(jumpButtons.Count == 1, "CharacterWindow displays the Sources section with a Jump button");

                charWin.BeginEdit();
                charWin.NameBox.Text = "沈砚·未保存";
                RaiseClick(jumpButtons[0]);
                Settle(charWin);
                Check(charWin.IsVisible && charWin.PendingJumpSource == null &&
                      Field<TextBlock>(charWin, "statusText").Text == L.T("Char.SaveBeforeJump"),
                    "CharacterWindow refuses to jump while unsaved edits exist and warns the author");

                SetPrivateField(charWin, "dirty", false);
                SetPrivateField(charWin, "editing", false);
                InvokePrivate(charWin, "Rebuild");
                Settle(charWin);
                var cleanJump = Descendants<Button>(charWin)
                    .First(b => Equals(b.Content, L.T("Char.JumpSource")));
                RaiseClick(cleanJump);
                Settle(charWin);
                Check(charWin.PendingJumpSource?.Text == heroExcerpt,
                    "clean CharacterWindow records PendingJumpSource and closes to let WriterWindow jump");
            }
            finally { if (charWin.IsVisible) charWin.Close(); }

            // Book switching clears return button
            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == aCh2.Id);
            Settle(window);
            RaiseClick(charPanel.SourceJumpButton);
            Settle(window);
            Check(returnBtn.Visibility == Visibility.Visible, "return button is visible before switching books");
            SelectBook(window, bookB.Id);
            Settle(window);
            Check(returnBtn.Visibility == Visibility.Collapsed &&
                  Field<Book?>(window, "currentBook")?.Id == bookB.Id,
                "switching books clears the jump return button to enforce strict book isolation");

            // ------------------------------------------------ 4. Three-language switch on new controls
            L.ClearMissingKeys();
            L.Set("ja-JP");
            Settle(window);
            Check(Equals(toMemoBtn.Content, L.T("W.SelectionToMemo")) &&
                  Equals(linkCharBtn.Content, L.T("W.SelectionLinkChar")),
                "selection bar buttons update in Japanese");
            L.Set("en-US");
            Settle(window);
            Check(Equals(toMemoBtn.Content, "Save to note") &&
                  Equals(linkCharBtn.Content, "Link to character"),
                "selection bar buttons update in English");
            L.Set("zh-CN");
            Settle(window);
            Check(L.MissingKeys.Count == 0,
                "Phase 3 three-language switches leave zero missing localization keys");

            // ------------------------------------------------ 5. Workspace state persistence across restart
            InvokePrivate(window, "SetUserToolWidth", 316.0);
            if (Field<bool>(window, "toolsCollapsed")) InvokePrivate(window, "ExpandTools");
            RaiseClick(Field<Button>(window, "characterTab"));
            if (!Field<bool>(window, "navCollapsed")) InvokePrivate(window, "CollapseNavigation");
            var fontBox = Field<ComboBox>(window, "fontSizeBox");
            fontBox.SelectedItem = 22;

            chapters.SelectedItem = chapters.Items.OfType<Entry>().Single(e => e.Id == bCh2.Id);
            Settle(window);

            int targetCaret = Math.Min(editor.Text.Length - 10, 1200);
            editor.CaretIndex = targetCaret;
            var sv = InvokePrivate(window, "FindEditorScrollViewer") as ScrollViewer;
            if (sv != null)
            {
                sv.ScrollToVerticalOffset(320);
                Settle(window);
            }
            double recordedOffset = sv?.VerticalOffset ?? 0;
            Check(recordedOffset > 50, $"editor scrolled to a non-zero vertical offset before close ({recordedOffset:F1})");

            // Capture disk hashes of both books to verify reopening/closing read-only does not touch book JSONs
            window.Close();
            Pump();
        }
        finally
        {
            if (window.IsVisible) { window.Close(); Pump(); }
        }

        byte[] bookABytesBefore = File.ReadAllBytes(localStore.PathFor(bookA));
        byte[] bookBBytesBefore = File.ReadAllBytes(localStore.PathFor(bookB));

        // Reopen a brand new WriterWindow against the same shelf
        var reopened = OpenWindow(localStore);
        try
        {
            Settle(reopened);
            var reEditor = Field<TextBox>(reopened, "editor");
            var reSv = InvokePrivate(reopened, "FindEditorScrollViewer") as ScrollViewer;
            var reFontBox = Field<ComboBox>(reopened, "fontSizeBox");

            Check(Field<Book?>(reopened, "currentBook")?.Id == bookB.Id &&
                  Field<Entry?>(reopened, "currentEntry")?.Id == bCh2.Id,
                "reopening WriterWindow automatically restores the last opened book and chapter");
            Check(!Field<bool>(reopened, "toolsCollapsed") &&
                  Math.Abs(Field<double>(reopened, "userToolWidth") - 316.0) < 0.5 &&
                  Field<object>(reopened, "rightSection").ToString() == "Character" &&
                  Field<bool>(reopened, "navCollapsed") &&
                  Equals(reFontBox.SelectedItem, 22) &&
                  Math.Abs(reEditor.FontSize - 22) < 0.1,
                "reopening restores right rail visibility/width/tab, left navigation collapse, and font size");
            Check(reEditor.CaretIndex > 500 && reSv != null && reSv.VerticalOffset > 50,
                $"reopening restores chapter caret ({reEditor.CaretIndex}) and scroll offset ({reSv?.VerticalOffset:F1})");
        }
        finally
        {
            reopened.Close();
            Pump();
        }

        Check(File.ReadAllBytes(localStore.PathFor(bookA)).SequenceEqual(bookABytesBefore) &&
              File.ReadAllBytes(localStore.PathFor(bookB)).SequenceEqual(bookBBytesBefore),
            "reopening and closing without manuscript edits never alters book JSON files");

        // Corrupt workspace-state.json & deleted last book graceful fallback
        File.WriteAllText(localStore.WorkspaceStatePath, "{corrupt");
        var fallbackWin = OpenWindow(localStore);
        try
        {
            Settle(fallbackWin);
            Check(Field<Book?>(fallbackWin, "currentBook") != null &&
                  Field<bool>(fallbackWin, "toolsCollapsed") &&
                  !Field<bool>(fallbackWin, "navCollapsed"),
                "corrupt workspace-state.json falls back cleanly to defaults without blocking startup");
        }
        finally
        {
            fallbackWin.Close();
            Pump();
        }

        // Delete the remembered book externally and verify startup picks the remaining book
        var stateWithMissingBook = new WorkspaceState { LastBookId = bookB.Id };
        WorkspaceStateStore.Save(localStore.WorkspaceStatePath, stateWithMissingBook);
        localStore.Delete(bookB);

        var afterDeleteWin = OpenWindow(localStore);
        try
        {
            Settle(afterDeleteWin);
            Check(Field<Book?>(afterDeleteWin, "currentBook")?.Id == bookA.Id,
                "missing remembered LastBookId falls back to the first available book on the shelf");
        }
        finally
        {
            afterDeleteWin.Close();
            Pump();
        }

        _ = lastMsg;
    }
}
