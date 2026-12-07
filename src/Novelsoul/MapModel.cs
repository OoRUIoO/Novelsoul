using System.ComponentModel;
using System.Text.Json.Serialization;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>The small, fixed icon set offered before a custom icon name is needed.</summary>
public enum MapMarkerKind
{
    Village,
    City,
    Mountain,
    Forest,
    Cave,
    Port,
    Custom,
    Region,
    Sect,
    SecretRealm,
    Ruins
}

/// <summary>
/// One place marker. Coordinates are normalised to the map square: 0,0 is the top-left and
/// 1,1 the bottom-right. The card/codex links are stable IDs, so renaming never breaks a link.
/// </summary>
public sealed class MapMarker : INotifyPropertyChanged
{
    private string name = T("M.NewMarkerDefault");
    private string notes = "";
    private string customIcon = "";
    private double x = 0.5;
    private double y = 0.5;

    public event PropertyChangedEventHandler? PropertyChanged;

    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();

    [JsonRequired]
    public string Name
    {
        get => name;
        set
        {
            if (name == value) return;
            name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    [JsonRequired] public MapMarkerKind Kind { get; set; } = MapMarkerKind.Village;

    /// <summary>Only used by <see cref="MapMarkerKind.Custom"/>; blank for the built-in icons.</summary>
    public string CustomIcon
    {
        get => customIcon;
        set
        {
            if (customIcon == value) return;
            customIcon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CustomIcon)));
        }
    }

    [JsonRequired]
    public double X
    {
        get => x;
        set
        {
            if (x.Equals(value)) return;
            x = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(X)));
        }
    }

    [JsonRequired]
    public double Y
    {
        get => y;
        set
        {
            if (y.Equals(value)) return;
            y = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Y)));
        }
    }

    [JsonRequired]
    public string Notes
    {
        get => notes;
        set
        {
            if (notes == value) return;
            notes = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Notes)));
        }
    }

    /// <summary>Optional same-book knowledge-card ID. Null means the marker stands alone.</summary>
    public Guid? CardId { get; set; }

    /// <summary>Optional child sub-map ID. Only depth-1 and depth-2 markers may own a child map.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ChildMapId { get; set; }

    /// <summary>Optional same-book codex entry (Memo) ID linked to this place.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? MemoId { get; set; }

    public string DisplayIcon => Kind == MapMarkerKind.Custom && !string.IsNullOrWhiteSpace(CustomIcon)
        ? CustomIcon.Trim()
        : MapIcons.Label(Kind);

    public MapMarker Clone() => new()
    {
        Id = Id,
        Name = Name,
        Kind = Kind,
        CustomIcon = CustomIcon,
        X = X,
        Y = Y,
        Notes = Notes,
        CardId = CardId,
        ChildMapId = ChildMapId,
        MemoId = MemoId
    };
}

/// <summary>
/// One child map mounted flat under the root <see cref="NovelMap.SubMaps"/> list.
/// Only depth 2 (Region) and depth 3 (City / Sect / SecretRealm / Ruins detail) are allowed.
/// </summary>
public sealed class SubMapEntry
{
    public const int MinDepth = 2;
    public const int MaxDepth = 3;

    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public Guid ParentMapId { get; set; }
    [JsonRequired] public Guid ParentMarkerId { get; set; }
    [JsonRequired] public string Name { get; set; } = "";
    [JsonRequired] public int Depth { get; set; } = MinDepth;
    [JsonRequired] public NovelMap Map { get; set; } = new();

    public SubMapEntry Clone()
    {
        var clonedMap = Map?.Clone() ?? new NovelMap();
        clonedMap.SubMaps = null;
        return new SubMapEntry
        {
            Id = Id,
            ParentMapId = ParentMapId,
            ParentMarkerId = ParentMarkerId,
            Name = Name,
            Depth = Depth,
            Map = clonedMap
        };
    }
}

