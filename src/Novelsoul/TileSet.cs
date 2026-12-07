using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Novelsoul;

/// <summary>
/// The map's original pixel art. Every tile and marker is a 16x16 character matrix authored for
/// this project; no external image, font, or game asset is loaded. Tiles are cached once as frozen
/// 16x16 bitmaps and tiled with nearest-neighbour sampling when the map is zoomed.
/// </summary>
public static class TileSet
{
    public const int PixelSize = 16;

    public const string Grass = "grass";
    public const string Water = "water";
    public const string Sand = "sand";
    public const string MudRoad = "mud-road";
    public const string Rock = "rock";
    public const string Forest = "forest";
    public const string Building = "building";
    public const string Snow = "snow";

    public const string RoadStraight = "road-straight";
    public const string RoadCurve = "road-curve";
    public const string RoadT = "road-t";
    public const string RoadCross = "road-cross";
    public const string RoadEnd = "road-end";

    public const string ShoreNorth = "shore-n";
    public const string ShoreEast = "shore-e";
    public const string ShoreSouth = "shore-s";
    public const string ShoreWest = "shore-w";

    public const string MarkerVillage = "marker-village";
    public const string MarkerCity = "marker-city";
    public const string MarkerMountain = "marker-mountain";
    public const string MarkerForest = "marker-forest";
    public const string MarkerHarbour = "marker-harbour";
    public const string MarkerCave = "marker-cave";
    public const string MarkerRegion = "marker-region";
    public const string MarkerSect = "marker-sect";
    public const string MarkerSecretRealm = "marker-secret-realm";
    public const string MarkerRuins = "marker-ruins";

    private static readonly Dictionary<char, Color> Palette = new()
    {
        ['K'] = Hex(0x1F, 0x2A, 0x23), // ink outline
        ['w'] = Hex(0xFF, 0xFD, 0xF8), // white / sail
        ['g'] = Hex(0xA9, 0xC9, 0x8F), // grass
        ['G'] = Hex(0x8D, 0xB8, 0x78),
        ['h'] = Hex(0x6F, 0x9C, 0x61),
        ['b'] = Hex(0x9A, 0xCB, 0xDA), // shallow water
        ['B'] = Hex(0x6F, 0xAE, 0xC2),
        ['C'] = Hex(0x4E, 0x8B, 0xA3),
        ['y'] = Hex(0xF1, 0xE4, 0xC3), // sand
        ['Y'] = Hex(0xDC, 0xC5, 0x8F),
        ['T'] = Hex(0xA9, 0x81, 0x58), // trodden mud road
        ['t'] = Hex(0x7B, 0x5B, 0x3D),
        ['r'] = Hex(0x6A, 0x4B, 0x33),
        ['s'] = Hex(0xC9, 0xC2, 0xB4), // rock
        ['S'] = Hex(0xA7, 0x9E, 0x8C),
        ['f'] = Hex(0xE4, 0xE0, 0xD5),
        ['p'] = Hex(0xB4, 0x5A, 0x4A), // roofs
        ['P'] = Hex(0x8E, 0x40, 0x34),
        ['x'] = Hex(0xD8, 0xB4, 0x7A), // walls
        ['X'] = Hex(0xA7, 0x7B, 0x45),
        ['n'] = Hex(0x3C, 0x5A, 0x6B), // navy hull
        ['N'] = Hex(0x26, 0x3E, 0x4C),
        ['o'] = Hex(0xD0, 0x8A, 0x3E), // gold
        ['O'] = Hex(0x9C, 0x5F, 0x23),
        ['e'] = Hex(0x4F, 0x7F, 0x58), // leaves
        ['E'] = Hex(0x35, 0x6B, 0x45),
        ['u'] = Hex(0x6B, 0x58, 0x44), // trunks
        ['c'] = Hex(0xED, 0xF2, 0xF4)  // snow / foam
    };

    private static readonly Dictionary<char, Brush> Brushes = Palette.ToDictionary(
        pair => pair.Key, pair => FrozenBrush(pair.Value));

