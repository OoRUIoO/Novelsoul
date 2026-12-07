using System.Text.Json.Serialization;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Standalone shareable map template. Stores a terrain snapshot and preset place markers with
/// all book-specific knowledge card links stripped (<see cref="MapMarker.CardId"/> is always null).
/// </summary>
public sealed class MapTemplate
{
    public const int CurrentTemplateVersion = 1;
    public const string FileExtension = ".novelsoul-map.json";
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxMarkers = 500;
    public const int MaxNameLength = 100;

    [JsonRequired] public int TemplateVersion { get; set; } = CurrentTemplateVersion;
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TerrainLayer? Terrain { get; set; }
    [JsonRequired] public List<MapMarker> Markers { get; set; } = new();

    [JsonIgnore] public bool IsBuiltIn { get; set; }

    public MapTemplate Clone() => CloneInternal(freshIds: false, keepBuiltIn: IsBuiltIn);

    public MapTemplate CloneWithFreshIds(bool stripBuiltIn = true) =>
        CloneInternal(freshIds: true, keepBuiltIn: !stripBuiltIn && IsBuiltIn);

    private MapTemplate CloneInternal(bool freshIds, bool keepBuiltIn)
    {
        return new MapTemplate
        {
            TemplateVersion = TemplateVersion,
            Id = freshIds ? Guid.NewGuid() : Id,
            Name = Name ?? "",
            Author = Author ?? "",
            Description = Description ?? "",
            CreatedAt = CreatedAt,
            Terrain = CloneTerrain(Terrain, freshIds),
            Markers = CloneMarkers(Markers, freshIds, stripCardId: true),
            IsBuiltIn = keepBuiltIn
        };
    }

    /// <summary>
    /// Creates a detached template from a book's map, regenerating every definition and marker ID
    /// and forcefully clearing <see cref="MapMarker.CardId"/> so cross-book links never leak.
    /// </summary>
    public static MapTemplate FromMap(NovelMap source, string name, string author = "", string description = "")
    {
        ArgumentNullException.ThrowIfNull(source);
        return new MapTemplate
        {
            TemplateVersion = CurrentTemplateVersion,
            Id = Guid.NewGuid(),
            Name = (name ?? "").Trim(),
            Author = (author ?? "").Trim(),
            Description = (description ?? "").Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
            Terrain = CloneTerrain(source.Terrain, freshIds: true),
            Markers = CloneMarkers(source.Markers, freshIds: true, stripCardId: true),
            IsBuiltIn = false
        };
    }

    /// <summary>
    /// Materializes this template into an independent <see cref="NovelMap"/> with brand-new
    /// definition and marker IDs and null <see cref="MapMarker.CardId"/> values.
    /// </summary>
    public NovelMap Instantiate(Guid? mapId = null) => new()
    {
        Id = mapId ?? Guid.NewGuid(),
        Terrain = CloneTerrain(Terrain, freshIds: true),
        Markers = CloneMarkers(Markers, freshIds: true, stripCardId: true)
    };

    private static TerrainLayer? CloneTerrain(TerrainLayer? source, bool freshIds)
    {
        if (source == null) return null;
        if (!freshIds) return source.Clone();

        var idMap = new Dictionary<Guid, Guid>();
        var clonedDefinitions = new List<TerrainDefinition>(source.Definitions?.Count ?? 0);
        if (source.Definitions != null)
        {
            foreach (var def in source.Definitions)
            {
                Guid nextId = Guid.NewGuid();
                idMap[def.Id] = nextId;
                clonedDefinitions.Add(new TerrainDefinition
                {
                    Id = nextId,
                    Name = def.Name,
                    Color = def.Color,
                    AssetKey = def.AssetKey
                });
            }
        }

        int cellCount = source.Cells?.Length ?? Math.Max(0, source.Width * source.Height);
        var clonedCells = new Guid?[cellCount];
        if (source.Cells != null)
        {
            for (int i = 0; i < source.Cells.Length; i++)
            {
                if (source.Cells[i] is { } oldId && idMap.TryGetValue(oldId, out Guid mapped))
                    clonedCells[i] = mapped;
            }
        }

        return new TerrainLayer
        {
            Width = source.Width,
            Height = source.Height,
            Definitions = clonedDefinitions,
            Cells = clonedCells
        };
    }

