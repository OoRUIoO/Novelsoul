using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// One author-defined terrain. Identity is the stable <see cref="Id"/>; renaming or recolouring a
/// definition never changes which cells point at it.
/// </summary>
public sealed class TerrainDefinition
{
    private string name = "";
    private string color = "#E7E3CF";

    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Stable appearance key such as grass, water, sand, mud-road, or rock. Null means a pre-key
    /// definition: rendering falls back to its name and colour so old maps keep their cells.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssetKey { get; set; }

    [JsonRequired]
    public string Name
    {
        get => name;
        set => name = value ?? "";
    }

    /// <summary>Fixed #RRGGBB presentation colour. Invalid input is preserved so validation can report it.</summary>
    [JsonRequired]
    public string Color
    {
        get => color;
        set => color = TerrainColors.Normalize(value);
    }

    public TerrainDefinition Clone() => new() { Id = Id, Name = Name, Color = Color, AssetKey = AssetKey };
}

/// <summary>
/// The optional painted layer of a map. Cells are row-major and either empty (null) or the stable
/// ID of one definition. Supports up to 512x512 cells with backward-compatible RLE palette packing.
/// </summary>
[JsonConverter(typeof(TerrainLayerJsonConverter))]
public sealed class TerrainLayer
{
    public const int DefaultSize = 32;
    public const int MinSize = 16;
    public const int MaxSize = 512;
    public const int MaxCells = 262144;

    [JsonRequired] public int Width { get; set; } = DefaultSize;
    [JsonRequired] public int Height { get; set; } = DefaultSize;
    [JsonRequired] public List<TerrainDefinition> Definitions { get; set; } = new();

    /// <summary>Row-major. Length must equal Width * Height; null means unpainted.</summary>
    [JsonRequired] public Guid?[] Cells { get; set; } = new Guid?[DefaultSize * DefaultSize];

    public bool IsEmpty => Cells == null || Cells.All(cell => cell == null);

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public int Index(int x, int y) => y * Width + x;

    public Guid? CellAt(int x, int y) => InBounds(x, y) ? Cells[Index(x, y)] : null;

    public TerrainDefinition? Find(Guid id) => Definitions?.FirstOrDefault(definition => definition.Id == id);

    public int CountUsage(Guid id) => Cells?.Count(cell => cell == id) ?? 0;

    public int ReplaceAll(Guid from, Guid? to)
    {
        int changed = 0;
        if (Cells == null) return 0;
        for (int i = 0; i < Cells.Length; i++)
        {
            if (Cells[i] != from) continue;
            Cells[i] = to;
            changed++;
        }
        return changed;
    }

    public TerrainLayer Clone() => new()
    {
        Width = Width,
        Height = Height,
        Definitions = Definitions?.Select(definition => definition.Clone()).ToList() ?? new List<TerrainDefinition>(),
        Cells = Cells == null ? new Guid?[Math.Max(0, Width * Height)] : (Guid?[])Cells.Clone()
    };

    /// <summary>
    /// Returns a resized copy aligned at the top-left corner. Existing definitions are cloned and
    /// extended cells remain empty (null).
    /// </summary>
    public TerrainLayer Resize(int newWidth, int newHeight)
    {
        if (newWidth is < MinSize or > MaxSize)
            throw new ArgumentOutOfRangeException(nameof(newWidth), newWidth, "Width must be between 16 and 512.");
        if (newHeight is < MinSize or > MaxSize)
            throw new ArgumentOutOfRangeException(nameof(newHeight), newHeight, "Height must be between 16 and 512.");
        if ((long)newWidth * newHeight > MaxCells)
            throw new ArgumentOutOfRangeException(nameof(newWidth), "Cell count cannot exceed 262144.");

        var next = new TerrainLayer
        {
            Width = newWidth,
            Height = newHeight,
            Definitions = Definitions?.Select(definition => definition.Clone()).ToList() ?? new List<TerrainDefinition>(),
            Cells = new Guid?[newWidth * newHeight]
        };

        if (Cells != null && Width > 0 && Height > 0)
        {
            int copyWidth = Math.Min(Width, newWidth);
            int copyHeight = Math.Min(Height, newHeight);
            for (int row = 0; row < copyHeight; row++)
            for (int col = 0; col < copyWidth; col++)
            {
                int oldIndex = row * Width + col;
                if (oldIndex < Cells.Length) next.Cells[row * newWidth + col] = Cells[oldIndex];
            }
        }
        return next;
    }
}

