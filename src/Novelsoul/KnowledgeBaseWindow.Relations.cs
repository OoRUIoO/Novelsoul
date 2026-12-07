using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Novelsoul;

/// <summary>
/// Material relationship graph. It is a view of the same knowledge draft: Reference field values are
/// projected into nodes and edges, never copied into a second data set. Edge creation/editing stays
/// in the card edit form.
/// </summary>
public sealed partial class KnowledgeBaseWindow
{
    private enum GraphScope
    {
        All,
        Direct
    }

    private bool graphMode;
    private bool graphNarrow;
    private bool graphSyncing;
    private bool graphViewportReady;
    private RelationGraph? graph;
    private GraphSurface? graphSurface;
    private Grid? graphBody;
    private Grid? graphCanvasContainer;
    private Border? graphCanvasFrame;
    private StackPanel? graphDetails;
    private ScrollViewer? graphSideScroll;
    private ListBox? graphNodeList;
    private TextBox? graphSearch;
    private ComboBox? graphTypeBox;
    private TextBlock? graphCountText;
    private TextBlock? graphZoomText;
    private TextBlock? graphCenterText;
    private TextBlock? graphWarningText;
    private TextBlock? graphNarrowSummary;
    private Button? graphOpenButton;
    private Button? graphScopeAllButton;
    private Button? graphScopeDirectButton;
    private Button? viewWikiButton;
    private Button? viewGraphButton;
    private Border? viewSwitch;
    private Grid? graphOverlayHost;
    private Guid? graphSelected;
    private GraphEdgeKey? graphSelectedEdge;
    private Guid? graphCenter;
    private Guid? graphTypeFilter;
    private string graphQuery = string.Empty;
    private GraphScope graphScope = GraphScope.All;
    private readonly Dictionary<Guid, Point> graphPositions = new();
    private readonly HashSet<Guid> graphPinned = new();
    private CancellationTokenSource? graphLayoutCancel;
    private int graphLayoutVersion;
    private bool graphLayoutRunning;
    private bool graphFitAfterLayout;
    private double graphZoom = 1;
    private Vector graphPan;

    private static readonly int[] TypePalette =
    {
        0xE8F0E9, 0xEDE9F4, 0xF3EDE4, 0xE6F0F2, 0xF2E9EC, 0xEBEEF3, 0xF0F1E5, 0xE9EDF7
    };

    internal bool GraphLayoutRunning => graphLayoutRunning;

    // ---------------------------------------------------------------- entry and switching

    private void ShowGraph(bool direct)
    {
        CollectEditForm();
        CaptureScroll();
        editing = false;
        structureMode = false;
        graphMode = true;
        graph = RelationGraph.Build(draft);
        CancelGraphLayout();
        if (direct)
        {
            Guid? center = selectedCard?.Id ?? graphSelected;
            if (center is Guid id && graph.ById.ContainsKey(id))
            {
                graphCenter = id;
                graphScope = GraphScope.Direct;
            }
            else
            {
                UpdateStatus(T("K.GraphDirectNeedNode"));
            }
        }
        else if (graphScope == GraphScope.All && graphCenter == null)
        {
            graphCenter = selectedCard?.Id;
        }
        graphSelectedEdge = null;
        graphSelected = graphSelected is Guid selected && graph.ById.ContainsKey(selected) ? selected : null;
        readingScroll = null;
        readingLayout = null;
        EnsureGraphLayout(false);
        ShowBrowseChrome();
        contentHost.Children.Clear();
        contentHost.Children.Add(BuildGraphView());
        ApplyChrome();
        ScheduleGraphViewport(direct);
        if (graph.Missing.Count > 0)
            UpdateStatus(T("K.GraphMissingStatus", graph.Missing.Count));
        else
            UpdateStatus(T(direct && graphScope == GraphScope.Direct ? "K.GraphStatusDirect" : "K.GraphStatusAll"));
        localizer.Capture(this);
    }

    private void ShowWikiView()
    {
        if (!graphMode) return;
        graphMode = false;
        CancelGraphLayout();
        graphSurface?.CancelDrag();
        RenderCurrentView();
        UpdateStatus(T("K.StatusBrowse"));
    }

    private void UpdateViewSwitcher()
    {
        if (viewSwitch == null) return;
        viewSwitch.Visibility = structureMode ? Visibility.Collapsed : Visibility.Visible;
        StyleSegment(viewWikiButton, !graphMode);
        StyleSegment(viewGraphButton, graphMode);
        if (viewWikiButton != null) AutomationProperties.SetName(viewWikiButton, T("K.ViewWiki"));
        if (viewGraphButton != null) AutomationProperties.SetName(viewGraphButton, T("K.ViewGraph"));
    }

    private static void StyleSegment(Button? button, bool active)
    {
        if (button == null) return;
        button.Background = active ? Paper : Brushes.Transparent;
        button.Foreground = active ? AccentText : Muted;
        button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        button.BorderBrush = active ? Line : Brushes.Transparent;
        button.BorderThickness = new Thickness(active ? 1 : 0);
    }