/// <summary>One map per book (depth 1 root) plus optional flat depth-2 / depth-3 child sub-maps.</summary>
public sealed class NovelMap
{
    public const int MaxHierarchyDepth = 3;

    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public List<MapMarker> Markers { get; set; } = new();

    /// <summary>Optional painted terrain layer. Null for maps that never used the terrain tools.</summary>
    public TerrainLayer? Terrain { get; set; }

    /// <summary>Flat list of depth-2 and depth-3 child maps. Always null on child maps themselves.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SubMapEntry>? SubMaps { get; set; }

    /// <summary>A map with painted terrain or child sub-maps is not empty even when it has no place markers.</summary>
    public bool IsEmpty => (Markers == null || Markers.Count == 0)
        && (Terrain == null || Terrain.IsEmpty)
        && (SubMaps == null || SubMaps.Count == 0);

    public NovelMap Clone() => new()
    {
        Id = Id,
        Markers = Markers?.Select(marker => marker.Clone()).ToList() ?? new List<MapMarker>(),
        Terrain = Terrain?.Clone(),
        SubMaps = SubMaps is { Count: > 0 } ? SubMaps.Select(sub => sub.Clone()).ToList() : null
    };

    public MapMarker? FindMarker(Guid id) => Markers?.FirstOrDefault(marker => marker.Id == id);

    public SubMapEntry? FindSubMap(Guid subMapId) => SubMaps?.FirstOrDefault(entry => entry.Id == subMapId);

    public NovelMap? ResolveMap(Guid mapId) => mapId == Id ? this : FindSubMap(mapId)?.Map;

    public int GetDepth(Guid mapId) => mapId == Id ? 1 : (FindSubMap(mapId)?.Depth ?? 0);

    public SubMapEntry? FindChildOf(Guid parentMapId, Guid markerId) =>
        SubMaps?.FirstOrDefault(entry => entry.ParentMapId == parentMapId && entry.ParentMarkerId == markerId);

    /// <summary>Returns the ordered breadcrumb chain from root (depth 1) down to <paramref name="targetMapId"/>.</summary>
    public List<(Guid MapId, string Name, int Depth)> GetBreadcrumbPath(Guid targetMapId, string? rootTitle = null)
    {
        string rootLabel = string.IsNullOrWhiteSpace(rootTitle) ? T("M.WorldRoot") : rootTitle.Trim();
        var chain = new List<(Guid MapId, string Name, int Depth)>();
        if (targetMapId == Id)
        {
            chain.Add((Id, rootLabel, 1));
            return chain;
        }

        var visited = new HashSet<Guid>();
        Guid cursor = targetMapId;
        while (cursor != Id)
        {
            if (!visited.Add(cursor)) break;
            var entry = FindSubMap(cursor);
            if (entry == null) break;
            var parentMap = ResolveMap(entry.ParentMapId);
            var parentMarker = parentMap?.FindMarker(entry.ParentMarkerId);
            string display = !string.IsNullOrWhiteSpace(parentMarker?.Name)
                ? parentMarker!.Name.Trim()
                : (!string.IsNullOrWhiteSpace(entry.Name) ? entry.Name.Trim() : T("M.Unnamed"));
            chain.Add((entry.Id, display, entry.Depth));
            cursor = entry.ParentMapId;
        }
        chain.Add((Id, rootLabel, 1));
        chain.Reverse();
        return chain;
    }