public static class TerrainColors
{
    private static readonly Regex Hex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public static readonly IReadOnlyList<string> Palette = new[]
    {
        "#E7E3CF", "#C9DEE6", "#D9D2C5", "#CFE0CD", "#F1E4C3", "#EDF2F4",
        "#E6D2D8", "#D8D3E8", "#C9C3B4", "#B9D9CF"
    };

    /// <summary>Uppercases a valid colour and leaves anything else untouched for validation.</summary>
    public static string Normalize(string? value) =>
        value != null && Hex.IsMatch(value) ? value.ToUpperInvariant() : value ?? "";

    public static bool IsValid(string? value) => value != null && Hex.IsMatch(value);

    public static (byte R, byte G, byte B) Rgb(string color) => (
        Convert.ToByte(color.Substring(1, 2), 16),
        Convert.ToByte(color.Substring(3, 2), 16),
        Convert.ToByte(color.Substring(5, 2), 16));
}

/// <summary>Validation for the optional terrain payload, independent of WPF and of storage.</summary>
public static class TerrainRules
{
    public static string? Problem(TerrainLayer? terrain)
    {
        if (terrain == null) return null;
        if (terrain.Width is < TerrainLayer.MinSize or > TerrainLayer.MaxSize)
            return T("M.Terrain.Structural.Width", terrain.Width);
        if (terrain.Height is < TerrainLayer.MinSize or > TerrainLayer.MaxSize)
            return T("M.Terrain.Structural.Height", terrain.Height);
        if ((long)terrain.Width * terrain.Height > TerrainLayer.MaxCells)
            return T("M.Terrain.Structural.TooManyCells", terrain.Width, terrain.Height);
        if (terrain.Definitions == null) return T("M.Terrain.Structural.DefinitionsMissing");
        if (terrain.Cells == null) return T("M.Terrain.Structural.CellsMissing");
        int expected = terrain.Width * terrain.Height;
        if (terrain.Cells.Length != expected)
            return T("M.Terrain.Structural.CellCount", terrain.Cells.Length, expected);
        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in terrain.Definitions)
        {
            if (definition == null) return T("M.Terrain.Structural.DefinitionEmpty");
            if (definition.Id == Guid.Empty) return T("M.Terrain.Structural.DefinitionNoId");
            if (!ids.Add(definition.Id)) return T("M.Terrain.Structural.IdDuplicate", definition.Id.ToString("N"));
            if (string.IsNullOrWhiteSpace(definition.Name)) return T("M.Terrain.Structural.NameMissing");
            if (!names.Add(definition.Name.Trim()))
                return T("M.Terrain.Structural.NameDuplicate", definition.Name.Trim());
            if (!TerrainColors.IsValid(definition.Color))
                return T("M.Terrain.Structural.ColorInvalid", definition.Name, definition.Color);
        }
        for (int i = 0; i < terrain.Cells.Length; i++)
        {
            if (terrain.Cells[i] is not { } id) continue;
            if (id == Guid.Empty || !ids.Contains(id))
                return T("M.Terrain.Structural.UnknownCell", i % terrain.Width + 1, i / terrain.Width + 1);
        }
        return null;
    }
}

/// <summary>
/// The preset palette is only created when the author first uses the terrain tools. The names are
/// created in the current interface language and then become ordinary author data.
/// </summary>
public static class TerrainPresets
{
    public static TerrainLayer Create(int size = TerrainLayer.DefaultSize) => Create(size, size);

