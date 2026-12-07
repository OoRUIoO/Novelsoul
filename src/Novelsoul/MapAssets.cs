using static Novelsoul.Localization;

namespace Novelsoul;

public enum MapAssetKind
{
    Place,
    Terrain
}

/// <summary>
/// One first-party pixel asset. Place assets become ordinary <see cref="MapMarker"/> data; terrain
/// assets are cell stamps that paint the editable terrain layer. Assets live in code, so book JSON
/// only stores the resulting marker or cells and never a file path.
/// </summary>
public sealed class MapAsset
{
    public required string Id { get; init; }
    public required MapAssetKind Kind { get; init; }
    public MapMarkerKind MarkerKind { get; init; } = MapMarkerKind.Village;
    public required string NameKey { get; init; }
    public required IReadOnlyList<string> Pixels { get; init; }

    /// <summary>Optional cell mask for terrain stamps; '#' is part of the stamp.</summary>
    public IReadOnlyList<string>? Mask { get; init; }

    public string DisplayName => T(NameKey);

    public bool IsTerrain => Kind == MapAssetKind.Terrain;
}

/// <summary>
/// The small built-in asset catalogue. Every picture is an original character matrix in
/// <see cref="PixelArt"/>'s palette; no external texture is loaded or referenced.
/// </summary>
public static class MapAssets
{
    public const string DragFormat = "Novelsoul.MapAsset";

    public static IReadOnlyList<MapAsset> All { get; } = new[]
    {
        Place("village", MapMarkerKind.Village, "Asset.Village", new[]
        {
            "............",
            ".....rr.....",
            "....rRRr....",
            "...rrRRrr...",
            "..rrrrrrrr..",
            "..KwwwwwwK..",
            "..KwKKKKwK..",
            "..KwwwwwwK..",
            "..KwwKKwwK..",
            "..KwwKKwwK..",
            "..KKKKKKKK..",
            "............"
        }),
        Place("city", MapMarkerKind.City, "Asset.City", new[]
        {
            "............",
            "...KK..KK...",
            "..KssKKssK..",
            "..KsSKKSsK..",
            "..KsSKKSsK..",
            "..KssKKssK..",
            ".KKKKKKKKKK.",
            ".KwwwwwwwwK.",
            ".KwKKwwKKwK.",
            ".KwwwwwwwwK.",
            ".KKKKKKKKKK.",
            "............"
        }),
        Place("mountain", MapMarkerKind.Mountain, "Asset.Mountain", new[]
        {
            ".....KK.....",
            "....KccK....",
            "...KccccK...",
            "...KccccK...",
            "..KcFFFFcK..",
            "..KFFFFFFK..",
            ".KFFssssFFK.",
            ".KFssssssFK.",
            "KFFssssssFFK",
            "KKKKKKKKKKKK",
            "............",
            "............"
        }),
        Place("forest", MapMarkerKind.Forest, "Asset.Forest", new[]
        {
            ".....l......",
            "....lLl.....",
            "...llLll....",
            "....ltl.....",
            ".....t......",
            "...l.l.l....",
            "..lLl.lLl...",
            "..llLltll...",
            ".....t......",
            "...l.l.l....",
            "..lLl.lLl...",
            "..lltllll..."
        }),
        Place("harbor", MapMarkerKind.Port, "Asset.Harbor", new[]
        {
            ".....K......",
            "....KcK.....",
            "....KcK.....",
            "...KccK.....",
            "...KccK.....",
            "..KKKKKK....",
            "..KhhhhhK...",
            "..KhhhhhK...",
            "...KhhhK....",
            "....KKK.....",
            "....bbb.....",
            "..bbbbbbb..."
        }),
        Terrain("lake", "Asset.Lake", new[]
        {
            "............",
            "....bbbb....",
            "..bbbbbbbb..",
            ".bbbbBBbbbb.",
            ".bbbBBBBbbb.",
            "bbbbBBBBbbbb",
            "bbbbBBBBbbbb",
            ".bbbBBBBbbb.",
            ".bbbbBBbbbb.",
            "..bbbbbbbb..",
            "....bbbb....",
            "............"
        }, new[]
        {
            "..#####..",
            ".#######.",
            "#########",
            "#########",
            "#########",
            "#########",
            "#########",
            ".#######.",
            "..#####.."
        }),
        Terrain("river-straight", "Asset.RiverStraight", new[]
        {
            ".....bb.....",
            ".....bb.....",
            "....bBBb....",
            "....bBBb....",
            ".....bb.....",
            ".....bb.....",
            "....bBBb....",
            "....bBBb....",
            ".....bb.....",
            ".....bb.....",
            "....bBBb....",
            "....bBBb...."
        }, new[]
        {
            ".#.",
            ".#.",
            ".#.",
            ".#.",
            ".#.",
            ".#.",
            ".#.",
            ".#.",
            ".#."
        }),
        Terrain("river-bend", "Asset.RiverBend", new[]
        {
            "............",
            "...bb.......",
            "...bb.......",
            "...bb.......",
            "...bbbbbb...",
            "......bb....",
            "......bb....",
            "......bb....",
            "......bb....",
            "......bb....",
            "............",
            "............"
        }, new[]
        {
            ".###.....",
            "...#.....",
            "...#.....",
            "...#.....",
            "...####..",
            ".......#.",
            ".......#.",
            ".......#.",
            ".......#."
        }),
        Terrain("river-fork", "Asset.RiverFork", new[]
        {
            "............",
            ".bb......bb.",
            ".bb......bb.",
            ".bb......bb.",
            "..bb....bb..",
            "...bbbbbb...",
            ".....bb.....",
            ".....bb.....",
            ".....bb.....",
            ".....bb.....",
            ".....bb.....",
            ".....bb....."
        }, new[]
        {
            ".##...##.",
            "..#...#..",
            "..#...#..",
            "..#...#..",
            "...###...",
            "....#....",
            "....#....",
            "....#....",
            "....#...."
        })
    };

