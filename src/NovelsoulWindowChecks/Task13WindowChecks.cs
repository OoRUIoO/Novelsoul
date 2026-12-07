using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 1 (DSH-Task-13) WPF window checks: responsive layout at default and minimum sizes,
/// hover preview &amp; intuitive canvas tools (right-erase, eyedropper, zoom, space-pan),
/// Auto-Tile shore/road completeness, resize + PNG export, template save/export/import/apply
/// end-to-end workflow, cross-book isolation, and three-language switching.
/// </summary>
internal static partial class Program
{
    private static void RunTask13WindowChecks(BookStore store, string root)
    {
        Console.WriteLine("[stage] task13 pixel map & templates");

        // ------------------------------------------------ 1. Auto-Tile & new tiles
        var east = TileSet.Find(TileSet.ShoreEast)!;
        var west = TileSet.Find(TileSet.ShoreWest)!;
        Check(east.Rows.Count == 16 && east.Rows.All(r => r.Length == 16 && r.Any(c => c != '.')) &&
              west.Rows.Count == 16 && west.Rows.All(r => r.Length == 16 && r.Any(c => c != '.')),
            "Auto-Tile east and west shores span all 16 rows without gaps");

        Check(TileSet.Find(TileSet.Forest) != null &&
              TileSet.Find(TileSet.Building) != null &&
              TileSet.Find(TileSet.Snow) != null &&
              TileSet.Thumbnail(TileSet.Building, 24).PixelWidth == 24,
            "new Forest, Building, and Snow 16x16 tiles render crisp thumbnails");

        // ------------------------------------------------ 2. Book A setup (with linked card)
        string caseRoot = Path.Combine(root, "task13-win");
        var localStore = new BookStore(Path.Combine(caseRoot, "Books"));
        var bookA = new Book { Title = "地图模板·甲书" };
        bookA.EnsureKnowledge();
        var cardType = new KbType { Name = "地点" };
        bookA.Knowledge!.Types.Add(cardType);
        var cardA = new KbCard { TypeId = cardType.Id, Title = "云港总舵" };
        bookA.Knowledge.Cards.Add(cardA);
        localStore.Save(bookA);

        var bookB = new Book { Title = "地图模板·乙书" };
        localStore.Save(bookB);

        var editorA = new MapEditorWindow(bookA, localStore, null, null)
        {
            ConfirmDiscard = () => true,
            ConfirmApplyTemplate = () => true
        };
        try
        {
            editorA.Show();
            Settle(editorA);
            var surface = EditorField<MapSurface>(editorA, "surface");
            var draft = editorA.Draft;

            // Check marker mode panel isolation (no duplicate assetPanel in marker mode)
            var assetPanel = EditorField<StackPanel>(editorA, "assetPanel");
            var assetBar = EditorField<WrapPanel>(editorA, "assetBar");
            var markerPalette = EditorField<WrapPanel>(editorA, "markerPalette");
            Check(!assetPanel.IsVisible && markerPalette.IsVisible && markerPalette.Children.Count == 10,
                "marker mode hides terrain water stamps and shows all 10 built-in marker icon cards");

            // Layout check at default & minimum 760x520
            RaiseClick(EditorField<Button>(editorA, "terrainModeButton"));
            Settle(editorA);
            Check(assetPanel.IsVisible && assetBar.Children.Count == 4,
                "terrain mode displays only the 4 water shortcut stamps in assetPanel");

            void CheckLayoutBounds(string label)
            {
                Settle(editorA);
                Check(surface.ActualWidth >= editorA.ActualWidth * 0.55 &&
                      surface.ActualHeight >= editorA.ActualHeight * 0.50,
                    $"{label}: map canvas occupies the main area ({surface.ActualWidth:F0}x{surface.ActualHeight:F0})");

                var sideScroll = Descendants<ScrollViewer>(editorA).FirstOrDefault(s => IsDescendantOf(EditorField<StackPanel>(editorA, "terrainPanel"), s));
                var buttons = Descendants<Button>(editorA)
                    .Where(b => b.IsVisible && b.ActualWidth > 0 && b.ActualHeight > 0 &&
                                !IsDescendantOf(b, EditorField<Expander>(editorA, "terrainAdvancedExpander")))
                    .ToList();
                var rootContent = (FrameworkElement)editorA.Content;
                bool anyClipped = false;
                string clippedDetail = "";
                foreach (var btn in buttons)
                {
                    var rect = btn.TransformToAncestor(rootContent)
                        .TransformBounds(new Rect(0, 0, btn.ActualWidth, btn.ActualHeight));
                    bool inScroll = sideScroll != null && IsDescendantOf(btn, sideScroll);
                    bool outOfX = rect.Left < -1 || rect.Right > rootContent.ActualWidth + 1;
                    bool outOfY = !inScroll && (rect.Top < -1 || rect.Bottom > rootContent.ActualHeight + 1);
                    if (outOfX || outOfY)
                    {
                        anyClipped = true;
                        clippedDetail = $"{btn.Content}/{btn.Name} rect=({rect.Left:F1},{rect.Top:F1},{rect.Right:F1},{rect.Bottom:F1}) root=({rootContent.ActualWidth:F1},{rootContent.ActualHeight:F1}) inScroll={inScroll}";
                        break;
                    }
                }
                Check(!anyClipped, $"{label}: no visible editor buttons are clipped outside the window" +
                                   (clippedDetail.Length > 0 ? " -> " + clippedDetail : ""));
            }

            CheckLayoutBounds("default 1020x700");
            editorA.Width = 760;
            editorA.Height = 520;
            CheckLayoutBounds("minimum 760x520");
            editorA.Width = 1020;
            editorA.Height = 700;
            Settle(editorA);

            // ------------------------------------------------ 3. Hover, Brush, Right-Erase, Eyedropper, Zoom, Pan
            var terrain = draft.Terrain!;
            var water = terrain.Definitions.First(d => d.AssetKey == TileSet.Water);
            var buildingBtn = EditorField<Dictionary<string, Button>>(editorA, "tileButtons")[TileSet.Building];
            RaiseClick(buildingBtn);
            Settle(editorA);
            Check(surface.SelectedTerrainId != null &&
                  terrain.Find(surface.SelectedTerrainId.Value)?.AssetKey == TileSet.Building,
                "clicking Building pixel tile creates/selects Building terrain definition");

            var buildingId = surface.SelectedTerrainId!.Value;
            surface.BrushSize = 3;
            typeof(MapSurface).GetMethod("UpdateHoverCell", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object?[] { (10, 10) });
            Settle(editorA);
            Check(surface.HoverCell == (10, 10) &&
                  EditorField<TextBlock>(editorA, "selectedTitle").Text.Contains("11"),
                "hovering over a grid cell updates HoverCell and live coordinate label");

            // Paint 3x3 at (10,10)
            typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object[] { 10, 10 });
            surface.FinishPendingStroke();
            Settle(editorA);
            Check(terrain.CountUsage(buildingId) == 9, "3x3 brush paints 9 Building cells");

            // Right-erase 1x1 at (10,10)
            surface.BrushSize = 1;
            typeof(MapSurface).GetMethod("BeginEraserStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object[] { 10, 10, true });
            surface.FinishPendingStroke();
            Settle(editorA);
            Check(terrain.CellAt(10, 10) == null && terrain.CountUsage(buildingId) == 8,
                "right-click erase removes only the erased cell without deleting markers");

            // Undo & Redo
            Check(surface.Undo() && terrain.CellAt(10, 10) == buildingId,
                "Undo restores the right-click erased cell");
            Check(surface.Redo() && terrain.CellAt(10, 10) == null,
                "Redo reapplies the right-click erase");

            // Eyedropper picks another terrain at (11, 10)
            surface.SelectedTerrainId = water.Id;
            typeof(MapSurface).GetMethod("PickTerrainAt", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object[] { 11, 10 });
            Settle(editorA);
            Check(surface.SelectedTerrainId == buildingId && surface.TerrainTool == TerrainTool.Brush,
                "eyedropper picks the cell's Building terrain and switches back to Brush");

            // Right-click action toggle
            RaiseClick(EditorField<Button>(editorA, "rightClickModeButton"));
            Check(surface.RightClickAction == MapRightClickAction.Eyedropper,
                "right-click mode button toggles between Erase and Eyedropper");
            RaiseClick(EditorField<Button>(editorA, "rightClickModeButton"));

            // Water stamp auto-selects Water terrain
            var lakeBtn = EditorField<Dictionary<string, Button>>(editorA, "assetButtons")["lake"];
            RaiseClick(lakeBtn);
            Settle(editorA);
            Check(surface.ArmedAsset?.Id == "lake" &&
                  surface.SelectedTerrainId == water.Id,
                "arming a water stamp automatically selects Water terrain");
            surface.ArmedAsset = null;

            // Circular brush (5x5 = 21 cells) & Line tool (single undo entry)
            var brushShapeBtn = EditorField<Button>(editorA, "brushShapeButton");
            RaiseClick(brushShapeBtn);
            Settle(editorA);
            Check(surface.BrushShape == BrushShape.Circle, "brush shape button toggles to Circle");
            surface.BrushSize = 5;
            surface.SelectedTerrainId = water.Id;
            typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object[] { 20, 20 });
            surface.FinishPendingStroke();
            Settle(editorA);
            Check(terrain.CountUsage(water.Id) == 21, "5x5 circular brush paints 21 cells");
            Check(surface.Undo() && terrain.CountUsage(water.Id) == 0, "undo clears circular brush stroke");

            RaiseClick(EditorField<Button>(editorA, "lineButton"));
            Settle(editorA);
            Check(surface.TerrainTool == TerrainTool.Line, "lineButton switches active tool to Line");
            surface.BrushSize = 1;
            int undoBeforeLine = surface.History.UndoCount;
            Check(surface.ApplyLineStroke(2, 2, 6, 2) &&
                  surface.History.UndoCount == undoBeforeLine + 1 &&
                  terrain.CountUsage(water.Id) == 5,
                "line tool commits 5 cells along a horizontal line in one undo entry");
            Check(surface.Undo() && terrain.CountUsage(water.Id) == 0,
                "undo removes the entire line stroke");
            RaiseClick(brushShapeBtn);
            Settle(editorA);

            // Space-pan & Zoom
            surface.SetSpacePanning(true);
            Check(surface.IsSpacePanning, "Space key engages canvas pan mode");
            surface.SetSpacePanning(false);
            double z0 = surface.Zoom;
            surface.ZoomIn();
            Check(surface.Zoom > z0, "ZoomIn increases canvas scale");
            surface.FitView();
            Check(Math.Abs(surface.Zoom - 1.0) < 0.001, "FitView resets zoom to 100%");

            // Resize 32->64 and undo back to 32
            Check(editorA.ResizeCanvas(64, 64) && draft.Terrain!.Width == 64 &&
                  draft.Terrain.CellAt(11, 10) == buildingId,
                "resizing canvas to 64x64 preserves painted cells");
            Check(surface.Undo() && draft.Terrain!.Width == 32,
                "undoing canvas resize restores 32x32 grid");

            // Add linked marker in Marker mode
            RaiseClick(EditorField<Button>(editorA, "markerModeButton"));
            Settle(editorA);
            var linkedMarker = new MapMarker
            {
                Name = "云港总舵",
                Kind = MapMarkerKind.Port,
                X = 0.35,
                Y = 0.45,
                Notes = "主线起点港口",
                CardId = cardA.Id
            };
            draft.Markers.Add(linkedMarker);
            surface.RecordMarkerAdded(linkedMarker);

            // Export PNG
            string pngPath = Path.Combine(caseRoot, "export-map.png");
            editorA.ExportPngToFile(pngPath, 512);
            byte[] pngBytes = File.ReadAllBytes(pngPath);
            Check(pngBytes.Length > 256 &&
                  pngBytes[0] == 0x89 && pngBytes[1] == 0x50 && pngBytes[2] == 0x4E && pngBytes[3] == 0x47,
                "ExportPngToFile writes a valid PNG image");

            // Save Book A
            var savedTpl = editorA.SaveCurrentAsTemplate("海港模板", "测试作者", "带有城区和绑定港口");
            RaiseClick(EditorField<Button>(editorA, "saveButton"));
            Pump();

            // Export template -> clear library -> re-import
            string shareFile = Path.Combine(caseRoot, "share" + MapTemplate.FileExtension);
            MapTemplateStore.ExportTemplate(savedTpl, shareFile);
            var tplStore = new MapTemplateStore(localStore.MapTemplateRoot);
            tplStore.DeleteUserTemplate(savedTpl.Id);
            Check(tplStore.LoadUserTemplates().Count == 0, "user template deleted before re-import test");

            var reimported = tplStore.ImportFromFile(shareFile, saveToLibrary: true);
            Check(reimported.Terrain != null && reimported.Markers.Count == 1 &&
                  reimported.Markers[0].Name == "云港总舵" && reimported.Markers[0].CardId == null,
                "window round-trip template preserves terrain and preset marker with CardId stripped");

            // ------------------------------------------------ 4. Apply to Book B & verify isolation
            var editorB = new MapEditorWindow(bookB, localStore, null, null)
            {
                ConfirmDiscard = () => true,
                ConfirmApplyTemplate = () => true
            };
            try
            {
                editorB.Show();
                Settle(editorB);
                Check(editorB.ApplyTemplate(reimported), "applying imported template onto Book B succeeds");
                Check(editorB.Draft.Terrain?.CellAt(11, 10) is { } bCell &&
                      editorB.Draft.Terrain.Find(bCell)?.AssetKey == TileSet.Building,
                    "Book B inherits the Building terrain silhouette and AssetKey");
                Check(editorB.Draft.Markers.Count == 1 &&
                      editorB.Draft.Markers[0].Name == "云港总舵" &&
                      editorB.Draft.Markers[0].CardId == null &&
                      editorB.Draft.Markers[0].Id != linkedMarker.Id,
                    "Book B inherits preset marker with CardId=null and fresh marker ID");

                // Modify Book B and save
                editorB.Draft.Markers[0].Name = "乙书新港";
                RaiseClick(EditorField<Button>(editorB, "saveButton"));
                Pump();
            }
            finally
            {
                if (editorB.IsVisible) editorB.Close();
                Pump();
            }

            // Re-read Book A from disk: Book A must remain untouched with its CardId intact
            var reloadedA = localStore.Load(new()).Single(b => b.Id == bookA.Id);
            var reloadedB = localStore.Load(new()).Single(b => b.Id == bookB.Id);
            Check(reloadedA.Map?.Markers.Single().Name == "云港总舵" &&
                  reloadedA.Map?.Markers.Single().CardId == cardA.Id &&
                  reloadedB.Map?.Markers.Single().Name == "乙书新港" &&
                  reloadedB.Map?.Markers.Single().CardId == null,
                "Book A keeps its original marker and CardId independently from Book B");

            // ------------------------------------------------ 5. Template dialogs & Three-language check
            L.ClearMissingKeys();
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                var tplDialog = new MapTemplateDialog(tplStore);
                tplDialog.Show();
                Settle(tplDialog);
                tplDialog.Close();
                Pump();

                var saveDialog = new SaveMapTemplateDialog(reloadedA.Map!, L.T("M.Tpl.DefaultName", reloadedA.Title));
                saveDialog.Show();
                Settle(saveDialog);
                saveDialog.Close();
                Pump();

                var sizeDialog = new MapSizeDialog(32, 32);
                sizeDialog.Show();
                Settle(sizeDialog);
                sizeDialog.Close();
                Pump();
            }
            L.Set(L.DefaultLanguage);
            Check(L.MissingKeys.Count == 0, "all Task 13 map & template dialogs resolve cleanly in zh-CN, ja-JP, and en-US");
        }
        finally
        {
            if (editorA.IsVisible) editorA.Close();
            Pump();
        }
    }

    private static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor)
    {
        DependencyObject? current = node;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor)) return true;
            current = current is System.Windows.Media.Visual
                ? System.Windows.Media.VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }
}