    public static TerrainLayer Create(int width, int height)
    {
        int clampedW = Math.Clamp(width, TerrainLayer.MinSize, TerrainLayer.MaxSize);
        int clampedH = Math.Clamp(height, TerrainLayer.MinSize, TerrainLayer.MaxSize);
        return new()
        {
            Width = clampedW,
            Height = clampedH,
            Cells = new Guid?[clampedW * clampedH],
            Definitions =
            {
                new TerrainDefinition { AssetKey = "grass", Name = T("M.Terrain.Preset.Land"), Color = "#E7E3CF" },
                new TerrainDefinition { AssetKey = "water", Name = T("M.Terrain.Preset.Water"), Color = "#C9DEE6" },
                new TerrainDefinition { AssetKey = "sand", Name = T("M.Terrain.Preset.Sand"), Color = "#F1E4C3" },
                new TerrainDefinition { AssetKey = "mud-road", Name = T("M.Terrain.Preset.Road"), Color = "#D9C9A8" },
                new TerrainDefinition { AssetKey = "rock", Name = T("M.Terrain.Preset.Rock"), Color = "#D9D2C5" },
                new TerrainDefinition { AssetKey = "forest", Name = T("M.Terrain.Preset.Forest"), Color = "#CFE0CD" }
            }
        };
    }
}

/// <summary>
/// Palette-indexed run-length encoding ("rle1:idx*count,...") for compact large-map storage.
/// Index 0 represents null (empty); indices 1..N map to Definitions[idx - 1].Id.
/// </summary>
public static class TerrainPacking
{
    public const string Prefix = "rle1:";
    public const int CompactThresholdCells = 4096;

    public static bool CanPack(TerrainLayer layer)
    {
        if (layer == null) return false;
        if (layer.Width is < TerrainLayer.MinSize or > TerrainLayer.MaxSize) return false;
        if (layer.Height is < TerrainLayer.MinSize or > TerrainLayer.MaxSize) return false;
        long total = (long)layer.Width * layer.Height;
        if (total > TerrainLayer.MaxCells || layer.Cells == null || layer.Cells.Length != total) return false;
        if (layer.Definitions == null) return false;
        var seen = new HashSet<Guid>(layer.Definitions.Count);
        foreach (var def in layer.Definitions)
        {
            if (def == null || def.Id == Guid.Empty || !seen.Add(def.Id)) return false;
        }
        foreach (var cell in layer.Cells)
        {
            if (cell is { } id && !seen.Contains(id)) return false;
        }
        return true;
    }

    public static bool ShouldPack(TerrainLayer layer) =>
        CanPack(layer) &&
        (layer.Cells.Length > CompactThresholdCells ||
         layer.Definitions.Any(d => !string.IsNullOrWhiteSpace(d.AssetKey)));

    public static string Pack(TerrainLayer layer)
    {
        var indexById = new Dictionary<Guid, int>(layer.Definitions.Count);
        for (int i = 0; i < layer.Definitions.Count; i++)
            indexById[layer.Definitions[i].Id] = i + 1;

        var sb = new StringBuilder(Prefix, Math.Min(layer.Cells.Length * 2, 4096));
        int len = layer.Cells.Length;
        if (len == 0) return sb.ToString();

        int runValue = layer.Cells[0] is { } firstId ? indexById[firstId] : 0;
        int runCount = 1;
        bool firstToken = true;

        void Flush(int val, int count)
        {
            if (!firstToken) sb.Append(',');
            firstToken = false;
            sb.Append(val);
            if (count > 1)
            {
                sb.Append('*');
                sb.Append(count);
            }
        }

        for (int i = 1; i < len; i++)
        {
            int cur = layer.Cells[i] is { } id ? indexById[id] : 0;
            if (cur == runValue)
            {
                runCount++;
            }
            else
            {
                Flush(runValue, runCount);
                runValue = cur;
                runCount = 1;
            }
        }
        Flush(runValue, runCount);
        return sb.ToString();
    }

