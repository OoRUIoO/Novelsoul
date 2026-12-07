using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

public enum TerrainTool
{
    Brush,
    Eraser,
    Fill,
    Rectangle,
    Line,
    Eyedropper,
    Select
}

public enum MapRightClickAction
{
    Erase,
    Eyedropper
}

/// <summary>
/// Draws the book's map with simple WPF geometry (no image assets) and keeps every position
/// normalised. The same control is used by the small preview and the large editor. Terrain is
/// painted in cells, not controls, so a 256x256 layer stays one visual element.
/// </summary>
public sealed class MapSurface : FrameworkElement
{
    private const double Inset = 22, IconSize = 26, HitRadius = 19;
    public const int ChunkSize = 32;
    public const string MarkerKindDragFormat = "Novelsoul.MapMarkerKind";
    private static readonly Brush Ink = Frozen(0x23, 0x2D, 0x25);
    private static readonly Brush Muted = Frozen(0x58, 0x63, 0x5A);
    private static readonly Brush Accent = Frozen(0x31, 0x5A, 0x42);
    private static readonly Brush Paper = Frozen(0xFF, 0xFD, 0xF8);
    private static readonly Brush Grass = Frozen(0xDD, 0xE8, 0xD8);
    private static readonly Brush Water = Frozen(0xCF, 0xE0, 0xE4);
    private static readonly Brush SubBadgeFill = Frozen(0xD0, 0x8A, 0x3E);
    private static readonly Pen InkPen = FrozenPen(0x23, 0x2D, 0x25, 1.4);
    private static readonly Pen MutedPen = FrozenPen(0x8A, 0x96, 0x8B, 1);
    private static readonly Pen AccentPen = FrozenPen(0x31, 0x5A, 0x42, 2.2);
    private static readonly Pen SubBadgePen = FrozenPen(0xFF, 0xFD, 0xF8, 1.2);
    private static readonly Pen GridPen = FrozenPen(0x7A, 0x84, 0x7B, 0.55);
    private static readonly Pen FocusPen = FrozenDashedPen(0x23, 0x2D, 0x25, 2.0);

    private const double MinZoom = 0.4, MaxZoom = 6.0;

    private MapMarker? dragging;
    private double dragBeforeX, dragBeforeY;
    private Vector dragOffset;
    private bool movedDuringDrag;
    private bool editable;
    private bool terrainMode;
    private bool showGrid;
    private int brushSize = 1;
    private BrushShape brushShape = BrushShape.Square;
    private TerrainStrokeBuilder? stroke;
    private bool strokeActive;
    private bool rightEraseActive;
    private int lastColumn, lastRow;
    private MapAsset? armedAsset;
    private MapAsset? dragAsset;
    private Point hoverPoint;
    private bool hasHover;

    private NovelMap? map;
    private double zoom = 1;
    private Vector pan;
    private bool panning;
    private Point panPointerStart;
    private Vector panStart;
    private bool spaceHeld;
    private bool rectActive;
    private int rectStartColumn, rectStartRow, rectCurrentColumn, rectCurrentRow;
    private bool lineActive;
    private int lineStartColumn, lineStartRow, lineCurrentColumn, lineCurrentRow;
    private DrawingGroup?[]? chunkDrawings;
    private bool[]? chunkDirty;
    private int cachedTerrainWidth, cachedTerrainHeight, chunksX, chunksY;
    private bool terrainCacheDirty = true;
    private int? cachedPaintedCount;
    private MapMarkerKind? dragMarkerKind;

    internal int TotalChunkCount => chunksX * chunksY;
    internal int LastRenderedChunkCount { get; private set; }
    internal int LastRebuiltChunkCount { get; private set; }

    public MapSurface()
    {
        Focusable = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        AllowDrop = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        AutomationProperties.SetName(this, T("M.Mode.TerrainAutomation"));
    }

    public NovelMap? Map
    {
        get => map;
        set
        {
            map = value;
            terrainCacheDirty = true;
            cachedPaintedCount = null;
            InvalidateVisual();
        }
    }
    public Guid? SelectedId { get; set; }
    public TerrainHistory History { get; private set; } = new();

