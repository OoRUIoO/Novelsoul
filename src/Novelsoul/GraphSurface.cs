using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// Graph viewport. Nodes are real focusable Buttons in a Canvas; edges are Geometry drawn by this
/// element. One RenderTransform on the Canvas provides the shared zoom/pan for nodes and edges.
/// </summary>
public sealed class GraphSurface : Canvas
{
    public const double NodeRadius = 17;
    public const double NodeSize = NodeRadius * 2;
    public const double NodeWidth = NodeSize;
    public const double NodeHeight = NodeSize;
    public const double MinZoom = 0.25;
    public const double MaxZoom = 2.0;
    private const double FitPadding = 40;
    private const double LabelWidth = 152;
    private const double LabelGap = 3;
    private const double LabelHeight = 17;
    private const int LabelAllLimit = 24;

    private static readonly Brush Paper = Frozen(0xF7, 0xF8, 0xFA);
    public static Brush PaperBrush => Paper;
    private static readonly Brush EdgeBrush = Frozen(0x98, 0xA2, 0xAC);
    private static readonly Brush LabelBrush = Frozen(0x55, 0x5F, 0x69);
    private static readonly Brush LabelPaper = Frozen(0xF7, 0xF8, 0xFA);
    private static readonly Brush AccentBrush = Frozen(0x31, 0x5A, 0x42);
    private static readonly Pen EdgePen = FrozenPen(0x98, 0xA2, 0xAC, 1.1);
    private static readonly Pen HotPen = FrozenPen(0x31, 0x5A, 0x42, 1.1);
    private static readonly Pen SelectedPen = FrozenPen(0x28, 0x55, 0x3D, 1.1);
    private static readonly Pen HitPen = FrozenPen(0x00, 0x00, 0x00, 12.0);
    private static readonly Brush PinBadgeBrush = Frozen(0x28, 0x55, 0x3D);
    private static readonly Brush PinBadgeBorder = Frozen(0xFF, 0xFF, 0xFF);
    private static readonly Dictionary<(RelationCategory, RelationStrength, int), Pen> EdgePens = new();

    private readonly Dictionary<Guid, Button> buttons = new();
    private readonly Dictionary<Guid, TextBlock> labels = new();
    private readonly Dictionary<Guid, Border> pinBadges = new();
    private readonly Dictionary<Guid, GraphNode> nodeById = new();
    private readonly Dictionary<Guid, Point> positions = new();
    private readonly Dictionary<Guid, Brush> fills = new();
    private readonly Dictionary<Guid, Brush> borderBrushes = new();
    private readonly Dictionary<GraphEdgeKey, double> offsets = new();
    private readonly HashSet<Guid> visible = new();
    private readonly HashSet<Guid> pinnedNodes = new();
    private readonly HashSet<Guid> matches = new();
    private List<GraphEdge> edges = new();
    private List<GraphNode> nodes = new();
    private HashSet<Guid> searchOn = new();
    private bool searchActive;
    private Guid? selectedNode;
    private GraphEdgeKey? selectedEdge;
    private double zoom = 1;
    private bool fitPending;
    private bool autoFit = true;
    private Vector pan;
    private bool panning;
    private Point panStart;
    private Vector panOrigin;
    private bool panMoved;
    private Guid? dragNode;
    private Point dragStart;
    private Point dragOrigin;
    private bool dragMoved;
    private double dpi = 1;

    public GraphSurface()
    {
        Background = Paper;
        Focusable = true;
        SnapsToDevicePixels = true;
        ClipToBounds = false;
        UseLayoutRounding = true;
        AutomationProperties.SetName(this, "资料关系图");
    }

    public Guid? SelectedNode => selectedNode;
    public GraphEdgeKey? SelectedEdge => selectedEdge;
    public double Zoom => zoom;
    public Vector Pan => pan;
    public Point PositionOf(Guid id) => positions.TryGetValue(id, out Point point) ? point : new Point();
    public Rect NodeRect(Guid id) => new(PositionOf(id), new Size(NodeWidth, NodeHeight));
    public IReadOnlyList<Button> NodeButtons => buttons.Values.ToList();
    public IReadOnlyCollection<Guid> VisibleNodes => visible.ToList();
    public IReadOnlyList<GraphEdge> VisibleEdges =>
        edges.Where(edge => EdgeShown(edge.Key) && (EdgeFilter == null || EdgeFilter(edge))).ToList();
    public Button? NodeButton(Guid id) => buttons.TryGetValue(id, out Button? button) ? button : null;
    public Func<GraphEdge, bool>? EdgeFilter { get; set; }
    public bool StretchToViewport { get; set; }
    internal IReadOnlyDictionary<Guid, Point> CurrentPositions => positions;
    internal IReadOnlyDictionary<GraphEdgeKey, double> EdgeOffsets => offsets;

