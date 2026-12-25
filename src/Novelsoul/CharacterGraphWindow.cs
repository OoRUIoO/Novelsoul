using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Novelsoul;

/// <summary>
/// Character-only relationship graph. Supports direct relation add/edit/delete, faction-based
/// node colouring, multi-criteria filtering (faction/tag/category/local), persistent layout &amp; pin
/// state in workspace-state.json, and high-DPI PNG export.
/// </summary>
public sealed class CharacterGraphWindow : Window
{
    private static string T(string key, params object?[] args) => CharacterUi.T(key, args);

    private sealed class ViewState
    {
        public Dictionary<Guid, Point> Positions = new();
        public HashSet<Guid> Pinned = new();
        public double Zoom = 1;
        public Vector Pan;
        public Guid? Selected;
    }

    private static readonly Dictionary<Guid, ViewState> Saved = new();

    private static readonly Color[] Palette =
    {
        Color.FromRgb(0x31, 0x5A, 0x42), Color.FromRgb(0x4E, 0x6E, 0x8C),
        Color.FromRgb(0x8A, 0x5A, 0x3C), Color.FromRgb(0x6B, 0x4E, 0x82),
        Color.FromRgb(0x3E, 0x7A, 0x74), Color.FromRgb(0x8C, 0x4A, 0x5A)
    };

    private readonly Book book;
    private readonly string? workspaceStatePath;
    private RelationGraph graph;
    private readonly GraphSurface surface;
    private readonly Dictionary<Guid, Point> positions;
    private readonly HashSet<Guid> pinned = new();
    private readonly TextBlock zoomText;
    private readonly TextBlock statusText;
    private readonly StackPanel detailsHost;
    private readonly StackPanel emptyPanel;
    private readonly Border filterEmptyOverlay;
    private readonly TextBlock filterEmptyText;
    private readonly Button filterEmptyClearButton;
    private readonly Slider zoomSlider;
    private readonly ListBox listBox;
    private readonly Border listHost;
    private readonly TextBlock emptyHost;
    private readonly TextBlock emptyHint;
    private readonly Button fitButton;
    private readonly Button relayoutButton;
    private readonly Button zoomOutButton;
    private readonly Button zoomInButton;
    private readonly Button addRelationButton;
    private readonly Button exportPngButton;
    private readonly Button clearFiltersButton;
    private readonly ToggleButton listToggle;
    private readonly ToggleButton scopeToggle;
    private readonly ComboBox factionFilterBox;
    private readonly ComboBox tagFilterBox;
    private readonly ComboBox categoryFilterBox;
    private readonly WrapPanel legendPanel;
    private readonly Border timelineBar;
    private readonly CheckBox timelineModeCheck;
    private readonly Button timelinePrevButton;
    private readonly Button timelineNextButton;
    private readonly Slider timelineSlider;
    private readonly TextBlock timelineStepLabel;
    private readonly TextBlock timelineChangeSummary;
    private List<StoryProgressStep> timelineSteps = new();
    private Dictionary<Guid, CharacterStateChange> activeEvolvedStates = new();
    private bool syncingTimeline;
    private readonly DispatcherTimer layoutPersistDebounce = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private bool suppressZoom;
    private bool syncingFilters;
    private bool localScope;
    private bool hasPersistedViewport;
    private bool initialLayoutDone;
    private string? factionFilter;
    private string? tagFilter;
    private RelationCategory? categoryFilter;
    private int layoutVersion;

    /// <summary>Number of completed background layouts; a test seam so timing checks wait for real work.</summary>
    public int LayoutRuns { get; private set; }
    private CancellationTokenSource? layoutCancel;
    private Guid? selectedId;
    private GraphEdgeKey? selectedEdgeKey;

    /// <summary>Raises the character form for a node double-click; assigned by the host.</summary>
    public Action<Guid>? OpenCard { get; set; }

    /// <summary>Persists book edits (relations created/edited/deleted from the graph); returns error or null.</summary>
    public Func<string?>? SaveRequested { get; set; }

    /// <summary>Test seam for relation deletion confirmation.</summary>
    public Func<string, bool>? ConfirmDelete { get; set; }

    /// <summary>Test seam for PNG export destination file path.</summary>
    public Func<string, string?>? ChooseExportPath { get; set; }

    /// <summary>The graph surface, exposed for automated checks.</summary>
    public GraphSurface Surface => surface;

    public ComboBox FactionFilterBox => factionFilterBox;
    public ComboBox TagFilterBox => tagFilterBox;
    public ComboBox CategoryFilterBox => categoryFilterBox;
    public Button AddRelationButton => addRelationButton;
    public Button ExportPngButton => exportPngButton;
    public CheckBox TimelineModeCheck => timelineModeCheck;
    public Slider TimelineSlider => timelineSlider;
    public TextBlock TimelineStepLabel => timelineStepLabel;
    public RelationGraph CurrentGraph => graph;

    internal static void ClearMemoryCacheForTests() => Saved.Clear();