    public static MapAsset? Find(string id) => All.FirstOrDefault(asset => asset.Id == id);

    /// <summary>The place asset used by a built-in marker kind, or null for Cave/Custom.</summary>
    public static MapAsset? ForMarker(MapMarkerKind kind) =>
        All.FirstOrDefault(asset => !asset.IsTerrain && asset.MarkerKind == kind);

    private static MapAsset Place(string id, MapMarkerKind kind, string nameKey, string[] pixels) => new()
    {
        Id = id,
        Kind = MapAssetKind.Place,
        MarkerKind = kind,
        NameKey = nameKey,
        Pixels = pixels
    };

    private static MapAsset Terrain(string id, string nameKey, string[] pixels, string[] mask) => new()
    {
        Id = id,
        Kind = MapAssetKind.Terrain,
        NameKey = nameKey,
        Pixels = pixels,
        Mask = mask
    };

    /// <summary>Rotates a rectangular mask clockwise by 90° per turn.</summary>
    public static bool[,] Rotate(bool[,] mask, int turns)
    {
        int height = mask.GetLength(0), width = mask.GetLength(1);
        turns = ((turns % 4) + 4) % 4;
        bool[,] current = mask;
        for (int turn = 0; turn < turns; turn++)
        {
            var rotated = new bool[width, height];
            for (int row = 0; row < height; row++)
            for (int column = 0; column < width; column++)
                rotated[column, height - 1 - row] = current[row, column];
            current = rotated;
            (height, width) = (width, height);
        }
        return current;
    }

    /// <summary>Cells covered by a stamp when its centre is placed on the given cell.</summary>
    public static IEnumerable<(int Column, int Row)> Footprint(MapAsset asset, int centerColumn, int centerRow, int turns)
    {
        if (asset.Mask is not { } rows) yield break;
        var mask = new bool[rows.Count, rows[0].Length];
        for (int row = 0; row < rows.Count; row++)
        for (int column = 0; column < rows[row].Length; column++)
            mask[row, column] = rows[row][column] == '#';
        mask = Rotate(mask, turns);
        int height = mask.GetLength(0), width = mask.GetLength(1);
        for (int row = 0; row < height; row++)
        for (int column = 0; column < width; column++)
        {
            if (!mask[row, column]) continue;
            yield return (centerColumn + column - width / 2, centerRow + row - height / 2);
        }
    }
}