    /// <summary>Creates and mounts a depth-2 or depth-3 child map on the specified parent marker.</summary>
    public SubMapEntry CreateSubMap(Guid parentMapId, MapMarker parentMarker, NovelMap? initialMap = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(parentMarker);
        int parentDepth = GetDepth(parentMapId);
        if (parentDepth is not (1 or 2))
            throw new InvalidOperationException(T("M.Structural.MaxDepthExceeded", parentMarker.Name));
        var parentMap = ResolveMap(parentMapId)
            ?? throw new ArgumentException("Parent map not found.", nameof(parentMapId));
        if (parentMap.FindMarker(parentMarker.Id) == null)
            throw new ArgumentException("Parent marker does not belong to the parent map.", nameof(parentMarker));
        if (parentMarker.ChildMapId is { } existingId && FindSubMap(existingId) != null)
            throw new InvalidOperationException("Marker already owns a child sub-map.");

        Guid entryId = Guid.NewGuid();
        var childMap = initialMap?.Clone() ?? new NovelMap();
        childMap.Id = entryId;
        childMap.SubMaps = null;

        var entry = new SubMapEntry
        {
            Id = entryId,
            ParentMapId = parentMapId,
            ParentMarkerId = parentMarker.Id,
            Name = string.IsNullOrWhiteSpace(name) ? (string.IsNullOrWhiteSpace(parentMarker.Name) ? T("M.Unnamed") : parentMarker.Name.Trim()) : name.Trim(),
            Depth = parentDepth + 1,
            Map = childMap
        };
        parentMarker.ChildMapId = entryId;
        SubMaps ??= new List<SubMapEntry>();
        SubMaps.Add(entry);
        return entry;
    }

    /// <summary>Counts how many descendant sub-maps (excluding <paramref name="subMapId"/> itself) live beneath it.</summary>
    public int CountDescendantSubMaps(Guid subMapId)
    {
        if (SubMaps == null || SubMaps.Count == 0) return 0;
        var removed = CollectSubTreeIds(subMapId);
        return Math.Max(0, removed.Count - (FindSubMap(subMapId) != null ? 1 : 0));
    }

    /// <summary>Removes <paramref name="subMapId"/> and every descendant sub-map, clearing parent ChildMapId links.</summary>
    public int RemoveSubTree(Guid subMapId)
    {
        if (SubMaps == null || SubMaps.Count == 0) return 0;
        var toRemove = CollectSubTreeIds(subMapId);
        if (toRemove.Count == 0) return 0;

        int removedCount = SubMaps.RemoveAll(entry => toRemove.Contains(entry.Id));
        if (SubMaps.Count == 0) SubMaps = null;

        if (Markers != null)
        {
            foreach (var marker in Markers)
                if (marker.ChildMapId is { } cid && toRemove.Contains(cid)) marker.ChildMapId = null;
        }
        if (SubMaps != null)
        {
            foreach (var sub in SubMaps)
            {
                if (sub.Map?.Markers == null) continue;
                foreach (var marker in sub.Map.Markers)
                    if (marker.ChildMapId is { } cid && toRemove.Contains(cid)) marker.ChildMapId = null;
            }
        }
        return removedCount;
    }

    /// <summary>Deletes a marker from <paramref name="mapId"/> and cascade-removes any child sub-map subtree.</summary>
    public int RemoveMarkerCascade(Guid mapId, Guid markerId)
    {
        var targetMap = ResolveMap(mapId);
        var marker = targetMap?.FindMarker(markerId);
        if (targetMap == null || marker == null) return 0;
        int removedSubMaps = marker.ChildMapId is { } childId ? RemoveSubTree(childId) : 0;
        targetMap.Markers.Remove(marker);
        return removedSubMaps;
    }

    /// <summary>Enumerates every marker across root (depth 1) and all child sub-maps (depth 2 &amp; 3).</summary>
    public IEnumerable<(Guid MapId, int Depth, NovelMap Map, MapMarker Marker)> AllMarkersWithContext()
    {
        if (Markers != null)
        {
            foreach (var marker in Markers)
                if (marker != null) yield return (Id, 1, this, marker);
        }
        if (SubMaps == null) yield break;
        foreach (var sub in SubMaps)
        {
            if (sub?.Map?.Markers == null) continue;
            foreach (var marker in sub.Map.Markers)
                if (marker != null) yield return (sub.Id, sub.Depth, sub.Map, marker);
        }
    }

