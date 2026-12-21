using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Novelsoul;

/// <summary>
/// Standalone expandable Codex window (Phase 5 / DSH Task 17):
/// Left pane = hierarchical folder tree + system Characters folder + Trash;
/// Middle pane = searchable/filterable card grid or list;
/// Right pane = detail &amp; structured template editor (Text, MindMap, OrgChart, FamilyTree,
/// RelationDiagram, Timeline, StatTable, or live-synced Character detail).
/// </summary>
public sealed class CodexWindow : Window
{
    private const int DebounceMilliseconds = 700;

    private readonly Book book;
    private readonly List<CodexFolder> previewFolders;
    private readonly HashSet<Guid> collapsedFolderIds = new();
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(DebounceMilliseconds) };

    // Top bar
    private readonly Button toggleTreeBtn;
    private readonly TextBlock headerTitle = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = CharacterUi.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock headerStats = new() { FontSize = 11.5, Foreground = CharacterUi.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    private readonly Button fullDetailBtn;

    // Three-pane grid columns
    private readonly ColumnDefinition leftCol = new() { Width = new GridLength(196), MinWidth = 156 };
    private readonly ColumnDefinition leftSplitCol = new() { Width = new GridLength(5) };
    private readonly ColumnDefinition midCol = new() { Width = new GridLength(276), MinWidth = 220 };
    private readonly ColumnDefinition midSplitCol = new() { Width = new GridLength(5) };
    private readonly ColumnDefinition rightCol = new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 };
    private readonly Border leftPane;
    private readonly Border midPane;
    private readonly GridSplitter leftSplitter;
    private readonly GridSplitter midSplitter;

    // Left pane controls
    private readonly ListBox folderList = new();
    private readonly Button newFolderBtn;
    private readonly Button newSubfolderBtn;
    private readonly Button renameFolderBtn;
    private readonly Button moveFolderUpBtn;
    private readonly Button moveFolderDownBtn;
    private readonly Button deleteFolderBtn;

    // Middle pane controls
    private readonly TextBox searchBox = new();
    private readonly TextBlock searchHint = new() { FontSize = 12, Foreground = CharacterUi.Muted, Opacity = 0.65, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button clearSearchBtn = new();
    private readonly UIElement filterSwatchStrip;
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> filterSwatches = new();
    private readonly ComboBox kindFilterBox = new() { Height = 24, FontSize = 11.5, MinWidth = 92 };
    private readonly Button viewModeBtn;
    private readonly WrapPanel memoCreateBar = new() { Margin = new Thickness(0, 6, 0, 6) };
    private readonly WrapPanel charCreateBar = new() { Margin = new Thickness(0, 6, 0, 6), Visibility = Visibility.Collapsed };
    private readonly Button newTextBtn;
    private readonly Button newTemplateBtn;
    private readonly Button newCharBtn;
    private readonly Button openGraphFromListBtn;
    private readonly ListBox cardList = new();
    private readonly TextBlock emptyListText = new() { FontSize = 12, Foreground = CharacterUi.Muted, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(12), Visibility = Visibility.Collapsed };
    private readonly Border memoFilterRow = new();

    // Right pane controls
    private readonly Border detailFrame = new();
    private readonly Grid memoDetailRoot = new();
    private readonly TextBox detailTitleBox = new();
    private readonly TextBlock detailTitleHint = new() { FontSize = 17, Foreground = CharacterUi.Muted, Opacity = 0.6, IsHitTestVisible = false };
    private readonly TextBlock folderCaption = new() { FontSize = 11.5, Foreground = CharacterUi.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
    private readonly ComboBox detailFolderBox = new() { Height = 24, FontSize = 11.5, MinWidth = 104, Margin = new Thickness(0, 0, 6, 2) };
    private readonly UIElement editorSwatchStrip;
    private readonly List<(string? Key, Border Ring, Ellipse Dot)> editorSwatches = new();
    private readonly Button pinBtn;
    private readonly Button floatBtn;
    private readonly Button copyTextBtn;
    private readonly Button exportTxtBtn;
    private readonly Button jumpSourceBtn;
    private readonly Button deleteBtn;
    private readonly Button retryBtn;
    private readonly WrapPanel mapLinksBar = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock statusText = new() { FontSize = 11.5, Foreground = CharacterUi.Muted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border textEditorHost = new();
    private readonly TextBox detailBodyBox = new();
    private readonly TextBlock detailBodyHint = new() { FontSize = 13.5, Foreground = CharacterUi.Muted, Opacity = 0.6, IsHitTestVisible = false };
    private readonly CodexTreeEditor treeEditor = new() { Visibility = Visibility.Collapsed };
    private readonly CodexDiagramEditor diagramEditor = new() { Visibility = Visibility.Collapsed };
    private readonly CodexTimelineEditor timelineEditor = new() { Visibility = Visibility.Collapsed };
    private readonly CodexStatTableEditor statTableEditor = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock emptyDetailText = new() { FontSize = 13, Foreground = CharacterUi.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    // Character detail view (right pane when Characters folder is active)
    private readonly ScrollViewer charDetailScroll = new() { Visibility = Visibility.Collapsed, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel charDetailPanel = new() { Margin = new Thickness(4) };
    private readonly TextBlock charSyncHint = new() { FontSize = 11.5, Foreground = CharacterUi.AccentText, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox charNameBox = CharacterUi.Input("CharName");
    private readonly TextBox charFactionBox = CharacterUi.Input("CharFaction");
    private readonly TextBox charTagsBox = CharacterUi.Input("CharTags");
    private readonly TextBox charSummaryBox = CharacterUi.Input("CharSummary", height: 76, multiline: true);
    private readonly Button saveCharQuickBtn;
    private readonly Button openCharDetailBtn;
    private readonly Button openCharGraphBtn;
    private readonly TextBlock charMetaSummary = new() { FontSize = 12, Foreground = CharacterUi.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    // State
    private FolderSelection folderSelection = FolderSelection.All();
    private string? colorFilter;
    private CodexTemplateKind? kindFilter;
    private bool gridViewMode;
    private bool treeCollapsed;
    private bool fullDetailMode;
    private Guid? currentMemoId;
    private Guid? editingMemoId;
    private Guid? currentCharacterId;
    private bool loading;
    private bool dirty;
    private bool forceClosed;

    public CodexWindow(Book book)
    {
        this.book = book;
        previewFolders = CodexRules.CreateDefaultFolders();

        Width = 1180;
        Height = 760;
        MinWidth = 840;
        MinHeight = 560;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        Background = CharacterUi.Wash;

        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top bar
        var topBar = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var topDock = new DockPanel { LastChildFill = true };
        toggleTreeBtn = CharacterUi.MakeButton("☰", ToggleTreePane, CharacterUi.OutlineButtonStyle());
        toggleTreeBtn.Padding = new Thickness(8, 3, 8, 3);
        toggleTreeBtn.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(toggleTreeBtn, Dock.Left);
        topDock.Children.Add(toggleTreeBtn);

        fullDetailBtn = CharacterUi.MakeButton("", ToggleFullDetailMode, CharacterUi.OutlineButtonStyle());
        fullDetailBtn.Padding = new Thickness(8, 3, 8, 3);
        fullDetailBtn.FontSize = 12;
        DockPanel.SetDock(fullDetailBtn, Dock.Right);
        topDock.Children.Add(fullDetailBtn);

        DockPanel.SetDock(headerStats, Dock.Right);
        topDock.Children.Add(headerStats);
        topDock.Children.Add(headerTitle);
        topBar.Child = topDock;
        Grid.SetRow(topBar, 0);
        outer.Children.Add(topBar);

        // Main 3-pane body
        var body = new Grid { Margin = new Thickness(8) };
        body.ColumnDefinitions.Add(leftCol);
        body.ColumnDefinitions.Add(leftSplitCol);
        body.ColumnDefinitions.Add(midCol);
        body.ColumnDefinitions.Add(midSplitCol);
        body.ColumnDefinitions.Add(rightCol);

        // --- Left pane: folder tree ---
        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        folderList.BorderThickness = new Thickness(0);
        folderList.Background = Brushes.Transparent;
        folderList.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollBarVisibility(folderList, ScrollBarVisibility.Disabled);
        folderList.SelectionChanged += (_, _) => OnFolderSelectionChanged();
        Grid.SetRow(folderList, 0);
        leftGrid.Children.Add(folderList);

        var folderActions = new WrapPanel { Margin = new Thickness(4, 6, 4, 2) };
        newFolderBtn = MakeCompactBtn("", () => CreateFolderInteractive(parentId: null));
        newSubfolderBtn = MakeCompactBtn("", CreateSubfolderInteractive);
        renameFolderBtn = MakeCompactBtn("", RenameSelectedFolderInteractive);
        moveFolderUpBtn = MakeCompactBtn("↑", () => ReorderSelectedFolder(-1));
        moveFolderDownBtn = MakeCompactBtn("↓", () => ReorderSelectedFolder(1));
        deleteFolderBtn = MakeCompactBtn("", DeleteSelectedFolderInteractive);
        deleteFolderBtn.Foreground = CharacterUi.Danger;
        foreach (Button btn in new[] { newFolderBtn, newSubfolderBtn, renameFolderBtn, moveFolderUpBtn, moveFolderDownBtn, deleteFolderBtn })
            folderActions.Children.Add(btn);
        Grid.SetRow(folderActions, 1);
        leftGrid.Children.Add(folderActions);

        leftPane = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(6),
            Child = leftGrid
        };
        Grid.SetColumn(leftPane, 0);
        body.Children.Add(leftPane);

        leftSplitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent };
        Grid.SetColumn(leftSplitter, 1);
        body.Children.Add(leftSplitter);

        // --- Middle pane: search, filters, card grid/list ---
        var midGrid = new Grid();
        midGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        midGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        midGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        midGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var searchFrame = new Border
        {
            Background = Brushes.White,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 3, 5, 3)
        };
        var searchGrid = new Grid();
        searchBox.BorderThickness = new Thickness(0);
        searchBox.Background = Brushes.Transparent;
        searchBox.Padding = new Thickness(0, 0, 18, 0);
        searchBox.FontSize = 12;
        searchBox.TextChanged += (_, _) =>
        {
            UpdateSearchChrome();
            RefreshCards(keepSelection: true);
        };
        searchHint.Margin = new Thickness(2, 0, 18, 0);
        clearSearchBtn.Content = "×";
        clearSearchBtn.Width = 18;
        clearSearchBtn.Height = 18;
        clearSearchBtn.Padding = new Thickness(0);
        clearSearchBtn.Background = Brushes.Transparent;
        clearSearchBtn.BorderThickness = new Thickness(0);
        clearSearchBtn.Foreground = CharacterUi.Muted;
        clearSearchBtn.HorizontalAlignment = HorizontalAlignment.Right;
        clearSearchBtn.Visibility = Visibility.Collapsed;
        clearSearchBtn.Cursor = Cursors.Hand;
        clearSearchBtn.Click += (_, _) => searchBox.Text = string.Empty;
        searchGrid.Children.Add(searchBox);
        searchGrid.Children.Add(searchHint);
        searchGrid.Children.Add(clearSearchBtn);
        searchFrame.Child = searchGrid;
        Grid.SetRow(searchFrame, 0);
        midGrid.Children.Add(searchFrame);

        var filterStack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        filterSwatchStrip = MemoTheme.BuildSwatchStrip(filterSwatches, SetColorFilter, includeAllOption: true, dotSize: 12);
        filterStack.Children.Add(filterSwatchStrip);
        var kindAndView = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 5, 0, 0) };
        kindFilterBox.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            kindFilter = (kindFilterBox.SelectedItem as ComboBoxItem)?.Tag as CodexTemplateKind?;
            RefreshCards(keepSelection: true);
        };
        DockPanel.SetDock(kindFilterBox, Dock.Left);
        kindAndView.Children.Add(kindFilterBox);
        viewModeBtn = MakeCompactBtn("", ToggleViewMode);
        viewModeBtn.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(viewModeBtn, Dock.Right);
        kindAndView.Children.Add(viewModeBtn);
        filterStack.Children.Add(kindAndView);
        memoFilterRow.Child = filterStack;
        Grid.SetRow(memoFilterRow, 1);
        midGrid.Children.Add(memoFilterRow);

        newTextBtn = CharacterUi.MakeButton("", CreateTextMemo, CharacterUi.PrimaryButtonStyle());
        newTextBtn.FontSize = 11.5;
        newTextBtn.Padding = new Thickness(8, 4, 8, 4);
        newTextBtn.Margin = new Thickness(0, 0, 6, 4);
        newTemplateBtn = CharacterUi.MakeButton("", OpenTemplatePickerAndCreate, CharacterUi.OutlineButtonStyle());
        newTemplateBtn.FontSize = 11.5;
        newTemplateBtn.Padding = new Thickness(8, 4, 8, 4);
        newTemplateBtn.Margin = new Thickness(0, 0, 0, 4);
        memoCreateBar.Children.Add(newTextBtn);
        memoCreateBar.Children.Add(newTemplateBtn);

        newCharBtn = CharacterUi.MakeButton("", CreateCharacterInCodex, CharacterUi.PrimaryButtonStyle());
        newCharBtn.FontSize = 11.5;
        newCharBtn.Padding = new Thickness(8, 4, 8, 4);
        newCharBtn.Margin = new Thickness(0, 0, 6, 4);
        openGraphFromListBtn = CharacterUi.MakeButton("", () => OpenCharacterGraphRequested?.Invoke(currentCharacterId ?? Guid.Empty), CharacterUi.OutlineButtonStyle());
        openGraphFromListBtn.FontSize = 11.5;
        openGraphFromListBtn.Padding = new Thickness(8, 4, 8, 4);
        openGraphFromListBtn.Margin = new Thickness(0, 0, 0, 4);
        charCreateBar.Children.Add(newCharBtn);
        charCreateBar.Children.Add(openGraphFromListBtn);

        var createHost = new Grid();
        createHost.Children.Add(memoCreateBar);
        createHost.Children.Add(charCreateBar);
        Grid.SetRow(createHost, 2);
        midGrid.Children.Add(createHost);

        var listLayer = new Grid();
        cardList.BorderThickness = new Thickness(0);
        cardList.Background = Brushes.Transparent;
        cardList.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollBarVisibility(cardList, ScrollBarVisibility.Disabled);
        cardList.SelectionChanged += (_, _) => OnCardSelectionChanged();
        cardList.MouseDoubleClick += (_, _) =>
        {
            if (folderSelection.Kind == FolderSelectionKind.Characters && currentCharacterId is { } cid)
                OpenCharacterRequested?.Invoke(cid);
        };
        cardList.ContextMenuOpening += (_, _) => BuildCardContextMenu();
        listLayer.Children.Add(cardList);
        listLayer.Children.Add(emptyListText);
        Grid.SetRow(listLayer, 3);
        midGrid.Children.Add(listLayer);

        midPane = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8),
            Child = midGrid
        };
        Grid.SetColumn(midPane, 2);
        body.Children.Add(midPane);

        midSplitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent };
        Grid.SetColumn(midSplitter, 3);
        body.Children.Add(midSplitter);

        // --- Right pane: detail & structured editor ---
        memoDetailRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        memoDetailRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        memoDetailRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        memoDetailRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        memoDetailRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var titleHost = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        detailTitleBox.FontSize = 17;
        detailTitleBox.FontWeight = FontWeights.SemiBold;
        detailTitleBox.Foreground = CharacterUi.Ink;
        detailTitleBox.Background = Brushes.Transparent;
        detailTitleBox.BorderThickness = new Thickness(0, 0, 0, 1);
        detailTitleBox.Padding = new Thickness(2, 2, 2, 4);
        detailTitleBox.TextChanged += (_, _) => OnMemoTextChanged();
        detailTitleHint.Margin = new Thickness(4, 2, 2, 4);
        titleHost.Children.Add(detailTitleBox);
        titleHost.Children.Add(detailTitleHint);
        Grid.SetRow(titleHost, 0);
        memoDetailRoot.Children.Add(titleHost);

        var detailTools = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        var folderGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 2) };
        folderGroup.Children.Add(folderCaption);
        detailFolderBox.SelectionChanged += (_, _) => OnDetailFolderChanged();
        folderGroup.Children.Add(detailFolderBox);
        detailTools.Children.Add(folderGroup);

        editorSwatchStrip = MemoTheme.BuildSwatchStrip(editorSwatches, PickEditorColor, includeAllOption: false, dotSize: 12);
        if (editorSwatchStrip is FrameworkElement swEl)
        {
            swEl.Margin = new Thickness(0, 0, 8, 2);
            swEl.VerticalAlignment = VerticalAlignment.Center;
        }
        detailTools.Children.Add(editorSwatchStrip);

        pinBtn = MakeCompactBtn("", TogglePinCurrent);
        floatBtn = MakeCompactBtn("", OpenTileCurrent);
        copyTextBtn = MakeCompactBtn("", CopyCurrentMemoText);
        exportTxtBtn = MakeCompactBtn("", ExportCurrentMemoTxt);
        jumpSourceBtn = MakeCompactBtn("", JumpSourceCurrent);
        jumpSourceBtn.Visibility = Visibility.Collapsed;
        deleteBtn = MakeCompactBtn("", DeleteOrRestoreCurrent);
        deleteBtn.Foreground = CharacterUi.Danger;
        retryBtn = MakeCompactBtn("", () => FlushNow());
        retryBtn.Visibility = Visibility.Collapsed;
        foreach (Button btn in new[] { pinBtn, floatBtn, copyTextBtn, exportTxtBtn, jumpSourceBtn, deleteBtn, retryBtn })
            detailTools.Children.Add(btn);
        Grid.SetRow(detailTools, 1);
        memoDetailRoot.Children.Add(detailTools);

        Grid.SetRow(mapLinksBar, 2);
        memoDetailRoot.Children.Add(mapLinksBar);

        var editorHost = new Grid();
        var bodyHost = new Grid();
        detailBodyBox.FontSize = 14;
        detailBodyBox.Foreground = CharacterUi.Ink;
        detailBodyBox.Background = Brushes.Transparent;
        detailBodyBox.BorderThickness = new Thickness(0);
        detailBodyBox.AcceptsReturn = true;
        detailBodyBox.TextWrapping = TextWrapping.Wrap;
        detailBodyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        detailBodyBox.TextChanged += (_, _) => OnMemoTextChanged();
        detailBodyHint.Margin = new Thickness(4, 2, 2, 2);
        bodyHost.Children.Add(detailBodyBox);
        bodyHost.Children.Add(detailBodyHint);
        textEditorHost.Child = bodyHost;

        treeEditor.StructureChanged += OnStructureChanged;
        treeEditor.OpenCharacterRequested += cid => OpenCharacterRequested?.Invoke(cid);
        diagramEditor.StructureChanged += OnStructureChanged;
        timelineEditor.StructureChanged += OnStructureChanged;
        statTableEditor.StructureChanged += OnStructureChanged;
        statTableEditor.TitleProvider = () => detailTitleBox.Text;
        statTableEditor.StatusFeedback = msg =>
        {
            statusText.Foreground = CharacterUi.AccentText;
            statusText.Text = msg;
        };

        editorHost.Children.Add(textEditorHost);
        editorHost.Children.Add(treeEditor);
        editorHost.Children.Add(diagramEditor);
        editorHost.Children.Add(timelineEditor);
        editorHost.Children.Add(statTableEditor);
        Grid.SetRow(editorHost, 3);
        memoDetailRoot.Children.Add(editorHost);

        var statusBar = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        statusBar.Children.Add(statusText);
        Grid.SetRow(statusBar, 4);
        memoDetailRoot.Children.Add(statusBar);

        // Character detail view
        var syncBanner = new Border
        {
            Background = CharacterUi.AccentSoft,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 12),
            Child = charSyncHint
        };
        charDetailPanel.Children.Add(syncBanner);

        var charActionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        openCharDetailBtn = CharacterUi.MakeButton("", () =>
        {
            if (currentCharacterId is { } cid) OpenCharacterRequested?.Invoke(cid);
        }, CharacterUi.PrimaryButtonStyle());
        openCharDetailBtn.Margin = new Thickness(0, 0, 8, 4);
        openCharGraphBtn = CharacterUi.MakeButton("", () =>
        {
            OpenCharacterGraphRequested?.Invoke(currentCharacterId ?? Guid.Empty);
        }, CharacterUi.OutlineButtonStyle());
        openCharGraphBtn.Margin = new Thickness(0, 0, 8, 4);
        saveCharQuickBtn = CharacterUi.MakeButton("", SaveQuickCharacterEdits, CharacterUi.OutlineButtonStyle());
        saveCharQuickBtn.Margin = new Thickness(0, 0, 8, 4);
        charActionRow.Children.Add(openCharDetailBtn);
        charActionRow.Children.Add(openCharGraphBtn);
        charActionRow.Children.Add(saveCharQuickBtn);
        charDetailPanel.Children.Add(charActionRow);

        charDetailPanel.Children.Add(LabeledField("Char.Name", charNameBox));
        charDetailPanel.Children.Add(LabeledField("Char.Faction", charFactionBox));
        charDetailPanel.Children.Add(LabeledField("Char.Tags", charTagsBox));
        charDetailPanel.Children.Add(LabeledField("Char.Summary", charSummaryBox));
        charDetailPanel.Children.Add(charMetaSummary);
        charDetailScroll.Content = charDetailPanel;

        var rightLayer = new Grid();
        rightLayer.Children.Add(memoDetailRoot);
        rightLayer.Children.Add(charDetailScroll);
        rightLayer.Children.Add(emptyDetailText);

        detailFrame.Background = CharacterUi.Paper;
        detailFrame.BorderBrush = CharacterUi.Line;
        detailFrame.BorderThickness = new Thickness(1);
        detailFrame.CornerRadius = new CornerRadius(7);
        detailFrame.Padding = new Thickness(14, 12, 14, 10);
        detailFrame.Child = rightLayer;
        Grid.SetColumn(detailFrame, 4);
        body.Children.Add(detailFrame);

        Grid.SetRow(body, 1);
        outer.Children.Add(body);
        Content = outer;

        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            FlushNow();
        };

        Localization.Changed += OnLanguageChanged;
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            debounce.Stop();
            Localization.Changed -= OnLanguageChanged;
        };

        ApplyLanguage();
        RefreshAll();
    }

    // Host callbacks
    public Func<string?>? SaveRequested { get; set; }
    public Action<Guid>? OpenTileRequested { get; set; }
    public Action<Guid>? OpenCharacterRequested { get; set; }
    public Action<Guid>? OpenCharacterGraphRequested { get; set; }
    public Action<Guid, MemoSource>? JumpToSourceRequested { get; set; }
    public Action<Guid, Guid>? OpenMapMarkerRequested { get; set; }
    public Action<Guid?>? DataChanged { get; set; }

    // Test hooks
    public Func<string, string?>? PromptOverride { get; set; }
    public Func<string, bool>? ConfirmHook { get; set; }

    // Public properties for host & tests
    public Guid BookId => book.Id;
    public bool HasUnsavedChanges => dirty;
    public Guid? CurrentMemoId => currentMemoId;
    public Guid? CurrentCharacterId => currentCharacterId;
    public bool IsGridViewMode => gridViewMode;
    public ListBox FolderList => folderList;
    public ListBox CardList => cardList;
    public TextBox SearchBox => searchBox;
    public ComboBox KindFilterBox => kindFilterBox;
    public Button ViewModeButton => viewModeBtn;
    public Button NewTextButton => newTextBtn;
    public Button NewTemplateButton => newTemplateBtn;
    public Button NewCharacterButton => newCharBtn;
    public Button OpenCharacterGraphButton => openGraphFromListBtn;
    public Button NewFolderButton => newFolderBtn;
    public Button NewSubfolderButton => newSubfolderBtn;
    public Button RenameFolderButton => renameFolderBtn;
    public Button DeleteFolderButton => deleteFolderBtn;
    public TextBox DetailTitleBox => detailTitleBox;
    public TextBox DetailBodyBox => detailBodyBox;
    public ComboBox DetailFolderBox => detailFolderBox;
    public Button PinButton => pinBtn;
    public Button FloatButton => floatBtn;
    public Button CopyTextButton => copyTextBtn;
    public Button ExportTxtButton => exportTxtBtn;
    public Button JumpSourceButton => jumpSourceBtn;
    public WrapPanel MapLinksBar => mapLinksBar;
    public Button? FirstMapJumpButton => mapLinksBar.Children.OfType<Button>().FirstOrDefault();
    public Button FullDetailButton => fullDetailBtn;
    public Button DeleteButton => deleteBtn;
    public Button RetryButton => retryBtn;
    public TextBlock StatusText => statusText;
    public CodexTreeEditor TreeEditor => treeEditor;
    public CodexDiagramEditor DiagramEditor => diagramEditor;
    public CodexTimelineEditor TimelineEditor => timelineEditor;
    public CodexStatTableEditor StatTableEditor => statTableEditor;
    public Button OpenCharacterDetailButton => openCharDetailBtn;
    public Button OpenCharacterGraphDetailButton => openCharGraphBtn;
    public Button SaveCharQuickButton => saveCharQuickBtn;
    public TextBox CharNameBox => charNameBox;
    public TextBox CharFactionBox => charFactionBox;
    public TextBox CharTagsBox => charTagsBox;
    public TextBox CharSummaryBox => charSummaryBox;

    private List<CodexFolder> ActiveFolders =>
        book.CodexFolders is { Count: > 0 } live ? live : previewFolders;

    private List<CodexFolder> MaterializeFolders()
    {
        if (book.CodexFolders == null || book.CodexFolders.Count == 0)
        {
            book.CodexFolders = previewFolders.Select(f => f.Clone()).ToList();
        }
        return CodexRules.EnsureDefaultFolders(book);
    }

    public void SelectAllFolder()
    {
        if (!FlushNow() && dirty) return;
        folderSelection = FolderSelection.All();
        SyncFolderSelectionUi();
        RefreshCards(keepSelection: false);
    }

    public void SelectCharactersFolder()
    {
        if (!FlushNow() && dirty) return;
        folderSelection = FolderSelection.Characters();
        SyncFolderSelectionUi();
        RefreshCards(keepSelection: false);
    }

    public void SelectIdeasFolder()
    {
        CodexFolder? ideas = CodexRules.FindSystemFolder(ActiveFolders, CodexRules.IdeasKey);
        if (ideas != null) SelectFolderById(ideas.Id);
    }

    public void SelectFolderById(Guid folderId)
    {
        if (!FlushNow() && dirty) return;
        CodexFolder? f = ActiveFolders.FirstOrDefault(x => x.Id == folderId);
        if (f == null) return;
        folderSelection = string.Equals(f.SystemKey, CodexRules.CharactersKey, StringComparison.Ordinal)
            ? FolderSelection.Characters()
            : FolderSelection.Folder(f.Id);
        SyncFolderSelectionUi();
        RefreshCards(keepSelection: false);
    }

    public void SelectItemById(Guid id)
    {
        if (!FlushNow() && dirty) return;
        if (book.Knowledge?.FindCard(id) is { } card && CharacterModel.IsCharacter(book, card))
        {
            folderSelection = FolderSelection.Characters();
            currentCharacterId = id;
            SyncFolderSelectionUi();
            RefreshCards(keepSelection: true);
            LoadCharacterDetail();
            return;
        }
        Memo? memo = MemoModel.Find(book, id);
        if (memo != null && memo.Deleted)
        {
            folderSelection = FolderSelection.Trash();
        }
        else
        {
            folderSelection = FolderSelection.All();
        }
        currentMemoId = id;
        SyncFolderSelectionUi();
        RefreshCards(keepSelection: true);
        LoadMemoDetail();
    }

    public Memo? CreateFromTemplate(string templateId)
    {
        if (!FlushNow() && dirty) return null;
        Guid? targetFolderId = null;
        if (folderSelection.Kind == FolderSelectionKind.Folder && folderSelection.FolderId is { } fid)
        {
            CodexFolder? f = ActiveFolders.FirstOrDefault(x => x.Id == fid);
            if (f != null && CodexRules.CanAcceptMemos(f) &&
                !string.Equals(f.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal))
            {
                MaterializeFolders();
                targetFolderId = fid;
            }
        }
        if (folderSelection.Kind is FolderSelectionKind.Characters or FolderSelectionKind.Trash)
        {
            folderSelection = FolderSelection.All();
        }
        Memo created = CodexTemplateCatalog.Instantiate(templateId, book, targetFolderId);
        currentMemoId = created.Id;
        editingMemoId = created.Id;
        dirty = true;
        FlushNow();
        RefreshFolders();
        RefreshCards(keepSelection: true);
        LoadMemoDetail();
        return created;
    }

    public void SyncFromBook()
    {
        if (forceClosed) return;
        if (dirty)
        {
            RefreshFolders();
            if (folderSelection.Kind == FolderSelectionKind.Characters)
            {
                RefreshCards(keepSelection: true);
                LoadCharacterDetail();
            }
            return;
        }
        RefreshAll();
    }

    public bool FlushNow()
    {
        debounce.Stop();
        if (forceClosed) return true;
        CommitMemoEditor();
        if (!dirty) return true;

        Guid? savedId = editingMemoId;
        statusText.Text = Localization.T("Memo.Saving");
        statusText.Foreground = CharacterUi.Muted;
        retryBtn.Visibility = Visibility.Collapsed;

        string? error = SaveRequested?.Invoke();
        if (error == null)
        {
            dirty = false;
            statusText.Text = Localization.T("Memo.Saved", DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
            RefreshFolders();
            RefreshCards(keepSelection: true);
            DataChanged?.Invoke(savedId);
            return true;
        }

        statusText.Text = Localization.T("Memo.SaveFailed", error);
        statusText.Foreground = CharacterUi.Danger;
        retryBtn.Visibility = Visibility.Visible;
        return false;
    }

    public void CloseWithoutFlush()
    {
        forceClosed = true;
        debounce.Stop();
        dirty = false;
        Close();
    }

    public void ApplyLanguage()
    {
        Title = Localization.T("Codex.WindowTitle", book.Title);
        headerTitle.Text = book.Title + " · " + Localization.T("Memo.Tab");
        toggleTreeBtn.ToolTip = Localization.T("Codex.ToggleTree");
        AutomationProperties.SetName(toggleTreeBtn, Localization.T("Codex.ToggleTree"));
        fullDetailBtn.Content = Localization.T(fullDetailMode ? "Codex.ExitFullDetail" : "Codex.FullDetail");

        newFolderBtn.Content = Localization.T("Codex.Folder.New");
        newSubfolderBtn.Content = Localization.T("Codex.Folder.NewSub");
        renameFolderBtn.Content = Localization.T("Codex.Folder.Rename");
        moveFolderUpBtn.ToolTip = Localization.T("Codex.Folder.MoveUp");
        moveFolderDownBtn.ToolTip = Localization.T("Codex.Folder.MoveDown");
        deleteFolderBtn.Content = Localization.T("Codex.Folder.Delete");

        searchHint.Text = Localization.T("Codex.SearchHint");
        viewModeBtn.Content = Localization.T(gridViewMode ? "Codex.ViewList" : "Codex.ViewGrid");
        newTextBtn.Content = Localization.T("Codex.NewText");
        newTemplateBtn.Content = Localization.T("Codex.NewFromTemplate");
        newCharBtn.Content = Localization.T("Char.New");
        openGraphFromListBtn.Content = Localization.T("Char.Graph");
        folderCaption.Text = Localization.T("Codex.Folder.BelongsTo");
        floatBtn.Content = Localization.T("Memo.Float");
        copyTextBtn.Content = Localization.T("Codex.Action.CopyText");
        exportTxtBtn.Content = Localization.T("Codex.Action.ExportTxt");
        jumpSourceBtn.Content = Localization.T("Memo.JumpSource");
        retryBtn.Content = Localization.T("Memo.Retry");
        emptyDetailText.Text = Localization.T("Codex.SelectPrompt");

        charSyncHint.Text = Localization.T("Codex.Char.SyncHint");
        openCharDetailBtn.Content = Localization.T("Codex.Char.OpenDetail");
        openCharGraphBtn.Content = Localization.T("Codex.Char.OpenGraph");
        saveCharQuickBtn.Content = Localization.T("Codex.Char.SaveQuick");

        MemoTheme.RefreshSwatchTooltips(filterSwatches);
        MemoTheme.RefreshSwatchTooltips(editorSwatches);
        PopulateKindFilter();
        treeEditor.ApplyLanguage();
        diagramEditor.ApplyLanguage();
        timelineEditor.ApplyLanguage();
        statTableEditor.ApplyLanguage();
        RefreshAll();
    }

    private void RefreshAll()
    {
        headerTitle.Text = book.Title + " · " + Localization.T("Memo.Tab");
        int memoCount = MemoModel.List(book, string.Empty, deletedToo: false).Count;
        int charCount = CharacterModel.Characters(book).Count;
        headerStats.Text = Localization.T("Codex.CountEntries", memoCount, charCount);
        RefreshFolders();
        RefreshCards(keepSelection: true);
        if (folderSelection.Kind == FolderSelectionKind.Characters) LoadCharacterDetail();
        else LoadMemoDetail();
    }

    private void RefreshFolders()
    {
        loading = true;
        try
        {
            folderList.Items.Clear();
            List<CodexFolder> folders = ActiveFolders;
            List<MemoRow> activeMemos = MemoModel.List(book, string.Empty, deletedToo: false);
            int charCount = CharacterModel.Characters(book).Count;
            int trashCount = MemoModel.ListDeleted(book, string.Empty).Count;

            folderList.Items.Add(BuildFolderItem(FolderSelection.All(), "📚", Localization.T("Codex.Folder.All"), activeMemos.Count, 0, false));
            folderList.Items.Add(BuildFolderItem(FolderSelection.Characters(), "👤", Localization.T("Codex.Folder.Characters"), charCount, 0, false));

            foreach ((CodexFolder folder, int depth) in CodexRules.FlattenTree(folders, collapsedFolderIds))
            {
                if (string.Equals(folder.SystemKey, CodexRules.CharactersKey, StringComparison.Ordinal))
                    continue;
                int count = activeMemos.Count(row => CodexRules.MemoBelongsToFolder(folders, row, folder, includeSubfolders: true));
                bool hasChildren = folders.Any(f => f.ParentId == folder.Id);
                string icon = string.Equals(folder.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal) ? "💡" : "📁";
                folderList.Items.Add(BuildFolderItem(FolderSelection.Folder(folder.Id), icon, CodexRules.DisplayName(folder), count, depth, hasChildren));
            }

            folderList.Items.Add(BuildFolderItem(FolderSelection.Trash(), "🗑", Localization.T("Codex.Folder.Trash"), trashCount, 0, false));
            SyncFolderSelectionUi();
            UpdateFolderButtons();
        }
        finally { loading = false; }
    }

    private ListBoxItem BuildFolderItem(FolderSelection selection, string icon, string label, int count, int depth, bool hasChildren)
    {
        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(depth * 14, 1, 0, 1) };
        var countText = new TextBlock
        {
            Text = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : "",
            FontSize = 10.5,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 2, 0)
        };
        DockPanel.SetDock(countText, Dock.Right);
        dock.Children.Add(countText);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (hasChildren && selection.FolderId is { } fid)
        {
            bool collapsed = collapsedFolderIds.Contains(fid);
            var toggle = new TextBlock
            {
                Text = collapsed ? "▸" : "▾",
                FontSize = 11,
                Foreground = CharacterUi.Muted,
                Width = 14,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.MouseLeftButtonDown += (_, e) =>
            {
                if (!collapsedFolderIds.Add(fid)) collapsedFolderIds.Remove(fid);
                RefreshFolders();
                e.Handled = true;
            };
            left.Children.Add(toggle);
        }
        left.Children.Add(new TextBlock { Text = icon, FontSize = 12, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        left.Children.Add(new TextBlock { Text = label, FontSize = 12.5, Foreground = CharacterUi.Ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        dock.Children.Add(left);

        var item = new ListBoxItem
        {
            Content = dock,
            Tag = selection,
            Padding = new Thickness(6, 5, 6, 5),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(item, label);
        return item;
    }

    private void SyncFolderSelectionUi()
    {
        bool prev = loading;
        loading = true;
        try
        {
            foreach (ListBoxItem item in folderList.Items.OfType<ListBoxItem>())
            {
                if (item.Tag is FolderSelection sel && sel == folderSelection)
                {
                    folderList.SelectedItem = item;
                    return;
                }
            }
            if (folderList.Items.Count > 0) folderList.SelectedIndex = 0;
        }
        finally { loading = prev; }
    }

    private void OnFolderSelectionChanged()
    {
        if (loading) return;
        if (folderList.SelectedItem is not ListBoxItem { Tag: FolderSelection next }) return;
        if (next == folderSelection) return;
        if (!FlushNow() && dirty)
        {
            SyncFolderSelectionUi();
            return;
        }
        folderSelection = next;
        UpdateFolderButtons();
        RefreshCards(keepSelection: false);
        if (folderSelection.Kind == FolderSelectionKind.Characters) LoadCharacterDetail();
        else LoadMemoDetail();
    }

    private void UpdateFolderButtons()
    {
        CodexFolder? selected = folderSelection.Kind == FolderSelectionKind.Folder && folderSelection.FolderId is { } fid
            ? ActiveFolders.FirstOrDefault(f => f.Id == fid)
            : null;
        bool isFolder = selected != null;
        bool protectedSys = CodexRules.IsProtectedSystemFolder(selected);
        newSubfolderBtn.IsEnabled = isFolder && CodexRules.CanHaveSubfolders(selected);
        renameFolderBtn.IsEnabled = isFolder && !protectedSys;
        moveFolderUpBtn.IsEnabled = isFolder;
        moveFolderDownBtn.IsEnabled = isFolder;
        deleteFolderBtn.IsEnabled = isFolder && !protectedSys;
    }

    private void RefreshCards(bool keepSelection)
    {
        bool charMode = folderSelection.Kind == FolderSelectionKind.Characters;
        bool trashMode = folderSelection.Kind == FolderSelectionKind.Trash;
        memoFilterRow.Visibility = charMode || trashMode ? Visibility.Collapsed : Visibility.Visible;
        memoCreateBar.Visibility = charMode || trashMode ? Visibility.Collapsed : Visibility.Visible;
        charCreateBar.Visibility = charMode ? Visibility.Visible : Visibility.Collapsed;

        loading = true;
        try
        {
            cardList.Items.Clear();
            ApplyCardItemsPanel();

            if (charMode)
            {
                List<KbCard> chars = CharacterModel.Characters(book);
                string q = searchBox.Text.Trim();
                if (q.Length > 0)
                    chars = chars.Where(c => CharacterModel.MatchesFilter(book.Knowledge, c, q)).ToList();

                foreach (KbCard card in chars)
                    cardList.Items.Add(BuildCharacterCardItem(card));

                emptyListText.Text = chars.Count == 0
                    ? Localization.T(q.Length > 0 ? "Char.NoMatch" : "Char.Empty")
                    : "";
                emptyListText.Visibility = chars.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                if (keepSelection && currentCharacterId is { } cid)
                {
                    ListBoxItem? match = cardList.Items.OfType<ListBoxItem>()
                        .FirstOrDefault(i => i.Tag is KbCard c && c.Id == cid);
                    if (match != null) cardList.SelectedItem = match;
                }
                if (cardList.SelectedItem == null && cardList.Items.Count > 0)
                {
                    cardList.SelectedIndex = 0;
                    currentCharacterId = (cardList.SelectedItem as ListBoxItem)?.Tag is KbCard first ? first.Id : null;
                }
                else if (cardList.Items.Count == 0)
                {
                    currentCharacterId = null;
                }
            }
            else
            {
                List<CodexFolder> folders = ActiveFolders;
                List<MemoRow> rows = trashMode
                    ? MemoModel.ListDeleted(book, searchBox.Text)
                    : MemoModel.List(book, searchBox.Text, deletedToo: false, colorFilter: colorFilter);

                if (!trashMode && folderSelection.Kind == FolderSelectionKind.Folder &&
                    folderSelection.FolderId is { } fid &&
                    folders.FirstOrDefault(f => f.Id == fid) is { } folder)
                {
                    rows = rows.Where(r => CodexRules.MemoBelongsToFolder(folders, r, folder, includeSubfolders: true)).ToList();
                }

                if (!trashMode && kindFilter is { } kf)
                {
                    rows = rows.Where(r => (r.Structure?.Kind ?? CodexTemplateKind.Text) == kf).ToList();
                }

                foreach (MemoRow row in rows)
                    cardList.Items.Add(BuildMemoCardItem(row, folders, trashMode));

                bool hasQuery = !string.IsNullOrWhiteSpace(searchBox.Text) || colorFilter != null || kindFilter != null;
                emptyListText.Text = rows.Count == 0
                    ? Localization.T(trashMode ? "Memo.DeletedEmpty" : hasQuery ? "Memo.NoMatch" : "Codex.Empty")
                    : "";
                emptyListText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                if (keepSelection && currentMemoId is { } mid)
                {
                    ListBoxItem? match = cardList.Items.OfType<ListBoxItem>()
                        .FirstOrDefault(i => i.Tag is MemoRow r && r.Id == mid);
                    if (match != null) cardList.SelectedItem = match;
                }
                if (cardList.SelectedItem == null && cardList.Items.Count > 0 && !trashMode)
                {
                    cardList.SelectedIndex = 0;
                    currentMemoId = (cardList.SelectedItem as ListBoxItem)?.Tag is MemoRow first ? first.Id : null;
                }
                else if (cardList.Items.Count == 0 && !dirty)
                {
                    currentMemoId = null;
                }
            }
        }
        finally { loading = false; }
    }

    private void ApplyCardItemsPanel()
    {
        string xaml = gridViewMode
            ? """<ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><WrapPanel Orientation="Horizontal"/></ItemsPanelTemplate>"""
            : """<ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel Orientation="Vertical"/></ItemsPanelTemplate>""";
        cardList.ItemsPanel = (ItemsPanelTemplate)XamlReader.Parse(xaml);
    }

    private ListBoxItem BuildMemoCardItem(MemoRow row, IReadOnlyList<CodexFolder> folders, bool deleted)
    {
        MemoColorStyle style = MemoColors.Resolve(row.ColorKey);
        CodexTemplateKind kind = row.Structure?.Kind ?? CodexTemplateKind.Text;
        string title = string.IsNullOrWhiteSpace(row.Title) ? Localization.T("Memo.Untitled") : row.Title;
        string prefix = (!deleted && row.Pinned ? "★ " : "") + (row.Source != null ? "📍 " : "") + CodexRules.KindIcon(kind) + " ";
        string snippet = !string.IsNullOrWhiteSpace(row.Text)
            ? row.Text.Replace('\r', ' ').Replace('\n', ' ')
            : row.Structure?.BuildSummary() ?? "";
        if (snippet.Length > 72) snippet = snippet[..72] + "…";

        var stack = new StackPanel();
        var topRow = new DockPanel { LastChildFill = true };
        if (row.UpdatedAt is { } updated)
        {
            var time = new TextBlock
            {
                Text = updated.ToLocalTime().ToString("MM-dd", CultureInfo.CurrentCulture),
                FontSize = 10,
                Foreground = CharacterUi.Muted,
                Margin = new Thickness(4, 1, 0, 0)
            };
            DockPanel.SetDock(time, Dock.Right);
            topRow.Children.Add(time);
        }
        topRow.Children.Add(new TextBlock
        {
            Text = prefix + title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        stack.Children.Add(topRow);

        if (!string.IsNullOrWhiteSpace(snippet))
        {
            stack.Children.Add(new TextBlock
            {
                Text = snippet,
                FontSize = 11,
                Foreground = CharacterUi.Muted,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 32,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }

        if (folderSelection.Kind == FolderSelectionKind.All && !row.Legacy)
        {
            CodexFolder? folder = row.FolderId is { } fid
                ? folders.FirstOrDefault(f => f.Id == fid)
                : CodexRules.FindSystemFolder(folders, CodexRules.IdeasKey);
            if (folder != null)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "📁 " + CodexRules.DisplayName(folder),
                    FontSize = 10,
                    Foreground = CharacterUi.AccentText,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }
        }

        var border = new Border
        {
            Background = MemoTheme.BrushFromHex(style.Background),
            BorderBrush = MemoTheme.BrushFromHex(style.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = gridViewMode ? new Thickness(0, 0, 6, 6) : new Thickness(0, 0, 0, 5),
            Width = gridViewMode ? 116 : double.NaN,
            Child = stack
        };

        var item = new ListBoxItem
        {
            Content = border,
            Tag = row,
            Padding = new Thickness(0),
            HorizontalContentAlignment = gridViewMode ? HorizontalAlignment.Left : HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(item, title);
        return item;
    }

    private ListBoxItem BuildCharacterCardItem(KbCard card)
    {
        string faction = CharacterModel.GetFaction(card);
        string summary = "";
        if (CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary) is { } sf)
            summary = CharacterModel.ReadText(card, sf);
        var stack = new StackPanel();
        var topRow = new DockPanel { LastChildFill = true };
        if (faction.Length > 0)
        {
            var rgb = CharacterModel.FactionRgb(faction);
            var badge = new Border
            {
                Background = CharacterUi.SoftTint(rgb),
                BorderBrush = CharacterUi.FromRgb(rgb),
                BorderThickness = new Thickness(0.8),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(4, 0, 0, 0),
                Child = new TextBlock { Text = faction, FontSize = 10, Foreground = CharacterUi.FromRgb(rgb) }
            };
            DockPanel.SetDock(badge, Dock.Right);
            topRow.Children.Add(badge);
        }
        topRow.Children.Add(new TextBlock
        {
            Text = "👤 " + card.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        stack.Children.Add(topRow);
        if (!string.IsNullOrWhiteSpace(summary))
        {
            stack.Children.Add(new TextBlock
            {
                Text = summary,
                FontSize = 11,
                Foreground = CharacterUi.Muted,
                MaxHeight = 30,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }
        var border = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = gridViewMode ? new Thickness(0, 0, 6, 6) : new Thickness(0, 0, 0, 5),
            Width = gridViewMode ? 116 : double.NaN,
            Child = stack
        };
        var item = new ListBoxItem
        {
            Content = border,
            Tag = card,
            Padding = new Thickness(0),
            HorizontalContentAlignment = gridViewMode ? HorizontalAlignment.Left : HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(item, card.Title);
        return item;
    }

    private void OnCardSelectionChanged()
    {
        if (loading) return;
        if (folderSelection.Kind == FolderSelectionKind.Characters)
        {
            currentCharacterId = (cardList.SelectedItem as ListBoxItem)?.Tag is KbCard card ? card.Id : null;
            LoadCharacterDetail();
            return;
        }
        if (cardList.SelectedItem is not ListBoxItem { Tag: MemoRow row }) return;
        if (currentMemoId == row.Id) return;
        if (!FlushNow() && dirty) return;
        currentMemoId = row.Id;
        LoadMemoDetail();
    }

    private void LoadMemoDetail()
    {
        charDetailScroll.Visibility = Visibility.Collapsed;
        bool trash = folderSelection.Kind == FolderSelectionKind.Trash;
        if (currentMemoId is not { } id)
        {
            memoDetailRoot.Visibility = Visibility.Collapsed;
            emptyDetailText.Visibility = Visibility.Visible;
            ApplyDetailPaperTheme(null);
            editingMemoId = null;
            return;
        }

        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true).FirstOrDefault(r => r.Id == id);
        if (row == null)
        {
            currentMemoId = null;
            editingMemoId = null;
            memoDetailRoot.Visibility = Visibility.Collapsed;
            emptyDetailText.Visibility = Visibility.Visible;
            ApplyDetailPaperTheme(null);
            return;
        }

        emptyDetailText.Visibility = Visibility.Collapsed;
        memoDetailRoot.Visibility = Visibility.Visible;

        loading = true;
        try
        {
            editingMemoId = id;
            detailTitleBox.Text = row.Title;
            detailBodyBox.Text = row.Text;
            detailTitleBox.IsReadOnly = trash;
            detailBodyBox.IsReadOnly = trash;
            MemoTheme.ApplyPlaceholder(detailTitleBox, detailTitleHint, Localization.T("Memo.TitleHint"));
            MemoTheme.ApplyPlaceholder(detailBodyBox, detailBodyHint, Localization.T("Memo.BodyHint"));
            ApplyDetailPaperTheme(row.ColorKey);

            PopulateDetailFolderBox(row);
            bool editable = !trash;
            bool legacy = row.Legacy;
            detailFolderBox.IsEnabled = editable && !legacy;
            editorSwatchStrip.Visibility = editable && !legacy ? Visibility.Visible : Visibility.Collapsed;
            pinBtn.Visibility = editable && !legacy ? Visibility.Visible : Visibility.Collapsed;
            pinBtn.Content = Localization.T(row.Pinned ? "Memo.Unpin" : "Memo.Pin");
            floatBtn.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            copyTextBtn.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            exportTxtBtn.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            jumpSourceBtn.Visibility = editable && row.Source != null ? Visibility.Visible : Visibility.Collapsed;
            RefreshMapLinksBar(id, editable);
            deleteBtn.Content = Localization.T(trash ? "Memo.Restore" : "Memo.Delete");
            deleteBtn.Foreground = trash ? CharacterUi.Ink : CharacterUi.Danger;

            textEditorHost.Visibility = Visibility.Collapsed;
            treeEditor.Visibility = Visibility.Collapsed;
            diagramEditor.Visibility = Visibility.Collapsed;
            timelineEditor.Visibility = Visibility.Collapsed;
            statTableEditor.Visibility = Visibility.Collapsed;

            CodexStructure? liveStructure = MemoModel.Find(book, id)?.Structure;
            CodexTemplateKind kind = liveStructure?.Kind ?? CodexTemplateKind.Text;
            switch (kind)
            {
                case CodexTemplateKind.MindMap:
                case CodexTemplateKind.OrgChart:
                case CodexTemplateKind.FamilyTree:
                    treeEditor.Visibility = Visibility.Visible;
                    treeEditor.IsEnabled = editable;
                    treeEditor.Bind(book, liveStructure!);
                    break;
                case CodexTemplateKind.RelationDiagram:
                    diagramEditor.Visibility = Visibility.Visible;
                    diagramEditor.IsEnabled = editable;
                    diagramEditor.Bind(liveStructure!);
                    break;
                case CodexTemplateKind.Timeline:
                    timelineEditor.Visibility = Visibility.Visible;
                    timelineEditor.IsEnabled = editable;
                    timelineEditor.Bind(liveStructure!);
                    break;
                case CodexTemplateKind.StatTable:
                    statTableEditor.Visibility = Visibility.Visible;
                    statTableEditor.IsEnabled = editable;
                    statTableEditor.Bind(liveStructure!);
                    break;
                default:
                    textEditorHost.Visibility = Visibility.Visible;
                    break;
            }

            statusText.Foreground = CharacterUi.Muted;
            statusText.Text = row.UpdatedAt is { } u
                ? Localization.T("Memo.Saved", u.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture))
                : "";
            retryBtn.Visibility = Visibility.Collapsed;
            dirty = false;
        }
        finally { loading = false; }
    }

    private void LoadCharacterDetail()
    {
        memoDetailRoot.Visibility = Visibility.Collapsed;
        ApplyDetailPaperTheme(null);
        KbCard? card = currentCharacterId is { } cid ? book.Knowledge?.FindCard(cid) : null;
        if (card == null)
        {
            charDetailScroll.Visibility = Visibility.Collapsed;
            emptyDetailText.Visibility = Visibility.Visible;
            return;
        }
        emptyDetailText.Visibility = Visibility.Collapsed;
        charDetailScroll.Visibility = Visibility.Visible;

        loading = true;
        try
        {
            charNameBox.Text = card.Title;
            charFactionBox.Text = CharacterModel.GetFaction(card);
            charTagsBox.Text = CharacterModel.FormatTags(card);
            KbField? summaryField = CharacterModel.RoleField(book.Knowledge, card, RoleFields.Summary);
            charSummaryBox.Text = CharacterModel.ReadText(card, summaryField);

            var outgoing = CharacterModel.Outgoing(book, card);
            var incoming = CharacterModel.Incoming(book, card);
            var lines = new List<string>();
            if (outgoing.Count > 0)
                lines.Add(Localization.T("Char.Outgoing") + ": " + string.Join(" · ", outgoing.Select(r => $"{r.Name}→{r.TargetName}")));
            if (incoming.Count > 0)
                lines.Add(Localization.T("Char.Incoming") + ": " + string.Join(" · ", incoming.Select(r => $"{r.TargetName}({r.Name})")));
            if (card.Sources.Count > 0)
                lines.Add(Localization.T("Char.Sources") + ": " + Localization.T("Char.SourceCount", card.Sources.Count));
            charMetaSummary.Text = string.Join("\n", lines);
        }
        finally { loading = false; }
    }

    private void SaveQuickCharacterEdits()
    {
        if (currentCharacterId is not { } cid || book.Knowledge?.FindCard(cid) is not { } card) return;
        string trimmedName = charNameBox.Text.Trim();
        if (trimmedName.Length == 0) return;

        KnowledgeBase backup = book.EnsureKnowledge().Clone();
        card.Title = trimmedName;
        CharacterModel.SetFaction(card, charFactionBox.Text);
        CharacterModel.SetTagsFromText(card, charTagsBox.Text);
        if (book.Knowledge.FindType(card.TypeId) is { } type)
        {
            KbField summaryField = CharacterModel.EnsureBaseField(type, RoleFields.Summary, "简介", KbFieldKind.Multiline);
            CharacterModel.WriteText(card, summaryField, charSummaryBox.Text.Trim());
        }
        string? error = SaveRequested?.Invoke();
        if (error != null)
        {
            book.Knowledge = backup;
            statusText.Text = Localization.T("Char.SaveFailed", error);
            return;
        }
        RefreshCards(keepSelection: true);
        LoadCharacterDetail();
        DataChanged?.Invoke(null);
    }

    private void CreateCharacterInCodex()
    {
        string? name = PromptText(Localization.T("Char.New"), Localization.T("Char.Name"), "", Localization.T("Char.NameRequired"));
        if (string.IsNullOrWhiteSpace(name)) return;
        KnowledgeBase previous = book.EnsureKnowledge().Clone();
        KbType roleType = CharacterModel.EnsureRoleType(book);
        KbCard created = CharacterModel.Create(book, name, roleType);
        string? error = SaveRequested?.Invoke();
        if (error != null)
        {
            book.Knowledge = previous;
            return;
        }
        currentCharacterId = created.Id;
        RefreshAll();
        DataChanged?.Invoke(null);
    }

    private void PopulateDetailFolderBox(MemoRow row)
    {
        detailFolderBox.Items.Clear();
        List<CodexFolder> folders = ActiveFolders;
        CodexFolder? ideas = CodexRules.FindSystemFolder(folders, CodexRules.IdeasKey);
        foreach ((CodexFolder folder, int depth) in CodexRules.FlattenTree(folders))
        {
            if (!CodexRules.CanAcceptMemos(folder)) continue;
            string indent = new string(' ', depth * 2);
            detailFolderBox.Items.Add(new ComboBoxItem
            {
                Content = indent + CodexRules.DisplayName(folder),
                Tag = folder.Id
            });
        }
        Guid? activeId = row.FolderId ?? ideas?.Id;
        detailFolderBox.SelectedItem = detailFolderBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => i.Tag is Guid g && g == activeId)
            ?? detailFolderBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
    }

    private void OnDetailFolderChanged()
    {
        if (loading || currentMemoId is not { } id) return;
        if ((detailFolderBox.SelectedItem as ComboBoxItem)?.Tag is not Guid targetFolderId) return;
        if (!FlushNow() && dirty) return;
        CodexFolder? f = ActiveFolders.FirstOrDefault(x => x.Id == targetFolderId);
        if (f == null || !CodexRules.CanAcceptMemos(f)) return;
        if (!string.Equals(f.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal))
            MaterializeFolders();
        if (CodexRules.MoveMemoToFolder(book, id, targetFolderId))
        {
            dirty = true;
            FlushNow();
        }
    }

    private void CreateTextMemo()
    {
        CreateFromTemplate("text");
        detailTitleBox.Focus();
    }

    private void OpenTemplatePickerAndCreate()
    {
        CodexTemplateEntry? picked = CodexTemplatePickerDialog.Ask(this);
        if (picked != null) CreateFromTemplate(picked.Id);
    }

    private void CreateFolderInteractive(Guid? parentId)
    {
        string title = parentId == null ? Localization.T("Codex.Folder.NewTitle") : Localization.T("Codex.Folder.NewSubTitle");
        string? name = PromptText(title, Localization.T("Codex.Folder.NameLabel"), "", Localization.T("Codex.Folder.NameRequired"));
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!FlushNow() && dirty) return;
        MaterializeFolders();
        CodexFolder? created = CodexRules.CreateFolder(book, name, parentId);
        if (created == null) return;
        if (parentId is { } pid) collapsedFolderIds.Remove(pid);
        SaveFolderMutation(created.Id);
    }

    private void CreateSubfolderInteractive()
    {
        if (folderSelection.Kind != FolderSelectionKind.Folder || folderSelection.FolderId is not { } pid) return;
        CreateFolderInteractive(pid);
    }

    private void RenameSelectedFolderInteractive()
    {
        if (folderSelection.Kind != FolderSelectionKind.Folder || folderSelection.FolderId is not { } fid) return;
        CodexFolder? target = ActiveFolders.FirstOrDefault(f => f.Id == fid);
        if (target == null || CodexRules.IsProtectedSystemFolder(target)) return;
        string? next = PromptText(Localization.T("Codex.Folder.RenameTitle"), Localization.T("Codex.Folder.NameLabel"), target.Name, Localization.T("Codex.Folder.NameRequired"));
        if (string.IsNullOrWhiteSpace(next)) return;
        if (!FlushNow() && dirty) return;
        MaterializeFolders();
        if (CodexRules.RenameFolder(book, fid, next))
            SaveFolderMutation(fid);
    }

    private void ReorderSelectedFolder(int direction)
    {
        if (folderSelection.Kind != FolderSelectionKind.Folder || folderSelection.FolderId is not { } fid) return;
        if (!FlushNow() && dirty) return;
        MaterializeFolders();
        if (CodexRules.ReorderFolder(book, fid, direction))
            SaveFolderMutation(fid);
    }

    private void DeleteSelectedFolderInteractive()
    {
        if (folderSelection.Kind != FolderSelectionKind.Folder || folderSelection.FolderId is not { } fid) return;
        CodexFolder? target = ActiveFolders.FirstOrDefault(f => f.Id == fid);
        if (target == null || CodexRules.IsProtectedSystemFolder(target)) return;
        string msg = Localization.T("Codex.Folder.DeleteConfirm", CodexRules.DisplayName(target));
        bool confirmed = ConfirmHook?.Invoke(msg) ?? MessageBox.Show(this, msg, Localization.T("Codex.Folder.Delete"),
            MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        if (!confirmed) return;
        if (!FlushNow() && dirty) return;
        MaterializeFolders();
        if (CodexRules.DeleteFolder(book, fid))
        {
            CodexFolder? ideas = CodexRules.FindSystemFolder(ActiveFolders, CodexRules.IdeasKey);
            folderSelection = ideas != null ? FolderSelection.Folder(ideas.Id) : FolderSelection.All();
            SaveFolderMutation(null);
        }
    }

    private void SaveFolderMutation(Guid? selectFolderId)
    {
        string? error = SaveRequested?.Invoke();
        if (error != null)
        {
            statusText.Text = Localization.T("Memo.SaveFailed", error);
            statusText.Foreground = CharacterUi.Danger;
            return;
        }
        if (selectFolderId is { } sid) folderSelection = FolderSelection.Folder(sid);
        RefreshAll();
        DataChanged?.Invoke(null);
    }

    private void OnMemoTextChanged()
    {
        MemoTheme.ApplyPlaceholder(detailTitleBox, detailTitleHint, Localization.T("Memo.TitleHint"));
        MemoTheme.ApplyPlaceholder(detailBodyBox, detailBodyHint, Localization.T("Memo.BodyHint"));
        if (loading || editingMemoId == null || folderSelection.Kind == FolderSelectionKind.Trash) return;
        CommitMemoEditor();
        retryBtn.Visibility = Visibility.Collapsed;
        debounce.Stop();
        debounce.Start();
    }

    private void OnStructureChanged()
    {
        if (loading || editingMemoId is not { } id || folderSelection.Kind == FolderSelectionKind.Trash) return;
        if (MemoModel.Find(book, id) is { } memo)
            memo.UpdatedAt = DateTimeOffset.Now;
        dirty = true;
        retryBtn.Visibility = Visibility.Collapsed;
        debounce.Stop();
        debounce.Start();
    }

    private void CommitMemoEditor()
    {
        if (loading || editingMemoId is not { } id || folderSelection.Kind == FolderSelectionKind.Trash) return;
        MemoRow? row = MemoModel.List(book, string.Empty, deletedToo: true).FirstOrDefault(r => r.Id == id);
        if (row == null) return;
        if (string.Equals(row.Title, detailTitleBox.Text, StringComparison.Ordinal) &&
            string.Equals(row.Text, detailBodyBox.Text, StringComparison.Ordinal))
            return;
        MemoModel.SetText(book, id, detailTitleBox.Text, detailBodyBox.Text);
        dirty = true;
    }

    private void PickEditorColor(string? colorKey)
    {
        if (currentMemoId is not { } id || colorKey == null || folderSelection.Kind == FolderSelectionKind.Trash) return;
        if (!FlushNow() && dirty) return;
        if (!MemoModel.SetColor(book, id, colorKey)) return;
        ApplyDetailPaperTheme(colorKey);
        dirty = true;
        FlushNow();
    }

    private void SetColorFilter(string? key)
    {
        string? normalized = string.IsNullOrWhiteSpace(key) ? null : key.Trim().ToLowerInvariant();
        if (string.Equals(colorFilter, normalized, StringComparison.Ordinal)) return;
        colorFilter = normalized;
        MemoTheme.HighlightSwatch(filterSwatches, colorFilter, matchDefaultAsNull: false);
        RefreshCards(keepSelection: true);
    }

    private void TogglePinCurrent()
    {
        if (currentMemoId is not { } id || folderSelection.Kind == FolderSelectionKind.Trash) return;
        if (!FlushNow() && dirty) return;
        if (!MemoModel.TogglePin(book, id)) return;
        dirty = true;
        FlushNow();
        LoadMemoDetail();
    }

    private void OpenTileCurrent()
    {
        if (currentMemoId is not { } id || folderSelection.Kind == FolderSelectionKind.Trash) return;
        if (!FlushNow() && dirty) return;
        OpenTileRequested?.Invoke(id);
    }

    private void JumpSourceCurrent()
    {
        if (currentMemoId is not { } id || folderSelection.Kind == FolderSelectionKind.Trash) return;
        MemoSource? source = MemoModel.Find(book, id)?.Source;
        if (source == null) return;
        if (!FlushNow() && dirty) return;
        JumpToSourceRequested?.Invoke(id, source);
    }

    private void CopyCurrentMemoText()
    {
        if (currentMemoId is not { } id) return;
        if (dirty) FlushNow();
        Memo? live = MemoModel.Find(book, id);
        string text = CodexExport.FormatMemoAsPlainText(live);
        if (string.IsNullOrWhiteSpace(text))
        {
            statusText.Foreground = CharacterUi.Muted;
            statusText.Text = Localization.T("Codex.Export.Empty");
            return;
        }
        try { Clipboard.SetText(text); } catch { }
        statusText.Foreground = CharacterUi.AccentText;
        statusText.Text = Localization.T("Codex.Export.Copied");
    }

    private void ExportCurrentMemoTxt()
    {
        if (currentMemoId is not { } id) return;
        if (dirty) FlushNow();
        Memo? live = MemoModel.Find(book, id);
        string text = CodexExport.FormatMemoAsPlainText(live);
        if (string.IsNullOrWhiteSpace(text))
        {
            statusText.Foreground = CharacterUi.Muted;
            statusText.Text = Localization.T("Codex.Export.Empty");
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text (*.txt)|*.txt",
            DefaultExt = ".txt",
            FileName = CodexExport.SanitizeFileName(live?.Title, "codex-entry") + ".txt"
        };
        if (dlg.ShowDialog() != true) return;
        CodexExport.WriteUtf8BomFile(dlg.FileName, text);
        statusText.Foreground = CharacterUi.AccentText;
        statusText.Text = Localization.T("Codex.Export.Saved", System.IO.Path.GetFileName(dlg.FileName));
    }

    private void RefreshMapLinksBar(Guid memoId, bool editable)
    {
        mapLinksBar.Children.Clear();
        if (!editable)
        {
            mapLinksBar.Visibility = Visibility.Collapsed;
            return;
        }
        var refs = MapRules.FindMemoReferences(book, memoId);
        if (refs.Count == 0)
        {
            mapLinksBar.Visibility = Visibility.Collapsed;
            return;
        }
        foreach (var item in refs)
        {
            Guid targetMapId = item.MapId;
            Guid targetMarkerId = item.Marker.Id;
            string label = Localization.T("Codex.JumpToMap", item.LocationPath);
            Button btn = MakeCompactBtn(label, () =>
            {
                if (!FlushNow() && dirty) return;
                OpenMapMarkerRequested?.Invoke(targetMapId, targetMarkerId);
            });
            btn.Foreground = CharacterUi.AccentText;
            AutomationProperties.SetName(btn, label);
            mapLinksBar.Children.Add(btn);
        }
        mapLinksBar.Visibility = Visibility.Visible;
    }

    private void DeleteOrRestoreCurrent()
    {
        if (currentMemoId is not { } id) return;
        if (folderSelection.Kind == FolderSelectionKind.Trash)
        {
            MemoModel.Restore(book, id);
            currentMemoId = null;
            editingMemoId = null;
            dirty = true;
            FlushNow();
            LoadMemoDetail();
            return;
        }
        if (!FlushNow() && dirty) return;
        string title = MemoModel.Find(book, id)?.Title ?? MemoModel.FindLegacy(book, id)?.Title ?? Localization.T("Memo.Untitled");
        if (string.IsNullOrWhiteSpace(title)) title = Localization.T("Memo.Untitled");
        var mapRefs = MapRules.FindMemoReferences(book, id);
        string msg = mapRefs.Count > 0
            ? Localization.T("Codex.DeleteMapRefConfirm", title, string.Join("、", mapRefs.Select(r => r.LocationPath)))
            : Localization.T("Memo.DeleteConfirm", title);
        bool ok = ConfirmHook?.Invoke(msg) ?? MessageBox.Show(this, msg, Localization.T("Memo.DeleteConfirmTitle"),
            MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        if (!ok) return;
        MemoModel.Remove(book, id);
        currentMemoId = null;
        editingMemoId = null;
        dirty = true;
        FlushNow();
        LoadMemoDetail();
    }

    private void BuildCardContextMenu()
    {
        if (folderSelection.Kind == FolderSelectionKind.Characters)
        {
            cardList.ContextMenu = null;
            return;
        }
        if (cardList.SelectedItem is not ListBoxItem { Tag: MemoRow row })
        {
            cardList.ContextMenu = null;
            return;
        }
        bool trash = folderSelection.Kind == FolderSelectionKind.Trash;
        var menu = new ContextMenu();
        if (!trash && !row.Legacy)
        {
            var moveMenu = new MenuItem { Header = Localization.T("Codex.Folder.MoveTo") };
            foreach ((CodexFolder folder, int depth) in CodexRules.FlattenTree(ActiveFolders))
            {
                if (!CodexRules.CanAcceptMemos(folder)) continue;
                Guid targetId = folder.Id;
                var mi = new MenuItem { Header = new string(' ', depth * 2) + CodexRules.DisplayName(folder) };
                mi.Click += (_, _) =>
                {
                    if (!FlushNow() && dirty) return;
                    if (!string.Equals(folder.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal))
                        MaterializeFolders();
                    if (CodexRules.MoveMemoToFolder(book, row.Id, targetId))
                    {
                        dirty = true;
                        FlushNow();
                    }
                };
                moveMenu.Items.Add(mi);
            }
            menu.Items.Add(moveMenu);

            var pinItem = new MenuItem { Header = Localization.T(row.Pinned ? "Memo.Unpin" : "Memo.Pin") };
            pinItem.Click += (_, _) => TogglePinCurrent();
            menu.Items.Add(pinItem);
        }
        if (!trash)
        {
            var floatItem = new MenuItem { Header = Localization.T("Memo.Float") };
            floatItem.Click += (_, _) => OpenTileCurrent();
            menu.Items.Add(floatItem);
        }
        var delItem = new MenuItem { Header = Localization.T(trash ? "Memo.Restore" : "Memo.Delete") };
        delItem.Click += (_, _) => DeleteOrRestoreCurrent();
        menu.Items.Add(delItem);
        cardList.ContextMenu = menu;
    }

    private void PopulateKindFilter()
    {
        bool prev = loading;
        loading = true;
        try
        {
            kindFilterBox.Items.Clear();
            kindFilterBox.Items.Add(new ComboBoxItem { Content = Localization.T("Codex.FilterAllKinds"), Tag = null });
            foreach (CodexTemplateEntry tpl in CodexTemplateCatalog.All)
            {
                kindFilterBox.Items.Add(new ComboBoxItem
                {
                    Content = tpl.Icon + " " + Localization.T(tpl.NameKey),
                    Tag = tpl.Kind
                });
            }
            kindFilterBox.SelectedItem = kindFilterBox.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => Equals(i.Tag, kindFilter)) ?? kindFilterBox.Items[0];
        }
        finally { loading = prev; }
    }

    private void ToggleViewMode()
    {
        gridViewMode = !gridViewMode;
        viewModeBtn.Content = Localization.T(gridViewMode ? "Codex.ViewList" : "Codex.ViewGrid");
        RefreshCards(keepSelection: true);
    }

    private void ToggleTreePane()
    {
        treeCollapsed = !treeCollapsed;
        ApplyPaneVisibility();
    }

    private void ToggleFullDetailMode()
    {
        fullDetailMode = !fullDetailMode;
        fullDetailBtn.Content = Localization.T(fullDetailMode ? "Codex.ExitFullDetail" : "Codex.FullDetail");
        ApplyPaneVisibility();
    }

    private void ApplyPaneVisibility()
    {
        bool showLeft = !treeCollapsed && !fullDetailMode;
        bool showMid = !fullDetailMode;

        leftPane.Visibility = showLeft ? Visibility.Visible : Visibility.Collapsed;
        leftSplitter.Visibility = showLeft ? Visibility.Visible : Visibility.Collapsed;
        leftCol.MinWidth = showLeft ? 156 : 0;
        leftCol.Width = showLeft ? new GridLength(196) : new GridLength(0);
        leftSplitCol.Width = showLeft ? new GridLength(5) : new GridLength(0);

        midPane.Visibility = showMid ? Visibility.Visible : Visibility.Collapsed;
        midSplitter.Visibility = showMid ? Visibility.Visible : Visibility.Collapsed;
        midCol.MinWidth = showMid ? 220 : 0;
        midCol.Width = showMid ? new GridLength(276) : new GridLength(0);
        midSplitCol.Width = showMid ? new GridLength(5) : new GridLength(0);
    }

    private void ApplyDetailPaperTheme(string? colorKey)
    {
        MemoColorStyle style = MemoColors.Resolve(colorKey);
        detailFrame.Background = MemoTheme.BrushFromHex(style.Background);
        detailFrame.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        detailTitleBox.BorderBrush = MemoTheme.BrushFromHex(style.Border);
        MemoTheme.HighlightSwatch(editorSwatches, colorKey);
    }

    private void UpdateSearchChrome()
    {
        bool empty = string.IsNullOrEmpty(searchBox.Text);
        searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        clearSearchBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private string? PromptText(string title, string label, string initial, string requiredMsg)
    {
        if (PromptOverride is { } hook) return hook(initial);
        return CharacterUi.Prompt(this, title, label, initial, requiredMsg, Localization.T("W.DialogOk"));
    }

    private static StackPanel LabeledField(string labelKey, UIElement control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.T(labelKey),
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            Margin = new Thickness(0, 0, 0, 3)
        });
        panel.Children.Add(control);
        return panel;
    }

    private static Button MakeCompactBtn(string label, Action action)
    {
        Button btn = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        btn.FontSize = 11.5;
        btn.Padding = new Thickness(6, 2, 6, 2);
        btn.Margin = new Thickness(0, 0, 4, 2);
        return btn;
    }

    private void OnLanguageChanged() => ApplyLanguage();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        debounce.Stop();
        if (!forceClosed && dirty) FlushNow();
    }

    private enum FolderSelectionKind { All, Characters, Folder, Trash }

    private readonly record struct FolderSelection(FolderSelectionKind Kind, Guid? FolderId)
    {
        public static FolderSelection All() => new(FolderSelectionKind.All, null);
        public static FolderSelection Characters() => new(FolderSelectionKind.Characters, null);
        public static FolderSelection Folder(Guid id) => new(FolderSelectionKind.Folder, id);
        public static FolderSelection Trash() => new(FolderSelectionKind.Trash, null);
    }
}
