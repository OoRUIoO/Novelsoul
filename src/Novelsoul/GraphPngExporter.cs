using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novelsoul;

/// <summary>
/// Off-screen high-resolution renderer for the character relationship graph.
/// Draws the currently filtered nodes, faction colours, relation category/strength curves,
/// labels and a compact legend into a crisp PNG file.
/// </summary>
public static class GraphPngExporter
{
    private const double NodeRadius = GraphSurface.NodeRadius;
    private const double NodeSize = GraphSurface.NodeSize;
    private const double Margin = 48;
    private const double HeaderHeight = 38;
    private const double LegendHeight = 38;
    private const int MaxBitmapPixels = 4096;

    private static readonly Brush PaperBrush = FrozenBrush(0xF7, 0xF8, 0xFA);
    private static readonly Brush InkBrush = FrozenBrush(0x20, 0x24, 0x2B);
    private static readonly Brush MutedBrush = FrozenBrush(0x55, 0x5F, 0x69);
    private static readonly Brush LabelBgBrush = FrozenBrush(250, 248, 242, 224);
    private static readonly Pen FramePen = FrozenPen(0xD8, 0xDE, 0xE6, 1.0);

    public static BitmapSource RenderGraphBitmap(
        string title,
        IReadOnlyList<GraphNode> visibleNodes,
        IReadOnlyList<GraphEdge> visibleEdges,
        IReadOnlyDictionary<Guid, Point> positions,
        IReadOnlyDictionary<GraphEdgeKey, double> edgeOffsets,
        Func<GraphNode, Color> nodeColor,
        double scale = 2.0)
    {
        if (visibleNodes.Count == 0)
            throw new InvalidOperationException(Localization.T("G.ExportEmpty"));

        var nodeMap = visibleNodes.ToDictionary(n => n.CardId);
        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        foreach (GraphNode node in visibleNodes)
        {
            Point p = positions.TryGetValue(node.CardId, out Point stored) ? stored : new Point(0, 0);
            minX = Math.Min(minX, p.X - 68);
            minY = Math.Min(minY, p.Y - 14);
            maxX = Math.Max(maxX, p.X + NodeSize + 68);
            maxY = Math.Max(maxY, p.Y + NodeSize + 28);
        }

        foreach (GraphEdge edge in visibleEdges)
        {
            if (!nodeMap.ContainsKey(edge.SourceId) || !nodeMap.ContainsKey(edge.TargetId)) continue;
            Point a = positions.TryGetValue(edge.SourceId, out Point pa) ? pa : new Point();
            Point b = positions.TryGetValue(edge.TargetId, out Point pb) ? pb : new Point();
            Point ca = new(a.X + NodeRadius, a.Y + NodeRadius);
            Point cb = new(b.X + NodeRadius, b.Y + NodeRadius);
            if (edge.IsSelfLoop)
            {
                minX = Math.Min(minX, ca.X - NodeRadius - 36);
                maxX = Math.Max(maxX, ca.X + NodeRadius + 36);
                minY = Math.Min(minY, ca.Y - NodeRadius - 24);
            }
            else
            {
                double offset = edgeOffsets.TryGetValue(edge.Key, out double v) ? v : 0;
                if (edge.SourceId.CompareTo(edge.TargetId) > 0) offset = -offset;
                Vector dir = cb - ca;
                if (dir.Length < 0.01) dir = new Vector(1, 0);
                dir.Normalize();
                Vector normal = new(-dir.Y, dir.X);
                Point mid = ca + (cb - ca) * 0.5 + normal * offset * 1.6;
                minX = Math.Min(minX, mid.X - 40);
                maxX = Math.Max(maxX, mid.X + 40);
                minY = Math.Min(minY, mid.Y - 20);
                maxY = Math.Max(maxY, mid.Y + 20);
            }
        }

        double graphWidth = Math.Max(360, maxX - minX);
        double graphHeight = Math.Max(220, maxY - minY);
        double logicalWidth = Math.Max(640, graphWidth + Margin * 2);
        double logicalHeight = HeaderHeight + graphHeight + Margin * 2 + LegendHeight;

        double effectiveScale = Math.Clamp(scale, 1.0, 3.0);
        double maxScale = Math.Min(MaxBitmapPixels / logicalWidth, MaxBitmapPixels / logicalHeight);
        effectiveScale = Math.Min(effectiveScale, maxScale);
        if (effectiveScale < 0.5) effectiveScale = Math.Max(0.25, maxScale);

        int pixelWidth = Math.Clamp((int)Math.Ceiling(logicalWidth * effectiveScale), 64, MaxBitmapPixels);
        int pixelHeight = Math.Clamp((int)Math.Ceiling(logicalHeight * effectiveScale), 64, MaxBitmapPixels);

        double shiftX = (logicalWidth - graphWidth) / 2 - minX;
        double shiftY = HeaderHeight + Margin - minY;

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(effectiveScale, effectiveScale));

