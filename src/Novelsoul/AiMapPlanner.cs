using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static Novelsoul.Localization;

namespace Novelsoul;

public enum AiMapStyle
{
    Continent,
    Archipelago,
    Valley,
    Coastline,
    InlandBasin,
    CityDistrict
}

public enum AiMapApplyMode
{
    ReplaceCurrentLayer,
    CreateSubMap
}

public sealed class AiMapPathPoint
{
    public double X { get; set; }
    public double Y { get; set; }

    public AiMapPathPoint() { }
    public AiMapPathPoint(double x, double y) { X = x; Y = y; }
}

public static class AiTerrainKeys
{
    public const string Grass = "grass";
    public const string Water = "water";
    public const string Sand = "sand";
    public const string MudRoad = "mud-road";
    public const string Rock = "rock";
    public const string Forest = "forest";
    public const string Building = "building";
    public const string Snow = "snow";
}

public sealed class AiMapRegionPlan
{
    public string Name { get; set; } = "";
    public string TerrainKey { get; set; } = AiTerrainKeys.Grass;
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.5;
    public double Radius { get; set; } = 0.18;
}

public sealed class AiMapRiverPlan
{
    public string Name { get; set; } = "";
    public List<AiMapPathPoint> Points { get; set; } = new();
}

public sealed class AiMapRoadPlan
{
    public string Name { get; set; } = "";
    public List<AiMapPathPoint> Points { get; set; } = new();
}

public sealed class AiMapMarkerPlan
{
    public string Name { get; set; } = "";
    public MapMarkerKind Kind { get; set; } = MapMarkerKind.City;
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.5;
    public string Notes { get; set; } = "";
    [JsonIgnore] public bool Included { get; set; } = true;
}

public sealed class AiMapPlan
{
    public AiMapStyle WorldStyle { get; set; } = AiMapStyle.Continent;
    public int Width { get; set; } = 48;
    public int Height { get; set; } = 48;
    public int Seed { get; set; } = 2026;
    public string Summary { get; set; } = "";
    public List<AiMapRegionPlan> Regions { get; set; } = new();
    public List<AiMapRiverPlan> Rivers { get; set; } = new();
    public List<AiMapRoadPlan> Roads { get; set; } = new();
    public List<AiMapMarkerPlan> Markers { get; set; } = new();
}

public sealed record AiMapPlanRequest(
    string Prompt,
    AiMapStyle Style = AiMapStyle.Continent,
    int Size = 48,
    int Seed = 2026,
    bool IncludeCodexContext = true);

public sealed record AiMapPlanResult(
    bool Success,
    AiMapPlan? Plan,
    AiErrorKind ErrorKind,
    string ErrorMessage,
    string RawResponse = "");

/// <summary>
/// Pure C# AI map planner (zero WPF dependencies). Converts author prompts + optional single-book
/// geography codex context into structured <see cref="AiMapPlan"/> via Ollama JSON Schema.
/// </summary>
public static class AiMapPlanner
{
    public const string PlanJsonSchema = """
        {
          "type": "object",
          "properties": {
            "world_style": {
              "type": "string",
              "enum": ["continent", "archipelago", "valley", "coastline", "inland_basin", "city_district"]
            },
            "summary": { "type": "string" },
            "regions": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "terrain": {
                    "type": "string",
                    "enum": ["grass", "water", "sand", "mud-road", "rock", "forest", "building", "snow"]
                  },
                  "x": { "type": "number" },
                  "y": { "type": "number" },
                  "radius": { "type": "number" }
                },
                "required": ["name", "terrain", "x", "y", "radius"]
              }
            },
            "rivers": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "points": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "properties": {
                        "x": { "type": "number" },
                        "y": { "type": "number" }
                      },
                      "required": ["x", "y"]
                    }
                  }
                },
                "required": ["name", "points"]
              }
            },
            "roads": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "points": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "properties": {
                        "x": { "type": "number" },
                        "y": { "type": "number" }
                      },
                      "required": ["x", "y"]
                    }
                  }
                },
                "required": ["name", "points"]
              }
            },
            "markers": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "kind": {
                    "type": "string",
                    "enum": ["Village", "City", "Mountain", "Forest", "Cave", "Port", "Region", "Sect", "SecretRealm", "Ruins"]
                  },
                  "x": { "type": "number" },
                  "y": { "type": "number" },
                  "notes": { "type": "string" }
                },
                "required": ["name", "kind", "x", "y", "notes"]
              }
            }
          },
          "required": ["world_style", "summary", "regions", "rivers", "roads", "markers"]
        }
        """;