    public CharacterGraphWindow(Book book, Guid? focus, string? workspaceStatePath = null)
    {
        this.book = book;
        this.workspaceStatePath = workspaceStatePath;
        Width = 1080;
        Height = 740;
        MinWidth = 680;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        Background = CharacterUi.Paper;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        ShowInTaskbar = false;
        Title = T("G.PeopleTitle");

        graph = RelationGraph.BuildCharacters(book);
        positions = new Dictionary<Guid, Point>();
        GraphViewState? persisted = WorkspaceStateStore.LoadGraphLayout(workspaceStatePath, book.Id);
        if (persisted != null)
        {
            foreach ((Guid id, GraphNodeLayout nodeLayout) in persisted.Nodes)
            {
                positions[id] = new Point(nodeLayout.X, nodeLayout.Y);
                if (nodeLayout.Pinned) pinned.Add(id);
            }
            hasPersistedViewport = persisted.Nodes.Count > 0;
        }
        else if (Saved.TryGetValue(book.Id, out ViewState? cached))
        {
            foreach ((Guid id, Point p) in cached.Positions) positions[id] = p;
            pinned.UnionWith(cached.Pinned);
            selectedId = cached.Selected;
            hasPersistedViewport = cached.Positions.Count > 0;
        }

        layoutPersistDebounce.Tick += (_, _) =>
        {
            layoutPersistDebounce.Stop();
            PersistLayoutNow();
        };

        surface = new GraphSurface
        {
            StretchToViewport = true,
            ClipToBounds = false,
            Background = Brushes.Transparent
        };
        AutomationProperties.SetName(surface, T("G.PeopleTitle"));
        surface.SetVisible(Array.Empty<Guid>());

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var toolbar = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 8, 12, 4)
        };
        var toolbarStack = new StackPanel();

        var tools = new WrapPanel();
        fitButton = OutlineButton(T("K.GraphFit"), FitGraph);
        relayoutButton = OutlineButton(T("K.GraphRelayout"), Relayout);
        zoomOutButton = OutlineButton(T("K.GraphZoomOut"), () => ZoomBy(1 / 1.12));
        zoomInButton = OutlineButton(T("K.GraphZoomIn"), () => ZoomBy(1.12));
        tools.Children.Add(fitButton);
        tools.Children.Add(relayoutButton);
        tools.Children.Add(zoomOutButton);
        tools.Children.Add(zoomInButton);

        zoomSlider = new Slider
        {
            Minimum = 25,
            Maximum = 200,
            Value = 100,
            Width = 110,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 6),
            IsSnapToTickEnabled = false,
            SmallChange = 5,
            LargeChange = 20
        };
        AutomationProperties.SetName(zoomSlider, T("K.GraphZoomValue"));
        zoomSlider.ValueChanged += (_, _) => OnZoomSlider();
        tools.Children.Add(zoomSlider);

        zoomText = new TextBlock
        {
            Text = "100%",
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 40,
            Margin = new Thickness(0, 0, 8, 6)
        };
        tools.Children.Add(zoomText);

        listToggle = new ToggleButton
        {
            Content = T("K.GraphNodeList"),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 6, 6),
            Background = Brushes.White,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            Foreground = CharacterUi.Ink,
            Cursor = Cursors.Hand,
            FontSize = 12.5
        };
        AutomationProperties.SetName(listToggle, T("K.GraphNodeList"));
        listToggle.Checked += (_, _) => { if (listHost != null) listHost.Visibility = Visibility.Visible; };
        listToggle.Unchecked += (_, _) => { if (listHost != null) listHost.Visibility = Visibility.Collapsed; };
        tools.Children.Add(listToggle);

        scopeToggle = new ToggleButton
        {
            Content = T("K.GraphScopeAll"),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 6, 6),
            Background = Brushes.White,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            Foreground = CharacterUi.Ink,
            Cursor = Cursors.Hand,
            FontSize = 12.5,
            IsChecked = false
        };
        AutomationProperties.SetName(scopeToggle, T("K.GraphScope"));
        scopeToggle.Checked += (_, _) => { localScope = true; ApplyFilters(fitAfter: true); };
        scopeToggle.Unchecked += (_, _) => { localScope = false; ApplyFilters(fitAfter: false); };
        tools.Children.Add(scopeToggle);

        addRelationButton = CharacterUi.MakeButton(T("G.AddRelation"), () => AddRelationFromGraph(selectedId),
            CharacterUi.PrimaryButtonStyle());
        addRelationButton.Padding = new Thickness(10, 4, 10, 4);
        addRelationButton.Margin = new Thickness(4, 0, 6, 6);
        tools.Children.Add(addRelationButton);

        exportPngButton = OutlineButton(T("G.ExportPng"), ExportGraphPng);
        tools.Children.Add(exportPngButton);

        toolbarStack.Children.Add(tools);

        var filterBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        factionFilterBox = new ComboBox
        {
            MinWidth = 126,
            Height = 26,
            FontSize = 12,
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            Margin = new Thickness(0, 0, 6, 4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(factionFilterBox, T("Char.Faction"));
        factionFilterBox.SelectionChanged += (_, _) =>
        {
            if (syncingFilters) return;
            factionFilter = (factionFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            ApplyFilters(fitAfter: false);
        };
        filterBar.Children.Add(factionFilterBox);

        tagFilterBox = new ComboBox
        {
            MinWidth = 120,
            Height = 26,
            FontSize = 12,
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            Margin = new Thickness(0, 0, 6, 4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(tagFilterBox, T("Char.Tags"));
        tagFilterBox.SelectionChanged += (_, _) =>
        {
            if (syncingFilters) return;
            tagFilter = (tagFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            ApplyFilters(fitAfter: false);
        };
        filterBar.Children.Add(tagFilterBox);

        categoryFilterBox = new ComboBox
        {
            MinWidth = 132,
            Height = 26,
            FontSize = 12,
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            Margin = new Thickness(0, 0, 6, 4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(categoryFilterBox, T("Char.RelationCategory"));
        categoryFilterBox.SelectionChanged += (_, _) =>
        {
            if (syncingFilters) return;
            categoryFilter = (categoryFilterBox.SelectedItem as ComboBoxItem)?.Tag as RelationCategory?;
            ApplyFilters(fitAfter: false);
        };
        filterBar.Children.Add(categoryFilterBox);

        clearFiltersButton = OutlineButton(T("Char.FilterClear"), ClearFilters);
        clearFiltersButton.Padding = new Thickness(8, 2, 8, 2);
        clearFiltersButton.Margin = new Thickness(0, 0, 10, 4);
        clearFiltersButton.FontSize = 12;
        clearFiltersButton.Visibility = Visibility.Collapsed;
        filterBar.Children.Add(clearFiltersButton);

        legendPanel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        filterBar.Children.Add(legendPanel);

        toolbarStack.Children.Add(filterBar);

        // Optional timeline replay bar (shown only when the book has timeline/evolution data)
        timelineModeCheck = new CheckBox
        {
            Content = T("G.TimelineMode"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        timelinePrevButton = OutlineButton(T("G.TimelinePrev"), () => StepTimeline(-1));
        timelinePrevButton.Padding = new Thickness(6, 1, 6, 1);
        timelinePrevButton.Margin = new Thickness(0, 0, 4, 0);
        timelineSlider = new Slider
        {
            Width = 170,
            Minimum = 0,
            Maximum = 0,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        timelineNextButton = OutlineButton(T("G.TimelineNext"), () => StepTimeline(1));
        timelineNextButton.Padding = new Thickness(6, 1, 6, 1);
        timelineNextButton.Margin = new Thickness(0, 0, 8, 0);
        timelineStepLabel = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = CharacterUi.Ink,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        timelineChangeSummary = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center
        };
        var tlPanel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        tlPanel.Children.Add(timelineModeCheck);
        tlPanel.Children.Add(timelinePrevButton);
        tlPanel.Children.Add(timelineSlider);
        tlPanel.Children.Add(timelineNextButton);
        tlPanel.Children.Add(timelineStepLabel);
        tlPanel.Children.Add(timelineChangeSummary);
        timelineBar = new Border
        {
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 4, 0, 2),
            Margin = new Thickness(0, 2, 0, 0),
            Child = tlPanel,
            Visibility = Visibility.Collapsed
        };
        timelineModeCheck.Checked += (_, _) => { if (!syncingTimeline) ApplyTimelineMode(); };
        timelineModeCheck.Unchecked += (_, _) => { if (!syncingTimeline) ApplyTimelineMode(); };
        timelineSlider.ValueChanged += (_, _) => { if (!syncingTimeline && timelineModeCheck.IsChecked == true) ApplyTimelineMode(); };
        toolbarStack.Children.Add(timelineBar);

        toolbar.Child = toolbarStack;
        Grid.SetRow(toolbar, 0);
        root.Children.Add(toolbar);
        RefreshTimelineBar();

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var surfaceHost = new Grid { ClipToBounds = true, Background = GraphSurface.PaperBrush };
        surfaceHost.SizeChanged += (_, _) => surface.OnHostSizeChanged();
        surfaceHost.MouseWheel += (_, e) =>
        {
            if (e.Handled) return;
            double factor = e.Delta > 0 ? 1.12 : 1 / 1.12;
            surface.ZoomAt(factor, e.GetPosition(surfaceHost));
            e.Handled = true;
        };
        surfaceHost.Children.Add(surface);

        emptyHost = new TextBlock
        {
            Text = T("G.PeopleEmpty"),
            FontSize = 13,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 420,
            Visibility = Visibility.Collapsed
        };
        emptyPanel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 440,
            Visibility = Visibility.Collapsed
        };
        emptyPanel.Children.Add(emptyHost);
        emptyHint = new TextBlock
        {
            Text = T("G.PeopleHint"),
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        emptyPanel.Children.Add(emptyHint);
        surfaceHost.Children.Add(emptyPanel);

        var filterEmptyStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        filterEmptyText = new TextBlock
        {
            Text = T("G.FilterEmpty"),
            FontSize = 13,
            Foreground = CharacterUi.Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        filterEmptyClearButton = CharacterUi.MakeButton(T("Char.FilterClear"), ClearFilters,
            CharacterUi.OutlineButtonStyle());
        filterEmptyClearButton.HorizontalAlignment = HorizontalAlignment.Center;
        filterEmptyStack.Children.Add(filterEmptyText);
        filterEmptyStack.Children.Add(filterEmptyClearButton);
        filterEmptyOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
            CornerRadius = new CornerRadius(8),
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 14, 20, 14),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = filterEmptyStack
        };
        surfaceHost.Children.Add(filterEmptyOverlay);

        listBox = new ListBox
        {
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontSize = 12.5
        };
        AutomationProperties.SetName(listBox, T("K.GraphNodeList"));
        listBox.SelectionChanged += (_, _) =>
        {
            if (listBox.SelectedItem is ListBoxItem { Tag: Guid id })
            {
                selectedId = id;
                selectedEdgeKey = null;
                surface.SetSelection(id, null);
                surface.FocusNode(id);
                UpdateDetails(id, null);
            }
        };
        listHost = new Border
        {
            Background = CharacterUi.Paper,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Width = 236,
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 10, 8, 10),
            Visibility = Visibility.Collapsed,
            Child = listBox
        };
        surfaceHost.Children.Add(listHost);

        body.Children.Add(surfaceHost);

        var details = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(1, 0, 0, 0),
            Width = 282
        };
        detailsHost = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        var detailsScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = detailsHost
        };
        details.Child = detailsScroll;
        Grid.SetColumn(details, 1);
        body.Children.Add(details);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var statusBar = new Border
        {
            Background = CharacterUi.NavWash,
            BorderBrush = CharacterUi.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 5, 12, 5)
        };
        statusText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CharacterUi.Muted,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        statusBar.Child = statusText;
        Grid.SetRow(statusBar, 2);
        root.Children.Add(statusBar);

        Content = root;

        surface.NodeSelected += OnNodeSelected;
        surface.NodeActivated += id => { OpenCard?.Invoke(id); RefreshGraph(); };
        surface.EdgeSelected += OnEdgeSelected;
        surface.EdgeActivated += EditRelationFromGraph;
        surface.EdgeDeleteRequested += DeleteRelationFromGraph;
        surface.BlankSelected += () =>
        {
            selectedId = null;
            selectedEdgeKey = null;
            surface.SetSelection(null, null);
            UpdateDetails(null, null);
        };
        surface.NodeMoved += OnNodeMoved;
        surface.ViewChanged += OnViewChanged;

        Localization.Changed += OnLanguageChanged;
        Closing += OnClosing;
        Loaded += (_, _) => OnLoaded(focus);
        Activated += (_, _) => RefreshGraph();
        CharacterModel.RelationsChanged += OnRelationsChanged;
        Closed += (_, _) => CharacterModel.RelationsChanged -= OnRelationsChanged;
        Closed += (_, _) =>
        {
            layoutPersistDebounce.Stop();
            layoutCancel?.Cancel();
            layoutCancel?.Dispose();
            layoutCancel = null;
        };

        PopulateFilterControls();
        if (graph.Nodes.Count == 0)
        {
            surface.Visibility = Visibility.Collapsed;
            emptyPanel.Visibility = Visibility.Visible;
            emptyHost.Visibility = Visibility.Visible;
            addRelationButton.IsEnabled = false;
            exportPngButton.IsEnabled = false;
            statusText.Text = T("G.PeopleEmpty");
            return;
        }

        BuildGraph();
        UpdateDetails(selectedId, null);
    }

    private void PopulateFilterControls()
    {
        syncingFilters = true;
        try
        {
            List<string> factions = CharacterModel.AllFactions(book.Knowledge);
            bool hasUnassigned = graph.Nodes.Any(node => string.IsNullOrWhiteSpace(node.Faction));
            factionFilterBox.Items.Clear();
            factionFilterBox.Items.Add(new ComboBoxItem { Content = T("Char.FilterFactionAll"), Tag = null });
            foreach (string faction in factions)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = CharacterUi.FromRgb(CharacterModel.FactionRgb(faction)),
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock { Text = faction });
                factionFilterBox.Items.Add(new ComboBoxItem { Content = row, Tag = faction });
            }
            if (factions.Count > 0 && hasUnassigned)
            {
                factionFilterBox.Items.Add(new ComboBoxItem
                {
                    Content = T("Char.FactionUnassigned"),
                    Tag = CharacterModel.UnassignedFactionSentinel
                });
            }
            ComboBoxItem? matchedFaction = factionFilter == null
                ? null
                : factionFilterBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                    string.Equals(item.Tag as string, factionFilter, StringComparison.OrdinalIgnoreCase));
            if (matchedFaction != null) factionFilterBox.SelectedItem = matchedFaction;
            else { factionFilter = null; factionFilterBox.SelectedIndex = 0; }

            List<string> tags = CharacterModel.AllTags(book.Knowledge);
            tagFilterBox.Items.Clear();
            tagFilterBox.Items.Add(new ComboBoxItem { Content = T("Char.FilterTagAll"), Tag = null });
            foreach (string tag in tags)
            {
                tagFilterBox.Items.Add(new ComboBoxItem { Content = "#" + tag, Tag = tag });
            }
            ComboBoxItem? matchedTag = tagFilter == null
                ? null
                : tagFilterBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                    string.Equals(item.Tag as string, tagFilter, StringComparison.OrdinalIgnoreCase));
            if (matchedTag != null) tagFilterBox.SelectedItem = matchedTag;
            else { tagFilter = null; tagFilterBox.SelectedIndex = 0; }

            categoryFilterBox.Items.Clear();
            categoryFilterBox.Items.Add(new ComboBoxItem { Content = T("G.FilterCategoryAll"), Tag = null });
            foreach (RelationCategory cat in Enum.GetValues<RelationCategory>())
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = CharacterUi.FromRgb(CharacterModel.CategoryRgb(cat)),
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock { Text = CharacterModel.CategoryLabel(cat) });
                var item = new ComboBoxItem { Content = row, Tag = cat };
                categoryFilterBox.Items.Add(item);
                if (categoryFilter == cat) categoryFilterBox.SelectedItem = item;
            }
            if (categoryFilter == null) categoryFilterBox.SelectedIndex = 0;

            RebuildLegend(factions);
        }
        finally { syncingFilters = false; }
    }

    private void RebuildLegend(List<string> factions)
    {
        legendPanel.Children.Clear();
        if (factions.Count == 0) return;
        legendPanel.Children.Add(new TextBlock
        {
            Text = T("G.LegendFactions") + ":",
            FontSize = 11,
            Foreground = CharacterUi.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 6, 0)
        });
        foreach (string faction in factions.Take(5))
        {
            (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(faction);
            var chip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            chip.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = CharacterUi.FromRgb(rgb),
                Margin = new Thickness(0, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            chip.Children.Add(new TextBlock { Text = faction, FontSize = 11, Foreground = CharacterUi.Muted });
            legendPanel.Children.Add(chip);
        }
    }

    private void BuildGraph()
    {
        List<Guid> ids = graph.Nodes.Select(node => node.CardId).ToList();
        List<(Guid, Guid)> links = graph.Edges
            .Select(edge => (edge.SourceId, edge.TargetId))
            .ToList();

        // Remove stale ids no longer in book so persisted layout stays clean.
        var idSet = ids.ToHashSet();
        foreach (Guid stale in positions.Keys.Where(id => !idSet.Contains(id)).ToList()) positions.Remove(stale);
        pinned.RemoveWhere(id => !idSet.Contains(id));

        bool allNodesAlreadyPositioned = ids.Count > 0 && ids.All(id => positions.ContainsKey(id));

        surface.Configure(graph.Nodes, graph.Edges, positions, NodeColor, pinned);
        addRelationButton.IsEnabled = graph.Nodes.Count >= 2;
        ApplyFilters(fitAfter: false);
        statusText.Text = T("K.GraphStatusAll");

        if (allNodesAlreadyPositioned && !initialLayoutDone)
        {
            initialLayoutDone = true;
            LayoutRuns++;
            return;
        }
        initialLayoutDone = true;

        var starts = new Dictionary<Guid, Point>(positions);
        RunLayout(ids, links, starts);
    }

    /// <summary>
    /// Computes a layout in the background and applies it only when it is still the newest one for
    /// the same book. Closing the window, switching books or pressing relayout again cancels the
    /// previous computation, so stale coordinates can never land on a fresher graph.
    /// </summary>
    private void RunLayout(List<Guid> ids, List<(Guid, Guid)> links, Dictionary<Guid, Point> starts)
    {
        layoutCancel?.Cancel();
        layoutCancel?.Dispose();
        var cancel = new CancellationTokenSource();
        layoutCancel = cancel;
        int version = ++layoutVersion;
        Guid bookId = book.Id;
        var pinnedSnapshot = new HashSet<Guid>(pinned);

        Task.Run(() =>
        {
            try
            {
                return ForceLayout.Compute(ids, links, starts, pinnedSnapshot, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }, cancel.Token).ContinueWith(task =>
        {
            if (task.IsCanceled || !task.IsCompletedSuccessfully) return;
            Dictionary<Guid, Point>? computed = task.Result;
            if (computed == null) return;
            Dispatcher.InvokeAsync(() =>
            {
                if (version != layoutVersion || cancel.IsCancellationRequested) return;
                if (book.Id != bookId || !IsLoaded) return;
                positions.Clear();
                foreach ((Guid id, Point point) in computed) positions[id] = point;
                surface.ApplyLayout(positions);
                LayoutRuns++;
                SchedulePersistLayout();
            });
        }, TaskScheduler.Default);
    }

    private void FillList(IReadOnlyCollection<Guid>? visibleIds = null)
    {
        listBox.Items.Clear();
        foreach (GraphNode node in graph.Nodes)
        {
            if (visibleIds != null && !visibleIds.Contains(node.CardId)) continue;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Color color = NodeColor(node);
            row.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(color),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(node.Faction) ? node.Title : $"{node.Title} · {node.Faction}",
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            listBox.Items.Add(new ListBoxItem
            {
                Content = row,
                Tag = node.CardId,
                Padding = new Thickness(6, 5, 6, 5),
                ToolTip = node.Title
            });
        }
        AttachNodeMenus();
    }

    /// <summary>Re-projects the graph from the book, keeping zoom, pan, pinned nodes and selection.</summary>
    public void RefreshGraph()
    {
        RefreshTimelineBar();
        if (timelineModeCheck.IsChecked == true && timelineSteps.Count > 0)
        {
            ApplyTimelineMode();
            return;
        }
        activeEvolvedStates.Clear();
        RelationGraph fresh = RelationGraph.BuildCharacters(book);
        if (SameGraph(fresh, graph)) return;

        double zoom = surface.Zoom;
        Vector pan = surface.Pan;
        Guid? selection = selectedId;
        GraphEdgeKey? edgeSelection = selectedEdgeKey;
        graph = fresh;
        PopulateFilterControls();

        if (graph.Nodes.Count == 0)
        {
            surface.SetVisible(Array.Empty<Guid>());
            surface.Visibility = Visibility.Collapsed;
            filterEmptyOverlay.Visibility = Visibility.Collapsed;
            emptyPanel.Visibility = Visibility.Visible;
            emptyHost.Visibility = Visibility.Visible;
            addRelationButton.IsEnabled = false;
            exportPngButton.IsEnabled = false;
            statusText.Text = T("G.PeopleEmpty");
            detailsHost.Children.Clear();
            return;
        }

        surface.Visibility = Visibility.Visible;
        emptyPanel.Visibility = Visibility.Collapsed;
        BuildGraph();
        if (zoom > 0) surface.SetViewport(zoom, pan);
        if (selection is Guid id && graph.ById.ContainsKey(id) && surface.VisibleNodes.Contains(id))
        {
            selectedId = id;
            selectedEdgeKey = null;
            surface.SetSelection(id, null);
            UpdateDetails(id, null);
        }
        else if (edgeSelection is GraphEdgeKey eKey && graph.Edges.Any(e => e.Key == eKey))
        {
            selectedId = null;
            selectedEdgeKey = eKey;
            surface.SetSelection(null, eKey);
            UpdateDetails(null, eKey);
        }
        else
        {
            selectedId = null;
            selectedEdgeKey = null;
            UpdateDetails(null, null);
        }
    }

    private static bool SameGraph(RelationGraph left, RelationGraph right)
    {
        if (left.Nodes.Count != right.Nodes.Count || left.Edges.Count != right.Edges.Count) return false;
        for (int index = 0; index < left.Nodes.Count; index++)
        {
            GraphNode a = left.Nodes[index];
            GraphNode b = right.Nodes[index];
            if (a.CardId != b.CardId ||
                !string.Equals(a.Title, b.Title, StringComparison.Ordinal) ||
                !string.Equals(a.Faction, b.Faction, StringComparison.Ordinal) ||
                !a.Tags.SequenceEqual(b.Tags, StringComparer.Ordinal))
                return false;
        }
        for (int index = 0; index < left.Edges.Count; index++)
        {
            GraphEdge ea = left.Edges[index];
            GraphEdge eb = right.Edges[index];
            if (!ea.Key.Equals(eb.Key) ||
                ea.Category != eb.Category ||
                ea.Strength != eb.Strength ||
                !string.Equals(ea.Note, eb.Note, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private void OnRelationsChanged(KnowledgeBase changed)
    {
        // Only the book this window shows; another open book must not re-project this graph.
        if (!ReferenceEquals(changed, book.Knowledge)) return;
        RefreshGraph();
    }

    private bool NodeMatchesNodeFilters(GraphNode node)
    {
        if (!string.IsNullOrEmpty(factionFilter))
        {
            if (string.Equals(factionFilter, CharacterModel.UnassignedFactionSentinel, StringComparison.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(node.Faction)) return false;
            }
            else if (!string.Equals(node.Faction, factionFilter, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        if (!string.IsNullOrWhiteSpace(tagFilter))
        {
            if (!node.Tags.Any(tag => string.Equals(tag, tagFilter, StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private void ApplyFilters(bool fitAfter)
    {
        if (graph.Nodes.Count == 0) return;

        scopeToggle.Content = T(localScope ? "K.GraphScopeLocal" : "K.GraphScopeAll");
        bool hasAnyFilter = !string.IsNullOrEmpty(factionFilter) || !string.IsNullOrWhiteSpace(tagFilter) ||
            categoryFilter.HasValue;
        clearFiltersButton.Visibility = hasAnyFilter ? Visibility.Visible : Visibility.Collapsed;

        HashSet<Guid> candidateNodes = graph.Nodes
            .Where(NodeMatchesNodeFilters)
            .Select(node => node.CardId)
            .ToHashSet();

        if (localScope)
        {
            Guid? center = selectedId is Guid sel && candidateNodes.Contains(sel)
                ? sel
                : graph.Nodes.FirstOrDefault(n => candidateNodes.Contains(n.CardId))?.CardId;
            if (center is Guid centerId)
            {
                var localSet = new HashSet<Guid> { centerId };
                foreach (GraphEdge edge in graph.Edges)
                {
                    if (categoryFilter.HasValue && edge.Category != categoryFilter.Value) continue;
                    if (edge.SourceId == centerId && candidateNodes.Contains(edge.TargetId)) localSet.Add(edge.TargetId);
                    else if (edge.TargetId == centerId && candidateNodes.Contains(edge.SourceId)) localSet.Add(edge.SourceId);
                }
                candidateNodes = localSet;
            }
        }

        if (categoryFilter is RelationCategory cat)
        {
            surface.EdgeFilter = edge => edge.Category == cat;
            var connected = new HashSet<Guid>();
            foreach (GraphEdge edge in graph.Edges)
            {
                if (edge.Category == cat &&
                    candidateNodes.Contains(edge.SourceId) &&
                    candidateNodes.Contains(edge.TargetId))
                {
                    connected.Add(edge.SourceId);
                    connected.Add(edge.TargetId);
                }
            }
            candidateNodes = connected;
        }
        else
        {
            surface.EdgeFilter = null;
        }

        surface.SetVisible(candidateNodes);
        FillList(candidateNodes);

        bool noVisible = candidateNodes.Count == 0;
        filterEmptyOverlay.Visibility = noVisible ? Visibility.Visible : Visibility.Collapsed;
        exportPngButton.IsEnabled = !noVisible;

        if (selectedId is Guid sid && !candidateNodes.Contains(sid))
        {
            selectedId = null;
            UpdateDetails(null, null);
        }
        else if (selectedEdgeKey is GraphEdgeKey eKey &&
            !surface.VisibleEdges.Any(edge => edge.Key == eKey))
        {
            selectedEdgeKey = null;
            UpdateDetails(null, null);
        }

        if (fitAfter && !noVisible) surface.Fit();
    }

    public void FocusTimelineEvent(Guid eventId)
    {
        RefreshTimelineBar();
        if (timelineSteps.Count == 0) return;
        int idx = timelineSteps.FindIndex(s => s.EventId == eventId);
        if (idx < 0) idx = timelineSteps.Count - 1;
        syncingTimeline = true;
        try
        {
            timelineModeCheck.IsChecked = true;
            timelineSlider.Value = idx;
        }
        finally { syncingTimeline = false; }
        ApplyTimelineMode();
    }

    private void RefreshTimelineBar()
    {
        bool hasData = TimelineEvolutionModel.HasTimelineData(book);
        timelineSteps = hasData ? TimelineEvolutionModel.BuildProgressSteps(book) : new List<StoryProgressStep>();
        timelineBar.Visibility = hasData && timelineSteps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        syncingTimeline = true;
        try
        {
            timelineSlider.Maximum = Math.Max(0, timelineSteps.Count - 1);
            if (timelineSlider.Value > timelineSlider.Maximum)
                timelineSlider.Value = timelineSlider.Maximum;
        }
        finally { syncingTimeline = false; }
        UpdateTimelineLabels(timelineModeCheck.IsChecked == true ? (int)Math.Round(timelineSlider.Value) : -1, 0, 0);
    }

    private void StepTimeline(int delta)
    {
        if (timelineSteps.Count == 0) return;
        if (timelineModeCheck.IsChecked != true)
        {
            syncingTimeline = true;
            timelineModeCheck.IsChecked = true;
            syncingTimeline = false;
        }
        int next = Math.Clamp((int)Math.Round(timelineSlider.Value) + delta, 0, timelineSteps.Count - 1);
        timelineSlider.Value = next;
    }

    private void ApplyTimelineMode()
    {
        bool active = timelineModeCheck.IsChecked == true && timelineSteps.Count > 0;
        timelinePrevButton.IsEnabled = active;
        timelineSlider.IsEnabled = active;
        timelineNextButton.IsEnabled = active;

        double zoom = surface.Zoom;
        Vector pan = surface.Pan;
        if (active)
        {
            int idx = Math.Clamp((int)Math.Round(timelineSlider.Value), 0, timelineSteps.Count - 1);
            EvolvedGraphSnapshot snap = TimelineEvolutionModel.BuildGraphAtStep(book, idx);
            graph = snap.Graph;
            activeEvolvedStates = snap.ActiveCharacterStates;
            UpdateTimelineLabels(idx, snap.ActiveCharacterStates.Count, snap.AppliedRelationChanges.Count);
        }
        else
        {
            graph = RelationGraph.BuildCharacters(book);
            activeEvolvedStates.Clear();
            UpdateTimelineLabels(-1, 0, 0);
        }

        PopulateFilterControls();
        BuildGraph();
        if (zoom > 0) surface.SetViewport(zoom, pan);
        UpdateDetails(selectedId, selectedEdgeKey);
    }

    private void UpdateTimelineLabels(int idx, int stateCount, int relCount)
    {
        if (timelineSteps.Count == 0)
        {
            timelineStepLabel.Text = T("G.TimelineStepEmpty");
            timelineChangeSummary.Text = "";
            return;
        }
        if (idx < 0 || idx >= timelineSteps.Count)
        {
            timelineStepLabel.Text = "";
            timelineChangeSummary.Text = "";
            return;
        }
        StoryProgressStep step = timelineSteps[idx];
        timelineStepLabel.Text = string.IsNullOrWhiteSpace(step.Era) ? step.Label : $"{step.Era} · {step.Label}";
        timelineChangeSummary.Text = T("G.TimelineChanges", stateCount, relCount);
    }

    public void ClearFilters()
    {
        syncingFilters = true;
        try
        {
            factionFilter = null;
            tagFilter = null;
            categoryFilter = null;
            if (factionFilterBox.Items.Count > 0) factionFilterBox.SelectedIndex = 0;
            if (tagFilterBox.Items.Count > 0) tagFilterBox.SelectedIndex = 0;
            if (categoryFilterBox.Items.Count > 0) categoryFilterBox.SelectedIndex = 0;
        }
        finally { syncingFilters = false; }
        ApplyFilters(fitAfter: false);
    }

    private void OnLoaded(Guid? focus)
    {
        if (graph.Nodes.Count == 0) return;
        surface.Dispatcher.BeginInvoke(new Action(() =>
        {
            GraphViewState? persisted = WorkspaceStateStore.LoadGraphLayout(workspaceStatePath, book.Id);
            if (persisted != null && persisted.Nodes.Count > 0)
            {
                surface.SetViewport(persisted.Zoom, new Vector(persisted.PanX, persisted.PanY));
            }
            else if (Saved.TryGetValue(book.Id, out ViewState? state) && hasPersistedViewport)
            {
                surface.SetViewport(state.Zoom, state.Pan);
                if (state.Selected is Guid id && graph.ById.ContainsKey(id))
                {
                    selectedId = id;
                    surface.SetSelection(id, null);
                    UpdateDetails(id, null);
                }
            }
            else
            {
                surface.Fit();
            }
            UpdateZoomText();
            if (focus is Guid requested && requested != Guid.Empty && graph.ById.ContainsKey(requested))
            {
                selectedId = requested;
                selectedEdgeKey = null;
                surface.SetSelection(requested, null);
                surface.FocusNode(requested);
                UpdateDetails(requested, null);
            }
        }), DispatcherPriority.Loaded);
    }

    private Color NodeColor(GraphNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.Faction))
        {
            (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(node.Faction);
            return Color.FromRgb(rgb.R, rgb.G, rgb.B);
        }
        if (graph.Nodes.Any(candidate => !string.IsNullOrWhiteSpace(candidate.Faction)))
        {
            (byte R, byte G, byte B) neutral = CharacterModel.FactionRgb(null);
            return Color.FromRgb(neutral.R, neutral.G, neutral.B);
        }
        return TypeColor(node.TypeId);
    }

    private Color TypeColor(Guid typeId)
    {
        byte[] bytes = typeId.ToByteArray();
        int hash = 17;
        foreach (byte value in bytes) hash = unchecked(hash * 31 + value);
        return Palette[Math.Abs(hash) % Palette.Length];
    }

    private void AttachNodeMenus()
    {
        foreach (Button button in surface.NodeButtons)
        {
            if (button.Tag is not Guid id) continue;
            var menu = new ContextMenu();
            var addRel = new MenuItem { Header = T("G.AddRelation") };
            addRel.Click += (_, _) => AddRelationFromGraph(id);
            var pin = new MenuItem { Header = pinned.Contains(id) ? T("K.GraphUnpin") : T("G.Pin") };
            pin.Click += (_, _) => TogglePin(id);
            var open = new MenuItem { Header = T("K.GraphOpen") };
            open.Click += (_, _) => { OpenCard?.Invoke(id); RefreshGraph(); };
            menu.Items.Add(addRel);
            menu.Items.Add(pin);
            menu.Items.Add(open);
            button.ContextMenu = menu;
            button.ContextMenuOpening += (_, _) =>
            {
                pin.Header = pinned.Contains(id) ? T("K.GraphUnpin") : T("G.Pin");
            };
        }
    }

    private void TogglePin(Guid id)
    {
        if (pinned.Remove(id))
        {
            statusText.Text = T("K.GraphUnpin");
        }
        else
        {
            pinned.Add(id);
            statusText.Text = T("K.GraphPinned");
        }
        surface.SetPinned(pinned);
        AttachNodeMenus();
        if (selectedId == id) UpdateDetails(id, null);
        SaveState();
    }

    private void OnNodeSelected(Guid id)
    {
        selectedId = id;
        selectedEdgeKey = null;
        UpdateDetails(id, null);
        SyncListSelection(id);
        if (localScope) ApplyFilters(fitAfter: false);
        SaveState();
    }

    private void OnEdgeSelected(GraphEdgeKey key)
    {
        selectedId = null;
        selectedEdgeKey = key;
        UpdateDetails(null, key);
    }

    private void OnNodeMoved(Guid id, Point point)
    {
        positions[id] = point;
        pinned.Add(id);
        surface.SetPinned(pinned);
        statusText.Text = T("K.GraphPinned");
        SaveState();
    }

    private void OnViewChanged()
    {
        UpdateZoomText();
        SaveState();
    }

    private void OnZoomSlider()
    {
        if (suppressZoom) return;
        double value = zoomSlider.Value / 100.0;
        surface.SetViewport(value, surface.Pan);
        UpdateZoomText();
        SaveState();
    }

    private void ZoomBy(double factor)
    {
        var anchor = new Point(Math.Max(0, surface.ActualWidth / 2), Math.Max(0, surface.ActualHeight / 2));
        surface.ZoomAt(factor, anchor);
        UpdateZoomText();
        SaveState();
    }

    private void FitGraph()
    {
        surface.Fit();
        UpdateZoomText();
        statusText.Text = T("K.GraphStatusFit");
        SaveState();
    }

    private void Relayout()
    {
        List<Guid> ids = graph.Nodes.Select(node => node.CardId).ToList();
        List<(Guid, Guid)> links = graph.Edges.Select(edge => (edge.SourceId, edge.TargetId)).ToList();
        var starts = positions.Where(entry => pinned.Contains(entry.Key))
            .ToDictionary(entry => entry.Key, entry => entry.Value);
        statusText.Text = T("K.GraphLayoutRunning");
        RunLayout(ids, links, starts);
        surface.Fit();
        statusText.Text = T("K.GraphStatusLayout");
        UpdateZoomText();
        SaveState();
    }

    private void UpdateZoomText()
    {
        suppressZoom = true;
        zoomSlider.Value = Math.Clamp(surface.Zoom * 100, zoomSlider.Minimum, zoomSlider.Maximum);
        zoomText.Text = Math.Round(surface.Zoom * 100) + "%";
        suppressZoom = false;
    }

    private void SyncListSelection(Guid id)
    {
        foreach (object entry in listBox.Items)
        {
            if (entry is ListBoxItem { Tag: Guid item } itemEntry && item == id)
            {
                if (!ReferenceEquals(listBox.SelectedItem, itemEntry)) listBox.SelectedItem = itemEntry;
                return;
            }
        }
    }

    // ---------------------------------------------------------------- graph relation CRUD

    private void AddRelationFromGraph(Guid? preferredSourceId)
    {
        KnowledgeBase knowledge = book.EnsureKnowledge();
        List<KbCard> people = CharacterModel.Characters(knowledge);
        if (people.Count < 2)
        {
            statusText.Text = T("G.NeedTwoCharacters");
            return;
        }
        Guid initialSource = preferredSourceId is Guid sid && people.Any(c => c.Id == sid)
            ? sid
            : people[0].Id;
        Guid? initialTarget = people.FirstOrDefault(c => c.Id != initialSource)?.Id;

        RelationEditInput? input = RelationDialog.AskRich(
            this,
            T("G.AddRelation"),
            people,
            initialSource,
            people,
            CharacterModel.CommonNames(knowledge),
            initialTarget,
            "",
            RelationCategory.Neutral,
            RelationStrength.Medium,
            "",
            (srcId, tgtId, name) =>
            {
                if (srcId is not Guid sId || tgtId is not Guid tId || sId == tId)
                    return T("Char.RelationInvalid");
                KbCard? sCard = knowledge.FindCard(sId);
                KbCard? tCard = knowledge.FindCard(tId);
                if (sCard == null || tCard == null) return T("Char.RelationInvalid");
                return CharacterModel.CheckRelation(knowledge, sCard, tCard, name) switch
                {
                    RelationAddResult.InvalidName => T("Char.RelationInvalid"),
                    RelationAddResult.NameConflict => T("Char.RelationNameConflict"),
                    RelationAddResult.Duplicate => T("Char.RelationDuplicate"),
                    RelationAddResult.LimitReached => T("Char.RelationLimit"),
                    RelationAddResult.WrongType => T("Char.RelationWrongType"),
                    _ => null
                };
            });
        if (input == null) return;

        KnowledgeBase previous = knowledge.Clone();
        KbCard? sourceCard = knowledge.FindCard(input.SourceId);
        KbCard? targetCard = knowledge.FindCard(input.TargetId);
        if (sourceCard == null || targetCard == null) return;

        KbRelationMeta? meta = CharacterModel.NormalizeMeta(input.Category, input.Strength, input.Note);
        RelationAddResult added = CharacterModel.AddRelation(knowledge, sourceCard, targetCard, input.Name, meta);
        if (added != RelationAddResult.Added)
        {
            book.Knowledge = previous;
            statusText.Text = T("Char.RelationInvalid");
            return;
        }
        if (!TryPersistBookChange(previous)) return;

        KbField? field = knowledge.FindType(sourceCard.TypeId)?.Fields
            .FirstOrDefault(f => string.Equals(f.Name, input.Name.Trim(), StringComparison.Ordinal));
        RefreshGraph();
        if (field != null)
        {
            var newKey = new GraphEdgeKey(sourceCard.Id, field.Id, targetCard.Id);
            selectedId = null;
            selectedEdgeKey = newKey;
            surface.SetSelection(null, newKey);
            UpdateDetails(null, newKey);
        }
        statusText.Text = T("Char.RelationAdded");
    }

    private void EditRelationFromGraph(GraphEdgeKey edgeKey)
    {
        GraphEdge? edge = graph.Edges.FirstOrDefault(candidate => candidate.Key == edgeKey);
        KnowledgeBase? knowledge = book.Knowledge;
        if (edge == null || knowledge == null) return;

        KbCard? sourceCard = knowledge.FindCard(edge.SourceId);
        if (sourceCard == null) return;
        List<KbCard> targets = CharacterModel.Characters(knowledge)
            .Where(c => c.Id != sourceCard.Id)
            .ToList();
        if (targets.Count == 0) return;

        RelationEditInput? input = RelationDialog.AskRich(
            this,
            T("Char.EditRelation"),
            null,
            sourceCard.Id,
            targets,
            CharacterModel.CommonNames(knowledge),
            edge.TargetId,
            edge.FieldName,
            edge.Category,
            edge.Strength,
            edge.Note,
            (_, tgtId, name) =>
            {
                if (tgtId is not Guid tId || knowledge.FindCard(tId) is not { } tCard)
                    return T("Char.RelationInvalid");
                if (tId != edge.TargetId || !string.Equals(name.Trim(), edge.FieldName, StringComparison.Ordinal))
                {
                    RelationAddResult probe = CharacterModel.CheckRelation(knowledge, sourceCard, tCard, name);
                    if (probe == RelationAddResult.NameConflict) return T("Char.RelationNameConflict");
                    if (probe == RelationAddResult.InvalidName) return T("Char.RelationInvalid");
                    if (probe == RelationAddResult.LimitReached) return T("Char.RelationLimit");
                    if (probe == RelationAddResult.WrongType) return T("Char.RelationWrongType");
                }
                return null;
            });
        if (input == null) return;

        KnowledgeBase previous = knowledge.Clone();
        KbCard? newTarget = knowledge.FindCard(input.TargetId);
        if (newTarget == null) return;
        KbRelationMeta? meta = CharacterModel.NormalizeMeta(input.Category, input.Strength, input.Note);
        RelationAddResult result = CharacterModel.SetRelation(
            knowledge, sourceCard, edge.FieldId, edge.TargetId, newTarget, input.Name, meta);
        if (result != RelationAddResult.Added)
        {
            book.Knowledge = previous;
            statusText.Text = T("Char.RelationInvalid");
            return;
        }
        if (!TryPersistBookChange(previous)) return;

        KbField? updatedField = knowledge.FindType(sourceCard.TypeId)?.Fields
            .FirstOrDefault(f => string.Equals(f.Name, input.Name.Trim(), StringComparison.Ordinal));
        RefreshGraph();
        if (updatedField != null)
        {
            var newKey = new GraphEdgeKey(sourceCard.Id, updatedField.Id, newTarget.Id);
            selectedId = null;
            selectedEdgeKey = newKey;
            surface.SetSelection(null, newKey);
            UpdateDetails(null, newKey);
        }
        statusText.Text = T("G.RelationUpdated");
    }

    private void DeleteRelationFromGraph(GraphEdgeKey edgeKey)
    {
        GraphEdge? edge = graph.Edges.FirstOrDefault(candidate => candidate.Key == edgeKey);
        KnowledgeBase? knowledge = book.Knowledge;
        if (edge == null || knowledge == null) return;
        KbCard? sourceCard = knowledge.FindCard(edge.SourceId);
        KbCard? targetCard = knowledge.FindCard(edge.TargetId);
        if (sourceCard == null || targetCard == null) return;

        string prompt = T("G.DeleteRelationConfirm", sourceCard.Title, targetCard.Title, edge.FieldName);
        bool confirmed = ConfirmDelete?.Invoke(prompt) ??
            MessageBox.Show(this, prompt, T("Char.RelationRemove"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (!confirmed) return;

        KnowledgeBase previous = knowledge.Clone();
        if (!CharacterModel.RemoveRelation(knowledge, sourceCard, edge.FieldId, edge.TargetId)) return;
        if (!TryPersistBookChange(previous)) return;

        selectedEdgeKey = null;
        surface.SetSelection(null, null);
        RefreshGraph();
        UpdateDetails(null, null);
        statusText.Text = T("Char.RelationRemoved");
    }

    private bool TryPersistBookChange(KnowledgeBase rollbackSnapshot)
    {
        if (SaveRequested == null) return true;
        try
        {
            string? failure = SaveRequested();
            if (failure == null) return true;
            book.Knowledge = rollbackSnapshot;
            RefreshGraph();
            statusText.Text = T("Char.SaveFailed", failure);
            return false;
        }
        catch (Exception ex)
        {
            book.Knowledge = rollbackSnapshot;
            RefreshGraph();
            statusText.Text = T("Char.SaveFailed", ex.Message);
            return false;
        }
    }

    // ---------------------------------------------------------------- PNG export

    private void ExportGraphPng()
    {
        IReadOnlyCollection<Guid> visibleIds = surface.VisibleNodes;
        if (visibleIds.Count == 0)
        {
            statusText.Text = T("G.ExportEmpty");
            return;
        }
        string defaultName = SanitizeFileName(book.Title) + "-relations.png";
        string? path = ChooseExportPath != null
            ? ChooseExportPath(defaultName)
            : PromptExportPath(defaultName);
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            List<GraphNode> visibleNodes = graph.Nodes
                .Where(node => visibleIds.Contains(node.CardId))
                .ToList();
            List<GraphEdge> visibleEdges = surface.VisibleEdges.ToList();
            GraphPngExporter.ExportPng(
                path,
                book.Title + " — " + T("G.PeopleTitle"),
                visibleNodes,
                visibleEdges,
                surface.CurrentPositions,
                surface.EdgeOffsets,
                NodeColor);
            statusText.Text = T("G.ExportSuccess", path);
        }
        catch (Exception ex)
        {
            statusText.Text = T("G.ExportFailed", ex.Message);
        }
    }

    private string? PromptExportPath(string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = T("G.ExportTitle"),
            Filter = "PNG (*.png)|*.png",
            DefaultExt = ".png",
            FileName = defaultFileName
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = System.IO.Path.GetInvalidFileNameChars();
        string cleaned = new string((name ?? "graph").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "graph" : cleaned;
    }

    // ---------------------------------------------------------------- details pane

    private void UpdateDetails(Guid? nodeId, GraphEdgeKey? edgeKey)
    {
        detailsHost.Children.Clear();

        if (nodeId is Guid id && graph.ById.TryGetValue(id, out GraphNode? node))
        {
            detailsHost.Children.Add(Heading(T("K.GraphDetailsHeading")));
            detailsHost.Children.Add(new TextBlock
            {
                Text = node.Title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = CharacterUi.Ink,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            });
            if (activeEvolvedStates.TryGetValue(id, out CharacterStateChange? evoState))
            {
                detailsHost.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF6, 0xDF)),
                    BorderBrush = CharacterUi.Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(6, 4, 6, 4),
                    Margin = new Thickness(0, 2, 0, 6),
                    Child = new TextBlock
                    {
                        Text = T("G.TimelineStateCard", evoState.StageLabel, evoState.StatusSummary),
                        FontSize = 11.5,
                        Foreground = CharacterUi.Ink,
                        TextWrapping = TextWrapping.Wrap
                    }
                });
            }
            string subtitle = string.IsNullOrWhiteSpace(node.TypeName) ? T("K.GraphUnknownType") : node.TypeName;
            if (!string.IsNullOrWhiteSpace(node.Faction)) subtitle += " · " + node.Faction;
            detailsHost.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 11.5,
                Foreground = CharacterUi.Muted,
                Margin = new Thickness(0, 0, 0, 4)
            });
            if (node.Tags.Count > 0)
            {
                var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                foreach (string tag in node.Tags)
                {
                    chips.Children.Add(new Border
                    {
                        Background = CharacterUi.Paper,
                        BorderBrush = CharacterUi.Line,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 0, 5, 0),
                        Margin = new Thickness(0, 0, 4, 3),
                        Child = new TextBlock { Text = "#" + tag, FontSize = 10.5, Foreground = CharacterUi.Muted }
                    });
                }
                detailsHost.Children.Add(chips);
            }
            detailsHost.Children.Add(new TextBlock
            {
                Text = T("K.GraphCounts", node.Outgoing, node.Incoming),
                FontSize = 11.5,
                Foreground = CharacterUi.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var actionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button open = OutlineButton(T("K.GraphOpen"), () => { OpenCard?.Invoke(id); RefreshGraph(); });
            actionRow.Children.Add(open);
            Button pinBtn = OutlineButton(pinned.Contains(id) ? T("K.GraphUnpin") : T("G.Pin"), () => TogglePin(id));
            actionRow.Children.Add(pinBtn);
            Button addFromHere = OutlineButton(T("G.AddRelation"), () => AddRelationFromGraph(id));
            actionRow.Children.Add(addFromHere);
            detailsHost.Children.Add(actionRow);

            AddEdgeSection(T("K.GraphOutgoing"), graph.OutgoingOf(id), id);
            AddEdgeSection(T("K.GraphIncoming"), graph.IncomingOf(id), id);
            SaveState();
            return;
        }

        if (edgeKey is GraphEdgeKey key)
        {
            detailsHost.Children.Add(Heading(T("K.GraphEdgeHeading")));
            GraphEdge? edge = graph.Edges.FirstOrDefault(candidate => candidate.Key == key);
            if (edge == null)
            {
                detailsHost.Children.Add(Caption(T("K.GraphNoSelection")));
                return;
            }
            string sourceTitle = graph.ById.TryGetValue(edge.SourceId, out GraphNode? sNode) ? sNode.Title : T("K.GraphMissingTarget");
            string targetTitle = graph.ById.TryGetValue(edge.TargetId, out GraphNode? tNode) ? tNode.Title : T("K.GraphMissingTarget");
            detailsHost.Children.Add(new TextBlock
            {
                Text = edge.FieldName,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = CharacterUi.Ink,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            });
            detailsHost.Children.Add(new TextBlock
            {
                Text = sourceTitle + " → " + targetTitle,
                FontSize = 12.5,
                Foreground = CharacterUi.AccentText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });

            (byte R, byte G, byte B) catRgb = CharacterModel.CategoryRgb(edge.Category);
            var badge = new Border
            {
                Background = CharacterUi.SoftTint(catRgb),
                BorderBrush = CharacterUi.FromRgb(catRgb),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2, 7, 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock
                {
                    Text = CharacterModel.CategoryLabel(edge.Category) + " · " +
                        CharacterModel.StrengthLabel(edge.Strength),
                    FontSize = 11.5,
                    Foreground = CharacterUi.FromRgb(catRgb)
                }
            };
            detailsHost.Children.Add(badge);

            detailsHost.Children.Add(Caption(T("Char.RelationNote")));
            detailsHost.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(edge.Note) ? T("Char.RelationNoteEmpty") : edge.Note,
                FontSize = 12,
                Foreground = string.IsNullOrWhiteSpace(edge.Note) ? CharacterUi.Muted : CharacterUi.Ink,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var edgeActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button editBtn = CharacterUi.MakeButton(T("Char.EditRelation"), () => EditRelationFromGraph(edge.Key),
                CharacterUi.PrimaryButtonStyle());
            editBtn.Padding = new Thickness(10, 4, 10, 4);
            editBtn.Margin = new Thickness(0, 0, 6, 6);
            Button delBtn = OutlineButton(T("Char.RelationRemove"), () => DeleteRelationFromGraph(edge.Key));
            delBtn.Foreground = CharacterUi.Danger;
            edgeActions.Children.Add(editBtn);
            edgeActions.Children.Add(delBtn);
            detailsHost.Children.Add(edgeActions);

            detailsHost.Children.Add(Caption(T("K.GraphPairHeading")));
            AddOpenButton(edge.SourceId, T("K.GraphOpenSource"));
            AddOpenButton(edge.TargetId, T("K.GraphOpenTarget"));
            return;
        }

        detailsHost.Children.Add(Heading(T("K.GraphDetailsHeading")));
        detailsHost.Children.Add(Caption(T("K.GraphNoSelection")));
    }

    private void AddEdgeSection(string title, IReadOnlyList<GraphEdge> edges, Guid self)
    {
        var heading = Caption(title);
        heading.Margin = new Thickness(0, 6, 0, 4);
        detailsHost.Children.Add(heading);
        if (edges.Count == 0)
        {
            detailsHost.Children.Add(Caption(T("K.GraphNoRelations")));
            return;
        }
        foreach (GraphEdge edge in edges)
        {
            Guid otherId = edge.SourceId == self ? edge.TargetId : edge.SourceId;
            string other = graph.ById.TryGetValue(otherId, out GraphNode? node) ? node.Title : T("K.GraphMissingTarget");
            var rowPanel = new StackPanel { Orientation = Orientation.Horizontal };
            rowPanel.Children.Add(new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = CharacterUi.FromRgb(CharacterModel.CategoryRgb(edge.Category)),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            rowPanel.Children.Add(new TextBlock
            {
                Text = edge.FieldName + " → " + other,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = CharacterUi.AccentText
            });
            var row = new Button
            {
                Content = rowPanel,
                Style = CharacterUi.FlatButtonStyle(),
                Padding = new Thickness(0, 2, 0, 2),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 2)
            };
            AutomationProperties.SetName(row, edge.FieldName + " → " + other);
            GraphEdgeKey captured = edge.Key;
            row.Click += (_, _) =>
            {
                selectedId = null;
                selectedEdgeKey = captured;
                surface.SetSelection(null, captured);
                UpdateDetails(null, captured);
            };
            detailsHost.Children.Add(row);
        }
    }

    private void AddOpenButton(Guid id, string label)
    {
        Button open = OutlineButton(label, () => { OpenCard?.Invoke(id); RefreshGraph(); });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new Thickness(0, 0, 0, 6);
        detailsHost.Children.Add(open);
    }

    private void SaveState()
    {
        if (!IsLoaded) return;
        Saved[book.Id] = new ViewState
        {
            Positions = new Dictionary<Guid, Point>(positions),
            Pinned = new HashSet<Guid>(pinned),
            Zoom = surface.Zoom,
            Pan = surface.Pan,
            Selected = surface.SelectedNode
        };
        SchedulePersistLayout();
    }

    private void SchedulePersistLayout()
    {
        if (string.IsNullOrWhiteSpace(workspaceStatePath) || !IsLoaded) return;
        layoutPersistDebounce.Stop();
        layoutPersistDebounce.Start();
    }

    private void PersistLayoutNow()
    {
        if (string.IsNullOrWhiteSpace(workspaceStatePath)) return;
        var state = new GraphViewState
        {
            Zoom = surface.Zoom,
            PanX = surface.Pan.X,
            PanY = surface.Pan.Y
        };
        foreach ((Guid id, Point pt) in positions)
        {
            state.Nodes[id] = new GraphNodeLayout
            {
                X = pt.X,
                Y = pt.Y,
                Pinned = pinned.Contains(id)
            };
        }
        try
        {
            WorkspaceStateStore.SaveGraphLayout(workspaceStatePath, book.Id, state);
        }
        catch
        {
            // Layout persistence failure must never crash or block graph closing.
        }
    }

    private void OnLanguageChanged()
    {
        Title = T("G.PeopleTitle");
        emptyHost.Text = T("G.PeopleEmpty");
        emptyHint.Text = T("G.PeopleHint");
        filterEmptyText.Text = T("G.FilterEmpty");
        filterEmptyClearButton.Content = T("Char.FilterClear");
        fitButton.Content = T("K.GraphFit");
        relayoutButton.Content = T("K.GraphRelayout");
        zoomOutButton.Content = T("K.GraphZoomOut");
        zoomInButton.Content = T("K.GraphZoomIn");
        listToggle.Content = T("K.GraphNodeList");
        scopeToggle.Content = T(localScope ? "K.GraphScopeLocal" : "K.GraphScopeAll");
        addRelationButton.Content = T("G.AddRelation");
        exportPngButton.Content = T("G.ExportPng");
        clearFiltersButton.Content = T("Char.FilterClear");
        zoomText.Text = Math.Round(surface.Zoom * 100) + "%";
        AutomationProperties.SetName(surface, T("G.PeopleTitle"));
        AutomationProperties.SetName(listBox, T("K.GraphNodeList"));
        AutomationProperties.SetName(fitButton, T("K.GraphFit"));
        AutomationProperties.SetName(relayoutButton, T("K.GraphRelayout"));
        AutomationProperties.SetName(zoomOutButton, T("K.GraphZoomOut"));
        AutomationProperties.SetName(zoomInButton, T("K.GraphZoomIn"));
        AutomationProperties.SetName(zoomSlider, T("K.GraphZoomValue"));
        AutomationProperties.SetName(listToggle, T("K.GraphNodeList"));
        AutomationProperties.SetName(addRelationButton, T("G.AddRelation"));
        AutomationProperties.SetName(exportPngButton, T("G.ExportPng"));
        AutomationProperties.SetName(factionFilterBox, T("Char.Faction"));
        AutomationProperties.SetName(tagFilterBox, T("Char.Tags"));
        AutomationProperties.SetName(categoryFilterBox, T("Char.RelationCategory"));
        PopulateFilterControls();
        AttachNodeMenus();
        UpdateDetails(selectedId, selectedEdgeKey);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        layoutPersistDebounce.Stop();
        SaveState();
        PersistLayoutNow();
        Localization.Changed -= OnLanguageChanged;
    }

    private Button OutlineButton(string label, Action action)
    {
        Button button = CharacterUi.MakeButton(label, action, CharacterUi.OutlineButtonStyle());
        button.Padding = new Thickness(10, 4, 10, 4);
        button.Margin = new Thickness(0, 0, 6, 6);
        return button;
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = CharacterUi.Muted,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private static TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = CharacterUi.Muted,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 4)
    };
}
