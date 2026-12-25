using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Larger map editor. It edits a private clone and only replaces <see cref="Book.Map"/> when the
/// atomic save succeeds, so a locked file or invalid link never destroys the existing map. Marker
/// edits and terrain edits share the window but never rewrite each other's fields.
/// </summary>
public sealed class MapEditorWindow : Window
{
    private readonly Book book;
    private readonly BookStore store;
    private readonly MapTemplateStore templateStore;
    private readonly Action? saved;
    private readonly Action<Guid>? openCard;
    private readonly Action<Guid>? openCodex;
    private readonly Action<Guid, Guid>? openTimelineForMarker;
    private readonly NovelMap rootDraft;
    private NovelMap draft;
    private Guid activeMapId;
    private readonly Dictionary<Guid, TerrainHistory> historiesByMap = new();
    private readonly HashSet<Guid> mapsWithInitialTerrain = new();
    private readonly HashSet<Guid> mapsWithTouchedTerrain = new();
    private readonly MapSurface surface = new() { Editable = true };
    private readonly Border mapFrame = new();
    private readonly Border breadcrumbBorder = new();
    private readonly WrapPanel breadcrumbPanel = new();
    private readonly TextBlock depthBadge = new();
    private readonly TextBox nameBox = new(), notesBox = new(), customIconBox = new();
    private readonly TextBox terrainNameBox = new(), terrainColorBox = new();
    private readonly ComboBox kindBox = new(), cardBox = new(), memoBox = new(), brushSizeBox = new(), replaceBox = new();
    private readonly TextBlock customIconLabel = new(), statusText = new(), selectedTitle = new(), terrainUsage = new();
    private readonly LocalizedWindow localizer = new();
    private readonly Button deleteButton = new(), openCardButton = new(), openCodexButton = new(), openTimelineButton = new(), enterSubMapButton = new(), removeSubMapButton = new(), saveButton = new(), addButton = new();
    private readonly Button markerModeButton = new(), terrainModeButton = new();
    private readonly Button brushButton = new(), eraserButton = new(), fillButton = new();
    private readonly Button rectangleButton = new(), lineButton = new(), eyedropperButton = new(), selectButton = new();
    private readonly Button brushShapeButton = new(), rightClickModeButton = new();
    private readonly Button undoButton = new(), redoButton = new(), deleteTerrainButton = new(), replaceButton = new();
    private readonly Button templatesButton = new(), saveTemplateButton = new(), resizeButton = new(), exportPngButton = new(), aiPlanButton = new();
    private readonly Button zoomOutButton = new(), zoomInButton = new(), fitViewButton = new();
    private readonly TextBlock zoomLabel = new(), panHint = new();
    private readonly CheckBox gridButton = new();
    private readonly WrapPanel terrainToolbar = new();
    private readonly Border terrainToolbarBorder = new();
    private readonly Grid terrainToolbarHost = new();
    private readonly StackPanel markerPanel = new(), terrainPanel = new(), terrainList = new();
    private readonly Expander terrainAdvancedExpander = new();
    private readonly StackPanel assetPanel = new(), tilePanel = new();
    private readonly WrapPanel assetBar = new();
    private readonly WrapPanel markerPalette = new();
    private readonly Dictionary<MapMarkerKind, Button> markerPaletteButtons = new();
    private readonly Dictionary<string, Button> assetButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> tileButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBlock assetHint = new();
    private readonly Button rotateAssetButton = new();
    private readonly List<KindChoice> kinds;
    private readonly List<CardChoice> cards = new();
    private readonly List<MemoChoice> memos = new();
    private readonly List<BrushChoice> brushSizes = new();
    private readonly List<ReplaceChoice> replaceChoices = new();
    private readonly bool hadTerrainAtOpen;
    private MapMarker? selected;
    private Guid? selectedTerrainId;
    private MapMarkerKind? armedMarkerKind;
    private bool loading, changed, forceClose, terrainMode, terrainTouched;

    /// <summary>True when the draft differs from the saved map; used by the main window prompt.</summary>
    public bool HasUnsavedChanges => changed;

    /// <summary>Raised after the map was committed to the book and saved successfully.</summary>
    public event Action? MapSaved;
    internal MapMarker? SelectedMarker => selected;
    internal NovelMap Draft => draft;
    internal NovelMap RootDraft => rootDraft;
    internal Guid ActiveMapId => activeMapId;
    internal int ActiveDepth => rootDraft.GetDepth(activeMapId);
    internal WrapPanel BreadcrumbPanel => breadcrumbPanel;
    internal bool TerrainEdited => terrainTouched;
    internal Func<bool>? ConfirmDiscard { get; set; }
    internal Func<bool>? ConfirmApplyTemplate { get; set; }
    internal Func<MapMarker, int, SubMapCreateSpec?>? CreateSubMapPrompt { get; set; }
    internal Action? AiPlanRequested { get; set; }
    internal Button AiPlanButton => aiPlanButton;
    internal bool CanCreateSubMapFromSelected =>
        selected != null && ActiveDepth < NovelMap.MaxHierarchyDepth &&
        (selected.ChildMapId == null || rootDraft.FindSubMap(selected.ChildMapId.Value) == null);
    internal Func<string, bool>? ConfirmRemoveSubMap { get; set; }
    internal Func<string, bool>? ConfirmDeleteMarker { get; set; }

    internal MapEditorWindow(Book book, BookStore store, Action? saved, Action<Guid>? openCard, Action<Guid>? openCodex = null, Action<Guid, Guid>? openTimelineForMarker = null)
    {
        this.book = book;
        this.store = store;
        templateStore = new MapTemplateStore(store.MapTemplateRoot);
        this.saved = saved;
        this.openCard = openCard;
        this.openCodex = openCodex;
        this.openTimelineForMarker = openTimelineForMarker;
        rootDraft = book.Map?.Clone() ?? new NovelMap();
        draft = rootDraft;
        activeMapId = rootDraft.Id;
        historiesByMap[rootDraft.Id] = surface.History;
        if (rootDraft.Terrain != null) mapsWithInitialTerrain.Add(rootDraft.Id);
        if (rootDraft.SubMaps != null)
        {
            foreach (var sub in rootDraft.SubMaps)
                if (sub?.Map?.Terrain != null) mapsWithInitialTerrain.Add(sub.Id);
        }
        hadTerrainAtOpen = rootDraft.Terrain != null;
        Title = T("M.Title", book.Title);
        Width = 1020; Height = 700; MinWidth = 760; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ColorBrush(0xF4F3EC);
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI"); FontSize = 14;
        UseLayoutRounding = true;

        kinds = MapIcons.All.Select(kind => new KindChoice(kind, MapIcons.Label(kind))).ToList();
        Build();
        RefreshBreadcrumbs();
        SetMode(false);
        SelectMarker(draft.Markers.FirstOrDefault());
    }

    private void Build()
    {
        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var title = new TextBlock
        {
            Text = T("M.Header"), FontSize = 19, FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        header.Children.Add(title);

        var headerActions = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(headerActions, 1);
        header.Children.Add(headerActions);

        StyleModeButton(markerModeButton, T("M.Mode.Marker"), T("M.Mode.MarkerAutomation"), () => SetMode(false));
        StyleModeButton(terrainModeButton, T("M.Mode.Terrain"), T("M.Mode.TerrainAutomation"), () => SetMode(true));
        headerActions.Children.Add(markerModeButton);
        headerActions.Children.Add(terrainModeButton);

        addButton.Content = T("M.AddMarker");
        addButton.Padding = new Thickness(9, 4, 9, 4);
        addButton.Margin = new Thickness(6, 1, 0, 1);
        addButton.Click += (_, _) => AddMarker(null, null);
        addButton.SetValue(AutomationProperties.NameProperty, T("M.AddMarkerAutomation"));
        headerActions.Children.Add(addButton);

        deleteButton.Content = T("M.DeleteMarker");
        deleteButton.Padding = new Thickness(9, 4, 9, 4);
        deleteButton.Margin = new Thickness(4, 1, 0, 1);
        deleteButton.Click += (_, _) => DeleteSelected();
        deleteButton.SetValue(AutomationProperties.NameProperty, T("M.DeleteMarkerAutomation"));
        headerActions.Children.Add(deleteButton);

        StyleHeaderTool(templatesButton, T("M.Tpl.Open"), OpenTemplateDialog);
        StyleHeaderTool(saveTemplateButton, T("M.Tpl.SaveAs"), OpenSaveTemplateDialog);
        StyleHeaderTool(resizeButton, T("M.ResizeCanvas"), OpenResizeDialog);
        StyleHeaderTool(exportPngButton, T("M.ExportPng"), ExportPngDialog);
        StyleHeaderTool(aiPlanButton, T("Ai22.Panel.MapPlan"), () => AiPlanRequested?.Invoke());
        headerActions.Children.Add(templatesButton);
        headerActions.Children.Add(saveTemplateButton);
        headerActions.Children.Add(resizeButton);
        headerActions.Children.Add(exportPngButton);
        headerActions.Children.Add(aiPlanButton);

        root.Children.Add(header);

        breadcrumbBorder.Background = ColorBrush(0xF8F7F0);
        breadcrumbBorder.BorderBrush = Theme("Line");
        breadcrumbBorder.BorderThickness = new Thickness(1);
        breadcrumbBorder.CornerRadius = new CornerRadius(3);
        breadcrumbBorder.Padding = new Thickness(7, 3, 7, 3);
        breadcrumbBorder.Margin = new Thickness(0, 0, 0, 6);
        var crumbDock = new DockPanel { LastChildFill = true };
        depthBadge.Foreground = Theme("Muted");
        depthBadge.FontSize = 11.5;
        depthBadge.VerticalAlignment = VerticalAlignment.Center;
        depthBadge.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(depthBadge, Dock.Right);
        crumbDock.Children.Add(depthBadge);
        breadcrumbPanel.Orientation = Orientation.Horizontal;
        breadcrumbPanel.VerticalAlignment = VerticalAlignment.Center;
        crumbDock.Children.Add(breadcrumbPanel);
        breadcrumbBorder.Child = crumbDock;
        Grid.SetRow(breadcrumbBorder, 1);
        root.Children.Add(breadcrumbBorder);

        var toolbarBorder = terrainToolbarBorder;
        toolbarBorder.Background = ColorBrush(0xF0EFE6);
        toolbarBorder.BorderBrush = Theme("Line");
        toolbarBorder.BorderThickness = new Thickness(1);
        toolbarBorder.Margin = new Thickness(0, 0, 0, 8);
        toolbarBorder.IsHitTestVisible = false;
        terrainToolbar.Margin = new Thickness(7, 5, 7, 5);
        terrainToolbar.Orientation = Orientation.Horizontal;
        terrainToolbarHost.Children.Add(toolbarBorder);
        terrainToolbarHost.Children.Add(terrainToolbar);
        terrainToolbarHost.Visibility = Visibility.Collapsed;
        Grid.SetRow(terrainToolbarHost, 2);
        root.Children.Add(terrainToolbarHost);
        BuildTerrainToolbar();

        var body = new Grid();
        Grid.SetRow(body, 3); root.Children.Add(body);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });

        mapFrame.Background = ColorBrush(0xFBFAF3);
        mapFrame.BorderBrush = Theme("Line");
        mapFrame.BorderThickness = new Thickness(1);
        mapFrame.Margin = new Thickness(0, 0, 12, 0);
        body.Children.Add(mapFrame);

