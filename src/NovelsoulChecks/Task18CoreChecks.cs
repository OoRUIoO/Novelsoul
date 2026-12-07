using System.Text.Json;
using System.Text.Json.Nodes;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 6 (DSH-Task-18) core checks: 3-level map hierarchy, strict structural &amp; reference validation
/// (max depth 3, cycle/orphan/dangling ChildMapId/cross-book MemoId rejection), cascade deletion,
/// 512x512 compact RLE serialization &amp; legacy Cells compatibility, 4 new marker icons in 3 languages,
/// and cross-book isolation.
/// </summary>
public static class Task18CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task18");
        Directory.CreateDirectory(folder);
        var bookStore = new BookStore(Path.Combine(folder, "Books"));
        var templateStore = new MapTemplateStore(bookStore.MapTemplateRoot);

        // ------------------------------------------------ 1. 4 new marker kinds & 3-language labels
        var newKinds = new[] { MapMarkerKind.Region, MapMarkerKind.Sect, MapMarkerKind.SecretRealm, MapMarkerKind.Ruins };
        check(newKinds.All(k => MapIcons.All.Contains(k)) && MapIcons.BuiltIn.Count == 10,
            "MapIcons exposes Region, Sect, SecretRealm, and Ruins among 10 built-in marker kinds");
        bool threeLangIconsOk = true;
        foreach (string lang in Localization.Languages)
        {
            Localization.Set(lang);
            var labels = newKinds.Select(MapIcons.Label).ToList();
            if (labels.Any(string.IsNullOrWhiteSpace) || labels.Distinct(StringComparer.Ordinal).Count() != 4)
                threeLangIconsOk = false;
        }
        Localization.Set(Localization.DefaultLanguage);
        check(threeLangIconsOk, "all 4 new marker kinds have distinct non-empty zh-CN/ja-JP/en-US labels");

        // ------------------------------------------------ 2. 3-level hierarchy save/load/backup/trash round-trip
        var bookA = new Book { Title = "九州山河志" };
        bookA.Entries.Add(new Entry { Kind = "章节", Title = "第一章 北境初行", Text = "雪原辽阔。" });
        var placeType = new KbType { Name = "地标" };
        var placeCard = new KbCard { TypeId = placeType.Id, Title = "青云山门旧卡" };
        bookA.EnsureKnowledge().Types.Add(placeType);
        bookA.Knowledge!.Cards.Add(placeCard);
        var codexMemo = MemoModel.New(bookA, "青云宗山门志", "坐落北境寒脊之巅的千年宗门。");
        var ruinsMemo = MemoModel.New(bookA, "太古遗迹考", "隐藏在宗门后山秘谷的石碑残阵。");

        var worldMap = bookA.EnsureMap();
        worldMap.Terrain = TerrainPresets.Create(32);
        worldMap.Terrain.Cells[worldMap.Terrain.Index(5, 5)] = worldMap.Terrain.Definitions[0].Id;

        var northMarker = new MapMarker { Name = "北境", Kind = MapMarkerKind.Region, X = 0.45, Y = 0.25, Notes = "极北寒原" };
        var eastMarker = new MapMarker { Name = "东海群岛", Kind = MapMarkerKind.Region, X = 0.80, Y = 0.60, Notes = "东海诸岛" };
        worldMap.Markers.Add(northMarker);
        worldMap.Markers.Add(eastMarker);

        // Depth 2: 北境
        var northSub = worldMap.CreateSubMap(worldMap.Id, northMarker, new NovelMap { Terrain = TerrainPresets.Create(64) });
        var sectMarker = new MapMarker
        {
            Name = "青云宗",
            Kind = MapMarkerKind.Sect,
            X = 0.50,
            Y = 0.42,
            Notes = "北境第一仙宗",
            CardId = placeCard.Id,
            MemoId = codexMemo.Id
        };
        var realmMarker = new MapMarker
        {
            Name = "寒渊秘境",
            Kind = MapMarkerKind.SecretRealm,
            X = 0.72,
            Y = 0.68,
            Notes = "百年一开的冰封秘境"
        };
        northSub.Map.Markers.Add(sectMarker);
        northSub.Map.Markers.Add(realmMarker);

        // Depth 3: 青云宗 & 寒渊秘境
        var sectSub = worldMap.CreateSubMap(northSub.Id, sectMarker, new NovelMap { Terrain = TerrainPresets.Create(32) });
        var hallMarker = new MapMarker { Name = "太古遗迹", Kind = MapMarkerKind.Ruins, X = 0.35, Y = 0.55, MemoId = ruinsMemo.Id };
        sectSub.Map.Markers.Add(hallMarker);
        var realmSub = worldMap.CreateSubMap(northSub.Id, realmMarker, new NovelMap { Terrain = TerrainPresets.Create(32) });

        check(MapRules.ValidationProblem(bookA) == null, "valid 3-level map tree passes MapRules.ValidationProblem");
        var crumbs = worldMap.GetBreadcrumbPath(sectSub.Id);
        check(crumbs.Count == 3 && crumbs[0].Depth == 1 && crumbs[1].Name == "北境" && crumbs[2].Name == "青云宗",
            "GetBreadcrumbPath resolves full 3-level chain World -> Region -> Sect");

        bookStore.Save(bookA);
        var reloadedA = bookStore.Load(new()).Single(b => b.Id == bookA.Id);
        check(reloadedA.SchemaVersion == 6 &&
              reloadedA.Map?.SubMaps?.Count == 3 &&
              reloadedA.Map.FindSubMap(northSub.Id)?.Depth == 2 &&
              reloadedA.Map.FindSubMap(sectSub.Id)?.Depth == 3 &&
              reloadedA.Map.FindSubMap(sectSub.Id)?.Map.FindMarker(hallMarker.Id)?.MemoId == ruinsMemo.Id &&
              reloadedA.Map.FindSubMap(northSub.Id)?.Map.FindMarker(sectMarker.Id)?.CardId == placeCard.Id,
            "3-level hierarchy, ChildMapId, MemoId, and CardId survive save and reload losslessly");

        // CardDeleteBlock works recursively across depth-2/3 sub-maps
        check(MapRules.CardDeleteBlock(reloadedA, reloadedA.Knowledge!.FindCard(placeCard.Id)) != null,
            "CardDeleteBlock blocks deleting a knowledge card linked on a depth-2 sub-map");

        // FindMemoReferences locates depth-2 and depth-3 markers with full breadcrumb paths
        var sectRefs = MapRules.FindMemoReferences(reloadedA, codexMemo.Id);
        var ruinsRefs = MapRules.FindMemoReferences(reloadedA, ruinsMemo.Id);
        check(sectRefs.Count == 1 && sectRefs[0].MapId == northSub.Id && sectRefs[0].LocationPath.Contains("北境 › 青云宗") &&
              ruinsRefs.Count == 1 && ruinsRefs[0].MapId == sectSub.Id && ruinsRefs[0].LocationPath.Contains("青云宗 › 太古遗迹"),
            "FindMemoReferences resolves depth-2 and depth-3 linked markers with breadcrumb location paths");

        // Single-book backup export/restore preserves 3-level hierarchy
        string backupPath = Path.Combine(folder, "bookA-3level.novelsoul.json");
        bookStore.ExportBackup(reloadedA, backupPath);
        var restoredA = BookStore.ReadBackup(backupPath);
        check(restoredA.Map?.SubMaps?.Count == 3 && restoredA.Map.FindSubMap(sectSub.Id) != null,
            "single-book backup export/read preserves the complete 3-level map tree");

        // ------------------------------------------------ 3. Strict validation rejections
        bool depth4Threw = false;
        try { reloadedA.Map!.CreateSubMap(sectSub.Id, reloadedA.Map.FindSubMap(sectSub.Id)!.Map.FindMarker(hallMarker.Id)!); }
        catch (InvalidOperationException) { depth4Threw = true; }
        check(depth4Threw, "CreateSubMap refuses creating a depth-4 child map under a depth-3 marker");

        // 3a. Depth-3 marker carrying ChildMapId
        var badDepth4 = reloadedA.Map!.Clone();
        badDepth4.FindSubMap(sectSub.Id)!.Map.Markers[0].ChildMapId = Guid.NewGuid();
        check(MapRules.StructuralProblem(badDepth4) != null,
            "MapRules rejects a depth-3 marker carrying a ChildMapId");

        // 3b. Parent-child cycle in SubMaps (A -> B -> A)
        var badCycle = new NovelMap();
        Guid cycA = Guid.NewGuid(), cycB = Guid.NewGuid();
        var mA = new MapMarker { Name = "环A", ChildMapId = cycB };
        var mB = new MapMarker { Name = "环B", ChildMapId = cycA };
        badCycle.SubMaps = new List<SubMapEntry>
        {
            new() { Id = cycA, ParentMapId = cycB, ParentMarkerId = mB.Id, Name = "环A", Depth = 2, Map = new NovelMap { Id = cycA, Markers = { mA } } },
            new() { Id = cycB, ParentMapId = cycA, ParentMarkerId = mA.Id, Name = "环B", Depth = 2, Map = new NovelMap { Id = cycB, Markers = { mB } } }
        };
        check(MapRules.StructuralProblem(badCycle) != null,
            "MapRules rejects cyclic parent-child references in SubMaps");

        // 3c. Orphan SubMapEntry (parent marker missing)
        var badOrphan = reloadedA.Map.Clone();
        badOrphan.SubMaps!.Add(new SubMapEntry
        {
            Id = Guid.NewGuid(),
            ParentMapId = badOrphan.Id,
            ParentMarkerId = Guid.NewGuid(),
            Name = "孤儿子图",
            Depth = 2,
            Map = new NovelMap()
        });
        check(MapRules.StructuralProblem(badOrphan) != null,
            "MapRules rejects orphan SubMapEntry without a matching parent marker");

        // 3d. Dangling ChildMapId
        var badDangling = reloadedA.Map.Clone();
        badDangling.Markers.Add(new MapMarker { Name = "悬空点", ChildMapId = Guid.NewGuid() });
        check(MapRules.StructuralProblem(badDangling) != null,
            "MapRules rejects a marker with a dangling ChildMapId");

        // 3e. Nested SubMaps inside child map
        var badNested = reloadedA.Map.Clone();
        badNested.SubMaps![0].Map.SubMaps = new List<SubMapEntry> { new() { Name = "嵌套", Depth = 3, ParentMapId = badNested.SubMaps[0].Id, ParentMarkerId = Guid.NewGuid() } };
        check(MapRules.StructuralProblem(badNested) != null,
            "MapRules rejects nested SubMaps inside a child map");

        // 3f. Cross-book MemoId rejected
        var bookB = new Book { Title = "别册隔离书" };
        var memoB = MemoModel.New(bookB, "别册设定", "仅属于乙书。");
        bookStore.Save(bookB);

        var crossBookTest = bookStore.Load(new()).Single(b => b.Id == bookA.Id);
        crossBookTest.Map!.Markers[0].MemoId = memoB.Id;
        bool crossMemoRejected = false;
        try { bookStore.Save(crossBookTest); }
        catch (InvalidDataException) { crossMemoRejected = true; }
        check(crossMemoRejected, "BookStore.Save rejects cross-book MemoId on a map marker");

        // ------------------------------------------------ 4. Cascade deletion & Memo purge cleanup
        var cascadeMap = reloadedA.Map.Clone();
        int removedCount = cascadeMap.RemoveMarkerCascade(cascadeMap.Id, northMarker.Id);
        check(removedCount == 3 &&
              cascadeMap.FindMarker(northMarker.Id) == null &&
              cascadeMap.SubMaps == null &&
              MapRules.StructuralProblem(cascadeMap) == null,
            "RemoveMarkerCascade on depth-1 marker removes depth-2 and all depth-3 descendants with zero orphans");

        // MemoModel.Purge clears MemoId across all hierarchy levels
        var purgeBook = bookStore.Load(new()).Single(b => b.Id == bookA.Id);
        MemoModel.Remove(purgeBook, ruinsMemo.Id);
        MemoModel.Purge(purgeBook, ruinsMemo.Id);
        check(purgeBook.Map!.FindSubMap(sectSub.Id)!.Map.FindMarker(hallMarker.Id)!.MemoId == null &&
              MapRules.ValidationProblem(purgeBook) == null,
            "MemoModel.Purge clears dangling MemoId references across depth-3 sub-maps");

        // ------------------------------------------------ 5. 512x512 large map & compact RLE serialization
        var bigBook = new Book { Title = "五一二大世界" };
        var bigTerrain = TerrainPresets.Create(512, 512);
        var grassId = bigTerrain.Definitions[0].Id;
        var waterId = bigTerrain.Definitions[1].Id;
        var roadId = bigTerrain.Definitions[3].Id;
        for (int y = 0; y < 512; y++)
        for (int x = 0; x < 512; x++)
        {
            if (x < 100 || y > 420) bigTerrain.Cells[y * 512 + x] = waterId;
            else if (x == 256 || y == 256) bigTerrain.Cells[y * 512 + x] = roadId;
            else bigTerrain.Cells[y * 512 + x] = grassId;
        }
        bigTerrain.Cells[0] = null;
        bigTerrain.Cells[512 * 512 - 1] = roadId;
        bigBook.EnsureMap().Terrain = bigTerrain;
        check(TerrainRules.Problem(bigTerrain) == null, "512x512 terrain (262144 cells) passes TerrainRules.Problem");

        bookStore.Save(bigBook);
        string bigJsonPath = bookStore.PathFor(bigBook);
        long bigFileBytes = new FileInfo(bigJsonPath).Length;
        string bigJsonText = File.ReadAllText(bigJsonPath);
        check(bigJsonText.Contains("\"PackedCells\"", StringComparison.Ordinal) &&
              !bigJsonText.Contains("\"Cells\"", StringComparison.Ordinal) &&
              bigFileBytes < 100 * 1024,
            $"512x512 map serializes compactly via PackedCells ({bigFileBytes} bytes < 100 KB)");

        var reloadedBig = bookStore.Load(new()).Single(b => b.Id == bigBook.Id);
        var rt = reloadedBig.Map!.Terrain!;
        bool exactMatch = rt.Width == 512 && rt.Height == 512 && rt.Cells.Length == 262144 &&
                          rt.Cells[0] == null && rt.Cells[512 * 512 - 1] == roadId &&
                          rt.CellAt(50, 50) == waterId && rt.CellAt(256, 120) == roadId &&
                          rt.CellAt(300, 300) == grassId;
        for (int i = 0; i < 262144 && exactMatch; i++)
        {
            if (rt.Cells[i] != bigTerrain.Cells[i]) exactMatch = false;
        }
        check(exactMatch, "512x512 PackedCells round-trip restores all 262144 cells bit-for-bit losslessly");

        // Legacy raw Cells JSON still deserializes cleanly
        var legacyLayer = TerrainPresets.Create(16);
        foreach (var d in legacyLayer.Definitions) d.AssetKey = null;
        legacyLayer.Cells[17] = legacyLayer.Definitions[1].Id;
        string legacyJson = JsonSerializer.Serialize(legacyLayer);
        check(legacyJson.Contains("\"Cells\"", StringComparison.Ordinal) &&
              !legacyJson.Contains("\"PackedCells\"", StringComparison.Ordinal),
            "legacy v4-style small terrain without AssetKey preserves raw Cells JSON compatibility");
        var deserializedLegacy = JsonSerializer.Deserialize<TerrainLayer>(legacyJson)!;
        check(deserializedLegacy.CellAt(1, 1) == legacyLayer.Definitions[1].Id,
            "legacy raw Cells JSON deserializes cleanly");

        // Corrupt PackedCells rejected
        bool corruptPackedRejected = false;
        try
        {
            string badPackedJson = """{"Width":16,"Height":16,"Definitions":[],"PackedCells":"rle1:99*10"}""";
            _ = JsonSerializer.Deserialize<TerrainLayer>(badPackedJson);
        }
        catch (JsonException) { corruptPackedRejected = true; }
        check(corruptPackedRejected, "corrupt PackedCells payload is rejected with JsonException");

        // 512x512 template export/import & stripping ChildMapId/MemoId
        var tplSource = reloadedA.Map.FindSubMap(northSub.Id)!.Map.Clone();
        tplSource.Terrain = bigTerrain.Clone();
        var bigTpl = MapTemplate.FromMap(tplSource, "512大地图模板", "测试", "大地图紧凑模板");
        check(bigTpl.Markers.All(m => m.CardId == null && m.MemoId == null && m.ChildMapId == null) &&
              MapTemplateRules.Validate(bigTpl) == null,
            "MapTemplate.FromMap strips CardId, MemoId, and ChildMapId");
        string bigTplPath = Path.Combine(folder, "big512" + MapTemplate.FileExtension);
        MapTemplateStore.ExportTemplate(bigTpl, bigTplPath);
        var importedBigTpl = templateStore.ImportFromFile(bigTplPath, saveToLibrary: false);
        check(importedBigTpl.Terrain?.Width == 512 && importedBigTpl.Terrain.Height == 512,
            "512x512 map template exports under 2MB limit and re-imports cleanly");

        // Tampered MemoId or ChildMapId in external template rejected
        var tamperedNode = JsonNode.Parse(File.ReadAllText(bigTplPath))!.AsObject();
        tamperedNode["Markers"]![0]!.AsObject()["MemoId"] = Guid.NewGuid().ToString();
        string badMemoTplPath = Path.Combine(folder, "bad-memo-tpl" + MapTemplate.FileExtension);
        File.WriteAllText(badMemoTplPath, tamperedNode.ToJsonString());
        bool memoTplRejected = false;
        try { templateStore.ImportFromFile(badMemoTplPath); } catch (InvalidDataException) { memoTplRejected = true; }
        check(memoTplRejected, "MapTemplateStore rejects external template carrying MemoId");

        // ------------------------------------------------ 6. Cross-book isolation
        var freshBooks = bookStore.Load(new());
        var finalA = freshBooks.Single(b => b.Id == bookA.Id);
        var finalB = freshBooks.Single(b => b.Id == bookB.Id);
        check(finalA.Map?.SubMaps?.Count == 3 && finalB.Map == null,
            "3-level maps and codex links remain strictly isolated between books");
    }
}