    internal void BindMap(NovelMap? targetMap, TerrainHistory targetHistory)
    {
        CancelGesture();
        map = targetMap;
        History = targetHistory ?? new TerrainHistory();
        FocusCell = null;
        terrainCacheDirty = true;
        cachedPaintedCount = null;
        HistoryChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Current zoom factor. Set through the property or the convenience methods.</summary>
    public double Zoom
    {
        get => zoom;
        set => SetZoom(value);
    }

    public bool IsGestureActive => strokeActive || rectActive || lineActive || dragging != null || panning;

    /// <summary>True while Space is held, so the next left drag pans instead of painting.</summary>
    public bool IsSpacePanning => spaceHeld;

    /// <summary>Raised whenever zoom or pan changes, so the editor can refresh its zoom label.</summary>
    public event Action? ViewChanged;

    public bool Editable
    {
        get => editable;
        set
        {
            editable = value;
            Focusable = value;
            InvalidateVisual();
        }
    }

    /// <summary>When true, pointer and keyboard edit the terrain layer instead of moving markers.</summary>
    public bool TerrainMode
    {
        get => terrainMode;
        set
        {
            if (terrainMode == value) return;
            FinishStroke();
            terrainMode = value;
            Focusable = editable;
            InvalidateVisual();
        }
    }

    private TerrainTool terrainTool = TerrainTool.Brush;

    public TerrainTool TerrainTool
    {
        get => terrainTool;
        set
        {
            if (terrainTool == value) return;
            CancelGesture();
            terrainTool = value;
            InvalidateVisual();
        }
    }

    /// <summary>Definition used by the brush and fill tools. Null means no terrain chosen.</summary>
    public Guid? SelectedTerrainId { get; set; }

    public int BrushSize
    {
        get => brushSize;
        set
        {
            brushSize = value is 3 or 5 or 7 ? value : 1;
            InvalidateVisual();
        }
    }

    public BrushShape BrushShape
    {
        get => brushShape;
        set
        {
            if (brushShape == value) return;
            brushShape = value;
            InvalidateVisual();
        }
    }

    public bool ShowGrid
    {
        get => showGrid;
        set
        {
            showGrid = value;
            InvalidateVisual();
        }
    }

    public MapRightClickAction RightClickAction { get; set; } = MapRightClickAction.Erase;

    /// <summary>Grid cell currently under the mouse pointer in terrain mode.</summary>
    public (int Column, int Row)? HoverCell { get; private set; }

    public event Action<(int Column, int Row)?>? HoverCellChanged;

    /// <summary>Raised when the author samples a terrain cell with the eyedropper.</summary>
    public event Action<Guid?>? TerrainPicked;

    internal void SetSpacePanning(bool active)
    {
        if (!Editable || spaceHeld == active) return;
        spaceHeld = active;
        Cursor = spaceHeld ? Cursors.Hand : (panning ? Cursors.SizeAll : null);
    }

    /// <summary>
    /// Asset chosen with the keyboard. A following click places it; keeping the asset armed makes
    /// repeated placement possible without touching a drag source. Escape clears it.
    /// </summary>
    public MapAsset? ArmedAsset
    {
        get => armedAsset;
        set
        {
            armedAsset = value;
            hasHover = false;
            InvalidateVisual();
        }
    }

    /// <summary>Quarter turns applied to terrain stamps (and remembered for the next one).</summary>
    public int AssetRotation { get; set; }

    /// <summary>Raised once when a place asset is dropped or clicked onto the map.</summary>
    public event Action<MapAsset, double, double, int>? AssetDropped;

    /// <summary>Raised when a built-in marker kind is dragged from the marker palette onto the map.</summary>
    public event Action<MapMarkerKind, double, double>? MarkerKindDropped;

    /// <summary>Focused cell in terrain mode; null until the author clicks or presses an arrow key.</summary>
    public (int Column, int Row)? FocusCell { get; private set; }

    /// <summary>A marker was clicked (or pressed); used by the preview to show its details.</summary>
    public event Action<MapMarker>? MarkerClicked;

    /// <summary>A marker was double-clicked in marker/select mode (drill down into child sub-map).</summary>
    public event Action<MapMarker>? MarkerDoubleClicked;

    /// <summary>A marker was right-clicked in marker/select mode (context menu).</summary>
    public event Action<MapMarker, Point>? MarkerContextRequested;

    /// <summary>A marker was dragged to a new normalised position.</summary>
    public event Action<MapMarker>? MarkerMoved;

    /// <summary>Empty editable space was clicked; arguments are normalised coordinates.</summary>
    public event Action<double, double>? EmptyClicked;

    /// <summary>A real terrain change was committed (or undone/redone).</summary>
    public event Action? TerrainEdited;

    /// <summary>A marker was added, removed, moved, or restored by undo/redo.</summary>
    public event Action? MarkersChanged;

    public event Action? HistoryChanged;

    public event Action<(int Column, int Row)?>? FocusCellChanged;

    /// <summary>Short readiness/status text intended for the editor's info bar.</summary>
    public event Action<string>? StatusChanged;

    public Point PointFor(double x, double y)
    {
        Rect plot = PlotRect();
        return new Point(plot.Left + Math.Clamp(x, 0, 1) * plot.Width,
            plot.Top + Math.Clamp(y, 0, 1) * plot.Height);
    }

    public (double X, double Y) Normalise(Point point)
    {
        Rect plot = PlotRect();
        return (Math.Clamp((point.X - plot.Left) / plot.Width, 0, 1),
            Math.Clamp((point.Y - plot.Top) / plot.Height, 0, 1));
    }

    /// <summary>Unclamped normalised position used by zoom-about-cursor.</summary>
    private (double X, double Y) RawNormalise(Point point)
    {
        Rect plot = PlotRect();
        return ((point.X - plot.Left) / plot.Width, (point.Y - plot.Top) / plot.Height);
    }

    /// <summary>Base square before zoom/pan, leaving the same margin on all sides.</summary>
    private Rect BasePlot()
    {
        double side = Math.Max(0, Math.Min(ActualWidth, ActualHeight));
        double left = (ActualWidth - side) / 2 + Inset;
        double top = (ActualHeight - side) / 2 + Inset;
        double plot = Math.Max(1, side - Inset * 2);
        return new Rect(left, top, plot, plot);
    }

    /// <summary>Visible map area after the shared zoom/pan transform.</summary>
    public Rect PlotRect()
    {
        Rect basePlot = BasePlot();
        double side = basePlot.Width * zoom;
        return new Rect(basePlot.Left + (basePlot.Width - side) / 2 + pan.X,
            basePlot.Top + (basePlot.Height - side) / 2 + pan.Y, side, side);
    }

    /// <summary>Cell under a point, or null in the surrounding paper margin.</summary>
    public bool TryCellAt(Point point, out int column, out int row)
    {
        column = row = -1;
        if (Map?.Terrain is not { } terrain || terrain.Width <= 0 || terrain.Height <= 0) return false;
        Rect plot = PlotRect();
        if (point.X < plot.Left || point.Y < plot.Top || point.X >= plot.Right || point.Y >= plot.Bottom)
            return false;
        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;
        column = Math.Clamp((int)((point.X - plot.Left) / cellWidth), 0, terrain.Width - 1);
        row = Math.Clamp((int)((point.Y - plot.Top) / cellHeight), 0, terrain.Height - 1);
        return true;
    }

    public Point CellCenter(int column, int row)
    {
        Rect plot = PlotRect();
        if (Map?.Terrain is not { } terrain || terrain.Width <= 0 || terrain.Height <= 0)
            return new Point(plot.Left, plot.Top);
        return new Point(plot.Left + (column + 0.5) * plot.Width / terrain.Width,
            plot.Top + (row + 0.5) * plot.Height / terrain.Height);
    }

    public void ZoomIn() => SetZoom(zoom * 1.25);

    public void ZoomOut() => SetZoom(zoom / 1.25);

    public void SetZoom(double value)
    {
        double next = Math.Clamp(value, MinZoom, MaxZoom);
        if (Math.Abs(next - zoom) < 0.0001) return;
        // Keep the current viewport centre over the same map point.
        pan *= next / zoom;
        zoom = next;
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Resets zoom and pan so the whole square map fits the control.</summary>
    public void FitView()
    {
        zoom = 1;
        pan = default;
        CancelGesture();
        ViewChanged?.Invoke();
        StatusChanged?.Invoke(T("M.FitView"));
        InvalidateVisual();
    }

    /// <summary>Centers the viewport on a normalised map position, optionally zooming in to at least <paramref name="minZoom"/>.</summary>
    public void CenterOn(double normX, double normY, double? minZoom = null)
    {
        if (minZoom is { } mz && zoom < mz)
            zoom = Math.Clamp(mz, MinZoom, MaxZoom);
        Rect basePlot = BasePlot();
        double side = basePlot.Width * zoom;
        pan = new Vector((0.5 - Math.Clamp(normX, 0, 1)) * side, (0.5 - Math.Clamp(normY, 0, 1)) * side);
        ViewChanged?.Invoke();
        InvalidateVisual();
    }

    private void ZoomAt(Point point, double factor)
    {
        var (x, y) = RawNormalise(point);
        Rect basePlot = BasePlot();
        double next = Math.Clamp(zoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(next - zoom) < 0.0001) return;
        zoom = next;
        double side = basePlot.Width * zoom;
        var center = new Point(basePlot.Left + basePlot.Width / 2, basePlot.Top + basePlot.Height / 2);
        pan = new Vector(point.X - center.X - (x - 0.5) * side,
            point.Y - center.Y - (y - 0.5) * side);
        ViewChanged?.Invoke();
        StatusChanged?.Invoke(T("M.ZoomValue", (int)Math.Round(zoom * 100)));
        InvalidateVisual();
    }

    public MapMarker? MarkerAt(Point point)
    {
        if (Map?.Markers == null) return null;
        MapMarker? best = null;
        double bestDistance = HitRadius;
        foreach (var marker in Map.Markers)
        {
            Point center = PointFor(marker.X, marker.Y);
            double distance = (point - center).Length;
            if (distance <= bestDistance)
            {
                best = marker;
                bestDistance = distance;
            }
        }
        return best;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side <= 0) return;
        Rect plot = PlotRect();
        // The same transform drives terrain, grid, markers, and hit-testing. The map remains one
        // square element; zoom only changes the shared scale and translation.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.DrawRectangle(Paper, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var terrain = Map?.Terrain;
        if (terrain == null)
        {
            dc.DrawRectangle(Grass, null, plot);
            var river = new StreamGeometry();
            using (var ctx = river.Open())
            {
                ctx.BeginFigure(new Point(plot.Left, plot.Top + plot.Height * 0.68), false, false);
                ctx.BezierTo(new Point(plot.Left + plot.Width * 0.3, plot.Top + plot.Height * 0.52),
                    new Point(plot.Left + plot.Width * 0.58, plot.Top + plot.Height * 0.86),
                    new Point(plot.Right, plot.Top + plot.Height * 0.58), true, false);
            }
            river.Freeze();
            dc.DrawGeometry(null, new Pen(Water, Math.Max(2, side * 0.012)), river);
            dc.DrawLine(MutedPen, new Point(plot.Left + plot.Width / 2, plot.Top),
                new Point(plot.Left + plot.Width / 2, plot.Bottom));
            dc.DrawLine(MutedPen, new Point(plot.Left, plot.Top + plot.Height / 2),
                new Point(plot.Right, plot.Top + plot.Height / 2));
        }
        else
        {
            DrawTerrain(dc, plot, terrain);
        }
        dc.DrawRectangle(null, MutedPen, plot);

        if (Map?.Markers != null)
        {
            foreach (var marker in Map.Markers.Where(m => m.Id != SelectedId)) DrawMarker(dc, marker, false);
            if (SelectedId is { } id && Map.FindMarker(id) is { } selected) DrawMarker(dc, selected, true);
        }
        DrawFocusCell(dc, plot);
        DrawHoverPreview(dc, plot);
        DrawRectanglePreview(dc, plot);
        DrawLinePreview(dc, plot);
        DrawAssetPreview(dc, plot);
        dc.Pop();
    }

    private void DrawHoverPreview(DrawingContext dc, Rect plot)
    {
        if (!Editable || !TerrainMode || panning || rectActive || lineActive || ArmedAsset != null || dragAsset != null) return;
        if (TerrainTool == TerrainTool.Select) return;
        if (HoverCell is not { } hover || Map?.Terrain is not { } terrain || !terrain.InBounds(hover.Column, hover.Row))
            return;

        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;

        if (TerrainTool is TerrainTool.Brush or TerrainTool.Eraser or TerrainTool.Line)
        {
            bool isEraser = TerrainTool == TerrainTool.Eraser;
            Brush fill;
            Pen strokePen;
            if (isEraser)
            {
                fill = FrozenAlpha(0xC4, 0x4E, 0x42, 0x48);
                strokePen = FrozenDashedPen(0x8E, 0x40, 0x34, 1.4);
            }
            else
            {
                var def = SelectedTerrainId is { } id ? terrain.Find(id) : null;
                if (def != null && TerrainColors.IsValid(def.Color))
                {
                    var (r, g, b) = TerrainColors.Rgb(def.Color);
                    fill = FrozenAlpha(r, g, b, 0x7A);
                }
                else
                {
                    fill = FrozenAlpha(0x31, 0x5A, 0x42, 0x55);
                }
                strokePen = AccentPen;
            }

            foreach (int index in TerrainPainter.Brush(terrain, hover.Column, hover.Row, BrushSize, BrushShape))
            {
                int col = index % terrain.Width;
                int row = index / terrain.Width;
                var rect = new Rect(plot.Left + col * cellWidth, plot.Top + row * cellHeight, cellWidth, cellHeight);
                dc.DrawRectangle(fill, strokePen, rect);
            }
            return;
        }

        var singleRect = new Rect(plot.Left + hover.Column * cellWidth, plot.Top + hover.Row * cellHeight,
            cellWidth, cellHeight);
        Brush singleFill = TerrainTool == TerrainTool.Eyedropper
            ? FrozenAlpha(0xD0, 0x8A, 0x3E, 0x48)
            : FrozenAlpha(0x31, 0x5A, 0x42, 0x40);
        Pen singlePen = TerrainTool == TerrainTool.Eyedropper
            ? FrozenPen(0x9C, 0x5F, 0x23, 1.8)
            : AccentPen;
        dc.DrawRectangle(singleFill, singlePen, singleRect);
    }

    private void DrawAssetPreview(DrawingContext dc, Rect plot)
    {
        MapAsset? preview = dragAsset ?? armedAsset;
        if (preview == null || !hasHover || !plot.Contains(hoverPoint)) return;
        if (preview.IsTerrain)
        {
            if (Map?.Terrain is not { } terrain || !TryCellAt(hoverPoint, out int column, out int row)) return;
            var cells = MapAssets.Footprint(preview, column, row, AssetRotation)
                .Where(cell => terrain.InBounds(cell.Column, cell.Row)).ToList();
            if (cells.Count == 0) return;
            double cellWidth = plot.Width / terrain.Width, cellHeight = plot.Height / terrain.Height;
            var fill = new SolidColorBrush(Color.FromArgb(0x80, 0x6F, 0xA9, 0xBE));
            fill.Freeze();
            foreach (var cell in cells)
                dc.DrawRectangle(fill, null, new Rect(
                    plot.Left + cell.Column * cellWidth, plot.Top + cell.Row * cellHeight,
                    cellWidth + 0.5, cellHeight + 0.5));
            return;
        }
        double icon = IconSize;
        if (preview.MarkerKind is { } kind && TileSet.MarkerKey(kind) is { } markerKey)
        {
            TileSet.Draw(dc, markerKey,
                new Rect(hoverPoint.X - icon / 2, hoverPoint.Y - icon / 2, icon, icon));
        }
        else
        {
            PixelArt.Draw(dc, preview.Pixels,
                new Rect(hoverPoint.X - icon / 2, hoverPoint.Y - icon / 2, icon, icon), 0.62);
        }
    }

    private static readonly Dictionary<string, ImageBrush> TileBrushes = new(StringComparer.OrdinalIgnoreCase);

    private static Brush TileBrush(string key)
    {
        if (TileBrushes.TryGetValue(key, out var cached)) return cached;
        var brush = new ImageBrush(TileSet.Bitmap(key))
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.Fill,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 1, 1)
        };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        brush.Freeze();
        TileBrushes[key] = brush;
        return brush;
    }

    private void DrawTerrain(DrawingContext dc, Rect plot, TerrainLayer terrain)
    {
        if (terrain.Width <= 0 || terrain.Height <= 0) return;
        if (TerrainRules.Problem(terrain) != null) return;

        EnsureChunkGrid(terrain);
        if (chunkDrawings == null || chunkDirty == null) return;

        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;
        if (cellWidth <= 0 || cellHeight <= 0) return;

        Rect viewport = new(0, 0, ActualWidth, ActualHeight);
        Rect visible = Rect.Intersect(plot, viewport);
        if (visible.IsEmpty || visible.Width <= 0 || visible.Height <= 0)
        {
            LastRenderedChunkCount = 0;
            LastRebuiltChunkCount = 0;
            return;
        }

        int minCol = Math.Clamp((int)Math.Floor((visible.Left - plot.Left) / cellWidth), 0, terrain.Width - 1);
        int maxCol = Math.Clamp((int)Math.Ceiling((visible.Right - plot.Left) / cellWidth) - 1, minCol, terrain.Width - 1);
        int minRow = Math.Clamp((int)Math.Floor((visible.Top - plot.Top) / cellHeight), 0, terrain.Height - 1);
        int maxRow = Math.Clamp((int)Math.Ceiling((visible.Bottom - plot.Top) / cellHeight) - 1, minRow, terrain.Height - 1);

        int minCx = minCol / ChunkSize;
        int maxCx = maxCol / ChunkSize;
        int minCy = minRow / ChunkSize;
        int maxCy = maxRow / ChunkSize;

        Dictionary<Guid, TerrainDefinition>? defById = null;
        Dictionary<Guid, string?>? baseKeyById = null;
        string defaultKey = TileSet.Grass;

        int rebuilt = 0;
        int rendered = 0;

        dc.PushTransform(new TranslateTransform(plot.Left, plot.Top));
        dc.PushTransform(new ScaleTransform(cellWidth, cellHeight));

        for (int cy = minCy; cy <= maxCy; cy++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            int idx = cy * chunksX + cx;
            if (terrainCacheDirty || chunkDirty[idx] || chunkDrawings[idx] == null)
            {
                if (defById == null)
                {
                    BuildDefinitionLookup(terrain, out defById, out baseKeyById, out defaultKey);
                }
                int startCol = cx * ChunkSize;
                int startRow = cy * ChunkSize;
                int endCol = Math.Min(terrain.Width, startCol + ChunkSize);
                int endRow = Math.Min(terrain.Height, startRow + ChunkSize);
                chunkDrawings[idx] = BuildRegionDrawing(terrain, startCol, startRow, endCol, endRow,
                    defById, baseKeyById!, defaultKey);
                chunkDirty[idx] = false;
                rebuilt++;
            }
            if (chunkDrawings[idx] is { } chunkDrawing)
            {
                dc.DrawDrawing(chunkDrawing);
                rendered++;
            }
        }
        if (terrainCacheDirty)
        {
            // Keep unvisited chunks marked dirty so they build lazily when scrolled into view.
            terrainCacheDirty = false;
        }
        dc.Pop();
        dc.Pop();

        LastRenderedChunkCount = rendered;
        LastRebuiltChunkCount = rebuilt;

        if (!ShowGrid || !Editable || cellWidth < 4.0 || cellHeight < 4.0) return;
        int gridStartCol = Math.Max(1, minCol);
        int gridEndCol = Math.Min(terrain.Width - 1, maxCol + 1);
        for (int column = gridStartCol; column <= gridEndCol; column++)
        {
            double x = plot.Left + column * cellWidth;
            dc.DrawLine(GridPen, new Point(x, Math.Max(plot.Top, visible.Top)), new Point(x, Math.Min(plot.Bottom, visible.Bottom)));
        }
        int gridStartRow = Math.Max(1, minRow);
        int gridEndRow = Math.Min(terrain.Height - 1, maxRow + 1);
        for (int row = gridStartRow; row <= gridEndRow; row++)
        {
            double y = plot.Top + row * cellHeight;
            dc.DrawLine(GridPen, new Point(Math.Max(plot.Left, visible.Left), y), new Point(Math.Min(plot.Right, visible.Right), y));
        }
    }

    private void EnsureChunkGrid(TerrainLayer terrain)
    {
        int nextChunksX = (terrain.Width + ChunkSize - 1) / ChunkSize;
        int nextChunksY = (terrain.Height + ChunkSize - 1) / ChunkSize;
        if (chunkDrawings != null && chunkDirty != null &&
            cachedTerrainWidth == terrain.Width && cachedTerrainHeight == terrain.Height &&
            chunksX == nextChunksX && chunksY == nextChunksY)
        {
            if (terrainCacheDirty)
            {
                Array.Fill(chunkDirty, true);
            }
            return;
        }

        cachedTerrainWidth = terrain.Width;
        cachedTerrainHeight = terrain.Height;
        chunksX = nextChunksX;
        chunksY = nextChunksY;
        int total = chunksX * chunksY;
        chunkDrawings = new DrawingGroup?[total];
        chunkDirty = new bool[total];
        Array.Fill(chunkDirty, true);
        terrainCacheDirty = true;
    }

    private void MarkCellDirty(int column, int row)
    {
        cachedPaintedCount = null;
        if (chunkDirty == null || chunksX <= 0 || chunksY <= 0)
        {
            terrainCacheDirty = true;
            return;
        }
        int cx = column / ChunkSize;
        int cy = row / ChunkSize;
        if (cx < 0 || cx >= chunksX || cy < 0 || cy >= chunksY) return;
        chunkDirty[cy * chunksX + cx] = true;

        // Auto-Tile roads and shores inspect 4-neighbours, so touching a chunk edge dirties the adjacent chunk.
        int localX = column % ChunkSize;
        int localY = row % ChunkSize;
        if (localX == 0 && cx > 0) chunkDirty[cy * chunksX + (cx - 1)] = true;
        else if (localX == ChunkSize - 1 && cx + 1 < chunksX) chunkDirty[cy * chunksX + (cx + 1)] = true;
        if (localY == 0 && cy > 0) chunkDirty[(cy - 1) * chunksX + cx] = true;
        else if (localY == ChunkSize - 1 && cy + 1 < chunksY) chunkDirty[(cy + 1) * chunksX + cx] = true;
    }

    private void MarkIndexDirty(TerrainLayer terrain, int index)
    {
        if (terrain.Width <= 0 || index < 0 || index >= terrain.Cells.Length) return;
        MarkCellDirty(index % terrain.Width, index / terrain.Width);
    }

    private static void BuildDefinitionLookup(
        TerrainLayer terrain,
        out Dictionary<Guid, TerrainDefinition> defById,
        out Dictionary<Guid, string?> baseKeyById,
        out string defaultKey)
    {
        defById = new Dictionary<Guid, TerrainDefinition>(terrain.Definitions.Count);
        baseKeyById = new Dictionary<Guid, string?>(terrain.Definitions.Count);
        foreach (var definition in terrain.Definitions)
        {
            defById[definition.Id] = definition;
            baseKeyById[definition.Id] = TileSet.ResolveBase(definition);
        }
        defaultKey = baseKeyById.Values.FirstOrDefault(key => key == TileSet.Grass) ?? TileSet.Grass;
    }

    /// <summary>
    /// One frozen drawing in cell coordinates, with horizontal run-merged rectangles written into
    /// StreamGeometry per tile key. Keeps 512x512 export and chunk builds lightweight and fast.
    /// </summary>
    internal static DrawingGroup? BuildTerrainDrawing(TerrainLayer terrain)
    {
        if (terrain.Width <= 0 || terrain.Height <= 0 || TerrainRules.Problem(terrain) != null) return null;
        BuildDefinitionLookup(terrain, out var defById, out var baseKeyById, out string defaultKey);
        return BuildRegionDrawing(terrain, 0, 0, terrain.Width, terrain.Height, defById, baseKeyById, defaultKey);
    }

    private static DrawingGroup BuildRegionDrawing(
        TerrainLayer terrain,
        int startCol, int startRow, int endCol, int endRow,
        Dictionary<Guid, TerrainDefinition> defById,
        Dictionary<Guid, string?> baseKeyById,
        string defaultKey)
    {
        var baseRuns = new Dictionary<string, List<(int X, int Y, int Len)>>(StringComparer.OrdinalIgnoreCase);
        var shoreRuns = new Dictionary<string, List<(int X, int Y, int Len)>>(StringComparer.OrdinalIgnoreCase);
        var solidRuns = new Dictionary<Guid, List<(int X, int Y, int Len)>>();

        static void AddRun<TKey>(Dictionary<TKey, List<(int X, int Y, int Len)>> dict, TKey key, int x, int y, int len)
            where TKey : notnull
        {
            if (!dict.TryGetValue(key, out var list))
            {
                list = new List<(int, int, int)>();
                dict[key] = list;
            }
            list.Add((x, y, len));
        }

        int width = terrain.Width;
        int height = terrain.Height;
        Guid?[] cells = terrain.Cells;

        bool IsRoad(int c, int r) => c >= 0 && r >= 0 && c < width && r < height
            && cells[r * width + c] is { } id
            && baseKeyById.TryGetValue(id, out var key)
            && key == TileSet.MudRoad;

        bool IsWater(int c, int r) => c >= 0 && r >= 0 && c < width && r < height
            && cells[r * width + c] is { } id
            && baseKeyById.TryGetValue(id, out var key)
            && key == TileSet.Water;

        for (int row = startRow; row < endRow; row++)
        {
            string? openBaseKey = null;
            int openBaseStart = 0;
            Guid? openSolidId = null;
            int openSolidStart = 0;

            void FlushBase(int col)
            {
                if (openBaseKey != null)
                {
                    AddRun(baseRuns, openBaseKey, openBaseStart, row, col - openBaseStart);
                    openBaseKey = null;
                }
            }

            void FlushSolid(int col)
            {
                if (openSolidId is { } sid)
                {
                    AddRun(solidRuns, sid, openSolidStart, row, col - openSolidStart);
                    openSolidId = null;
                }
            }

            int rowOffset = row * width;
            for (int column = startCol; column < endCol; column++)
            {
                Guid? cellId = cells[rowOffset + column];
                if (cellId is not { } id)
                {
                    FlushSolid(column);
                    if (openBaseKey != defaultKey)
                    {
                        FlushBase(column);
                        openBaseKey = defaultKey;
                        openBaseStart = column;
                    }
                    continue;
                }
                if (!baseKeyById.TryGetValue(id, out string? baseKey))
                {
                    FlushBase(column);
                    FlushSolid(column);
                    continue;
                }
                if (baseKey == null)
                {
                    FlushBase(column);
                    if (openSolidId != id)
                    {
                        FlushSolid(column);
                        openSolidId = id;
                        openSolidStart = column;
                    }
                    continue;
                }

                FlushSolid(column);
                string resolvedKey = baseKey == TileSet.MudRoad
                    ? TileSet.RoadKey(IsRoad(column, row - 1), IsRoad(column + 1, row),
                        IsRoad(column, row + 1), IsRoad(column - 1, row))
                    : baseKey;

                if (openBaseKey != resolvedKey)
                {
                    FlushBase(column);
                    openBaseKey = resolvedKey;
                    openBaseStart = column;
                }

                if (baseKey == TileSet.Water)
                {
                    if (!IsWater(column, row - 1)) AddRun(shoreRuns, TileSet.ShoreKey('n'), column, row, 1);
                    if (!IsWater(column + 1, row)) AddRun(shoreRuns, TileSet.ShoreKey('e'), column, row, 1);
                    if (!IsWater(column, row + 1)) AddRun(shoreRuns, TileSet.ShoreKey('s'), column, row, 1);
                    if (!IsWater(column - 1, row)) AddRun(shoreRuns, TileSet.ShoreKey('w'), column, row, 1);
                }
            }
            FlushBase(endCol);
            FlushSolid(endCol);
        }

        static StreamGeometry BuildGeometry(List<(int X, int Y, int Len)> runs)
        {
            var geo = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geo.Open())
            {
                foreach (var (x, y, len) in runs)
                {
                    double x0 = x, y0 = y, x1 = x + len + 0.002, y1 = y + 1.002;
                    ctx.BeginFigure(new Point(x0, y0), true, true);
                    ctx.LineTo(new Point(x1, y0), false, false);
                    ctx.LineTo(new Point(x1, y1), false, false);
                    ctx.LineTo(new Point(x0, y1), false, false);
                }
            }
            geo.Freeze();
            return geo;
        }

        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            foreach (var pair in baseRuns)
                context.DrawGeometry(TileBrush(pair.Key), null, BuildGeometry(pair.Value));
            foreach (var pair in solidRuns)
            {
                if (defById.TryGetValue(pair.Key, out var definition))
                    context.DrawGeometry(TerrainBrush(definition.Color), null, BuildGeometry(pair.Value));
            }
            foreach (var pair in shoreRuns)
                context.DrawGeometry(TileBrush(pair.Key), null, BuildGeometry(pair.Value));
        }
        drawing.Freeze();
        return drawing;
    }

    /// <summary>Drops the cached tile chunks after a whole-map or definition change.</summary>
    public void RefreshTerrainCache()
    {
        terrainCacheDirty = true;
        cachedPaintedCount = null;
        if (chunkDirty != null) Array.Fill(chunkDirty, true);
        InvalidateVisual();
    }

    private void DrawRectanglePreview(DrawingContext dc, Rect plot)
    {
        if (!rectActive || Map?.Terrain is not { } terrain) return;
        int left = Math.Min(rectStartColumn, rectCurrentColumn);
        int right = Math.Max(rectStartColumn, rectCurrentColumn);
        int top = Math.Min(rectStartRow, rectCurrentRow);
        int bottom = Math.Max(rectStartRow, rectCurrentRow);
        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;
        var preview = new Rect(plot.Left + left * cellWidth, plot.Top + top * cellHeight,
            (right - left + 1) * cellWidth, (bottom - top + 1) * cellHeight);
        var fill = new SolidColorBrush(Color.FromArgb(0x55, 0xB4, 0x8D, 0x3F));
        fill.Freeze();
        dc.DrawRectangle(fill, FrozenDashedPen(0x8B, 0x6B, 0x2B, 1.5), preview);
        int count = (right - left + 1) * (bottom - top + 1);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = new FormattedText(T("M.PointCount", count), CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 11.5, Ink, dpi);
        var background = new Rect(preview.Left, Math.Max(plot.Top, preview.Top - text.Height - 4),
            text.Width + 8, text.Height + 2);
        dc.DrawRoundedRectangle(Paper, null, background, 3, 3);
        dc.DrawText(text, new Point(background.Left + 4, background.Top + 1));
    }

    private void DrawLinePreview(DrawingContext dc, Rect plot)
    {
        if (!lineActive || Map?.Terrain is not { } terrain) return;
        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;
        var fill = FrozenAlpha(0x31, 0x5A, 0x42, 0x62);
        var pen = AccentPen;
        int count = 0;
        foreach (int index in TerrainPainter.Stroke(terrain, lineStartColumn, lineStartRow,
            lineCurrentColumn, lineCurrentRow, BrushSize, BrushShape))
        {
            count++;
            int col = index % terrain.Width;
            int row = index / terrain.Width;
            dc.DrawRectangle(fill, pen,
                new Rect(plot.Left + col * cellWidth, plot.Top + row * cellHeight, cellWidth, cellHeight));
        }
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = new FormattedText(T("M.PointCount", count), CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 11.5, Ink, dpi);
        double anchorX = plot.Left + lineCurrentColumn * cellWidth;
        double anchorY = Math.Max(plot.Top, plot.Top + lineCurrentRow * cellHeight - text.Height - 4);
        var background = new Rect(anchorX, anchorY, text.Width + 8, text.Height + 2);
        dc.DrawRoundedRectangle(Paper, null, background, 3, 3);
        dc.DrawText(text, new Point(background.Left + 4, background.Top + 1));
    }

    private void DrawFocusCell(DrawingContext dc, Rect plot)
    {
        if (!TerrainMode || !Editable || !IsKeyboardFocusWithin || FocusCell is not { } focus) return;
        if (Map?.Terrain is not { } terrain || !terrain.InBounds(focus.Column, focus.Row)) return;
        double cellWidth = plot.Width / terrain.Width;
        double cellHeight = plot.Height / terrain.Height;
        var cell = new Rect(plot.Left + focus.Column * cellWidth, plot.Top + focus.Row * cellHeight,
            cellWidth, cellHeight);
        dc.DrawRectangle(null, FocusPen, cell);
        dc.DrawRectangle(null, FrozenPen(0xFF, 0xFF, 0xFF, 1.0), cell);
    }

    private static Brush TerrainBrush(string color)
    {
        if (!TerrainColors.IsValid(color)) return Frozen(0xF0, 0xEE, 0xE8);
        var (r, g, b) = TerrainColors.Rgb(color);
        return Frozen(r, g, b);
    }

    private void DrawMarker(DrawingContext dc, MapMarker marker, bool selected)
    {
        Point center = PointFor(marker.X, marker.Y);
        double scale = Math.Clamp(Math.Min(ActualWidth, ActualHeight) / 320.0, 0.72, 1.35)
            * Math.Clamp(zoom, 0.8, 1.7);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        DrawMarkerAt(dc, marker, center, scale, selected, dpi, showLabel: true);
    }

    internal static void DrawMarkerAt(DrawingContext dc, MapMarker marker, Point center, double scale,
        bool selected, double dpi, bool showLabel)
    {
        if (selected)
        {
            dc.DrawEllipse(Grass, AccentPen, center, IconSize * scale * 0.92, IconSize * scale * 0.92);
        }
        double icon = IconSize * scale;
        if (TileSet.MarkerKey(marker.Kind) is { } key)
        {
            TileSet.Draw(dc, key, new Rect(center.X - icon / 2, center.Y - icon / 2, icon, icon));
        }
        else if (MapAssets.ForMarker(marker.Kind) is { } art)
        {
            PixelArt.Draw(dc, art.Pixels,
                new Rect(center.X - icon / 2, center.Y - icon / 2, icon, icon));
        }
        else
        {
            DrawIcon(dc, marker.Kind, center, icon, Ink, Paper, InkPen);
        }
        if (showLabel)
        {
            string label = string.IsNullOrWhiteSpace(marker.Name) ? T("M.Unnamed") : marker.Name.Trim();
            if (label.Length > 9) label = label[..8] + "…";
            var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"), 11.5 * scale, selected ? Accent : Ink, dpi);
            var labelBackground = new Rect(center.X - text.Width / 2 - 4, center.Y + IconSize * scale * 0.62,
                text.Width + 8, text.Height + 2);
            dc.DrawRoundedRectangle(Paper, null, labelBackground, 3, 3);
            dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y + IconSize * scale * 0.62 + 1));
        }
        if (marker.ChildMapId != null)
        {
            double r = Math.Max(4.8, 5.2 * scale);
            var badgeCenter = new Point(center.X + IconSize * scale * 0.46, center.Y - IconSize * scale * 0.46);
            dc.DrawEllipse(SubBadgeFill, SubBadgePen, badgeCenter, r, r);
            // Tiny layered/zoom glyph inside the drill-down badge
            double d = r * 0.42;
            dc.DrawRectangle(Paper, null, new Rect(badgeCenter.X - d * 0.9, badgeCenter.Y - d * 0.55, d * 1.15, d * 0.85));
            dc.DrawRectangle(Paper, null, new Rect(badgeCenter.X - d * 0.25, badgeCenter.Y - d * 0.15, d * 1.15, d * 0.85));
        }
        if (marker.CardId != null || marker.MemoId != null)
        {
            var dotCenter = marker.ChildMapId != null
                ? new Point(center.X - IconSize * scale * 0.52, center.Y - IconSize * scale * 0.52)
                : new Point(center.X + IconSize * scale * 0.55, center.Y - IconSize * scale * 0.55);
            dc.DrawEllipse(Accent, null, dotCenter, 3.2, 3.2);
        }
    }

    private static void DrawIcon(DrawingContext dc, MapMarkerKind kind, Point c, double size,
        Brush ink, Brush paper, Pen pen)
    {
        double s = size;
        switch (kind)
        {
            case MapMarkerKind.Village:
            {
                var body = new Rect(c.X - s * 0.34, c.Y - s * 0.02, s * 0.68, s * 0.48);
                dc.DrawRectangle(paper, pen, body);
                var roof = new StreamGeometry();
                using (var g = roof.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.48, c.Y - s * 0.02), true, true);
                    g.LineTo(new Point(c.X, c.Y - s * 0.56), true, false);
                    g.LineTo(new Point(c.X + s * 0.48, c.Y - s * 0.02), true, false);
                }
                dc.DrawGeometry(ink, pen, roof);
                dc.DrawRectangle(ink, null, new Rect(c.X - s * 0.09, c.Y + s * 0.2, s * 0.18, s * 0.26));
                break;
            }
            case MapMarkerKind.City:
            {
                dc.DrawRectangle(paper, pen, new Rect(c.X - s * 0.46, c.Y - s * 0.3, s * 0.28, s * 0.74));
                dc.DrawRectangle(paper, pen, new Rect(c.X - s * 0.12, c.Y - s * 0.52, s * 0.28, s * 0.96));
                dc.DrawRectangle(paper, pen, new Rect(c.X + s * 0.22, c.Y - s * 0.14, s * 0.25, s * 0.58));
                dc.DrawRectangle(ink, null, new Rect(c.X - s * 0.04, c.Y - s * 0.36, s * 0.05, s * 0.08));
                dc.DrawRectangle(ink, null, new Rect(c.X + s * 0.03, c.Y - s * 0.2, s * 0.05, s * 0.08));
                break;
            }
            case MapMarkerKind.Mountain:
            {
                var mountain = new StreamGeometry();
                using (var g = mountain.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.52, c.Y + s * 0.4), true, true);
                    g.LineTo(new Point(c.X - s * 0.08, c.Y - s * 0.52), true, false);
                    g.LineTo(new Point(c.X + s * 0.16, c.Y - s * 0.08), true, false);
                    g.LineTo(new Point(c.X + s * 0.34, c.Y - s * 0.3), true, false);
                    g.LineTo(new Point(c.X + s * 0.56, c.Y + s * 0.4), true, false);
                }
                dc.DrawGeometry(ink, pen, mountain);
                var snow = new StreamGeometry();
                using (var g = snow.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.2, c.Y - s * 0.26), true, false);
                    g.LineTo(new Point(c.X - s * 0.08, c.Y - s * 0.52), true, false);
                    g.LineTo(new Point(c.X + s * 0.01, c.Y - s * 0.35), true, false);
                }
                dc.DrawGeometry(paper, null, snow);
                break;
            }
            case MapMarkerKind.Forest:
            {
                dc.DrawRectangle(ink, null, new Rect(c.X - s * 0.05, c.Y + s * 0.1, s * 0.1, s * 0.34));
                for (int i = 0; i < 3; i++)
                {
                    double top = c.Y - s * 0.54 + i * s * 0.22;
                    var tree = new StreamGeometry();
                    using (var g = tree.Open())
                    {
                        g.BeginFigure(new Point(c.X - s * (0.36 - i * 0.04), top + s * 0.3), true, true);
                        g.LineTo(new Point(c.X, top), true, false);
                        g.LineTo(new Point(c.X + s * (0.36 - i * 0.04), top + s * 0.3), true, false);
                    }
                    dc.DrawGeometry(ink, pen, tree);
                }
                break;
            }
            case MapMarkerKind.Cave:
            {
                var cave = new StreamGeometry();
                using (var g = cave.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.46, c.Y + s * 0.36), true, true);
                    g.BezierTo(new Point(c.X - s * 0.46, c.Y - s * 0.5),
                        new Point(c.X + s * 0.46, c.Y - s * 0.5),
                        new Point(c.X + s * 0.46, c.Y + s * 0.36), true, false);
                }
                dc.DrawGeometry(ink, pen, cave);
                var mouth = new StreamGeometry();
                using (var g = mouth.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.18, c.Y + s * 0.36), true, true);
                    g.BezierTo(new Point(c.X - s * 0.18, c.Y - s * 0.1),
                        new Point(c.X + s * 0.18, c.Y - s * 0.1),
                        new Point(c.X + s * 0.18, c.Y + s * 0.36), true, false);
                }
                dc.DrawGeometry(paper, null, mouth);
                break;
            }
            case MapMarkerKind.Port:
            {
                dc.DrawEllipse(null, pen, new Point(c.X, c.Y - s * 0.3), s * 0.08, s * 0.08);
                dc.DrawLine(pen, new Point(c.X, c.Y - s * 0.2), new Point(c.X, c.Y + s * 0.34));
                dc.DrawLine(pen, new Point(c.X - s * 0.22, c.Y - s * 0.02), new Point(c.X + s * 0.22, c.Y - s * 0.02));
                var hull = new StreamGeometry();
                using (var g = hull.Open())
                {
                    g.BeginFigure(new Point(c.X - s * 0.38, c.Y + s * 0.26), true, true);
                    g.LineTo(new Point(c.X + s * 0.38, c.Y + s * 0.26), true, false);
                    g.LineTo(new Point(c.X + s * 0.22, c.Y + s * 0.46), true, false);
                    g.LineTo(new Point(c.X - s * 0.22, c.Y + s * 0.46), true, false);
                }
                dc.DrawGeometry(ink, pen, hull);
                break;
            }
            default:
            {
                dc.DrawEllipse(paper, pen, c, s * 0.46, s * 0.46);
                string initial = T("M.CustomInitial");
                double dpi = 1;
                var text = new FormattedText(initial, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei UI"), s * 0.42, ink, dpi);
                dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
                break;
            }
        }
    }

    /// <summary>
    /// Places one asset with the same rules for clicks and drops. Place assets hand a marker to the
    /// editor; terrain stamps clip to the layer and commit exactly one undoable stroke.
    /// </summary>
    internal bool PlaceAssetAt(Point point, MapAsset asset, int rotation)
    {
        if (!Editable || Map == null) return false;
        if (!PlotRect().Contains(point))
        {
            StatusChanged?.Invoke(T("M.AssetOutOfBounds"));
            return false;
        }
        var (x, y) = Normalise(point);
        if (asset.IsTerrain)
        {
            if (Map.Terrain is not { } terrain)
            {
                StatusChanged?.Invoke(T("M.AssetNeedTerrain"));
                return false;
            }
            if (SelectedTerrainId is not { } definitionId || terrain.Find(definitionId) == null)
            {
                StatusChanged?.Invoke(T("M.AssetNeedDefinition"));
                return false;
            }
            if (!TryCellAt(point, out int centerColumn, out int centerRow))
            {
                StatusChanged?.Invoke(T("M.AssetOutOfBounds"));
                return false;
            }
            var cells = MapAssets.Footprint(asset, centerColumn, centerRow, rotation)
                .Where(cell => terrain.InBounds(cell.Column, cell.Row)).ToList();
            if (cells.Count == 0)
            {
                StatusChanged?.Invoke(T("M.AssetOutOfBounds"));
                return false;
            }
            var builder = History.Begin(terrain);
            foreach (var cell in cells)
            {
                int idx = terrain.Index(cell.Column, cell.Row);
                builder.Set(idx, definitionId);
                MarkCellDirty(cell.Column, cell.Row);
            }
            if (!History.Commit(builder))
            {
                StatusChanged?.Invoke(T("M.AssetNoChange"));
                return false;
            }
            TerrainEdited?.Invoke();
            StatusChanged?.Invoke(T("M.AssetPlaced", asset.DisplayName));
            InvalidateVisual();
            return true;
        }

        AssetDropped?.Invoke(asset, x, y, rotation);
        return true;
    }

    /// <summary>Shows the drag ghost for an asset without changing any book data.</summary>
    public bool PreviewAsset(string id, Point point)
    {
        if (!Editable || MapAssets.Find(id) is not { } asset) return false;
        dragAsset = asset;
        hoverPoint = point;
        hasHover = PlotRect().Contains(point);
        InvalidateVisual();
        return true;
    }

    /// <summary>Completes an asset drag; the drop follows the same rules as an armed click.</summary>
    public bool DropAsset(string id, Point point)
    {
        dragAsset = null;
        hasHover = false;
        if (!Editable || MapAssets.Find(id) is not { } asset) return false;
        return PlaceAssetAt(point, asset, AssetRotation);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        if (!Editable) return;
        if (e.Data.GetDataPresent(MarkerKindDragFormat) && e.Data.GetData(MarkerKindDragFormat) is MapMarkerKind kind)
        {
            dragMarkerKind = kind;
            hoverPoint = e.GetPosition(this);
            hasHover = PlotRect().Contains(hoverPoint);
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            InvalidateVisual();
            return;
        }
        if (!e.Data.GetDataPresent(MapAssets.DragFormat)) return;
        if (e.Data.GetData(MapAssets.DragFormat) is not string id) return;
        if (!PreviewAsset(id, e.GetPosition(this))) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        if (dragAsset == null && dragMarkerKind == null) return;
        dragAsset = null;
        dragMarkerKind = null;
        hasHover = false;
        InvalidateVisual();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (!Editable) return;
        if (e.Data.GetDataPresent(MarkerKindDragFormat) && e.Data.GetData(MarkerKindDragFormat) is MapMarkerKind kind)
        {
            dragMarkerKind = null;
            hasHover = false;
            Point dropPt = e.GetPosition(this);
            if (PlotRect().Contains(dropPt))
            {
                var (nx, ny) = Normalise(dropPt);
                MarkerKindDropped?.Invoke(kind, nx, ny);
            }
            e.Handled = true;
            InvalidateVisual();
            return;
        }
        if (!e.Data.GetDataPresent(MapAssets.DragFormat)) return;
        if (e.Data.GetData(MapAssets.DragFormat) is not string id) return;
        DropAsset(id, e.GetPosition(this));
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Middle || !Editable || panning) return;
        Focus();
        BeginPan(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton != MouseButton.Middle || !panning) return;
        EndPan();
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Editable || Map == null) return;
        ZoomAt(e.GetPosition(this), e.Delta > 0 ? 1.25 : 0.8);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point point = e.GetPosition(this);
        if (Editable) Focus();
        if (spaceHeld || panning)
        {
            BeginPan(point);
            e.Handled = true;
            return;
        }
        if (ArmedAsset is { } armed && Editable)
        {
            if (PlaceAssetAt(point, armed, AssetRotation)) e.Handled = true;
            return;
        }
        if (TerrainMode && Editable)
        {
            Focus();
            if (TerrainTool == TerrainTool.Select)
            {
                if (e.ClickCount == 2 && MarkerAt(point) is { } dblMarker)
                {
                    SelectedId = dblMarker.Id;
                    MarkerClicked?.Invoke(dblMarker);
                    MarkerDoubleClicked?.Invoke(dblMarker);
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
                if (TryBeginMarkerDrag(point)) e.Handled = true;
                return;
            }
            if (!TryCellAt(point, out int column, out int row))
            {
                e.Handled = true;
                return;
            }
            SetFocusCell(column, row);
            if (TerrainTool == TerrainTool.Eyedropper)
            {
                PickTerrainAt(column, row);
                e.Handled = true;
                return;
            }
            if (TerrainTool == TerrainTool.Rectangle)
            {
                BeginRectangle(column, row);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (TerrainTool == TerrainTool.Line)
            {
                BeginLine(column, row);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            BeginTerrainStroke(column, row);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2 && MarkerAt(point) is { } doubleHit)
        {
            SelectedId = doubleHit.Id;
            MarkerClicked?.Invoke(doubleHit);
            MarkerDoubleClicked?.Invoke(doubleHit);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (TryBeginMarkerDrag(point))
        {
            e.Handled = true;
            return;
        }
        if (Editable)
        {
            var (x, y) = Normalise(point);
            EmptyClicked?.Invoke(x, y);
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Point point = e.GetPosition(this);
        if (Editable && (!TerrainMode || TerrainTool == TerrainTool.Select) && !panning)
        {
            if (MarkerAt(point) is { } hitMarker)
            {
                SelectedId = hitMarker.Id;
                MarkerClicked?.Invoke(hitMarker);
                InvalidateVisual();
                MarkerContextRequested?.Invoke(hitMarker, point);
                e.Handled = true;
                return;
            }
        }
        if (!Editable || !TerrainMode || panning || Map?.Terrain == null) return;
        Focus();
        if (!TryCellAt(point, out int column, out int row))
        {
            e.Handled = true;
            return;
        }
        SetFocusCell(column, row);
        if (RightClickAction == MapRightClickAction.Eyedropper)
        {
            PickTerrainAt(column, row);
            e.Handled = true;
            return;
        }
        BeginEraserStroke(column, row, rightButton: true);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (!strokeActive || !rightEraseActive) return;
        FinishStroke();
        e.Handled = true;
    }

    private void PickTerrainAt(int column, int row)
    {
        if (Map?.Terrain is not { } terrain || !terrain.InBounds(column, row)) return;
        Guid? picked = terrain.CellAt(column, row);
        TerrainPicked?.Invoke(picked);
        if (picked is { } id && terrain.Find(id) is { } definition)
            StatusChanged?.Invoke(T("M.EyedropperPicked", definition.Name));
        else
            StatusChanged?.Invoke(T("M.EyedropperEmpty"));
    }

    private bool TryBeginMarkerDrag(Point point)
    {
        var marker = MarkerAt(point);
        if (marker == null) return false;
        SelectedId = marker.Id;
        MarkerClicked?.Invoke(marker);
        if (Editable)
        {
            dragging = marker;
            dragBeforeX = marker.X;
            dragBeforeY = marker.Y;
            movedDuringDrag = false;
            Point center = PointFor(marker.X, marker.Y);
            dragOffset = point - center;
            CaptureMouse();
        }
        InvalidateVisual();
        return true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point pointer = e.GetPosition(this);
        if (Editable && TerrainMode && !panning && TryCellAt(pointer, out int hoverColumn, out int hoverRow))
            UpdateHoverCell((hoverColumn, hoverRow));
        else
            UpdateHoverCell(null);

        if (ArmedAsset != null || dragAsset != null)
        {
            hoverPoint = pointer;
            hasHover = PlotRect().Contains(hoverPoint);
            InvalidateVisual();
        }
        if (panning)
        {
            if (e.MiddleButton != MouseButtonState.Pressed && e.LeftButton != MouseButtonState.Pressed)
            {
                EndPan();
                return;
            }
            pan = panStart + (pointer - panPointerStart);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (IsGestureActive && !new Rect(0, 0, ActualWidth, ActualHeight).Contains(pointer))
        {
            // The pointer leaving the surface ends the gesture instead of leaving capture stuck.
            FinishPointerGesture();
            return;
        }
        if (rectActive)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CommitRectangle();
                return;
            }
            if (!TryCellAt(pointer, out int column, out int row)) return;
            if (column == rectCurrentColumn && row == rectCurrentRow) return;
            rectCurrentColumn = column;
            rectCurrentRow = row;
            int count = (Math.Abs(rectCurrentColumn - rectStartColumn) + 1)
                * (Math.Abs(rectCurrentRow - rectStartRow) + 1);
            StatusChanged?.Invoke(T("M.Preview") + " · " + T("M.PointCount", count));
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (lineActive)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CommitLine();
                return;
            }
            if (!TryCellAt(pointer, out int column, out int row)) return;
            if (column == lineCurrentColumn && row == lineCurrentRow) return;
            lineCurrentColumn = column;
            lineCurrentRow = row;
            int count = Map?.Terrain is { } t
                ? TerrainPainter.Stroke(t, lineStartColumn, lineStartRow, lineCurrentColumn, lineCurrentRow, BrushSize, BrushShape).Count()
                : 0;
            StatusChanged?.Invoke(T("M.Preview") + " · " + T("M.PointCount", count));
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (strokeActive)
        {
            bool pressed = rightEraseActive
                ? e.RightButton == MouseButtonState.Pressed
                : e.LeftButton == MouseButtonState.Pressed;
            if (!pressed)
            {
                FinishStroke();
                return;
            }
            if (!TryCellAt(pointer, out int column, out int row))
            {
                // Painting never starts in the paper margin, and a stroke does not jump across it.
                FinishStroke();
                return;
            }
            if (column == lastColumn && row == lastRow) return;
            if (Map?.Terrain is not { } terrain) return;
            if (!rightEraseActive && TerrainTool == TerrainTool.Fill) return;
            bool erasing = rightEraseActive || TerrainTool == TerrainTool.Eraser;
            Guid? value = erasing ? null : SelectedTerrainId;
            if (!erasing && value == null)
            {
                FinishStroke();
                return;
            }
            foreach (int index in TerrainPainter.Stroke(terrain, lastColumn, lastRow, column, row, BrushSize, BrushShape))
            {
                stroke?.Set(index, value);
                MarkIndexDirty(terrain, index);
            }
            lastColumn = column;
            lastRow = row;
            SetFocusCell(column, row);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (dragging == null || e.LeftButton != MouseButtonState.Pressed) return;
        Point dragPoint = pointer - dragOffset;
        var (x, y) = Normalise(dragPoint);
        if (Math.Abs(dragging.X - x) < 0.0001 && Math.Abs(dragging.Y - y) < 0.0001) return;
        MoveMarker(dragging, x, y);
        movedDuringDrag = true;
        e.Handled = true;
    }

    /// <summary>Applies a normalised position with the same clamping used by mouse dragging.</summary>
    internal void MoveMarker(MapMarker marker, double x, double y)
    {
        marker.X = Math.Clamp(x, 0, 1);
        marker.Y = Math.Clamp(y, 0, 1);
        MarkerMoved?.Invoke(marker);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (panning)
        {
            EndPan();
            e.Handled = true;
            return;
        }
        if (!IsGestureActive) return;
        FinishPointerGesture();
        e.Handled = true;
    }

    private void FinishPointerGesture()
    {
        if (strokeActive)
        {
            FinishStroke();
            return;
        }
        if (rectActive)
        {
            CommitRectangle();
            return;
        }
        if (lineActive)
        {
            CommitLine();
            return;
        }
        if (dragging != null) FinishMarkerDrag();
    }

    private void UpdateHoverCell((int Column, int Row)? cell)
    {
        if (HoverCell == cell) return;
        HoverCell = cell;
        HoverCellChanged?.Invoke(cell);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateHoverCell(null);
        if (dragging == null && armedAsset == null)
        {
            hasHover = false;
            InvalidateVisual();
        }
        if (panning) EndPan();
        else if (IsGestureActive) FinishPointerGesture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (panning) panning = false;
        if (strokeActive)
        {
            strokeActive = false;
            CommitStroke();
            StatusChanged?.Invoke(T("M.Terrain.CaptureLost"));
        }
        rightEraseActive = false;
        if (rectActive) CommitRectangle();
        if (lineActive) CommitLine();
        if (dragging != null) FinishMarkerDrag();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && (IsGestureActive || ArmedAsset != null))
        {
            CancelGesture();
            ArmedAsset = null;
            StatusChanged?.Invoke(T("M.EscCancel"));
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && Editable)
        {
            if (!spaceHeld)
            {
                spaceHeld = true;
                Cursor = Cursors.Hand;
            }
            e.Handled = true;
            return;
        }
        if (!Editable) return;
        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (control && shift && e.Key == Key.Z)
        {
            Redo();
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.Z)
        {
            Undo();
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.Y)
        {
            Redo();
            e.Handled = true;
            return;
        }
        if (!TerrainMode || Map?.Terrain is not { } terrain) return;
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var (column, row) = FocusCell ?? (terrain.Width / 2, terrain.Height / 2);
            if (e.Key == Key.Left) column--;
            else if (e.Key == Key.Right) column++;
            else if (e.Key == Key.Up) row--;
            else row++;
            SetFocusCell(Math.Clamp(column, 0, terrain.Width - 1), Math.Clamp(row, 0, terrain.Height - 1));
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key != Key.Space || !spaceHeld) return;
        spaceHeld = false;
        Cursor = null;
        e.Handled = true;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        spaceHeld = false;
        Cursor = null;
    }

    private void BeginPan(Point point)
    {
        if (panning) return;
        panning = true;
        panPointerStart = point;
        panStart = pan;
        Cursor = Cursors.SizeAll;
        CaptureMouse();
        InvalidateVisual();
    }

    private void EndPan()
    {
        if (!panning) return;
        panning = false;
        Cursor = spaceHeld ? Cursors.Hand : null;
        if (IsMouseCaptured && !IsGestureActive) ReleaseMouseCapture();
        InvalidateVisual();
    }

    private void BeginRectangle(int column, int row)
    {
        rectActive = true;
        rectStartColumn = rectCurrentColumn = column;
        rectStartRow = rectCurrentRow = row;
        if (!IsMouseCaptured) CaptureMouse();
        StatusChanged?.Invoke(T("M.RectangleDrawn"));
    }

    private void CommitRectangle()
    {
        if (!rectActive) return;
        rectActive = false;
        if (IsMouseCaptured && !IsGestureActive) ReleaseMouseCapture();
        if (!Editable || Map?.Terrain is not { } terrain) return;
        if (TerrainRules.Problem(terrain) != null)
        {
            StatusChanged?.Invoke(T("M.Terrain.Unsupported"));
            return;
        }
        if (SelectedTerrainId is not { } definitionId || terrain.Find(definitionId) == null)
        {
            StatusChanged?.Invoke(T("M.Terrain.NoSelection"));
            return;
        }
        int left = Math.Min(rectStartColumn, rectCurrentColumn);
        int right = Math.Max(rectStartColumn, rectCurrentColumn);
        int top = Math.Min(rectStartRow, rectCurrentRow);
        int bottom = Math.Max(rectStartRow, rectCurrentRow);
        var builder = History.Begin(terrain);
        for (int row = top; row <= bottom; row++)
        for (int column = left; column <= right; column++)
        {
            builder.Set(terrain.Index(column, row), definitionId);
            MarkCellDirty(column, row);
        }
        if (!History.Commit(builder))
        {
            InvalidateVisual();
            return;
        }
        TerrainEdited?.Invoke();
        HistoryChanged?.Invoke();
        StatusChanged?.Invoke(T("M.RectangleDrawn") + " · "
            + T("M.PointCount", builder.ChangedCells));
        InvalidateVisual();
    }

    private void BeginLine(int column, int row)
    {
        lineActive = true;
        lineStartColumn = lineCurrentColumn = column;
        lineStartRow = lineCurrentRow = row;
        if (!IsMouseCaptured) CaptureMouse();
        StatusChanged?.Invoke(T("M.LineDrawn"));
    }

    private void CommitLine()
    {
        if (!lineActive) return;
        lineActive = false;
        if (IsMouseCaptured && !IsGestureActive) ReleaseMouseCapture();
        ApplyLineStroke(lineStartColumn, lineStartRow, lineCurrentColumn, lineCurrentRow);
    }

    internal bool ApplyLineStroke(int x0, int y0, int x1, int y1)
    {
        if (!Editable || Map?.Terrain is not { } terrain) return false;
        if (TerrainRules.Problem(terrain) != null)
        {
            StatusChanged?.Invoke(T("M.Terrain.Unsupported"));
            return false;
        }
        if (SelectedTerrainId is not { } definitionId || terrain.Find(definitionId) == null)
        {
            StatusChanged?.Invoke(T("M.Terrain.NoSelection"));
            return false;
        }
        var builder = History.Begin(terrain);
        foreach (int index in TerrainPainter.Stroke(terrain, x0, y0, x1, y1, BrushSize, BrushShape))
        {
            builder.Set(index, definitionId);
            MarkIndexDirty(terrain, index);
        }
        if (!History.Commit(builder))
        {
            InvalidateVisual();
            return false;
        }
        TerrainEdited?.Invoke();
        HistoryChanged?.Invoke();
        StatusChanged?.Invoke(T("M.LineDrawn") + " · " + T("M.PointCount", builder.ChangedCells));
        InvalidateVisual();
        return true;
    }

    private void FinishMarkerDrag()
    {
        if (dragging is not { } marker) return;
        bool moved = movedDuringDrag;
        dragging = null;
        movedDuringDrag = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (moved && Map != null && History.CommitMarkerMove(Map, marker, dragBeforeX, dragBeforeY))
        {
            HistoryChanged?.Invoke();
            StatusChanged?.Invoke(T("M.MarkerMoved"));
        }
        if (moved) MarkersChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Abandons the current stroke, rectangle, drag, or pan without writing history.</summary>
    public void CancelGesture()
    {
        bool had = IsGestureActive || stroke != null;
        if (strokeActive || stroke != null)
        {
            strokeActive = false;
            rightEraseActive = false;
            if (stroke != null && Map?.Terrain is { } t)
            {
                foreach (int idx in stroke.BeforeValues.Keys) MarkIndexDirty(t, idx);
            }
            else
            {
                terrainCacheDirty = true;
            }
            stroke?.Cancel();
            stroke = null;
        }
        rectActive = false;
        lineActive = false;
        if (dragging is { } marker)
        {
            marker.X = dragBeforeX;
            marker.Y = dragBeforeY;
            dragging = null;
            movedDuringDrag = false;
            MarkerMoved?.Invoke(marker);
        }
        panning = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = spaceHeld ? Cursors.Hand : null;
        if (had) InvalidateVisual();
    }

    public void SetFocusCell(int column, int row)
    {
        if (Map?.Terrain is not { } terrain || !terrain.InBounds(column, row)) return;
        var next = (column, row);
        if (FocusCell == next)
        {
            StatusChanged?.Invoke(CellStatus(column, row));
            return;
        }
        FocusCell = next;
        FocusCellChanged?.Invoke(next);
        StatusChanged?.Invoke(CellStatus(column, row));
        InvalidateVisual();
    }

    private string CellStatus(int column, int row)
    {
        string position = T("M.Terrain.Position", column + 1, row + 1);
        if (Map?.Terrain is not { } terrain) return position;
        var definition = terrain.CellAt(column, row) is { } id ? terrain.Find(id) : null;
        if (cachedPaintedCount == null)
        {
            int count = 0;
            var cells = terrain.Cells;
            for (int i = 0; i < cells.Length; i++) if (cells[i] != null) count++;
            cachedPaintedCount = count;
        }
        return position + " · " + (definition?.Name ?? T("M.Terrain.None"))
            + " · " + T("M.PointCount", cachedPaintedCount.Value);
    }

    private void BeginTerrainStroke(int column, int row)
    {
        if (!Editable || !TerrainMode || Map?.Terrain is not { } terrain) return;
        if (TerrainRules.Problem(terrain) != null)
        {
            StatusChanged?.Invoke(T("M.Terrain.Unsupported"));
            return;
        }
        rightEraseActive = false;
        Guid? value = TerrainTool == TerrainTool.Eraser ? null : SelectedTerrainId;
        if (TerrainTool != TerrainTool.Eraser && value == null)
        {
            StatusChanged?.Invoke(T("M.Terrain.NoSelection"));
            return;
        }
        stroke = History.Begin(terrain);
        lastColumn = column;
        lastRow = row;
        if (TerrainTool == TerrainTool.Fill)
        {
            foreach (int index in TerrainPainter.Region(terrain, column, row))
            {
                stroke.Set(index, value);
                MarkIndexDirty(terrain, index);
            }
            CommitStroke();
            return;
        }
        foreach (int index in TerrainPainter.Brush(terrain, column, row, BrushSize, BrushShape))
        {
            stroke.Set(index, value);
            MarkIndexDirty(terrain, index);
        }
        strokeActive = true;
        if (!IsMouseCaptured) CaptureMouse();
    }

    private void BeginEraserStroke(int column, int row, bool rightButton)
    {
        if (!Editable || !TerrainMode || Map?.Terrain is not { } terrain) return;
        if (TerrainRules.Problem(terrain) != null)
        {
            StatusChanged?.Invoke(T("M.Terrain.Unsupported"));
            return;
        }
        rightEraseActive = rightButton;
        stroke = History.Begin(terrain);
        lastColumn = column;
        lastRow = row;
        foreach (int index in TerrainPainter.Brush(terrain, column, row, BrushSize, BrushShape))
        {
            stroke.Set(index, null);
            MarkIndexDirty(terrain, index);
        }
        strokeActive = true;
        if (!IsMouseCaptured) CaptureMouse();
    }

    private void FinishStroke()
    {
        if (!strokeActive) return;
        strokeActive = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        CommitStroke();
    }

    private void CommitStroke()
    {
        bool wasRightErase = rightEraseActive;
        rightEraseActive = false;
        if (stroke is not { } builder) return;
        stroke = null;
        cachedPaintedCount = null;
        if (!History.Commit(builder))
        {
            InvalidateVisual();
            return;
        }
        TerrainEdited?.Invoke();
        HistoryChanged?.Invoke();
        string hint = wasRightErase || TerrainTool == TerrainTool.Eraser
            ? T("M.Terrain.Erased")
            : T("M.Terrain.Painted", TerrainName(SelectedTerrainId));
        StatusChanged?.Invoke(hint + " · " + T("M.PointCount", builder.ChangedCells));
        InvalidateVisual();
    }

    private string TerrainName(Guid? id) =>
        id is { } value && Map?.Terrain?.Find(value) is { } definition ? definition.Name : T("M.Terrain.None");

    /// <summary>
    /// Replaces every cell of one terrain definition as a single undoable stroke. Used by the
    /// terrain manager before an author deletes a definition that is still in use.
    /// </summary>
    public int ReplaceTerrain(Guid from, Guid? to, out bool changed)
    {
        changed = false;
        if (Map?.Terrain is not { } terrain) return 0;
        if (from == to) return 0;
        var builder = History.Begin(terrain);
        for (int i = 0; i < terrain.Cells.Length; i++)
        {
            if (terrain.Cells[i] == from) builder.Set(i, to);
        }
        terrainCacheDirty = true;
        if (!History.Commit(builder)) return 0;
        changed = true;
        TerrainEdited?.Invoke();
        HistoryChanged?.Invoke();
        InvalidateVisual();
        return builder.ChangedCells;
    }

    /// <summary>Undoes the newest gesture, whether it was terrain or a marker.</summary>
    public bool Undo()
    {
        if (IsGestureActive || Map is not { } current || !History.Undo(current)) return false;
        bool snapshot = History.LastChangeWasSnapshot;
        bool terrainChange = History.LastChangeWasTerrain;
        if (snapshot)
        {
            terrainCacheDirty = true;
            cachedPaintedCount = null;
            if (chunkDirty != null) Array.Fill(chunkDirty, true);
        }
        else if (terrainChange && current.Terrain is { } t && History.LastTouchedCells is { } touched)
        {
            foreach (int idx in touched) MarkIndexDirty(t, idx);
        }
        else if (terrainChange)
        {
            terrainCacheDirty = true;
            cachedPaintedCount = null;
        }
        if (snapshot)
        {
            TerrainEdited?.Invoke();
            MarkersChanged?.Invoke();
        }
        else if (terrainChange) TerrainEdited?.Invoke();
        else MarkersChanged?.Invoke();
        HistoryChanged?.Invoke();
        StatusChanged?.Invoke(T(terrainChange ? "M.Terrain.Undone" : "M.MarkerUndone"));
        InvalidateVisual();
        return true;
    }

    /// <summary>Redoes the newest undone gesture, whether it was terrain or a marker.</summary>
    public bool Redo()
    {
        if (IsGestureActive || Map is not { } current || !History.Redo(current)) return false;
        bool snapshot = History.LastChangeWasSnapshot;
        bool terrainChange = History.LastChangeWasTerrain;
        if (snapshot)
        {
            terrainCacheDirty = true;
            cachedPaintedCount = null;
            if (chunkDirty != null) Array.Fill(chunkDirty, true);
        }
        else if (terrainChange && current.Terrain is { } t && History.LastTouchedCells is { } touched)
        {
            foreach (int idx in touched) MarkIndexDirty(t, idx);
        }
        else if (terrainChange)
        {
            terrainCacheDirty = true;
            cachedPaintedCount = null;
        }
        if (snapshot)
        {
            TerrainEdited?.Invoke();
            MarkersChanged?.Invoke();
        }
        else if (terrainChange) TerrainEdited?.Invoke();
        else MarkersChanged?.Invoke();
        HistoryChanged?.Invoke();
        StatusChanged?.Invoke(T(terrainChange ? "M.Terrain.Redone" : "M.MarkerRedone"));
        InvalidateVisual();
        return true;
    }

    public bool UndoTerrain() => Undo();

    public bool RedoTerrain() => Redo();

    /// <summary>Records a marker the caller has just added to the map.</summary>
    public bool RecordMarkerAdded(MapMarker marker)
    {
        if (Map is not { } current || !History.CommitMarkerAdd(current, marker)) return false;
        HistoryChanged?.Invoke();
        return true;
    }

    /// <summary>Records a marker before the caller removes it from the map.</summary>
    public bool RecordMarkerDeleted(MapMarker marker)
    {
        if (Map is not { } current || !History.CommitMarkerRemove(current, marker)) return false;
        HistoryChanged?.Invoke();
        return true;
    }

    public void ResetHistory()
    {
        CancelGesture();
        History.Clear();
        stroke = null;
        strokeActive = false;
        rectActive = false;
        lineActive = false;
        FocusCell = null;
        terrainCacheDirty = true;
        HistoryChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Commits any in-progress gesture, used when the window closes or loses capture.</summary>
    public void FinishPendingStroke()
    {
        if (strokeActive) FinishStroke();
        else if (stroke != null)
        {
            stroke.Cancel();
            stroke = null;
            terrainCacheDirty = true;
        }
        if (rectActive) CommitRectangle();
        if (lineActive) CommitLine();
        if (dragging != null) FinishMarkerDrag();
        if (panning) EndPan();
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush FrozenAlpha(byte r, byte g, byte b, byte a)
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

    private static Pen FrozenDashedPen(byte r, byte g, byte b, double thickness)
    {
        var pen = new Pen(Frozen(r, g, b), thickness) { DashStyle = new DashStyle(new double[] { 3, 2 }, 0) };
        pen.Freeze();
        return pen;
    }
}
