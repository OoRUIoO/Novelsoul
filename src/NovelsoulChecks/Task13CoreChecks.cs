using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 1 (DSH-Task-13) core checks: terrain resize & snapshot undo, built-in templates,
/// template creation/instantiation isolation (stripping CardId and regenerating IDs),
/// `.novelsoul-map.json` export/import round-trip, strict security validation, and localization catalog.
/// </summary>
public static class Task13CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task13");
        Directory.CreateDirectory(folder);
        var bookStore = new BookStore(Path.Combine(folder, "Books"));
        var templateStore = new MapTemplateStore(bookStore.MapTemplateRoot);

        check(bookStore.MapTemplateRoot.EndsWith("MapTemplates", StringComparison.Ordinal) &&
              Path.GetDirectoryName(bookStore.MapTemplateRoot) == Path.GetDirectoryName(bookStore.Root),
            "BookStore places MapTemplateRoot alongside Books without touching Books");

        // ------------------------------------------------ 1. Built-in templates
        var builtIns = BuiltInMapTemplates.All();
        check(builtIns.Count == 9, $"built-in starter map templates include 9 templates (got {builtIns.Count})");
        check(builtIns.Any(t => t.Terrain?.Width == 32) && builtIns.Any(t => t.Terrain?.Width == 48),
            "built-in starter templates include both 32x32 and 48x48 worlds");
        foreach (var tpl in builtIns)
        {
            check(MapTemplateRules.Validate(tpl) == null, $"built-in template '{tpl.Name}' passes validation");
            check(tpl.Terrain is { IsEmpty: false } && tpl.Markers.Count >= 3 &&
                  tpl.Markers.All(m => m.CardId == null),
                $"built-in template '{tpl.Name}' has painted terrain, preset markers, and zero CardIds");
        }

        // ------------------------------------------------ 1b. Brush shapes (Square / Circle, 3/5/7)
        var brushLayer = TerrainPresets.Create(32);
        check(TerrainPainter.Brush(brushLayer, 15, 15, 3, BrushShape.Circle).Count() == 5 &&
              TerrainPainter.Brush(brushLayer, 15, 15, 5, BrushShape.Circle).Count() == 21 &&
              TerrainPainter.Brush(brushLayer, 15, 15, 7, BrushShape.Circle).Count() == 37 &&
              TerrainPainter.Brush(brushLayer, 15, 15, 7, BrushShape.Square).Count() == 49,
            "TerrainPainter supports 3x3/5x5/7x7 circular (5/21/37 cells) and square (49 cells) brushes");

        // ------------------------------------------------ 2. Resize & snapshot undo
        var layer = TerrainPresets.Create(32);
        var grass = layer.Definitions.First(d => d.AssetKey == "grass");
        var water = layer.Definitions.First(d => d.AssetKey == "water");
        layer.Cells[layer.Index(2, 3)] = water.Id;
        layer.Cells[layer.Index(30, 30)] = grass.Id;

        var grown = layer.Resize(64, 64);
        check(grown.Width == 64 && grown.Height == 64 &&
              grown.CellAt(2, 3) == water.Id && grown.CellAt(30, 30) == grass.Id &&
              grown.CellAt(50, 50) == null && grown.Definitions.Count == 6,
            "resizing 32x32 -> 64x64 preserves top-left cells and definitions");

        var shrunk = grown.Resize(16, 16);
        check(shrunk.Width == 16 && shrunk.Height == 16 && shrunk.CellAt(2, 3) == water.Id &&
              TerrainRules.Problem(shrunk) == null,
            "resizing 64x64 -> 16x16 clips cleanly and remains structurally valid");

        bool invalidResizeRejected = false;
        try { layer.Resize(10, 32); } catch (ArgumentOutOfRangeException) { invalidResizeRejected = true; }
        check(invalidResizeRejected, "resizing below MinSize throws ArgumentOutOfRangeException");

        var mapBefore = new NovelMap { Terrain = layer.Clone(), Markers = { new MapMarker { Name = "北哨", X = 0.2, Y = 0.3 } } };
        var mapDraft = mapBefore.Clone();
        mapDraft.Terrain = grown;
        mapDraft.Markers.Add(new MapMarker { Name = "新港", X = 0.8, Y = 0.8 });
        var history = new TerrainHistory();
        history.CommitMapSnapshot(mapBefore, mapDraft);
        check(history.Undo(mapDraft) && history.LastChangeWasSnapshot &&
              mapDraft.Terrain!.Width == 32 && mapDraft.Markers.Count == 1,
            "MapSnapshotChange undo restores both terrain dimensions and markers");
        check(history.Redo(mapDraft) && history.LastChangeWasSnapshot &&
              mapDraft.Terrain!.Width == 64 && mapDraft.Markers.Count == 2,
            "MapSnapshotChange redo reapplies both terrain dimensions and markers");

        // ------------------------------------------------ 3. Book -> Template -> New Book isolation
        var cardId = Guid.NewGuid();
        var bookA = new Book { Title = "原书·山海志" };
        bookA.EnsureKnowledge();
        var mapA = bookA.EnsureMap();
        var terrainA = TerrainPresets.Create(32);
        var waterA = terrainA.Definitions.First(d => d.AssetKey == "water");
        var forestA = terrainA.Definitions.First(d => d.AssetKey == "forest");
        terrainA.Cells[terrainA.Index(4, 5)] = waterA.Id;
        terrainA.Cells[terrainA.Index(6, 7)] = forestA.Id;
        mapA.Terrain = terrainA;
        var markerA1 = new MapMarker
        {
            Name = "望海亭",
            Kind = MapMarkerKind.Port,
            X = 0.25,
            Y = 0.40,
            Notes = "原书绑定资料卡的港口",
            CardId = cardId
        };
        var markerA2 = new MapMarker
        {
            Name = "灵木林",
            Kind = MapMarkerKind.Forest,
            X = 0.65,
            Y = 0.72,
            Notes = "无关联地点",
            CardId = null
        };
        mapA.Markers.Add(markerA1);
        mapA.Markers.Add(markerA2);

        var tplFromA = MapTemplate.FromMap(mapA, "山海起手图", "测试作者", "含海岸和林地");
        check(MapTemplateRules.Validate(tplFromA) == null, "template created from map A passes validation");
        check(tplFromA.Markers.Count == 2 && tplFromA.Markers.All(m => m.CardId == null) &&
              tplFromA.Markers.All(m => m.Id != markerA1.Id && m.Id != markerA2.Id),
            "MapTemplate.FromMap strips all CardIds and regenerates marker IDs");
        check(mapA.Markers[0].CardId == cardId, "creating template does not strip CardId from original book A");

        var savedTpl = templateStore.SaveUserTemplate(tplFromA);
        string sharePath = Path.Combine(folder, "shared-map" + MapTemplate.FileExtension);
        MapTemplateStore.ExportTemplate(savedTpl, sharePath);
        check(File.Exists(sharePath), "template exports to .novelsoul-map.json");

        // Clear local library and re-import from exported file
        templateStore.DeleteUserTemplate(savedTpl.Id);
        check(templateStore.LoadUserTemplates().Count == 0, "local user template library cleared");
        var importedTpl = templateStore.ImportFromFile(sharePath, saveToLibrary: true);
        check(importedTpl.Name == "山海起手图" && importedTpl.Author == "测试作者" &&
              importedTpl.Description == "含海岸和林地" &&
              importedTpl.Terrain?.Width == 32 &&
              importedTpl.Markers.Count == 2 && importedTpl.Markers.All(m => m.CardId == null),
            "re-importing .novelsoul-map.json after clearing library restores terrain and preset markers cleanly");

        // Instantiate into Book B and mutate Book B
        var bookB = new Book { Title = "新书·云洲记" };
        bookB.Map = importedTpl.Instantiate();
        check(bookB.Map.Id != mapA.Id &&
              bookB.Map.Markers.All(m => m.CardId == null && m.Id != markerA1.Id && m.Id != importedTpl.Markers[0].Id),
            "instantiating template into book B creates independent IDs and zero CardIds");

        var bWaterDefId = bookB.Map.Terrain!.CellAt(4, 5);
        var bForestDefId = bookB.Map.Terrain!.CellAt(6, 7);
        check(bWaterDefId != null && bWaterDefId != waterA.Id &&
              bookB.Map.Terrain.Find(bWaterDefId.Value)?.AssetKey == "water" &&
              bForestDefId != null && bookB.Map.Terrain.Find(bForestDefId.Value)?.AssetKey == "forest",
            "instantiated book B preserves terrain silhouette and AssetKeys with independent definition IDs");

        bookB.Map.Markers[0].Name = "云洲新港";
        bookB.Map.Terrain.Cells[0] = bWaterDefId;
        check(mapA.Markers[0].Name == "望海亭" && mapA.Markers[0].CardId == cardId &&
              importedTpl.Markers[0].Name == "望海亭" && importedTpl.Terrain!.CellAt(0, 0) == null,
            "mutating instantiated book B never contaminates book A or the stored template");

        // ------------------------------------------------ 4. Strict validation / rejection cases
        void ExpectRejected(string label, Action act)
        {
            bool rejected = false;
            string message = "";
            try { act(); }
            catch (InvalidDataException ex) { rejected = true; message = ex.Message; }
            check(rejected && !string.IsNullOrWhiteSpace(message), $"rejects invalid template ({label}): {message}");
        }

        // 4a. External CardId present in JSON
        string withCardJson = File.ReadAllText(sharePath);
        var node = JsonNode.Parse(withCardJson)!.AsObject();
        node["Markers"]![0]!.AsObject()["CardId"] = Guid.NewGuid().ToString();
        string cardPath = Path.Combine(folder, "bad-card" + MapTemplate.FileExtension);
        File.WriteAllText(cardPath, node.ToJsonString());
        ExpectRejected("external CardId", () => templateStore.ImportFromFile(cardPath));

        // 4b. Coordinate out of range
        var badCoord = importedTpl.Clone();
        badCoord.Markers[0].X = 1.5;
        string coordPath = Path.Combine(folder, "bad-coord" + MapTemplate.FileExtension);
        File.WriteAllText(coordPath, JsonSerializer.Serialize(badCoord));
        ExpectRejected("coordinate > 1", () => templateStore.ImportFromFile(coordPath));

        var badNaN = JsonNode.Parse(withCardJson)!.AsObject();
        badNaN["Markers"]![0]!.AsObject()["Y"] = -0.1;
        string negPath = Path.Combine(folder, "bad-neg" + MapTemplate.FileExtension);
        File.WriteAllText(negPath, badNaN.ToJsonString());
        ExpectRejected("coordinate < 0", () => templateStore.ImportFromFile(negPath));

        // 4c. Dimension out of bounds (width = 10, width = 600)
        var badWidthSmall = importedTpl.Clone();
        badWidthSmall.Terrain = new TerrainLayer { Width = 10, Height = 32, Cells = new Guid?[10 * 32] };
        string smallPath = Path.Combine(folder, "bad-small" + MapTemplate.FileExtension);
        File.WriteAllText(smallPath, JsonSerializer.Serialize(badWidthSmall));
        ExpectRejected("width < 16", () => templateStore.ImportFromFile(smallPath));

        var badWidthLarge = importedTpl.Clone();
        badWidthLarge.Terrain = new TerrainLayer { Width = 600, Height = 32, Cells = new Guid?[600 * 32] };
        string largeDimPath = Path.Combine(folder, "bad-large-dim" + MapTemplate.FileExtension);
        File.WriteAllText(largeDimPath, JsonSerializer.Serialize(badWidthLarge));
        ExpectRejected("width > 512", () => templateStore.ImportFromFile(largeDimPath));

        // 4d. Invalid hex colour
        var badColor = importedTpl.Clone();
        badColor.Terrain!.Definitions[0].Color = "#XYZ";
        string colorPath = Path.Combine(folder, "bad-color" + MapTemplate.FileExtension);
        File.WriteAllText(colorPath, JsonSerializer.Serialize(badColor));
        ExpectRejected("invalid #RRGGBB", () => templateStore.ImportFromFile(colorPath));

        // 4e. Empty template name & empty payload
        var badName = importedTpl.Clone();
        badName.Name = "   ";
        string namePath = Path.Combine(folder, "bad-name" + MapTemplate.FileExtension);
        File.WriteAllText(namePath, JsonSerializer.Serialize(badName));
        ExpectRejected("blank name", () => templateStore.ImportFromFile(namePath));

        var emptyTpl = new MapTemplate { Name = "空模板", Terrain = null, Markers = new() };
        string emptyPath = Path.Combine(folder, "bad-empty" + MapTemplate.FileExtension);
        File.WriteAllText(emptyPath, JsonSerializer.Serialize(emptyTpl));
        ExpectRejected("empty terrain and markers", () => templateStore.ImportFromFile(emptyPath));

        // 4f. Malformed JSON
        string corruptPath = Path.Combine(folder, "corrupt" + MapTemplate.FileExtension);
        File.WriteAllText(corruptPath, "{ not valid json !!!");
        ExpectRejected("malformed JSON", () => templateStore.ImportFromFile(corruptPath));

        // 4g. Oversized file (> 2 MB)
        string hugePath = Path.Combine(folder, "huge" + MapTemplate.FileExtension);
        File.WriteAllText(hugePath, new string(' ', (int)MapTemplate.MaxFileBytes + 64));
        ExpectRejected("file > 2MB", () => templateStore.ImportFromFile(hugePath));

        // Ensure failed imports did not pollute user template library
        check(templateStore.LoadUserTemplates().Count == 1,
            "failed imports leave user template library clean");

        // ------------------------------------------------ 5. Full Localization Catalog Audit
        var catalog = Localization.Catalog;
        var placeholderRx = new Regex(@"\{\d+\}");
        bool uniqueKeys = catalog.Select(item => item.Key).Distinct(StringComparer.Ordinal).Count() == catalog.Count;
        bool allNonEmpty = catalog.All(item => !string.IsNullOrWhiteSpace(item.Zh) &&
                                               !string.IsNullOrWhiteSpace(item.Ja) &&
                                               !string.IsNullOrWhiteSpace(item.En));
        bool placeholdersMatch = catalog.All(item =>
        {
            var zh = placeholderRx.Matches(item.Zh).Select(m => m.Value).OrderBy(v => v).ToArray();
            var ja = placeholderRx.Matches(item.Ja).Select(m => m.Value).OrderBy(v => v).ToArray();
            var en = placeholderRx.Matches(item.En).Select(m => m.Value).OrderBy(v => v).ToArray();
            return zh.SequenceEqual(ja) && zh.SequenceEqual(en);
        });
        check(uniqueKeys && allNonEmpty && placeholdersMatch,
            "all localization catalog keys are unique, translated into zh/ja/en, and preserve placeholders");
    }
}