        var info = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xFF, 0xFD, 0xF8)),
            BorderBrush = Theme("Line"), BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(8, 5, 8, 5), VerticalAlignment = VerticalAlignment.Bottom
        };
        var infoPanel = new DockPanel();
        selectedTitle.FontWeight = FontWeights.SemiBold;
        selectedTitle.Foreground = Theme("Accent");
        selectedTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        var coordinates = new TextBlock
        {
            Foreground = Theme("Muted"), FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis
        };
        coordinates.Text = T("M.Coordinates");
        DockPanel.SetDock(coordinates, Dock.Bottom);
        infoPanel.Children.Add(coordinates);
        infoPanel.Children.Add(selectedTitle);
        info.Child = infoPanel;
        var mapLayer = new Grid();
        mapFrame.Child = mapLayer;
        mapLayer.Children.Add(surface);
        mapLayer.Children.Add(info);
        mapLayer.Children.Add(BuildViewBar());
        surface.MarkerClicked += marker => SelectMarker(marker);
        surface.MarkerDoubleClicked += marker => EnterOrCreateSubMap(marker);
        surface.MarkerContextRequested += (marker, _) => ShowMarkerContextMenu(marker);
        surface.MarkerMoved += _ => UpdateCoordinateText();
        surface.EmptyClicked += (x, y) => AddMarker(x, y, armedMarkerKind);
        surface.AssetDropped += (asset, x, y, _) => AddMarker(x, y, asset.MarkerKind);
        surface.MarkerKindDropped += (kind, x, y) => AddMarker(x, y, kind);
        surface.TerrainEdited += OnTerrainEdited;
        surface.MarkersChanged += OnMarkersChanged;
        surface.HistoryChanged += UpdateHistoryButtons;
        surface.ViewChanged += UpdateZoomLabel;
        surface.FocusCellChanged += _ => UpdateTerrainInfo();
        surface.HoverCellChanged += _ => UpdateTerrainInfo();
        surface.TerrainPicked += OnTerrainPicked;
        surface.StatusChanged += text =>
        {
            statusText.Text = text;
            if (terrainMode) UpdateTerrainInfo();
        };

        var side = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel();
        side.Content = panel;
        Grid.SetColumn(side, 1);
        body.Children.Add(side);

        panel.Children.Add(assetPanel);
        panel.Children.Add(tilePanel);
        panel.Children.Add(markerPanel);
        panel.Children.Add(terrainPanel);
        BuildAssetPanel();
        BuildTilePanel();
        BuildMarkerPanel();
        BuildTerrainPanel();

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        Grid.SetRow(footer, 4); root.Children.Add(footer);
        statusText.Foreground = Theme("Muted"); statusText.TextWrapping = TextWrapping.Wrap;
        statusText.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(statusText);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);
        saveButton.Content = T("M.SaveMap");
        saveButton.Padding = new Thickness(14, 6, 14, 6);
        saveButton.Click += (_, _) => SaveMap();
        saveButton.SetValue(AutomationProperties.NameProperty, T("M.SaveMap"));
        actions.Children.Add(saveButton);
        var cancel = MakeButton(T("M.Cancel"), Close);
        cancel.Padding = new Thickness(14, 6, 14, 6);
        cancel.SetValue(AutomationProperties.NameProperty, T("M.CancelAutomation"));
        actions.Children.Add(cancel);

        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Closing += (_, e) =>
        {
            surface.FinishPendingStroke();
            if (forceClose || !changed) return;
            bool leave = ConfirmDiscard != null
                ? ConfirmDiscard()
                : MessageBox.Show(this, T("M.DiscardPrompt"), T("W.EditMap"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            if (!leave) e.Cancel = true;
        };
        localizer.Capture(this);
        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) => Localization.Changed -= OnLanguageChanged;
        statusText.Text = T("M.StatusReady");
        UpdateButtons();
    }

    private void BuildTerrainToolbar()
    {
        StyleToolButton(brushButton, T("M.Tool.Brush"), T("M.Tool.BrushAutomation"), T("M.Tool.BrushHelp"),
            TerrainTool.Brush, () => SetTerrainTool(TerrainTool.Brush));
        StyleToolButton(eraserButton, T("M.Tool.Eraser"), T("M.Tool.EraserAutomation"), T("M.Tool.EraserHelp"),
            TerrainTool.Eraser, () => SetTerrainTool(TerrainTool.Eraser));
        StyleToolButton(fillButton, T("M.Tool.Fill"), T("M.Tool.FillAutomation"), T("M.Tool.FillHelp"),
            TerrainTool.Fill, () => SetTerrainTool(TerrainTool.Fill));
        StyleToolButton(rectangleButton, T("M.Tool.Rectangle"), T("M.Tool.RectangleAutomation"),
            T("M.Tool.RectangleHelp"), TerrainTool.Rectangle, () => SetTerrainTool(TerrainTool.Rectangle));
        StyleToolButton(lineButton, T("M.Tool.Line"), T("M.Tool.LineAutomation"),
            T("M.Tool.LineHelp"), TerrainTool.Line, () => SetTerrainTool(TerrainTool.Line));
        StyleToolButton(eyedropperButton, T("M.Tool.Eyedropper"), T("M.Tool.EyedropperAutomation"),
            T("M.Tool.EyedropperHelp"), TerrainTool.Eyedropper, () => SetTerrainTool(TerrainTool.Eyedropper));
        StyleToolButton(selectButton, T("M.Tool.Select"), T("M.Tool.SelectAutomation"), T("M.Tool.SelectHelp"),
            TerrainTool.Select, () => SetTerrainTool(TerrainTool.Select));
        foreach (var button in new[] { brushButton, eraserButton, fillButton, rectangleButton, lineButton, eyedropperButton, selectButton })
            terrainToolbar.Children.Add(button);

        terrainToolbar.Children.Add(new TextBlock
        {
            Text = T("M.BrushSize"), Foreground = Theme("Muted"), Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        brushSizes.Add(new BrushChoice(1, T("M.BrushSize1")));
        brushSizes.Add(new BrushChoice(3, T("M.BrushSize3")));
        brushSizes.Add(new BrushChoice(5, T("M.BrushSize5")));
        brushSizes.Add(new BrushChoice(7, T("M.BrushSize7")));
        brushSizeBox.ItemsSource = brushSizes;
        brushSizeBox.DisplayMemberPath = nameof(BrushChoice.Label);
        brushSizeBox.SelectedIndex = 0;
        brushSizeBox.Width = 78;
        brushSizeBox.Margin = new Thickness(0, 0, 6, 0);
        brushSizeBox.SelectionChanged += (_, _) =>
        {
            if (brushSizeBox.SelectedItem is BrushChoice choice) surface.BrushSize = choice.Size;
        };
        brushSizeBox.SetValue(AutomationProperties.NameProperty, T("M.BrushAutomation"));
        terrainToolbar.Children.Add(brushSizeBox);

        brushShapeButton.Padding = new Thickness(8, 3, 8, 3);
        brushShapeButton.Margin = new Thickness(0, 0, 6, 0);
        brushShapeButton.Background = ColorBrush(0xF7F6EF);
        brushShapeButton.BorderBrush = Theme("Line");
        brushShapeButton.BorderThickness = new Thickness(1);
        brushShapeButton.SetValue(AutomationProperties.NameProperty, T("M.BrushShapeAutomation"));
        brushShapeButton.Click += (_, _) => ToggleBrushShape();
        UpdateBrushShapeButton();
        terrainToolbar.Children.Add(brushShapeButton);

        rightClickModeButton.Padding = new Thickness(8, 3, 8, 3);
        rightClickModeButton.Margin = new Thickness(0, 0, 6, 0);
        rightClickModeButton.Background = ColorBrush(0xF7F6EF);
        rightClickModeButton.BorderBrush = Theme("Line");
        rightClickModeButton.BorderThickness = new Thickness(1);
        rightClickModeButton.SetValue(AutomationProperties.NameProperty, T("M.RightClickModeAutomation"));
        rightClickModeButton.Click += (_, _) => ToggleRightClickAction();
        UpdateRightClickButton();
        terrainToolbar.Children.Add(rightClickModeButton);

        undoButton.Content = T("M.Undo");
        undoButton.Padding = new Thickness(9, 3, 9, 3);
        undoButton.Margin = new Thickness(2, 0, 2, 0);
        undoButton.Click += (_, _) => surface.Undo();
        undoButton.SetValue(AutomationProperties.NameProperty, T("M.UndoAutomation"));
        terrainToolbar.Children.Add(undoButton);

        redoButton.Content = T("M.Redo");
        redoButton.Padding = new Thickness(9, 3, 9, 3);
        redoButton.Margin = new Thickness(2, 0, 4, 0);
        redoButton.Click += (_, _) => surface.Redo();
        redoButton.SetValue(AutomationProperties.NameProperty, T("M.RedoAutomation"));
        terrainToolbar.Children.Add(redoButton);

        UpdateToolVisuals();
        UpdateHistoryButtons();
    }

    private Border BuildViewBar()
    {
        var bar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xFB, 0xFA, 0xF3)),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 3, 5, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6)
        };
        var content = new StackPanel();
        var row = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        Button ZoomButton(Button button, string label, string automation, Action action)
        {
            button.Content = label;
            button.Width = 26;
            button.Height = 24;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 0, 2, 0);
            button.Click += (_, _) => action();
            button.SetValue(AutomationProperties.NameProperty, automation);
            return button;
        }

        row.Children.Add(ZoomButton(zoomOutButton, "−", T("M.ZoomOut"), surface.ZoomOut));
        zoomLabel.Text = T("M.ZoomValue", 100);
        zoomLabel.MinWidth = 54;
        zoomLabel.TextAlignment = TextAlignment.Center;
        zoomLabel.VerticalAlignment = VerticalAlignment.Center;
        zoomLabel.FontSize = 12;
        row.Children.Add(zoomLabel);
        row.Children.Add(ZoomButton(zoomInButton, "+", T("M.ZoomIn"), surface.ZoomIn));

        fitViewButton.Content = T("M.FitView");
        fitViewButton.Padding = new Thickness(7, 2, 7, 2);
        fitViewButton.Margin = new Thickness(4, 0, 3, 0);
        fitViewButton.Click += (_, _) =>
        {
            surface.FitView();
            UpdateZoomLabel();
        };
        fitViewButton.SetValue(AutomationProperties.NameProperty, T("M.FitViewAutomation"));
        row.Children.Add(fitViewButton);

        gridButton.Content = T("M.Grid");
        gridButton.IsChecked = true;
        gridButton.Margin = new Thickness(2, 0, 0, 0);
        gridButton.FontSize = 12;
        gridButton.VerticalAlignment = VerticalAlignment.Center;
        gridButton.Checked += (_, _) => surface.ShowGrid = true;
        gridButton.Unchecked += (_, _) => surface.ShowGrid = false;
        gridButton.SetValue(AutomationProperties.NameProperty, T("M.GridAutomation"));
        row.Children.Add(gridButton);

        content.Children.Add(row);
        panHint.Text = T("M.PanHint");
        panHint.Foreground = Theme("Muted");
        panHint.FontSize = 10.5;
        panHint.TextWrapping = TextWrapping.Wrap;
        panHint.Margin = new Thickness(1, 2, 1, 0);
        content.Children.Add(panHint);
        bar.Child = content;
        surface.ShowGrid = true;
        return bar;
    }

    private void UpdateZoomLabel()
    {
        zoomLabel.Text = T("M.ZoomValue", (int)Math.Round(surface.Zoom * 100));
    }

    private void BuildTilePanel()
    {
        tilePanel.Visibility = Visibility.Collapsed;
        tilePanel.Margin = new Thickness(0, 0, 0, 8);
        tilePanel.Children.Add(SectionLabel(T("M.TileSection")));
        tileButtons.Clear();
        var wrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        string[] paletteKeys =
        {
            TileSet.Grass, TileSet.Water, TileSet.Sand, TileSet.MudRoad,
            TileSet.Rock, TileSet.Forest, TileSet.Building, TileSet.Snow
        };
        foreach (string key in paletteKeys)
        {
            var tile = TileSet.Find(key);
            if (tile == null) continue;
            var image = new Image
            {
                Source = TileSet.Thumbnail(tile.Key, 24), Width = 24, Height = 24, Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            var caption = new TextBlock
            {
                Text = TileLabel(tile.Key), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0)
            };
            var content = new StackPanel();
            content.Children.Add(image);
            content.Children.Add(caption);
            var button = new Button
            {
                Content = content, Width = 74, Height = 50, Padding = new Thickness(3, 4, 3, 3),
                Margin = new Thickness(0, 0, 4, 4), Background = ColorBrush(0xFBFAF3),
                BorderBrush = Theme("Line"), BorderThickness = new Thickness(1),
                ToolTip = TileLabel(tile.Key), Tag = tile.Key
            };
            button.SetValue(AutomationProperties.NameProperty, TileLabel(tile.Key));
            button.Click += (_, _) => SelectTileArt(tile);
            tileButtons[tile.Key] = button;
            wrap.Children.Add(button);
        }
        tilePanel.Children.Add(wrap);
    }

    private string TileLabel(string key) => key switch
    {
        TileSet.Grass => T("M.Terrain.Preset.Land"),
        TileSet.Water => T("M.Terrain.Preset.Water"),
        TileSet.Sand => T("M.Terrain.Preset.Sand"),
        TileSet.MudRoad => T("M.Terrain.Preset.Road"),
        TileSet.Rock => T("M.Terrain.Preset.Rock"),
        TileSet.Forest => T("M.Terrain.Preset.Forest"),
        TileSet.Building => T("M.Terrain.Preset.Building"),
        TileSet.Snow => T("M.Terrain.Preset.Snow"),
        _ when key.StartsWith("road-", StringComparison.Ordinal) => T("M.Road"),
        _ => T("M.Shore")
    };

    private void SelectTileArt(TileArt tile)
    {
        if (!terrainMode) SetMode(true);
        EnsureTerrain();
        if (draft.Terrain is not { } terrain) return;
        string baseKey = tile.Family switch
        {
            "road" => TileSet.MudRoad,
            "shore" => TileSet.Water,
            _ => tile.Key
        };
        var definition = terrain.Definitions.FirstOrDefault(item =>
            string.Equals(TileSet.ResolveBase(item), baseKey, StringComparison.OrdinalIgnoreCase));
        if (definition == null)
        {
            definition = new TerrainDefinition
            {
                Name = UniqueTerrainName(TileLabel(baseKey)),
                Color = baseKey switch
                {
                    TileSet.Water => "#C9DEE6",
                    TileSet.Sand => "#F1E4C3",
                    TileSet.MudRoad => "#D9C9A8",
                    TileSet.Rock => "#D9D2C5",
                    TileSet.Forest => "#CFE0CD",
                    TileSet.Building => "#E6D2D8",
                    TileSet.Snow => "#EDF2F4",
                    _ => "#E7E3CF"
                },
                AssetKey = baseKey
            };
            terrain.Definitions.Add(definition);
            TouchTerrain();
            RefreshTerrainList();
        }
        SelectTerrain(definition.Id);
        SetTerrainTool(TerrainTool.Brush);
        statusText.Text = T("M.Terrain.Selected", definition.Name);
    }

    private void BuildAssetPanel()
    {
        assetPanel.Visibility = Visibility.Collapsed;
        assetPanel.Children.Add(SectionLabel(T("M.WaterStamps")));
        assetHint.Text = T("M.WaterStampsHint");
        assetHint.Foreground = Theme("Muted");
        assetHint.FontSize = 11;
        assetHint.TextWrapping = TextWrapping.Wrap;
        assetHint.Margin = new Thickness(0, 0, 0, 5);
        assetPanel.Children.Add(assetHint);
        assetBar.Orientation = Orientation.Horizontal;
        assetBar.Margin = new Thickness(0, 0, 0, 4);
        assetButtons.Clear();
        foreach (var asset in MapAssets.All.Where(item => item.IsTerrain))
        {
            var image = new Image
            {
                Source = PixelArt.Thumbnail(asset.Pixels, 24),
                Width = 24,
                Height = 24,
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            var caption = new TextBlock
            {
                Text = asset.DisplayName,
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            var content = new StackPanel();
            content.Children.Add(image);
            content.Children.Add(caption);
            var button = new Button
            {
                Content = content,
                Width = 74,
                Height = 50,
                Padding = new Thickness(3, 4, 3, 3),
                Margin = new Thickness(0, 0, 4, 4),
                Background = ColorBrush(0xFBFAF3),
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(1),
                ToolTip = asset.DisplayName,
                Tag = asset.Id
            };
            AutomationProperties.SetName(button, T("M.AssetAutomation", asset.DisplayName));
            button.Click += (_, _) => ArmAsset(asset);
            Point pressedAt = default;
            bool pressed = false;
            button.PreviewMouseLeftButtonDown += (_, e) =>
            {
                pressedAt = e.GetPosition(button);
                pressed = true;
            };
            button.PreviewMouseMove += (_, e) =>
            {
                if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                if ((e.GetPosition(button) - pressedAt).Length < 6) return;
                pressed = false;
                EnsureWaterTerrainSelected();
                var data = new DataObject();
                data.SetData(MapAssets.DragFormat, asset.Id);
                DragDrop.DoDragDrop(button, data, DragDropEffects.Copy);
            };
            button.PreviewMouseLeftButtonUp += (_, _) => pressed = false;
            assetButtons[asset.Id] = button;
            assetBar.Children.Add(button);
        }
        assetPanel.Children.Add(assetBar);
        rotateAssetButton.Content = T("M.AssetRotate");
        rotateAssetButton.Padding = new Thickness(8, 3, 8, 3);
        rotateAssetButton.HorizontalAlignment = HorizontalAlignment.Left;
        rotateAssetButton.SetValue(AutomationProperties.NameProperty, T("M.AssetRotateAutomation"));
        rotateAssetButton.Click += (_, _) => RotateArmedAsset();
        assetPanel.Children.Add(rotateAssetButton);
        assetPanel.Margin = new Thickness(0, 0, 0, 10);
    }

    private void RotateArmedAsset()
    {
        surface.AssetRotation = (surface.AssetRotation + 1) % 4;
        statusText.Text = T("M.AssetRotated", surface.AssetRotation * 90);
    }

    private void EnsureWaterTerrainSelected()
    {
        EnsureTerrain();
        if (draft.Terrain is not { } terrain) return;
        var water = terrain.Definitions.FirstOrDefault(item =>
            string.Equals(TileSet.ResolveBase(item), TileSet.Water, StringComparison.OrdinalIgnoreCase));
        if (water == null)
        {
            water = new TerrainDefinition
            {
                Name = UniqueTerrainName(T("M.Terrain.Preset.Water")),
                Color = "#C9DEE6",
                AssetKey = TileSet.Water
            };
            terrain.Definitions.Add(water);
            TouchTerrain();
            RefreshTerrainList();
        }
        SelectTerrain(water.Id);
    }

    private void ArmAsset(MapAsset asset)
    {
        bool arming = surface.ArmedAsset?.Id != asset.Id;
        if (arming && asset.IsTerrain) EnsureWaterTerrainSelected();
        surface.ArmedAsset = arming ? asset : null;
        UpdateAssetSelection();
        statusText.Text = surface.ArmedAsset == null
            ? T("M.AssetDisarmed")
            : T("M.AssetArmed", asset.DisplayName);
    }

    private void UpdateAssetSelection()
    {
        string? armedId = surface.ArmedAsset?.Id;
        foreach (var pair in assetButtons)
        {
            bool active = armedId != null && string.Equals(pair.Key, armedId, StringComparison.OrdinalIgnoreCase);
            pair.Value.Background = active ? ColorBrush(0xDEE8DA) : ColorBrush(0xFBFAF3);
            pair.Value.BorderBrush = active ? Theme("Accent") : Theme("Line");
            pair.Value.BorderThickness = new Thickness(active ? 2 : 1);
        }
    }

    private void ArmMarkerKind(MapMarkerKind kind)
    {
        armedMarkerKind = armedMarkerKind == kind ? null : kind;
        UpdateMarkerPaletteVisuals();
        if (armedMarkerKind is { } active)
        {
            kindBox.SelectedItem = kinds.FirstOrDefault(choice => choice.Kind == active);
            statusText.Text = T("M.AssetArmed", MapIcons.Label(active));
        }
        else
        {
            statusText.Text = T("M.AssetDisarmed");
        }
    }

    private void UpdateMarkerPaletteVisuals()
    {
        foreach (var pair in markerPaletteButtons)
        {
            bool active = pair.Key == armedMarkerKind;
            pair.Value.Background = active ? ColorBrush(0xDEE8DA) : ColorBrush(0xFBFAF3);
            pair.Value.BorderBrush = active ? Theme("Accent") : Theme("Line");
            pair.Value.BorderThickness = new Thickness(active ? 2 : 1);
        }
    }

    private void BuildMarkerPanel()
    {
        markerPanel.Children.Add(SectionLabel(T("M.MarkerPalette")));
        markerPalette.Orientation = Orientation.Horizontal;
        markerPalette.Margin = new Thickness(0, 0, 0, 4);
        foreach (var kind in MapIcons.BuiltIn)
        {
            var image = new Image
            {
                Source = TileSet.MarkerThumbnail(kind, 24), Width = 24, Height = 24, Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            var caption = new TextBlock
            {
                Text = MapIcons.Label(kind),
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            var content = new StackPanel();
            content.Children.Add(image);
            content.Children.Add(caption);
            var button = new Button
            {
                Content = content, Width = 74, Height = 48, Padding = new Thickness(3, 4, 3, 3),
                Margin = new Thickness(0, 0, 4, 4), Background = ColorBrush(0xFBFAF3),
                BorderBrush = Theme("Line"), BorderThickness = new Thickness(1),
                ToolTip = MapIcons.Label(kind)
            };
            button.SetValue(AutomationProperties.NameProperty, MapIcons.Label(kind));
            button.Click += (_, _) => ArmMarkerKind(kind);
            var capturedKind = kind;
            Point pressedAt = default;
            bool pressed = false;
            button.PreviewMouseLeftButtonDown += (_, e) =>
            {
                pressedAt = e.GetPosition(button);
                pressed = true;
            };
            button.PreviewMouseMove += (_, e) =>
            {
                if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                if ((e.GetPosition(button) - pressedAt).Length < 6) return;
                pressed = false;
                var data = new DataObject();
                data.SetData(MapSurface.MarkerKindDragFormat, capturedKind);
                if (MapAssets.ForMarker(capturedKind) is { } linkedAsset)
                    data.SetData(MapAssets.DragFormat, linkedAsset.Id);
                DragDrop.DoDragDrop(button, data, DragDropEffects.Copy);
            };
            button.PreviewMouseLeftButtonUp += (_, _) => pressed = false;
            markerPaletteButtons[kind] = button;
            markerPalette.Children.Add(button);
        }
        markerPanel.Children.Add(markerPalette);

        markerPanel.Children.Add(SectionLabel(T("M.Icon")));
        kindBox.ItemsSource = kinds;
        kindBox.DisplayMemberPath = nameof(KindChoice.Label);
        kindBox.SelectedIndex = 0;
        kindBox.SelectionChanged += (_, _) => KindChanged();
        kindBox.SetValue(AutomationProperties.NameProperty, T("M.IconAutomation"));
        markerPanel.Children.Add(kindBox);

        customIconLabel.Text = T("M.CustomIconLabel");
        customIconLabel.Foreground = Theme("Muted");
        customIconLabel.Margin = new Thickness(0, 7, 0, 2);
        markerPanel.Children.Add(customIconLabel);
        customIconBox.TextChanged += (_, _) => CustomIconChanged();
        customIconBox.SetValue(AutomationProperties.NameProperty, T("M.CustomIconLabel"));
        markerPanel.Children.Add(customIconBox);

        markerPanel.Children.Add(SectionLabel(T("K.Name")));
        nameBox.TextChanged += (_, _) => NameChanged();
        nameBox.SetValue(AutomationProperties.NameProperty, T("M.NameAutomation"));
        markerPanel.Children.Add(nameBox);

        markerPanel.Children.Add(SectionLabel(T("M.NotesLabel")));
        notesBox.AcceptsReturn = true;
        notesBox.TextWrapping = TextWrapping.Wrap;
        notesBox.Height = 92;
        notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        notesBox.TextChanged += (_, _) => NotesChanged();
        notesBox.SetValue(AutomationProperties.NameProperty, T("M.NotesAutomation"));
        markerPanel.Children.Add(notesBox);

        var subMapRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 2) };
        enterSubMapButton.Content = T("M.SubMap.Enter");
        enterSubMapButton.Padding = new Thickness(8, 4, 8, 4);
        enterSubMapButton.Margin = new Thickness(0, 0, 6, 4);
        enterSubMapButton.Click += (_, _) => { if (selected != null) EnterOrCreateSubMap(selected); };
        enterSubMapButton.SetValue(AutomationProperties.NameProperty, T("M.SubMap.EnterAutomation"));
        subMapRow.Children.Add(enterSubMapButton);

        removeSubMapButton.Content = T("M.SubMap.Remove");
        removeSubMapButton.Padding = new Thickness(8, 4, 8, 4);
        removeSubMapButton.Margin = new Thickness(0, 0, 0, 4);
        removeSubMapButton.Click += (_, _) => { if (selected != null) RemoveSubMapOf(selected); };
        removeSubMapButton.SetValue(AutomationProperties.NameProperty, T("M.SubMap.RemoveAutomation"));
        subMapRow.Children.Add(removeSubMapButton);
        markerPanel.Children.Add(subMapRow);

        markerPanel.Children.Add(SectionLabel(T("M.LinkCodex")));
        memoBox.DisplayMemberPath = nameof(MemoChoice.Label);
        memoBox.SelectionChanged += (_, _) => MemoChanged();
        memoBox.SetValue(AutomationProperties.NameProperty, T("M.LinkCodexAutomation"));
        markerPanel.Children.Add(memoBox);
        openCodexButton.Content = T("M.OpenCodex");
        openTimelineButton.ToolTip = T("M.OpenTimelineTip");
        openCodexButton.Margin = new Thickness(0, 4, 0, 0);
        openCodexButton.Click += (_, _) => OpenLinkedCodex();
        openCodexButton.SetValue(AutomationProperties.NameProperty, T("M.OpenCodexAutomation"));
        markerPanel.Children.Add(openCodexButton);
        openTimelineButton.Content = T("M.OpenTimeline");
        openTimelineButton.Margin = new Thickness(0, 4, 0, 0);
        openTimelineButton.ToolTip = T("M.OpenTimelineTip");
        openTimelineButton.Click += (_, _) =>
        {
            if (selected != null) openTimelineForMarker?.Invoke(activeMapId, selected.Id);
        };
        markerPanel.Children.Add(openTimelineButton);
        RefreshMemoChoices(null);

        markerPanel.Children.Add(SectionLabel(T("M.LinkCard")));
        cards.Add(new CardChoice(null, T("M.NoLink")));
        foreach (var card in (book.Knowledge?.Cards ?? new List<KbCard>()).OrderBy(card => card.Title))
            cards.Add(new CardChoice(card.Id, card.Title));
        cardBox.ItemsSource = cards;
        cardBox.DisplayMemberPath = nameof(CardChoice.Label);
        cardBox.SelectedIndex = 0;
        cardBox.SelectionChanged += (_, _) => CardChanged();
        cardBox.SetValue(AutomationProperties.NameProperty, T("M.LinkAutomation"));
        markerPanel.Children.Add(cardBox);
        var cardHint = new TextBlock
        {
            Text = T("M.LinkHint"),
            Foreground = Theme("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 5)
        };
        markerPanel.Children.Add(cardHint);
        openCardButton.Content = T("M.OpenCard");
        openCardButton.Click += (_, _) => OpenLinkedCard();
        openCardButton.SetValue(AutomationProperties.NameProperty, T("M.OpenCardAutomation"));
        markerPanel.Children.Add(openCardButton);

        var coordinateTitle = new TextBlock
        {
            Text = T("M.TipTitle"), FontWeight = FontWeights.SemiBold, Foreground = Theme("Muted"),
            Margin = new Thickness(0, 14, 0, 4)
        };
        markerPanel.Children.Add(coordinateTitle);
        markerPanel.Children.Add(new TextBlock
        {
            Text = T("M.Tip"),
            Foreground = Theme("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap
        });
    }

    private void BuildTerrainPanel()
    {
        terrainPanel.Visibility = Visibility.Collapsed;
        terrainPanel.Children.Add(SectionLabel(T("M.Terrain.Section")));
        terrainPanel.Children.Add(terrainList);

        var newButton = WideButton(T("M.Terrain.New"), NewTerrain);
        newButton.Margin = new Thickness(0, 4, 0, 6);
        terrainPanel.Children.Add(newButton);

        var advancedContent = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        advancedContent.Children.Add(SectionLabel(T("M.Terrain.NameLabel")));
        terrainNameBox.TextChanged += (_, _) => TerrainNameChanged();
        terrainNameBox.SetValue(AutomationProperties.NameProperty, T("M.Terrain.NameLabel"));
        advancedContent.Children.Add(terrainNameBox);

        advancedContent.Children.Add(SectionLabel(T("M.Terrain.ColorLabel")));
        terrainColorBox.TextChanged += (_, _) => TerrainColorChanged();
        terrainColorBox.SetValue(AutomationProperties.NameProperty, T("M.Terrain.ColorAutomation"));
        advancedContent.Children.Add(terrainColorBox);
        var palette = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (string color in TerrainColors.Palette)
        {
            var swatch = new Button
            {
                Width = 20, Height = 20, Margin = new Thickness(0, 0, 3, 3), Padding = new Thickness(1),
                Background = BrushForColor(color), BorderBrush = Theme("Line"), BorderThickness = new Thickness(1),
                ToolTip = color
            };
            swatch.SetValue(AutomationProperties.NameProperty, color);
            swatch.Click += (_, _) => terrainColorBox.Text = color;
            palette.Children.Add(swatch);
        }
        advancedContent.Children.Add(palette);

        terrainUsage.Foreground = Theme("Muted");
        terrainUsage.FontSize = 11;
        terrainUsage.Margin = new Thickness(0, 2, 0, 4);
        advancedContent.Children.Add(terrainUsage);

        advancedContent.Children.Add(SectionLabel(T("M.Terrain.ReplaceLabel")));
        replaceBox.DisplayMemberPath = nameof(ReplaceChoice.Label);
        replaceBox.Margin = new Thickness(0, 0, 0, 4);
        replaceBox.SetValue(AutomationProperties.NameProperty, T("M.Terrain.ReplaceLabel"));
        advancedContent.Children.Add(replaceBox);
        replaceButton.Content = T("M.Terrain.Replace");
        replaceButton.Margin = new Thickness(0, 0, 0, 4);
        replaceButton.Click += (_, _) => ReplaceSelectedTerrain();
        replaceButton.SetValue(AutomationProperties.NameProperty, T("M.Terrain.Replace"));
        advancedContent.Children.Add(replaceButton);

        deleteTerrainButton.Content = T("M.Terrain.Delete");
        deleteTerrainButton.Margin = new Thickness(0, 0, 0, 8);
        deleteTerrainButton.Click += (_, _) => DeleteTerrain();
        deleteTerrainButton.SetValue(AutomationProperties.NameProperty, T("M.Terrain.Delete"));
        advancedContent.Children.Add(deleteTerrainButton);

        advancedContent.Children.Add(new TextBlock
        {
            Text = T("M.Terrain.FocusHint"), Foreground = Theme("Muted"), FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        });

        terrainAdvancedExpander.Header = T("M.Terrain.Advanced");
        terrainAdvancedExpander.IsExpanded = false;
        terrainAdvancedExpander.Foreground = Theme("Muted");
        terrainAdvancedExpander.FontSize = 12;
        terrainAdvancedExpander.Margin = new Thickness(0, 4, 0, 4);
        terrainAdvancedExpander.Content = advancedContent;
        terrainPanel.Children.Add(terrainAdvancedExpander);
    }

    private void StyleHeaderTool(Button button, string label, Action action)
    {
        button.Content = label;
        button.Padding = new Thickness(8, 4, 8, 4);
        button.Margin = new Thickness(4, 1, 0, 1);
        button.Background = ColorBrush(0xF7F6EF);
        button.BorderBrush = Theme("Line");
        button.BorderThickness = new Thickness(1);
        button.Click += (_, _) => action();
        button.SetValue(AutomationProperties.NameProperty, label);
    }

    private void StyleModeButton(Button button, string label, string automation, Action action)
    {
        button.Content = label;
        button.Padding = new Thickness(10, 4, 10, 4);
        button.Margin = new Thickness(4, 1, 0, 1);
        button.Click += (_, _) => action();
        button.SetValue(AutomationProperties.NameProperty, automation);
    }

    private void StyleToolButton(Button button, string label, string automation, string help,
        TerrainTool tool, Action action)
    {
        button.Content = label;
        button.Tag = tool;
        button.Padding = new Thickness(9, 3, 9, 3);
        button.Margin = new Thickness(0, 0, 4, 0);
        button.Click += (_, _) => action();
        button.SetValue(AutomationProperties.NameProperty, automation);
        button.SetValue(AutomationProperties.HelpTextProperty, help);
    }

    private void SetMode(bool toTerrain)
    {
        terrainMode = toTerrain;
        if (toTerrain)
        {
            EnsureTerrain();
            armedMarkerKind = null;
            UpdateMarkerPaletteVisuals();
            markerPanel.Visibility = Visibility.Collapsed;
            assetPanel.Visibility = Visibility.Visible;
            terrainPanel.Visibility = Visibility.Visible;
            tilePanel.Visibility = Visibility.Visible;
            terrainToolbarHost.Visibility = Visibility.Visible;
            addButton.Visibility = Visibility.Collapsed;
            deleteButton.Visibility = Visibility.Collapsed;
            surface.Map = draft;
            surface.TerrainMode = true;
            surface.ShowGrid = gridButton.IsChecked == true;
            surface.Focus();
            if (surface.FocusCell == null && draft.Terrain is { } terrain)
                surface.SetFocusCell(terrain.Width / 2, terrain.Height / 2);
            UpdateTerrainInfo();
            statusText.Text = selectedTerrainId is { } id && draft.Terrain?.Find(id) is { } definition
                ? T("M.Terrain.Selected", definition.Name)
                : T("M.Terrain.NoSelection");
        }
        else
        {
            surface.FinishPendingStroke();
            surface.ArmedAsset = null;
            UpdateAssetSelection();
            surface.TerrainMode = false;
            markerPanel.Visibility = Visibility.Visible;
            assetPanel.Visibility = Visibility.Collapsed;
            terrainPanel.Visibility = Visibility.Collapsed;
            tilePanel.Visibility = Visibility.Collapsed;
            terrainToolbarHost.Visibility = Visibility.Collapsed;
            addButton.Visibility = Visibility.Visible;
            deleteButton.Visibility = Visibility.Visible;
            surface.Map = draft;
            UpdateCoordinateText();
            statusText.Text = T("M.StatusReady");
        }
        UpdateModeVisuals();
        UpdateButtons();
    }

    private void EnsureTerrain()
    {
        if (draft.Terrain == null)
        {
            draft.Terrain = TerrainPresets.Create();
            selectedTerrainId = null;
        }
        if (selectedTerrainId == null || draft.Terrain.Find(selectedTerrainId.Value) == null)
            SelectTerrain(draft.Terrain.Definitions.FirstOrDefault()?.Id);
        else
            SelectTerrain(selectedTerrainId);
    }

    private void UpdateModeVisuals()
    {
        PaintActive(markerModeButton, !terrainMode);
        PaintActive(terrainModeButton, terrainMode);
    }

    private void UpdateToolVisuals()
    {
        PaintActive(brushButton, surface.TerrainTool == TerrainTool.Brush);
        PaintActive(eraserButton, surface.TerrainTool == TerrainTool.Eraser);
        PaintActive(fillButton, surface.TerrainTool == TerrainTool.Fill);
        PaintActive(rectangleButton, surface.TerrainTool == TerrainTool.Rectangle);
        PaintActive(lineButton, surface.TerrainTool == TerrainTool.Line);
        PaintActive(eyedropperButton, surface.TerrainTool == TerrainTool.Eyedropper);
        PaintActive(selectButton, surface.TerrainTool == TerrainTool.Select);
    }

    private void ToggleBrushShape()
    {
        surface.BrushShape = surface.BrushShape == BrushShape.Square ? BrushShape.Circle : BrushShape.Square;
        UpdateBrushShapeButton();
    }

    private void UpdateBrushShapeButton()
    {
        brushShapeButton.Content = surface.BrushShape == BrushShape.Square
            ? T("M.BrushShapeSquare")
            : T("M.BrushShapeCircle");
    }

    private void ToggleRightClickAction()
    {
        surface.RightClickAction = surface.RightClickAction == MapRightClickAction.Erase
            ? MapRightClickAction.Eyedropper
            : MapRightClickAction.Erase;
        UpdateRightClickButton();
    }

    private void UpdateRightClickButton()
    {
        rightClickModeButton.Content = surface.RightClickAction == MapRightClickAction.Erase
            ? T("M.RightClickErase")
            : T("M.RightClickEyedropper");
    }

    private void OnTerrainPicked(Guid? pickedId)
    {
        if (pickedId is { } id && draft.Terrain?.Find(id) != null)
        {
            SelectTerrain(id);
            SetTerrainTool(TerrainTool.Brush);
        }
    }

    private void PaintActive(Button button, bool active)
    {
        button.Background = active ? Theme("Accent") : ColorBrush(0xF7F6EF);
        button.Foreground = active ? Brushes.White : Theme("Ink");
        button.BorderBrush = Theme("Line");
        button.BorderThickness = new Thickness(1);
    }

    private void SetTerrainTool(TerrainTool tool)
    {
        surface.ArmedAsset = null;
        UpdateAssetSelection();
        surface.TerrainTool = tool;
        UpdateToolVisuals();
        statusText.Text = tool switch
        {
            TerrainTool.Eraser => T("M.Tool.EraserHelp"),
            TerrainTool.Fill => T("M.Tool.FillHelp"),
            TerrainTool.Rectangle => T("M.Tool.RectangleHelp"),
            TerrainTool.Line => T("M.Tool.LineHelp"),
            TerrainTool.Eyedropper => T("M.Tool.EyedropperHelp"),
            TerrainTool.Select => T("M.Tool.SelectHelp"),
            _ => T("M.Tool.BrushHelp")
        };
    }

    private void SelectTerrain(Guid? id)
    {
        selectedTerrainId = id;
        surface.SelectedTerrainId = id;
        var definition = id is { } value ? draft.Terrain?.Find(value) : null;
        loading = true;
        terrainNameBox.Text = definition?.Name ?? "";
        terrainColorBox.Text = definition?.Color ?? "";
        loading = false;
        RefreshTerrainList();
        RefreshTileSelection(definition);
        RefreshReplaceChoices();
        UpdateTerrainUsage();
        UpdateTerrainButtons();
    }

    private void RefreshTileSelection(TerrainDefinition? definition)
    {
        string? activeKey = TileSet.ResolveBase(definition);
        foreach (var pair in tileButtons)
        {
            bool active = activeKey != null && string.Equals(pair.Key, activeKey, StringComparison.OrdinalIgnoreCase);
            pair.Value.Background = active ? ColorBrush(0xDEE8DA) : ColorBrush(0xFBFAF3);
            pair.Value.BorderBrush = active ? Theme("Accent") : Theme("Line");
            pair.Value.BorderThickness = new Thickness(active ? 2 : 1);
        }
    }

    private void RefreshTerrainList()
    {
        terrainList.Children.Clear();
        if (draft.Terrain is not { } terrain) return;
        foreach (var definition in terrain.Definitions)
        {
            bool active = definition.Id == selectedTerrainId;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(2),
                Background = BrushForColor(definition.Color), BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(definition.Name) ? T("M.Terrain.None") : definition.Name,
                Foreground = active ? Brushes.White : Theme("Ink"),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            });
            var button = new Button
            {
                Content = row, Tag = definition.Id, Margin = new Thickness(0, 2, 0, 2),
                Padding = new Thickness(6, 4, 6, 4), HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = active ? Theme("Accent") : ColorBrush(0xF7F6EF),
                BorderBrush = Theme("Line"), BorderThickness = new Thickness(1)
            };
            button.SetValue(AutomationProperties.NameProperty, definition.Name);
            button.Click += (_, _) => SelectTerrain(definition.Id);
            terrainList.Children.Add(button);
        }
    }

    private void RefreshReplaceChoices()
    {
        replaceChoices.Clear();
        if (draft.Terrain is { } terrain)
        {
            foreach (var definition in terrain.Definitions.Where(item => item.Id != selectedTerrainId))
                replaceChoices.Add(new ReplaceChoice(definition.Id, definition.Name));
        }
        replaceChoices.Add(new ReplaceChoice(null, T("M.Terrain.None")));
        replaceBox.ItemsSource = replaceChoices;
        replaceBox.SelectedIndex = 0;
    }

    private void UpdateTerrainUsage()
    {
        if (draft.Terrain is not { } terrain || selectedTerrainId is not { } id ||
            terrain.Find(id) is not { } definition)
        {
            terrainUsage.Text = "";
            return;
        }
        terrainUsage.Text = T("M.Terrain.Usage", terrain.CountUsage(id));
    }

    private void UpdateTerrainInfo()
    {
        if (!terrainMode || draft.Terrain is not { } terrain) return;
        var activeCell = surface.HoverCell ?? surface.FocusCell;
        if (activeCell is { } cell && terrain.InBounds(cell.Column, cell.Row))
        {
            var definition = terrain.CellAt(cell.Column, cell.Row) is { } cellId
                ? terrain.Find(cellId)
                : null;
            selectedTitle.Text = T("M.Terrain.Position", cell.Column + 1, cell.Row + 1) + " · " +
                (definition?.Name ?? T("M.Terrain.None"));
        }
        else
        {
            selectedTitle.Text = selectedTerrainId is { } id && terrain.Find(id) is { } current
                ? T("M.Terrain.Selected", current.Name)
                : T("M.SelectMarker");
        }
    }

    private void UpdateTerrainButtons()
    {
        undoButton.IsEnabled = surface.History.CanUndo;
        redoButton.IsEnabled = surface.History.CanRedo;
        bool hasTerrain = selectedTerrainId is { } id && draft.Terrain?.Find(id) != null;
        terrainNameBox.IsEnabled = hasTerrain;
        terrainColorBox.IsEnabled = hasTerrain;
        replaceBox.IsEnabled = hasTerrain;
        replaceButton.IsEnabled = hasTerrain;
        deleteTerrainButton.IsEnabled = hasTerrain;
    }

    private void UpdateHistoryButtons()
    {
        undoButton.IsEnabled = surface.History.CanUndo;
        redoButton.IsEnabled = surface.History.CanRedo;
        UpdateTerrainButtons();
    }

    private void OnTerrainEdited()
    {
        if (draft.Terrain != null)
        {
            terrainTouched = true;
            mapsWithTouchedTerrain.Add(activeMapId);
        }
        changed = true;
        RefreshTerrainList();
        RefreshReplaceChoices();
        if (draft.Terrain != null && (selectedTerrainId == null || draft.Terrain.Find(selectedTerrainId.Value) == null))
            SelectTerrain(draft.Terrain.Definitions.FirstOrDefault()?.Id);
        else
            RefreshTileSelection(selectedTerrainId is { } id ? draft.Terrain?.Find(id) : null);
        UpdateTerrainUsage();
        UpdateHistoryButtons();
        UpdateTerrainInfo();
    }

    private void OnMarkersChanged()
    {
        changed = true;
        UpdateHistoryButtons();
        if (selected != null && !draft.Markers.Contains(selected))
            SelectMarker(draft.Markers.FirstOrDefault());
        else
        {
            UpdateCoordinateText();
            surface.InvalidateVisual();
        }
    }

    private void NewTerrain()
    {
        if (draft.Terrain == null) draft.Terrain = TerrainPresets.Create();
        var definition = new TerrainDefinition
        {
            Name = UniqueTerrainName(),
            Color = TerrainColors.Palette[draft.Terrain.Definitions.Count % TerrainColors.Palette.Count]
        };
        draft.Terrain.Definitions.Add(definition);
        TouchTerrain();
        SelectTerrain(definition.Id);
        terrainNameBox.Focus();
        terrainNameBox.SelectAll();
        statusText.Text = T("M.Terrain.Created", definition.Name);
    }

    private string UniqueTerrainName(string? baseName = null)
    {
        var names = draft.Terrain?.Definitions.Select(item => item.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                    ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string first = string.IsNullOrWhiteSpace(baseName) ? T("M.Terrain.NewDefault") : baseName;
        for (int i = 1; ; i++)
        {
            string candidate = i == 1 ? first : first + " " + i;
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private void TerrainNameChanged()
    {
        if (loading || selectedTerrainId is not { } id || draft.Terrain?.Find(id) is not { } definition) return;
        if (definition.Name == terrainNameBox.Text) return;
        definition.Name = terrainNameBox.Text;
        TouchTerrain();
        RefreshTerrainList();
    }

    private void TerrainColorChanged()
    {
        if (loading || selectedTerrainId is not { } id || draft.Terrain?.Find(id) is not { } definition) return;
        if (definition.Color == TerrainColors.Normalize(terrainColorBox.Text)) return;
        definition.Color = terrainColorBox.Text;
        TouchTerrain();
        RefreshTerrainList();
        if (!TerrainColors.IsValid(definition.Color)) statusText.Text = T("M.Terrain.ColorRequired");
    }

    private void TouchTerrain()
    {
        terrainTouched = true;
        mapsWithTouchedTerrain.Add(activeMapId);
        changed = true;
        // A definition's name/colour can change how legacy cells resolve to art,
        // so the surface must rebuild its cached terrain drawing.
        surface.RefreshTerrainCache();
    }

    private void ReplaceSelectedTerrain()
    {
        if (selectedTerrainId is not { } source || draft.Terrain?.Find(source) is not { } definition) return;
        if (replaceBox.SelectedItem is not ReplaceChoice target) return;
        if (target.Id == source)
        {
            statusText.Text = T("M.Terrain.ReplaceSame");
            return;
        }
        int count = surface.ReplaceTerrain(source, target.Id, out bool didChange);
        if (!didChange)
        {
            statusText.Text = T("M.StatusReady");
            return;
        }
        TouchTerrain();
        UpdateTerrainUsage();
        string targetName = target.Id is { } id ? draft.Terrain?.Find(id)?.Name ?? T("M.Terrain.None") : T("M.Terrain.None");
        statusText.Text = T("M.Terrain.Replaced", definition.Name, count, targetName);
        RefreshTerrainList();
    }

    private void DeleteTerrain()
    {
        if (selectedTerrainId is not { } id || draft.Terrain is not { } terrain ||
            terrain.Find(id) is not { } definition) return;
        int usage = terrain.CountUsage(id);
        if (usage > 0)
        {
            statusText.Text = T("M.Terrain.InUse", definition.Name, usage);
            return;
        }
        surface.History.Forget(id);
        terrain.Definitions.Remove(definition);
        TouchTerrain();
        SelectTerrain(terrain.Definitions.FirstOrDefault()?.Id);
        UpdateHistoryButtons();
        statusText.Text = T("M.Terrain.DeleteUnused", definition.Name);
    }

    private void AddMarker(double? x, double? y, MapMarkerKind? kind = null)
    {
        if (terrainMode) return;
        int count = draft.Markers.Count;
        var marker = new MapMarker
        {
            Name = kind is { } chosen ? UniqueName(MapIcons.Label(chosen)) : UniqueName(),
            Kind = kind ?? MapMarkerKind.Village,
            X = x ?? 0.25 + (count % 5) * 0.12,
            Y = y ?? 0.25 + ((count / 5) % 5) * 0.12
        };
        draft.Markers.Add(marker);
        changed = true;
        surface.Map = draft;
        surface.RecordMarkerAdded(marker);
        SelectMarker(marker);
        nameBox.Focus();
        nameBox.SelectAll();
        statusText.Text = T("M.StatusAdded");
    }

    private string UniqueName(string? baseName = null)
    {
        string first = baseName ?? T("M.NewMarkerDefault");
        for (int i = 1; ; i++)
        {
            string candidate = i == 1 ? first : first + " " + i;
            if (draft.Markers.All(marker => marker.Name != candidate)) return candidate;
        }
    }

    private void DeleteSelected()
    {
        if (selected == null || terrainMode) return;
        DeleteMarker(selected);
    }

    private void DeleteMarker(MapMarker marker)
    {
        if (marker.ChildMapId is { } childId && rootDraft.FindSubMap(childId) != null)
        {
            int totalSubMaps = 1 + rootDraft.CountDescendantSubMaps(childId);
            string msg = T("M.DeleteMarkerWithSubMap", marker.Name, totalSubMaps);
            bool ok = ConfirmDeleteMarker != null
                ? ConfirmDeleteMarker(msg)
                : MessageBox.Show(this, msg, T("M.DeleteMarker"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            if (!ok) return;
            RemoveSubTreeAndHistories(childId);
            int idx = draft.Markers.IndexOf(marker);
            draft.Markers.Remove(marker);
            // Deleting a marker that owned a sub-map tree cannot safely resurrect orphaned sub-maps on undo.
            surface.History.Clear();
            changed = true;
            surface.Map = draft;
            SelectMarker(draft.Markers.ElementAtOrDefault(idx) ?? draft.Markers.FirstOrDefault());
            statusText.Text = T("M.StatusDeleted");
            return;
        }
        int index = draft.Markers.IndexOf(marker);
        surface.RecordMarkerDeleted(marker);
        draft.Markers.Remove(marker);
        changed = true;
        surface.Map = draft;
        SelectMarker(draft.Markers.ElementAtOrDefault(index) ?? draft.Markers.FirstOrDefault());
        statusText.Text = T("M.StatusDeleted");
    }

    private void SelectMarker(MapMarker? marker)
    {
        selected = marker;
        surface.SelectedId = marker?.Id;
        loading = true;
        nameBox.Text = marker?.Name ?? "";
        notesBox.Text = marker?.Notes ?? "";
        customIconBox.Text = marker?.CustomIcon ?? "";
        kindBox.SelectedItem = marker == null ? kinds[0] : kinds.First(choice => choice.Kind == marker.Kind);
        RefreshMemoChoices(marker?.MemoId);
        var card = marker?.CardId is { } cardId ? cards.FirstOrDefault(choice => choice.Id == cardId) : cards[0];
        cardBox.SelectedItem = card ?? cards[0];
        loading = false;
        UpdateKindState();
        if (!terrainMode) UpdateCoordinateText();
        UpdateButtons();
        surface.InvalidateVisual();
    }

    private void UpdateCoordinateText()
    {
        if (terrainMode) return;
        selectedTitle.Text = selected == null
            ? draft.Markers.Count == 0 ? T("M.NoMarkers") : T("M.SelectMarker")
            : selected.Name + " · " + selected.DisplayIcon +
              $"  ({selected.X:0.000}, {selected.Y:0.000})";
        selectedTitle.ToolTip = selected?.Notes;
    }

    private void UpdateButtons()
    {
        bool canEditMarker = selected != null && !terrainMode;
        bool canDrillDown = canEditMarker && ActiveDepth < NovelMap.MaxHierarchyDepth;
        bool hasChildMap = selected?.ChildMapId is { } cid && rootDraft.FindSubMap(cid) != null;
        deleteButton.IsEnabled = selected != null;
        addButton.IsEnabled = !terrainMode;
        kindBox.IsEnabled = nameBox.IsEnabled = notesBox.IsEnabled = canEditMarker;
        customIconBox.IsEnabled = selected is { Kind: MapMarkerKind.Custom } && !terrainMode;
        enterSubMapButton.IsEnabled = canDrillDown;
        enterSubMapButton.ToolTip = ActiveDepth >= NovelMap.MaxHierarchyDepth
            ? T("M.SubMap.MaxDepthReached")
            : T("M.SubMap.Enter");
        removeSubMapButton.IsEnabled = canEditMarker && hasChildMap;
        memoBox.IsEnabled = canEditMarker;
        openCodexButton.IsEnabled = canEditMarker && selected?.MemoId != null;
        int tlCount = selected != null ? TimelineEvolutionModel.GetEventsForMarker(book, activeMapId, selected.Id).Count : 0;
        openTimelineButton.Content = tlCount > 0 ? T("M.OpenTimelineCount", tlCount) : T("M.OpenTimeline");
        openTimelineButton.IsEnabled = canEditMarker && openTimelineForMarker != null && tlCount > 0;
        cardBox.IsEnabled = canEditMarker;
        openCardButton.IsEnabled = selected?.CardId != null && !terrainMode;
        saveButton.IsEnabled = true;
        UpdateTerrainButtons();
    }

    private void NameChanged()
    {
        if (loading || selected == null) return;
        selected.Name = nameBox.Text;
        if (selected.ChildMapId is { } childId && rootDraft.FindSubMap(childId) is { } sub &&
            !string.IsNullOrWhiteSpace(selected.Name))
        {
            sub.Name = selected.Name.Trim();
            RefreshBreadcrumbs();
        }
        changed = true;
        UpdateCoordinateText();
        surface.InvalidateVisual();
    }

    private void NotesChanged()
    {
        if (loading || selected == null) return;
        selected.Notes = notesBox.Text;
        changed = true;
        UpdateCoordinateText();
    }

    private void KindChanged()
    {
        if (loading || selected == null || kindBox.SelectedItem is not KindChoice choice) return;
        selected.Kind = choice.Kind;
        changed = true;
        UpdateKindState();
        UpdateCoordinateText();
        surface.InvalidateVisual();
    }

    private void UpdateKindState()
    {
        bool custom = selected?.Kind == MapMarkerKind.Custom;
        customIconLabel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        customIconBox.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        customIconBox.IsEnabled = custom;
    }

    private void CustomIconChanged()
    {
        if (loading || selected == null) return;
        selected.CustomIcon = customIconBox.Text;
        changed = true;
        UpdateCoordinateText();
        surface.InvalidateVisual();
    }

    private void CardChanged()
    {
        if (loading || selected == null) return;
        selected.CardId = (cardBox.SelectedItem as CardChoice)?.Id;
        changed = true;
        UpdateButtons();
    }

    private void OpenLinkedCard()
    {
        if (selected?.CardId is not { } id) return;
        if (openCard == null)
        {
            statusText.Text = T("M.StatusNoCardWindow");
            return;
        }
        openCard(id);
        statusText.Text = T("M.StatusOpenedCard");
    }

    private void RefreshMemoChoices(Guid? activeMemoId)
    {
        memos.Clear();
        memos.Add(new MemoChoice(null, T("M.NoCodexLink")));
        var activeRows = MemoModel.List(book, string.Empty, deletedToo: false);
        foreach (var row in activeRows)
        {
            string label = string.IsNullOrWhiteSpace(row.Title) ? T("Memo.Untitled") : row.Title.Trim();
            memos.Add(new MemoChoice(row.Id, label));
        }
        if (activeMemoId is { } mid && memos.All(m => m.Id != mid))
        {
            var deletedMemo = MemoModel.Find(book, mid);
            if (deletedMemo != null)
            {
                string title = string.IsNullOrWhiteSpace(deletedMemo.Title) ? T("Memo.Untitled") : deletedMemo.Title.Trim();
                memos.Add(new MemoChoice(mid, title + " " + T("M.CodexDeletedTag")));
            }
        }
        memoBox.ItemsSource = null;
        memoBox.ItemsSource = memos;
        memoBox.SelectedItem = activeMemoId is { } id
            ? memos.FirstOrDefault(m => m.Id == id) ?? memos[0]
            : memos[0];
    }

    private void MemoChanged()
    {
        if (loading || selected == null) return;
        selected.MemoId = (memoBox.SelectedItem as MemoChoice)?.Id;
        changed = true;
        UpdateButtons();
        surface.InvalidateVisual();
    }

    private void OpenLinkedCodex()
    {
        if (selected?.MemoId is not { } id) return;
        if (openCodex == null)
        {
            statusText.Text = T("M.StatusNoCodexWindow");
            return;
        }
        openCodex(id);
        statusText.Text = T("M.StatusOpenedCodex");
    }

    private void RefreshBreadcrumbs()
    {
        breadcrumbPanel.Children.Clear();
        var path = rootDraft.GetBreadcrumbPath(activeMapId, T("M.WorldRoot"));
        for (int i = 0; i < path.Count; i++)
        {
            var item = path[i];
            if (i > 0)
            {
                breadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = " › ",
                    Foreground = Theme("Muted"),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            bool isCurrent = i == path.Count - 1;
            var label = new TextBlock
            {
                Text = (i == 0 ? "🗺 " : "") + item.Name,
                FontSize = 12,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isCurrent ? Theme("Accent") : Theme("Ink"),
                MaxWidth = 148,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Guid targetId = item.MapId;
            var btn = new Button
            {
                Content = label,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 1, 0, 1),
                Background = isCurrent ? ColorBrush(0xE4ECE0) : Brushes.Transparent,
                BorderBrush = isCurrent ? Theme("Accent") : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = isCurrent ? Cursors.Arrow : Cursors.Hand,
                Tag = targetId,
                ToolTip = item.Name
            };
            btn.SetValue(AutomationProperties.NameProperty, item.Name);
            if (!isCurrent) btn.Click += (_, _) => NavigateToMap(targetId);
            breadcrumbPanel.Children.Add(btn);
        }
        depthBadge.Text = T("M.DepthBadge", ActiveDepth);
    }

    internal bool NavigateToMap(Guid targetMapId, Guid? selectMarkerId = null)
    {
        surface.FinishPendingStroke();
        var targetMap = rootDraft.ResolveMap(targetMapId);
        if (targetMap == null) return false;

        activeMapId = targetMapId;
        draft = targetMap;
        if (!historiesByMap.TryGetValue(targetMapId, out var history))
        {
            history = new TerrainHistory();
            historiesByMap[targetMapId] = history;
        }
        surface.BindMap(draft, history);
        selectedTerrainId = draft.Terrain?.Definitions.FirstOrDefault()?.Id;
        surface.SelectedTerrainId = selectedTerrainId;
        if (terrainMode)
        {
            EnsureTerrain();
            RefreshTerrainList();
            RefreshReplaceChoices();
            UpdateTerrainUsage();
            UpdateTerrainInfo();
        }
        var targetMarker = selectMarkerId is { } mid
            ? draft.FindMarker(mid)
            : draft.Markers.FirstOrDefault();
        SelectMarker(targetMarker);
        RefreshBreadcrumbs();
        UpdateButtons();
        UpdateHistoryButtons();
        surface.FitView();
        var crumbs = rootDraft.GetBreadcrumbPath(activeMapId, T("M.WorldRoot"));
        statusText.Text = T("M.SubMap.Entered", string.Join(" › ", crumbs.Select(c => c.Name)));
        return true;
    }

    internal bool FocusMarker(Guid mapId, Guid markerId)
    {
        if (terrainMode) SetMode(false);
        if (!NavigateToMap(mapId, markerId)) return false;
        if (draft.FindMarker(markerId) is { } marker)
        {
            SelectMarker(marker);
            surface.CenterOn(marker.X, marker.Y, minZoom: 1.5);
            return true;
        }
        return false;
    }

    internal ContextMenu BuildMarkerContextMenu(MapMarker marker)
    {
        var menu = new ContextMenu();

        var enterItem = new MenuItem { Header = T("M.SubMap.Enter") };
        bool canDrill = ActiveDepth < NovelMap.MaxHierarchyDepth;
        enterItem.IsEnabled = canDrill;
        if (!canDrill) enterItem.ToolTip = T("M.SubMap.MaxDepthReached");
        enterItem.Click += (_, _) => EnterOrCreateSubMap(marker);
        menu.Items.Add(enterItem);

        bool hasChild = marker.ChildMapId is { } cid && rootDraft.FindSubMap(cid) != null;
        var removeSubItem = new MenuItem { Header = T("M.SubMap.Remove"), IsEnabled = hasChild };
        removeSubItem.Click += (_, _) => RemoveSubMapOf(marker);
        menu.Items.Add(removeSubItem);

        menu.Items.Add(new Separator());

        var openLinkedItem = new MenuItem
        {
            Header = marker.MemoId != null ? T("M.OpenCodex") : T("M.OpenCard"),
            IsEnabled = marker.MemoId != null || marker.CardId != null
        };
        openLinkedItem.Click += (_, _) =>
        {
            SelectMarker(marker);
            if (marker.MemoId != null) OpenLinkedCodex();
            else if (marker.CardId != null) OpenLinkedCard();
        };
        menu.Items.Add(openLinkedItem);

        var deleteItem = new MenuItem { Header = T("M.DeleteMarker") };
        deleteItem.Click += (_, _) => DeleteMarker(marker);
        menu.Items.Add(deleteItem);

        return menu;
    }

    private void ShowMarkerContextMenu(MapMarker marker)
    {
        SelectMarker(marker);
        var menu = BuildMarkerContextMenu(marker);
        menu.PlacementTarget = surface;
        menu.IsOpen = true;
    }

    internal bool EnterOrCreateSubMap(MapMarker marker)
    {
        surface.FinishPendingStroke();
        if (ActiveDepth >= NovelMap.MaxHierarchyDepth)
        {
            statusText.Text = T("M.SubMap.MaxDepthReached");
            return false;
        }
        if (marker.ChildMapId is { } existingId && rootDraft.FindSubMap(existingId) != null)
        {
            return NavigateToMap(existingId);
        }

        int nextDepth = ActiveDepth + 1;
        SubMapCreateSpec? spec;
        if (CreateSubMapPrompt != null)
        {
            spec = CreateSubMapPrompt(marker, nextDepth);
        }
        else
        {
            var dialog = new CreateSubMapDialog(templateStore, marker.Name, nextDepth) { Owner = this };
            spec = dialog.ShowDialog() == true ? dialog.Result : null;
        }
        if (spec == null) return false;
        return CreateAndEnterSubMap(marker, spec.Width, spec.Height, spec.Template) != null;
    }

    internal SubMapEntry? CreateAndEnterSubMap(MapMarker marker, int width, int height, MapTemplate? template = null)
    {
        if (ActiveDepth >= NovelMap.MaxHierarchyDepth)
        {
            statusText.Text = T("M.SubMap.MaxDepthReached");
            return null;
        }
        NovelMap initial;
        if (template != null)
        {
            initial = template.Instantiate();
        }
        else
        {
            initial = new NovelMap { Terrain = TerrainPresets.Create(width, height) };
        }
        var created = rootDraft.CreateSubMap(activeMapId, marker, initial, marker.Name);
        if (created.Map.Terrain != null) mapsWithTouchedTerrain.Add(created.Id);
        changed = true;
        terrainTouched = true;
        NavigateToMap(created.Id);
        statusText.Text = T("M.SubMap.Created", marker.Name, created.Depth);
        return created;
    }

    internal bool RemoveSubMapOf(MapMarker marker)
    {
        if (marker.ChildMapId is not { } childId || rootDraft.FindSubMap(childId) == null) return false;
        int descendants = rootDraft.CountDescendantSubMaps(childId);
        string prompt = descendants > 0
            ? T("M.SubMap.RemoveConfirmCascade", marker.Name, descendants)
            : T("M.SubMap.RemoveConfirm", marker.Name);
        bool ok = ConfirmRemoveSubMap != null
            ? ConfirmRemoveSubMap(prompt)
            : MessageBox.Show(this, prompt, T("M.SubMap.Remove"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        if (!ok) return false;

        int removed = RemoveSubTreeAndHistories(childId);
        changed = true;
        UpdateButtons();
        surface.InvalidateVisual();
        statusText.Text = T("M.SubMap.Removed", marker.Name, removed);
        return true;
    }

    private int RemoveSubTreeAndHistories(Guid subMapId)
    {
        var remainingBefore = rootDraft.SubMaps?.Select(s => s.Id).ToHashSet() ?? new HashSet<Guid>();
        int removed = rootDraft.RemoveSubTree(subMapId);
        var remainingAfter = rootDraft.SubMaps?.Select(s => s.Id).ToHashSet() ?? new HashSet<Guid>();
        foreach (Guid gone in remainingBefore.Except(remainingAfter))
        {
            historiesByMap.Remove(gone);
            mapsWithInitialTerrain.Remove(gone);
            mapsWithTouchedTerrain.Remove(gone);
        }
        return removed;
    }

    private void SaveMap()
    {
        surface.FinishPendingStroke();
        if (selected != null && string.IsNullOrWhiteSpace(nameBox.Text))
        {
            statusText.Text = T("M.NameRequired");
            nameBox.Focus();
            return;
        }
        string? ValidateSingle(NovelMap m)
        {
            if (m.Markers.Any(marker => string.IsNullOrWhiteSpace(marker.Name)))
                return T("M.NameRequired");
            if (m.Markers.Any(marker => marker.Kind == MapMarkerKind.Custom &&
                    string.IsNullOrWhiteSpace(marker.CustomIcon)))
                return T("M.CustomIconRequired");
            if (m.Terrain is { } terrain)
            {
                if (terrain.Definitions.Any(definition => string.IsNullOrWhiteSpace(definition.Name)))
                    return T("M.Terrain.NameRequired");
                var duplicate = terrain.Definitions
                    .GroupBy(definition => definition.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(group => group.Count() > 1);
                if (duplicate != null)
                    return T("M.Terrain.Structural.NameDuplicate", duplicate.Key);
                if (terrain.Definitions.Any(definition => !TerrainColors.IsValid(definition.Color)))
                    return T("M.Terrain.ColorRequired");
            }
            return null;
        }
        if (ValidateSingle(rootDraft) is { } rootErr)
        {
            statusText.Text = rootErr;
            return;
        }
        if (rootDraft.SubMaps != null)
        {
            foreach (var sub in rootDraft.SubMaps)
            {
                if (ValidateSingle(sub.Map) is { } subErr)
                {
                    statusText.Text = subErr;
                    return;
                }
            }
        }
        var toSave = rootDraft.Clone();
        // Merely opening terrain mode creates the preset palette in memory. Never upgrade an old
        // file (or write a v4 payload) unless the author actually edited the terrain on that map.
        if (toSave.Terrain != null && !mapsWithInitialTerrain.Contains(toSave.Id) && !mapsWithTouchedTerrain.Contains(toSave.Id))
            toSave.Terrain = null;
        if (toSave.SubMaps != null)
        {
            foreach (var sub in toSave.SubMaps)
            {
                if (sub.Map.Terrain != null && !mapsWithInitialTerrain.Contains(sub.Id) && !mapsWithTouchedTerrain.Contains(sub.Id))
                    sub.Map.Terrain = null;
            }
            if (toSave.SubMaps.Count == 0) toSave.SubMaps = null;
        }
        if (MapRules.StructuralProblem(toSave) is { } structural)
        {
            statusText.Text = T("M.HasProblems", structural);
            return;
        }
        var previous = book.Map;
        book.Map = toSave.IsEmpty && toSave.Terrain == null && previous == null ? null : toSave;
        try
        {
            store.Save(book);
            changed = false;
            forceClose = true;
            MapSaved?.Invoke();
            saved?.Invoke();
            Close();
        }
        catch (Exception ex)
        {
            book.Map = previous;
            statusText.Text = T("M.SaveFailed", ex.Message);
        }
    }

    private void OpenSaveTemplateDialog()
    {
        surface.FinishPendingStroke();
        if (draft.IsEmpty)
        {
            statusText.Text = T("M.Tpl.EmptyMapCannotSave");
            return;
        }
        var dialog = new SaveMapTemplateDialog(draft, T("M.Tpl.DefaultName", book.Title)) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var savedTemplate = SaveCurrentAsTemplate(dialog.TemplateName, dialog.TemplateAuthor, dialog.TemplateDescription);
        if (!dialog.ExportAfterSave) return;

        var exportDialog = new SaveFileDialog
        {
            Title = T("M.Tpl.Export"),
            Filter = T("M.Tpl.Filter", MapTemplate.FileExtension),
            FileName = MapTemplateDialog.SanitizeFileName(savedTemplate.Name) + MapTemplate.FileExtension,
            DefaultExt = MapTemplate.FileExtension
        };
        if (exportDialog.ShowDialog(this) != true) return;
        try
        {
            MapTemplateStore.ExportTemplate(savedTemplate, exportDialog.FileName);
            statusText.Text = T("M.Tpl.Exported", exportDialog.FileName);
        }
        catch (Exception ex)
        {
            statusText.Text = T("M.Tpl.ExportFailed", ex.Message);
        }
    }

    private void OpenTemplateDialog()
    {
        surface.FinishPendingStroke();
        var dialog = new MapTemplateDialog(templateStore) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.SelectedToApply is { } template)
            ApplyTemplate(template);
    }

    private void OpenResizeDialog()
    {
        surface.FinishPendingStroke();
        int width = draft.Terrain?.Width ?? TerrainLayer.DefaultSize;
        int height = draft.Terrain?.Height ?? TerrainLayer.DefaultSize;
        var dialog = new MapSizeDialog(width, height) { Owner = this };
        if (dialog.ShowDialog() == true)
            ResizeCanvas(dialog.SelectedWidth, dialog.SelectedHeight);
    }

    private void ExportPngDialog()
    {
        surface.FinishPendingStroke();
        var dialog = new SaveFileDialog
        {
            Title = T("M.ExportPng"),
            Filter = T("M.ExportPngFilter"),
            FileName = MapTemplateDialog.SanitizeFileName(book.Title) + ".png",
            DefaultExt = ".png"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ExportPngToFile(dialog.FileName);
            statusText.Text = T("M.ExportPngSaved", dialog.FileName);
        }
        catch (Exception ex)
        {
            statusText.Text = T("M.ExportPngFailed", ex.Message);
        }
    }

    internal MapTemplate SaveCurrentAsTemplate(string name, string author = "", string description = "")
    {
        surface.FinishPendingStroke();
        var template = MapTemplate.FromMap(draft, name, author, description);
        var savedTemplate = templateStore.SaveUserTemplate(template);
        statusText.Text = T("M.Tpl.Saved", savedTemplate.Name);
        return savedTemplate;
    }

    internal bool ApplyTemplate(MapTemplate template, bool skipConfirm = false)
    {
        surface.FinishPendingStroke();
        if (!skipConfirm && !draft.IsEmpty)
        {
            bool confirmed = ConfirmApplyTemplate != null
                ? ConfirmApplyTemplate()
                : MessageBox.Show(this, T("M.Tpl.ApplyConfirm", template.Name), T("M.Tpl.Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            if (!confirmed) return false;
        }

        var before = draft.Clone();
        var applied = template.Instantiate(draft.Id);
        // If current map markers owned child sub-maps, cascade-remove them to prevent orphans.
        foreach (var oldMarker in draft.Markers.ToList())
        {
            if (oldMarker.ChildMapId is { } cid) RemoveSubTreeAndHistories(cid);
        }
        draft.Terrain = applied.Terrain;
        draft.Markers = applied.Markers;
        surface.History.CommitMapSnapshot(before, draft);

        changed = true;
        if (draft.Terrain != null)
        {
            terrainTouched = true;
            mapsWithTouchedTerrain.Add(activeMapId);
        }
        surface.Map = draft;
        surface.RefreshTerrainCache();
        if (draft.Terrain != null)
            SelectTerrain(draft.Terrain.Definitions.FirstOrDefault()?.Id);
        else
            SelectTerrain(null);
        SelectMarker(draft.Markers.FirstOrDefault());
        UpdateHistoryButtons();
        UpdateTerrainInfo();
        statusText.Text = T("M.Tpl.Applied", template.Name);
        return true;
    }

    internal bool ApplyAiGeneratedMap(NovelMap generated, AiMapApplyMode mode)
    {
        ArgumentNullException.ThrowIfNull(generated);
        surface.FinishPendingStroke();

        if (mode == AiMapApplyMode.CreateSubMap)
        {
            if (!CanCreateSubMapFromSelected || selected == null)
            {
                statusText.Text = T("Ai22.Map.NoParentMarker");
                return false;
            }
            var created = rootDraft.CreateSubMap(activeMapId, selected, generated, selected.Name);
            if (created.Map.Terrain != null) mapsWithTouchedTerrain.Add(created.Id);
            changed = true;
            terrainTouched = true;
            NavigateToMap(created.Id);
            statusText.Text = T("M.SubMap.Created", selected.Name, created.Depth);
            return true;
        }

        var before = draft.Clone();
        foreach (var oldMarker in draft.Markers.ToList())
        {
            if (oldMarker.ChildMapId is { } cid) RemoveSubTreeAndHistories(cid);
        }
        draft.Terrain = generated.Terrain?.Clone();
        draft.Markers = generated.Markers.Select(m => m.Clone()).ToList();
        surface.History.CommitMapSnapshot(before, draft);

        changed = true;
        if (draft.Terrain != null)
        {
            terrainTouched = true;
            mapsWithTouchedTerrain.Add(activeMapId);
        }
        surface.Map = draft;
        surface.RefreshTerrainCache();
        SelectTerrain(draft.Terrain?.Definitions.FirstOrDefault()?.Id);
        SelectMarker(draft.Markers.FirstOrDefault());
        UpdateHistoryButtons();
        UpdateTerrainInfo();
        statusText.Text = T("Ai22.Map.ReadySummary",
            draft.Terrain?.Width ?? 0,
            draft.Terrain?.Height ?? 0,
            draft.Markers.Count,
            0);
        return true;
    }

    internal bool ResizeCanvas(int width, int height)
    {
        surface.FinishPendingStroke();
        if (width is < TerrainLayer.MinSize or > TerrainLayer.MaxSize ||
            height is < TerrainLayer.MinSize or > TerrainLayer.MaxSize ||
            (long)width * height > TerrainLayer.MaxCells)
        {
            statusText.Text = T("M.ResizeInvalid");
            return false;
        }

        var before = draft.Clone();
        if (draft.Terrain == null)
            draft.Terrain = TerrainPresets.Create(width);
        draft.Terrain = draft.Terrain.Resize(width, height);
        surface.History.CommitMapSnapshot(before, draft);

        changed = true;
        terrainTouched = true;
        mapsWithTouchedTerrain.Add(activeMapId);
        surface.Map = draft;
        surface.RefreshTerrainCache();
        SelectTerrain(selectedTerrainId ?? draft.Terrain.Definitions.FirstOrDefault()?.Id);
        UpdateHistoryButtons();
        UpdateTerrainInfo();
        statusText.Text = T("M.ResizeApplied", width, height);
        return true;
    }

    internal void ExportPngToFile(string path, int targetPixels = 1024)
    {
        surface.FinishPendingStroke();
        MapPngExporter.ExportPng(draft, path, targetPixels);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && surface.ArmedAsset != null)
        {
            surface.ArmedAsset = null;
            UpdateAssetSelection();
            statusText.Text = T("M.AssetDisarmed");
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBox) return;
        if (e.Key == Key.Space)
        {
            surface.SetSpacePanning(true);
            e.Handled = true;
            return;
        }
        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (control && shift && e.Key == Key.Z)
        {
            surface.Redo();
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.Z)
        {
            surface.Undo();
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.Y)
        {
            surface.Redo();
            e.Handled = true;
            return;
        }
        if (terrainMode && !control)
        {
            if (e.Key == Key.Q)
            {
                RotateArmedAsset();
                e.Handled = true;
                return;
            }
            TerrainTool? shortcut = e.Key switch
            {
                Key.B => TerrainTool.Brush,
                Key.E => TerrainTool.Eraser,
                Key.G => TerrainTool.Fill,
                Key.R => TerrainTool.Rectangle,
                Key.L => TerrainTool.Line,
                Key.I => TerrainTool.Eyedropper,
                Key.V => TerrainTool.Select,
                _ => null
            };
            if (shortcut is { } tool)
            {
                SetTerrainTool(tool);
                e.Handled = true;
            }
        }
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        surface.SetSpacePanning(false);
    }

    private bool HasTerrainKeyboardScope(DependencyObject? node)
    {
        while (node != null)
        {
            if (ReferenceEquals(node, surface) || ReferenceEquals(node, terrainToolbarHost) ||
                ReferenceEquals(node, terrainPanel))
                return true;
            if (ReferenceEquals(node, this)) return false;
            node = ParentOf(node);
        }
        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        DependencyObject? parent = node is Visual ? VisualTreeHelper.GetParent(node) : null;
        if (parent == null && node is FrameworkContentElement content)
            parent = content.Parent;
        return parent ?? LogicalTreeHelper.GetParent(node);
    }

    private void RelocalizeTitle() => Title = T("M.Title", book.Title);

    private void OnLanguageChanged()
    {
        localizer.Refresh();
        RelocalizeTitle();
        bool wasChanged = changed;
        bool wasTouched = terrainTouched;
        var kind = (kindBox.SelectedItem as KindChoice)?.Kind ?? selected?.Kind;
        kinds.Clear();
        kinds.AddRange(MapIcons.All.Select(k => new KindChoice(k, MapIcons.Label(k))));
        kindBox.ItemsSource = kinds;
        kindBox.SelectedItem = kinds.FirstOrDefault(choice => choice.Kind == kind);
        var card = (cardBox.SelectedItem as CardChoice)?.Id ?? selected?.CardId;
        cards.Clear();
        cards.Add(new CardChoice(null, T("M.NoLink")));
        foreach (var item in (book.Knowledge?.Cards ?? new List<KbCard>()).OrderBy(item => item.Title))
            cards.Add(new CardChoice(item.Id, item.Title));
        cardBox.ItemsSource = cards;
        cardBox.SelectedItem = cards.FirstOrDefault(choice => choice.Id == card) ?? cards[0];

        int size = surface.BrushSize;
        brushSizes.Clear();
        brushSizes.Add(new BrushChoice(1, T("M.BrushSize1")));
        brushSizes.Add(new BrushChoice(3, T("M.BrushSize3")));
        brushSizes.Add(new BrushChoice(5, T("M.BrushSize5")));
        brushSizes.Add(new BrushChoice(7, T("M.BrushSize7")));
        brushSizeBox.ItemsSource = brushSizes;
        brushSizeBox.SelectedItem = brushSizes.FirstOrDefault(choice => choice.Size == size) ?? brushSizes[0];

        RefreshTerrainList();
        RefreshTileButtonsLocalization();
        RefreshWaterStampLocalization();
        RefreshMarkerPaletteLocalization();
        RefreshMemoChoices(selected?.MemoId);
        RefreshBreadcrumbs();
        enterSubMapButton.Content = T("M.SubMap.Enter");
        removeSubMapButton.Content = T("M.SubMap.Remove");
        openCodexButton.Content = T("M.OpenCodex");
        openTimelineButton.ToolTip = T("M.OpenTimelineTip");
        RefreshReplaceChoices();
        UpdateModeVisuals();
        UpdateToolVisuals();
        UpdateBrushShapeButton();
        UpdateRightClickButton();
        UpdateTerrainButtons();
        if (!wasChanged) statusText.Text = T("M.StatusReady");
        SelectMarker(selected);
        changed = wasChanged;
        terrainTouched = wasTouched;
        if (terrainMode) UpdateTerrainInfo();
    }

    private void RefreshWaterStampLocalization()
    {
        foreach (var pair in assetButtons)
        {
            if (MapAssets.Find(pair.Key) is not { } asset) continue;
            pair.Value.ToolTip = asset.DisplayName;
            pair.Value.SetValue(AutomationProperties.NameProperty, T("M.AssetAutomation", asset.DisplayName));
            if (pair.Value.Content is StackPanel stack && stack.Children.Count > 1 && stack.Children[1] is TextBlock caption)
                caption.Text = asset.DisplayName;
        }
    }

    private void RefreshMarkerPaletteLocalization()
    {
        foreach (var pair in markerPaletteButtons)
        {
            string label = MapIcons.Label(pair.Key);
            pair.Value.ToolTip = label;
            pair.Value.SetValue(AutomationProperties.NameProperty, label);
            if (pair.Value.Content is StackPanel stack && stack.Children.Count > 1 && stack.Children[1] is TextBlock caption)
                caption.Text = label;
        }
    }

    private void RefreshTileButtonsLocalization()
    {
        foreach (var pair in tileButtons)
        {
            string label = TileLabel(pair.Key);
            pair.Value.ToolTip = label;
            pair.Value.SetValue(AutomationProperties.NameProperty, label);
            if (pair.Value.Content is StackPanel stack && stack.Children.Count > 1 && stack.Children[1] is TextBlock caption)
                caption.Text = label;
        }
    }

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text, FontWeight = FontWeights.SemiBold, Foreground = Theme("Muted"),
        Margin = new Thickness(0, 10, 0, 3), TextWrapping = TextWrapping.Wrap
    };

    private static Button MakeButton(string label, Action action)
    {
        var button = new Button { Content = label, Margin = new Thickness(4, 0, 0, 0) };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button WideButton(string label, Action action)
    {
        var button = new Button
        {
            Content = label, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static Brush Theme(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Black;

    private static Brush ColorBrush(int rgb) => new SolidColorBrush(Color.FromRgb(
        (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static Brush BrushForColor(string color)
    {
        if (!TerrainColors.IsValid(color)) return ColorBrush(0xE3E0D7);
        var (r, g, b) = TerrainColors.Rgb(color);
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private sealed record KindChoice(MapMarkerKind Kind, string Label);

    private sealed record CardChoice(Guid? Id, string Label);

    private sealed record MemoChoice(Guid? Id, string Label);

    private sealed record BrushChoice(int Size, string Label);

    private sealed record ReplaceChoice(Guid? Id, string Label);
}