    public static string BuildBookGeoContext(Book? book, AiHardwareTier tier)
    {
        if (book == null) return "";
        int maxChars = tier switch
        {
            AiHardwareTier.Light => 900,
            AiHardwareTier.Enhanced => 3200,
            _ => 1800
        };

        var sb = new StringBuilder();
        var geoMemos = MemoModel.Active(book)
            .Where(m =>
            {
                string? sysKey = CodexRules.FindFolder(book, m.FolderId)?.SystemKey;
                return string.Equals(sysKey, CodexRules.PlacesKey, StringComparison.OrdinalIgnoreCase);
            })
            .Take(16)
            .ToList();

        if (geoMemos.Count > 0)
        {
            sb.Append("【本书地理设定】\n");
            foreach (Memo m in geoMemos)
            {
                string title = string.IsNullOrWhiteSpace(m.Title) ? "未命名地点" : m.Title.Trim();
                string body = (m.Text ?? "").Replace("\r", "").Replace("\n", " ").Trim();
                if (body.Length > 100) body = body[..100] + "…";
                sb.Append("- ").Append(title);
                if (body.Length > 0) sb.Append("：").Append(body);
                sb.Append('\n');
                if (sb.Length >= maxChars) break;
            }
        }

        if (sb.Length < maxChars && book.Map?.Markers is { Count: > 0 } existingMarkers)
        {
            sb.Append("【已有地图标记】");
            sb.Append(string.Join("、", existingMarkers.Take(12).Select(m => m.Name)));
            sb.Append('\n');
        }

        string text = sb.ToString().Trim();
        return text.Length > maxChars ? text[..maxChars] + "…" : text;
    }

    public static List<AiChatMessage> BuildMessages(Book? book, AiMapPlanRequest request, AiHardwareTier tier)
    {
        string styleKey = StyleToWire(request.Style);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.MapPlanner);
        string sys = skill.SystemPrompt;

        var userSb = new StringBuilder();
        if (book != null)
            userSb.Append("【当前作品】《").Append(book.Title).Append("》\n");
        userSb.Append("【期望骨架风格】").Append(styleKey).Append('\n');
        userSb.Append("【作者地理需求】\n").Append((request.Prompt ?? "").Trim()).Append('\n');

        if (request.IncludeCodexContext && book != null)
        {
            string geo = BuildBookGeoContext(book, tier);
            if (!string.IsNullOrWhiteSpace(geo))
                userSb.Append('\n').Append(geo);
        }