    public static Guid?[] Unpack(string packed, int width, int height, IReadOnlyList<TerrainDefinition> definitions)
    {
        if (string.IsNullOrWhiteSpace(packed) || !packed.StartsWith(Prefix, StringComparison.Ordinal))
            throw new JsonException("Unsupported PackedCells format.");
        if (width < 0 || height < 0 || (long)width * height > TerrainLayer.MaxCells)
            throw new JsonException("Invalid terrain dimensions for PackedCells.");

        int expected = width * height;
        var cells = new Guid?[expected];
        ReadOnlySpan<char> body = packed.AsSpan(Prefix.Length);
        if (body.IsEmpty)
        {
            if (expected != 0) throw new JsonException("PackedCells is unexpectedly empty.");
            return cells;
        }

        int cursor = 0;
        int pos = 0;
        while (pos < body.Length)
        {
            int comma = body[pos..].IndexOf(',');
            ReadOnlySpan<char> token = comma < 0 ? body[pos..] : body.Slice(pos, comma);
            pos = comma < 0 ? body.Length : pos + comma + 1;

            int star = token.IndexOf('*');
            int paletteIndex;
            int count;
            if (star < 0)
            {
                if (!int.TryParse(token, out paletteIndex))
                    throw new JsonException("Invalid PackedCells palette index.");
                count = 1;
            }
            else
            {
                if (!int.TryParse(token[..star], out paletteIndex) ||
                    !int.TryParse(token[(star + 1)..], out count) || count <= 0)
                    throw new JsonException("Invalid PackedCells run token.");
            }

            if (paletteIndex < 0 || paletteIndex > definitions.Count)
                throw new JsonException("PackedCells palette index out of range.");
            if (cursor + count > expected)
                throw new JsonException("PackedCells cell count exceeds Width * Height.");

            Guid? value = paletteIndex == 0 ? null : definitions[paletteIndex - 1].Id;
            if (value != null)
            {
                for (int k = 0; k < count; k++) cells[cursor + k] = value;
            }
            cursor += count;
        }

        if (cursor != expected)
            throw new JsonException($"PackedCells decoded {cursor} cells, expected {expected}.");
        return cells;
    }
}

/// <summary>Backward-compatible JSON serializer for <see cref="TerrainLayer"/> supporting both PackedCells and legacy Cells.</summary>
public sealed class TerrainLayerJsonConverter : JsonConverter<TerrainLayer>
{
    public override TerrainLayer? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected TerrainLayer object.");

        bool hasWidth = false, hasHeight = false, hasDefinitions = false, hasCells = false, hasPacked = false;
        int width = 0, height = 0;
        List<TerrainDefinition>? definitions = null;
        Guid?[]? rawCells = null;
        string? packedCells = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) break;
            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected property name in TerrainLayer.");
            string? prop = reader.GetString();
            reader.Read();
            switch (prop)
            {
                case nameof(TerrainLayer.Width):
                    width = reader.GetInt32();
                    hasWidth = true;
                    break;
                case nameof(TerrainLayer.Height):
                    height = reader.GetInt32();
                    hasHeight = true;
                    break;
                case nameof(TerrainLayer.Definitions):
                    definitions = JsonSerializer.Deserialize<List<TerrainDefinition>>(ref reader, options);
                    hasDefinitions = true;
                    break;
                case nameof(TerrainLayer.Cells):
                    rawCells = JsonSerializer.Deserialize<Guid?[]>(ref reader, options);
                    hasCells = true;
                    break;
                case "PackedCells":
                    packedCells = reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
                    hasPacked = packedCells != null;
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        if (!hasWidth || !hasHeight || !hasDefinitions)
            throw new JsonException("TerrainLayer is missing required Width, Height, or Definitions.");
        if (!hasPacked && !hasCells)
            throw new JsonException("TerrainLayer requires either Cells or PackedCells.");

        var defs = definitions ?? new List<TerrainDefinition>();
        Guid?[] cells = hasPacked
            ? TerrainPacking.Unpack(packedCells!, width, height, defs)
            : rawCells!;

        return new TerrainLayer
        {
            Width = width,
            Height = height,
            Definitions = defs,
            Cells = cells
        };
    }

    public override void Write(Utf8JsonWriter writer, TerrainLayer value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber(nameof(TerrainLayer.Width), value.Width);
        writer.WriteNumber(nameof(TerrainLayer.Height), value.Height);
        writer.WritePropertyName(nameof(TerrainLayer.Definitions));
        JsonSerializer.Serialize(writer, value.Definitions, options);

        if (TerrainPacking.ShouldPack(value))
        {
            writer.WriteString("PackedCells", TerrainPacking.Pack(value));
        }
        else
        {
            writer.WritePropertyName(nameof(TerrainLayer.Cells));
            JsonSerializer.Serialize(writer, value.Cells, options);
        }
        writer.WriteEndObject();
    }
}