            dc.DrawRectangle(PaperBrush, null, new Rect(0, 0, logicalWidth, logicalHeight));
            dc.DrawRectangle(null, FramePen, new Rect(0.5, 0.5, logicalWidth - 1, logicalHeight - 1));

            // Title bar
            string headingText = string.IsNullOrWhiteSpace(title)
                ? Localization.T("G.PeopleTitle")
                : title;
            FormattedText titleFt = MakeText(headingText, 14, InkBrush, FontWeights.SemiBold);
            dc.DrawText(titleFt, new Point(20, 11));

            string stats = Localization.T("K.GraphCountSummary", visibleNodes.Count, visibleEdges.Count,
                visibleNodes.Count, visibleEdges.Count);
            FormattedText statsFt = MakeText(stats, 10.5, MutedBrush, FontWeights.Normal);
            dc.DrawText(statsFt, new Point(Math.Max(20 + titleFt.Width + 16, logicalWidth - statsFt.Width - 20), 14));

            // Edges
            var placedEdgeLabels = new List<Rect>();
            foreach (GraphEdge edge in visibleEdges)
            {
                if (!nodeMap.ContainsKey(edge.SourceId) || !nodeMap.ContainsKey(edge.TargetId)) continue;
                Point pa = (positions.TryGetValue(edge.SourceId, out Point rawA) ? rawA : new Point()) +
                    new Vector(shiftX, shiftY);
                Point pb = (positions.TryGetValue(edge.TargetId, out Point rawB) ? rawB : new Point()) +
                    new Vector(shiftX, shiftY);
                Geometry geometry = BuildEdgeGeometry(edge, pa, pb, edgeOffsets, out Point labelCenter);
                Pen pen = GraphSurface.PenForEdge(edge, state: 0);
                dc.DrawGeometry(null, pen, geometry);
                DrawArrow(dc, geometry, pen);
                if (!string.IsNullOrWhiteSpace(edge.FieldName))
                {
                    DrawPillLabel(dc, edge.FieldName, labelCenter, 10, MutedBrush, placedEdgeLabels);
                }
            }

            // Nodes
            foreach (GraphNode node in visibleNodes)
            {
                Point p = (positions.TryGetValue(node.CardId, out Point raw) ? raw : new Point()) +
                    new Vector(shiftX, shiftY);
                Point center = new(p.X + NodeRadius, p.Y + NodeRadius);
                Color fillColor = nodeColor(node);
                var fill = new SolidColorBrush(fillColor);
                fill.Freeze();
                var border = new SolidColorBrush(Color.FromRgb(
                    (byte)Math.Max(0, fillColor.R - 46),
                    (byte)Math.Max(0, fillColor.G - 46),
                    (byte)Math.Max(0, fillColor.B - 46)));
                border.Freeze();
                var borderPen = new Pen(border, 1.5);
                borderPen.Freeze();
                dc.DrawEllipse(fill, borderPen, center, NodeRadius, NodeRadius);

                string nodeTitle = string.IsNullOrWhiteSpace(node.Title) ? "—" : node.Title;
                FormattedText nameFt = MakeText(nodeTitle, 11, InkBrush, FontWeights.SemiBold);
                var rect = new Rect(
                    center.X - nameFt.Width / 2 - 4,
                    p.Y + NodeSize + 3,
                    nameFt.Width + 8,
                    nameFt.Height + 2);
                dc.DrawRoundedRectangle(LabelBgBrush, null, rect, 3, 3);
                dc.DrawText(nameFt, new Point(center.X - nameFt.Width / 2, rect.Y + 1));
            }

            // Bottom legend
            DrawLegend(dc, visibleNodes, logicalWidth, logicalHeight - LegendHeight + 8);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static void ExportPng(
        string filePath,
        string title,
        IReadOnlyList<GraphNode> visibleNodes,
        IReadOnlyList<GraphEdge> visibleEdges,
        IReadOnlyDictionary<Guid, Point> positions,
        IReadOnlyDictionary<GraphEdgeKey, double> edgeOffsets,
        Func<GraphNode, Color> nodeColor,
        double scale = 2.0)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Target file path is required.", nameof(filePath));

