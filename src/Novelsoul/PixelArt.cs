using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novelsoul;

/// <summary>
/// Draws the small character-matrix pictures. Every pixel is an axis-aligned rectangle, so the art
/// stays crisp at any zoom and never samples a texture (the WPF equivalent of nearest-neighbour).
/// </summary>
public static class PixelArt
{
    private static readonly Dictionary<char, Color> Palette = new()
    {
        ['K'] = Color.FromRgb(0x23, 0x2D, 0x25),
        ['w'] = Color.FromRgb(0xFF, 0xFD, 0xF8),
        ['r'] = Color.FromRgb(0xB4, 0x5A, 0x4A),
        ['R'] = Color.FromRgb(0x8E, 0x40, 0x34),
        ['g'] = Color.FromRgb(0xCF, 0xE0, 0xCD),
        ['G'] = Color.FromRgb(0x9D, 0xBE, 0x9A),
        ['t'] = Color.FromRgb(0x6B, 0x4F, 0x3A),
        ['T'] = Color.FromRgb(0x4E, 0x3A, 0x2B),
        ['l'] = Color.FromRgb(0x6E, 0x9E, 0x72),
        ['L'] = Color.FromRgb(0x4F, 0x7F, 0x58),
        ['s'] = Color.FromRgb(0xC9, 0xC2, 0xB4),
        ['S'] = Color.FromRgb(0xA7, 0x9E, 0x8C),
        ['b'] = Color.FromRgb(0xA9, 0xD3, 0xE0),
        ['B'] = Color.FromRgb(0x6F, 0xA9, 0xBE),
        ['y'] = Color.FromRgb(0xF1, 0xE4, 0xC3),
        ['h'] = Color.FromRgb(0x8A, 0x6A, 0x4B),
        ['H'] = Color.FromRgb(0x5E, 0x46, 0x32),
        ['f'] = Color.FromRgb(0xD9, 0xD2, 0xC5),
        ['F'] = Color.FromRgb(0xBD, 0xB4, 0xA4),
        ['c'] = Color.FromRgb(0xED, 0xF2, 0xF4)
    };

    private static readonly Dictionary<char, Brush> Brushes = Palette.ToDictionary(
        pair => pair.Key,
        pair =>
        {
            var brush = new SolidColorBrush(pair.Value);
            brush.Freeze();
            return (Brush)brush;
        });

    public static void Draw(DrawingContext dc, IReadOnlyList<string> rows, Rect rect, double opacity = 1)
    {
        if (rows.Count == 0) return;
        int height = rows.Count, width = rows.Max(row => row.Length);
        double cellWidth = rect.Width / width, cellHeight = rect.Height / height;
        dc.PushOpacity(opacity);
        for (int row = 0; row < height; row++)
        {
            string line = rows[row];
            for (int column = 0; column < line.Length; column++)
            {
                if (!Brushes.TryGetValue(line[column], out Brush? brush)) continue;
                // The small overlap hides DIP rounding seams without introducing a stroke.
                dc.DrawRectangle(brush, null, new Rect(
                    rect.Left + column * cellWidth, rect.Top + row * cellHeight,
                    cellWidth + 0.4, cellHeight + 0.4));
            }
        }
        dc.Pop();
    }

    public static BitmapSource Thumbnail(IReadOnlyList<string> rows, int size)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
            Draw(dc, rows, new Rect(0, 0, size, size));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