/// <summary>One entry in the editor-wide undo stack. Terrain strokes and marker edits share it.</summary>
public abstract class MapHistoryEntry
{
    internal abstract void ApplyBefore(NovelMap map);
    internal abstract void ApplyAfter(NovelMap map);
    internal virtual bool MentionsTerrain(Guid definitionId) => false;
}

/// <summary>One undoable terrain edit. Only cells whose value actually changed are stored.</summary>
public sealed class TerrainStroke : MapHistoryEntry
{
    internal TerrainStroke(Dictionary<int, Guid?> before, Dictionary<int, Guid?> after)
    {
        Before = before;
        After = after;
    }

    internal Dictionary<int, Guid?> Before { get; }
    internal Dictionary<int, Guid?> After { get; }

    public void ApplyBefore(TerrainLayer layer)
    {
        foreach (var pair in Before) layer.Cells[pair.Key] = pair.Value;
    }

    public void ApplyAfter(TerrainLayer layer)
    {
        foreach (var pair in After) layer.Cells[pair.Key] = pair.Value;
    }

    internal override void ApplyBefore(NovelMap map) => ApplyBefore(map.Terrain!);
    internal override void ApplyAfter(NovelMap map) => ApplyAfter(map.Terrain!);

    internal override bool MentionsTerrain(Guid definitionId) =>
        Before.ContainsValue(definitionId) || After.ContainsValue(definitionId);
}

public enum MarkerHistoryKind
{
    Add,
    Remove,
    Move
}

/// <summary>
/// One undoable marker gesture. Add/remove keep the original marker object and list position so
/// undoing never replaces ids; move stores only the two positions touched by the drag.
/// </summary>
public sealed class MarkerChange : MapHistoryEntry
{
    internal MarkerChange(MarkerHistoryKind kind, MapMarker marker, int index,
        double beforeX, double beforeY, double afterX, double afterY)
    {
        Kind = kind;
        Marker = marker;
        Id = marker.Id;
        Index = index;
        BeforeX = beforeX;
        BeforeY = beforeY;
        AfterX = afterX;
        AfterY = afterY;
    }

    public MarkerHistoryKind Kind { get; }
    public Guid Id { get; }
    public int Index { get; }
    public double BeforeX { get; }
    public double BeforeY { get; }
    public double AfterX { get; }
    public double AfterY { get; }
    internal MapMarker Marker { get; }

    private MapMarker? Find(NovelMap map) => map.FindMarker(Id) ?? Marker;

    internal override void ApplyBefore(NovelMap map) => Apply(map, before: true);
    internal override void ApplyAfter(NovelMap map) => Apply(map, before: false);

    private void Apply(NovelMap map, bool before)
    {
        var markers = map.Markers ??= new List<MapMarker>();
        switch (Kind)
        {
            case MarkerHistoryKind.Add:
                if (before) markers.RemoveAll(item => item.Id == Id);
                else if (markers.All(item => item.Id != Id)) Insert(markers, Marker);
                break;
            case MarkerHistoryKind.Remove:
                if (before) Insert(markers, Marker);
                else markers.RemoveAll(item => item.Id == Id);
                break;
            case MarkerHistoryKind.Move:
                if (Find(map) is not { } moved) return;
                moved.X = before ? BeforeX : AfterX;
                moved.Y = before ? BeforeY : AfterY;
                break;
        }
    }

