using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Phase 6 (DSH-Task-18) WPF window checks: 4 new 16x16 marker icons, 3-level drill-down (blank &amp;
/// template paths), breadcrumb navigation, per-level undo stacks, level-3 drill-down block, cascade
/// deletion, bidirectional jump with CodexWindow, 512x512 chunked rendering/culling/dirty-rebuild
/// performance, 760x520 minimum layout without clipping, and 3-language live switching.
/// </summary>
internal static partial class Program
{
    private static void RunTask18WindowChecks(BookStore store, string root)
    {
        Console.WriteLine("[stage] task18 multi-level map & 512x512 optimization");

        // ------------------------------------------------ 1. 4 new 16x16 icons in TileSet
        var newKinds = new[] { MapMarkerKind.Region, MapMarkerKind.Sect, MapMarkerKind.SecretRealm, MapMarkerKind.Ruins };
        bool iconsValid = true;
        foreach (var kind in newKinds)
        {
            string? key = TileSet.MarkerKey(kind);
            var art = TileSet.Find(key);
            if (art == null || art.Rows.Count != 16 || art.Rows.Any(r => r.Length != 16) ||
                !art.Rows.Any(r => r.Any(ch => ch != '.')))
            {
                iconsValid = false;
                break;
            }
            var thumb = TileSet.MarkerThumbnail(kind, 24);
            if (thumb.PixelWidth != 24 || thumb.PixelHeight != 24) iconsValid = false;
        }
        Check(iconsValid, "Task 18: Region, Sect, SecretRealm, and Ruins 16x16 icons render crisp thumbnails");

        // ------------------------------------------------ 2. Isolated shelf & real WriterWindow
        string caseRoot = Path.Combine(root, "task18-win");
        var localStore = new BookStore(Path.Combine(caseRoot, "Books"));
        var book = new Book { Title = "三级地图测试卷" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章 山门", Text = "北境青云宗巍然耸立。" });
        var sectMemo = MemoModel.New(book, "青云宗设定", "北境三大宗门之首，主峰藏经阁藏有古卷。");
        var hallMemo = MemoModel.New(book, "藏经阁设定", "青云宗禁地，三层石阁。");
        localStore.Save(book);

        var writer = OpenWindow(localStore);
        try
        {
            SelectBook(writer, book.Id);
            Settle(writer);

            // Open MapEditorWindow via WriterWindow so openCodex callback is wired
            Invoke(writer, "OpenMapEditor");
            Settle(writer);
            var editor = Field<MapEditorWindow?>(writer, "mapEditor")!;
            Check(editor is { IsVisible: true }, "Task 18: MapEditorWindow opens from WriterWindow");
            editor.ConfirmDiscard = () => true;
            editor.ConfirmRemoveSubMap = _ => true;
            editor.ConfirmDeleteMarker = _ => true;

            var surface = EditorField<MapSurface>(editor, "surface");
            var markerPalette = EditorField<WrapPanel>(editor, "markerPalette");
            Check(markerPalette.Children.Count == 10,
                "Task 18: marker palette shows all 10 built-in icon cards including 4 new types");

            // Create level-1 marker 北境 (Region) and drill down via BLANK path (64x64)
            InvokeOn(editor, "AddMarker", 0.45, 0.30, (MapMarkerKind?)MapMarkerKind.Region);
            Settle(editor);
            var northMarker = editor.SelectedMarker!;
            EditorField<TextBox>(editor, "nameBox").Text = "北境";
            Settle(editor);

            // Also paint 1 stroke on world map (level 1) to verify per-level independent undo stack
            RaiseClick(EditorField<Button>(editor, "terrainModeButton"));
            Settle(editor);
            var worldTerrain = editor.Draft.Terrain!;
            surface.SelectedTerrainId = worldTerrain.Definitions[1].Id;
            typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface, new object[] { 4, 4 });
            surface.FinishPendingStroke();
            Settle(editor);
            int worldUndoBeforeDrill = surface.History.UndoCount;
            RaiseClick(EditorField<Button>(editor, "markerModeButton"));
            Settle(editor);

            editor.CreateSubMapPrompt = (_, depth) => new SubMapCreateSpec(64, 64, null);
            Check(editor.EnterOrCreateSubMap(northMarker), "Task 18: level-1 marker drills down to create blank 64x64 level-2 region map");
            Settle(editor);
            Guid level2Id = editor.ActiveMapId;
            Check(editor.ActiveDepth == 2 && northMarker.ChildMapId == level2Id &&
                  editor.Draft.Terrain?.Width == 64 && surface.History.UndoCount == 0,
                "Task 18: level-2 map opens at depth 2 with 64x64 terrain and its own clean undo stack");

            // Add level-2 markers: 青云宗 (Sect) linked to sectMemo, and 东荒分支 (Region) for cascade test
            InvokeOn(editor, "AddMarker", 0.50, 0.45, (MapMarkerKind?)MapMarkerKind.Sect);
            Settle(editor);
            var sectMarker = editor.SelectedMarker!;
            EditorField<TextBox>(editor, "nameBox").Text = "青云宗";
            Settle(editor);

            // Bind sectMarker.MemoId via memoBox and jump forward to CodexWindow
            var memoBox = EditorField<ComboBox>(editor, "memoBox");
            var targetMemoChoice = memoBox.Items.Cast<object>().First(item =>
                item.GetType().GetProperty("Id")!.GetValue(item) is Guid g && g == sectMemo.Id);
            memoBox.SelectedItem = targetMemoChoice;
            Settle(editor);
            Check(sectMarker.MemoId == sectMemo.Id && EditorField<Button>(editor, "openCodexButton").IsEnabled,
                "Task 18: selecting a codex entry binds MemoId and enables Open Codex button");

            RaiseClick(EditorField<Button>(editor, "openCodexButton"));
            Settle(editor);
            Check(writer.ActiveCodexWindow is { IsVisible: true } codexAfterForward &&
                  codexAfterForward.CurrentMemoId == sectMemo.Id,
                "Task 18: clicking Open Codex jumps from level-2 marker directly to CodexWindow on that entry");

            // Drill down 青云宗 via TEMPLATE path to create level-3 Sect detail map
            var starterTpl = BuiltInMapTemplates.All()[0];
            editor.CreateSubMapPrompt = (_, _) => new SubMapCreateSpec(32, 32, starterTpl);
            Check(editor.EnterOrCreateSubMap(sectMarker), "Task 18: level-2 marker drills down using a map template to create level-3 map");
            Settle(editor);
            Guid level3Id = editor.ActiveMapId;
            Check(editor.ActiveDepth == 3 && sectMarker.ChildMapId == level3Id && editor.Draft.Terrain != null,
                "Task 18: level-3 map opens from template at depth 3");

            // Add a level-3 marker linked to hallMemo
            InvokeOn(editor, "AddMarker", 0.62, 0.52, (MapMarkerKind?)MapMarkerKind.Ruins);
            Settle(editor);
            var hallMarker = editor.SelectedMarker!;
            EditorField<TextBox>(editor, "nameBox").Text = "藏经阁";
            Settle(editor);
            var hallChoice = memoBox.Items.Cast<object>().First(item =>
                item.GetType().GetProperty("Id")!.GetValue(item) is Guid g && g == hallMemo.Id);
            memoBox.SelectedItem = hallChoice;
            Settle(editor);

            // Verify breadcrumb shows 3 levels: 世界 › 北境 › 青云宗
            var crumbButtons = editor.BreadcrumbPanel.Children.OfType<Button>().ToList();
            var crumbNames = crumbButtons.Select(b => (b.Content as TextBlock)?.Text ?? "").ToList();
            Check(crumbButtons.Count == 3 &&
                  crumbNames[0].Contains(L.T("M.WorldRoot")) &&
                  crumbNames[1] == "北境" &&
                  crumbNames[2] == "青云宗",
                $"Task 18: breadcrumb displays 3 levels ({string.Join(" › ", crumbNames)})");

            // Verify level-3 cannot drill down further (button disabled, context menu disabled, EnterOrCreateSubMap returns false)
            var enterBtn = EditorField<Button>(editor, "enterSubMapButton");
            var ctxMenu = editor.BuildMarkerContextMenu(hallMarker);
            var ctxEnter = ctxMenu.Items.OfType<MenuItem>().First();
            Check(!enterBtn.IsEnabled && !ctxEnter.IsEnabled && !editor.EnterOrCreateSubMap(hallMarker),
                "Task 18: level-3 disables drill-down button/context menu and blocks creating a 4th level");

            // Minimum layout check at 760x520 with 3-level breadcrumb visible
            editor.Width = 760;
            editor.Height = 520;
            Settle(editor);
            var sideScroll = Descendants<ScrollViewer>(editor).FirstOrDefault(s => IsDescendantOf(EditorField<StackPanel>(editor, "markerPanel"), s));
            var rootEl = (FrameworkElement)editor.Content;
            bool anyClipped = false;
            foreach (var btn in Descendants<Button>(editor).Where(b => b.IsVisible && b.ActualWidth > 0 && b.ActualHeight > 0))
            {
                var rect = btn.TransformToAncestor(rootEl).TransformBounds(new Rect(0, 0, btn.ActualWidth, btn.ActualHeight));
                bool inScroll = sideScroll != null && IsDescendantOf(btn, sideScroll);
                if (rect.Left < -1 || rect.Right > rootEl.ActualWidth + 1 || (!inScroll && (rect.Top < -1 || rect.Bottom > rootEl.ActualHeight + 1)))
                {
                    anyClipped = true;
                    break;
                }
            }
            Check(!anyClipped, "Task 18: 3-level breadcrumb & toolbar buttons have zero clipping at 760x520");
            editor.Width = 1020;
            editor.Height = 700;
            Settle(editor);

            // Click breadcrumb back to level 2, then level 1; verify level-1 undo stack was preserved
            RaiseClick(crumbButtons[1]);
            Settle(editor);
            Check(editor.ActiveMapId == level2Id && editor.ActiveDepth == 2,
                "Task 18: clicking level-2 breadcrumb navigates back to 北境");

            var crumbButtons2 = editor.BreadcrumbPanel.Children.OfType<Button>().ToList();
            RaiseClick(crumbButtons2[0]);
            Settle(editor);
            Check(editor.ActiveMapId == editor.RootDraft.Id && editor.ActiveDepth == 1 &&
                  surface.History.UndoCount == worldUndoBeforeDrill,
                "Task 18: clicking World breadcrumb returns to level 1 with its undo stack intact");

            // Cascade deletion test in UI: create temporary branch depth1->depth2->depth3, then delete depth1 marker
            InvokeOn(editor, "AddMarker", 0.20, 0.70, (MapMarkerKind?)MapMarkerKind.Region);
            Settle(editor);
            var tempM1 = editor.SelectedMarker!;
            EditorField<TextBox>(editor, "nameBox").Text = "临时域";
            Settle(editor);
            var tempSub2 = editor.CreateAndEnterSubMap(tempM1, 32, 32)!;
            InvokeOn(editor, "AddMarker", 0.50, 0.50, (MapMarkerKind?)MapMarkerKind.SecretRealm);
            Settle(editor);
            var tempM2 = editor.SelectedMarker!;
            var tempSub3 = editor.CreateAndEnterSubMap(tempM2, 32, 32)!;
            Check(editor.RootDraft.SubMaps?.Count == 4, "Task 18: temporary 2+3 branch created (4 total sub-maps)");
            editor.NavigateToMap(editor.RootDraft.Id, tempM1.Id);
            Settle(editor);
            RaiseClick(EditorField<Button>(editor, "deleteButton"));
            Settle(editor);
            Check(editor.RootDraft.FindSubMap(tempSub2.Id) == null &&
                  editor.RootDraft.FindSubMap(tempSub3.Id) == null &&
                  editor.RootDraft.SubMaps?.Count == 2 &&
                  MapRules.StructuralProblem(editor.RootDraft) == null,
                "Task 18: deleting a marker with nested sub-maps cascades cleanly with zero orphans");

            // Save entire 3-level map tree atomically
            RaiseClick(EditorField<Button>(editor, "saveButton"));
            Pump();
            Check(Field<MapEditorWindow?>(writer, "mapEditor") == null,
                "Task 18: saving 3-level map tree commits and closes editor cleanly");

            // ------------------------------------------------ 3. Reverse jump: CodexWindow -> MapEditorWindow (level 3)
            var codex = writer.ActiveCodexWindow!;
            codex.SelectItemById(hallMemo.Id);
            Settle(codex);
            var jumpBtn = codex.FirstMapJumpButton;
            Check(codex.MapLinksBar.Visibility == Visibility.Visible && jumpBtn != null &&
                  (jumpBtn.Content as string ?? "").Contains("青云宗 › 藏经阁"),
                "Task 18: CodexWindow shows reverse map jump button with full 3-level path");

            RaiseClick(jumpBtn!);
            Settle(writer);
            var reopenedEditor = Field<MapEditorWindow?>(writer, "mapEditor")!;
            Check(reopenedEditor is { IsVisible: true } &&
                  reopenedEditor.ActiveMapId == level3Id &&
                  reopenedEditor.ActiveDepth == 3 &&
                  reopenedEditor.SelectedMarker?.Id == hallMarker.Id,
                "Task 18: clicking Codex reverse jump opens MapEditorWindow directly on level-3 sub-map and selects target marker");

            // Three-language live switching on MapEditorWindow + CodexWindow + CreateSubMapDialog
            L.ClearMissingKeys();
            foreach (string lang in L.Languages)
            {
                L.Set(lang);
                Settle(reopenedEditor);
                Settle(codex);
                var dlg = new CreateSubMapDialog(new MapTemplateStore(localStore.MapTemplateRoot), "测试", 2);
                dlg.Show();
                Settle(dlg);
                dlg.Close();
                Pump();
            }
            L.Set(L.DefaultLanguage);
            Settle(reopenedEditor);
            Check(L.MissingKeys.Count == 0,
                "Task 18: 3-level MapEditorWindow, CreateSubMapDialog, and CodexWindow resolve cleanly in zh-CN/ja-JP/en-US");

            reopenedEditor.ConfirmDiscard = () => true;
            reopenedEditor.Close();
            Pump();
        }
        finally
        {
            writer.Close();
            Pump();
        }

        // ------------------------------------------------ 4. 512x512 chunked rendering, culling, dirty rebuild & PNG export perf
        var bigTerrain = TerrainPresets.Create(512, 512);
        Guid grass = bigTerrain.Definitions[0].Id;
        Guid water = bigTerrain.Definitions[1].Id;
        for (int i = 0; i < bigTerrain.Cells.Length; i++) bigTerrain.Cells[i] = grass;

        var bigMap = new NovelMap
        {
            Terrain = bigTerrain,
            Markers = { new MapMarker { Name = "大世界中心", Kind = MapMarkerKind.Region, X = 0.5, Y = 0.5, ChildMapId = Guid.NewGuid() } }
        };
        var surface512 = new MapSurface
        {
            Map = bigMap,
            Editable = true,
            TerrainMode = true,
            SelectedTerrainId = water
        };
        var perfWindow = new Window
        {
            Width = 660,
            Height = 680,
            Left = -3000,
            Top = 0,
            ShowInTaskbar = false,
            Content = surface512
        };
        try
        {
            var watch = Stopwatch.StartNew();
            perfWindow.Show();
            Settle(perfWindow);
            watch.Stop();
            double fullRenderMs = watch.Elapsed.TotalMilliseconds;
            Check(surface512.TotalChunkCount == 256 && surface512.LastRebuiltChunkCount == 256 && fullRenderMs < 5000,
                $"Task 18: 512x512 initial chunked render builds 256 chunks in {fullRenderMs:F1}ms");

            // Zoom in to 3.5x -> viewport culling renders strictly fewer chunks than 256
            watch.Restart();
            surface512.SetZoom(3.5);
            Settle(perfWindow);
            watch.Stop();
            double zoomedRenderMs = watch.Elapsed.TotalMilliseconds;
            Check(surface512.LastRenderedChunkCount > 0 && surface512.LastRenderedChunkCount < 256 &&
                  surface512.LastRebuiltChunkCount == 0 && zoomedRenderMs < 1000,
                $"Task 18: 512x512 zoomed viewport culling renders {surface512.LastRenderedChunkCount}/256 cached chunks in {zoomedRenderMs:F1}ms");

            // Single 3x3 brush stroke in center -> only dirty chunk(s) (<= 4) rebuilt!
            surface512.BrushSize = 3;
            watch.Restart();
            typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(surface512, new object[] { 250, 250 });
            surface512.FinishPendingStroke();
            Settle(perfWindow);
            watch.Stop();
            double strokeRenderMs = watch.Elapsed.TotalMilliseconds;
            Check(surface512.LastRebuiltChunkCount is >= 1 and <= 4 && strokeRenderMs < 500,
                $"Task 18: 512x512 incremental stroke rebuilds only {surface512.LastRebuiltChunkCount} dirty chunk(s) in {strokeRenderMs:F1}ms");

            // Undo & Redo on 512x512 incremental stroke
            watch.Restart();
            bool undone = surface512.Undo();
            Settle(perfWindow);
            int rebuiltAfterUndo = surface512.LastRebuiltChunkCount;
            bool redone = surface512.Redo();
            Settle(perfWindow);
            int rebuiltAfterRedo = surface512.LastRebuiltChunkCount;
            watch.Stop();
            Check(undone && redone && rebuiltAfterUndo is >= 1 and <= 4 && rebuiltAfterRedo is >= 1 and <= 4 && watch.ElapsedMilliseconds < 1000,
                $"Task 18: 512x512 undo/redo incrementally rebuilds {rebuiltAfterUndo}/{rebuiltAfterRedo} dirty chunk(s) in {watch.ElapsedMilliseconds}ms");
        }
        finally
        {
            perfWindow.Close();
            Pump();
        }

        // Full 512x512 flood fill & undo
        var fillWatch = Stopwatch.StartNew();
        var fillHistory = new TerrainHistory();
        var fillStroke = fillHistory.Begin(bigTerrain);
        foreach (int idx in TerrainPainter.Region(bigTerrain, 0, 0)) fillStroke.Set(idx, water);
        fillHistory.Commit(fillStroke);
        fillHistory.Undo(bigTerrain);
        fillWatch.Stop();
        Check(fillWatch.ElapsedMilliseconds < 3000,
            $"Task 18: 512x512 full flood fill + commit + undo finishes in {fillWatch.ElapsedMilliseconds}ms");

        // Export PNG of 512x512 map
        string png512 = Path.Combine(caseRoot, "big512.png");
        fillWatch.Restart();
        MapPngExporter.ExportPng(bigMap, png512, 1024);
        fillWatch.Stop();
        byte[] bytes512 = File.ReadAllBytes(png512);
        Check(bytes512.Length > 256 && bytes512[0] == 0x89 && bytes512[1] == 0x50 && fillWatch.ElapsedMilliseconds < 6000,
            $"Task 18: 512x512 PNG export completes in {fillWatch.ElapsedMilliseconds}ms");
    }
}
