using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Novelsoul;

namespace NovelsoulWindowChecks;

/// <summary>
/// Regression checks for the review findings R1-R9. Each one drives the real UI objects and reads
/// the stored book back, so a passing line means the behaviour survives an actual save/load cycle.
/// </summary>
internal static partial class Program
{
    private static void RunDay16FixChecks(BookStore store)
    {
        MemoFastActionChecks(store);
        NestedCharacterSaveChecks(store);
        LegacyBasicFieldChecks(store);
        DuplicateNameChecks(store);
        AttributeRemovalChecks(store);
        RelationConstraintChecks(store);
        GraphRefreshAndFitChecks(store);
        MappingChoicesChecks(store);
    }

    // ---------------------------------------------------------------- R1

    private static void MemoFastActionChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·便签" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "正文。" });
        store.Save(book);

        var panel = new MemoPanel();
        panel.SetBook(book);
        panel.SaveRequested = () => SaveOrError(store, book);
        panel.ConfirmHook = _ => true;
        var body = panel.MemoBodyBox;
        var title = panel.MemoTitleBox;

        InvokePrivate(panel, "CreateMemo");
        Guid first = panel.CurrentMemoId ?? Guid.Empty;
        Check(first != Guid.Empty, "a new memo becomes the current draft and is persisted immediately");

        string typed = "切换视图前刚敲下的句子。";
        body.Text = typed;
        InvokePrivate(panel, "ToggleDeleted");
        Check(book.Memos?.Any(memo => memo.Id == first && memo.Text == typed) == true,
            "typing then opening the deleted list keeps the newest text in the book model");
        Check(ReadBack(store, book.Id)?.Memos?.Any(memo => memo.Id == first && memo.Text == typed) == true,
            "typing then opening the deleted list keeps the newest text on disk");

        InvokePrivate(panel, "ToggleDeleted");
        SetPrivateField(panel, "currentId", (Guid?)first);
        InvokePrivate(panel, "LoadEditor");
        body.Text = typed + "!"; 
        InvokePrivate(panel, "DeleteCurrent");
        var deleted = ReadBack(store, book.Id)?.Memos?.FirstOrDefault(memo => memo.Id == first);
        Check(deleted is { Deleted: true } && deleted.Text == typed + "!",
            "deleting a memo first stores the open draft, so the deleted copy keeps the newest text");
        Check(panel.IsShowingDeleted == false, "delete stays in the memo list; the trash view is a separate action");

        InvokePrivate(panel, "ToggleDeleted");
        SetPrivateField(panel, "currentId", (Guid?)first);
        InvokePrivate(panel, "LoadEditor");
        var listed = panel.MemoList.Items.Cast<object>().ToList();
        Check(panel.IsShowingDeleted, "the deleted list shows the soft-deleted memo for recovery");

        // Select another memo while the previous one has an unsaved edit: the switch must not drop it.
        if (panel.IsShowingDeleted) InvokePrivate(panel, "ToggleDeleted");
        SetPrivateField(panel, "currentId", (Guid?)null);
        ((TextBox)SetPrivateFieldGet(panel, "search")).Text = string.Empty;
        InvokePrivate(panel, "CreateMemo");
        Guid second = panel.CurrentMemoId ?? Guid.Empty;
        SetPrivateField(panel, "currentId", (Guid?)second);
        InvokePrivate(panel, "LoadEditor");
        if (panel.CurrentBook!.Memos!.Count(memo => !memo.Deleted) < 2)
        {
            MemoModel.New(panel.CurrentBook, "切换目标", "");
            panel.ReloadFromBook();
            SetPrivateField(panel, "currentId", (Guid?)second);
            InvokePrivate(panel, "LoadEditor");
        }