        return new List<AiChatMessage>
        {
            new("system", sys),
            new("user", userSb.ToString().Trim())
        };
    }

    public static async Task<AiMapPlanResult> GeneratePlanAsync(
        OllamaClient client,
        AiSettings settings,
        Book? book,
        AiMapPlanRequest request,
        CancellationToken ct = default)
    {
        AiTierPreset preset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.MapPlanner);
        var chatReq = new AiChatRequest
        {
            Endpoint = settings.Endpoint,
            AllowLanEndpoint = settings.AllowLanEndpoint,
            Model = settings.Model,
            Messages = BuildMessages(book, request, settings.Tier),
            Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature),
            NumCtx = preset.OllamaNumCtx
        };

        AiStructuredRetryResult res = await client.GenerateStructuredWithRetryAsync(
            chatReq,
            PlanJsonSchema,
            ValidatePlanOutput,
            skill.ValidatorRetryHints,
            maxRetries: 1,
            ct).ConfigureAwait(false);
        if (!res.Success)
            return new AiMapPlanResult(false, null, res.ErrorKind, res.ErrorMessage, res.Content);

        if (!TryParsePlanJson(res.Content, request, out AiMapPlan plan, out string? parseErr))
        {
            return new AiMapPlanResult(false, null, AiErrorKind.InvalidResponse,
                parseErr ?? T("Ai.Err.InvalidResponse", "JSON"), res.Content);
        }

        return new AiMapPlanResult(true, plan, AiErrorKind.None, "", res.Content);
    }

    /// <summary>
    /// Validates map-plan JSON: 6 root keys, valid enums, coordinates within [0.06, 0.94],
    /// and non-overlapping marker spacing.
    /// </summary>
    public static AiStructuredValidationResult ValidatePlanOutput(string? rawJson)
    {
        string cleaned = AiLoreExtractor.UnwrapJsonText(rawJson);
        if (string.IsNullOrWhiteSpace(cleaned))
            return AiStructuredValidationResult.Fail("输出为空，缺少合法 JSON 对象。");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(cleaned);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return AiStructuredValidationResult.Fail("根节点必须是 JSON 对象。");

            string[] requiredRoot = { "world_style", "summary", "regions", "rivers", "roads", "markers" };
            foreach (string key in requiredRoot)
            {
                if (!root.TryGetProperty(key, out _))
                    return AiStructuredValidationResult.Fail($"缺少根字段 '{key}'。");
            }

            string styleStr = ReadString(root, "world_style").ToLowerInvariant();
            if (styleStr is not ("continent" or "archipelago" or "valley" or "coastline" or "inland_basin" or "city_district"))
                return AiStructuredValidationResult.Fail($"非法 world_style '{styleStr}'。");

            if (root.TryGetProperty("regions", out JsonElement regArr) && regArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in regArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string terrain = ReadString(item, "terrain").ToLowerInvariant();
                    if (terrain is not ("grass" or "water" or "sand" or "mud-road" or "rock" or "forest" or "building" or "snow"))
                        return AiStructuredValidationResult.Fail($"区域 '{ReadString(item, "name")}' 的地形 '{terrain}' 非法。");

                    double rx = ReadDouble(item, "x", double.NaN);
                    double ry = ReadDouble(item, "y", double.NaN);
                    if (double.IsNaN(rx) || double.IsNaN(ry) || rx < 0.06 || rx > 0.94 || ry < 0.06 || ry > 0.94)
                        return AiStructuredValidationResult.Fail($"区域 '{ReadString(item, "name")}' 坐标 ({rx:F2}, {ry:F2}) 超出 [0.06, 0.94]。");
                }
            }

            var markerCoords = new List<(string Name, double X, double Y)>();
            if (root.TryGetProperty("markers", out JsonElement mkArr) && mkArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in mkArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string name = ReadString(item, "name");
                    string kindStr = ReadString(item, "kind");
                    if (!Enum.TryParse<MapMarkerKind>(kindStr, ignoreCase: true, out MapMarkerKind mkKind) || mkKind == MapMarkerKind.Custom)
                        return AiStructuredValidationResult.Fail($"标记 '{name}' 的类型 '{kindStr}' 非法。");

                    double mx = ReadDouble(item, "x", double.NaN);
                    double my = ReadDouble(item, "y", double.NaN);
                    if (double.IsNaN(mx) || double.IsNaN(my) || mx < 0.06 || mx > 0.94 || my < 0.06 || my > 0.94)
                        return AiStructuredValidationResult.Fail($"标记 '{name}' 坐标 ({mx:F2}, {my:F2}) 超出 [0.06, 0.94]。");

                    markerCoords.Add((name, mx, my));
                }
            }

            for (int i = 0; i < markerCoords.Count; i++)
            {
                for (int j = i + 1; j < markerCoords.Count; j++)
                {
                    double dx = markerCoords[i].X - markerCoords[j].X;
                    double dy = markerCoords[i].Y - markerCoords[j].Y;
                    if (dx * dx + dy * dy < 0.0016)
                    {
                        return AiStructuredValidationResult.Fail(
                            $"标记 '{markerCoords[i].Name}' 与 '{markerCoords[j].Name}' 距离过近（过度堆叠），请分散坐标间距。");
                    }
                }
            }

            return AiStructuredValidationResult.Ok;
        }
        catch (JsonException ex)
        {
            return AiStructuredValidationResult.Fail($"JSON 解析失败：{ex.Message}");
        }
    }

    public static bool TryParsePlanJson(
        string? rawJson,
        AiMapPlanRequest fallbackRequest,
        out AiMapPlan plan,
        out string? error)
    {
        int size = Math.Clamp(fallbackRequest.Size, TerrainLayer.MinSize, 128);
        plan = new AiMapPlan
        {
            WorldStyle = fallbackRequest.Style,
            Width = size,
            Height = size,
            Seed = fallbackRequest.Seed
        };
        error = null;

        string cleaned = AiLoreExtractor.UnwrapJsonText(rawJson);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            error = T("Ai.Err.InvalidResponse", "empty");
            return false;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(cleaned);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = T("Ai.Err.InvalidResponse", "object");
                return false;
            }

            if (root.TryGetProperty("world_style", out JsonElement styleEl) && styleEl.ValueKind == JsonValueKind.String)
                plan.WorldStyle = ParseStyle(styleEl.GetString(), fallbackRequest.Style);

            if (root.TryGetProperty("summary", out JsonElement sumEl) && sumEl.ValueKind == JsonValueKind.String)
                plan.Summary = (sumEl.GetString() ?? "").Trim();

            if (root.TryGetProperty("regions", out JsonElement regArr) && regArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in regArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string name = ReadString(item, "name");
                    string terrain = NormalizeTerrainKey(ReadString(item, "terrain"));
                    double x = ClampCoord(ReadDouble(item, "x", 0.5));
                    double y = ClampCoord(ReadDouble(item, "y", 0.5));
                    double r = Math.Clamp(ReadDouble(item, "radius", 0.18), 0.06, 0.48);
                    plan.Regions.Add(new AiMapRegionPlan
                    {
                        Name = name,
                        TerrainKey = terrain,
                        X = x,
                        Y = y,
                        Radius = r
                    });
                }
            }

            if (root.TryGetProperty("rivers", out JsonElement rivArr) && rivArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in rivArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    List<AiMapPathPoint> pts = ReadPoints(item);
                    if (pts.Count >= 2)
                        plan.Rivers.Add(new AiMapRiverPlan { Name = ReadString(item, "name"), Points = pts });
                }
            }

            if (root.TryGetProperty("roads", out JsonElement roadArr) && roadArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in roadArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    List<AiMapPathPoint> pts = ReadPoints(item);
                    if (pts.Count >= 2)
                        plan.Roads.Add(new AiMapRoadPlan { Name = ReadString(item, "name"), Points = pts });
                }
            }

            if (root.TryGetProperty("markers", out JsonElement mkArr) && mkArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in mkArr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string name = ReadString(item, "name");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    MapMarkerKind kind = ParseMarkerKind(ReadString(item, "kind"));
                    double x = ClampCoord(ReadDouble(item, "x", 0.5));
                    double y = ClampCoord(ReadDouble(item, "y", 0.5));
                    string notes = ReadString(item, "notes");
                    plan.Markers.Add(new AiMapMarkerPlan
                    {
                        Name = name,
                        Kind = kind,
                        X = x,
                        Y = y,
                        Notes = notes,
                        Included = true
                    });
                }
            }

            return true;
        }
        catch (JsonException ex)
        {
            error = T("Ai.Err.InvalidResponse", ex.Message);
            return false;
        }
    }

    public static string StyleToWire(AiMapStyle style) => style switch
    {
        AiMapStyle.Archipelago => "archipelago",
        AiMapStyle.Valley => "valley",
        AiMapStyle.Coastline => "coastline",
        AiMapStyle.InlandBasin => "inland_basin",
        AiMapStyle.CityDistrict => "city_district",
        _ => "continent"
    };

    public static AiMapStyle ParseStyle(string? raw, AiMapStyle fallback = AiMapStyle.Continent) =>
        (raw ?? "").Trim().ToLowerInvariant() switch
        {
            "archipelago" => AiMapStyle.Archipelago,
            "valley" => AiMapStyle.Valley,
            "coastline" => AiMapStyle.Coastline,
            "inland_basin" => AiMapStyle.InlandBasin,
            "city_district" => AiMapStyle.CityDistrict,
            "continent" => AiMapStyle.Continent,
            _ => fallback
        };

    private static string NormalizeTerrainKey(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "water" or "sea" or "ocean" or "river" or "lake" => AiTerrainKeys.Water,
        "sand" or "desert" or "beach" => AiTerrainKeys.Sand,
        "mud-road" or "road" => AiTerrainKeys.MudRoad,
        "rock" or "mountain" or "hill" => AiTerrainKeys.Rock,
        "forest" or "woods" or "jungle" => AiTerrainKeys.Forest,
        "building" or "city" or "town" or "wall" => AiTerrainKeys.Building,
        "snow" or "ice" or "tundra" => AiTerrainKeys.Snow,
        _ => AiTerrainKeys.Grass
    };

    private static MapMarkerKind ParseMarkerKind(string? raw)
    {
        if (Enum.TryParse<MapMarkerKind>((raw ?? "").Trim(), ignoreCase: true, out MapMarkerKind parsed) &&
            parsed != MapMarkerKind.Custom)
        {
            return parsed;
        }
        return MapMarkerKind.City;
    }

    private static List<AiMapPathPoint> ReadPoints(JsonElement obj)
    {
        var list = new List<AiMapPathPoint>();
        if (!obj.TryGetProperty("points", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            return list;
        foreach (JsonElement pt in arr.EnumerateArray())
        {
            if (pt.ValueKind != JsonValueKind.Object) continue;
            list.Add(new AiMapPathPoint(
                ClampCoord(ReadDouble(pt, "x", 0.5)),
                ClampCoord(ReadDouble(pt, "y", 0.5))));
        }
        return list;
    }

    private static string ReadString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? "").Trim()
            : "";

    private static double ReadDouble(JsonElement obj, string prop, double fallback)
    {
        if (!obj.TryGetProperty(prop, out JsonElement el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double d) && !double.IsNaN(d) && !double.IsInfinity(d))
            return d;
        return fallback;
    }

    private static double ClampCoord(double v) => Math.Clamp(v, 0.06, 0.94);
}