    private Border BuildViewSwitcher()
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        viewWikiButton = MakeButton(T("K.ViewWiki"), ShowWikiView, FlatButtonStyle());
        viewGraphButton = MakeButton(T("K.ViewGraph"), () => ShowGraph(false), FlatButtonStyle());
        foreach (Button button in new[] { viewWikiButton, viewGraphButton })
        {
            button.Padding = new Thickness(11, 4, 11, 4);
            button.FontSize = 12.5;
            button.Margin = new Thickness(1);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        stack.Children.Add(viewWikiButton);
        stack.Children.Add(viewGraphButton);
        return new Border
        {
            Background = ColorBrush(0xEEF0F3),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 12, 0),
            Child = stack
        };
    }

    // ---------------------------------------------------------------- view construction

    private UIElement BuildGraphView()
    {
        var root = new Grid { Margin = new Thickness(14, 12, 14, 12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.Children.Add(BuildGraphToolbar());

        graphBody = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        graphNarrow = contentHost.ActualWidth > 0 && contentHost.ActualWidth < 900;
        UIElement canvas = BuildGraphCanvas();
        UIElement side = BuildGraphSidePanel();
        if (graphNarrow)
        {
            graphBody.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            graphBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            graphBody.Children.Add(canvas);
            Grid.SetRow(side, 1);
            graphBody.Children.Add(side);
        }
        else
        {
            graphBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            graphBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            graphBody.Children.Add(canvas);
            Grid.SetColumn(side, 1);
            graphBody.Children.Add(side);
        }
        Grid.SetRow(graphBody, 1);
        root.Children.Add(graphBody);

        ApplyGraphFilters();
        UpdateGraphToolbarState();
        return root;
    }

    private UIElement BuildGraphToolbar()
    {
        var panel = new StackPanel();
        var heading = new DockPanel { LastChildFill = true };
        var title = new TextBlock
        {
            Text = string.Format(CultureInfo.CurrentCulture, T("K.GraphHeading"), book.Title),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(title, Dock.Left);
        heading.Children.Add(title);
        if (changed)
        {
            heading.Children.Add(new Border
            {
                Background = ColorBrush(0xFBF1DC),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(10, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = T("K.GraphDraft"), FontSize = 11, Foreground = ColorBrush(0x8A5A12) }
            });
        }
        panel.Children.Add(heading);

        var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        graphSearch = Input(T("K.GraphSearchAutomation"));
        graphSearch.Width = 180;
        graphSearch.Height = 28;
        graphSearch.ToolTip = T("K.GraphSearchPlaceholder");
        graphSearch.Text = graphQuery;
        var searchHint = new TextBlock
        {
            Text = T("K.GraphSearchPlaceholder"),
            FontSize = 12.5,
            Foreground = Muted,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = graphQuery.Length == 0 ? Visibility.Visible : Visibility.Collapsed
        };
        var searchHost = new Grid();
        searchHost.Children.Add(graphSearch);
        searchHost.Children.Add(searchHint);
        graphSearch.TextChanged += (_, _) =>
        {
            searchHint.Visibility = graphSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (graphSyncing) return;
            graphQuery = graphSearch.Text.Trim();
            ApplyGraphFilters();
        };
        filters.Children.Add(WithMargin(searchHost, 0, 0, 6, 6));

        graphTypeBox = new ComboBox
        {
            Width = 132,
            Height = 28,
            FontSize = 12.5,
            Background = Paper,
            BorderBrush = Line,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = T("K.GraphTypeFilter")
        };
        AutomationProperties.SetName(graphTypeBox, T("K.GraphTypeFilter"));
        var choices = new List<GraphTypeChoice> { new(null, T("K.GraphTypeAll")) };
        if (graphTypeFilter is Guid lostFilter && graph!.Nodes.All(node => node.TypeId != lostFilter))
            graphTypeFilter = null;
        foreach (KbType type in draft.Types)
        {
            if (!graph!.Nodes.Any(node => node.TypeId == type.Id)) continue;
            choices.Add(new GraphTypeChoice(type.Id, type.Name));
        }
        graphTypeBox.ItemsSource = choices;
        graphTypeBox.SelectedIndex = graphTypeFilter is Guid filter
            ? Math.Max(0, choices.FindIndex(choice => choice.TypeId == filter))
            : 0;
        graphTypeBox.SelectionChanged += (_, _) =>
        {
            if (graphSyncing) return;
            if (graphTypeBox.SelectedItem is GraphTypeChoice choice)
            {
                graphTypeFilter = choice.TypeId;
                ApplyGraphFilters();
            }
        };
        filters.Children.Add(WithMargin(graphTypeBox, 0, 0, 8, 6));

        graphScopeAllButton = MakeButton(T("K.GraphScopeAll"), () => SetGraphScope(GraphScope.All), FlatButtonStyle());
        graphScopeDirectButton = MakeButton(T("K.GraphScopeDirect"), () => SetGraphScope(GraphScope.Direct), FlatButtonStyle());
        foreach (Button button in new[] { graphScopeAllButton, graphScopeDirectButton })
        {
            button.FontSize = 12.5;
            button.Padding = new Thickness(9, 4, 9, 4);
            button.BorderThickness = new Thickness(1);
            button.BorderBrush = Line;
            button.Margin = new Thickness(0, 0, 6, 6);
            filters.Children.Add(button);
        }

        var zoomOut = MakeButton(T("K.GraphZoomOut"), () => ZoomGraph(1 / 1.25), OutlineButtonStyle());
        var zoomIn = MakeButton(T("K.GraphZoomIn"), () => ZoomGraph(1.25), OutlineButtonStyle());
        var fit = MakeButton(T("K.GraphFit"), FitGraph, OutlineButtonStyle());
        var relayout = MakeButton(T("K.GraphRelayout"), RelayoutGraph, OutlineButtonStyle());
        graphZoomText = new TextBlock
        {
            Text = "100%",
            FontSize = 12,
            Foreground = Muted,
            MinWidth = 42,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(graphZoomText, T("K.GraphZoomValue"));
        filters.Children.Add(WithMargin(zoomOut, 0, 0, 2, 6));
        filters.Children.Add(WithMargin(graphZoomText, 0, 0, 2, 6));
        filters.Children.Add(WithMargin(zoomIn, 0, 0, 6, 6));
        filters.Children.Add(WithMargin(fit, 0, 0, 6, 6));
        filters.Children.Add(WithMargin(relayout, 0, 0, 10, 6));

        graphCountText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        filters.Children.Add(graphCountText);
        panel.Children.Add(filters);

        var context = new WrapPanel();
        graphCenterText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = AccentText,
            Margin = new Thickness(0, 0, 10, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        graphWarningText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = ColorBrush(0x8A5A12),
            Margin = new Thickness(0, 0, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        context.Children.Add(graphCenterText);
        context.Children.Add(graphWarningText);
        panel.Children.Add(context);

        var legendHost = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        legendHost.Children.Add(new TextBlock
        {
            Text = T("K.GraphLegend"),
            FontSize = 11,
            Foreground = Muted,
            Margin = new Thickness(0, 0, 8, 2),
            VerticalAlignment = VerticalAlignment.Center
        });
        foreach (IGrouping<string, GraphNode> group in graph!.Nodes.GroupBy(node =>
                     string.IsNullOrWhiteSpace(node.TypeName) ? T("K.GraphUnknownType") : node.TypeName))
        {
            var swatch = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(2),
                Background = FrozenBrush(GraphTypeColor(group.First().TypeId)),
                BorderBrush = ColorBrush(0xC9CFD6),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2) };
            row.Children.Add(swatch);
            row.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontSize = 11,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center
            });
            legendHost.Children.Add(row);
        }
        panel.Children.Add(legendHost);
        return panel;
    }

    private UIElement WithMargin(FrameworkElement element, double left, double top, double right, double bottom)
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    private UIElement BuildGraphCanvas()
    {
        graphCanvasContainer = new Grid
        {
            Background = ColorBrush(0xF7F8FA),
            ClipToBounds = true
        };
        graphSurface = new GraphSurface { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(graphSurface, T("K.GraphSurfaceAutomation"));
        graphSurface.Configure(graph!.Nodes, graph.Edges, graphPositions, GraphTypeColor);
        graphSurface.NodeSelected += id => SelectGraphNode(id, center: false);
        graphSurface.NodeActivated += OpenGraphNode;
        graphSurface.EdgeSelected += key => SelectGraphEdge(key);
        graphSurface.BlankSelected += () => SelectGraphNode(null, center: false);
        graphSurface.NodeMoved += (id, point) =>
        {
            graphPositions[id] = point;
            graphPinned.Add(id);
        };
        graphSurface.ViewChanged += () =>
        {
            if (graphSurface == null) return;
            graphZoom = graphSurface.Zoom;
            graphPan = graphSurface.Pan;
            graphViewportReady = true;
            UpdateGraphZoomText();
        };
        graphSurface.SetViewport(graphZoom, graphPan);
        graphCanvasContainer.Children.Add(graphSurface);

        graphOverlayHost = new Grid();
        graphCanvasContainer.Children.Add(graphOverlayHost);

        graphCanvasFrame = new Border
        {
            Background = ColorBrush(0xF7F8FA),
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            MinHeight = graphNarrow ? 150 : 200,
            Child = graphCanvasContainer
        };
        AutomationProperties.SetName(graphCanvasFrame, T("K.GraphSurfaceAutomation"));
        return graphCanvasFrame;
    }

    private UIElement BuildGraphSidePanel()
    {
        if (graphNarrow)
        {
            // Narrow layout folds details and the node list into one summary bar under the
            // canvas, so the canvas keeps its height and nothing overlays it. Canvas nodes stay
            // focusable with Tab and the compact bar keeps the open-card action available.
            graphDetails = new StackPanel();
            var bar = new Grid
            {
                Height = 52,
                Margin = new Thickness(0, 8, 0, 0)
            };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            graphNarrowSummary = new TextBlock
            {
                FontSize = 13,
                Foreground = Ink,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            bar.Children.Add(graphNarrowSummary);
            graphOpenButton = MakeButton(T("K.GraphOpen"), () =>
            {
                if (graphSelected is Guid id) OpenGraphNode(id);
                else if (graphSelectedEdge is GraphEdgeKey key) OpenGraphNode(key.SourceId);
            }, PrimaryButtonStyle());
            graphOpenButton.Width = 150;
            graphOpenButton.Padding = new Thickness(8, 5, 8, 5);
            graphOpenButton.IsEnabled = graphSelected != null || graphSelectedEdge != null;
            graphOpenButton.Opacity = graphOpenButton.IsEnabled ? 1 : 0.45;
            graphOpenButton.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(graphOpenButton, T("K.GraphOpen"));
            Grid.SetColumn(graphOpenButton, 1);
            bar.Children.Add(graphOpenButton);
            return bar;
        }

        var root = new Grid { Margin = new Thickness(12, 0, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(150) });

        graphSideScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 8, 0),
            Focusable = true
        };
        graphDetails = new StackPanel();
        graphSideScroll.Content = graphDetails;
        root.Children.Add(graphSideScroll);

        graphOpenButton = MakeButton(T("K.GraphOpen"), () =>
        {
            if (graphSelected is Guid id) OpenGraphNode(id);
            else if (graphSelectedEdge is GraphEdgeKey key) OpenGraphNode(key.SourceId);
        }, PrimaryButtonStyle());
        graphOpenButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        graphOpenButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        graphOpenButton.Margin = new Thickness(0, graphNarrow ? 4 : 8, 8, 0);
        graphOpenButton.Padding = new Thickness(8, graphNarrow ? 5 : 7, 8, graphNarrow ? 5 : 7);
        graphOpenButton.IsEnabled = graphSelected != null || graphSelectedEdge != null;
        graphOpenButton.Opacity = graphOpenButton.IsEnabled ? 1 : 0.45;
        AutomationProperties.SetName(graphOpenButton, T("K.GraphOpen"));
        Grid.SetRow(graphOpenButton, 1);
        root.Children.Add(graphOpenButton);

        var listHeading = new TextBlock
        {
            Text = T("K.GraphNodeList"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Muted,
            Margin = new Thickness(0, 12, 8, 4)
        };
        Grid.SetRow(listHeading, 2);
        root.Children.Add(listHeading);

        graphNodeList = new ListBox
        {
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontSize = 12
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(graphNodeList, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(graphNodeList, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(graphNodeList, T("K.GraphListAutomation"));
        graphNodeList.SelectionChanged += (_, _) =>
        {
            if (graphSyncing) return;
            if (graphNodeList.SelectedItem is ListBoxItem item && item.Tag is Guid id) SelectGraphNode(id, center: true);
        };
        graphNodeList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && graphNodeList.SelectedItem is ListBoxItem item && item.Tag is Guid id)
            {
                OpenGraphNode(id);
                e.Handled = true;
            }
        };
        Grid.SetRow(graphNodeList, 3);
        root.Children.Add(graphNodeList);
        AutomationProperties.SetName(graphDetails, T("K.GraphDetailsHeading"));
        return root;
    }

    // ---------------------------------------------------------------- filtering and projection

    private void ApplyGraphFilters()
    {
        if (graph == null || graphSurface == null) return;
        HashSet<Guid> visible = VisibleNodeIds();
        if (graphSelected is Guid selected && !visible.Contains(selected))
        {
            graphSelected = null;
            graphSelectedEdge = null;
        }
        if (graphSelectedEdge is GraphEdgeKey key &&
            (!visible.Contains(key.SourceId) || !visible.Contains(key.TargetId))) graphSelectedEdge = null;

        graphSurface.EdgeFilter = edge =>
            graphScope != GraphScope.Direct ||
            graphCenter is not Guid center ||
            edge.SourceId == center || edge.TargetId == center;
        graphSurface.SetVisible(visible);
        graphSurface.SetSelection(graphSelected, graphSelectedEdge);

        List<GraphNode> matches = graph.Nodes.Where(MatchedByQuery).ToList();
        var matchIds = matches.Select(node => node.CardId).ToHashSet();
        graphSurface.SetSearchMatches(matchIds, graphQuery.Length > 0);

        int edges = graph.Edges.Count(edge =>
            visible.Contains(edge.SourceId) && visible.Contains(edge.TargetId) &&
            (graphScope != GraphScope.Direct || graphCenter is not Guid center ||
             edge.SourceId == center || edge.TargetId == center));
        if (graphCountText != null)
        {
            string text = string.Format(CultureInfo.CurrentCulture, T("K.GraphCountSummary"),
                visible.Count, edges, graph.Nodes.Count, graph.Edges.Count);
            if (graphQuery.Length > 0) text += string.Format(CultureInfo.CurrentCulture, T("K.GraphSearchCount"), matches.Count);
            if (graph.Missing.Count > 0) text += " · " + string.Format(CultureInfo.CurrentCulture, T("K.GraphMissing"), graph.Missing.Count);
            graphCountText.Text = text;
        }
        RefreshGraphList(visible);
        RefreshGraphDetails();
        UpdateGraphOverlay(visible, matches);
        UpdateGraphToolbarState();
    }

    private bool MatchedByQuery(GraphNode node) =>
        graphQuery.Length == 0 ||
        node.Title.Contains(graphQuery, StringComparison.CurrentCultureIgnoreCase) ||
        node.TypeName.Contains(graphQuery, StringComparison.CurrentCultureIgnoreCase);

    private HashSet<Guid> VisibleNodeIds()
    {
        var ids = new HashSet<Guid>();
        if (graph == null) return ids;
        bool TypeOk(GraphNode node) => graphTypeFilter == null || node.TypeId == graphTypeFilter.Value;
        if (graphScope == GraphScope.Direct && graphCenter is Guid center && graph.ById.TryGetValue(center, out GraphNode? centreNode))
        {
            if (TypeOk(centreNode)) ids.Add(center);
            foreach (GraphEdge edge in graph.OutgoingOf(center))
                if (graph.ById.TryGetValue(edge.TargetId, out GraphNode? target) && TypeOk(target)) ids.Add(target.CardId);
            foreach (GraphEdge edge in graph.IncomingOf(center))
                if (graph.ById.TryGetValue(edge.SourceId, out GraphNode? source) && TypeOk(source)) ids.Add(source.CardId);
        }
        else
        {
            foreach (GraphNode node in graph.Nodes)
                if (TypeOk(node)) ids.Add(node.CardId);
        }
        return ids;
    }

    private void RefreshGraphList(HashSet<Guid> visible)
    {
        if (graphNodeList == null || graph == null) return;
        graphSyncing = true;
        try
        {
            graphNodeList.Items.Clear();
            IEnumerable<GraphNode> nodes = graph.Nodes
                .Where(node => visible.Contains(node.CardId) && MatchedByQuery(node))
                .OrderBy(node => node.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(node => node.CardId);
            foreach (GraphNode node in nodes)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
                row.Children.Add(new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(2),
                    Background = FrozenBrush(GraphTypeColor(node.TypeId)),
                    BorderBrush = ColorBrush(0xC9CFD6),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                var text = new StackPanel();
                text.Children.Add(new TextBlock
                {
                    Text = node.Title,
                    FontSize = 12.5,
                    Foreground = Ink,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                text.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(node.TypeName) ? T("K.GraphUnknownType") : node.TypeName,
                    FontSize = 10.5,
                    Foreground = Muted
                });
                row.Children.Add(text);
                var item = new ListBoxItem
                {
                    Content = row,
                    Tag = node.CardId,
                    Padding = new Thickness(3, 2, 3, 2),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                AutomationProperties.SetName(item, (string.IsNullOrWhiteSpace(node.TypeName) ? T("K.GraphUnknownType") : node.TypeName) + " · " + node.Title);
                graphNodeList.Items.Add(item);
            }
            if (graphNodeList.Items.Count == 0)
            {
                graphNodeList.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = T("K.GraphListEmpty"), FontSize = 11.5, Foreground = Muted },
                    IsEnabled = false
                });
            }
            SyncGraphListSelection();
        }
        finally
        {
            graphSyncing = false;
        }
    }

    private void SyncGraphListSelection()
    {
        if (graphNodeList == null) return;
        graphSyncing = true;
        try
        {
            graphNodeList.SelectedItem = null;
            if (graphSelected is not Guid id) return;
            foreach (object entry in graphNodeList.Items)
            {
                if (entry is ListBoxItem item && item.Tag is Guid tag && tag == id)
                {
                    graphNodeList.SelectedItem = item;
                    graphNodeList.ScrollIntoView(item);
                    break;
                }
            }
        }
        finally
        {
            graphSyncing = false;
        }
    }

    private void UpdateGraphToolbarState()
    {
        if (graph == null) return;
        if (graphNarrowSummary != null)
        {
            if (graphSelected is Guid picked && graph.ById.TryGetValue(picked, out GraphNode? pickedNode))
                graphNarrowSummary.Text = pickedNode.Title + " · " + pickedNode.TypeName;
            else if (graphSelectedEdge is GraphEdgeKey edgeKey &&
                     graph.Edges.FirstOrDefault(edge => edge.Key == edgeKey) is GraphEdge edge)
                graphNarrowSummary.Text = edge.FieldName + " · " + graph.ById[edge.SourceId].Title + " → " + graph.ById[edge.TargetId].Title;
            else
                graphNarrowSummary.Text = T("K.GraphNoSelection");
        }
        if (graphZoomText != null)
            graphZoomText.Text = Math.Round(graphSurface?.Zoom * 100 ?? graphZoom * 100).ToString("0", CultureInfo.CurrentCulture) + "%";
        if (graphScopeAllButton != null) StyleScope(graphScopeAllButton, graphScope == GraphScope.All);
        if (graphScopeDirectButton != null) StyleScope(graphScopeDirectButton, graphScope == GraphScope.Direct);
        if (graphCenterText != null)
        {
            if (graphScope == GraphScope.Direct && graphCenter is Guid center && graph.ById.TryGetValue(center, out GraphNode? node))
                graphCenterText.Text = string.Format(CultureInfo.CurrentCulture, T("K.GraphCenter"), node.Title);
            else
                graphCenterText.Text = T("K.GraphScopeAll");
        }
        if (graphWarningText != null)
        {
            bool hidden = graphScope == GraphScope.Direct && graphCenter is Guid id &&
                          graphTypeFilter != null && graph.ById.TryGetValue(id, out GraphNode? centre) && centre.TypeId != graphTypeFilter;
            graphWarningText.Text = hidden ? T("K.GraphCenterHidden") : string.Empty;
            graphWarningText.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
        }
        if (graphOpenButton != null)
        {
            bool canOpen = graphSelected != null || graphSelectedEdge != null;
            graphOpenButton.IsEnabled = canOpen;
            graphOpenButton.Opacity = canOpen ? 1 : 0.45;
            GraphNode? openNode = null;
            if (graphSelected is Guid open) graph.ById.TryGetValue(open, out openNode);
            else if (graphSelectedEdge is GraphEdgeKey key && graph.Edges.FirstOrDefault(edge => edge.Key == key) is GraphEdge edge)
                graph.ById.TryGetValue(edge.SourceId, out openNode);
            graphOpenButton.ToolTip = openNode != null
                ? string.Format(CultureInfo.CurrentCulture, T("K.GraphOpenTip"), openNode.Title)
                : T("K.GraphOpen");
        }
    }

    private static void StyleScope(Button button, bool active)
    {
        button.Background = active ? AccentSoft : Brushes.Transparent;
        button.Foreground = active ? AccentText : Muted;
        button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        button.BorderBrush = active ? Accent : Line;
        button.BorderThickness = new Thickness(1);
    }

    private void UpdateGraphOverlay(HashSet<Guid> visible, List<GraphNode> matches)
    {
        if (graphOverlayHost == null || graph == null) return;
        graphOverlayHost.Children.Clear();
        string? message = null;
        string? action = null;
        if (draft.Cards.Count == 0)
        {
            message = T("K.GraphEmpty");
            action = T("K.ViewWiki");
        }
        else if (visible.Count == 0)
        {
            bool hiddenMatches = graphQuery.Length > 0 && matches.Count > 0;
            message = hiddenMatches
                ? string.Format(CultureInfo.CurrentCulture, T("K.GraphHiddenMatches"), matches.Count)
                : T("K.GraphNoMatches");
            action = T("K.GraphClearFilters");
        }
        else if (graphScope == GraphScope.Direct && graphCenter is Guid center &&
                 graphTypeFilter != null && graph.ById.TryGetValue(center, out GraphNode? node) &&
                 node.TypeId != graphTypeFilter && graphQuery.Length == 0)
        {
            message = T("K.GraphCenterHidden");
            action = T("K.GraphClearFilters");
        }
        if (message == null) return;
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
        panel.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 13,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        });
        if (action != null)
        {
            Button button = MakeButton(action, () =>
            {
                if (draft.Cards.Count == 0) ShowWikiView();
                else ClearGraphFilters();
            }, OutlineButtonStyle());
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(button);
        }
        graphOverlayHost.Children.Add(new Border
        {
            Background = ColorBrush(0xF7F8FA),
            Padding = new Thickness(22),
            Child = panel
        });
    }

    private void ClearGraphFilters()
    {
        graphSyncing = true;
        try
        {
            graphQuery = string.Empty;
            graphTypeFilter = null;
            if (graphSearch != null) graphSearch.Text = string.Empty;
            if (graphTypeBox != null) graphTypeBox.SelectedIndex = 0;
        }
        finally
        {
            graphSyncing = false;
        }
        ApplyGraphFilters();
        graphSurface?.Fit();
    }

    private void SetGraphScope(GraphScope scope)
    {
        if (scope == GraphScope.Direct)
        {
            Guid? center = graphSelected ?? graphCenter ?? selectedCard?.Id;
            if (center is not Guid id || graph?.ById.ContainsKey(id) != true)
            {
                UpdateStatus(T("K.GraphDirectNeedNode"));
                return;
            }
            graphCenter = id;
        }
        graphScope = scope;
        ApplyGraphFilters();
        UpdateGraphToolbarState();
        graphSurface?.Fit();
        UpdateStatus(T(scope == GraphScope.Direct ? "K.GraphStatusDirect" : "K.GraphStatusAll"));
    }

    private void ZoomGraph(double factor)
    {
        if (graphSurface == null || graphCanvasContainer == null) return;
        graphSurface.ZoomAt(factor, new Point(graphCanvasContainer.ActualWidth / 2, graphCanvasContainer.ActualHeight / 2));
        UpdateGraphToolbarState();
    }

    private void FitGraph()
    {
        graphSurface?.Fit();
        UpdateGraphToolbarState();
        UpdateStatus(T("K.GraphStatusFit"));
    }

    private void RelayoutGraph()
    {
        graphFitAfterLayout = true;
        EnsureGraphLayout(true);
        graphViewportReady = false;
        RefreshGraphKeepState(fit: true);
        UpdateStatus(T("K.GraphStatusLayout"));
    }

    private void ScheduleGraphViewport(bool focusCenter)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (graphSurface == null || !graphMode) return;
            if (!graphViewportReady)
            {
                graphSurface.Fit();
                if (focusCenter && graphCenter is Guid center && graphScope == GraphScope.Direct)
                    graphSurface.FocusNode(center);
                graphViewportReady = true;
            }
            else
            {
                graphSurface.SetViewport(graphZoom, graphPan);
            }
            graphZoom = graphSurface.Zoom;
            graphPan = graphSurface.Pan;
            UpdateGraphToolbarState();
        }), DispatcherPriority.Loaded);
    }

    private void RefreshGraphKeepState(bool fit = false)
    {
        if (!graphMode) return;
        double offset = graphSideScroll?.VerticalOffset ?? 0;
        graph = RelationGraph.Build(draft);
        CancelGraphLayout();
        EnsureGraphLayout(false);
        contentHost.Children.Clear();
        contentHost.Children.Add(BuildGraphView());
        if (fit) graphViewportReady = false;
        ScheduleGraphViewport(false);
        ApplyChrome();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (graphSideScroll != null) graphSideScroll.ScrollToVerticalOffset(offset);
        }), DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- layout and selection

    private void EnsureGraphLayout(bool reset)
    {
        if (graph == null) return;
        if (reset)
        {
            var pinnedPoints = graphPinned
                .Where(id => graphPositions.ContainsKey(id) && graph.ById.ContainsKey(id))
                .ToDictionary(id => id, id => graphPositions[id]);
            graphPositions.Clear();
            foreach ((Guid id, Point point) in pinnedPoints) graphPositions[id] = point;
        }
        graphPinned.RemoveWhere(id => !graph.ById.ContainsKey(id));
        foreach (Guid stale in graphPositions.Keys.Where(id => !graph.ById.ContainsKey(id)).ToList())
            graphPositions.Remove(stale);
        Dictionary<Guid, Point> grid = ComputeGraphLayout(graph);
        bool missing = false;
        foreach (GraphNode node in graph.Nodes)
        {
            if (graphPositions.ContainsKey(node.CardId)) continue;
            Point candidate = grid.TryGetValue(node.CardId, out Point point) ? point : new Point();
            while (graphPositions.Values.Any(other =>
                       Math.Abs(other.X - candidate.X) < GraphSurface.NodeWidth + 12 &&
                       Math.Abs(other.Y - candidate.Y) < GraphSurface.NodeHeight + 10))
            {
                candidate.Y += GraphSurface.NodeHeight + 24;
            }
            graphPositions[node.CardId] = candidate;
            missing = true;
        }
        // A stable grid is drawn immediately; the force pass refines it in the background only
        // when positions are new or the user asks for a re-layout.
        if ((reset || missing) && graph.Nodes.Count > 0)
        {
            if (graph.Nodes.Count <= 80)
            {
                // Small graphs settle in a few milliseconds; keeping them synchronous avoids a
                // visible jump and keeps positions stable while the user is panning or selecting.
                Dictionary<Guid, Point> result = ForceLayout.Compute(
                    graph.Nodes.Select(node => node.CardId).ToList(),
                    graph.Edges.Select(edge => (edge.SourceId, edge.TargetId)).ToList(),
                    new Dictionary<Guid, Point>(graphPositions),
                    new HashSet<Guid>(graphPinned),
                    CancellationToken.None,
                    maxIterations: 220,
                    timeBudgetMilliseconds: 250);
                foreach ((Guid id, Point point) in result)
                {
                    if (!graphPinned.Contains(id) && graphPositions.ContainsKey(id)) graphPositions[id] = point;
                }
                return;
            }
            if (missing) graphFitAfterLayout = true;
            StartGraphLayout();
        }
    }

    private void StartGraphLayout()
    {
        if (graph == null) return;
        graphLayoutCancel?.Cancel();
        graphLayoutCancel?.Dispose();
        var cancel = new CancellationTokenSource();
        graphLayoutCancel = cancel;
        int version = ++graphLayoutVersion;
        var ids = graph.Nodes.Select(node => node.CardId).ToList();
        var links = graph.Edges.Select(edge => (edge.SourceId, edge.TargetId)).ToList();
        var starts = new Dictionary<Guid, Point>(graphPositions);
        var pinned = new HashSet<Guid>(graphPinned);
        graphLayoutRunning = true;
        Task.Run(() => ForceLayout.Compute(ids, links, starts, pinned, cancel.Token), cancel.Token)
            .ContinueWith(task =>
            {
                if (task.IsCanceled || task.IsFaulted)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (version == graphLayoutVersion) graphLayoutRunning = false;
                    }));
                    return;
                }
                Dictionary<Guid, Point> result = task.Result;
                Dispatcher.BeginInvoke(new Action(() => ApplyGraphLayout(version, result)));
            }, TaskScheduler.Default);
    }

    private void ApplyGraphLayout(int version, Dictionary<Guid, Point> layout)
    {
        if (version != graphLayoutVersion) return;
        graphLayoutRunning = false;
        if (!graphMode || graphSurface == null) return;
        foreach ((Guid id, Point point) in layout)
        {
            if (graphPinned.Contains(id)) continue;
            if (graphPositions.ContainsKey(id)) graphPositions[id] = point;
        }
        graphSurface.ApplyLayout(graphPositions);
        if (graphFitAfterLayout)
        {
            graphFitAfterLayout = false;
            graphViewportReady = false;
            graphSurface.Fit();
            graphZoom = graphSurface.Zoom;
            graphPan = graphSurface.Pan;
            graphViewportReady = true;
        }
        UpdateGraphToolbarState();
    }

    private void CancelGraphLayout()
    {
        graphLayoutVersion++;
        graphLayoutCancel?.Cancel();
        graphLayoutCancel?.Dispose();
        graphLayoutCancel = null;
        graphLayoutRunning = false;
    }

    private Dictionary<Guid, Point> ComputeGraphLayout(RelationGraph model)
    {
        var result = new Dictionary<Guid, Point>();
        var order = draft.Types.Select(type => type.Id).ToList();
        double top = 0;
        foreach (IGrouping<int, GraphNode> group in model.Nodes
                     .GroupBy(node => order.Contains(node.TypeId) ? order.IndexOf(node.TypeId) : int.MaxValue)
                     .OrderBy(group => group.Key))
        {
            List<GraphNode> nodes = group.ToList();
            int columns = nodes.Count <= 2
                ? Math.Max(1, nodes.Count)
                : Math.Max(2, (int)Math.Ceiling(Math.Sqrt(nodes.Count) * 0.85));
            for (int index = 0; index < nodes.Count; index++)
            {
                int column = index % columns;
                int row = index / columns;
                result[nodes[index].CardId] = new Point(
                    column * (GraphSurface.NodeWidth + 42),
                    top + row * (GraphSurface.NodeHeight + 34));
            }
            int rows = (nodes.Count + columns - 1) / columns;
            top += rows * (GraphSurface.NodeHeight + 34) + 30;
        }
        return result;
    }

    private void SelectGraphNode(Guid? id, bool center)
    {
        graphSelected = id;
        graphSelectedEdge = null;
        graphSurface?.SetSelection(id, null);
        if (center && id is Guid node) graphSurface?.FocusNode(node);
        SyncGraphListSelection();
        RefreshGraphDetails();
        UpdateGraphToolbarState();
    }

    private void SelectGraphEdge(GraphEdgeKey key)
    {
        graphSelectedEdge = key;
        graphSelected = null;
        graphSurface?.SetSelection(null, key);
        SyncGraphListSelection();
        RefreshGraphDetails();
        UpdateGraphToolbarState();
    }

    private void RefreshGraphDetails()
    {
        if (graphDetails == null || graph == null) return;
        graphDetails.Children.Clear();
        if (graphSelectedEdge is GraphEdgeKey edgeKey &&
            graph.Edges.FirstOrDefault(edge => edge.Key == edgeKey) is { } edge)
        {
            BuildEdgeDetails(edge);
            return;
        }
        if (graphSelected is Guid id && graph.ById.TryGetValue(id, out GraphNode? node))
        {
            BuildNodeDetails(node);
            return;
        }
        graphDetails.Children.Add(new TextBlock
        {
            Text = T("K.GraphNoSelection"),
            FontSize = 12.5,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19
        });
    }

    private void BuildNodeDetails(GraphNode node)
    {
        if (graphDetails == null || graph == null) return;
        graphDetails.Children.Add(GraphCaption(T("K.GraphDetailsHeading")));
        graphDetails.Children.Add(new TextBlock
        {
            Text = node.Title,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap
        });
        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        typeRow.Children.Add(new Border
        {
            Background = FrozenBrush(GraphTypeColor(node.TypeId)),
            BorderBrush = ColorBrush(0xC9CFD6),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(node.TypeName) ? T("K.GraphUnknownType") : node.TypeName,
                FontSize = 11,
                Foreground = Ink
            }
        });
        graphDetails.Children.Add(typeRow);
        graphDetails.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(node.Notes) ? T("K.NoNotes") : Preview(node.Notes, 190),
            FontSize = 12.5,
            Foreground = string.IsNullOrWhiteSpace(node.Notes) ? Muted : Ink,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Margin = new Thickness(0, 9, 0, 0)
        });
        graphDetails.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.CurrentCulture, T("K.GraphCounts"), node.Outgoing, node.Incoming),
            FontSize = 11.5,
            Foreground = Muted,
            Margin = new Thickness(0, 8, 0, 0)
        });
        bool pinned = graphPinned.Contains(node.CardId);
        graphDetails.Children.Add(new TextBlock
        {
            Text = T(pinned ? "K.GraphPinned" : "K.GraphPinHint"),
            FontSize = 11,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        if (pinned)
        {
            graphDetails.Children.Add(GraphRow(T("K.GraphUnpin"), () =>
            {
                graphPinned.Remove(node.CardId);
                RefreshGraphDetails();
                UpdateStatus(T("K.GraphPinHint"));
            }, enabled: true));
        }

        AddGraphRelationSection(T("K.GraphOutgoing"), graph.OutgoingOf(node.CardId), outgoingOf: node, T("K.NoOutgoing"));
        AddGraphRelationSection(T("K.GraphIncoming"), graph.IncomingOf(node.CardId), outgoingOf: null, T("K.NoIncoming"));

        var missing = graph.Missing.Where(item => item.SourceId == node.CardId).ToList();
        if (missing.Count > 0)
        {
            graphDetails.Children.Add(GraphSectionTitle(T("K.GraphMissingSection")));
            foreach (GraphMissingReference item in missing)
            {
                graphDetails.Children.Add(GraphRow(
                    item.FieldName + " → " + T("K.GraphMissingTarget"), null, enabled: false));
            }
        }
    }

    private void AddGraphRelationSection(string title, IReadOnlyList<GraphEdge> edges, GraphNode? outgoingOf, string emptyText)
    {
        if (graphDetails == null || graph == null) return;
        graphDetails.Children.Add(GraphSectionTitle(title));
        if (edges.Count == 0)
        {
            graphDetails.Children.Add(GraphRow(emptyText, null, enabled: false));
            return;
        }
        foreach (GraphEdge edge in edges)
        {
            Guid otherId = outgoingOf != null ? edge.TargetId : edge.SourceId;
            if (!graph.ById.TryGetValue(otherId, out GraphNode? other)) continue;
            string label = outgoingOf != null
                ? edge.FieldName + " → " + other.Title
                : other.Title + " · " + edge.FieldName;
            graphDetails.Children.Add(GraphRow(label, () => SelectGraphNode(otherId, center: true), enabled: true));
        }
    }

    private void BuildEdgeDetails(GraphEdge edge)
    {
        if (graphDetails == null || graph == null) return;
        graph.ById.TryGetValue(edge.SourceId, out GraphNode? source);
        graph.ById.TryGetValue(edge.TargetId, out GraphNode? target);
        IReadOnlyList<GraphEdge> pair = graph.Between(edge.SourceId, edge.TargetId);
        graphDetails.Children.Add(GraphCaption(T("K.GraphEdgeHeading")));
        graphDetails.Children.Add(new TextBlock
        {
            Text = edge.FieldName,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap
        });
        graphDetails.Children.Add(new TextBlock
        {
            Text = (source?.Title ?? T("K.GraphMissingTarget")) + "  →  " + (target?.Title ?? T("K.GraphMissingTarget")),
            FontSize = 13,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
        if (pair.Count > 1)
        {
            graphDetails.Children.Add(new TextBlock
            {
                Text = string.Format(CultureInfo.CurrentCulture, T("K.GraphPairCount"), pair.Count),
                FontSize = 11.5,
                Foreground = Muted,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
        }
        graphDetails.Children.Add(GraphSectionTitle(T("K.GraphPairHeading")));
        foreach (GraphEdge item in pair)
        {
            graph.ById.TryGetValue(item.SourceId, out GraphNode? from);
            graph.ById.TryGetValue(item.TargetId, out GraphNode? to);
            graphDetails.Children.Add(GraphRow(
                (from?.Title ?? "?") + " —" + item.FieldName + "→ " + (to?.Title ?? "?"), null, enabled: false));
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        if (source != null)
        {
            Button openSource = MakeButton(T("K.GraphOpenSource"), () => OpenGraphNode(source.CardId), OutlineButtonStyle());
            openSource.Padding = new Thickness(8, 4, 8, 4);
            openSource.Margin = new Thickness(0, 0, 6, 0);
            buttons.Children.Add(openSource);
        }
        if (target != null)
        {
            Button openTarget = MakeButton(T("K.GraphOpenTarget"), () => OpenGraphNode(target.CardId), OutlineButtonStyle());
            openTarget.Padding = new Thickness(8, 4, 8, 4);
            buttons.Children.Add(openTarget);
        }
        graphDetails.Children.Add(buttons);
    }

    private static TextBlock GraphCaption(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Muted,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private static TextBlock GraphSectionTitle(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = Muted,
        Margin = new Thickness(0, 14, 0, 3)
    };

    private static Button GraphRow(string text, Action? action, bool enabled)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 12,
            Foreground = enabled ? Ink : Muted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17
        };
        var button = new Button
        {
            Content = label,
            Style = FlatButtonStyle(),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(4, 4, 4, 4),
            IsEnabled = enabled,
            Cursor = enabled ? Cursors.Hand : Cursors.Arrow
        };
        AutomationProperties.SetName(button, text);
        if (action != null) button.Click += (_, _) => action();
        return button;
    }

    private void OpenGraphNode(Guid cardId)
    {
        KbCard? card = draft.FindCard(cardId);
        if (card == null)
        {
            UpdateStatus(T("K.GraphCardMissing"));
            return;
        }
        if (graphSurface != null) graphSurface.CancelDrag();
        graphMode = false;
        ShowBrowseChrome();
        if (selectedCard?.Id == card.Id)
        {
            selectedType = draft.FindType(card.TypeId);
            RenderCurrentView();
            RefreshTree();
            ApplyChrome();
        }
        else
        {
            NavigateToCard(card);
        }
        UpdateStatus(T("K.OpenCardStatus"));
    }

    private void UpdateGraphZoomText()
    {
        if (graphZoomText == null || graphSurface == null) return;
        graphZoomText.Text = Math.Round(graphSurface.Zoom * 100).ToString("0", CultureInfo.CurrentCulture) + "%";
    }

    private static Color GraphTypeColor(Guid typeId)
    {
        byte[] bytes = typeId.ToByteArray();
        int hash = 17;
        foreach (byte value in bytes) hash = unchecked(hash * 31 + value);
        int index = (hash & 0x7FFFFFFF) % TypePalette.Length;
        int rgb = TypePalette[index];
        return Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
    }

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private sealed record GraphTypeChoice(Guid? TypeId, string Label)
    {
        public override string ToString() => Label;
    }
}