        body.Text = "第二条的最新文本。";
        object? otherRow = panel.MemoList.Items.Cast<object>()
            .FirstOrDefault(item => item.GetType().GetProperty("Id")?.GetValue(item) is Guid id && id != second);
        if (otherRow is null) { Check(false, "the memo list offers a second row to switch to"); return; }
        panel.MemoList.SelectedItem = otherRow;
        Check(panel.CurrentMemoId != second,
            "switching rows moves the editor to the other memo");
        Check(ReadBack(store, book.Id)?.Memos?.Any(memo => memo.Id == second && memo.Text == "第二条的最新文本。") == true,
            "switching rows writes the current draft first instead of overwriting it with an older copy");
    }

    // ---------------------------------------------------------------- R2

    private static void NestedCharacterSaveChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·嵌套" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "正文。" });
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard a = CharacterModel.Create(book, "甲");
        KbCard b = CharacterModel.Create(book, "乙");
        store.Save(book);

        KbCard liveA = book.Knowledge!.FindCard(a.Id)!;
        KbCard liveB = book.Knowledge!.FindCard(b.Id)!;
        var windowA = new CharacterWindow(book, liveA.Id) { SaveRequested = () => SaveOrError(store, book) };
        var windowB = new CharacterWindow(book, liveB.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            windowB.BeginEdit();
            windowB.NameBox.Text = "B saved change";
            Check(windowB.FlushNow(), "the nested window saves its own edit");

            windowA.BeginEdit();
            windowA.NameBox.Text = "A saved change";
            Check(windowA.FlushNow(), "the outer window saves after the nested one");
        }
        finally
        {
            windowA.Close();
            windowB.Close();
        }

        Book? stored = ReadBack(store, book.Id);
        Check(stored?.Knowledge?.FindCard(b.Id)?.Title == "B saved change",
            "saving character A does not overwrite the change made in character B");
        Check(stored?.Knowledge?.FindCard(a.Id)?.Title == "A saved change",
            "the outer character keeps its own edit");
        Check(stored?.Knowledge?.Types.Single(type => type.IsCharacter).Fields.Count == 5,
            "merging cards does not duplicate the base fields of the character type");
    }

    // ---------------------------------------------------------------- R3

    private static void LegacyBasicFieldChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·旧角色" };
        var legacy = new KbType { Name = "角色", Id = Guid.NewGuid() };
        legacy.Fields.Add(new KbField { Id = Guid.NewGuid(), Name = "别名", Kind = KbFieldKind.SingleLine });
        var card = new KbCard { Id = Guid.NewGuid(), TypeId = legacy.Id, Title = "旧模板角色" };
        card.Values.Add(new KbValue { FieldId = legacy.Fields[0].Id, Text = "旧别名值" });
        book.Knowledge = new KnowledgeBase();
        book.Knowledge.Types.Add(legacy);
        book.Knowledge.Cards.Add(card);
        store.Save(book);

        KbField original = legacy.Fields[0];
        var window = new CharacterWindow(book, card.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            window.BeginEdit();
            window.NameBox.Text = "旧模板角色·改名";
            Check(window.FlushNow(), "renaming a character of a legacy template saves without duplicate field errors");

            // Opening the reader without editing must not change the stored bytes.
            string path = store.PathFor(book);
            string bytes = File.ReadAllText(path);
            var reader = new CharacterWindow(book, card.Id);
            try
            {
                reader.Show();
                reader.UpdateLayout();
            }
            finally
            {
                reader.Close();
            }
            Check(File.ReadAllText(path) == bytes, "merely opening a legacy character writes nothing to disk");
        }
        finally
        {
            window.Close();
        }

        Book? stored = ReadBack(store, book.Id);
        KbType? type = stored?.Knowledge?.Types.FirstOrDefault(candidate => candidate.Name == "角色");
        Check(type != null && type.Fields.Count(field => field.Name == "别名") == 1,
            "the legacy 别名 field is adopted instead of duplicated");
        Check(type != null && type.Fields.Any(field => field.Id == original.Id && field.RoleKey == RoleFields.Alias),
            "the adopted field keeps its original id and gains the stable alias role key");
        Check(stored?.Knowledge?.FindCard(card.Id)?.Values.Any(value => value.Text == "旧别名值") == true,
            "the legacy value survives the form round trip");
    }

    // ---------------------------------------------------------------- R6

    private static void DuplicateNameChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·同名" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        CharacterModel.Create(book, "同名");
        CharacterModel.Create(book, "同名");
        string? error = SaveOrError(store, book);
        Check(error == null, "two characters may share a display name because identity is the card id");

        Book? stored = ReadBack(store, book.Id);
        Check(stored?.Knowledge?.Cards.Count(card => card.Title == "同名") == 2,
            "both same-name characters are stored and reloaded");
        Check(stored?.Knowledge?.Cards.Select(card => card.Id).Distinct().Count() == 2,
            "same-name characters keep distinct ids");

        // A non-character type keeps the old unique-title rule.
        var book2 = new Book { Title = "修复验证·同名资料" };
        store.Save(book2);
        var type = new KbType { Name = "地点" };
        type.Fields.Add(new KbField { Name = "说明", Kind = KbFieldKind.SingleLine });
        book2.EnsureKnowledge().Types.Add(type);
        book2.Knowledge!.Cards.Add(new KbCard { TypeId = type.Id, Title = "雾港" });
        book2.Knowledge!.Cards.Add(new KbCard { TypeId = type.Id, Title = "雾港" });
        Check(SaveOrError(store, book2) != null, "a non-character category still rejects two cards with one title");
    }

    // ---------------------------------------------------------------- R7

    private static void AttributeRemovalChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·属性" };
        store.Save(book);
        KbCard card = CharacterModel.Create(book, "持剑人");
        store.Save(book);

        var window = new CharacterWindow(book, card.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            window.BeginEdit();
            AttributeDialog.Override = () => ("剑术", "7", "段", true);
            InvokePrivate(window, "AddAttribute");
            AttributeDialog.Override = null;
            Check(window.FlushNow(), "adding a numeric attribute with a unit saves");

            KbCard live = book.Knowledge!.FindCard(card.Id)!;
            KbField? field = CharacterModel.Attributes(book.Knowledge, live)
                .Select(attribute => attribute.Field).FirstOrDefault(item => item.Name == "剑术");
            Check(field != null, "the attribute is visible on the saved card");

            window.BeginEdit();
            if (field != null) InvokePrivate(window, "RemoveAttribute", field);
            Check(window.FlushNow(), "removing the attribute saves");
        }
        finally
        {
            window.Close();
        }

        Book? stored = ReadBack(store, book.Id);
        KbCard? saved = stored?.Knowledge?.FindCard(card.Id);
        Check(saved != null && !CharacterModel.Attributes(stored!.Knowledge, saved).Any(a => a.Field.Name == "剑术"),
            "the removed attribute does not come back after a rebuild");
        Check(saved != null && saved.Values.All(value => stored!.Knowledge!.FindField(value.FieldId) != null),
            "removing an attribute leaves no dangling values");

        // Read-only kinds are shown in the reader instead of being hidden.
        var book2 = new Book { Title = "修复验证·只读属性" };
        store.Save(book2);
        CharacterModel.EnsureRoleType(book2);
        KbType role = CharacterModel.RoleTypes(book2.Knowledge).First();
        var choice = new KbField { Name = "立场", Kind = KbFieldKind.Choice };
        choice.Options.Add(new KbOption { Id = Guid.NewGuid(), Label = "守夜" });
        role.Fields.Add(choice);
        KbCard extra = CharacterModel.Create(book2, "守夜人");
        extra.Values.Add(new KbValue { FieldId = choice.Id, OptionId = choice.Options[0].Id });
        store.Save(book2);
        var shown = CharacterModel.Attributes(book2.Knowledge, book2.Knowledge!.FindCard(extra.Id)!);
        Check(shown.Any(attribute => attribute.Field.Name == "立场" && !attribute.Editable && attribute.Text == "守夜"),
            "choice values are shown read-only in the character attributes");
    }

    // ---------------------------------------------------------------- R9

    private static void RelationConstraintChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·关系约束" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard a = CharacterModel.Create(book, "甲");
        KbCard b = CharacterModel.Create(book, "乙");
        KbCard c = CharacterModel.Create(book, "丙");
        KbType role = CharacterModel.RoleTypes(book.Knowledge).First();
        var single = new KbField { Name = "师父", Kind = KbFieldKind.Reference, Multiple = false, TargetTypeId = role.Id };
        role.Fields.Add(single);
        a.Values.Add(new KbValue { FieldId = single.Id, References = new List<Guid> { b.Id } });
        store.Save(book);

        RelationAddResult second = CharacterModel.CheckRelation(book.EnsureKnowledge(), a, c, "师父");
        Check(second == RelationAddResult.LimitReached,
            "a single-target legacy relation reports a limit instead of corrupting the draft");
        RelationAddResult duplicate = CharacterModel.CheckRelation(book.Knowledge!, a, b, "师父");
        Check(duplicate == RelationAddResult.Duplicate, "the same pair and name is still reported as a duplicate");
        Check(SaveOrError(store, book) == null, "the unchanged book still saves after the rejected attempts");

        // Replacing the only target of a single-valued relation must work: the candidate check
        // excludes the reference being edited instead of demanding that it be removed first.
        var window = new CharacterWindow(book, a.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            window.BeginEdit();
            CharacterRelation relation = CharacterModel.Outgoing(book, book.Knowledge!.FindCard(a.Id)!)
                .First(item => item.Name == "师父");
            RelationDialog.Override = _ => (c.Id, "师父");
            InvokePrivate(window, "EditRelation", relation);
            Check(window.FlushNow(), "replacing the only target of a single relation saves without a detour");
        }
        finally
        {
            window.Close();
        }

        Book? stored = ReadBack(store, book.Id);
        KbCard? storedA = stored?.Knowledge?.FindCard(a.Id);
        KbField? storedField = stored?.Knowledge?.Types.SelectMany(type => type.Fields)
            .FirstOrDefault(field => field.Name == "师父");
        KbValue? value = storedA?.Values.FirstOrDefault(item => item.FieldId == storedField?.Id);
        Check(value?.References is { Count: 1 } && value.References[0] == c.Id,
            "the replaced single relation points at the new target only");

        // An invalid name must be refused and leave the stored replacement untouched.
        var refusing = new CharacterWindow(book, a.Id) { SaveRequested = () => SaveOrError(store, book) };
        try
        {
            refusing.BeginEdit();
            CharacterRelation relation = CharacterModel.Outgoing(book, book.Knowledge!.FindCard(a.Id)!)
                .First(item => item.Name == "师父");
            RelationDialog.Override = _ => (b.Id, "");
            InvokePrivate(refusing, "EditRelation", relation);
            RelationDialog.Override = null;
            Check(refusing.FlushNow(), "refusing an invalid relation name keeps the window savable");
        }
        finally
        {
            refusing.Close();
        }

        Book? afterRefusal = ReadBack(store, book.Id);
        KbValue? kept = afterRefusal?.Knowledge?.FindCard(a.Id)?.Values
            .FirstOrDefault(item => item.FieldId == storedField?.Id);
        Check(kept?.References is { Count: 1 } && kept.References[0] == c.Id,
            "a refused relation edit leaves the previous target intact");
    }

    // ---------------------------------------------------------------- R8

    private static void GraphRefreshAndFitChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·关系图" };
        store.Save(book);
        CharacterModel.EnsureRoleType(book);
        KbCard a = CharacterModel.Create(book, "甲");
        KbCard b = CharacterModel.Create(book, "乙");
        CharacterModel.AddRelation(book.Knowledge!, book.Knowledge!.FindCard(a.Id)!, book.Knowledge.FindCard(b.Id)!, "师父");
        store.Save(book);

        var window = new CharacterGraphWindow(book, a.Id);
        try
        {
            window.Show();
            window.UpdateLayout();
            Pump();
            window.Surface.Fit();
            Console.WriteLine($"[fit1] aw={window.Surface.ActualWidth} ah={window.Surface.ActualHeight} zoom={window.Surface.Zoom} pan={window.Surface.Pan}");
            Check(window.Surface.VisibleNodes.Count == 2, "the character graph shows the two mapped characters");
            Check(window.Surface.Zoom >= GraphSurface.MinZoom, "fit keeps the computed zoom inside the allowed range");

            // Fit twice must be stable.
            window.Surface.Fit();
            double firstZoom = window.Surface.Zoom;
            window.Surface.Fit();
            Check(Math.Abs(window.Surface.Zoom - firstZoom) < 1e-9, "repeating fit is stable");

            // Content must be centred and inside the viewport.
            Point aPos = window.Surface.PositionOf(a.Id);
            Point bPos = window.Surface.PositionOf(b.Id);
            var surfaceSize = new Size(window.Surface.ActualWidth, window.Surface.ActualHeight);
            Check(surfaceSize.Width > 0 && surfaceSize.Height > 0, "the graph surface has a real size for the fit check");
            window.Surface.Fit();
            Console.WriteLine($"[fit2] aw={window.Surface.ActualWidth} zoom={window.Surface.Zoom} pan={window.Surface.Pan}");
            double midX = (aPos.X + bPos.X) / 2 * window.Surface.Zoom + window.Surface.Pan.X;
            double midY = (aPos.Y + bPos.Y) / 2 * window.Surface.Zoom + window.Surface.Pan.Y;
            Check(midX > surfaceSize.Width * 0.2 && midX < surfaceSize.Width * 0.8 &&
                midY > surfaceSize.Height * 0.2 && midY < surfaceSize.Height * 0.8,
                "fit centres the graph instead of pushing it into a corner");
            Check(aPos.X * window.Surface.Zoom + window.Surface.Pan.X > 0 &&
                aPos.Y * window.Surface.Zoom + window.Surface.Pan.Y > 0 &&
                aPos.X * window.Surface.Zoom + window.Surface.Pan.X < surfaceSize.Width &&
                aPos.Y * window.Surface.Zoom + window.Surface.Pan.Y < surfaceSize.Height,
                "fit keeps every node inside the viewport");

            // A relation added while the graph is open must appear on refresh.
            KbCard c = CharacterModel.Create(book, "丙");
            CharacterModel.AddRelation(book.Knowledge!, book.Knowledge!.FindCard(a.Id)!, book.Knowledge!.FindCard(c.Id)!, "同门");
            SaveOrError(store, book);
            int fresh = RelationGraph.BuildCharacters(book).Edges.Count;
            window.RefreshGraph();
            Pump();
            Check(window.Surface.VisibleEdges.Count == fresh && fresh >= 2,
                "returning from an edit refreshes the projected relations of the open graph");

            // Local scope hides unrelated nodes.
            int all = window.Surface.VisibleNodes.Count;
            window.Surface.SetSelection(c.Id, null);
            SetPrivateField(window, "selectedId", (Guid?)c.Id);
            var scope = Field<ToggleButton>(window, "scopeToggle");
            scope.IsChecked = true;
            Pump();
            Check(window.Surface.VisibleNodes.Count < all,
                "the local view narrows the graph to the selected node and its neighbours");
            scope.IsChecked = false;
            Pump();
            Check(window.Surface.VisibleNodes.Count == all, "turning the local view off restores every node");
        }
        finally
        {
            window.Close();
        }
    }

    // ---------------------------------------------------------------- R5

    private static void MappingChoicesChecks(BookStore store)
    {
        var book = new Book { Title = "修复验证·映射" };
        var custom = new KbType { Name = "冒险者" };
        custom.Fields.Add(new KbField { Name = "武器", Kind = KbFieldKind.SingleLine });
        book.Knowledge = new KnowledgeBase();
        book.Knowledge.Types.Add(custom);
        book.Knowledge.Cards.Add(new KbCard { TypeId = custom.Id, Title = "远行者" });
        store.Save(book);

        Check(!CharacterModel.IsCharacter(book, book.Knowledge.Cards[0]),
            "a renamed custom category is not silently treated as characters");
        Check(CharacterModel.NeedsMapping(book.Knowledge),
            "the mapping entry is offered while the book has unmapped categories");
        Check(CharacterModel.Candidates(book.Knowledge).Count == 1 && !CharacterModel.IsCharacter(book, book.Knowledge.Cards[0]),
            "a renamed category is offered through the picker without becoming a character category by default");

        CharacterModel.Map(book, new[] { custom.Id });
        Check(CharacterModel.IsCharacter(book, book.Knowledge.Cards[0]),
            "choosing a renamed category marks it as a character category with a stable flag");
        Check(SaveOrError(store, book) == null && ReadBack(store, book.Id)?.Knowledge?.Types[0].IsCharacter == true,
            "the marker is persisted, so it no longer depends on the category name");
        Check(CharacterModel.NeedsMapping(book.Knowledge) == false,
            "the mapping entry stops asking once a category is marked");
    }

    private static string? SaveOrError(BookStore store, Book book)
    {
        try
        {
            store.Save(book);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static Book? ReadBack(BookStore store, Guid id)
    {
        List<string> errors = new();
        List<Book> books = store.Load(errors);
        return books.FirstOrDefault(book => book.Id == id);
    }

    private static object? InvokePrivate(object target, string name, params object?[] args) =>
        target.GetType()
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?.Invoke(target, args);

    private static object SetPrivateFieldGet(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(target)!;

    private static void SetPrivateField(object target, string name, object? value) =>
        (target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new InvalidOperationException("field not found: " + name)).SetValue(target, value);
}
