using System.Diagnostics;
using System.Text.Json;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Day 16 core checks: memo model, character/relationship model, schema-6 upgrade and the
/// day15 compatibility fix (a v2-v4 book written by day15 may legally carry template records).
/// </summary>
public static class Day16CoreChecks
{
    public static void Run(BookStore store, string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "day16");
        Directory.CreateDirectory(folder);
        var local = new BookStore(Path.Combine(folder, "books"));
        Directory.CreateDirectory(local.Root);

        // ---------------------------------------------------------------- memos
        var memoBook = new Book { Title = "便签书" };
        Memo first = MemoModel.New(memoBook, "同名", "第一条正文");
        Memo second = MemoModel.New(memoBook, "同名", "第二条正文");
        Memo third = MemoModel.New(memoBook, "计划", "整理第三章的时间线");
        check(first.Id != second.Id, "equal memo titles get distinct stable ids");
        check(second.Id != third.Id, "every memo keeps its own generated id");

        MemoModel.TogglePin(memoBook, third.Id);
        List<MemoRow> listed = MemoModel.List(memoBook, "");
        check(listed[0].Id == third.Id && listed[0].Pinned, "pinned memo sorts before newer notes");
        check(listed.Count(row => row.Title == "同名") == 2, "search and listing keep every equal-titled memo");

        List<MemoRow> found = MemoModel.List(memoBook, "时间线");
        check(found.Count == 1 && found[0].Id == third.Id, "memo search matches the body text");

        local.Save(memoBook);
        Book memoReloaded = local.Load(new()).Single(book => book.Id == memoBook.Id);
        check(memoReloaded.SchemaVersion == 6, "saving memos raises the book to schema 6");
        check(memoReloaded.Memos?.Count == 3 &&
              memoReloaded.Memos.Single(memo => memo.Id == third.Id).Pinned &&
              memoReloaded.Memos.Single(memo => memo.Id == first.Id).Text == "第一条正文",
            "memo ids, pin state, and text survive save and reload");
        MemoModel.Remove(memoReloaded, first.Id);
        local.Save(memoReloaded);
        Book afterDelete = local.Load(new()).Single(book => book.Id == memoBook.Id);
        check(MemoModel.List(afterDelete, "").All(row => row.Id != first.Id) &&
              MemoModel.List(afterDelete, "", deletedToo: true).Any(row => row.Id == first.Id),
            "a deleted memo leaves the active list but stays in the deleted list");
        MemoModel.Restore(afterDelete, first.Id);
        local.Save(afterDelete);
        check(local.Load(new()).Single(book => book.Id == memoBook.Id).Memos!.Any(memo => memo.Id == first.Id && !memo.Deleted),
            "a deleted memo can be restored after reload");
        MemoModel.Remove(afterDelete, second.Id);
        check(!MemoModel.Purge(afterDelete, third.Id) && MemoModel.Purge(afterDelete, second.Id),
            "only deleted memos can be purged");

