using System.IO;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 5 (DSH-Task-17) WPF window checks: Codex tab rename &amp; singleton CodexWindow launch,
/// live two-way sync between Characters folder and CharacterPanel, template library copy/edit/
/// persist (MindMap/RelationDiagram/Timeline/StatTable), nested folder CRUD with safe memo
/// migration, book switch &amp; close auto-flush without leaking, read-only byte-identity,
/// minimum size 840x560 layout integrity, and 3-language live switching.
/// </summary>
internal static partial class Program
{
    private static void RunTask17WindowChecks(BookStore unusedStore, string root)
    {
        Console.WriteLine("[stage] task17 codex & structural templates");

        string caseRoot = Path.Combine(root, "task17-win");
        var store = new BookStore(Path.Combine(caseRoot, "Books"));

        var bookA = new Book
        {
            Title = "设定集窗口·甲书",
            Entries = { new Entry { Kind = "章节", Title = "第一章", Text = "青石桥边雾气弥漫。" } }
        };
        Memo legacyIdea = MemoModel.New(bookA, "旧便签灵感", "雾中钟声响了三下。", "apricot");
        KbCard heroA = CharacterModel.Create(bookA, "林岚");
        CharacterModel.SetFaction(heroA, "潮汐会");
        store.Save(bookA);

        var bookB = new Book
        {
            Title = "设定集窗口·乙书",
            Entries = { new Entry { Kind = "章节", Title = "乙书序章", Text = "雪原篝火。" } }
        };
        Memo bIdea = MemoModel.New(bookB, "乙书灵感", "寒夜行旅。");
        store.Save(bookB);

        byte[] bookBBytesBefore = File.ReadAllBytes(store.PathFor(bookB));

        var window = OpenWindow(store);
        try
        {
            // Read-only open of bookB in CodexWindow must not alter bookB JSON on disk
            SelectBook(window, bookB.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "memoTab"));
            Settle(window);

            Check(TextOf(Field<Button>(window, "memoTab")) == L.T("Memo.Tab") &&
                  L.T("Memo.Tab") == "设定集",
                "right-rail memo tab is renamed to 设定集");

            var memoPanel = Field<MemoPanel>(window, "memoPanel");
            RaiseClick(memoPanel.ExpandCodexButton);
            Settle(window);
            CodexWindow? bCodex = window.ActiveCodexWindow;
            Check(bCodex is { IsVisible: true } && bCodex.BookId == bookB.Id,
                "clicking ExpandCodexButton opens CodexWindow for the current book");

            bCodex?.Close();
            Settle(window);
            Check(File.ReadAllBytes(store.PathFor(bookB)).SequenceEqual(bookBBytesBefore),
                "opening and closing CodexWindow read-only never modifies book JSON bytes");

            // ------------------------------------------------ 1. Singleton activation on book A
            SelectBook(window, bookA.Id);
            Settle(window);
            RaiseClick(memoPanel.ExpandCodexButton);
            Settle(window);
            CodexWindow? codex = window.ActiveCodexWindow;
            RaiseClick(memoPanel.ExpandCodexButton);
            Settle(window);
            int openCodexCount = Application.Current.Windows.OfType<CodexWindow>().Count(w => w.Owner == window);
            Check(codex != null && openCodexCount == 1 && ReferenceEquals(window.ActiveCodexWindow, codex),
                "clicking ExpandCodexButton twice activates the existing CodexWindow without duplicating");

            // ------------------------------------------------ 2. Live Characters folder <-> CharacterPanel sync
            var charPanel = Field<CharacterPanel>(window, "characterHost");
            codex!.SelectCharactersFolder();
            Settle(codex);
            Check(codex.CardList.Items.Count == charPanel.CharacterList.Items.Count &&
                  codex.CardList.Items.Count == 1,
                "CodexWindow Characters folder displays the exact same character list as CharacterPanel");

            // Create character in CodexWindow -> CharacterPanel updates live
            codex.PromptOverride = _ => "沈砚";
            RaiseClick(codex.NewCharacterButton);
            codex.PromptOverride = null;
            Settle(codex);
            Settle(window);
            Check(codex.CardList.Items.Count == 2 && charPanel.CharacterList.Items.Count == 2,
                "creating a character in CodexWindow syncs immediately to CharacterPanel");

            // Edit character inline in CodexWindow -> CharacterPanel & disk update live
            codex.CharFactionBox.Text = "北方学派";
            codex.CharTagsBox.Text = "谋士, 剑客";
            RaiseClick(codex.SaveCharQuickButton);
            Settle(codex);
            Settle(window);
            KbCard? savedShen = ReadBack(store, bookA.Id)?.Knowledge?.Cards.FirstOrDefault(c => c.Title == "沈砚");
            Check(savedShen != null && CharacterModel.GetFaction(savedShen) == "北方学派" &&
                  CharacterModel.GetTags(savedShen).Contains("谋士"),
                "inline character edit in CodexWindow persists and syncs across single source of truth");

            // Create character in CharacterPanel -> CodexWindow updates live
            CharacterUi.PromptOverride = _ => "阿澄";
            var prevOpen = charPanel.OpenCharacter;
            charPanel.OpenCharacter = null; // avoid blocking on modal CharacterWindow
            try { RaiseClick(charPanel.NewCharacter); }
            finally { CharacterUi.PromptOverride = null; charPanel.OpenCharacter = prevOpen; }
            Settle(window);
            Settle(codex);
            Check(charPanel.CharacterList.Items.Count == 3 && codex.CardList.Items.Count == 3,
                "creating a character in CharacterPanel syncs immediately to CodexWindow Characters folder");

            // ------------------------------------------------ 3. Templates copy, edit & persist
            codex.SelectAllFolder();
            Settle(codex);

            Memo? mindMemo = codex.CreateFromTemplate("mindmap");
            Settle(codex);
            codex.TreeEditor.AddChildNode();
            codex.TreeEditor.NodeLabelBox.Text = "窗口导图子节点";
            Check(codex.FlushNow(), "mind map edits flush to disk");

            Memo? diagMemo = codex.CreateFromTemplate("relation");
            Settle(codex);
            CodexDiagramNode addedDiagNode = codex.DiagramEditor.AddNode("星辰阁");
            codex.DiagramEditor.AddEdgeFromSelected(addedDiagNode.Id, null, "结盟", RelationCategory.Friendly);
            Check(codex.FlushNow(), "relation diagram edits flush to disk");

            Memo? timeMemo = codex.CreateFromTemplate("timeline");
            Settle(codex);
            codex.TimelineEditor.AddEvent("第十年", "大雾退散", "商路重启");
            Check(codex.FlushNow(), "timeline edits flush to disk");

            Memo? tableMemo = codex.CreateFromTemplate("stattable");
            Settle(codex);
            codex.StatTableEditor.AddColumn("灵力需求");
            codex.StatTableEditor.AddRow();
            Check(codex.FlushNow(), "stat table edits flush to disk");

            Book? diskAfterTemplates = ReadBack(store, bookA.Id);
            Check(diskAfterTemplates != null &&
                  MemoModel.Find(diskAfterTemplates, mindMemo!.Id)?.Structure?.Nodes?.Any(n => n.Label == "窗口导图子节点") == true &&
                  MemoModel.Find(diskAfterTemplates, diagMemo!.Id)?.Structure?.DiagramNodes?.Any(n => n.Label == "星辰阁") == true &&
                  MemoModel.Find(diskAfterTemplates, timeMemo!.Id)?.Structure?.Events?.Any(e => e.Title == "大雾退散") == true &&
                  MemoModel.Find(diskAfterTemplates, tableMemo!.Id)?.Structure?.Columns?.Contains("灵力需求") == true,
                "MindMap, RelationDiagram, Timeline, and StatTable edits survive disk reload");

            // ------------------------------------------------ 4. Nested folder CRUD & safe memo migration
            codex.PromptOverride = _ => "大势力夹";
            RaiseClick(codex.NewFolderButton);
            Settle(codex);
            Guid parentFolderId = CodexRules.FindFolder(memoPanel.CurrentBook!,
                memoPanel.CurrentBook!.CodexFolders!.Single(f => f.Name == "大势力夹").Id)!.Id;
            codex.SelectFolderById(parentFolderId);
            Settle(codex);

            codex.PromptOverride = _ => "隐秘分舵";
            RaiseClick(codex.NewSubfolderButton);
            codex.PromptOverride = null;
            Settle(codex);
            Guid childFolderId = memoPanel.CurrentBook!.CodexFolders!.Single(f => f.Name == "隐秘分舵").Id;

            codex.SelectItemById(legacyIdea.Id);
            Settle(codex);
            ComboBoxItem childFolderOption = codex.DetailFolderBox.Items.OfType<ComboBoxItem>()
                .Single(i => i.Tag is Guid g && g == childFolderId);
            codex.DetailFolderBox.SelectedItem = childFolderOption;
            Settle(codex);
            Check(MemoModel.Find(ReadBack(store, bookA.Id)!, legacyIdea.Id)?.FolderId == childFolderId,
                "moving a memo into a nested subfolder persists its FolderId");

            codex.SelectFolderById(childFolderId);
            codex.ConfirmHook = _ => true;
            RaiseClick(codex.DeleteFolderButton);
            codex.ConfirmHook = null;
            Settle(codex);
            Book? afterDelFolder = ReadBack(store, bookA.Id);
            Check(afterDelFolder != null &&
                  afterDelFolder.CodexFolders!.All(f => f.Id != childFolderId) &&
                  MemoModel.Find(afterDelFolder, legacyIdea.Id) is { Deleted: false, FolderId: null },
                "deleting a custom subfolder removes it and safely migrates its memo back to Ideas");

            // ------------------------------------------------ 5. Min size 840x560 & 3-language live switch
            codex.Width = 840;
            codex.Height = 560;
            Settle(codex);
            var winRect = new Rect(0, 0, codex.ActualWidth, codex.ActualHeight);
            bool InBounds(FrameworkElement el)
            {
                if (!el.IsVisible || el.ActualWidth <= 0 || el.ActualHeight <= 0) return false;
                Point tl = el.TranslatePoint(new Point(0, 0), codex);
                return tl.X >= -1 && tl.Y >= -1 &&
                       tl.X + el.ActualWidth <= winRect.Width + 2 &&
                       tl.Y + el.ActualHeight <= winRect.Height + 2;
            }
            Check(InBounds(codex.FolderList) && InBounds(codex.CardList) &&
                  InBounds(codex.NewTextButton) && InBounds(codex.NewTemplateButton) &&
                  InBounds(codex.FullDetailButton),
                "at minimum size 840x560 all three panes and primary buttons stay visible without clipping");

            L.ClearMissingKeys();
            L.Set("ja-JP");
            Settle(codex);
            string jaTitle = codex.Title;
            L.Set("en-US");
            Settle(codex);
            string enTitle = codex.Title;
            L.Set("zh-CN");
            Settle(codex);
            Check(L.MissingKeys.Count == 0 &&
                  jaTitle.Contains("設定集", StringComparison.Ordinal) &&
                  enTitle.Contains("Codex", StringComparison.Ordinal),
                "CodexWindow switches cleanly across zh-CN, ja-JP, and en-US with zero missing keys");

            // ------------------------------------------------ 6. Book switch flushes unsaved draft & closes CodexWindow
            codex.SelectItemById(legacyIdea.Id);
            Settle(codex);
            codex.DetailBodyBox.Text = "切书前在设定集大页面刚写完的最终伏笔。";
            Check(codex.HasUnsavedChanges, "editing in CodexWindow marks draft unsaved before debounce");

            SelectBook(window, bookB.Id);
            Settle(window);
            Check(window.ActiveCodexWindow == null &&
                  !Application.Current.Windows.OfType<CodexWindow>().Any(w => w.Owner == window) &&
                  MemoModel.Find(ReadBack(store, bookA.Id)!, legacyIdea.Id)?.Text == "切书前在设定集大页面刚写完的最终伏笔。",
                "switching books flushes unsaved CodexWindow drafts to disk and closes the old book's window");

            // Verify book B isolation when reopening CodexWindow
            RaiseClick(memoPanel.ExpandCodexButton);
            Settle(window);
            CodexWindow? codexB = window.ActiveCodexWindow;
            Check(codexB != null && codexB.BookId == bookB.Id &&
                  MemoModel.Active(memoPanel.CurrentBook!).Single().Id == bIdea.Id,
                "reopening CodexWindow on book B stays strictly isolated from book A");

            // Closing main WriterWindow also flushes and closes CodexWindow
            codexB!.SelectItemById(bIdea.Id);
            Settle(codexB);
            codexB.DetailBodyBox.Text = "关闭主窗前写下的乙书草稿。";
            window.Close();
            Pump();
            Check(!Application.Current.Windows.OfType<CodexWindow>().Any(w => w.Owner == window) &&
                  MemoModel.Find(ReadBack(store, bookB.Id)!, bIdea.Id)?.Text == "关闭主窗前写下的乙书草稿。",
                "closing WriterWindow flushes unsaved CodexWindow drafts and closes CodexWindow cleanly");
        }
        finally
        {
            CharacterUi.PromptOverride = null;
            CodexTemplatePickerDialog.Override = null;
            foreach (var openCodex in Application.Current.Windows.OfType<CodexWindow>().ToArray())
                openCodex.CloseWithoutFlush();
            if (window.IsVisible) { window.Close(); Pump(); }
        }
    }
}
