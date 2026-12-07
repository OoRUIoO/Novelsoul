using System.IO;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 8.5 (DSH-Task-20.5) WPF window checks:
/// - Main window "More" menu showcase import (ZH &amp; JA), duplicate-import non-overwrite &amp; locate, delete + re-import
/// - CharacterGraphWindow rendering 22 characters across 4 factions
/// - CodexWindow 7 template kinds + JumpToSource exact manuscript selection + Return-to-Memo
/// - 3-level MapEditorWindow drill-down (64x64 -&gt; 48x48 -&gt; 32x32) &lt;-&gt; CodexWindow bidirectional jump
/// - Three-language live switching (zh-CN / ja-JP / en-US) with zero missing keys
/// </summary>
internal static partial class Program
{
    private static void RunTask20_5WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task20.5 Three Kingdoms ZH/JA flagship showcase books");

        string caseRoot = Path.Combine(root, "task20_5-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        // Seed one pre-existing user book to verify showcase import never disturbs user books
        var existingUserBook = new Book
        {
            Title = "用户原有书",
            Entries = { new Entry { Kind = "章节", Title = "序章", Text = "用户原有正文。" } }
        };
        store.Save(existingUserBook);

        var window = OpenWindow(store);
        try
        {
            SetTools(window, true);

            // ------------------------------------------------ 1. More menu showcase submenu & importing both editions
            var showcaseMenu = Field<MenuItem>(window, "showcaseMenu");
            var showcaseBoth = Field<MenuItem>(window, "showcaseBothItem");
            var showcaseZh = Field<MenuItem>(window, "showcaseZhItem");
            var showcaseJa = Field<MenuItem>(window, "showcaseJaItem");
            Check(showcaseMenu.Items.Count == 3 &&
                  Equals(showcaseMenu.Header, L.T("W.ShowcaseMenu")),
                "Task 20.5: WriterWindow More menu exposes the Three Kingdoms ZH/JA showcase submenu");

            int importedCount = window.ImportAllShowcaseBooks();
            Settle(window);
            var shelf = Field<ListBox>(window, "shelf");
            var shelfBooks = shelf.Items.OfType<Book>().ToList();
            Book? zhBook = shelfBooks.FirstOrDefault(b => b.Id == BuiltInShowcaseBooks.ChineseBookId);
            Book? jaBook = shelfBooks.FirstOrDefault(b => b.Id == BuiltInShowcaseBooks.JapaneseBookId);
            Check(importedCount == 2 && shelfBooks.Count == 3 && zhBook != null && jaBook != null &&
                  shelfBooks.Any(b => b.Id == existingUserBook.Id),
                "Task 20.5: importing both showcase editions adds ZH & JA books while preserving existing user books");

            // Select ZH book and verify editor, characters, memos, and square map preview
            SelectBook(window, BuiltInShowcaseBooks.ChineseBookId);
            Settle(window);
            var editor = Field<TextBox>(window, "editor");
            var charPanel = Field<CharacterPanel>(window, "characterHost");
            var mapCanvas = Field<Border>(window, "mapCanvas");
            Check(editor.Text.Contains("话说天下大势，分久必合，合久必分", StringComparison.Ordinal) &&
                  CharacterModel.Characters(zhBook!).Count == 22 &&
                  mapCanvas.ActualWidth > 40,
                "Task 20.5: Chinese showcase book loads chapter 1, 22 characters, and square pixel map preview");

            // ------------------------------------------------ 2. Duplicate import protection + delete & re-import
            string customMarker = "\n【用户测试批注】";
            editor.Text += customMarker;
            Invoke(window, "Save");
            Settle(window);

            // Switch to user book, then trigger duplicate import of ZH showcase
            SelectBook(window, existingUserBook.Id);
            Settle(window);
            lastNotice = null;
            SetField(window, "notice", new Action<string, string>((msg, cap) => { lastNotice = msg; lastNoticeCaption = cap; }));
            Book? duplicateResult = window.ImportShowcaseBook(ShowcaseEdition.Chinese);
            Settle(window);
            Check(duplicateResult != null &&
                  duplicateResult.Id == BuiltInShowcaseBooks.ChineseBookId &&
                  Field<Book?>(window, "currentBook")?.Id == BuiltInShowcaseBooks.ChineseBookId &&
                  editor.Text.Contains(customMarker, StringComparison.Ordinal) &&
                  lastNotice != null,
                "Task 20.5: re-importing an existing showcase book locates it and notifies without overwriting author edits");

            // Delete ZH showcase book to Trash, then re-import cleanly and verify subsequent Save works
            SetField(window, "confirmDelete", new Func<Book, bool>(_ => true));
            Invoke(window, "DeleteCurrentBook");
            Settle(window);
            Check(shelf.Items.OfType<Book>().All(b => b.Id != BuiltInShowcaseBooks.ChineseBookId),
                "Task 20.5: deleting the showcase book moves it off the shelf into Trash");

            Book? reimportedZh = window.ImportShowcaseBook(ShowcaseEdition.Chinese);
            Settle(window);
            Check(reimportedZh != null &&
                  !editor.Text.Contains(customMarker, StringComparison.Ordinal) &&
                  editor.Text.Contains("话说天下大势", StringComparison.Ordinal),
                "Task 20.5: re-importing after deletion restores a fresh showcase book");

            // Verify deletedBooks was cleared so editing & saving works on the re-imported book
            editor.Text += " ";
            bool savedAfterReimport = (bool)Invoke(window, "Save")!;
            Settle(window);
            Check(savedAfterReimport,
                "Task 20.5: editing and saving the re-imported showcase book succeeds cleanly");

            // ------------------------------------------------ 3. CharacterGraphWindow on 22 characters
            var graphWindow = new CharacterGraphWindow(reimportedZh!, CharacterModel.Characters(reimportedZh!)[0].Id);
            try
            {
                graphWindow.Show();
                Settle(graphWindow);
                Check(graphWindow.Surface.VisibleNodes.Count == 22 && graphWindow.Surface.VisibleEdges.Count >= 34,
                    $"Task 20.5: CharacterGraphWindow renders all {graphWindow.Surface.VisibleNodes.Count} characters and {graphWindow.Surface.VisibleEdges.Count} directed relations");
            }
            finally
            {
                graphWindow.Close();
                Pump();
            }

            // ------------------------------------------------ 4. CodexWindow: 7 template kinds + JumpToSource
            window.OpenCodexWindow(null);
            Settle(window);
            var codex = window.ActiveCodexWindow!;
            Check(codex is { IsVisible: true }, "Task 20.5: CodexWindow opens for Chinese showcase book");

            List<Memo> zhMemos = MemoModel.Active(reimportedZh!);
            var visitedKinds = new HashSet<CodexTemplateKind>();
            foreach (CodexTemplateKind kind in Enum.GetValues<CodexTemplateKind>())
            {
                Memo? sample = zhMemos.FirstOrDefault(m => (m.Structure?.Kind ?? CodexTemplateKind.Text) == kind);
                if (sample == null) continue;
                codex.SelectItemById(sample.Id);
                Settle(codex);
                visitedKinds.Add(kind);
            }
            Check(visitedKinds.Count == 7,
                "Task 20.5: CodexWindow opens and renders all 7 CodexTemplateKind entries without error");

            Memo chibiMemo = zhMemos.First(m => m.Title.Contains("柴桑与赤壁", StringComparison.Ordinal));
            codex.SelectItemById(chibiMemo.Id);
            Settle(codex);
            RaiseClick(Field<Button>(codex, "jumpSourceBtn"));
            Settle(window);
            var returnBtn = Field<Button>(window, "returnToSourceButton");
            Check(editor.SelectedText == chibiMemo.Source!.Excerpt && returnBtn.Visibility == Visibility.Visible,
                "Task 20.5: Codex JumpToSource navigates to Chapter 9, highlights exact excerpt, and shows Return button");

            // ------------------------------------------------ 5. 3-level MapEditorWindow <-> CodexWindow bidirectional jump
            Invoke(window, "OpenMapEditor");
            Settle(window);
            var mapEditor = Field<MapEditorWindow?>(window, "mapEditor")!;
            Check(mapEditor is { IsVisible: true } && mapEditor.ActiveDepth == 1 &&
                  mapEditor.RootDraft.Terrain?.Width == 64,
                "Task 20.5: MapEditorWindow opens on 64x64 Level-1 Three Kingdoms world map");

            MapMarker jingzhouMarker = mapEditor.RootDraft.Markers.First(m => m.Name.Contains("襄阳", StringComparison.Ordinal));
            bool enteredL2 = mapEditor.EnterOrCreateSubMap(jingzhouMarker);
            Settle(mapEditor);
            Check(enteredL2 && mapEditor.ActiveDepth == 2,
                "Task 20.5: drilling into 荆州·襄阳 opens 48x48 Level-2 region map");

            NovelMap level2Map = mapEditor.RootDraft.ResolveMap(mapEditor.ActiveMapId)!;
            MapMarker chibiMarker = level2Map.Markers.First(m => m.Name.Contains("赤壁", StringComparison.Ordinal));
            bool enteredL3 = mapEditor.EnterOrCreateSubMap(chibiMarker);
            Settle(mapEditor);
            Guid level3MapId = mapEditor.ActiveMapId;
            NovelMap level3Map = mapEditor.RootDraft.ResolveMap(level3MapId)!;
            MapMarker caoCampMarker = level3Map.Markers.First(m => m.Name.Contains("铁索水寨", StringComparison.Ordinal));
            mapEditor.NavigateToMap(level3MapId, caoCampMarker.Id);
            Settle(mapEditor);
            Check(enteredL3 && mapEditor.ActiveDepth == 3 && mapEditor.SelectedMarker?.Id == caoCampMarker.Id,
                "Task 20.5: drilling into 赤壁江面 opens 32x32 Level-3 Red Cliffs camp map and selects target marker");

            // Forward jump: Level-3 marker -> CodexWindow
            RaiseClick(EditorField<Button>(mapEditor, "openCodexButton"));
            Settle(window);
            Settle(codex);
            Check(codex.IsVisible && codex.MapLinksBar.Visibility == Visibility.Visible &&
                  codex.FirstMapJumpButton != null,
                "Task 20.5: clicking Open Linked Codex on Level-3 marker focuses 柴桑与赤壁 in CodexWindow with reverse map links");

            // Close map editor, then click reverse map jump from CodexWindow to jump straight back to Level-3
            mapEditor.ConfirmDiscard = () => true;
            mapEditor.Close();
            Pump();

            Button? level3JumpBtn = codex.MapLinksBar.Children.OfType<Button>()
                .FirstOrDefault(b => (b.Content as string ?? "").Contains("铁索水寨", StringComparison.Ordinal));
            Check(level3JumpBtn != null, "Task 20.5: CodexWindow shows reverse jump button for Level-3 北岸曹军铁索水寨");
            if (level3JumpBtn != null)
            {
                RaiseClick(level3JumpBtn);
                Settle(window);
                var reopenedMap = Field<MapEditorWindow?>(window, "mapEditor")!;
                Check(reopenedMap is { IsVisible: true } &&
                      reopenedMap.ActiveDepth == 3 &&
                      reopenedMap.ActiveMapId == level3MapId &&
                      reopenedMap.SelectedMarker?.Id == caoCampMarker.Id,
                    "Task 20.5: clicking Codex reverse jump opens MapEditorWindow directly on Level-3 and selects 北岸曹军铁索水寨");
                reopenedMap.ConfirmDiscard = () => true;
                reopenedMap.Close();
                Pump();
            }

            codex.CloseWithoutFlush();
            Pump();

            // ------------------------------------------------ 6. Japanese showcase book UI check
            SelectBook(window, BuiltInShowcaseBooks.JapaneseBookId);
            Settle(window);
            Check(editor.Text.Contains("そもそも天下の大勢というものは", StringComparison.Ordinal) &&
                  CharacterModel.Characters(jaBook!).Count == 22 &&
                  jaBook!.Map?.SubMaps?.Count == 2,
                "Task 20.5: Japanese showcase book loads freshly authored Japanese prose, 22 characters, and 3-level map cleanly");

            // ------------------------------------------------ 7. Three-language menu switching with zero missing keys
            L.ClearMissingKeys();
            bool menuI18nOk = true;
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                Settle(window);
                menuI18nOk &= Equals(showcaseMenu.Header, L.T("W.ShowcaseMenu")) &&
                              Equals(showcaseBoth.Header, L.T("W.ShowcaseImportBoth")) &&
                              Equals(showcaseZh.Header, L.T("W.ShowcaseImportZh")) &&
                              Equals(showcaseJa.Header, L.T("W.ShowcaseImportJa"));
            }
            L.Set(L.DefaultLanguage);
            Settle(window);
            Check(menuI18nOk && L.MissingKeys.Count == 0,
                "Task 20.5: showcase submenu headers switch cleanly across zh-CN/ja-JP/en-US with zero missing keys");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }
}