/// <summary>
/// Deterministic procedural pixel-map generator (zero WPF dependencies).
/// Converts <see cref="AiMapPlan"/> into a valid <see cref="NovelMap"/> with 8-tile terrain palette,
/// multi-octave noise heightmap, regions, rivers, roads, and land-snapped markers.
/// </summary>
public static class ProceduralMapGenerator
{
    public static NovelMap Generate(
        AiMapPlan plan,
        int? seedOverride = null,
        int? sizeOverride = null,
        Book? linkBook = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        int size = Math.Clamp(sizeOverride ?? plan.Width, TerrainLayer.MinSize, 128);
        int seed = seedOverride ?? plan.Seed;

        var layer = TerrainPresets.Create(size, size);
        // Ensure all 8 TileSet terrain keys exist in Definitions so AI regions can use building & snow too.
        var byKey = new Dictionary<string, TerrainDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (TerrainDefinition def in layer.Definitions)
        {
            if (!string.IsNullOrWhiteSpace(def.AssetKey))
                byKey[def.AssetKey!] = def;
        }
        if (!byKey.ContainsKey(AiTerrainKeys.Building))
        {
            var bDef = new TerrainDefinition { AssetKey = AiTerrainKeys.Building, Name = T("M.Terrain.Preset.Building"), Color = "#D8B47A" };
            layer.Definitions.Add(bDef);
            byKey[AiTerrainKeys.Building] = bDef;
        }
        if (!byKey.ContainsKey(AiTerrainKeys.Snow))
        {
            var sDef = new TerrainDefinition { AssetKey = AiTerrainKeys.Snow, Name = T("M.Terrain.Preset.Snow"), Color = "#EDF2F4" };
            layer.Definitions.Add(sDef);
            byKey[AiTerrainKeys.Snow] = sDef;
        }

        Guid IdOf(string key) => byKey.TryGetValue(key, out TerrainDefinition? d) ? d.Id : byKey[AiTerrainKeys.Grass].Id;

        Guid grassId = IdOf(AiTerrainKeys.Grass);
        Guid waterId = IdOf(AiTerrainKeys.Water);
        Guid sandId = IdOf(AiTerrainKeys.Sand);
        Guid roadId = IdOf(AiTerrainKeys.MudRoad);
        Guid rockId = IdOf(AiTerrainKeys.Rock);
        Guid forestId = IdOf(AiTerrainKeys.Forest);
        Guid buildingId = IdOf(AiTerrainKeys.Building);
        Guid snowId = IdOf(AiTerrainKeys.Snow);

        // 1. Base heightmap & moisture from deterministic multi-octave value noise
        double[,] height = new double[size, size];
        double[,] moisture = new double[size, size];

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double nx = (x + 0.5) / size;
            double ny = (y + 0.5) / size;
            double n = Fbm(nx * 4.2, ny * 4.2, seed, 4);
            double m = Fbm(nx * 3.5 + 11.3, ny * 3.5 + 7.1, seed ^ 0x5F3759DF, 3);
            double h = ShapeHeight(plan.WorldStyle, nx, ny, n);
            height[x, y] = h;
            moisture[x, y] = m;

            Guid tile = ClassifyBiome(plan.WorldStyle, h, m, grassId, waterId, sandId, rockId, forestId, buildingId, snowId);
            layer.Cells[y * size + x] = tile;
        }