    private static readonly List<TileArt> AllTiles = new();
    private static readonly Dictionary<string, TileArt> ByKey = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, BitmapSource> BitmapCache = new(StringComparer.OrdinalIgnoreCase);

    static TileSet()
    {
        BuildGround();
        BuildRoads();
        BuildShore();
        BuildMarkers();
    }

    public static IReadOnlyList<TileArt> All => AllTiles;

    public static IEnumerable<TileArt> OfFamily(string family) =>
        AllTiles.Where(tile => string.Equals(tile.Family, family, StringComparison.OrdinalIgnoreCase));

    public static TileArt? Find(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (ByKey.TryGetValue(key, out var tile)) return tile;
        return ByKey.TryGetValue(key + ":0", out tile) ? tile : null;
    }

    /// <summary>Maps an author definition to one of the built-in ground keys, or null for custom colours.</summary>
    public static string? ResolveBase(TerrainDefinition? definition)
    {
        if (definition == null) return null;
        string? key = NormalizeAssetKey(definition.AssetKey);
        if (key != null) return key;

        string name = (definition.Name ?? "").ToLowerInvariant();
        if (ContainsAny(name, "路", "道", "road", "path", "street", "trail", "mud", "dirt"))
            return MudRoad;
        if (ContainsAny(name, "水", "海", "河", "湖", "江", "water", "sea", "river", "lake", "ocean", "coast"))
            return Water;
        if (ContainsAny(name, "沙", "砂", "sand", "beach", "desert", "dune"))
            return Sand;
        if (ContainsAny(name, "林", "森", "树", "forest", "wood", "tree", "jungle"))
            return Forest;
        if (ContainsAny(name, "城", "镇", "屋", "房", "墙", "建筑", "building", "town", "city", "wall", "castle"))
            return Building;
        if (ContainsAny(name, "雪", "冰", "霜", "snow", "ice", "frost", "glacier"))
            return Snow;
        if (ContainsAny(name, "山", "岩", "石", "rock", "stone", "mountain", "cliff", "peak"))
            return Rock;
        if (ContainsAny(name, "草", "绿", "土", "地", "陸", "grass", "land", "meadow", "field", "plain"))
            return Grass;

        if (!TerrainColors.IsValid(definition.Color)) return null;
        var (r, g, b) = TerrainColors.Rgb(definition.Color);
        if (b > r + 12 && b >= g - 6) return Water;
        if (g > r + 8 && g > b + 8) return Grass;
        if (r > b + 24 && g > b + 8 && r > g + 12 && r < 210) return MudRoad;
        if (r > b + 18 && g > b + 6) return Sand;
        if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 26) return Rock;
        return null;
    }

    private static string? NormalizeAssetKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return key.Trim().ToLowerInvariant() switch
        {
            "grass" or "grassland" or "meadow" or "field" => Grass,
            "water" or "sea" or "river" or "lake" or "ocean" => Water,
            "sand" or "beach" or "desert" => Sand,
            "mud-road" or "mud" or "road" or "path" or "dirt-road" => MudRoad,
            "rock" or "stone" or "mountain" or "cliff" => Rock,
            "forest" or "wood" or "woods" or "tree" or "jungle" => Forest,
            "building" or "town" or "city" or "wall" or "castle" => Building,
            "snow" or "ice" or "frost" => Snow,
            _ => null
        };
    }

    /// <summary>
    /// Chooses the road tile key from four-neighbour connectivity. The returned key bakes in the
    /// quarter-turn so rendering stays a single cached bitmap lookup.
    /// </summary>
    public static string RoadKey(bool north, bool east, bool south, bool west)
    {
        int count = (north ? 1 : 0) + (east ? 1 : 0) + (south ? 1 : 0) + (west ? 1 : 0);
        if (count >= 4) return RoadCross + ":0";
        if (count == 3)
        {
            int turn = !west ? 0 : !north ? 1 : !east ? 2 : 3;
            return RoadT + ":" + turn;
        }
        if (count == 2)
        {
            if (north && south) return RoadStraight + ":0";
            if (east && west) return RoadStraight + ":1";
            if (north && east) return RoadCurve + ":0";
            if (east && south) return RoadCurve + ":1";
            if (south && west) return RoadCurve + ":2";
            return RoadCurve + ":3";
        }
        if (count == 1)
        {
            int turn = north ? 0 : east ? 1 : south ? 2 : 3;
            return RoadEnd + ":" + turn;
        }
        return RoadStraight + ":0";
    }

    public static string ShoreKey(char side) => char.ToLowerInvariant(side) switch
    {
        'n' => ShoreNorth,
        'e' => ShoreEast,
        's' => ShoreSouth,
        _ => ShoreWest
    };

    public static string? MarkerKey(MapMarkerKind kind) => kind switch
    {
        MapMarkerKind.Village => MarkerVillage,
        MapMarkerKind.City => MarkerCity,
        MapMarkerKind.Mountain => MarkerMountain,
        MapMarkerKind.Forest => MarkerForest,
        MapMarkerKind.Port => MarkerHarbour,
        MapMarkerKind.Cave => MarkerCave,
        MapMarkerKind.Region => MarkerRegion,
        MapMarkerKind.Sect => MarkerSect,
        MapMarkerKind.SecretRealm => MarkerSecretRealm,
        MapMarkerKind.Ruins => MarkerRuins,
        _ => null
    };

    public static BitmapSource Bitmap(string key)
    {
        lock (BitmapCache)
        {
            if (BitmapCache.TryGetValue(key, out var cached)) return cached;
            var tile = Find(key) ?? throw new ArgumentException("Unknown tile: " + key, nameof(key));
            var bitmap = RenderPixels(tile.Rows, PixelSize);
            BitmapCache[key] = bitmap;
            return bitmap;
        }
    }

    public static BitmapSource Thumbnail(string key, int size)
    {
        var tile = Find(key) ?? throw new ArgumentException("Unknown tile: " + key, nameof(key));
        return RenderPixels(tile.Rows, Math.Max(8, size));
    }

    public static BitmapSource MarkerThumbnail(MapMarkerKind kind, int size)
    {
        if (MarkerKey(kind) is { } key) return Thumbnail(key, size);
        return RenderPixels(new[] { "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "................", "................" }, size);
    }

    /// <summary>Draws one cached tile (or marker) into a rectangle without smoothing.</summary>
    public static void Draw(DrawingContext dc, string key, Rect rect)
    {
        if (Find(key) != null) dc.DrawImage(Bitmap(key), rect);
    }

    private static void BuildGround()
    {
        Add(Grass, "ground", new[]
        {
            "gggggggggggggggg",
            "gghggggggggghggg",
            "gggggggggggggggg",
            "ggggggGggggggggg",
            "ghgggggggggggggg",
            "gggggggggggghggg",
            "gggggggggggggggg",
            "gggggggghggggggg",
            "gggggggggggggggg",
            "ggghgggggggggggg",
            "gggggggggggggggg",
            "ggggggggggGggggg",
            "gggggggggggggggg",
            "gghggggggggghggg",
            "gggggggggggggggg",
            "gggggggggggggggg"
        });
        Add(Water, "ground", new[]
        {
            "bbbbbbbbbbbbbbbb",
            "bbwwwbbbbbbbwwbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbwwwbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bwwbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbwwwbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbwwwbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbbb"
        });
        Add(Sand, "ground", new[]
        {
            "yyyyyyyyyyyyyyyy",
            "yyyYyyyyyyyyYyyy",
            "yyyyyyyyyyyyyyyy",
            "yyyyyyyyyyYyyyyy",
            "yYyyyyyyyyyyyyyy",
            "yyyyyyyyyyyyyyyy",
            "yyyyyyyYyyyyyyyy",
            "yyyyyyyyyyyyyyyy",
            "yyyYyyyyyyyyyyyy",
            "yyyyyyyyyyyyYyyy",
            "yyyyyyyyyyyyyyyy",
            "yYyyyyyyyyyyyyyy",
            "yyyyyyyyYyyyyyyy",
            "yyyyyyyyyyyyyyyy",
            "yyyyyyyyyyyyyyYy",
            "yyyyyyyyyyyyyyyy"
        });
        Add(MudRoad, "ground", new[]
        {
            "TTTTTTTTTTTTTTTT",
            "TtTTTTTtTTTTTTTT",
            "TTTTTTTTTTTTtTTT",
            "TTTtTTTTTTTTTTTT",
            "TTTTTTTTTtTTTTTT",
            "TtTTTTTTTTTTTTTT",
            "TTTTTtTTTTTTTTTT",
            "TTTTTTTTTTTTTTtT",
            "TTTTTTTTTtTTTTTT",
            "TtTTTTTTTTTTTTTT",
            "TTTTTTTtTTTTTTTT",
            "TTTTTTTTTTTTtTTT",
            "TTTTtTTTTTTTTTTT",
            "TTTTTTTTTTtTTTTT",
            "TtTTTTTTTTTTTTTT",
            "TTTTTTTTTTTTTTTT"
        });
        Add(Rock, "ground", new[]
        {
            "ssssssssssssssss",
            "sssSssssssfsssss",
            "ssssssSsssssssss",
            "sSsssssssssSssss",
            "ssssssssssssssss",
            "ssfsssssssssssss",
            "sssssssSssssssss",
            "sssssssssssssfss",
            "sssSssssssssssss",
            "ssssssssssSsssss",
            "ssssssssssssssss",
            "sSsssssfssssssss",
            "ssssssssssssSsss",
            "ssssssssssssssss",
            "ssssSsssssssssss",
            "ssssssssssssssss"
        });
        Add(Forest, "ground", new[]
        {
            "ggggeegggggeeggg",
            "gggeEEeggggeEEeg",
            "ggeEEEEeggeEEEEe",
            "ggeEEEEeggeEEEEe",
            "gggeuueggggeuueg",
            "gggguugggggguugg",
            "geeggggggeeggggg",
            "eEEeggggeEEegggg",
            "EEEEegggeEEEeggg",
            "EEEEegggeEEEeggg",
            "euuegggggeuueggg",
            "guuggggggguugggg",
            "ggggggeegggggggg",
            "gggggeEEeggggggg",
            "gggggeEEEegggggg",
            "gggggguugggggggg"
        });
        Add(Building, "ground", new[]
        {
            "sSsSsSsSsSsSsSsS",
            "sKKppppKKsSsSsSs",
            "KppppppppKssssss",
            "KPPPPPPPPKsKKssS",
            "KxxxxxxxxKKppKss",
            "KxKKxxKKxKpPPpKs",
            "KxxxxxxxxKxxxxKs",
            "KKKKKKKKKKxKKxKs",
            "SsSsSsSsSKKKKKKs",
            "sKKssSsSsSsSsSsS",
            "KppKssKKppppKKss",
            "KpPKsKppppppppKs",
            "KxxKsKPPPPPPPPKs",
            "KxxKsKxxxxxxxxKs",
            "KKKKsKKKKKKKKKKs",
            "SsSsSsSsSsSsSsSs"
        });
        Add(Snow, "ground", new[]
        {
            "cccccccccccccccc",
            "ccwccccccbcccccc",
            "cccccccccccccccc",
            "ccccccwccccccwcc",
            "cbcccccccccccccc",
            "cccccccccccccccc",
            "ccccwccccccbcccc",
            "cccccccccccccccc",
            "cccbccccccwccccc",
            "cccccccccccccccc",
            "ccccccwccccccccc",
            "ccccccccccccbccc",
            "cwcccccccccccccc",
            "ccccccccwccccccc",
            "ccccbccccccccwcc",
            "cccccccccccccccc"
        });
    }

    private static void BuildRoads()
    {
        string[] vertical =
        {
            "gggggtTTTTtggggg",
            "gghggtTttTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtghggg",
            "ghgggtTTTTtggggg",
            "gggggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg",
            "gggggtTTTTtggggg",
            "gghggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg",
            "gggggtTTTTtggggg",
            "ghgggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg"
        };
        string[] end =
        {
            "gggggtTTTTtggggg",
            "gghggtTttTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtghggg",
            "ghgggtTTTTtggggg",
            "gggggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg",
            "gggggtTTTTtggggg",
            "gggggttttttggggg",
            "gggggggggggggggg",
            "gghggggggggghggg",
            "gggggggghggggggg",
            "gggggggggggggggg",
            "ggghgggggggghggg",
            "gggggggggggggggg"
        };
        string[] curve =
        {
            "gggggtTTTTtggggg",
            "gghggtTttTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtghggg",
            "ghgggtTTTTtggggg",
            "gggggtTtTTtggggg",
            "gggggtTTTTTTTTTT",
            "gggggtTTTttTTTTT",
            "gggggtTTTTTTTttT",
            "gggggttttttttttt",
            "gggggggggggggggg",
            "ggghgggggggggggg",
            "gggggggggghggggg",
            "gggggggggggggggg",
            "gghggggggggghggg",
            "gggggggggggggggg"
        };
        string[] tee =
        {
            "gggggtTTTTtggggg",
            "gghggtTttTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtghggg",
            "ghgggtTTTTtggggg",
            "gggggtTtTTtggggg",
            "gggggtTTTTTTTTTT",
            "gggggtTTTttTTTTT",
            "gggggtTTTTTTTttT",
            "gggggttttttttttt",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg",
            "gggggtTTTTtggggg",
            "ghgggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg"
        };
        string[] cross =
        {
            "gggggtTTTTtggggg",
            "gghggtTttTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtghggg",
            "ghgggtTTTTtggggg",
            "gggggtTtTTtggggg",
            "ttttttTTTTTTtttt",
            "TTTTTTTTTTTTTTTT",
            "TTTTTTTTTTTTTTTT",
            "tttttttttttttttt",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg",
            "gggggtTTTTtggggg",
            "ghgggtTtTTtggggg",
            "gggggtTTTTtggggg",
            "gggggtTTtTtggggg"
        };

        for (int turn = 0; turn < 2; turn++) Add(RoadStraight + ":" + turn, "road", Rotate(vertical, turn));
        for (int turn = 0; turn < 4; turn++) Add(RoadCurve + ":" + turn, "road", Rotate(curve, turn));
        for (int turn = 0; turn < 4; turn++) Add(RoadT + ":" + turn, "road", Rotate(tee, turn));
        Add(RoadCross + ":0", "road", cross);
        for (int turn = 0; turn < 4; turn++) Add(RoadEnd + ":" + turn, "road", Rotate(end, turn));
    }

    private static void BuildShore()
    {
        Add(ShoreNorth, "shore", new[]
        {
            "wwwwwwwwwwwwwwww",
            "cccccccccccccccc",
            "bbbbbbbbbbbbbbbb",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................"
        });
        Add(ShoreEast, "shore", new[]
        {
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw",
            ".............bcw"
        });
        Add(ShoreSouth, "shore", new[]
        {
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "................",
            "bbbbbbbbbbbbbbbb",
            "cccccccccccccccc",
            "wwwwwwwwwwwwwwww"
        });
        Add(ShoreWest, "shore", new[]
        {
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb.............",
            "wcb............."
        });
    }

    private static void BuildMarkers()
    {
        Add(MarkerVillage, "marker", new[]
        {
            "................",
            "......KK........",
            ".....KppK.......",
            "....KppppK......",
            "...KppppppK.....",
            "...KPPPPPPK.....",
            "...KxxxxxxK.....",
            "...KxKxxKxK.....",
            "...KxxxxxxK.....",
            "....KKKKKK......",
            "..KKK...........",
            ".KppK...........",
            "KppppK..........",
            "KxxxxK..........",
            "KxKxKxK.........",
            ".KKKKK.........."
        });
        Add(MarkerCity, "marker", new[]
        {
            "................",
            ".......KK.......",
            "......KoK.......",
            "......KKK.......",
            "..KK..KKK..KK...",
            ".KssK.KsK.KssK..",
            ".KssK.KsK.KssK..",
            ".KssKKKKKKKssK..",
            ".KsssssssssssK..",
            ".KssKsssssKssK..",
            ".KssKKKKKKKssK..",
            ".KssK.....KssK..",
            ".KssK.....KssK..",
            ".KKKK.....KKKK..",
            "................",
            "................"
        });
        Add(MarkerMountain, "marker", new[]
        {
            "................",
            "................",
            ".......KK.......",
            "......KccK......",
            ".....KccccK.....",
            "....KccSSccK....",
            "...KccSSSSccK...",
            "..KccSSSSSSccK..",
            ".KccSSSSSSSSccK.",
            "KccSSSSSSSSSSccK",
            "KSSSSSSSSSSSSSSK",
            "KSSSSSSSSSSSSSSK",
            ".KKKKKKKKKKKKKK.",
            "................",
            "................",
            "................"
        });
        Add(MarkerForest, "marker", new[]
        {
            "................",
            ".......K........",
            "......KeK.......",
            ".....KeeeK......",
            "....KeeeeeK.....",
            "...KeeeeeeeK....",
            "......KuK.......",
            "....K..u..K.....",
            "...KeK.u.KeK....",
            "..KeeeKueeeK....",
            ".KeeeeeueeeeK...",
            "......KuK.......",
            "....K..u..K.....",
            "...KeK.u.KeK....",
            "..KeeeKueeeK....",
            "......KKK......."
        });
        Add(MarkerHarbour, "marker", new[]
        {
            "................",
            ".......K........",
            "......KwK.......",
            ".....KwwwK......",
            "....KwwwwwK.....",
            "...KwwwwwwwK....",
            ".......K........",
            ".......K........",
            "....KKKKKKK.....",
            "...KnnnnnnnK....",
            "...KnnnnnnnK....",
            "....KKKKKKK.....",
            "..BbbbbbbbbbB...",
            ".BbbbbbbbbbbbB..",
            "..BBbbbbbbbBB...",
            "................"
        });
        Add(MarkerCave, "marker", new[]
        {
            "................",
            "................",
            "....KKKKKKKK....",
            "..KKSSSSSSSSKK..",
            ".KSSSSSSSSSSSSK.",
            "KSSSSKKKKKKSSSSK",
            "KSSSKKKKKKKKSSSK",
            "KSSKKKKKKKKKKSSK",
            "KSKKKKKKKKKKKKSK",
            "KSKKKKKKKKKKKKSK",
            "KSKKKKKKKKKKKKSK",
            ".KKKKKKKKKKKKKK.",
            "..KKKKKKKKKKKK..",
            "................",
            "................",
            "................"
        });
        Add(MarkerRegion, "marker", new[]
        {
            "................",
            "..KKKKKKKKKKKK..",
            ".KoOOOOOOOOOOoK.",
            "..KyyyyyyyyyyK..",
            "..KyggyyyybbyK..",
            "..KgggyyybbbyK..",
            "..KggyyppybbyK..",
            "..KygyyPPyybyK..",
            "..KyyyyyyyyyyK..",
            "..KyssyygggyyK..",
            "..KsssyggggyyK..",
            "..KyyyyyyyyyyK..",
            ".KoOOOOOOOOOOoK.",
            "..KKKKKKKKKKKK..",
            "................",
            "................"
        });
        Add(MarkerSect, "marker", new[]
        {
            "................",
            ".....KKKKKK.....",
            "...KKppppppKK...",
            ".KKppppppppppKK.",
            "KPPPPPPPPPPPPPPK",
            ".KKKKKKooKKKKKK.",
            "...KxxKooKxxK...",
            "...KxxKKKKxxK...",
            "...KxxK..KxxK...",
            "...KxxK..KxxK...",
            "...KxxK..KxxK...",
            "..KsssK..KsssK..",
            ".KssssssssssssK.",
            ".KSSSSSSSSSSSSK.",
            ".KKKKKKKKKKKKKK.",
            "................"
        });
        Add(MarkerSecretRealm, "marker", new[]
        {
            "................",
            "....KKKKKKKK....",
            "...KooooooooK...",
            "..KoOCCCCCCOoK..",
            ".KoOCBBBBBBCOoK.",
            ".KoOCBbbbbBCOoK.",
            ".KoOCBbwwbBCOoK.",
            ".KoOCBbwcbBCOoK.",
            ".KoOCBbcwbBCOoK.",
            ".KoOCBbwwbBCOoK.",
            ".KoOCBbbbbBCOoK.",
            ".KoOCBBBBBBCOoK.",
            "..KOOCCCCCCOOK..",
            ".KssssssssssssK.",
            ".KKKKKKKKKKKKKK.",
            "................"
        });
        Add(MarkerRuins, "marker", new[]
        {
            "................",
            "................",
            "..KKKKK.........",
            ".KsssssKK.......",
            ".KsSSssseK......",
            "..KssKKeeK..KK..",
            "..KssK..K..KssK.",
            "..KssK.....KssK.",
            "..KssK.....KsSK.",
            "..KssK..KK.KssK.",
            "..KssK.KssKKssK.",
            "..KeSK.KssKKssK.",
            ".KessssssSssssK.",
            ".KSSSSSSSSSSSSK.",
            ".KKKKKKKKKKKKKK.",
            "................"
        });
    }

    private static void Add(string key, string family, string[] rows)
    {
        if (rows.Length != PixelSize) throw new InvalidOperationException($"{key} must have 16 rows.");
        if (rows.Any(row => row.Length != PixelSize))
            throw new InvalidOperationException($"{key} must have 16 columns per row.");
        var tile = new TileArt(key, family, rows);
        AllTiles.Add(tile);
        ByKey[key] = tile;
    }

    private static string[] Rotate(string[] rows, int quarterTurns)
    {
        var current = rows;
        for (int turn = 0; turn < (quarterTurns & 3); turn++)
        {
            var grid = new char[PixelSize][];
            for (int i = 0; i < PixelSize; i++) grid[i] = new char[PixelSize];
            for (int y = 0; y < PixelSize; y++)
            for (int x = 0; x < PixelSize; x++)
                grid[x][PixelSize - 1 - y] = current[y][x];
            current = grid.Select(line => new string(line)).ToArray();
        }
        return current;
    }

    private static BitmapSource RenderPixels(IReadOnlyList<string> rows, int size)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        using (var dc = visual.RenderOpen())
        {
            double cell = (double)size / PixelSize;
            for (int y = 0; y < PixelSize && y < rows.Count; y++)
            {
                string row = rows[y];
                for (int x = 0; x < PixelSize && x < row.Length; x++)
                {
                    if (!Brushes.TryGetValue(row[x], out var brush)) continue;
                    dc.DrawRectangle(brush, null, new Rect(x * cell, y * cell, cell + 0.01, cell + 0.01));
                }
            }
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(needle => value.Contains(needle, StringComparison.Ordinal));

    private static Color Hex(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>One authored 16x16 tile. <see cref="Family"/> is ground, road, shore, or marker.</summary>
public sealed class TileArt
{
    internal TileArt(string key, string family, IReadOnlyList<string> rows)
    {
        Key = key;
        Family = family;
        Rows = rows;
    }

    public string Key { get; }
    public string Family { get; }
    public IReadOnlyList<string> Rows { get; }
}