    private void Insert(List<MapMarker> markers, MapMarker marker)
    {
        markers.Insert(Math.Clamp(Index, 0, markers.Count), marker);
    }
}

/// <summary>
/// Whole-map snapshot entry used by template application and canvas resizing so structural
/// operations remain cleanly undoable on the shared history stack.
/// </summary>
public sealed class MapSnapshotChange : MapHistoryEntry
{
    private readonly TerrainLayer? beforeTerrain;
    private readonly List<MapMarker> beforeMarkers;
    private readonly TerrainLayer? afterTerrain;
    private readonly List<MapMarker> afterMarkers;

    internal MapSnapshotChange(NovelMap before, NovelMap after)
    {
        beforeTerrain = before.Terrain?.Clone();
        beforeMarkers = before.Markers?.Select(marker => marker.Clone()).ToList() ?? new List<MapMarker>();
        afterTerrain = after.Terrain?.Clone();
        afterMarkers = after.Markers?.Select(marker => marker.Clone()).ToList() ?? new List<MapMarker>();
    }

    internal override void ApplyBefore(NovelMap map)
    {
        map.Terrain = beforeTerrain?.Clone();
        map.Markers = beforeMarkers.Select(marker => marker.Clone()).ToList();
    }

    internal override void ApplyAfter(NovelMap map)
    {
        map.Terrain = afterTerrain?.Clone();
        map.Markers = afterMarkers.Select(marker => marker.Clone()).ToList();
    }

    internal override bool MentionsTerrain(Guid definitionId) =>
        beforeTerrain?.Find(definitionId) != null || afterTerrain?.Find(definitionId) != null;
}

/// <summary>
/// Collects one mouse-down to mouse-up stroke. The first value seen per cell is the pre-stroke
/// value, even when the pointer crosses the same cell several times.
/// </summary>
public sealed class TerrainStrokeBuilder
{
    private readonly TerrainLayer layer;
    internal readonly Dictionary<int, Guid?> BeforeValues = new();
    internal readonly Dictionary<int, Guid?> AfterValues = new();

    internal TerrainStrokeBuilder(TerrainLayer layer) => this.layer = layer;

    public int ChangedCells => BeforeValues.Count(pair => BeforeValues[pair.Key] != AfterValues[pair.Key]);

    public void Set(int index, Guid? value)
    {
        if (index < 0 || index >= layer.Cells.Length) return;
        if (!BeforeValues.ContainsKey(index)) BeforeValues[index] = layer.Cells[index];
        layer.Cells[index] = value;
        AfterValues[index] = value;
    }

    /// <summary>Restores the pre-gesture cells without adding a history entry (Escape).</summary>
    public void Cancel()
    {
        foreach (var pair in BeforeValues) layer.Cells[pair.Key] = pair.Value;
        BeforeValues.Clear();
        AfterValues.Clear();
    }
}

/// <summary>Bounded undo/redo stack for one open map editor session, shared by terrain and markers.</summary>
public sealed class TerrainHistory
{
    public const int Capacity = 100;
    private readonly List<MapHistoryEntry> undo = new();
    private readonly List<MapHistoryEntry> redo = new();

    public int UndoCount => undo.Count;
    public int RedoCount => redo.Count;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    /// <summary>True when the most recent undo/redo touched terrain cells rather than a marker.</summary>
    public bool LastChangeWasTerrain { get; private set; }

    /// <summary>True when the most recent undo/redo replaced a whole map snapshot (template or resize).</summary>
    public bool LastChangeWasSnapshot { get; private set; }

    /// <summary>Cell indices touched by the most recent TerrainStroke undo/redo (null for non-stroke or snapshot).</summary>
    internal IReadOnlyCollection<int>? LastTouchedCells { get; private set; }

    public TerrainStrokeBuilder Begin(TerrainLayer layer) => new(layer);

    private bool Push(MapHistoryEntry entry)
    {
        undo.Add(entry);
        if (undo.Count > Capacity) undo.RemoveAt(0);
        redo.Clear();
        return true;
    }

