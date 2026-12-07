using System.Text.Json;
using System.Text.RegularExpressions;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulChecks;

/// <summary>
/// Phase 4 (DSH-Task-16) core checks: character faction &amp; tags, relation metadata
/// (category/strength/note), multi-field character filtering, graph projection, per-book
/// layout persistence in WorkspaceStateStore, legacy compatibility, and 3-language completeness.
/// </summary>
public static class Task16CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task16");
        Directory.CreateDirectory(folder);
        var store = new BookStore(Path.Combine(folder, "Books"));

        // ------------------------------------------------ 1. Faction & Tags JSON omission & round trip
        var bookA = new Book
        {
            Title = "角色打磨·甲书",
            Entries = { new Entry { Kind = "章节", Title = "第一章", Text = "雨夜起风。" } }
        };
        KbType roleType = CharacterModel.EnsureRoleType(bookA);
        check(roleType.Fields.Count(f => f.RoleKey != null) == 5 && RoleFields.Base.Length == 5,
            "RoleFields.Base remains 5 built-in slots without breaking existing schema contracts");

        KbCard plainChar = CharacterModel.Create(bookA, "普通路人");
        KbCard hero = CharacterModel.Create(bookA, "沈砚");
        KbCard ally = CharacterModel.Create(bookA, "阿澄");
        KbCard rival = CharacterModel.Create(bookA, "陆冥");

        CharacterModel.SetFaction(hero, "  潮汐会  ");
        CharacterModel.SetTagsFromText(hero, "#主角，守夜人, 剑修, #主角,  ");
        KbField? aliasField = CharacterModel.RoleField(bookA.Knowledge, hero, RoleFields.Alias);
        KbField? summaryField = CharacterModel.RoleField(bookA.Knowledge, hero, RoleFields.Summary);
        if (aliasField != null) CharacterModel.WriteText(hero, aliasField, "青衫客");
        if (summaryField != null) CharacterModel.WriteText(hero, summaryField, "灯塔下的年轻守望者");

        CharacterModel.SetFaction(ally, "潮汐会");
        CharacterModel.SetTags(ally, new[] { "守夜人", "航海" });
        CharacterModel.SetFaction(rival, "黑帆帮");
        CharacterModel.SetTagsFromText(rival, "反派；剑修");

        store.Save(bookA);
        string rawJson = File.ReadAllText(store.PathFor(bookA));
        using (var doc = JsonDocument.Parse(rawJson))
        {
            var cards = doc.RootElement.GetProperty("Knowledge").GetProperty("Cards").EnumerateArray().ToList();
            var rawPlain = cards.Single(c => c.GetProperty("Id").GetGuid() == plainChar.Id);
            var rawHero = cards.Single(c => c.GetProperty("Id").GetGuid() == hero.Id);
            check(!rawPlain.TryGetProperty("Faction", out _) &&
                  !rawPlain.TryGetProperty("Tags", out _) &&
                  rawHero.GetProperty("Faction").GetString() == "潮汐会" &&
                  rawHero.GetProperty("Tags").GetArrayLength() == 3,
                "plain characters omit Faction/Tags while populated characters persist trimmed faction & deduped tags");
        }

        Book reloadedA = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        KbCard reloadedHero = reloadedA.Knowledge!.FindCard(hero.Id)!;
        check(CharacterModel.GetFaction(reloadedHero) == "潮汐会" &&
              CharacterModel.GetTags(reloadedHero).SequenceEqual(new[] { "主角", "守夜人", "剑修" }),
            "faction and deduped tag order survive save and reload");

        // Clearing faction & tags removes empty payload
        CharacterModel.SetFaction(reloadedHero, "   ");
        CharacterModel.SetTagsFromText(reloadedHero, " , ");
        check(reloadedHero.Faction == null && reloadedHero.Tags == null,
            "clearing faction and tags resets fields to null so no empty junk is written");
        CharacterModel.SetFaction(reloadedHero, "潮汐会");
        CharacterModel.SetTagsFromText(reloadedHero, "主角, 守夜人, 剑修");

        // ------------------------------------------------ 2. Multi-field search, filters & faction palette
        check(CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "青衫客") &&
              CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "灯塔") &&
              CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "潮汐会") &&
              CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "剑修") &&
              !CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "不存在"),
            "MatchesFilter matches title, alias, summary, faction, and tags");
        check(CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "", "潮汐会", "守夜人") &&
              !CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "", "黑帆帮", null) &&
              CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedA.Knowledge.FindCard(plainChar.Id)!, "",
                  CharacterModel.UnassignedFactionSentinel, null) &&
              !CharacterModel.MatchesFilter(reloadedA.Knowledge, reloadedHero, "",
                  CharacterModel.UnassignedFactionSentinel, null),
            "MatchesFilter combines faction (including unassigned sentinel) and tag filters accurately");

        check(CharacterModel.AllFactions(reloadedA.Knowledge).SequenceEqual(new[] { "黑帆帮", "潮汐会" }) ||
              CharacterModel.AllFactions(reloadedA.Knowledge).ToHashSet().SetEquals(new[] { "潮汐会", "黑帆帮" }),
            "AllFactions returns distinct non-empty factions in current book");
        check(CharacterModel.AllTags(reloadedA.Knowledge).ToHashSet().SetEquals(new[] { "主角", "守夜人", "剑修", "航海", "反派" }),
            "AllTags returns distinct tags in current book");

        check(CharacterModel.FactionRgb("潮汐会") == CharacterModel.FactionRgb(" 潮汐会 ") &&
              CharacterModel.FactionRgb("") == CharacterModel.FactionRgb(null),
            "FactionRgb is deterministic across trimmed casing and empty fallback");

        // Book B isolation
        var bookB = new Book { Title = "角色打磨·乙书" };
        KbCard bChar = CharacterModel.Create(bookB, "乙主角");
        CharacterModel.SetFaction(bChar, "北方学派");
        CharacterModel.SetTagsFromText(bChar, "学者");
        store.Save(bookB);
        check(!CharacterModel.AllFactions(bookB.Knowledge).Contains("潮汐会") &&
              !CharacterModel.AllTags(bookB.Knowledge).Contains("守夜人"),
            "factions and tags remain strictly isolated per book");

        // Structural validation rejects blank tag items or invalid relation meta
        KnowledgeBase badKb = reloadedA.Knowledge.Clone();
        badKb.Cards[0].Tags = new List<string> { "  " };
        check(KnowledgeRules.StructuralProblem(badKb) != null,
            "StructuralProblem rejects blank entries inside KbCard.Tags");

        // ------------------------------------------------ 3. Signature & MergeCard with Faction/Tags/RelationMeta
        KbCard reloadedAlly = reloadedA.Knowledge.FindCard(ally.Id)!;
        KbCard reloadedRival = reloadedA.Knowledge.FindCard(rival.Id)!;

        string sig1 = CharacterModel.Signature(reloadedHero);
        var defaultMeta = CharacterModel.NormalizeMeta(RelationCategory.Neutral, RelationStrength.Medium, "  ");
        check(defaultMeta == null, "default category + medium strength + blank note normalizes to null");
        CharacterModel.AddRelation(reloadedA.Knowledge, reloadedHero, reloadedAlly, "搭档", defaultMeta);

        var hostileMeta = CharacterModel.NormalizeMeta(RelationCategory.Hostile, RelationStrength.Deep, "宿敌十年，誓不两立");
        check(hostileMeta != null, "non-default relation metadata produces persisted KbRelationMeta");
        CharacterModel.AddRelation(reloadedA.Knowledge, reloadedHero, reloadedRival, "死敌", hostileMeta);

        string sig2 = CharacterModel.Signature(reloadedHero);
        check(sig1 != sig2, "Signature reflects added relations and metadata");

        store.Save(reloadedA);
        string metaJson = File.ReadAllText(store.PathFor(reloadedA));
        using (var doc = JsonDocument.Parse(metaJson))
        {
            var rawHero = doc.RootElement.GetProperty("Knowledge").GetProperty("Cards").EnumerateArray()
                .Single(c => c.GetProperty("Id").GetGuid() == hero.Id);
            var partnerFieldId = reloadedA.Knowledge.FindType(hero.TypeId)!.Fields.Single(f => f.Name == "搭档").Id;
            var enemyFieldId = reloadedA.Knowledge.FindType(hero.TypeId)!.Fields.Single(f => f.Name == "死敌").Id;
            var partnerVal = rawHero.GetProperty("Values").EnumerateArray()
                .Single(v => v.GetProperty("FieldId").GetGuid() == partnerFieldId);
            var enemyVal = rawHero.GetProperty("Values").EnumerateArray()
                .Single(v => v.GetProperty("FieldId").GetGuid() == enemyFieldId);
            check(!partnerVal.TryGetProperty("RelationMeta", out _) &&
                  enemyVal.TryGetProperty("RelationMeta", out _),
                "default relation omits RelationMeta in JSON while rich relation persists it");
        }

        // Reload and verify RelationGraph & Outgoing/Incoming
        Book withRel = store.Load(new List<string>()).Single(b => b.Id == bookA.Id);
        KbCard withRelHero = withRel.Knowledge!.FindCard(hero.Id)!;
        KbCard withRelRival = withRel.Knowledge.FindCard(rival.Id)!;
        List<CharacterRelation> outgoing = CharacterModel.Outgoing(withRel, withRelHero);
        List<CharacterRelation> incoming = CharacterModel.Incoming(withRel, withRelRival);
        CharacterRelation rivalRel = outgoing.Single(r => r.TargetId == rival.Id);
        check(rivalRel.Category == RelationCategory.Hostile &&
              rivalRel.Strength == RelationStrength.Deep &&
              rivalRel.Note == "宿敌十年，誓不两立" &&
              incoming.Single(r => r.TargetId == hero.Id).Category == RelationCategory.Hostile,
            "Outgoing and Incoming expose persisted Category, Strength, and Note");

        RelationGraph graph = RelationGraph.BuildCharacters(withRel);
        GraphNode heroNode = graph.ById[hero.Id];
        GraphEdge rivalEdge = graph.Edges.Single(e => e.SourceId == hero.Id && e.TargetId == rival.Id);
        check(heroNode.Faction == "潮汐会" &&
              heroNode.Tags.SequenceEqual(new[] { "主角", "守夜人", "剑修" }) &&
              rivalEdge.Category == RelationCategory.Hostile &&
              rivalEdge.Strength == RelationStrength.Deep &&
              rivalEdge.Note == "宿敌十年，誓不两立",
            "RelationGraph projects node faction/tags and edge category/strength/note");

        // In-place SetRelation metadata update & target migration & RemoveRelation cleanup
        var friendlyMeta = CharacterModel.NormalizeMeta(RelationCategory.Friendly, RelationStrength.Light, "化敌为友");
        RelationAddResult editSame = CharacterModel.SetRelation(
            withRel.Knowledge, withRelHero, rivalRel.FieldId, rival.Id, withRelRival, "死敌", friendlyMeta);
        check(editSame == RelationAddResult.Added &&
              CharacterModel.GetRelationMeta(withRelHero, rivalRel.FieldId, rival.Id).Category == RelationCategory.Friendly &&
              CharacterModel.GetRelationMeta(withRelHero, rivalRel.FieldId, rival.Id).EffectiveStrength == RelationStrength.Light,
            "SetRelation updates metadata in place without false Duplicate rejection");

        KbCard withRelAlly = withRel.Knowledge.FindCard(ally.Id)!;
        RelationAddResult moved = CharacterModel.SetRelation(
            withRel.Knowledge, withRelHero, rivalRel.FieldId, rival.Id, withRelAlly, "挚友", friendlyMeta);
        check(moved == RelationAddResult.Added &&
              CharacterModel.Outgoing(withRel, withRelHero).Any(r => r.Name == "挚友" && r.TargetId == ally.Id && r.Note == "化敌为友"),
            "SetRelation migrates relation metadata when renaming field and changing target");

        var friendFieldId = withRel.Knowledge.FindType(hero.TypeId)!.Fields.Single(f => f.Name == "挚友").Id;
        check(CharacterModel.RemoveRelation(withRel.Knowledge, withRelHero, friendFieldId, ally.Id) &&
              withRelHero.Values.Single(v => v.FieldId == friendFieldId).RelationMeta == null,
            "RemoveRelation cleans up RelationMeta for the removed target");

        // MergeCard propagates Faction and Tags cleanly
        KnowledgeBase draftKb = withRel.Knowledge.Clone();
        KbCard draftHero = draftKb.FindCard(hero.Id)!;
        string baseline = CharacterModel.Signature(withRelHero);
        CharacterModel.SetFaction(draftHero, "新潮汐会");
        CharacterModel.SetTagsFromText(draftHero, "主角, 灯塔");
        var merge = CharacterModel.MergeCard(withRel.Knowledge, draftKb, draftHero, baseline, out _);
        check(merge == CharacterModel.MergeOutcome.Saved &&
              CharacterModel.GetFaction(withRelHero) == "新潮汐会" &&
              CharacterModel.GetTags(withRelHero).SequenceEqual(new[] { "主角", "灯塔" }),
            "MergeCard commits updated Faction and Tags");

        // Legacy v5/v6 book compatibility (old book without Faction/Tags/RelationMeta)
        var legacyBook = new Book
        {
            SchemaVersion = 6,
            Title = "旧书兼容",
            Knowledge = new KnowledgeBase()
        };
        var legType = new KbType { Name = "角色", IsCharacter = true };
        var legCard = new KbCard { TypeId = legType.Id, Title = "旧角色" };
        legacyBook.Knowledge.Types.Add(legType);
        legacyBook.Knowledge.Cards.Add(legCard);
        string legacyPath = Path.Combine(folder, "legacy6.json");
        File.WriteAllText(legacyPath, JsonSerializer.Serialize(legacyBook));
        Book legacyLoaded = BookStore.ReadBackup(legacyPath);
        check(CharacterModel.GetFaction(legacyLoaded.Knowledge!.FindCard(legCard.Id)!) == "" &&
              CharacterModel.GetTags(legacyLoaded.Knowledge.FindCard(legCard.Id)!).Count == 0,
            "legacy v6 book without Faction/Tags/RelationMeta loads cleanly with empty defaults");

        // ------------------------------------------------ 4. WorkspaceStateStore GraphLayout persistence
        string statePath = store.WorkspaceStatePath;
        var initialWorkspace = new WorkspaceState
        {
            LastBookId = bookA.Id,
            FontSize = 20,
            ToolWidth = 300
        };
        WorkspaceStateStore.Save(statePath, initialWorkspace);

        byte[] bookABytesBefore = File.ReadAllBytes(store.PathFor(bookA));
        var graphState = new GraphViewState
        {
            Zoom = 1.35,
            PanX = 120.5,
            PanY = -45.25,
            Nodes =
            {
                [hero.Id] = new GraphNodeLayout { X = 410, Y = 220, Pinned = true },
                [ally.Id] = new GraphNodeLayout { X = 680, Y = 340, Pinned = false },
                [Guid.Empty] = new GraphNodeLayout { X = 1, Y = 1, Pinned = true },
                [rival.Id] = new GraphNodeLayout { X = double.NaN, Y = 10, Pinned = true }
            }
        };
        WorkspaceStateStore.SaveGraphLayout(statePath, bookA.Id, graphState);

        GraphViewState? loadedGraph = WorkspaceStateStore.LoadGraphLayout(statePath, bookA.Id);
        WorkspaceState loadedWs = WorkspaceStateStore.Load(statePath);
        check(loadedGraph != null &&
              Math.Abs(loadedGraph.Zoom - 1.35) < 1e-6 &&
              Math.Abs(loadedGraph.PanX - 120.5) < 1e-6 &&
              loadedGraph.Nodes.Count == 2 &&
              loadedGraph.Nodes[hero.Id].Pinned &&
              Math.Abs(loadedGraph.Nodes[hero.Id].X - 410) < 1e-6 &&
              !loadedGraph.Nodes[ally.Id].Pinned &&
              loadedWs.FontSize == 20 &&
              loadedWs.ToolWidth == 300 &&
              WorkspaceStateStore.LoadGraphLayout(statePath, bookB.Id) == null,
            "SaveGraphLayout persists valid node positions/pins/viewport per book without clobbering workspace state");

        check(File.ReadAllBytes(store.PathFor(bookA)).SequenceEqual(bookABytesBefore),
            "saving graph layout never modifies book JSON bytes");

        var loadErrs = new List<string>();
        List<Book> loadedBooks = store.Load(loadErrs);
        check(loadErrs.Count == 0 && loadedBooks.Count == 2,
            "BookStore.Load continues to ignore workspace-state.json with graph layouts");

        // ------------------------------------------------ 5. Localization completeness check for Task 16 keys
        string[] task16Keys =
        {
            "Char.Faction", "Char.FactionHint", "Char.FactionUnassigned", "Char.Tags", "Char.TagsHint",
            "Char.FilterFactionAll", "Char.FilterTagAll", "Char.FilterClear", "Char.CountFiltered",
            "Char.RelationSource", "Char.RelationCategory", "Char.RelationStrength", "Char.RelationNote", "Char.RelationNoteEmpty",
            "Char.RelCat.Neutral", "Char.RelCat.Friendly", "Char.RelCat.Faction", "Char.RelCat.Hostile",
            "Char.RelStr.Light", "Char.RelStr.Medium", "Char.RelStr.Deep",
            "G.AddRelation", "G.ExportPng", "G.ExportTitle", "G.ExportSuccess", "G.ExportFailed", "G.ExportEmpty",
            "G.FilterCategoryAll", "G.FilterEmpty", "G.Pin", "G.DeleteRelationConfirm", "G.RelationUpdated",
            "G.NeedTwoCharacters", "G.LegendFactions", "G.LegendRelations"
        };
        bool allPresent = true;
        foreach (string key in task16Keys)
        {
            L.CatalogItem? item = L.Catalog.FirstOrDefault(e => e.Key == key);
            if (item == null || string.IsNullOrWhiteSpace(item.Zh) ||
                string.IsNullOrWhiteSpace(item.Ja) || string.IsNullOrWhiteSpace(item.En))
            {
                allPresent = false;
                break;
            }
            string Shape(string s) => string.Join(",", Regex.Matches(s, @"\{(\d+)\}").Select(m => m.Groups[1].Value).OrderBy(v => v));
            if (Shape(item.Zh) != Shape(item.Ja) || Shape(item.Zh) != Shape(item.En))
            {
                allPresent = false;
                break;
            }
        }
        check(allPresent, "all Task 16 localization keys exist in zh-CN/ja-JP/en-US with matching placeholders");
    }
}
