using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 3 (DSH-Task-15) core checks: MemoSource &amp; KbSource provenance offsets, excerpt
/// relocation after manuscript edits, WorkspaceStateStore persistence &amp; clamping, and strict
/// per-book isolation.
/// </summary>
public static class Task15CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task15");
        Directory.CreateDirectory(folder);
        var store = new BookStore(Path.Combine(folder, "Books"));

        // ------------------------------------------------ 1. MemoSource JSON omission, persistence & validation
        var bookA = new Book
        {
            Title = "联动甲书",
            Entries =
            {
                new Entry { Kind = "章节", Title = "第一章 初雨", Text = "屋檐滴水，青石阶上站着一个提灯少年。" },
                new Entry { Kind = "章节", Title = "第二章 归港", Text = "潮声渐起。" }
            }
        };
        Entry ch1 = bookA.Entries[0];
        Memo plainMemo = MemoModel.New(bookA, "无来源便签", "普通记录");
        var memoSource = new MemoSource
        {
            EntryId = ch1.Id,
            EntryTitle = ch1.Title,
            Excerpt = "提灯少年",
            StartOffset = 15,
            Length = 4
        };
        Memo linkedMemo = MemoModel.New(bookA, MemoModel.BuildDefaultTitle("   提灯少年\n第二行  ", ch1.Title), "线索：提灯少年", source: memoSource);
        store.Save(bookA);

        string jsonA = File.ReadAllText(store.PathFor(bookA));
        using (var doc = JsonDocument.Parse(jsonA))
        {
            var memosArray = doc.RootElement.GetProperty("Memos").EnumerateArray().ToList();
            var rawPlain = memosArray.Single(e => e.GetProperty("Id").GetGuid() == plainMemo.Id);
            var rawLinked = memosArray.Single(e => e.GetProperty("Id").GetGuid() == linkedMemo.Id);
            check(!rawPlain.TryGetProperty("Source", out _) &&
                  rawLinked.GetProperty("Source").GetProperty("EntryId").GetGuid() == ch1.Id &&
                  rawLinked.GetProperty("Source").GetProperty("StartOffset").GetInt32() == 15 &&
                  rawLinked.GetProperty("Source").GetProperty("Length").GetInt32() == 4,
                "plain memos omit Source in JSON while linked memos persist MemoSource offsets");
        }

        Book reloadedA = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        Memo? reloadedLinked = MemoModel.Find(reloadedA, linkedMemo.Id);
        check(reloadedLinked?.Source != null &&
              reloadedLinked.Source.Excerpt == "提灯少年" &&
              reloadedLinked.Source.StartOffset == 15 &&
              reloadedLinked.Source.Length == 4 &&
              MemoModel.MemosForEntry(reloadedA, ch1.Id).Count == 1,
            "MemoSource survives reload and MemosForEntry filters by source EntryId");

        MemoModel.Remove(reloadedA, linkedMemo.Id);
        check(MemoModel.MemosForEntry(reloadedA, ch1.Id).Count == 0,
            "MemosForEntry excludes soft-deleted memos");
        MemoModel.Restore(reloadedA, linkedMemo.Id);

        string longSelection = "这是一段超过二十个字的非常长的正文选区用来测试自动标题截取效果";
        string truncatedTitle = MemoModel.BuildDefaultTitle(longSelection, ch1.Title);
        check(truncatedTitle.Length == 21 && truncatedTitle.EndsWith("…", StringComparison.Ordinal) &&
              MemoModel.BuildDefaultTitle("   \r\n  ", ch1.Title) == ch1.Title,
            "BuildDefaultTitle truncates long excerpts to 20 chars + ellipsis and falls back on blank text");

        var badMemoBook = new Book { Title = "坏来源便签" };
        badMemoBook.EnsureMemos().Add(new Memo
        {
            Title = "bad",
            Text = "body",
            Source = new MemoSource { EntryId = Guid.Empty, EntryTitle = "x", Excerpt = "y" }
        });
        check(MemoModel.StructuralProblem(badMemoBook) != null,
            "MemoModel.StructuralProblem rejects MemoSource with empty EntryId");
        badMemoBook.Memos![0].Source = new MemoSource { EntryId = Guid.NewGuid(), EntryTitle = "x", Excerpt = "y", StartOffset = -1 };
        check(MemoModel.StructuralProblem(badMemoBook) != null,
            "MemoModel.StructuralProblem rejects negative StartOffset");

        // ------------------------------------------------ 2. KbSource offsets, deduplication, signature & validation
        KbCard hero = CharacterModel.Create(reloadedA, "林舟");
        string sigBefore = CharacterModel.Signature(hero);
        check(CharacterModel.AddSource(hero, ch1, "提灯少年", 15, 4) &&
              !CharacterModel.AddSource(hero, ch1, "提灯少年", 15, 4) &&
              CharacterModel.AddSource(hero, ch1, "提灯少年", 40, 4),
            "AddSource deduplicates identical entry+excerpt+offset and keeps distinct offsets");
        string sigAfter = CharacterModel.Signature(hero);
        check(sigBefore != sigAfter && hero.Sources.Count == 2 &&
              CharacterModel.SourcesForEntry(reloadedA, ch1.Id).Count == 2,
            "CharacterModel.Signature reflects added KbSource and SourcesForEntry lists them");
        store.Save(reloadedA);

        Book reloadedWithKb = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        KbCard? reloadedHero = reloadedWithKb.Knowledge?.FindCard(hero.Id);
        check(reloadedHero?.Sources.Count == 2 && reloadedHero.Sources[0].StartOffset == 15,
            "KbSource offsets survive save and reload");

        var badKb = reloadedWithKb.Knowledge!.Clone();
        badKb.Cards[0].Sources.Add(new KbSource { EntryId = ch1.Id, Kind = "章节", Title = "x", Text = "y", Length = -2 });
        check(KnowledgeRules.StructuralProblem(badKb) != null,
            "KnowledgeRules.StructuralProblem rejects negative KbSource Length");

        // ------------------------------------------------ 3. ManuscriptText.LocateExcerpt
        string body = "前段文字。\n提灯少年走在雨巷尽头，青石板泛着冷光，远处钟楼传来低沉的回响，提灯少年再次回头。";
        int firstLantern = body.IndexOf("提灯少年", StringComparison.Ordinal);
        int secondLantern = body.LastIndexOf("提灯少年", StringComparison.Ordinal);
        check(ManuscriptText.LocateExcerpt(body, "提灯少年", firstLantern, 4) == (firstLantern, 4),
            "LocateExcerpt returns exact offset when excerpt still matches there");
        string editedBody = "新开场。\n" + body;
        int shiftedSecond = editedBody.LastIndexOf("提灯少年", StringComparison.Ordinal);
        check(ManuscriptText.LocateExcerpt(editedBody, "提灯少年", secondLantern, 4) == (shiftedSecond, 4),
            "LocateExcerpt chooses the closest occurrence when earlier text shifts offsets");
        check(ManuscriptText.LocateExcerpt(body, "不存在的原文", 8, 3) == (8, 0) &&
              ManuscriptText.LocateExcerpt("", "提灯少年", 5, 4) == (0, 0),
            "LocateExcerpt falls back to clamped offset when excerpt changed and returns (0,0) on empty body");

        // ------------------------------------------------ 4. WorkspaceStateStore & BookStore isolation
        check(store.WorkspaceStatePath == Path.Combine(folder, "workspace-state.json"),
            "BookStore places workspace-state.json beside Books directory");

        var directStore = new BookStore(Path.Combine(folder, "DirectShelf"));
        check(directStore.WorkspaceStatePath == Path.Combine(folder, "DirectShelf", "workspace-state.json"),
            "BookStore places workspace-state.json inside custom non-Books shelf directory");

        var state = new WorkspaceState
        {
            LastBookId = bookA.Id,
            NavCollapsed = true,
            ToolsCollapsed = false,
            ToolWidth = 999,
            RightSection = "InvalidTab",
            FontSize = 77
        };
        state.Books[bookA.Id] = new BookViewState
        {
            LastEntryId = ch1.Id,
            Entries = { [ch1.Id] = new EntryViewState { VerticalOffset = -20, CaretIndex = -5 } }
        };
        WorkspaceStateStore.Save(store.WorkspaceStatePath, state);

        var loadedState = WorkspaceStateStore.Load(store.WorkspaceStatePath);
        check(loadedState.LastBookId == bookA.Id &&
              loadedState.NavCollapsed &&
              !loadedState.ToolsCollapsed &&
              loadedState.ToolWidth == WorkspaceState.MaxToolWidth &&
              loadedState.RightSection == "Memo" &&
              loadedState.FontSize == WorkspaceState.DefaultFontSize &&
              loadedState.Books[bookA.Id].LastEntryId == ch1.Id &&
              loadedState.Books[bookA.Id].Entries[ch1.Id].VerticalOffset == 0 &&
              loadedState.Books[bookA.Id].Entries[ch1.Id].CaretIndex == 0,
            "WorkspaceStateStore persists valid state and clamps/normalizes out-of-range fields");

        // Placing workspace-state.json inside the Books folder itself must be ignored by BookStore.Load
        string accidentalInsideBooks = Path.Combine(store.Root, "workspace-state.json");
        WorkspaceStateStore.Save(accidentalInsideBooks, loadedState);
        var loadErrors = new List<string>();
        var loadedBooks = store.Load(loadErrors);
        check(loadErrors.Count == 0 && loadedBooks.Count == 1,
            "BookStore.Load ignores workspace-state.json even if placed inside Books directory");

        string corruptStatePath = Path.Combine(folder, "corrupt-state.json");
        File.WriteAllText(corruptStatePath, "{ broken json");
        var fallbackFromCorrupt = WorkspaceStateStore.Load(corruptStatePath);
        check(fallbackFromCorrupt.ToolsCollapsed && fallbackFromCorrupt.ToolWidth == WorkspaceState.DefaultToolWidth,
            "WorkspaceStateStore falls back cleanly on corrupt JSON");

        string wrongVersionPath = Path.Combine(folder, "v99-state.json");
        File.WriteAllText(wrongVersionPath, "{\"Version\":99,\"ToolWidth\":300}");
        var fallbackFromVersion = WorkspaceStateStore.Load(wrongVersionPath);
        check(fallbackFromVersion.Version == WorkspaceState.CurrentVersion &&
              fallbackFromVersion.ToolWidth == WorkspaceState.DefaultToolWidth,
            "WorkspaceStateStore falls back cleanly on unsupported version");

        // ------------------------------------------------ 5. Per-book isolation
        var bookB = new Book
        {
            Title = "联动乙书",
            Entries = { new Entry { Kind = "章节", Title = "乙书第一章", Text = "提灯少年出现在另一本书。" } }
        };
        store.Save(bookB);
        var both = store.Load(new List<string>());
        Book checkA = both.Single(b => b.Id == bookA.Id);
        Book checkB = both.Single(b => b.Id == bookB.Id);
        check(MemoModel.MemosForEntry(checkB, ch1.Id).Count == 0 &&
              CharacterModel.SourcesForEntry(checkB, ch1.Id).Count == 0 &&
              MemoModel.MemosForEntry(checkA, ch1.Id).Count == 1,
            "memo and character source links remain strictly isolated per book");
    }
}