    private static List<MapMarker> CloneMarkers(List<MapMarker>? source, bool freshIds, bool stripCardId)
    {
        if (source == null) return new List<MapMarker>();
        var result = new List<MapMarker>(source.Count);
        foreach (var marker in source)
        {
            result.Add(new MapMarker
            {
                Id = freshIds ? Guid.NewGuid() : marker.Id,
                Name = marker.Name,
                Kind = marker.Kind,
                CustomIcon = marker.CustomIcon,
                X = marker.X,
                Y = marker.Y,
                Notes = marker.Notes,
                CardId = stripCardId ? null : marker.CardId,
                ChildMapId = null,
                MemoId = null
            });
        }
        return result;
    }
}

/// <summary>
/// Strict validation rules for local and imported map templates. Rejects invalid dimensions,
/// malformed colours, out-of-range coordinates, or any external knowledge-card reference.
/// </summary>
public static class MapTemplateRules
{
    public static string? Validate(MapTemplate? template)
    {
        if (template == null) return T("M.Tpl.Validation.Null");
        if (template.TemplateVersion != MapTemplate.CurrentTemplateVersion)
            return T("M.Tpl.Validation.Version", template.TemplateVersion);
        if (template.Id == Guid.Empty) return T("M.Tpl.Validation.IdMissing");
        if (string.IsNullOrWhiteSpace(template.Name)) return T("M.Tpl.Validation.NameRequired");
        if (template.Name.Trim().Length > MapTemplate.MaxNameLength)
            return T("M.Tpl.Validation.NameTooLong", MapTemplate.MaxNameLength);
        if (template.Markers == null) return T("M.Tpl.Validation.MarkersMissing");
        if (template.Markers.Count > MapTemplate.MaxMarkers)
            return T("M.Tpl.Validation.TooManyMarkers", MapTemplate.MaxMarkers);

        bool hasTerrain = template.Terrain != null && !template.Terrain.IsEmpty;
        bool hasMarkers = template.Markers.Count > 0;
        if (!hasTerrain && !hasMarkers) return T("M.Tpl.Validation.Empty");

        if (template.Terrain != null && TerrainRules.Problem(template.Terrain) is { } terrainProblem)
            return terrainProblem;

        var markerIds = new HashSet<Guid>();
        for (int i = 0; i < template.Markers.Count; i++)
        {
            var marker = template.Markers[i];
            string position = T("M.Position", i + 1);
            if (marker == null) return T("M.Structural.PositionEmpty", position);
            if (marker.Id == Guid.Empty) return T("M.Structural.PositionNoId", position);
            if (!markerIds.Add(marker.Id)) return T("M.Structural.IdDuplicate", marker.Id.ToString("N"));
            if (string.IsNullOrWhiteSpace(marker.Name)) return T("M.Structural.NameMissing", position);
            if (!Enum.IsDefined(marker.Kind)) return T("M.Structural.KindInvalid", marker.Name);
            if (marker.Kind == MapMarkerKind.Custom && string.IsNullOrWhiteSpace(marker.CustomIcon))
                return T("M.Structural.CustomIconMissing", marker.Name);
            if (marker.Notes == null) return T("M.Structural.NotesMissing", marker.Name);
            if (!double.IsFinite(marker.X) || !double.IsFinite(marker.Y))
                return T("M.Structural.CoordinateNotFinite", marker.Name);
            if (marker.X < 0 || marker.X > 1 || marker.Y < 0 || marker.Y > 1)
                return T("M.Structural.CoordinateRange", marker.Name);
            if (marker.CardId != null)
                return T("M.Tpl.Validation.CardIdForbidden", marker.Name);
            if (marker.MemoId != null)
                return T("M.Tpl.Validation.MemoIdForbidden", marker.Name);
            if (marker.ChildMapId != null)
                return T("M.Tpl.Validation.ChildMapIdForbidden", marker.Name);
        }

        return null;
    }
}

