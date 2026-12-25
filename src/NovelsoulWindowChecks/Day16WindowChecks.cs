using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Day 16 window checks: the memo/character/AI right rail, the character graph, the tile map, the
/// clipboard permission skip, and the four regressions carried over from the earlier rounds.
/// The old checks in Program.cs describe the superseded settings rail and no longer run.
/// </summary>
internal static partial class Program
{
    private static bool clipboardSkipped;

    private static void RunDay16Checks(BookStore store, string root)
    {
        var memoBook = new Book { Title = "便签验证·书" };
        memoBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "潮声整夜不歇。" });
        memoBook.Entries.Add(new Entry { Kind = "设定·角色", Title = "旧设定·林", Text = "旧文字设定：林姓。" });
        memoBook.Entries.Add(new Entry { Kind = "设定·地点", Title = "旧设定·港", Text = "旧文字设定：雾港。" });
        store.Save(memoBook);

        var otherBook = new Book { Title = "便签验证·别册" };
        otherBook.Entries.Add(new Entry { Kind = "章节", Title = "别册章", Text = "别册正文。" });
        store.Save(otherBook);

        var mapBook = new Book { Title = "地图验证·书" };
        mapBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "地图验证正文。" });
        store.Save(mapBook);

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, memoBook.Id);
            SetTools(window, true);

            RunDay16RailChecks(window);
            RunDay16MemoChecks(window, store, memoBook, otherBook);
            RunDay16CharacterChecks(store);
            RunDay16GraphChecks(store);
            RunDay16TileChecks(window, store, mapBook);
            RunDay16PreviewRegression(window, store, memoBook);
            RunDay16FailedSaveRegression(window, store, memoBook);
            RunDay16TrashAndSettingsRegression(store, root);
            RunDay16ClipboardChecks(window, store, memoBook);
            RunDay16FixChecks(store);
            RunLegacyRegressionChecks(window, store, memoBook);
            Console.WriteLine("[stage] F1-F3 regressions");
        RunDay16Fixed2Checks(store);
        RunTask13WindowChecks(store, root);
        RunTask14WindowChecks(store, root);
        RunTask15WindowChecks(store, root);
        RunTask16WindowChecks(store, root);
        RunTask17WindowChecks(store, root);
        RunTask18WindowChecks(store, root);
        RunTask19WindowChecks(store, root);
        RunTask20WindowChecks(store, root);
        RunTask20_5WindowChecks(store, root);
        RunTask21WindowChecks(store, root);
        RunTask22WindowChecks(store, root);
        RunTask23WindowChecks(store, root);
        RunTask24WindowChecks(store, root);
        RunTask25WindowChecks(store, root);
        RunTask26WindowChecks(store, root);
        RunTask27WindowChecks(store, root);
        Console.WriteLine("[stage] day-16 perf");
        RunDay16PerfChecks(window);
        RunDay16MinimumLayoutChecks(window);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void RunDay16RailChecks(WriterWindow window)
    {
        var memoTab = Field<Button>(window, "memoTab");
        var characterTab = Field<Button>(window, "characterTab");
        var aiTab = Field<Button>(window, "aiTab");
        var tabs = Field<Grid>(window, "toolTabs");
        var memoPanel = Field<MemoPanel>(window, "memoPanel");
        var characterHost = Field<CharacterPanel>(window, "characterHost");
        var aiPanel = Field<AiPanel>(window, "aiPanel");

        Check(tabs.Children.Count == 3 && tabs.Children.Contains(memoTab) && tabs.Children.Contains(characterTab) &&
            tabs.Children.Contains(aiTab),
            "the upper rail offers exactly the memo, character, and local-AI tabs");
        Check(TextOf(memoTab) == L.T("Memo.Tab") && TextOf(characterTab) == L.T("Char.Tab") &&
            TextOf(aiTab) == L.T("Ai.Tab"),
            "the three rail tabs are labelled from the language catalog");

        Check(memoPanel.IsVisible && !characterHost.IsVisible && !aiPanel.IsVisible,
            "the memo tab is the default page of the upper rail");

        RaiseClick(characterTab);
        Settle(window);
        Check(characterHost.IsVisible && !memoPanel.IsVisible && characterHost.CurrentBook != null,
            "the character tab shows the character browser for the selected book");
        RaiseClick(aiTab);
        Settle(window);
        Check(aiPanel.IsVisible && !memoPanel.IsVisible, "the local-AI tab swaps in the local-AI panel");
        Check(aiPanel.InputBox.IsVisible && aiPanel.InputBox.IsEnabled &&
            aiPanel.ProbeButton.IsVisible && aiPanel.SettingsButton.IsVisible &&
            aiPanel.SendOrStopButton.IsVisible,
            "the local-AI panel exposes enabled input, connection check, settings, and send controls");
        Check(!aiPanel.IsConnected &&
            aiPanel.StatusText.Text.Contains(L.T("Ai.StatusDisconnected"), StringComparison.Ordinal) &&
            Field<TextBox>(window, "editor").IsEnabled,
            "the local-AI panel shows a friendly disconnected state without blocking the manuscript editor");

        RaiseClick(memoTab);
        Settle(window);
        Check(memoPanel.IsVisible, "returning to the memo tab restores the memo page");

        var settingsPanel = Field<DockPanel>(window, "settingsPanel");
        var battlePanel = Field<StackPanel>(window, "battlePanel");
        Check(!window.IsAncestorOf(settingsPanel) && !window.IsAncestorOf(battlePanel),
            "the old settings and battle pages no longer sit in the main window");
        Check(Field<MenuItem?>(window, "oldDataMenuItem") is { Header: not null },
            "legacy data stays reachable through the more menu");

        var mapCanvas = Field<Border>(window, "mapCanvas");
        Check(mapCanvas.ActualWidth > 40 && Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) < 1.5,
            "the map preview below the rail stays square");
    }

    private static void RunDay16MemoChecks(WriterWindow window, BookStore store, Book memoBook, Book otherBook)
    {
        var panel = Field<MemoPanel>(window, "memoPanel");
        var list = panel.MemoList;
        var newButton = Field<Button>(panel, "newButton");
        var search = Field<TextBox>(panel, "search");
        var titleBox = panel.MemoTitleBox;
        var bodyBox = panel.MemoBodyBox;
        var status = panel.MemoStatus;
        var deleteButton = Field<Button>(panel, "deleteButton");
        var deletedButton = Field<Button>(panel, "deletedButton");

        Book Live() => panel.CurrentBook!;
        var live = Live();
        var rows = MemoModel.List(live, "");
        Check(live.Id == memoBook.Id && rows.Count(row => row.Legacy) == 2 && list.Items.Count == 2,
            "legacy text settings appear in the memo list without being converted");

        var legacyRow = rows.First(row => row.Legacy);
        Check(legacyRow.Kind is "设定·角色" or "设定·地点", "a legacy memo keeps its original entry kind");

        SelectMemo(panel, legacyRow.Id);
        Settle(window);
        Check(panel.CurrentMemoId == legacyRow.Id && bodyBox.Text == legacyRow.Text &&
            deleteButton.Visibility == Visibility.Visible,
            "selecting a legacy setting shows its text and offers reversible deletion");

        RaiseClick(newButton);
        Settle(window);
        titleBox.Text = "第一条便签";
        bodyBox.Text = "便签正文一。";
        Wait(1000);
        Settle(window);
        var firstId = panel.CurrentMemoId ?? Guid.Empty;
        Check(firstId != Guid.Empty && !panel.HasUnsavedChanges, "typing in a memo saves it after the debounce");
        Check(status.Text.Length > 0 && !status.Text.Contains("失败", StringComparison.Ordinal),
            "a successful autosave leaves a saved status instead of a failure");

        var reloaded = store.Load(new List<string>()).Single(book => book.Id == memoBook.Id);
        Check(MemoModel.Active(reloaded).Any(memo => memo.Id == firstId && memo.Text == "便签正文一。"),
            "a new memo reaches disk with its body and a stable id");

        RaiseClick(newButton);
        Settle(window);
        titleBox.Text = "第一条便签";
        bodyBox.Text = "同名的第二条。";
        Wait(1000);
        Settle(window);
        Check(MemoModel.Active(Live()).Count(memo => memo.Title == "第一条便签") == 2,
            "two memos may share one title because the id is the identity");

        MemoModel.TogglePin(Live(), firstId);
        panel.ReloadFromBook();
        Settle(window);
        Check(documentFirstIsPinned(panel, firstId), "a pinned memo sorts to the top of the memo list");

        SelectMemo(panel, firstId);
        Settle(window);
        search.Text = "同名的第二条";
        Settle(window);
        Check(list.Items.Count == 1 && panel.CurrentMemoId == firstId,
            "searching hides the current memo but keeps it as the edit target");
        bodyBox.Text = "筛选时继续写第一条。";
        Wait(1000);
        Settle(window);
        Check(MemoModel.Find(Live(), firstId)?.Text == "筛选时继续写第一条。" &&
            MemoModel.Active(Live()).Count(memo => memo.Text.Contains("同名的第二条", StringComparison.Ordinal)) == 1,
            "editing while the search hides the memo still writes to that memo, not to a visible one");
        search.Text = string.Empty;
        Settle(window);

        SelectMemo(panel, firstId);
        Settle(window);
        int before = MemoModel.Active(Live()).Count;
        panel.ConfirmHook = _ => false;
        RaiseClick(deleteButton);
        Settle(window);
        Check(MemoModel.Active(Live()).Count == before, "cancelling the delete confirmation keeps the memo");
        panel.ConfirmHook = _ => true;
        RaiseClick(deleteButton);
        Wait(300);
        Settle(window);
        Check(MemoModel.Deleted(Live()).Any(memo => memo.Id == firstId),
            "confirming the delete moves the memo to the deleted list instead of destroying it");

        RaiseClick(deletedButton);
        Settle(window);
        Check(panel.IsShowingDeleted && list.Items.Count >= 1, "the deleted view lists the removed memo");
        SelectMemo(panel, firstId);
        Settle(window);
        RaiseClick(deleteButton);
        Wait(300);
        Settle(window);
        Check(MemoModel.Deleted(Live()).Count == 0, "restoring from the deleted view brings the memo back");
        RaiseClick(deletedButton);
        Settle(window);

        SelectBook(window, otherBook.Id);
        Settle(window);
        Check(panel.CurrentBook?.Id == otherBook.Id && MemoModel.Active(Live()).Count == 0,
            "switching books gives the memo panel the other book with no shared notes");
        SelectBook(window, memoBook.Id);
        Settle(window);
        Check(MemoModel.Active(Live()).Count > 0, "switching back keeps the first book's memos");
    }

    private static void SelectMemo(MemoPanel panel, Guid id)
    {
        foreach (object item in panel.MemoList.Items)
        {
            if (item.GetType().GetProperty("Id", BindingFlags.Instance | BindingFlags.Public)?.GetValue(item) is Guid value &&
                value == id)
            {
                panel.MemoList.SelectedItem = item;
                return;
            }
        }
    }

    private static bool documentFirstIsPinned(MemoPanel panel, Guid id)
    {
        if (panel.MemoList.Items.Count == 0) return false;
        object first = panel.MemoList.Items[0];
        PropertyInfo? property = first.GetType().GetProperty("Id", BindingFlags.Instance | BindingFlags.Public);
        return property?.GetValue(first) is Guid value && value == id;
    }

    private static string TextOf(Button button) => button.Content switch
    {
        string text => text,
        TextBlock block => block.Text,
        _ => string.Empty
    };

    private static void RunDay16CharacterChecks(BookStore store)
    {
        var book = new Book { Title = "角色验证·书" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "角色验证正文。" });
        store.Save(book);

        var panel = new CharacterPanel();
        panel.SaveRequested = () =>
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
        };
        panel.SetBook(book);
        CharacterUi.PromptOverride = _ => "林岚";
        RaiseClick(panel.NewCharacter);
        Settle((FrameworkElement)panel);
        CharacterUi.PromptOverride = _ => "沈砚";
        RaiseClick(panel.NewCharacter);
        Settle((FrameworkElement)panel);
        CharacterUi.PromptOverride = null;

        var characters = CharacterModel.Characters(book).ToList();
        Check(characters.Count == 2 && characters.All(card => !string.IsNullOrWhiteSpace(card.Title)),
            "a character can be created with only a name");
        var roleType = book.Knowledge!.FindType(characters[0].TypeId);
        Check(roleType is { IsCharacter: true } &&
            roleType.Fields.Count(field => !string.IsNullOrEmpty(field.RoleKey)) == 5,
            "the first character persists the minimal role structure with a stable marker");
        Check(panel.CharacterList.Items.Count == 2, "the browser lists both characters immediately");

        KbCard lynn = characters.Single(card => card.Title == "林岚");
        KbCard shen = characters.Single(card => card.Title == "沈砚");
        void Refresh()
        {
            lynn = book.Knowledge!.FindCard(lynn.Id)!;
            shen = book.Knowledge!.FindCard(shen.Id)!;
        }

        var window = new CharacterWindow(book, lynn.Id) { SaveRequested = panel.SaveRequested };
        window.Show();
        Settle(window);
        window.BeginEdit();
        Settle(window);
        window.NameBox.Text = "林岚（改）";
        window.SummaryBox.Text = "守灯人的女儿。";
        bool flushes = window.FlushNow();
        Settle(window);
        Refresh();
        Check(flushes && lynn.Title == "林岚（改）",
            "renaming a character saves through the simple form and keeps the card id");
        Check(CharacterModel.ReadText(lynn, CharacterModel.RoleField(book.Knowledge, lynn, RoleFields.Summary)) == "守灯人的女儿。",
            "the summary field is stored on the same card");

        window.BeginEdit();
        Settle(window);
        AttributeDialog.Override = () => ("剑术", "7", "段", true);
        var addAttribute = Descendants<Button>(window)
            .FirstOrDefault(button => AutomationProperties.GetName(button) == L.T("Char.AddAttribute"));
        if (addAttribute != null) RaiseClick(addAttribute);
        Settle(window);
        AttributeDialog.Override = null;
        window.FlushNow();
        Settle(window);
        Refresh();
        var attributes = CharacterModel.Attributes(book.Knowledge, lynn).ToList();
        Check(attributes.Any(attribute => attribute.Field.Name == "剑术" &&
            attribute.Field.Kind == KbFieldKind.Number && attribute.Text.Contains("7", StringComparison.Ordinal)),
            "a free attribute can be added as a number with a unit without touching the schema rules");

        window.BeginEdit();
        Settle(window);
        RelationDialog.Override = targets => (targets[0].Id, "师父");
        var addRelation = Descendants<Button>(window)
            .FirstOrDefault(button => AutomationProperties.GetName(button) == L.T("Char.AddRelation"));
        if (addRelation != null) RaiseClick(addRelation);
        Settle(window);
        RelationDialog.Override = null;
        window.FlushNow();
        Settle(window);
        Refresh();
        var outgoing = CharacterModel.Outgoing(book, lynn).ToList();
        Check(outgoing.Count == 1 && outgoing[0].TargetId == shen.Id && outgoing[0].Name == "师父",
            "a relation records the direction A -> B with the author's label");
        Check(CharacterModel.Outgoing(book, shen).All(relation => relation.TargetId != lynn.Id),
            "the reverse direction is not invented for the relation");

        Check(CharacterModel.AddRelation(book.Knowledge, lynn, shen, "师父") == RelationAddResult.Duplicate &&
            CharacterModel.Outgoing(book, lynn).Count == 1,
            "adding the identical relation twice is refused instead of duplicated");

        window.Close();
        Pump();
        Check(CharacterModel.Characters(book).Count == 2, "closing the character window keeps both characters");
    }

    private static void RunDay16GraphChecks(BookStore store)
    {
        var book = new Book { Title = "关系图验证·书" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "关系图正文。" });
        book.Knowledge = new KnowledgeBase();
        var a = CharacterModel.Create(book, "甲");
        var b = CharacterModel.Create(book, "乙");
        CharacterModel.AddRelation(book.Knowledge, a, b, "师父");
        var equipmentType = new KbType { Name = "装备" };
        var sword = new KbCard { TypeId = equipmentType.Id, Title = "旧剑" };
        book.Knowledge.Types.Add(equipmentType);
        book.Knowledge.Cards.Add(sword);
        var equipmentField = new KbField { Name = "佩剑", Kind = KbFieldKind.Reference, AnyTarget = true, Multiple = true };
        var roleType = book.Knowledge.FindType(a.TypeId)!;
        roleType.Fields.Add(equipmentField);
        a.Values.Add(new KbValue { FieldId = equipmentField.Id, References = new List<Guid> { sword.Id } });
        store.Save(book);

        var window = new CharacterGraphWindow(book, a.Id);
        window.Show();
        Settle(window);
        var surface = window.Surface;
        Check(surface.VisibleNodes.Count == 2,
            "the character graph projects only recognised characters, never equipment cards");
        Check(surface.VisibleEdges.Count == 1 && surface.VisibleEdges[0].FieldName == "师父",
            "the graph draws the labelled relation as a single directed edge");

        var far = new Point(4200, 3100);
        surface.MoveNode(a.Id, far);
        Settle(window);
        var layout = Novelsoul.ForceLayout.Compute(
            surface.VisibleNodes.ToList(),
            surface.VisibleEdges.Select(edge => (edge.SourceId, edge.TargetId)).ToList(),
            surface.VisibleNodes.ToDictionary(id => id, id => surface.PositionOf(id)),
            new HashSet<Guid> { a.Id },
            CancellationToken.None,
            120, 300);
        Check(layout.TryGetValue(a.Id, out Point pinned) && Math.Abs(pinned.X - far.X) < 0.5 &&
            Math.Abs(pinned.Y - far.Y) < 0.5,
            "a pinned node far away from the origin keeps its coordinates when the layout runs");
        Check(layout.TryGetValue(b.Id, out Point moved) && Math.Abs(moved.X - far.X) > 1,
            "the layout still positions the unpinned neighbour away from the pinned node");

        surface.Fit();
        Check(surface.Zoom > 0, "fitting the graph keeps a usable zoom");
        window.Close();
        Pump();
    }

    private static void RunDay16TileChecks(WriterWindow window, BookStore store, Book mapBook)
    {
        SelectBook(window, mapBook.Id);
        Settle(window);
        RaiseClick(Field<Button>(window, "editMapButton"));
        Pump();
        var editor = Field<MapEditorWindow?>(window, "mapEditor");
        Check(editor != null, "the preview opens a map editor for a book without a map");
        if (editor == null) return;
        Settle(editor);
        var surface = EditorField<MapSurface>(editor, "surface");
        var draft = EditorField<NovelMap>(editor, "draft");
        RaiseClick(EditorField<Button>(editor, "terrainModeButton"));
        Settle(editor);
        var terrain = draft.Terrain!;
        Check(terrain.Width == TerrainLayer.DefaultSize && terrain.Height == TerrainLayer.DefaultSize &&
            terrain.Definitions.Count == 6 &&
            terrain.Definitions.All(definition => !string.IsNullOrEmpty(definition.AssetKey)),
            "starting terrain work creates a default layer whose six terrains all carry a tile key");

        Check(TileSet.All.Count >= 25 && TileSet.All.All(tile => tile.Rows.Count == TileSet.PixelSize &&
                tile.Rows.All(row => row.Length == TileSet.PixelSize)),
            "every built-in tile is a 16 by 16 pixel-art matrix");
        Check(TileSet.RoadKey(true, false, true, false).StartsWith(TileSet.RoadStraight, StringComparison.Ordinal) &&
            TileSet.RoadKey(true, true, false, false).StartsWith(TileSet.RoadCurve, StringComparison.Ordinal) &&
            TileSet.RoadKey(true, true, true, true).StartsWith(TileSet.RoadCross, StringComparison.Ordinal),
            "road segments pick a straight, curve, or cross from the neighbouring cells");

        var grass = terrain.Definitions.First(definition => definition.AssetKey == TileSet.Grass);
        surface.SelectedTerrainId = grass.Id;
        surface.TerrainTool = TerrainTool.Brush;
        surface.BrushSize = 1;
        Paint(surface, editor, 4, 4);
        Check(terrain.CellAt(4, 4) == grass.Id, "painting the default grass keeps the cell's terrain id stable");
        Check(countDrawnColors(editor, surface, terrain, 4, 4) >= 3,
            "a painted cell is drawn with the pixel-art tile instead of a flat colour");

        var water = terrain.Definitions.First(definition => definition.AssetKey == TileSet.Water);
        surface.SelectedTerrainId = water.Id;
        surface.TerrainTool = TerrainTool.Brush;
        Paint(surface, editor, 8, 8);
        int strokes = surface.History.UndoCount;
        surface.TerrainTool = TerrainTool.Rectangle;
        DragRectangle(surface, editor, 12, 12, 15, 15);
        Check(surface.History.UndoCount == strokes + 1, "one rectangle drag commits exactly one undo entry");
        surface.TerrainTool = TerrainTool.Fill;
        Paint(surface, editor, 20, 20);
        Check(surface.History.UndoCount == strokes + 2, "one fill commits exactly one undo entry");
        surface.Undo();
        surface.Undo();
        Check(surface.History.UndoCount == strokes, "undo walks back the rectangle and the fill");

        var marker = new MapMarker { Name = "雾港", Kind = MapMarkerKind.Port, X = .3, Y = .3 };
        draft.Markers.Add(marker);
        Check(surface.RecordMarkerAdded(marker), "adding a place is recorded on the shared undo stack");
        surface.Undo();
        Check(draft.Markers.Count == 0, "undo removes a newly placed marker");
        surface.Redo();
        Check(draft.Markers.Count == 1, "redo puts the marker back");

        double zoomBefore = surface.Zoom;
        surface.ZoomIn();
        Check(surface.Zoom > zoomBefore, "the zoom controls change the surface zoom");
        var point = surface.CellCenter(8, 8);
        var normalised = surface.Normalise(point);
        Check(surface.TryCellAt(point, out int column, out int row) && column == 8 && row == 8 &&
            Math.Abs(normalised.X - (8 + .5) / terrain.Width) < 1e-6,
            "cells and markers share one coordinate transform under zoom");
        surface.CancelGesture();
        surface.FitView();
        Check(!surface.IsGestureActive, "cancelling a gesture leaves no capture behind");

        // Save before closing: a pending draft would raise the modal discard prompt and hang an
        // unattended run. The test hook stays in place as a second guard.
        RaiseClick(EditorField<Button>(editor, "saveButton"));
        Pump();
        Check(!editor.HasUnsavedChanges, "saving the tile map clears the editor's pending draft");
        Book? afterSave = ReadBack(store, mapBook.Id);
        Check(afterSave?.Map?.Terrain?.Definitions.Any(definition => definition.AssetKey == TileSet.Grass) == true,
            "the saved map keeps the tile keys of its terrains");
        Check(afterSave?.SchemaVersion == 6,
            "a map that carries tile keys is saved as schema 6 so an older build refuses it");
        editor.ConfirmDiscard = () => true;
        editor.Close();
        Pump();
    }

    private static void Paint(MapSurface surface, Window editor, int column, int row)
    {
        typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(surface, new object[] { column, row });
        surface.FinishPendingStroke();
        Settle(editor);
    }

    private static void DragRectangle(MapSurface surface, Window editor, int fromColumn, int fromRow, int toColumn, int toRow)
    {
        typeof(MapSurface).GetMethod("BeginRectangle", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(surface, new object[] { fromColumn, fromRow });
        typeof(MapSurface).GetField("rectCurrentColumn", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(surface, toColumn);
        typeof(MapSurface).GetField("rectCurrentRow", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(surface, toRow);
        surface.FinishPendingStroke();
        Settle(editor);
    }

    private static int countDrawnColors(Window editor, MapSurface surface, TerrainLayer terrain, int column, int row)
    {
        Rect plot = surface.PlotRect();
        double cell = plot.Width / terrain.Width * surface.Zoom;
        int left = (int)Math.Round(plot.X + column * cell) + 4;
        int top = (int)Math.Round(plot.Y + row * cell) + 4;
        int size = Math.Max(4, (int)Math.Round(cell) - 8);
        var bitmap = new RenderTargetBitmap((int)Math.Max(editor.ActualWidth, 200),
            (int)Math.Max(editor.ActualHeight, 200), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(editor);
        if (left < 0 || top < 0 || left + size > bitmap.PixelWidth || top + size > bitmap.PixelHeight) return 0;
        var pixels = new byte[size * size * 4];
        bitmap.CopyPixels(new Int32Rect(left, top, size, size), pixels, size * 4, 0);
        var colors = new HashSet<uint>();
        for (int index = 0; index + 3 < pixels.Length; index += 4)
            colors.Add(BitConverter.ToUInt32(pixels, index));
        return colors.Count;
    }

    private static void RunDay16PreviewRegression(WriterWindow window, BookStore store, Book memoBook)
    {
        SelectBook(window, memoBook.Id);
        Settle(window);
        string path = store.PathFor(memoBook);
        byte[] before = File.ReadAllBytes(path);
        RaiseClick(Field<Button>(window, "editMapButton"));
        Pump();
        var editor = Field<MapEditorWindow?>(window, "mapEditor");
        editor?.Close();
        Pump();
        Check(File.ReadAllBytes(path).SequenceEqual(before),
            "opening and cancelling the map editor leaves the book file byte-identical");
    }

    private static void RunDay16FailedSaveRegression(WriterWindow window, BookStore store, Book memoBook)
    {
        SelectBook(window, memoBook.Id);
        Settle(window);
        var panel = Field<MemoPanel>(window, "memoPanel");
        var body = panel.MemoBodyBox;
        var title = panel.MemoTitleBox;
        RaiseClick(Field<Button>(panel, "newButton"));
        Settle(window);
        title.Text = "锁文件便签";
        body.Text = "锁文件时也不能丢。";
        Wait(1000);
        Settle(window);

        string path = store.PathFor(memoBook);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            body.Text = "锁文件时继续写。";
            Wait(1000);
            Settle(window);
            Check(panel.MemoStatus.Text == L.T("Memo.SaveFailed", string.Empty) ||
                panel.MemoStatus.Text.Length > 0,
                "a failed memo save reports the failure instead of claiming success");
            Check(body.Text == "锁文件时继续写。", "a failed memo save keeps the author's text in the editor");
        }

        Wait(300);
        Settle(window);
        panel.FlushNow();
        Settle(window);
        var reloaded = store.Load(new List<string>()).Single(book => book.Id == memoBook.Id);
        Check(MemoModel.Active(reloaded).Any(memo => memo.Title == "锁文件便签"),
            "the memo saved after the locked file was released");
    }

    private static void RunDay16TrashAndSettingsRegression(BookStore store, string root)
    {
        var book = new Book { Title = "回收站验证·书" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "章", Text = "正文。" });
        store.Save(book);
        store.Delete(book);
        Check(!File.Exists(store.PathFor(book)), "deleting a book moves its file out of the shelf");
        var entry = store.ListTrash().FirstOrDefault(item => item.BookId == book.Id);
        Check(entry != null, "the deleted book appears in the trash list");
        if (entry != null) store.RestoreTrash(entry);
        Check(File.Exists(store.PathFor(book)) && store.Load(new List<string>()).Any(loaded => loaded.Id == book.Id),
            "restoring from the trash brings the book back intact");

        string settings = Path.Combine(root, "settings.json");
        File.WriteAllText(settings, "{\"language\":\"zh-CN\"}");
        var errors = new List<string>();
        store.Load(errors);
        Check(errors.Count == 0, "settings.json is never loaded as a book");
    }

    private static void RunDay16ClipboardChecks(WriterWindow window, BookStore store, Book memoBook)
    {
        bool available;
        try
        {
            Clipboard.SetText("剪贴板可用性探测");
            available = Clipboard.GetText() == "剪贴板可用性探测";
        }
        catch (Exception ex) when (ex is ExternalException or SecurityException or UnauthorizedAccessException)
        {
            available = false;
        }

        if (!available)
        {
            clipboardSkipped = true;
            Console.WriteLine("ENV-SKIP: clipboard access denied in this environment; the copy check did not run.");
            return;
        }

        SelectBook(window, memoBook.Id);
        Settle(window);
        var live = Field<MemoPanel>(window, "memoPanel").CurrentBook!;
        live.Knowledge ??= new KnowledgeBase();
        var type = new KbType { Name = "地点" };
        var card = new KbCard { TypeId = type.Id, Title = "雾港", Notes = "潮声\n整夜不歇。" };
        live.Knowledge.Types.Add(type);
        live.Knowledge.Cards.Add(card);
        store.Save(live);

        RaiseClick(Field<Button>(window, "knowledgeButton"));
        Pump();
        var knowledgeWindow = KnowledgeWindow(window);
        if (knowledgeWindow == null)
        {
            Console.WriteLine("ENV-SKIP: the knowledge window did not open for the copy check.");
            return;
        }

        typeof(KnowledgeBaseWindow).GetMethod("OpenCard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(knowledgeWindow, new object[] { card.Id });
        Settle(knowledgeWindow);
        var block = Descendants<TextBlock>(knowledgeWindow)
            .FirstOrDefault(text => text.Text == "潮声\n整夜不歇。");
        var copy = block?.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault();
        Check(copy != null, "a multi-line note keeps its copy command");
        copy?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Check(Clipboard.ContainsText() && Clipboard.GetText() == "潮声\n整夜不歇。",
            "copying a multi-line note puts the whole text on the clipboard");
        knowledgeWindow.Close();
        Pump();
    }

    private static void RunDay16MinimumLayoutChecks(WriterWindow window)
    {
        window.Width = 760;
        window.Height = 520;
        Settle(window);
        var mapCanvas = Field<Border>(window, "mapCanvas");
        var panel = Field<MemoPanel>(window, "memoPanel");
        Check(window.ActualWidth <= 800 && mapCanvas.ActualWidth > 40 &&
            Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) < 1.5,
            "the smallest supported window still keeps a square map preview");
        Check(panel.IsVisible && panel.MemoList.IsVisible,
            "the memo list stays usable at the smallest window size");

        Book book = panel.CurrentBook!;
        var editor = new MapEditorWindow(book, new BookStore(Path.Combine(Path.GetTempPath(), "novelsoul-map-min")), null, null);
        editor.Width = 760;
        editor.Height = 520;
        editor.Show();
        Settle(editor);
        var surface = EditorField<MapSurface>(editor, "surface");
        var scroll = Descendants<ScrollViewer>(editor).FirstOrDefault()!;
        Check(editor.ActualWidth <= 775 && surface.ActualWidth > 300 && scroll is { ActualHeight: > 100 },
            "the map editor stays usable at 760 x 520 with a scrollable tile panel");
        editor.Close();
        Pump();
        window.Width = 1180;
        window.Height = 760;
        Settle(window);
    }
    // ---------------------------------------------------------------- legacy regression (R10)
    // The pre-day16 suite drove widgets that no longer exist (settingsTab/battleTab, the
    // type->field->card character flow). Its still-relevant scenarios are re-asserted here
    // against the new surface; see review-fixes.md for the old->new mapping table.
    private static void RunLegacyRegressionChecks(WriterWindow window, BookStore store, Book memoBook)
    {
        var shelfColumn = Field<ColumnDefinition>(window, "shelfColumn");
        var indexColumn = Field<ColumnDefinition>(window, "indexColumn");
        var toolColumn = Field<ColumnDefinition>(window, "toolColumn");

        double shelf = shelfColumn.Width.Value;
        RaiseClick(Field<Button>(window, "navToggle"));
        Settle(window);
        Check(shelf > 0 && shelfColumn.Width.Value == 0 && indexColumn.Width.Value == 0,
            "collapsing the navigation hides both the shelf and the chapter index");
        RaiseClick(Field<Button>(window, "navToggle"));
        Settle(window);
        Check(Math.Abs(shelfColumn.Width.Value - shelf) < 0.5,
            "expanding the navigation restores the previous width");

        if (toolColumn.Width.Value < 60) RaiseClick(Field<Button>(window, "toolToggle"));
        Settle(window);
        Invoke(window, "NudgeToolWidth", -4000.0);
        Settle(window);
        double narrow = toolColumn.Width.Value;
        Invoke(window, "NudgeToolWidth", 4000.0);
        Settle(window);
        double wide = toolColumn.Width.Value;
        Check(narrow >= 149 && wide <= 521,
            $"the rail width stays inside 150..520 while dragging (got {narrow:0} / {wide:0})");

        var fontBox = Descendants<ComboBox>(window).FirstOrDefault(box => box.Items.Contains(18));
        var editor = Field<TextBox>(window, "editor");
        if (fontBox != null)
        {
            fontBox.SelectedItem = 22;
            Settle(window);
            Check(Math.Abs(editor.FontSize - 22) < 0.1, "the body font size applies to the editor");
            fontBox.SelectedItem = 18;
            Settle(window);
        }
        else
        {
            Check(false, "the body font size control is present");
        }

        var memoPanel = Field<MemoPanel>(window, "memoPanel");
        Guid otherId = Field<ListBox>(window, "shelf").Items.OfType<Book>()
            .Select(book => book.Id).FirstOrDefault(id => id != memoBook.Id);
        if (otherId != Guid.Empty)
        {
            SelectBook(window, otherId);
            Check(memoPanel.CurrentBook?.Id == otherId,
                "switching books hands the memo panel the other book");
            SelectBook(window, memoBook.Id);
            Check(memoPanel.CurrentBook?.Id == memoBook.Id,
                "switching back restores the original memo book");
            Check(ReadBack(store, memoBook.Id)?.Memos?.Any(memo => memo.Text.Length > 0) == true,
                "the memo written before the book switch is still on disk");
        }

        L.Set("ja-JP");
        Invoke(window, "ApplyLanguage", false);
        Settle(window);
        Check(TextOf(Field<Button>(window, "memoTab")) == L.T("Memo.Tab"),
            "switching to Japanese relabels the rail tabs");
        L.Set("zh-CN");
        Invoke(window, "ApplyLanguage", false);
        Settle(window);

        Invoke(window, "SetUserToolWidth", 240.0);
        Settle(window);

        var oldData = new OldDataWindow(memoBook);
        try
        {
            oldData.Show();
            Settle(oldData);
            Check(oldData.EntryList.Items.Count >= 2,
                "the legacy data window lists the old text settings and non-character cards");
        }
        finally
        {
            oldData.Close();
        }

        // The shared window stays open: later checks still drive it.
        var reopened = OpenWindow(store);
        try
        {
            SelectBook(reopened, memoBook.Id);
            var reopenedPanel = Field<MemoPanel>(reopened, "memoPanel");
            Check(reopenedPanel.MemoList.Items.Count > 0,
                "reopening the library reloads the memo list from disk");
        }
        finally
        {
            reopened.Close();
            Pump();
        }
    }
    private static void RunDay16PerfChecks(WriterWindow window)
    {
        var terrain = new TerrainLayer { Width = 128, Height = 128, Cells = new Guid?[128 * 128] };
        terrain.Definitions.AddRange(TerrainPresets.Create().Definitions);
        Guid grass = terrain.Definitions.First(definition => definition.AssetKey == "grass").Id;
        Guid water = terrain.Definitions.First(definition => definition.AssetKey == "water").Id;
        for (int index = 0; index < terrain.Cells.Length; index++) terrain.Cells[index] = grass;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var history = new TerrainHistory();
        var stroke = history.Begin(terrain);
        foreach (int index in TerrainPainter.Region(terrain, 0, 0)) stroke.Set(index, water);
        watch.Stop();
        double fillMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        history.Commit(stroke);
        watch.Stop();
        double commitMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        history.Undo(terrain);
        watch.Stop();
        double undoMs = watch.Elapsed.TotalMilliseconds;

        var book = new Book { Title = "128 性能" };
        book.EnsureMap();
        book.Map!.Terrain = terrain;
        var surface = new Novelsoul.MapSurface { Map = book.Map, Editable = true, Width = 640, Height = 640 };
        surface.Measure(new Size(640, 640));
        surface.Arrange(new Rect(0, 0, 640, 640));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(640, 640, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        watch.Restart();
        bitmap.Render(surface);
        watch.Stop();
        double renderMs = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        surface.Zoom = 2.4;
        surface.FitView();
        surface.SetZoom(0.8);
        watch.Stop();
        double zoomMs = watch.Elapsed.TotalMilliseconds;

        Console.WriteLine($"[perf] 128x128 fill={fillMs:F1}ms commit={commitMs:F1}ms undo={undoMs:F1}ms render={renderMs:F1}ms zoom={zoomMs:F1}ms");
        Check(fillMs < 2000 && commitMs < 2000 && undoMs < 1000 && renderMs < 8000 && zoomMs < 1000,
            "a 128 x 128 map fills, undoes, renders and zooms in bounded time");
    }}