    private HashSet<Guid> CollectSubTreeIds(Guid rootSubMapId)
    {
        var ids = new HashSet<Guid>();
        if (SubMaps == null) return ids;
        if (SubMaps.Any(entry => entry.Id == rootSubMapId)) ids.Add(rootSubMapId);
        bool added = true;
        while (added)
        {
            added = false;
            foreach (var entry in SubMaps)
            {
                if (ids.Contains(entry.ParentMapId) && ids.Add(entry.Id))
                    added = true;
            }
        }
        return ids;
    }
}

/// <summary>Labels shown in the icon picker and in tests; independent of WPF.</summary>
public static class MapIcons
{
    public static readonly IReadOnlyList<MapMarkerKind> All = new[]
    {
        MapMarkerKind.Village,
        MapMarkerKind.City,
        MapMarkerKind.Mountain,
        MapMarkerKind.Forest,
        MapMarkerKind.Cave,
        MapMarkerKind.Port,
        MapMarkerKind.Region,
        MapMarkerKind.Sect,
        MapMarkerKind.SecretRealm,
        MapMarkerKind.Ruins,
        MapMarkerKind.Custom
    };

    public static readonly IReadOnlyList<MapMarkerKind> BuiltIn = new[]
    {
        MapMarkerKind.Village,
        MapMarkerKind.City,
        MapMarkerKind.Mountain,
        MapMarkerKind.Forest,
        MapMarkerKind.Cave,
        MapMarkerKind.Port,
        MapMarkerKind.Region,
        MapMarkerKind.Sect,
        MapMarkerKind.SecretRealm,
        MapMarkerKind.Ruins
    };

    public static string Label(MapMarkerKind kind) => kind switch
    {
        MapMarkerKind.Village => T("M.Icon.Village"),
        MapMarkerKind.City => T("M.Icon.City"),
        MapMarkerKind.Mountain => T("M.Icon.Mountain"),
        MapMarkerKind.Forest => T("M.Icon.Forest"),
        MapMarkerKind.Cave => T("M.Icon.Cave"),
        MapMarkerKind.Port => T("M.Icon.Port"),
        MapMarkerKind.Region => T("M.Icon.Region"),
        MapMarkerKind.Sect => T("M.Icon.Sect"),
        MapMarkerKind.SecretRealm => T("M.Icon.SecretRealm"),
        MapMarkerKind.Ruins => T("M.Icon.Ruins"),
        MapMarkerKind.Custom => T("M.Icon.Custom"),
        _ => T("M.Icon.Unknown")
    };
}

/// <summary>
/// Validation shared by disk loading, direct saves, and the map editor. Messages are complete
/// localized sentences so a damaged file is reported instead of silently dropped.
/// </summary>
public static class MapRules
{
    public const int CurrentVersion = 4;

    public static bool HasV6Features(NovelMap? map)
    {
        if (map == null) return false;
        if (map.SubMaps is { Count: > 0 }) return true;
        if (map.Terrain != null && (map.Terrain.Width > 256 || map.Terrain.Height > 256 ||
            map.Terrain.Definitions.Any(d => !string.IsNullOrWhiteSpace(d.AssetKey))))
            return true;
        if (map.Markers != null)
        {
            foreach (var m in map.Markers)
            {
                if (m == null) continue;
                if (m.ChildMapId != null || m.MemoId != null || (int)m.Kind > (int)MapMarkerKind.Custom)
                    return true;
            }
        }
        return false;
    }