/// <summary>
/// Built-in starter templates shipped in code so authors can start from an archipelago, a river
/// valley town, or a frontier wasteland without external asset files.
/// </summary>
public static class BuiltInMapTemplates
{
    public static readonly Guid ArchipelagoId = new("11111111-1301-4000-8000-000000000001");
    public static readonly Guid RiverValleyId = new("11111111-1301-4000-8000-000000000002");
    public static readonly Guid FrontierId = new("11111111-1301-4000-8000-000000000003");
    public static readonly Guid TwinPeaksId = new("11111111-1301-4000-8000-000000000004");
    public static readonly Guid ImperialCapitalId = new("11111111-1301-4000-8000-000000000005");
    public static readonly Guid NorthernFrostId = new("11111111-1301-4000-8000-000000000006");
    public static readonly Guid LakeCitadelId = new("11111111-1301-4000-8000-000000000007");
    public static readonly Guid PeninsulaBayId = new("11111111-1301-4000-8000-000000000008");
    public static readonly Guid TwinContinentsId = new("11111111-1301-4000-8000-000000000009");

    public static bool IsBuiltInId(Guid id) =>
        id == ArchipelagoId || id == RiverValleyId || id == FrontierId ||
        id == TwinPeaksId || id == ImperialCapitalId || id == NorthernFrostId ||
        id == LakeCitadelId || id == PeninsulaBayId || id == TwinContinentsId;

    public static IReadOnlyList<MapTemplate> All() => new[]
    {
        CreateArchipelago(),
        CreateRiverValley(),
        CreateFrontier(),
        CreateTwinPeaks(),
        CreateImperialCapital(),
        CreateNorthernFrost(),
        CreateLakeCitadel(),
        CreatePeninsulaBay(),
        CreateTwinContinents()
    };

    private static MapTemplate CreateArchipelago()
    {
        var layer = TerrainPresets.Create(32);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            double dMain = Math.Sqrt(Math.Pow((x - 10.5) / 8.0, 2) + Math.Pow((y - 11.5) / 8.5, 2));
            double dEast = Math.Sqrt(Math.Pow((x - 23.0) / 5.5, 2) + Math.Pow((y - 20.5) / 6.0, 2));
            double dNorth = Math.Sqrt(Math.Pow((x - 23.5) / 4.2, 2) + Math.Pow((y - 7.5) / 3.8, 2));

            Guid tile = water;
            if (dMain <= 1.0 || dEast <= 1.0 || dNorth <= 1.0)
            {
                bool nearEdge = (dMain is > 0.80 and <= 1.0) || (dEast is > 0.78 and <= 1.0) || (dNorth is > 0.76 and <= 1.0);
                tile = nearEdge ? sand : land;
            }
            if (dMain <= 0.36) tile = rock;
            else if (dMain <= 0.62 && y > 10 && x < 12) tile = forest;
            if (dEast <= 0.45 && y < 22) tile = forest;

            layer.Cells[layer.Index(x, y)] = tile;
        }