    /// <summary>Commits only a real change; a no-op stroke adds neither history nor a dirty flag.</summary>
    public bool Commit(TerrainStrokeBuilder builder)
    {
        if (builder.ChangedCells == 0) return false;
        var stroke = new TerrainStroke(new Dictionary<int, Guid?>(builder.BeforeValues),
            new Dictionary<int, Guid?>(builder.AfterValues));
        return Push(stroke);
    }

    /// <summary>Records a marker that has already been added to the map.</summary>
    public bool CommitMarkerAdd(NovelMap map, MapMarker marker)
    {
        int index = map.Markers.IndexOf(marker);
        if (index < 0) return false;
        return Push(new MarkerChange(MarkerHistoryKind.Add, marker, index,
            marker.X, marker.Y, marker.X, marker.Y));
    }

    /// <summary>Records a marker while it is still present; the caller removes it afterwards.</summary>
    public bool CommitMarkerRemove(NovelMap map, MapMarker marker)
    {
        int index = map.Markers.IndexOf(marker);
        if (index < 0) return false;
        return Push(new MarkerChange(MarkerHistoryKind.Remove, marker, index,
            marker.X, marker.Y, marker.X, marker.Y));
    }

    /// <summary>Records one completed drag. Callers compare the positions first; equal positions are a no-op.</summary>
    public bool CommitMarkerMove(NovelMap map, MapMarker marker, double beforeX, double beforeY)
    {
        if (Math.Abs(marker.X - beforeX) < 0.0000001 && Math.Abs(marker.Y - beforeY) < 0.0000001)
            return false;
        int index = map.Markers.IndexOf(marker);
        return Push(new MarkerChange(MarkerHistoryKind.Move, marker, index,
            beforeX, beforeY, marker.X, marker.Y));
    }

    /// <summary>Records a whole-map snapshot change (template application or canvas resize).</summary>
    public bool CommitMapSnapshot(NovelMap before, NovelMap after) => Push(new MapSnapshotChange(before, after));

    /// <summary>Undoes the newest gesture, whatever its kind. Terrain and markers stay in order.</summary>
    public bool Undo(NovelMap map)
    {
        if (undo.Count == 0) return false;
        var entry = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        entry.ApplyBefore(map);
        LastChangeWasSnapshot = entry is MapSnapshotChange;
        LastChangeWasTerrain = entry is TerrainStroke or MapSnapshotChange;
        LastTouchedCells = entry is TerrainStroke stroke ? stroke.Before.Keys : null;
        redo.Add(entry);
        return true;
    }

    public bool Redo(NovelMap map)
    {
        if (redo.Count == 0) return false;
        var entry = redo[^1];
        redo.RemoveAt(redo.Count - 1);
        entry.ApplyAfter(map);
        LastChangeWasSnapshot = entry is MapSnapshotChange;
        LastChangeWasTerrain = entry is TerrainStroke or MapSnapshotChange;
        LastTouchedCells = entry is TerrainStroke stroke ? stroke.After.Keys : null;
        undo.Add(entry);
        return true;
    }

    /// <summary>Terrain-only undo retained for the headless checks and existing callers.</summary>
    public bool Undo(TerrainLayer layer)
    {
        if (undo.Count == 0 || undo[^1] is not TerrainStroke stroke) return false;
        undo.RemoveAt(undo.Count - 1);
        stroke.ApplyBefore(layer);
        LastChangeWasSnapshot = false;
        LastChangeWasTerrain = true;
        redo.Add(stroke);
        return true;
    }

    public bool Redo(TerrainLayer layer)
    {
        if (redo.Count == 0 || redo[^1] is not TerrainStroke stroke) return false;
        redo.RemoveAt(redo.Count - 1);
        stroke.ApplyAfter(layer);
        LastChangeWasSnapshot = false;
        LastChangeWasTerrain = true;
        undo.Add(stroke);
        return true;
    }

    /// <summary>
    /// Drops entries that reference a definition the author just deleted, so a later undo can
    /// never resurrect a cell pointing at a missing terrain.
    /// </summary>
    public void Forget(Guid definitionId)
    {
        undo.RemoveAll(entry => entry.MentionsTerrain(definitionId));
        redo.RemoveAll(entry => entry.MentionsTerrain(definitionId));
    }

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
    }
}

