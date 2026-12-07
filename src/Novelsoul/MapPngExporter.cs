using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novelsoul;

/// <summary>
/// Off-screen renderer for pixel maps and map templates. Produces crisp nearest-neighbour
/// thumbnails for the template browser as well as high-resolution PNG exports.
/// </summary>
public static class MapPngExporter
{
    private static readonly Brush PaperBrush = Frozen(0xFF, 0xFD, 0xF8);
    private static readonly Brush DefaultGrass = Frozen(0xDD, 0xE8, 0xD8);
    private static readonly Brush DefaultWater = Frozen(0xCF, 0xE0, 0xE4);
    private static readonly Pen BorderPen = FrozenPen(0x8A, 0x96, 0x8B, 1.0);

    public static BitmapSource RenderMapBitmap(NovelMap? map, int targetPixels = 1024, bool drawMarkers = true, bool showLabels = true)
    {
        int size = Math.Clamp(targetPixels, 64, 4096);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);

        using (var dc = visual.RenderOpen())
        {
            var plot = new Rect(0, 0, size, size);
            dc.DrawRectangle(PaperBrush, null, plot);

            var terrain = map?.Terrain;
            if (terrain == null || TerrainRules.Problem(terrain) != null)
            {
                dc.DrawRectangle(DefaultGrass, null, plot);
                var river = new StreamGeometry();
                using (var ctx = river.Open())
                {
                    ctx.BeginFigure(new Point(0, size * 0.68), false, false);
                    ctx.BezierTo(new Point(size * 0.3, size * 0.52),
                        new Point(size * 0.58, size * 0.86),
                        new Point(size, size * 0.58), true, false);
                }
                river.Freeze();
                dc.DrawGeometry(null, new Pen(DefaultWater, Math.Max(2, size * 0.014)), river);
            }
            else if (MapSurface.BuildTerrainDrawing(terrain) is { } drawing)
            {
                dc.PushTransform(new ScaleTransform((double)size / terrain.Width, (double)size / terrain.Height));
                dc.DrawDrawing(drawing);
                dc.Pop();
            }

            dc.DrawRectangle(null, BorderPen, new Rect(0.5, 0.5, Math.Max(1, size - 1), Math.Max(1, size - 1)));

            if (drawMarkers && map?.Markers != null)
            {
                double scale = Math.Clamp(size / 360.0, 0.55, 2.8);
                foreach (var marker in map.Markers)
                {
                    var center = new Point(Math.Clamp(marker.X, 0, 1) * size, Math.Clamp(marker.Y, 0, 1) * size);
                    MapSurface.DrawMarkerAt(dc, marker, center, scale, selected: false, dpi: 1.0, showLabel: showLabels);
                }
            }
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapSource RenderTemplateThumbnail(MapTemplate template, int targetPixels = 220)
    {
        ArgumentNullException.ThrowIfNull(template);
        var previewMap = new NovelMap
        {
            Id = template.Id,
            Terrain = template.Terrain,
            Markers = template.Markers
        };
        return RenderMapBitmap(previewMap, targetPixels, drawMarkers: true, showLabels: targetPixels >= 160);
    }

    public static void ExportPng(NovelMap map, string filePath, int targetPixels = 1024)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Target file path is required.", nameof(filePath));

        var bitmap = RenderMapBitmap(map, targetPixels, drawMarkers: true, showLabels: true);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        string? dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                encoder.Save(stream);
                stream.Flush(true);
            }
            File.Move(temp, filePath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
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
