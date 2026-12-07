using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Regression checks for the second review round (F1-F3). Each one drives a real window and then
/// reads the book back from disk, so a green line means the behaviour survives an actual save.
/// </summary>
internal static partial class Program
{
    private static void RunDay16Fixed2Checks(BookStore store)
    {
        SameCardConflictChecks(store);
        DeleteElsewhereChecks(store);
        DeleteKeepsOtherSavedCardsChecks(store);
        MergeCardConflictChecks(store);
        RelationRenameCollisionChecks(store);
        BackgroundLayoutChecks(store);
        LargeGraphTimingChecks(store);
        TemplateUndoClearedChecks(store);
        DeleteBookClosesChildrenChecks(store);
        RunUserDeleteAndExitChecks();
    }

    // ---------------------------------------------------------------- F4: template undo state

    private static void TemplateUndoClearedChecks(BookStore store)
    {
        var book = new Book { Title = "F4 模板撤销" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        CharacterModel.Create(book, "模板角色");
        store.Save(book);

        var knowledge = new KnowledgeBaseWindow(book, store) { ConfirmDiscard = () => true };
        try
        {
            SetPrivateField(knowledge, "templateBefore", book.Knowledge!.Clone());
            SetPrivateField(knowledge, "templateAfterJson", "{}");
            InvokePrivate(knowledge, "UpdateSaveState");
            Check(Field<MenuItem>(knowledge, "templateUndoItem").IsEnabled,
                "an installed template stays undoable until the draft is saved");

            InvokePrivate(knowledge, "SaveKnowledge");
            Check(SetPrivateFieldGet(knowledge, "templateBefore") == null &&
                  SetPrivateFieldGet(knowledge, "templateAfterJson") == null,
                "a successful knowledge save clears the template undo snapshot");
            Check(!Field<MenuItem>(knowledge, "templateUndoItem").IsEnabled,
                "the template undo entry is gone after the save");

            // A failing save must keep the snapshot so the author does not lose the undo path.
            SetPrivateField(knowledge, "templateBefore", book.Knowledge!.Clone());
            SetPrivateField(knowledge, "templateAfterJson", "{}");
            using (var locked = new FileStream(store.PathFor(book), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                InvokePrivate(knowledge, "SaveKnowledge");
            }
            Check(SetPrivateFieldGet(knowledge, "templateBefore") != null,
                "a failed knowledge save keeps the template undo snapshot");
        }
        finally
        {
            knowledge.Close();
        }
    }

    // ---------------------------------------------------------------- F4: deleting a book

    private static void DeleteBookClosesChildrenChecks(BookStore store)
    {
        var book = new Book { Title = "F4 删书关子窗" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "正文" });
        CharacterModel.EnsureRoleType(book);
        CharacterModel.Create(book, "将随书删除");
        store.Save(book);

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, book.Id);
            Settle(window);
            InvokePrivate(window, "OpenKnowledge");
            Settle(window);
            Check(Field<KnowledgeBaseWindow?>(window, "knowledgeWindow") != null,
                "the knowledge window opens for the current book");

            SetPrivateField(window, "confirmDelete", (Func<Book, bool>)(_ => true));
            InvokePrivate(window, "DeleteCurrentBook");
            Settle(window);

            Check(Field<KnowledgeBaseWindow?>(window, "knowledgeWindow") == null,
                "deleting the book closes its knowledge window");
            Check(Field<ListBox>(window, "shelf").Items.OfType<Book>().All(item => item.Id != book.Id),
                "the deleted book leaves the shelf");
            Check(Field<HashSet<Guid>>(window, "deletedBooks").Contains(book.Id),
                "the deleted book is marked so a queued save cannot resurrect it");

            InvokePrivate(window, "Save");
            List<string> errors = new();
            Check(store.Load(errors).All(item => item.Id != book.Id),
                "saving after the delete does not write the book back");
        }
        finally
        {
            window.Close();
        }
    }

    // ---------------------------------------------------------------- F1: one card, two windows

    private static void SameCardConflictChecks(BookStore store)
    {
        var book = new Book { Title = "F1 同卡双开" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard card = CharacterModel.Create(book, "同卡");
        store.Save(book);

        var first = new CharacterWindow(book, card.Id) { SaveRequested = () => SaveOrError(store, book) };
        var second = new CharacterWindow(book, card.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            first.BeginEdit();
            second.BeginEdit();
            first.NameBox.Text = "第一次改名";
            Check(first.FlushNow(), "the first editor for a card still saves");
            second.NameBox.Text = "第二次改名";
            Check(!second.FlushNow(), "a stale editor for the same card is refused instead of overwriting");
            TextBlock status = Field<TextBlock>(second, "statusText");
            Check(status.Text.Contains(L.T("Char.ModifiedElsewhere"), StringComparison.Ordinal),
                "the refused editor explains that the card changed elsewhere");
        }
        finally
        {
            CloseWithoutPrompt(first);
            CloseWithoutPrompt(second);
        }

        Book? stored = ReadBack(store, book.Id);
        Check(stored?.Knowledge?.FindCard(card.Id)?.Title == "第一次改名",
            "the committed name survives the refused second save");
    }

    // ---------------------------------------------------------------- F1: deleted elsewhere

    private static void DeleteElsewhereChecks(BookStore store)
    {
        var book = new Book { Title = "F1 删除后被拒" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard a = CharacterModel.Create(book, "甲");
        KbCard b = CharacterModel.Create(book, "乙");
        store.Save(book);

        var windowA = new CharacterWindow(book, a.Id) { SaveRequested = () => SaveOrError(store, book) };
        var windowB = new CharacterWindow(book, b.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            windowA.BeginEdit();
            windowB.BeginEdit();
            windowA.NameBox.Text = "甲改名";
            windowB.NameBox.Text = "乙改名";

            // Another window deletes B while B's editor is still open.
            book.Knowledge!.Cards.RemoveAll(item => item.Id == b.Id);
            Check(SaveOrError(store, book) == null, "the other window can delete a card");
            Check(!windowB.FlushNow(), "a draft for a deleted card is refused instead of resurrecting it");
            TextBlock status = Field<TextBlock>(windowB, "statusText");
            Check(status.Text.Contains(L.T("Char.DeletedElsewhere"), StringComparison.Ordinal),
                "the refused editor says the card disappeared elsewhere");
            Check(windowA.FlushNow(), "an unrelated editor still saves after that deletion");
        }
        finally
        {
            CloseWithoutPrompt(windowA);
            CloseWithoutPrompt(windowB);
        }

        Book? stored = ReadBack(store, book.Id);
        Check(stored?.Knowledge?.FindCard(b.Id) == null, "the deleted card stays deleted after unrelated saves");
        Check(stored?.Knowledge?.FindCard(a.Id)?.Title == "甲改名", "the unrelated edit is on disk");
    }

    // ---------------------------------------------------------------- F1: delete keeps other cards

    private static void DeleteKeepsOtherSavedCardsChecks(BookStore store)
    {
        var book = new Book { Title = "F1 删除保留他人" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard a = CharacterModel.Create(book, "甲");
        KbCard b = CharacterModel.Create(book, "乙");
        store.Save(book);

        var windowA = new CharacterWindow(book, a.Id)
        {
            SaveRequested = () => SaveOrError(store, book),
            ConfirmDelete = _ => true,
        };
        try
        {
            windowA.BeginEdit();
            windowA.NameBox.Text = "甲改了没提交";

            // Another window commits a change to B on the same book instance.
            KbCard liveB = book.Knowledge!.FindCard(b.Id)!;
            liveB.Title = "乙在别处保存";
            Check(SaveOrError(store, book) == null, "the other window saves its own card");

            InvokePrivate(windowA, "DeleteCharacter");
        }
        finally
        {
            CloseWithoutPrompt(windowA);
        }

        Book? stored = ReadBack(store, book.Id);
        Check(stored?.Knowledge?.FindCard(a.Id) == null, "the confirmed delete removes only the edited card");
        Check(stored?.Knowledge?.FindCard(b.Id)?.Title == "乙在别处保存",
            "deleting through one window keeps what another window already saved");
    }

    // ---------------------------------------------------------------- F1: merge conflicts

    private static void MergeCardConflictChecks(BookStore store)
    {
        var book = new Book { Title = "F1 字段冲突" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard card = CharacterModel.Create(book, "冲突");
        store.Save(book);

        KnowledgeBase live = book.EnsureKnowledge();
        KbType role = CharacterModel.RoleTypes(live).First();
        role.Fields.Add(new KbField { Name = "备注", Kind = KbFieldKind.SingleLine });
        var draft = live.Clone();
        KbType draftRole = CharacterModel.RoleTypes(draft).First();
        draftRole.Fields.Add(new KbField { Name = "备注", Kind = KbFieldKind.Number });
        KbCard draftCard = draft.FindCard(card.Id)!;
        CharacterModel.MergeOutcome outcome = CharacterModel.MergeCard(live, draft, draftCard, null, out string? problem);
        Check(outcome == CharacterModel.MergeOutcome.FieldConflict && problem == "备注",
            "a same-named field with a different kind is reported instead of silently remapped");

        var missing = new KbCard { Id = Guid.NewGuid(), TypeId = draftRole.Id, Title = "已删除" };
        Check(CharacterModel.MergeCard(live, draft, missing, null, out _) == CharacterModel.MergeOutcome.Missing,
            "a draft for a card that no longer exists is reported as missing");
    }

    // ---------------------------------------------------------------- F3: background layout

    private static void RelationRenameCollisionChecks(BookStore store)
    {
        var book = new Book { Title = "关系改名目标冲突" };
        var a = CharacterModel.Create(book, "甲");
        var b = CharacterModel.Create(book, "乙");
        var c = CharacterModel.Create(book, "丙");
        var type = book.Knowledge!.FindType(a.TypeId)!;
        var first = new KbField { Name = "师父", Kind = KbFieldKind.Reference, TargetTypeId = type.Id };
        var second = new KbField { Name = "导师", Kind = KbFieldKind.Reference, TargetTypeId = type.Id };
        type.Fields.Add(first);
        type.Fields.Add(second);
        a.Values.Add(new KbValue { FieldId = first.Id, References = new() { b.Id } });
        a.Values.Add(new KbValue { FieldId = second.Id, References = new() { b.Id } });
        store.Save(book);
        string before = CharacterModel.Signature(a);
        Check(CharacterModel.SetRelation(book.Knowledge, a, first.Id, b.Id, c, "导师") == RelationAddResult.LimitReached,
            "renaming into a different occupied single relation does not ignore its existing target");
        Check(CharacterModel.Signature(a) == before,
            "a rejected relation rename leaves both original relations unchanged");
        Check(SaveOrError(store, book) == null,
            "the book remains saveable after a rejected relation rename");
    }

    private static void BackgroundLayoutChecks(BookStore store)
    {
        var book = new Book { Title = "F3 后台布局" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        List<KbCard> cards = new();
        for (int i = 0; i < 12; i++) cards.Add(CharacterModel.Create(book, "角色" + i));
        for (int i = 0; i < 11; i++)
            CharacterModel.AddRelation(book.Knowledge!, cards[i], cards[i + 1], "同门");
        store.Save(book);

        var graph = new CharacterGraphWindow(book, null);
        try
        {
            graph.Show();
            Settle(graph);
            Check(graph.Surface.VisibleNodes.Count == 12, "the graph shows every character once laid out");

            for (int i = 0; i < 3; i++)
            {
                InvokePrivate(graph, "Relayout");
                Settle(graph);
            }
            Check(graph.Surface.VisibleNodes.Count == 12 && graph.Surface.Zoom > 0,
                "repeated relayouts finish and keep the graph populated");

            int edges = graph.Surface.VisibleEdges.Count;
            var other = new Book { Title = "F3 别的书" };
            store.Save(other);
            CharacterModel.EnsureRoleType(other);
            KbCard one = CharacterModel.Create(other, "外部甲");
            KbCard two = CharacterModel.Create(other, "外部乙");
            CharacterModel.AddRelation(other.Knowledge!, one, two, "旧识");
            Settle(graph);
            Check(graph.Surface.VisibleEdges.Count == edges,
                "a relation added to another book does not refresh this graph");
        }
        finally
        {
            graph.Close();
        }

        var closing = new CharacterGraphWindow(book, null);
        closing.Show();
        InvokePrivate(closing, "Relayout");
        closing.Close();
        Check(true, "closing a graph while its layout runs does not throw");
    }

    private static void LargeGraphTimingChecks(BookStore store)
    {
        var book = new Book { Title = "F3 大图计时" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        List<KbCard> cards = new();
        for (int i = 0; i < 500; i++) cards.Add(CharacterModel.Create(book, "角色" + i));
        for (int i = 0; i < 1000; i++)
        {
            KbCard source = cards[i % 500];
            KbCard target = cards[(i * 7 + 3) % 500];
            if (source.Id == target.Id) target = cards[(i + 1) % 500];
            CharacterModel.AddRelation(book.Knowledge!, source, target, "关联" + (i % 5));
        }
        Check(SaveOrError(store, book) == null, "a 500 character / 1000 relation book saves");

        var watch = Stopwatch.StartNew();
        var graph = new CharacterGraphWindow(book, null);
        try
        {
            graph.Show();
            while (watch.ElapsedMilliseconds < 20000 && graph.LayoutRuns == 0)
            {
                Settle(graph);
                Wait(5);
            }
            watch.Stop();
            Check(graph.LayoutRuns >= 1 && graph.Surface.VisibleNodes.Count == 500 &&
                  watch.ElapsedMilliseconds < 20000,
                "500 characters and 1000 relations reach the first painted layout in bounded time");

            int done = graph.LayoutRuns;
            var relayout = Stopwatch.StartNew();
            InvokePrivate(graph, "Relayout");
            while (relayout.ElapsedMilliseconds < 20000 && graph.LayoutRuns == done)
            {
                Settle(graph);
                Wait(5);
            }
            relayout.Stop();
            Check(graph.LayoutRuns > done && relayout.ElapsedMilliseconds < 20000,
                "relayout of the large graph finishes and reports a bounded time");
            Console.WriteLine($"[perf] 500 nodes first-paint={watch.ElapsedMilliseconds}ms relayout={relayout.ElapsedMilliseconds}ms");
        }
        finally
        {
            graph.Close();
        }
    }

    private static void CloseWithoutPrompt(Window window)
    {
        SetPrivateField(window, "editing", false);
        // Assertions above have already checked the retained draft. Cleanup must not ask the
        // person running the suite to discard an intentionally unsaved fictional character.
        SetPrivateField(window, "dirty", false);
        window.Close();
    }
}