public enum BrushShape
{
    Square,
    Circle
}

/// <summary>Grid maths shared by the surface, tests, and the fill/replace commands.</summary>
public static class TerrainPainter
{
    /// <summary>All cells a brush of 1, 3, 5, or 7 covers, clipped to the layer bounds.</summary>
    public static IEnumerable<int> Brush(TerrainLayer layer, int x, int y, int size) =>
        Brush(layer, x, y, size, BrushShape.Square);

    /// <summary>All cells a square or circular brush of 1, 3, 5, or 7 covers, clipped to the layer bounds.</summary>
    public static IEnumerable<int> Brush(TerrainLayer layer, int x, int y, int size, BrushShape shape)
    {
        int radius = size switch { 1 => 0, 3 => 1, 5 => 2, 7 => 3, _ => 0 };
        double circleLimit = radius == 1 ? 1.5 : radius * radius + 1.0;
        for (int dy = -radius; dy <= radius; dy++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (shape == BrushShape.Circle && radius > 0 && dx * dx + dy * dy > circleLimit)
                continue;
            int px = x + dx, py = y + dy;
            if (layer.InBounds(px, py)) yield return layer.Index(px, py);
        }
    }

    /// <summary>Bresenham line from one cell to another, including both ends.</summary>
    public static IEnumerable<int> Line(TerrainLayer layer, int x0, int y0, int x1, int y1)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        while (true)
        {
            if (layer.InBounds(x0, y0)) yield return layer.Index(x0, y0);
            if (x0 == x1 && y0 == y1) yield break;
            int twice = error * 2;
            if (twice >= dy) { error += dy; x0 += sx; }
            if (twice <= dx) { error += dx; y0 += sy; }
        }
    }

    /// <summary>Cells touched by a brush dragged between two cells, interpolated so fast drags do not gap.</summary>
    public static IEnumerable<int> Stroke(TerrainLayer layer, int x0, int y0, int x1, int y1, int size) =>
        Stroke(layer, x0, y0, x1, y1, size, BrushShape.Square);

    /// <summary>Cells touched by a square or circular brush dragged between two cells.</summary>
    public static IEnumerable<int> Stroke(TerrainLayer layer, int x0, int y0, int x1, int y1, int size, BrushShape shape)
    {
        var seen = new HashSet<int>();
        foreach (int index in Line(layer, x0, y0, x1, y1))
        {
            int x = index % layer.Width, y = index / layer.Width;
            foreach (int brush in Brush(layer, x, y, size, shape))
                if (seen.Add(brush)) yield return brush;
        }
    }

    /// <summary>Four-connected same-value region, including the clicked cell. Empty cells can be filled.</summary>
    public static IEnumerable<int> Region(TerrainLayer layer, int x, int y)
    {
        if (!layer.InBounds(x, y)) yield break;
        int w = layer.Width, h = layer.Height;
        Guid?[] cells = layer.Cells;
        int start = y * w + x;
        Guid? value = cells[start];
        var seen = new bool[cells.Length];
        var queue = new Queue<int>(256);
        seen[start] = true;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int idx = queue.Dequeue();
            yield return idx;
            int cx = idx % w;
            int cy = idx / w;
            if (cx > 0)
            {
                int n = idx - 1;
                if (!seen[n] && cells[n] == value) { seen[n] = true; queue.Enqueue(n); }
            }
            if (cx + 1 < w)
            {
                int n = idx + 1;
                if (!seen[n] && cells[n] == value) { seen[n] = true; queue.Enqueue(n); }
            }
            if (cy > 0)
            {
                int n = idx - w;
                if (!seen[n] && cells[n] == value) { seen[n] = true; queue.Enqueue(n); }
            }
            if (cy + 1 < h)
            {
                int n = idx + w;
                if (!seen[n] && cells[n] == value) { seen[n] = true; queue.Enqueue(n); }
            }
        }
    }
}