        // Main port road
        for (int x = 9; x <= 16; x++) layer.Cells[layer.Index(x, 12)] = road;
        for (int y = 10; y <= 14; y++) layer.Cells[layer.Index(10, y)] = road;

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = ArchipelagoId,
            Name = T("M.Tpl.BuiltIn.Archipelago.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.Archipelago.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.Archipelago.M1"), MapMarkerKind.Port, 0.52, 0.39, T("M.Tpl.BuiltIn.Archipelago.M1Note")),
                Marker(T("M.Tpl.BuiltIn.Archipelago.M2"), MapMarkerKind.Mountain, 0.33, 0.30, T("M.Tpl.BuiltIn.Archipelago.M2Note")),
                Marker(T("M.Tpl.BuiltIn.Archipelago.M3"), MapMarkerKind.Forest, 0.72, 0.63, T("M.Tpl.BuiltIn.Archipelago.M3Note")),
                Marker(T("M.Tpl.BuiltIn.Archipelago.M4"), MapMarkerKind.Village, 0.73, 0.24, T("M.Tpl.BuiltIn.Archipelago.M4Note"))
            }
        };
    }

    private static MapTemplate CreateRiverValley()
    {
        var layer = TerrainPresets.Create(32);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
            layer.Cells[layer.Index(x, y)] = land;

        // Northern mountain range & eastern woods
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 32; x++)
        {
            if (y < 4 || (x + y * 2) % 5 == 0) layer.Cells[layer.Index(x, y)] = rock;
        }
        for (int y = 9; y < 28; y++)
        for (int x = 22; x < 30; x++)
        {
            if ((x - 25) * (x - 25) + (y - 18) * (y - 18) <= 30)
                layer.Cells[layer.Index(x, y)] = forest;
        }

        // Meandering river across the valley
        for (int x = 0; x < 32; x++)
        {
            int cy = (int)Math.Round(15 + Math.Sin(x * 0.22) * 3.2);
            for (int dy = -1; dy <= 1; dy++)
            {
                int ry = cy + dy;
                if (!layer.InBounds(x, ry)) continue;
                layer.Cells[layer.Index(x, ry)] = Math.Abs(dy) == 1 && x % 3 == 0 ? sand : water;
            }
        }

        // Crossroad passing through the river town
        for (int x = 4; x <= 26; x++)
        {
            if (layer.CellAt(x, 11) != water) layer.Cells[layer.Index(x, 11)] = road;
        }
        for (int y = 6; y <= 27; y++)
        {
            if (layer.CellAt(14, y) != water) layer.Cells[layer.Index(14, y)] = road;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = RiverValleyId,
            Name = T("M.Tpl.BuiltIn.RiverValley.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.RiverValley.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.RiverValley.M1"), MapMarkerKind.City, 0.45, 0.36, T("M.Tpl.BuiltIn.RiverValley.M1Note")),
                Marker(T("M.Tpl.BuiltIn.RiverValley.M2"), MapMarkerKind.Village, 0.22, 0.68, T("M.Tpl.BuiltIn.RiverValley.M2Note")),
                Marker(T("M.Tpl.BuiltIn.RiverValley.M3"), MapMarkerKind.Forest, 0.80, 0.56, T("M.Tpl.BuiltIn.RiverValley.M3Note")),
                Marker(T("M.Tpl.BuiltIn.RiverValley.M4"), MapMarkerKind.Cave, 0.54, 0.14, T("M.Tpl.BuiltIn.RiverValley.M4Note"))
            }
        };
    }

    private static MapTemplate CreateFrontier()
    {
        var layer = TerrainPresets.Create(32);
        var (_, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            bool ridge = (x < 6 && y < 22) || (y > 24 && x > 14);
            layer.Cells[layer.Index(x, y)] = ridge ? rock : sand;
        }

        // Oasis & scrubland
        for (int y = 13; y <= 18; y++)
        for (int x = 14; x <= 19; x++)
        {
            double d = Math.Sqrt(Math.Pow(x - 16.5, 2) + Math.Pow(y - 15.5, 2));
            if (d <= 1.8) layer.Cells[layer.Index(x, y)] = water;
            else if (d <= 3.1) layer.Cells[layer.Index(x, y)] = forest;
        }

        // Caravan trail
        for (int i = 3; i < 29; i++)
        {
            int y = Math.Clamp(6 + i / 2, 0, 31);
            layer.Cells[layer.Index(i, y)] = road;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = FrontierId,
            Name = T("M.Tpl.BuiltIn.Frontier.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.Frontier.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.Frontier.M1"), MapMarkerKind.Village, 0.52, 0.49, T("M.Tpl.BuiltIn.Frontier.M1Note")),
                Marker(T("M.Tpl.BuiltIn.Frontier.M2"), MapMarkerKind.City, 0.25, 0.30, T("M.Tpl.BuiltIn.Frontier.M2Note")),
                Marker(T("M.Tpl.BuiltIn.Frontier.M3"), MapMarkerKind.Mountain, 0.78, 0.82, T("M.Tpl.BuiltIn.Frontier.M3Note"))
            }
        };
    }

    private static MapTemplate CreateTwinPeaks()
    {
        var layer = TerrainPresets.Create(32);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            double ridgeOffset = Math.Sin(y * 0.25) * 1.5;
            bool westMountain = x < 8 + ridgeOffset;
            bool eastMountain = x > 23 + ridgeOffset;
            Guid tile = (westMountain || eastMountain) ? rock : land;
            if (!westMountain && !eastMountain && (x <= 10 || x >= 21)) tile = forest;
            layer.Cells[layer.Index(x, y)] = tile;
        }

        // North-south stream & valley road
        for (int y = 0; y < 32; y++)
        {
            int sx = (int)Math.Round(17 + Math.Sin(y * 0.28) * 1.6);
            layer.Cells[layer.Index(sx, y)] = water;
            if (layer.InBounds(sx - 2, y) && y is >= 3 and <= 28)
                layer.Cells[layer.Index(sx - 2, y)] = road;
        }
        // Pass gate stone walls
        for (int x = 11; x <= 20; x++)
        {
            if (layer.CellAt(x, 3) != water && layer.CellAt(x, 3) != road) layer.Cells[layer.Index(x, 3)] = rock;
            if (layer.CellAt(x, 28) != water && layer.CellAt(x, 28) != road) layer.Cells[layer.Index(x, 28)] = sand;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = TwinPeaksId,
            Name = T("M.Tpl.BuiltIn.TwinPeaks.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.TwinPeaks.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.TwinPeaks.M1"), MapMarkerKind.City, 0.48, 0.12, T("M.Tpl.BuiltIn.TwinPeaks.M1Note")),
                Marker(T("M.Tpl.BuiltIn.TwinPeaks.M2"), MapMarkerKind.Village, 0.47, 0.54, T("M.Tpl.BuiltIn.TwinPeaks.M2Note")),
                Marker(T("M.Tpl.BuiltIn.TwinPeaks.M3"), MapMarkerKind.Cave, 0.18, 0.40, T("M.Tpl.BuiltIn.TwinPeaks.M3Note")),
                Marker(T("M.Tpl.BuiltIn.TwinPeaks.M4"), MapMarkerKind.Forest, 0.72, 0.65, T("M.Tpl.BuiltIn.TwinPeaks.M4Note"))
            }
        };
    }

    private static MapTemplate CreateImperialCapital()
    {
        var layer = TerrainPresets.Create(32);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);
        var building = AddExtraTerrain(layer, "building", T("M.Terrain.Preset.Building"), "#E6D2D8");

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
            layer.Cells[layer.Index(x, y)] = land;

        // Hunting woods in northeast & outer river in south
        for (int y = 2; y < 12; y++)
        for (int x = 22; x < 30; x++)
        {
            if ((x - 26) * (x - 26) + (y - 6) * (y - 6) <= 16)
                layer.Cells[layer.Index(x, y)] = forest;
        }

        // Moat rectangle (6..25, 6..25)
        for (int y = 6; y <= 25; y++)
        for (int x = 6; x <= 25; x++)
        {
            if (x == 6 || x == 25 || y == 6 || y == 25)
                layer.Cells[layer.Index(x, y)] = water;
            else if (x == 7 || x == 24 || y == 7 || y == 24)
                layer.Cells[layer.Index(x, y)] = rock;
            else
                layer.Cells[layer.Index(x, y)] = building;
        }

        // Canal linking moat to southern river
        for (int x = 0; x < 32; x++) layer.Cells[layer.Index(x, 29)] = water;
        for (int y = 25; y <= 29; y++) layer.Cells[layer.Index(20, y)] = water;

        // Grand avenue & inner avenues
        for (int y = 2; y <= 28; y++) layer.Cells[layer.Index(15, y)] = road;
        for (int y = 25; y <= 28; y++) layer.Cells[layer.Index(16, y)] = road;
        for (int x = 2; x <= 29; x++) layer.Cells[layer.Index(x, 15)] = road;
        for (int x = 9; x <= 22; x++)
        {
            layer.Cells[layer.Index(x, 11)] = road;
            layer.Cells[layer.Index(x, 20)] = road;
        }
        for (int y = 9; y <= 22; y++)
        {
            layer.Cells[layer.Index(11, y)] = road;
            layer.Cells[layer.Index(20, y)] = road;
        }
        // Small sandy courtyard near canal dock
        for (int x = 18; x <= 22; x++) layer.Cells[layer.Index(x, 27)] = sand;

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = ImperialCapitalId,
            Name = T("M.Tpl.BuiltIn.ImperialCapital.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.ImperialCapital.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.ImperialCapital.M1"), MapMarkerKind.City, 0.49, 0.36, T("M.Tpl.BuiltIn.ImperialCapital.M1Note")),
                Marker(T("M.Tpl.BuiltIn.ImperialCapital.M2"), MapMarkerKind.City, 0.49, 0.62, T("M.Tpl.BuiltIn.ImperialCapital.M2Note")),
                Marker(T("M.Tpl.BuiltIn.ImperialCapital.M3"), MapMarkerKind.Forest, 0.82, 0.22, T("M.Tpl.BuiltIn.ImperialCapital.M3Note")),
                Marker(T("M.Tpl.BuiltIn.ImperialCapital.M4"), MapMarkerKind.Port, 0.64, 0.88, T("M.Tpl.BuiltIn.ImperialCapital.M4Note")),
                Marker(T("M.Tpl.BuiltIn.ImperialCapital.M5"), MapMarkerKind.Village, 0.36, 0.90, T("M.Tpl.BuiltIn.ImperialCapital.M5Note"))
            }
        };
    }

    private static MapTemplate CreateNorthernFrost()
    {
        var layer = TerrainPresets.Create(32);
        var (_, water, _, road, rock, forest) = PaletteIds(layer);
        var snow = AddExtraTerrain(layer, "snow", T("M.Terrain.Preset.Snow"), "#EDF2F4");

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            if (y > 24 + Math.Sin(x * 0.25) * 2.2)
            {
                layer.Cells[layer.Index(x, y)] = water;
                continue;
            }
            bool peak = (x > 20 && y < 12) || (x > 14 && y < 6);
            bool taiga = x < 12 && y >= 7 && y <= 20;
            layer.Cells[layer.Index(x, y)] = peak ? rock : taiga ? forest : snow;
        }

        // Frozen frontier road from keep to southern cove
        for (int y = 11; y <= 24; y++)
        {
            int rx = Math.Clamp(16 - (y - 11) / 3, 4, 28);
            if (layer.CellAt(rx, y) != water) layer.Cells[layer.Index(rx, y)] = road;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = NorthernFrostId,
            Name = T("M.Tpl.BuiltIn.NorthernFrost.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.NorthernFrost.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.NorthernFrost.M1"), MapMarkerKind.City, 0.52, 0.36, T("M.Tpl.BuiltIn.NorthernFrost.M1Note")),
                Marker(T("M.Tpl.BuiltIn.NorthernFrost.M2"), MapMarkerKind.Forest, 0.22, 0.45, T("M.Tpl.BuiltIn.NorthernFrost.M2Note")),
                Marker(T("M.Tpl.BuiltIn.NorthernFrost.M3"), MapMarkerKind.Cave, 0.78, 0.24, T("M.Tpl.BuiltIn.NorthernFrost.M3Note")),
                Marker(T("M.Tpl.BuiltIn.NorthernFrost.M4"), MapMarkerKind.Port, 0.40, 0.75, T("M.Tpl.BuiltIn.NorthernFrost.M4Note"))
            }
        };
    }

    private static MapTemplate CreateLakeCitadel()
    {
        var layer = TerrainPresets.Create(32);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);
        var building = AddExtraTerrain(layer, "building", T("M.Terrain.Preset.Building"), "#E6D2D8");

        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            double dist = Math.Sqrt(Math.Pow(x - 15.5, 2) + Math.Pow(y - 15.5, 2));
            Guid tile;
            if (dist <= 3.6) tile = building;
            else if (dist <= 4.4) tile = sand;
            else if (dist <= 11.0) tile = water;
            else if (dist <= 12.2) tile = sand;
            else if (y < 5) tile = rock;
            else if (y > 23) tile = forest;
            else tile = land;
            layer.Cells[layer.Index(x, y)] = tile;
        }

        // Four causeways across the lake
        for (int i = 2; i < 30; i++)
        {
            if (i is < 13 or > 18)
            {
                layer.Cells[layer.Index(i, 15)] = road;
                layer.Cells[layer.Index(15, i)] = road;
            }
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = LakeCitadelId,
            Name = T("M.Tpl.BuiltIn.LakeCitadel.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.LakeCitadel.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.LakeCitadel.M1"), MapMarkerKind.City, 0.50, 0.50, T("M.Tpl.BuiltIn.LakeCitadel.M1Note")),
                Marker(T("M.Tpl.BuiltIn.LakeCitadel.M2"), MapMarkerKind.Port, 0.88, 0.48, T("M.Tpl.BuiltIn.LakeCitadel.M2Note")),
                Marker(T("M.Tpl.BuiltIn.LakeCitadel.M3"), MapMarkerKind.Forest, 0.52, 0.88, T("M.Tpl.BuiltIn.LakeCitadel.M3Note")),
                Marker(T("M.Tpl.BuiltIn.LakeCitadel.M4"), MapMarkerKind.Village, 0.12, 0.48, T("M.Tpl.BuiltIn.LakeCitadel.M4Note")),
                Marker(T("M.Tpl.BuiltIn.LakeCitadel.M5"), MapMarkerKind.Cave, 0.48, 0.11, T("M.Tpl.BuiltIn.LakeCitadel.M5Note"))
            }
        };
    }

    private static MapTemplate CreatePeninsulaBay()
    {
        var layer = TerrainPresets.Create(48);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 48; y++)
        for (int x = 0; x < 48; x++)
        {
            double bayDist = Math.Sqrt(Math.Pow((x - 24.0) / 10.0, 2) + Math.Pow((y - 29.0) / 7.5, 2));
            bool mainland = x > 36 || (x > 8 && Math.Abs(y - 23.5) < 16 - (40 - x) * 0.22);
            if (bayDist < 1.0 && y > 22) mainland = false;

            if (!mainland)
            {
                layer.Cells[layer.Index(x, y)] = water;
                continue;
            }

            bool coast = !((x + 1 < 48 && Math.Abs(y - 23.5) < 14.5 - (40 - (x + 1)) * 0.22) || x > 38) ||
                         (bayDist is >= 1.0 and < 1.24 && y > 20);
            if (Math.Abs(y - 20) <= 3 && x is >= 14 and <= 38) layer.Cells[layer.Index(x, y)] = rock;
            else if (y > 27 && x > 28) layer.Cells[layer.Index(x, y)] = forest;
            else layer.Cells[layer.Index(x, y)] = coast ? sand : land;
        }

        // Coastal highway
        for (int x = 11; x <= 44; x++)
        {
            int ry = x < 24 ? 14 : (int)Math.Round(14 + (x - 24) * 0.45);
            if (layer.InBounds(x, ry) && layer.CellAt(x, ry) != water)
                layer.Cells[layer.Index(x, ry)] = road;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = PeninsulaBayId,
            Name = T("M.Tpl.BuiltIn.PeninsulaBay.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.PeninsulaBay.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.PeninsulaBay.M1"), MapMarkerKind.Port, 0.50, 0.52, T("M.Tpl.BuiltIn.PeninsulaBay.M1Note")),
                Marker(T("M.Tpl.BuiltIn.PeninsulaBay.M2"), MapMarkerKind.City, 0.24, 0.46, T("M.Tpl.BuiltIn.PeninsulaBay.M2Note")),
                Marker(T("M.Tpl.BuiltIn.PeninsulaBay.M3"), MapMarkerKind.Mountain, 0.56, 0.42, T("M.Tpl.BuiltIn.PeninsulaBay.M3Note")),
                Marker(T("M.Tpl.BuiltIn.PeninsulaBay.M4"), MapMarkerKind.Forest, 0.72, 0.68, T("M.Tpl.BuiltIn.PeninsulaBay.M4Note")),
                Marker(T("M.Tpl.BuiltIn.PeninsulaBay.M5"), MapMarkerKind.Village, 0.86, 0.50, T("M.Tpl.BuiltIn.PeninsulaBay.M5Note"))
            }
        };
    }

    private static MapTemplate CreateTwinContinents()
    {
        var layer = TerrainPresets.Create(48);
        var (land, water, sand, road, rock, forest) = PaletteIds(layer);

        for (int y = 0; y < 48; y++)
        for (int x = 0; x < 48; x++)
        {
            double westDist = Math.Sqrt(Math.Pow((x - 10.0) / 10.5, 2) + Math.Pow((y - 23.0) / 18.0, 2));
            double eastDist = Math.Sqrt(Math.Pow((x - 38.0) / 10.5, 2) + Math.Pow((y - 24.0) / 18.0, 2));
            double isleDist = Math.Sqrt(Math.Pow((x - 24.0) / 3.4, 2) + Math.Pow((y - 24.0) / 3.4, 2));

            Guid tile = water;
            if (westDist <= 1.0)
            {
                if (westDist > 0.86) tile = sand;
                else if (y < 18) tile = forest;
                else tile = land;
            }
            else if (eastDist <= 1.0)
            {
                if (eastDist > 0.85) tile = sand;
                else if (x > 40 && y > 14 && y < 34) tile = rock;
                else tile = sand;
            }
            else if (isleDist <= 1.0)
            {
                tile = isleDist > 0.72 ? sand : land;
            }
            layer.Cells[layer.Index(x, y)] = tile;
        }

        for (int y = 14; y <= 34; y++)
        {
            if (layer.CellAt(12, y) != water) layer.Cells[layer.Index(12, y)] = road;
            if (layer.CellAt(35, y) != water) layer.Cells[layer.Index(35, y)] = road;
        }

        return new MapTemplate
        {
            TemplateVersion = MapTemplate.CurrentTemplateVersion,
            Id = TwinContinentsId,
            Name = T("M.Tpl.BuiltIn.TwinContinents.Name"),
            Author = T("M.Tpl.BuiltInAuthor"),
            Description = T("M.Tpl.BuiltIn.TwinContinents.Desc"),
            CreatedAt = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            Terrain = layer,
            IsBuiltIn = true,
            Markers =
            {
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M1"), MapMarkerKind.Port, 0.50, 0.50, T("M.Tpl.BuiltIn.TwinContinents.M1Note")),
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M2"), MapMarkerKind.City, 0.25, 0.55, T("M.Tpl.BuiltIn.TwinContinents.M2Note")),
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M3"), MapMarkerKind.Village, 0.23, 0.26, T("M.Tpl.BuiltIn.TwinContinents.M3Note")),
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M4"), MapMarkerKind.City, 0.73, 0.44, T("M.Tpl.BuiltIn.TwinContinents.M4Note")),
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M5"), MapMarkerKind.Mountain, 0.88, 0.52, T("M.Tpl.BuiltIn.TwinContinents.M5Note")),
                Marker(T("M.Tpl.BuiltIn.TwinContinents.M6"), MapMarkerKind.Port, 0.74, 0.72, T("M.Tpl.BuiltIn.TwinContinents.M6Note"))
            }
        };
    }

    private static Guid AddExtraTerrain(TerrainLayer layer, string assetKey, string name, string color)
    {
        var def = new TerrainDefinition
        {
            AssetKey = assetKey,
            Name = name,
            Color = color
        };
        layer.Definitions.Add(def);
        return def.Id;
    }

    private static (Guid Land, Guid Water, Guid Sand, Guid Road, Guid Rock, Guid Forest) PaletteIds(TerrainLayer layer) =>
        (layer.Definitions[0].Id, layer.Definitions[1].Id, layer.Definitions[2].Id,
         layer.Definitions[3].Id, layer.Definitions[4].Id, layer.Definitions[5].Id);

    private static MapMarker Marker(string name, MapMarkerKind kind, double x, double y, string notes) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Kind = kind,
        X = x,
        Y = y,
        Notes = notes,
        CardId = null
    };
}