    public event Action<Guid>? NodeSelected;
    public event Action<Guid>? NodeActivated;
    public event Action<GraphEdgeKey>? EdgeSelected;
    public event Action<GraphEdgeKey>? EdgeActivated;
    public event Action<GraphEdgeKey>? EdgeDeleteRequested;
    public event Action? BlankSelected;
    public event Action? ViewChanged;
    public event Action<Guid, Point>? NodeMoved;

    public void Configure(
        IReadOnlyList<GraphNode> graphNodes,
        IReadOnlyList<GraphEdge> graphEdges,
        IReadOnlyDictionary<Guid, Point> layout,
        Func<Guid, Color> typeColor) =>
        Configure(graphNodes, graphEdges, layout, node => typeColor(node.TypeId), null);

    public void Configure(
        IReadOnlyList<GraphNode> graphNodes,
        IReadOnlyList<GraphEdge> graphEdges,
        IReadOnlyDictionary<Guid, Point> layout,
        Func<GraphNode, Color> nodeColor,
        IReadOnlySet<Guid>? pinnedIds = null)
    {
        Children.Clear();
        buttons.Clear();
        labels.Clear();
        pinBadges.Clear();
        nodeById.Clear();
        positions.Clear();
        offsets.Clear();
        fills.Clear();
        borderBrushes.Clear();
        pinnedNodes.Clear();
        if (pinnedIds != null) pinnedNodes.UnionWith(pinnedIds);
        nodes = graphNodes.ToList();
        edges = graphEdges.ToList();

        // Pair offsets: several fields between the same pair of cards become parallel curves.
        foreach (IGrouping<(Guid, Guid), GraphEdge> group in edges.GroupBy(edge => Order(edge)))
        {
            List<GraphEdge> ordered = group
                .OrderBy(edge => edge.SourceId).ThenBy(edge => edge.FieldId).ThenBy(edge => edge.TargetId)
                .ToList();
            for (int index = 0; index < ordered.Count; index++)
            {
                offsets[ordered[index].Key] = (index - (ordered.Count - 1) / 2.0) * 26.0;
            }
        }

        double width = NodeWidth + LabelWidth, height = NodeHeight + LabelGap + LabelHeight;
        foreach (GraphNode node in nodes)
        {
            Point point = layout.TryGetValue(node.CardId, out Point stored) ? stored : new Point(0, 0);
            positions[node.CardId] = point;
            nodeById[node.CardId] = node;
            width = Math.Max(width, point.X + NodeWidth / 2 + LabelWidth / 2);
            height = Math.Max(height, point.Y + NodeHeight + LabelGap + LabelHeight);
            TextBlock label = BuildLabel(node);
            SetLeft(label, point.X + NodeWidth / 2 - LabelWidth / 2);
            SetTop(label, point.Y + NodeHeight + LabelGap);
            Children.Add(label);
            labels[node.CardId] = label;
            Button button = BuildNode(node, nodeColor);
            SetLeft(button, point.X);
            SetTop(button, point.Y);
            Children.Add(button);
            buttons[node.CardId] = button;
            fills[node.CardId] = button.Background;
            borderBrushes[node.CardId] = button.BorderBrush;

            var pinBadge = BuildPinBadge();
            SetLeft(pinBadge, point.X + NodeWidth - 9);
            SetTop(pinBadge, point.Y - 1);
            Children.Add(pinBadge);
            pinBadges[node.CardId] = pinBadge;
        }
        if (!StretchToViewport)
        {
            Width = width + 80;
            Height = height + 80;
        }
        ApplyViewport();
        ApplyNodeLook();
        InvalidateVisual();
    }

    public void SetPinned(IReadOnlySet<Guid> ids)
    {
        pinnedNodes.Clear();
        pinnedNodes.UnionWith(ids);
        ApplyNodeLook();
    }