        // legacy text settings keep their original entry identity
        var legacyEntry = new Entry { Kind = "设定·背景", Title = "旧背景", Text = "旧文字设定" };
        var legacyBook = new Book { Title = "旧设定书", Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" }, legacyEntry } };
        List<MemoRow> legacyRows = MemoModel.List(legacyBook, "");
        check(legacyRows.Count == 1 && legacyRows[0].Id == legacyEntry.Id && legacyRows[0].Legacy &&
              legacyRows[0].Kind == "设定·背景",
            "legacy text settings appear as memo rows with their original id and kind");
        MemoModel.SetText(legacyBook, legacyEntry.Id, "新背景", "新文字设定");
        check(legacyBook.Entries.Single(entry => entry.Id == legacyEntry.Id).Title == "新背景" &&
              legacyBook.Entries.Single(entry => entry.Id == legacyEntry.Id).Kind == "设定·背景" &&
              (legacyBook.Memos?.Count ?? 0) == 0,
            "editing a legacy row writes back to the original entry without copying it into memos");

        var duplicateMemo = new Book { Title = "重复便签" };
        duplicateMemo.Memos = new() { new Memo { Title = "a" }, new Memo { Title = "b" } };
        duplicateMemo.Memos[1].Id = duplicateMemo.Memos[0].Id;
        check(MemoModel.StructuralProblem(duplicateMemo) != null, "duplicate memo ids are reported structurally");

        // ---------------------------------------------------------------- schema 6 snapshot on upgrade
        var upgradePath = Path.Combine(folder, "upgrade.json");
        var v5 = new Book { SchemaVersion = 5, Title = "升级前的书", Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } } };
        File.WriteAllText(upgradePath, JsonSerializer.Serialize(v5));
        Book loadedV5 = BookStore.ReadBackup(upgradePath);
        MemoModel.New(loadedV5, "升级后新增", "便签");
        string target = local.PathFor(loadedV5);
        File.Copy(upgradePath, target, overwrite: true);
        local.Save(loadedV5);
        string[] snapshots = Directory.GetFiles(local.Root, loadedV5.Id.ToString("N") + ".json.before-day16-v5-*.bak");
        check(loadedV5.SchemaVersion == 6 && snapshots.Length == 1,
            "the first save with memo data keeps a byte snapshot of the v5 file");

        // ---------------------------------------------------------------- day15 compatibility (0-1)
        var day15Path = Path.Combine(folder, "day15-template.json");
        var day15Book = new Book
        {
            SchemaVersion = 4,
            Title = "day15 模板书",
            Entries = new() { new Entry { Kind = "章节", Title = "第一章", Text = "正文" } },
            Knowledge = new KnowledgeBase()
        };
        day15Book.Knowledge.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 1 });
        day15Book.Knowledge.Types.Add(new KbType { Name = "角色" });
        File.WriteAllText(day15Path, JsonSerializer.Serialize(day15Book));
        byte[] beforeBytes = File.ReadAllBytes(day15Path);
        bool loadedLegacy = true;
        Book reloadedDay15;
        try
        {
            reloadedDay15 = BookStore.ReadBackup(day15Path);
        }
        catch (InvalidDataException)
        {
            reloadedDay15 = day15Book;
            loadedLegacy = false;
        }

        check(loadedLegacy && reloadedDay15.Knowledge!.AppliedTemplates.Count == 1 &&
              reloadedDay15.Knowledge.AppliedTemplates[0].TemplateId == "wangyou",
            "a day15 v4 book with a template record loads instead of being rejected (0-1)");
        check(File.ReadAllBytes(day15Path).SequenceEqual(beforeBytes),
            "loading a day15 template book does not rewrite the file (0-1)");

        var day15Store = new BookStore(Path.Combine(folder, "day15-books"));
        Directory.CreateDirectory(day15Store.Root);
        string day15Target = day15Store.PathFor(reloadedDay15);
        File.Copy(day15Path, day15Target, overwrite: true);
        reloadedDay15.Entries[0].Text = "正文（已编辑）";
        day15Store.Save(reloadedDay15);
        string[] templateSnapshots = Directory.GetFiles(day15Store.Root, reloadedDay15.Id.ToString("N") + ".json.before-template-v4-*.bak");
        Book savedDay15 = BookStore.ReadBackup(day15Target);
        check(savedDay15.SchemaVersion == 5 && savedDay15.Knowledge!.AppliedTemplates.Count == 1 &&
              templateSnapshots.Length == 1,
            "saving a day15 template book upgrades to v5 and keeps the original bytes (0-1)");

        // a corrupt template record is still refused
        var corruptBook = new Book { SchemaVersion = 4, Title = "损坏模板记录", Knowledge = new KnowledgeBase() };
        corruptBook.Knowledge.AppliedTemplates.Add(new KbTemplateUse { TemplateId = "wangyou", Version = 0 });
        string corruptPath = Path.Combine(folder, "corrupt-template.json");
        File.WriteAllText(corruptPath, JsonSerializer.Serialize(corruptBook));
        bool corruptRejected = false;
        try { BookStore.ReadBackup(corruptPath); }
        catch (InvalidDataException) { corruptRejected = true; }
        check(corruptRejected, "a corrupt template record in a day15 book is still rejected (0-1)");

        // ---------------------------------------------------------------- characters
        var book = new Book { Title = "角色书" };
        KbType roleType = CharacterModel.EnsureRoleType(book);
        check(roleType.IsCharacter && roleType.Fields.Count(field => field.RoleKey != null) >= 5,
            "the first character opens a minimal marked role category with base fields");
        KbCard hero = CharacterModel.Create(book, "阿岚");
        KbCard rival = CharacterModel.Create(book, "朔风");
        check(book.Knowledge!.Cards.Count == 2 && hero.TypeId == roleType.Id,
            "a character can be created with a name only");
        Guid heroId = hero.Id;
        hero.Title = "阿岚·改名";
        check(CharacterModel.Characters(book).Any(card => card.Id == heroId && card.Title == "阿岚·改名"),
            "renaming a character keeps the stable card id");

        KbField? summaryField = CharacterModel.RoleField(book.Knowledge, hero, RoleFields.Summary);
        check(summaryField != null, "the summary base field exists on the role category");
        if (summaryField != null)
        {
            CharacterModel.WriteText(hero, summaryField, "守塔人");
        }

        KbField age = CharacterModel.EnsureAttribute(roleType, "年龄", KbFieldKind.Number, "岁");
        CharacterModel.WriteText(hero, age, "31");
        check(CharacterModel.Attributes(book.Knowledge, hero).Any(attribute => attribute.Field.Name == "年龄" && attribute.IsNumber),
            "a free numeric attribute stores its name, number, and unit");

        RelationAddResult relation = CharacterModel.AddRelation(book.Knowledge, hero, rival, "师父");
        check(relation == RelationAddResult.Added, "a directed relation can be added");
        List<CharacterRelation> outgoing = CharacterModel.Outgoing(book, hero);
        List<CharacterRelation> incoming = CharacterModel.Incoming(book, rival);
        check(outgoing.Count == 1 && outgoing[0].Name == "师父" && outgoing[0].TargetId == rival.Id &&
              incoming.Count == 1 && incoming[0].TargetId == hero.Id,
            "the relation reads “阿岚 的 师父 是 朔风” and the reverse side records the reference");
        check(CharacterModel.Outgoing(book, rival).Count == 0,
            "the reverse direction is not implied as a symmetric relation");
        check(CharacterModel.AddRelation(book.Knowledge, hero, rival, "师父") == RelationAddResult.Duplicate,
            "an identical relation is not duplicated");
        check(CharacterModel.AddRelation(book.Knowledge, hero, rival, "同门") == RelationAddResult.Added,
            "the same two characters can hold several relations");
        KbField relationField = book.Knowledge.FindType(hero.TypeId)!.Fields.Single(field => field.Name == "师父");
        check(CharacterModel.RemoveRelation(hero, relationField.Id, rival.Id) &&
              CharacterModel.Outgoing(book, hero).Count == 1,
            "removing a relation keeps the characters and the other relations");
        check(book.Knowledge.FindCard(hero.Id) != null && book.Knowledge.FindCard(rival.Id) != null,
            "deleting a relation never deletes a character");

        // legacy category mapping is explicit
        var legacyKb = new KnowledgeBase();
        legacyKb.Types.Add(new KbType { Name = "人物" });
        var legacyRoleBook = new Book { Title = "旧角色书", Knowledge = legacyKb };
        check(CharacterModel.NeedsMapping(legacyKb) == false && CharacterModel.Candidates(legacyKb).Count == 1,
            "a single legacy category is used without asking");
        var multiKb = new KnowledgeBase();
        multiKb.Types.Add(new KbType { Name = "角色" });
        multiKb.Types.Add(new KbType { Name = "人物" });
        check(CharacterModel.NeedsMapping(multiKb) && CharacterModel.Candidates(multiKb).Count == 2,
            "several legacy categories require an explicit choice instead of guessing");
        CharacterModel.Map(new Book { Knowledge = multiKb }, new[] { multiKb.Types[1].Id });
        check(CharacterModel.MarkedTypes(multiKb).Count == 1 && multiKb.Types[1].IsCharacter &&
              !multiKb.Types[0].IsCharacter,
            "mapping marks only the chosen category");
        check(CharacterModel.IsLegacyName("登場人物") == false && CharacterModel.IsLegacyName("人物"),
            "legacy names are matched in memory, never persisted as identity");

        // the graph projects character cards only
        KbType equipment = new() { Name = "装备" };
        book.Knowledge.Types.Add(equipment);
        var sword = new KbCard { TypeId = equipment.Id, Title = "青锋" };
        book.Knowledge.Cards.Add(sword);
        var ownerField = new KbField { Name = "持有人", Kind = KbFieldKind.Reference, TargetTypeId = roleType.Id };
        equipment.Fields.Add(ownerField);
        sword.Values.Add(new KbValue { FieldId = ownerField.Id, References = new() { hero.Id } });
        RelationGraph people = RelationGraph.BuildCharacters(book);
        check(people.Nodes.Count == 2 && people.Nodes.All(node => node.CardId != sword.Id) &&
              people.Nodes.Any(node => node.CardId == hero.Id),
            "the character graph shows characters and hides equipment cards");
        check(people.Edges.All(edge => edge.SourceId != sword.Id && edge.TargetId != sword.Id),
            "equipment references never leak into the character graph");

        local.Save(book);
        Book charReloaded = local.Load(new()).Single(loaded => loaded.Id == book.Id);
        KbCard heroReloaded = charReloaded.Knowledge!.FindCard(heroId)!;
        check(heroReloaded.Title == "阿岚·改名" &&
              charReloaded.Knowledge.Types.Any(type => type.IsCharacter),
            "characters, role markers, and relations survive save and reload");
        check(CharacterModel.Outgoing(charReloaded, heroReloaded).Any(relation2 => relation2.Name == "同门"),
            "a relation survives save and reload with its direction");

        // old versions must refuse the new payload
        var older = new Book { SchemaVersion = 5, Title = "旧版本", Knowledge = new KnowledgeBase() };
        older.Knowledge.Types.Add(new KbType { Name = "角色", IsCharacter = true });
        string olderPath = Path.Combine(folder, "older.json");
        File.WriteAllText(olderPath, JsonSerializer.Serialize(older));
        bool olderRejected = false;
        try { BookStore.ReadBackup(olderPath); }
        catch (InvalidDataException) { olderRejected = true; }
        check(olderRejected, "a v5 file cannot carry the new character marker");

        // ---------------------------------------------------------------- performance
        var big = new Book { Title = "大规模关系书" };
        KbType bigType = CharacterModel.EnsureRoleType(big);
        var peopleCards = new List<KbCard>(500);
        for (int index = 0; index < 500; index++)
        {
            peopleCards.Add(new KbCard { TypeId = bigType.Id, Title = "角色" + index });
        }
        big.Knowledge!.Cards.AddRange(peopleCards);
        for (int index = 0; index < 1000; index++)
        {
            KbCard source = peopleCards[index % peopleCards.Count];
            KbCard targetCard = peopleCards[(index * 7 + 3) % peopleCards.Count];
            CharacterModel.AddRelation(big.Knowledge, source, targetCard, "关系" + (index % 40));
        }

        var stopwatch = Stopwatch.StartNew();
        RelationGraph bigGraph = RelationGraph.BuildCharacters(big);
        stopwatch.Stop();
        check(bigGraph.Nodes.Count == 500 && bigGraph.Edges.Count >= 900,
            "500 characters and 1000 relations build a complete character graph");
        check(stopwatch.ElapsedMilliseconds < 3000,
            "building the 500/1000 character graph stays under three seconds (" + stopwatch.ElapsedMilliseconds + " ms)");

        stopwatch.Restart();
        List<KbCard> matches = CharacterModel.Characters(big).Where(card => card.Title.Contains("49", StringComparison.Ordinal)).ToList();
        stopwatch.Stop();
        check(matches.Count > 0 && stopwatch.ElapsedMilliseconds < 500,
            "filtering 500 characters stays responsive (" + stopwatch.ElapsedMilliseconds + " ms)");
    }
}