        BitmapSource bitmap = RenderGraphBitmap(
            title, visibleNodes, visibleEdges, positions, edgeOffsets, nodeColor, scale);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        string fullPath = Path.GetFullPath(filePath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                encoder.Save(stream);
                stream.Flush(true);
            }
            File.Move(temp, fullPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    private static void DrawLegend(DrawingContext dc, IReadOnlyList<GraphNode> nodes, double width, double y)
    {
        double x = 20;
        var factions = nodes
            .Select(n => n.Faction)
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(6)
            .ToList();

        foreach (string faction in factions)
        {
            (byte R, byte G, byte B) rgb = CharacterModel.FactionRgb(faction);
            var brush = FrozenBrush(rgb.R, rgb.G, rgb.B);
            dc.DrawEllipse(brush, null, new Point(x + 5, y + 9), 4.5, 4.5);
            FormattedText ft = MakeText(faction, 10, MutedBrush, FontWeights.Normal);
            dc.DrawText(ft, new Point(x + 13, y + 2));
            x += 13 + ft.Width + 12;
            if (x > width * 0.55) break;
        }

        double rightX = width - 20;
        foreach (RelationCategory cat in Enum.GetValues<RelationCategory>().Reverse())
        {
            (byte R, byte G, byte B) rgb = CharacterModel.CategoryRgb(cat);
            var brush = FrozenBrush(rgb.R, rgb.G, rgb.B);
            FormattedText ft = MakeText(CharacterModel.CategoryLabel(cat), 10, MutedBrush, FontWeights.Normal);
            rightX -= ft.Width;
            if (rightX < x + 30) break;
            dc.DrawText(ft, new Point(rightX, y + 2));
            rightX -= 14;
            dc.DrawLine(new Pen(brush, 2.2), new Point(rightX, y + 9), new Point(rightX + 10, y + 9));
            rightX -= 12;
        }
    }

    private static Geometry BuildEdgeGeometry(
        GraphEdge edge, Point pa, Point pb,
        IReadOnlyDictionary<GraphEdgeKey, double> offsets, out Point label)
    {
        Point ca = new(pa.X + NodeRadius, pa.Y + NodeRadius);
        Point cb = new(pb.X + NodeRadius, pb.Y + NodeRadius);
        var figure = new PathFigure { IsClosed = false, IsFilled = false };

        if (edge.IsSelfLoop)
        {
            double radius = NodeRadius + 2;
            Point start = new(ca.X + radius * 0.7, ca.Y - radius * 0.7);
            Point end = new(ca.X - radius * 0.7, ca.Y - radius * 0.7);
            Point c1 = new(ca.X + radius + 30, ca.Y - radius - 6);
            Point c2 = new(ca.X - radius - 30, ca.Y - radius - 6);
            figure.StartPoint = start;
            figure.Segments.Add(new BezierSegment(c1, c2, end, true));
            label = Cubic(start, c1, c2, end, 0.5);
        }
        else
        {
            Vector direction = cb - ca;
            if (direction.Length < 0.01) direction = new Vector(1, 0);
            direction.Normalize();
            Point start = ca + direction * (NodeRadius + 2);
            Point end = cb - direction * (NodeRadius + 2);
            double offset = offsets.TryGetValue(edge.Key, out double value) ? value : 0;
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

    private static void DrawArrow(DrawingContext dc, Geometry geometry, Pen pen)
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

    private static void DrawPillLabel(
        DrawingContext dc, string text, Point center, double size, Brush brush, List<Rect> placed)
    {
        FormattedText ft = MakeText(text, size, brush, FontWeights.Normal);
        double width = ft.Width + 8;
        double height = ft.Height + 2;
        foreach (double shift in new[] { 0.0, 14, -14, 28, -28 })
        {
            var rect = new Rect(center.X - width / 2, center.Y - height / 2 + shift, width, height);
            if (placed.Any(other => other.IntersectsWith(rect))) continue;
            placed.Add(rect);
            dc.DrawRoundedRectangle(LabelBgBrush, null, rect, 3, 3);
            dc.DrawText(ft, new Point(center.X - ft.Width / 2, rect.Y + 1));
            return;
        }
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

    private static FormattedText MakeText(string text, double size, Brush brush, FontWeight weight)
    {
        var typeface = new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, weight, FontStretches.Normal);
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, size, brush, 1.0);
    }

    private static Brush FrozenBrush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(byte r, byte g, byte b, double thickness)
    {
        var pen = new Pen(FrozenBrush(r, g, b), thickness);
        pen.Freeze();
        return pen;
    }
}