    public void SetVisible(IReadOnlyCollection<Guid> ids)
    {
        visible.Clear();
        foreach (Guid id in ids) visible.Add(id);
        foreach ((Guid id, Button button) in buttons)
        {
            button.Visibility = visible.Contains(id) ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach ((Guid id, TextBlock label) in labels)
        {
            if (!visible.Contains(id)) label.Visibility = Visibility.Collapsed;
        }
        foreach ((Guid id, Border badge) in pinBadges)
        {
            if (!visible.Contains(id)) badge.Visibility = Visibility.Collapsed;
        }
        if (selectedNode is Guid selected && !visible.Contains(selected)) selectedNode = null;
        if (selectedEdge is GraphEdgeKey key && !EdgeShown(key)) selectedEdge = null;
        ApplyNodeLook();
        InvalidateVisual();
    }

    public void SetSearchMatches(IReadOnlyCollection<Guid> ids, bool active)
    {
        searchActive = active;
        searchOn = ids.ToHashSet();
        ApplyNodeLook();
    }

    public void SetSelection(Guid? node, GraphEdgeKey? edge)
    {
        selectedNode = node;
        selectedEdge = edge;
        ApplyNodeLook();
        InvalidateVisual();
    }

    public void MoveNode(Guid id, Point point)
    {
        if (!buttons.TryGetValue(id, out Button? button)) return;
        positions[id] = point;
        SetLeft(button, point.X);
        SetTop(button, point.Y);
        if (labels.TryGetValue(id, out TextBlock? label))
        {
            SetLeft(label, point.X + NodeWidth / 2 - LabelWidth / 2);
            SetTop(label, point.Y + NodeHeight + LabelGap);
        }
        if (pinBadges.TryGetValue(id, out Border? badge))
        {
            SetLeft(badge, point.X + NodeWidth - 9);
            SetTop(badge, point.Y - 1);
        }
        InvalidateVisual();
    }

    /// <summary>Applies a fresh layout without rebuilding nodes, so selection and viewport survive.</summary>
    public void ApplyLayout(IReadOnlyDictionary<Guid, Point> layout)
    {
        foreach ((Guid id, Point point) in layout)
        {
            if (buttons.ContainsKey(id)) MoveNode(id, point);
        }
        double width = NodeWidth + LabelWidth, height = NodeHeight + LabelGap + LabelHeight;
        foreach (Point point in positions.Values)
        {
            width = Math.Max(width, point.X + NodeWidth / 2 + LabelWidth / 2);
            height = Math.Max(height, point.Y + NodeHeight + LabelGap + LabelHeight);
        }
        if (!StretchToViewport)
        {
            Width = width + 80;
            Height = height + 80;
        }
    }

    public void SetViewport(double value, Vector origin)
    {
        autoFit = false;
        fitPending = false;
        zoom = Math.Clamp(value, 0.05, MaxZoom);
        pan = origin;
        ApplyViewport();
    }

    public Vector OffsetFor(GraphEdgeKey key) => new(0, offsets.TryGetValue(key, out double value) ? value : 0);

    /// <summary>Zoom about a point in the parent (viewport) coordinate space.</summary>
    public void ZoomAt(double factor, Point anchor)
    {
        autoFit = false;
        double floor = Math.Min(MinZoom, zoom);
        double next = Math.Clamp(zoom * factor, floor, MaxZoom);
        if (Math.Abs(next - zoom) < 0.0001) return;
        Point scene = new((anchor.X - pan.X) / zoom, (anchor.Y - pan.Y) / zoom);
        zoom = next;
        pan = new Vector(anchor.X - scene.X * zoom, anchor.Y - scene.Y * zoom);
        ClampPan();
        ApplyViewport();
        ViewChanged?.Invoke();
    }

    public void Fit()
    {
        var view = Viewport();
        if (view.Width < 60 || view.Height < 60)
        {
            // The surface has not been arranged yet: retry once a real viewport exists, otherwise
            // the fit would be computed against a tiny fallback box (the graph ends up in a corner).
            fitPending = true;
            return;
        }

        if (visible.Count == 0)
        {
            zoom = 1;
            pan = new Vector();
            ApplyViewport();
            ViewChanged?.Invoke();
            return;
        }
        double labelMargin = Math.Max(0, (LabelWidth - NodeWidth) * 0.35);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (Guid id in visible)
        {
            if (!positions.TryGetValue(id, out Point point)) continue;
            minX = Math.Min(minX, point.X - labelMargin);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X + NodeWidth + labelMargin);
            maxY = Math.Max(maxY, point.Y + NodeHeight + LabelGap + LabelHeight);
        }
        if (minX > maxX)
        {
            fitPending = true;
            return;
        }

        double scaleX = (view.Width - FitPadding * 2) / Math.Max(1, maxX - minX);
        double scaleY = (view.Height - FitPadding * 2) / Math.Max(1, maxY - minY);
        zoom = Math.Clamp(Math.Min(scaleX, scaleY), MinZoom, 1.4);
        pan = new Vector(
            (view.Width - (maxX - minX) * zoom) / 2 - minX * zoom,
            (view.Height - (maxY - minY) * zoom) / 2 - minY * zoom);
        ClampPan();
        fitPending = false;
        autoFit = true;
        ApplyViewport();
        ViewChanged?.Invoke();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.NewSize.Width < 60 || sizeInfo.NewSize.Height < 60) return;
        if (fitPending || autoFit)
        {
            Fit();
        }
    }

    public void OnHostSizeChanged()
    {
        Size view = Viewport();
        if (view.Width < 60 || view.Height < 60) return;
        if (fitPending || autoFit) Fit();
    }

    public void FocusNode(Guid id)
    {
        if (!positions.TryGetValue(id, out Point point)) return;
        var view = Viewport();
        if (view.Width <= 0 || view.Height <= 0) return;
        pan = new Vector(
            view.Width / 2 - (point.X + NodeWidth / 2) * zoom,
            view.Height / 2 - (point.Y + NodeHeight / 2) * zoom);
        ClampPan();
        ApplyViewport();
        ViewChanged?.Invoke();
    }

    public void CancelDrag()
    {
        if (dragNode is Guid id && buttons.TryGetValue(id, out Button? button) && button.IsMouseCaptured)
        {
            button.ReleaseMouseCapture();
        }
        dragNode = null;
        if (panning)
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            panning = false;
        }
    }

    public GraphEdgeKey? EdgeAt(Point point)
    {
        foreach (GraphEdge edge in edges)
        {
            if (!EdgeShown(edge.Key)) continue;
            if (EdgeFilter != null && !EdgeFilter(edge)) continue;
            Geometry geometry = EdgeGeometry(edge, out _);
            if (geometry.StrokeContains(HitPen, point)) return edge.Key;
        }
        return null;
    }

    private bool EdgeShown(GraphEdgeKey key) =>
        visible.Contains(key.SourceId) && visible.Contains(key.TargetId);

    /// <summary>
    /// Nearest visible node in scene units. The pick radius grows on screen when zoomed out, so a
    /// graph with hundreds of small circles can still be selected by clicking near a node.
    /// </summary>
    private Guid? NodeAt(Point point)
    {
        Guid? best = null;
        double bestDistance = double.MaxValue;
        double pick = Math.Max(NodeRadius + 4, 9 / Math.Max(0.08, zoom));
        foreach (Guid id in visible)
        {
            if (!positions.TryGetValue(id, out Point node)) continue;
            Vector delta = point - new Point(node.X + NodeRadius, node.Y + NodeRadius);
            double distance = delta.Length;
            if (distance > pick || distance >= bestDistance) continue;
            best = id;
            bestDistance = distance;
        }
        return best;
    }

    private Button BuildNode(GraphNode node, Func<GraphNode, Color> nodeColor)
    {
        Color color = nodeColor(node);
        Brush border = Frozen(
            (byte)Math.Max(0, color.R - 46), (byte)Math.Max(0, color.G - 46), (byte)Math.Max(0, color.B - 46));
        var button = new Button
        {
            Width = NodeWidth,
            Height = NodeHeight,
            Background = Frozen(color.R, color.G, color.B),
            BorderBrush = border,
            BorderThickness = new Thickness(1.4),
            Content = null,
            Cursor = Cursors.Arrow,
            Focusable = true,
            SnapsToDevicePixels = true
        };
        button.Template = NodeTemplate();
        button.FocusVisualStyle = FocusStyle();
        string typeName = string.IsNullOrWhiteSpace(node.TypeName) ? "?" : node.TypeName;
        string subLabel = !string.IsNullOrWhiteSpace(node.Faction) ? node.Faction : typeName;
        AutomationProperties.SetName(button, subLabel + " · " + node.Title);
        AutomationProperties.SetHelpText(button, node.Notes.Length > 120 ? node.Notes[..120] : node.Notes);
        string tip = node.Title + Environment.NewLine + subLabel;
        if (node.Tags.Count > 0) tip += Environment.NewLine + string.Join(" ", node.Tags.Select(tag => "#" + tag));
        button.ToolTip = tip;
        button.Tag = node.CardId;
        button.PreviewMouseLeftButtonDown += (_, e) => OnNodePressed(node.CardId, button, e);
        button.PreviewMouseMove += (_, e) => OnNodeMoving(node.CardId, button, e);
        button.PreviewMouseLeftButtonUp += (_, e) => OnNodeReleased(node.CardId, e);
        button.LostMouseCapture += (_, _) =>
        {
            if (dragNode == node.CardId) dragNode = null;
        };
        button.GotKeyboardFocus += (_, _) =>
        {
            if (visible.Contains(node.CardId)) NodeSelected?.Invoke(node.CardId);
        };
        // ButtonBase consumes Enter and Space in its class handler, so listen on the preview
        // (tunnelling) side; otherwise keyboard activation of a node would never reach us.
        button.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                NodeActivated?.Invoke(node.CardId);
                e.Handled = true;
            }
        };
        return button;
    }

    /// <summary>
    /// Labels are real TextBlocks in the visual tree (so they are searchable and automation-friendly)
    /// but never hit-test, keeping the whole circle clickable and letting dense graphs stay hittable.
    /// </summary>
    private static TextBlock BuildLabel(GraphNode node) => new()
    {
        Text = string.IsNullOrWhiteSpace(node.Title) ? "—" : node.Title,
        Width = LabelWidth,
        FontSize = 11,
        FontFamily = new FontFamily("Microsoft YaHei UI"),
        Foreground = LabelBrush,
        Background = Frozen(250, 248, 242, 210),
        Padding = new Thickness(2, 0, 2, 0),
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };

    private void OnNodePressed(Guid id, Button button, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            dragNode = null;
            NodeActivated?.Invoke(id);
            e.Handled = true;
            return;
        }
        dragNode = id;
        dragStart = e.GetPosition(this.Parent as IInputElement ?? this);
        dragOrigin = PositionOf(id);
        dragMoved = false;
        button.CaptureMouse();
        SetSelection(id, null);
        NodeSelected?.Invoke(id);
        e.Handled = true;
    }

    private void OnNodeMoving(Guid id, Button button, MouseEventArgs e)
    {
        if (dragNode != id || e.LeftButton != MouseButtonState.Pressed) return;
        Point now = e.GetPosition(this.Parent as IInputElement ?? this);
        Vector delta = now - dragStart;
        if (!dragMoved && delta.Length > 2) dragMoved = true;
        if (!dragMoved) return;
        Point moved = new(dragOrigin.X + delta.X / zoom, dragOrigin.Y + delta.Y / zoom);
        MoveNode(id, moved);
        NodeMoved?.Invoke(id, moved);
        e.Handled = true;
    }

    private void OnNodeReleased(Guid id, MouseButtonEventArgs e)
    {
        if (dragNode != id) return;
        dragNode = null;
        if (buttons.TryGetValue(id, out Button? button) && button.IsMouseCaptured) button.ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || dragNode != null) return;
        Point point = e.GetPosition(this);
        if (NodeAt(point) is Guid node)
        {
            SetSelection(node, null);
            NodeSelected?.Invoke(node);
            e.Handled = true;
            return;
        }
        GraphEdgeKey? hit = EdgeAt(point);
        if (hit is GraphEdgeKey key)
        {
            SetSelection(null, key);
            Focus();
            EdgeSelected?.Invoke(key);
            if (e.ClickCount >= 2) EdgeActivated?.Invoke(key);
            e.Handled = true;
            return;
        }
        panning = true;
        panStart = e.GetPosition(this.Parent as IInputElement ?? this);
        panOrigin = pan;
        panMoved = false;
        CaptureMouse();
        Focus();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!panning || e.LeftButton != MouseButtonState.Pressed) return;
        Point now = e.GetPosition(this.Parent as IInputElement ?? this);
        Vector delta = now - panStart;
        if (!panMoved && delta.Length > 2) panMoved = true;
        if (!panMoved) return;
        pan = panOrigin + delta;
        ClampPan();
        ApplyViewport();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!panning) return;
        panning = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!panMoved) BlankSelected?.Invoke();
        else ViewChanged?.Invoke();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (panning)
        {
            panning = false;
            ViewChanged?.Invoke();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double factor = e.Delta > 0 ? 1.12 : 1 / 1.12;
        ZoomAt(factor, e.GetPosition(this.Parent as IInputElement ?? this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (selectedEdge is GraphEdgeKey key)
        {
            if (e.Key == Key.Delete)
            {
                EdgeDeleteRequested?.Invoke(key);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                EdgeActivated?.Invoke(key);
                e.Handled = true;
            }
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ordered = new List<GraphEdge>();
        foreach (GraphEdge edge in edges)
        {
            if (!EdgeShown(edge.Key)) continue;
            if (EdgeFilter != null && !EdgeFilter(edge)) continue;
            ordered.Add(edge);
        }
        if (selectedEdge is GraphEdgeKey picked)
        {
            ordered.Sort((left, right) => (left.Key == picked ? 0 : 1).CompareTo(right.Key == picked ? 0 : 1));
        }
        var labelRects = new List<Rect>();
        foreach (GraphEdge edge in ordered)
        {
            Geometry geometry = EdgeGeometry(edge, out Point label);
            int state = selectedEdge == edge.Key ? 2
                : selectedNode is Guid selected && (edge.SourceId == selected || edge.TargetId == selected) ? 1
                : 0;
            Pen pen = PenForEdge(edge, state);
            drawingContext.DrawGeometry(null, pen, geometry);
            DrawArrow(drawingContext, edge, geometry, pen);
            if (LabelWanted(edge))
            {
                DrawLabel(drawingContext, edge.FieldName, label, labelRects);
            }
        }
    }

    internal static Pen PenForEdge(GraphEdge edge, int state)
    {
        var key = (edge.Category, edge.Strength, state);
        if (EdgePens.TryGetValue(key, out Pen? cached)) return cached;

        (byte R, byte G, byte B) rgb = CharacterModel.CategoryRgb(edge.Category);
        Color color = Color.FromRgb(rgb.R, rgb.G, rgb.B);
        if (state == 2)
        {
            color = Color.FromRgb(
                (byte)Math.Max(0, color.R - 34),
                (byte)Math.Max(0, color.G - 34),
                (byte)Math.Max(0, color.B - 34));
        }
        else if (state == 0 && edge.Category == RelationCategory.Neutral)
        {
            color = Color.FromRgb(0x98, 0xA2, 0xAC);
        }

        double thickness = edge.Strength switch
        {
            RelationStrength.Light => 1.15,
            RelationStrength.Deep => 2.8,
            _ => 1.65
        };
        if (state == 2) thickness += 0.9;
        else if (state == 1) thickness += 0.45;

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, thickness);
        if (edge.Strength == RelationStrength.Light)
            pen.DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0);
        pen.Freeze();
        EdgePens[key] = pen;
        return pen;
    }

    private bool LabelWanted(GraphEdge edge)
    {
        // Labels are shown for the selected edge or for the selected node's incident edges; the
        // all-edges state would stack several field names on the same short curve.
        if (selectedEdge == edge.Key) return true;
        if (selectedNode is Guid selected && (edge.SourceId == selected || edge.TargetId == selected)) return true;
        // Small graphs label every edge: a reader opening the map should not have to click a node to
        // learn what each arrow means. Dense graphs keep the incident-only rule to avoid a stack of
        // overlapping field names.
        return !searchActive && edges.Count <= 8;
    }

    private void DrawLabel(DrawingContext dc, string text, Point center, List<Rect> placed)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var formatted = Text(text, 10.5, LabelBrush);
        double width = formatted.Width + 8;
        double height = formatted.Height + 2;
        // Nudge conflicting labels apart; skip one only when every nearby slot is taken.
        foreach (double shift in new[] { 0, 14, -14, 28, -28, 42, -42 })
        {
            var rect = new Rect(center.X - width / 2, center.Y - height / 2 + shift, width, height);
            if (placed.Any(other => other.IntersectsWith(rect))) continue;
            placed.Add(rect);
            dc.DrawRoundedRectangle(LabelPaper, null, rect, 3, 3);
            dc.DrawText(formatted, new Point(center.X - formatted.Width / 2, rect.Y + 1));
            return;
        }
    }

    private void DrawArrow(DrawingContext dc, GraphEdge edge, Geometry geometry, Pen pen)
    {
        PathGeometry path = PathGeometry.CreateFromGeometry(geometry);
        if (path.Figures.Count == 0 || path.Figures[0].Segments.Count == 0) return;
        PathFigure figure = path.Figures[0];
        PathSegment last = figure.Segments[^1];
        Point end = last switch
        {
            QuadraticBezierSegment quad => quad.Point2,
            BezierSegment bezier => bezier.Point3,
            LineSegment line => line.Point,
            _ => figure.StartPoint
        };
        Point control = last switch
        {
            QuadraticBezierSegment quad => quad.Point1,
            BezierSegment bezier => bezier.Point2,
            _ => figure.StartPoint
        };
        Vector direction = end - control;
        if (direction.Length < 0.01) return;
        direction.Normalize();
        Vector normal = new(-direction.Y, direction.X);
        Point basePoint = end - direction * (7.5 + pen.Thickness * 0.9);
        double half = 3.2 + pen.Thickness * 0.45;
        var arrow = new StreamGeometry();
        using (StreamGeometryContext context = arrow.Open())
        {
            context.BeginFigure(end, true, true);
            context.LineTo(basePoint + normal * half, true, false);
            context.LineTo(basePoint - normal * half, true, false);
        }
        arrow.Freeze();
        dc.DrawGeometry(pen.Brush, null, arrow);
    }

    private Geometry EdgeGeometry(GraphEdge edge, out Point label)
    {
        Point a = PositionOf(edge.SourceId);
        Point b = PositionOf(edge.TargetId);
        Point centerA = new(a.X + NodeRadius, a.Y + NodeRadius);
        Point centerB = new(b.X + NodeRadius, b.Y + NodeRadius);
        var figure = new PathFigure { IsClosed = false, IsFilled = false };

        if (edge.IsSelfLoop)
        {
            double radius = NodeRadius + 2;
            Point start = new(centerA.X + radius * 0.7, centerA.Y - radius * 0.7);
            Point end = new(centerA.X - radius * 0.7, centerA.Y - radius * 0.7);
            Point c1 = new(centerA.X + radius + 30, centerA.Y - radius - 6);
            Point c2 = new(centerA.X - radius - 30, centerA.Y - radius - 6);
            figure.StartPoint = start;
            figure.Segments.Add(new BezierSegment(c1, c2, end, true));
            label = Cubic(start, c1, c2, end, 0.5);
        }
        else
        {
            Vector direction = centerB - centerA;
            if (direction.Length < 0.01) direction = new Vector(1, 0);
            direction.Normalize();
            Point start = centerA + direction * (NodeRadius + 2);
            Point end = centerB - direction * (NodeRadius + 2);
            double offset = offsets.TryGetValue(edge.Key, out double value) ? value : 0;
            // The pair offset is keyed by the unordered pair, so mirror it for the reverse
            // direction and parallel curves stay on their own side instead of collapsing.
            if (edge.SourceId.CompareTo(edge.TargetId) > 0) offset = -offset;
            Vector normal = new(-direction.Y, direction.X);
            Point mid = start + (end - start) * 0.5 + normal * offset * 1.6;
            figure.StartPoint = start;
            figure.Segments.Add(new QuadraticBezierSegment(mid, end, true));
            label = Quad(start, mid, end, 0.5);
        }
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    private static Point Quad(Point a, Point control, Point b, double t)
    {
        double u = 1 - t;
        return new Point(
            u * u * a.X + 2 * u * t * control.X + t * t * b.X,
            u * u * a.Y + 2 * u * t * control.Y + t * t * b.Y);
    }

    private static Point Cubic(Point a, Point c1, Point c2, Point b, double t)
    {
        double u = 1 - t;
        return new Point(
            u * u * u * a.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * b.X,
            u * u * u * a.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * b.Y);
    }

    private void ApplyNodeLook()
    {
        Guid? focus = selectedNode;
        bool dense = nodes.Count > LabelAllLimit;
        foreach ((Guid id, Button button) in buttons)
        {
            bool selected = focus == id;
            bool adjacent = focus is Guid start &&
                (id == start || edges.Any(edge =>
                    (edge.SourceId == start && edge.TargetId == id) ||
                    (edge.TargetId == start && edge.SourceId == id)));
            // Selecting a node highlights it without fading the rest of the graph: only an active
            // search dims non-matching nodes, so a selected node never makes its neighbours look
            // like missing data (and their labels stay readable).
            double opacity = searchActive && !searchOn.Contains(id) ? 0.34 : 1.0;
            button.Opacity = opacity;
            button.BorderThickness = new Thickness(selected ? 3 : searchActive && searchOn.Contains(id) ? 2 : 1.4);
            button.BorderBrush = selected ? AccentBrush : borderBrushes.TryGetValue(id, out Brush? border) ? border : EdgeBrush;
            Panel.SetZIndex(button, selected ? 3 : 0);

            if (pinBadges.TryGetValue(id, out Border? badge))
            {
                badge.Visibility = visible.Contains(id) && pinnedNodes.Contains(id)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                badge.Opacity = opacity;
                Panel.SetZIndex(badge, 4);
            }

            if (!labels.TryGetValue(id, out TextBlock? label)) continue;
            bool show = visible.Contains(id) && (!dense || focus == null || selected || adjacent);
            label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            label.Opacity = opacity;
            label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            label.Foreground = selected ? AccentBrush : LabelBrush;
            if (show && nodeById.TryGetValue(id, out GraphNode? node))
            {
                string text = string.IsNullOrWhiteSpace(node.Title) ? "—" : node.Title;
                if (selected && !string.IsNullOrWhiteSpace(node.TypeName)) text += " · " + node.TypeName;
                label.Text = text;
            }
            Panel.SetZIndex(label, selected ? 2 : 1);
        }
    }

    private void ApplyViewport()
    {
        var group = new TransformGroup();
        group.Children.Add(new ScaleTransform(zoom, zoom));
        group.Children.Add(new TranslateTransform(pan.X, pan.Y));
        RenderTransform = group;
    }

    private Size Viewport()
    {
        if (ActualWidth >= 1 && ActualHeight >= 1)
            return new Size(ActualWidth, ActualHeight);
        if (Parent is FrameworkElement element && element.ActualWidth > 0 && element.ActualHeight > 0)
            return new Size(element.ActualWidth, element.ActualHeight);
        return new Size(1, 1);
    }

    private void ClampPan()
    {
        Size view = Viewport();
        if (view.Width <= 0 || view.Height <= 0) return;
        double labelMargin = Math.Max(0, (LabelWidth - NodeWidth) * 0.35);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (Guid id in visible)
        {
            if (!positions.TryGetValue(id, out Point point)) continue;
            minX = Math.Min(minX, point.X - labelMargin);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X + NodeWidth + labelMargin);
            maxY = Math.Max(maxY, point.Y + NodeHeight + LabelGap + LabelHeight);
        }
        if (minX > maxX) return;
        const double keep = 70;
        double lowX = keep - maxX * zoom;
        double highX = view.Width - keep - minX * zoom;
        double lowY = keep - maxY * zoom;
        double highY = view.Height - keep - minY * zoom;
        pan = new Vector(
            Math.Clamp(pan.X, Math.Min(lowX, highX), Math.Max(lowX, highX)),
            Math.Clamp(pan.Y, Math.Min(lowY, highY), Math.Max(lowY, highY)));
    }

    private FormattedText Text(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), size, brush, dpi);

    private static (Guid, Guid) Order(GraphEdge edge) =>
        string.CompareOrdinal(edge.SourceId.ToString("N"), edge.TargetId.ToString("N")) <= 0
            ? (edge.SourceId, edge.TargetId)
            : (edge.TargetId, edge.SourceId);

    private static Border BuildPinBadge() => new()
    {
        Width = 9,
        Height = 9,
        CornerRadius = new CornerRadius(4.5),
        Background = PinBadgeBrush,
        BorderBrush = PinBadgeBorder,
        BorderThickness = new Thickness(1.2),
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };

    private static ControlTemplate NodeTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(NodeRadius));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private static Style FocusStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BorderBrushProperty, AccentBrush);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.MarginProperty, new Thickness(-4));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(NodeRadius + 4));
        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = border }));
        return style;
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush Frozen(byte r, byte g, byte b, byte a)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(byte r, byte g, byte b, double thickness)
    {
        var pen = new Pen(Frozen(r, g, b), thickness);
        pen.Freeze();
        return pen;
    }
}