    private static string? SingleMapStructuralProblem(NovelMap map, bool isSubMap)
    {
        if (map.Id == Guid.Empty) return T("M.Structural.IdMissing");
        if (map.Markers == null) return T("M.Structural.MarkersMissing");
        if (isSubMap && map.SubMaps is { Count: > 0 })
            return T("M.Structural.NestedSubMapsForbidden");
        if (map.Terrain != null && TerrainRules.Problem(map.Terrain) is { } terrain) return terrain;
        var ids = new HashSet<Guid>();
        for (int i = 0; i < map.Markers.Count; i++)
        {
            var marker = map.Markers[i];
            string position = T("M.Position", i + 1);
            if (marker == null) return T("M.Structural.PositionEmpty", position);
            if (marker.Id == Guid.Empty) return T("M.Structural.PositionNoId", position);
            if (!ids.Add(marker.Id)) return T("M.Structural.IdDuplicate", marker.Id.ToString("N"));
            if (string.IsNullOrWhiteSpace(marker.Name)) return T("M.Structural.NameMissing", position);
            if (!Enum.IsDefined(marker.Kind)) return T("M.Structural.KindInvalid", marker.Name);
            if (marker.Kind == MapMarkerKind.Custom && string.IsNullOrWhiteSpace(marker.CustomIcon))
                return T("M.Structural.CustomIconMissing", marker.Name);
            if (marker.Notes == null) return T("M.Structural.NotesMissing", marker.Name);
            if (!double.IsFinite(marker.X) || !double.IsFinite(marker.Y))
                return T("M.Structural.CoordinateNotFinite", marker.Name);
            if (marker.X < 0 || marker.X > 1 || marker.Y < 0 || marker.Y > 1)
                return T("M.Structural.CoordinateRange", marker.Name);
            if (marker.CardId == Guid.Empty)
                return T("M.Structural.CardIdInvalid", marker.Name);
            if (marker.MemoId == Guid.Empty)
                return T("M.Structural.MemoIdInvalid", marker.Name);
            if (marker.ChildMapId == Guid.Empty)
                return T("M.Structural.ChildMapIdInvalid", marker.Name);
        }
        return null;
    }

    public static string? StructuralProblem(NovelMap? map)
    {
        if (map == null) return null;
        if (SingleMapStructuralProblem(map, isSubMap: false) is { } rootProblem) return rootProblem;

        var subById = new Dictionary<Guid, SubMapEntry>();
        if (map.SubMaps != null)
        {
            foreach (var entry in map.SubMaps)
            {
                if (entry == null) return T("M.Structural.SubMapEmpty");
                if (entry.Id == Guid.Empty || entry.Id == map.Id)
                    return T("M.Structural.SubMapIdInvalid");
                if (!subById.TryAdd(entry.Id, entry))
                    return T("M.Structural.SubMapIdDuplicate", entry.Id.ToString("N"));
                if (string.IsNullOrWhiteSpace(entry.Name))
                    return T("M.Structural.SubMapNameMissing");
                if (entry.Depth is not (SubMapEntry.MinDepth or SubMapEntry.MaxDepth))
                    return T("M.Structural.SubMapDepthInvalid", entry.Name);
                if (entry.Map == null)
                    return T("M.Structural.IdMissing");
                if (SingleMapStructuralProblem(entry.Map, isSubMap: true) is { } subProblem)
                    return subProblem;
                if (entry.Depth == SubMapEntry.MaxDepth)
                {
                    var forbidden = entry.Map.Markers.FirstOrDefault(m => m.ChildMapId != null);
                    if (forbidden != null)
                        return T("M.Structural.MaxDepthExceeded", forbidden.Name);
                }
            }

            // Cycle detection, parent-child bijection, and depth consistency
            var claimedParents = new HashSet<(Guid ParentMapId, Guid ParentMarkerId)>();
            foreach (var entry in map.SubMaps)
            {
                var visited = new HashSet<Guid> { entry.Id };
                Guid parentId = entry.ParentMapId;
                while (parentId != map.Id)
                {
                    if (!visited.Add(parentId))
                        return T("M.Structural.SubMapCycle", entry.Name);
                    if (!subById.TryGetValue(parentId, out var ancestor))
                        return T("M.Structural.SubMapOrphan", entry.Name);
                    parentId = ancestor.ParentMapId;
                }

                NovelMap parentMap;
                int parentDepth;
                if (entry.ParentMapId == map.Id)
                {
                    parentMap = map;
                    parentDepth = 1;
                }
                else
                {
                    var parentEntry = subById[entry.ParentMapId];
                    parentMap = parentEntry.Map;
                    parentDepth = parentEntry.Depth;
                }

                if (parentDepth + 1 > NovelMap.MaxHierarchyDepth)
                    return T("M.Structural.MaxDepthExceeded", entry.Name);
                if (entry.Depth != parentDepth + 1)
                    return T("M.Structural.SubMapDepthInvalid", entry.Name);

                var parentMarker = parentMap.FindMarker(entry.ParentMarkerId);
                if (parentMarker == null || parentMarker.ChildMapId != entry.Id)
                    return T("M.Structural.SubMapOrphan", entry.Name);
                if (!claimedParents.Add((entry.ParentMapId, entry.ParentMarkerId)))
                    return T("M.Structural.SubMapOrphan", entry.Name);
            }
        }

        // Verify every marker's ChildMapId resolves to a matching SubMapEntry
        foreach (var (currentMapId, depth, _, marker) in map.AllMarkersWithContext())
        {
            if (marker.ChildMapId is not { } childId) continue;
            if (depth >= NovelMap.MaxHierarchyDepth)
                return T("M.Structural.MaxDepthExceeded", marker.Name);
            if (!subById.TryGetValue(childId, out var child) ||
                child.ParentMapId != currentMapId ||
                child.ParentMarkerId != marker.Id)
                return T("M.Structural.DanglingChildMap", marker.Name);
        }

        return null;
    }