        // 2. Paint AI-planned regions with organic noisy edges
        foreach (AiMapRegionPlan reg in plan.Regions)
        {
            Guid tileId = IdOf(reg.TerrainKey);
            double cx = reg.X * size;
            double cy = reg.Y * size;
            double rad = Math.Max(2.5, reg.Radius * size);
            int minX = Math.Max(0, (int)Math.Floor(cx - rad - 2));
            int maxX = Math.Min(size - 1, (int)Math.Ceiling(cx + rad + 2));
            int minY = Math.Max(0, (int)Math.Floor(cy - rad - 2));
            int maxY = Math.Min(size - 1, (int)Math.Ceiling(cy + rad + 2));

            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                double dist = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                double jitter = (ValueNoise(x * 0.35, y * 0.35, seed + 97) - 0.5) * rad * 0.45;
                if (dist <= rad + jitter)
                {
                    layer.Cells[y * size + x] = tileId;
                }
            }
        }

        // 3. Carve rivers (water)
        foreach (AiMapRiverPlan river in plan.Rivers)
        {
            CarvePolyline(layer, river.Points, waterId, thickness: size >= 64 ? 1 : 0, size);
        }

        // 4. Carve roads (mud-road), avoiding overwriting deep water if possible (bridges allowed only on 1-cell)
        foreach (AiMapRoadPlan road in plan.Roads)
        {
            CarvePolyline(layer, road.Points, roadId, thickness: 0, size);
        }

        // 5. Place markers (snap non-port markers to nearest land if they fell on water)
        var map = new NovelMap { Terrain = layer };
        var memoLookup = BuildMemoLookup(linkBook);

        foreach (AiMapMarkerPlan mk in plan.Markers)
        {
            if (!mk.Included || string.IsNullOrWhiteSpace(mk.Name)) continue;
            int gx = Math.Clamp((int)Math.Round(mk.X * (size - 1)), 0, size - 1);
            int gy = Math.Clamp((int)Math.Round(mk.Y * (size - 1)), 0, size - 1);

            if (mk.Kind != MapMarkerKind.Port && layer.Cells[gy * size + gx] == waterId)
            {
                (gx, gy) = FindNearestLand(layer, gx, gy, waterId);
            }

            double finalX = Math.Clamp((gx + 0.5) / size, 0.04, 0.96);
            double finalY = Math.Clamp((gy + 0.5) / size, 0.04, 0.96);

            Guid? linkedMemoId = null;
            if (memoLookup.TryGetValue(mk.Name.Trim(), out Guid matchedMemo))
                linkedMemoId = matchedMemo;

            map.Markers.Add(new MapMarker
            {
                Name = mk.Name.Trim(),
                Kind = mk.Kind,
                X = finalX,
                Y = finalY,
                Notes = mk.Notes ?? "",
                MemoId = linkedMemoId
            });
        }

        return map;
    }

    private static Dictionary<string, Guid> BuildMemoLookup(Book? book)
    {
        var dict = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        if (book == null) return dict;
        foreach (Memo m in MemoModel.Active(book))
        {
            string key = (m.Title ?? "").Trim();
            if (key.Length > 0 && !dict.ContainsKey(key))
                dict[key] = m.Id;
        }
        return dict;
    }

    private static (int X, int Y) FindNearestLand(TerrainLayer layer, int startX, int startY, Guid waterId)
    {
        int size = layer.Width;
        int bestX = startX, bestY = startY;
        int bestDistSq = int.MaxValue;
        int maxR = Math.Min(size, 12);
        for (int dy = -maxR; dy <= maxR; dy++)
        for (int dx = -maxR; dx <= maxR; dx++)
        {
            int nx = startX + dx;
            int ny = startY + dy;
            if (nx < 0 || ny < 0 || nx >= size || ny >= layer.Height) continue;
            if (layer.Cells[ny * size + nx] == waterId) continue;
            int d2 = dx * dx + dy * dy;
            if (d2 < bestDistSq)
            {
                bestDistSq = d2;
                bestX = nx;
                bestY = ny;
            }
        }
        return (bestX, bestY);
    }

    private static void CarvePolyline(TerrainLayer layer, List<AiMapPathPoint> pts, Guid tileId, int thickness, int size)
    {
        for (int i = 0; i < pts.Count - 1; i++)
        {
            double x0 = pts[i].X * (size - 1);
            double y0 = pts[i].Y * (size - 1);
            double x1 = pts[i + 1].X * (size - 1);
            double y1 = pts[i + 1].Y * (size - 1);
            int steps = Math.Max(4, (int)Math.Ceiling(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) * 2));
            for (int s = 0; s <= steps; s++)
            {
                double t = (double)s / steps;
                int cx = (int)Math.Round(x0 + (x1 - x0) * t);
                int cy = (int)Math.Round(y0 + (y1 - y0) * t);
                for (int dy = -thickness; dy <= thickness; dy++)
                for (int dx = -thickness; dx <= thickness; dx++)
                {
                    int px = cx + dx;
                    int py = cy + dy;
                    if (layer.InBounds(px, py))
                        layer.Cells[py * size + px] = tileId;
                }
            }
        }
    }

    private static double ShapeHeight(AiMapStyle style, double nx, double ny, double noise)
    {
        double dx = (nx - 0.5) * 2.0;
        double dy = (ny - 0.5) * 2.0;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        return style switch
        {
            AiMapStyle.Archipelago => noise * 0.92 - dist * 0.35 + 0.08,
            AiMapStyle.Coastline => noise * 0.72 + (0.5 - nx) * 0.45 + 0.35,
            AiMapStyle.Valley => noise * 0.60 + Math.Abs(nx - 0.5) * 0.62 + 0.25,
            AiMapStyle.InlandBasin => noise * 0.65 + Math.Max(0, dist - 0.45) * 0.55 + 0.28,
            AiMapStyle.CityDistrict => 0.55 + noise * 0.18,
            _ => noise * 0.78 + (1.0 - dist * 0.85) * 0.42 // Continent
        };
    }

    private static Guid ClassifyBiome(
        AiMapStyle style,
        double h,
        double m,
        Guid grass,
        Guid water,
        Guid sand,
        Guid rock,
        Guid forest,
        Guid building,
        Guid snow)
    {
        if (style == AiMapStyle.CityDistrict)
        {
            if (h > 0.66) return building;
            if (m > 0.62) return forest;
            return grass;
        }
        if (h < 0.36) return water;
        if (h < 0.42) return sand;
        if (h > 0.82) return snow;
        if (h > 0.71) return rock;
        if (m > 0.56) return forest;
        return grass;
    }

    private static double Fbm(double x, double y, int seed, int octaves)
    {
        double sum = 0;
        double amp = 0.5;
        double freq = 1.0;
        double norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x * freq, y * freq, seed + i * 1013) * amp;
            norm += amp;
            amp *= 0.5;
            freq *= 2.0;
        }
        return norm > 0 ? sum / norm : 0.5;
    }

    private static double ValueNoise(double x, double y, int seed)
    {
        int ix = (int)Math.Floor(x);
        int iy = (int)Math.Floor(y);
        double fx = x - ix;
        double fy = y - iy;
        double ux = fx * fx * (3.0 - 2.0 * fx);
        double uy = fy * fy * (3.0 - 2.0 * fy);

        double a = Hash01(ix, iy, seed);
        double b = Hash01(ix + 1, iy, seed);
        double c = Hash01(ix, iy + 1, seed);
        double d = Hash01(ix + 1, iy + 1, seed);

        return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
    }

    private static double Hash01(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x00FFFFFF) / 16777215.0;
        }
    }
}