    /// <summary>Full check for a book being saved or loaded: structure plus same-book card &amp; codex links.</summary>
    public static string? ValidationProblem(Book book)
    {
        if (StructuralProblem(book.Map) is { } structural) return structural;
        if (book.Map == null) return null;
        foreach (var (_, _, _, marker) in book.Map.AllMarkersWithContext())
        {
            if (marker.CardId is { } cardId && book.Knowledge?.FindCard(cardId) == null)
                return T("M.Validation.CardGone", marker.Name);
            if (marker.MemoId is { } memoId &&
                MemoModel.Find(book, memoId) == null &&
                MemoModel.FindLegacy(book, memoId) == null)
                return T("M.Validation.MemoGone", marker.Name);
        }
        return null;
    }

    /// <summary>
    /// Deletion guard used by the knowledge window across all hierarchy levels.
    /// </summary>
    public static string? CardDeleteBlock(Book book, KbCard? card)
    {
        if (card == null || book.Map == null) return null;
        var users = book.Map.AllMarkersWithContext()
            .Where(item => item.Marker.CardId == card.Id)
            .Select(item => item.Marker.Name)
            .ToList();
        return users.Count == 0
            ? null
            : T("M.CardDeleteBlock", card.Title, string.Join(T("M.CardDeleteJoin"), users));
    }

    /// <summary>Finds all map markers (at any depth 1..3) referencing a given codex/memo ID.</summary>
    public static List<(Guid MapId, string LocationPath, MapMarker Marker)> FindMemoReferences(Book book, Guid memoId)
    {
        var results = new List<(Guid MapId, string LocationPath, MapMarker Marker)>();
        if (book.Map == null || memoId == Guid.Empty) return results;
        foreach (var (mapId, _, _, marker) in book.Map.AllMarkersWithContext())
        {
            if (marker.MemoId != memoId) continue;
            var crumbs = book.Map.GetBreadcrumbPath(mapId);
            var segments = crumbs.Select(c => c.Name).ToList();
            string markerName = string.IsNullOrWhiteSpace(marker.Name) ? T("M.Unnamed") : marker.Name.Trim();
            segments.Add(markerName);
            results.Add((mapId, string.Join(" › ", segments), marker));
        }
        return results;
    }

    /// <summary>Clears any marker.MemoId referencing <paramref name="memoId"/> across all hierarchy depths.</summary>
    public static int ClearMemoReferences(Book book, Guid memoId)
    {
        if (book.Map == null || memoId == Guid.Empty) return 0;
        int cleared = 0;
        foreach (var (_, _, _, marker) in book.Map.AllMarkersWithContext())
        {
            if (marker.MemoId == memoId)
            {
                marker.MemoId = null;
                cleared++;
            }
        }
        return cleared;
    }
}
