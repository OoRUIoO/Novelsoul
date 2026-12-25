using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Novelsoul;

public sealed class TimelineEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Order { get; set; }
    public string Era { get; set; } = "";
    public string DateLabel { get; set; } = "";
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public Guid? VolumeId { get; set; }
    public Guid? ChapterId { get; set; }
    public string? ChapterExcerpt { get; set; }
    public Guid? MapId { get; set; }
    public Guid? MarkerId { get; set; }
    public List<Guid> CharacterIds { get; set; } = new();
    public string ColorKey { get; set; } = "gold";
}

public sealed class CharacterStateChange
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterId { get; set; }
    public Guid? TimelineEventId { get; set; }
    public Guid? ChapterId { get; set; }
    public Guid? VolumeId { get; set; }
    public string StageLabel { get; set; } = "";
    public string? FactionOverride { get; set; }
    public string StatusSummary { get; set; } = "";
    public bool IsDeceased { get; set; }
}

public sealed class RelationStageChange
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceCharacterId { get; set; }
    public Guid TargetCharacterId { get; set; }
    public Guid? TimelineEventId { get; set; }
    public Guid? ChapterId { get; set; }
    public Guid? VolumeId { get; set; }
    public string Label { get; set; } = "";
    public RelationCategory Category { get; set; } = RelationCategory.Neutral;
    public RelationStrength Strength { get; set; } = RelationStrength.Medium;
    public string Note { get; set; } = "";
    public bool Ended { get; set; }
}

public sealed class WorldTimeline
{
    public List<TimelineEvent> Events { get; set; } = new();
    public List<CharacterStateChange> CharacterEvolutions { get; set; } = new();
    public List<RelationStageChange> RelationEvolutions { get; set; } = new();

    [JsonIgnore]
    public bool IsEmpty => Events.Count == 0 && CharacterEvolutions.Count == 0 && RelationEvolutions.Count == 0;
}

public sealed record MapLocationRef(Guid MapId, Guid MarkerId, string MarkerName, string PathLabel, int Depth);

public sealed record StoryProgressStep(
    int Index,
    string Label,
    string Era,
    Guid? EventId,
    Guid? ChapterId,
    Guid? VolumeId);

public sealed record EvolvedGraphSnapshot(
    RelationGraph Graph,
    Dictionary<Guid, CharacterStateChange> ActiveCharacterStates,
    List<RelationStageChange> AppliedRelationChanges);

/// <summary>
/// Pure-logic global story timeline and character/relation evolution engine.
/// Never modifies manuscript text (Entry.Text) or raw KnowledgeBase cards.
/// </summary>
public static class TimelineEvolutionModel
{
    public static bool HasTimelineData(Book? book) =>
        book?.Timeline is { IsEmpty: false };

    public static List<TimelineEvent> GetOrderedEvents(Book book)
    {
        if (book.Timeline?.Events == null || book.Timeline.Events.Count == 0)
            return new List<TimelineEvent>();
        return book.Timeline.Events
            .OrderBy(e => e.Order)
            .ThenBy(e => e.Era, StringComparer.Ordinal)
            .ThenBy(e => e.DateLabel, StringComparer.Ordinal)
            .ThenBy(e => e.Title, StringComparer.Ordinal)
            .ToList();
    }

    public static TimelineEvent AddEvent(Book book, TimelineEvent ev)
    {
        WorldTimeline tl = book.EnsureTimeline();
        if (ev.Id == Guid.Empty) ev.Id = Guid.NewGuid();
        int nextOrder = tl.Events.Count == 0 ? 1 : tl.Events.Max(e => e.Order) + 1;
        if (ev.Order <= 0) ev.Order = nextOrder;
        tl.Events.Add(ev);
        NormalizeEventOrder(tl);
        return ev;
    }

    public static bool RemoveEvent(Book book, Guid eventId)
    {
        if (book.Timeline == null) return false;
        int removed = book.Timeline.Events.RemoveAll(e => e.Id == eventId);
        if (removed == 0) return false;

        foreach (CharacterStateChange ch in book.Timeline.CharacterEvolutions)
            if (ch.TimelineEventId == eventId) ch.TimelineEventId = null;
        foreach (RelationStageChange rel in book.Timeline.RelationEvolutions)
            if (rel.TimelineEventId == eventId) rel.TimelineEventId = null;

        NormalizeEventOrder(book.Timeline);
        return true;
    }

    public static bool MoveEvent(Book book, Guid eventId, int delta)
    {
        if (book.Timeline == null || delta == 0) return false;
        List<TimelineEvent> ordered = GetOrderedEvents(book);
        int idx = ordered.FindIndex(e => e.Id == eventId);
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= ordered.Count) return false;

        (ordered[idx], ordered[target]) = (ordered[target], ordered[idx]);
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].Order = i + 1;
        book.Timeline.Events = ordered;
        return true;
    }

    public static List<TimelineEvent> QueryEvents(
        Book book,
        string? era = null,
        Guid? characterId = null,
        Guid? markerId = null,
        string? query = null)
    {
        IEnumerable<TimelineEvent> src = GetOrderedEvents(book);
        if (!string.IsNullOrWhiteSpace(era))
            src = src.Where(e => string.Equals(e.Era?.Trim(), era.Trim(), StringComparison.OrdinalIgnoreCase));
        if (characterId is { } cid && cid != Guid.Empty)
            src = src.Where(e => e.CharacterIds != null && e.CharacterIds.Contains(cid));
        if (markerId is { } mid && mid != Guid.Empty)
            src = src.Where(e => e.MarkerId == mid);
        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            src = src.Where(e =>
                (e.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Summary?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Era?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.DateLabel?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }
        return src.ToList();
    }

    public static List<TimelineEvent> GetEventsForMarker(Book book, Guid mapId, Guid markerId) =>
        GetOrderedEvents(book)
            .Where(e => e.MarkerId == markerId && (e.MapId == null || e.MapId == mapId))
            .ToList();

    public static List<TimelineEvent> GetEventsForChapter(Book book, Guid chapterId) =>
        GetOrderedEvents(book).Where(e => e.ChapterId == chapterId).ToList();

    public static CharacterStateChange AddCharacterChange(Book book, CharacterStateChange change)
    {
        WorldTimeline tl = book.EnsureTimeline();
        if (change.Id == Guid.Empty) change.Id = Guid.NewGuid();
        tl.CharacterEvolutions.Add(change);
        return change;
    }

    public static bool RemoveCharacterChange(Book book, Guid changeId) =>
        book.Timeline != null && book.Timeline.CharacterEvolutions.RemoveAll(c => c.Id == changeId) > 0;

    public static RelationStageChange AddRelationChange(Book book, RelationStageChange change)
    {
        WorldTimeline tl = book.EnsureTimeline();
        if (change.Id == Guid.Empty) change.Id = Guid.NewGuid();
        tl.RelationEvolutions.Add(change);
        return change;
    }

    public static bool RemoveRelationChange(Book book, Guid changeId) =>
        book.Timeline != null && book.Timeline.RelationEvolutions.RemoveAll(r => r.Id == changeId) > 0;

    public static List<MapLocationRef> EnumerateMapLocations(Book book)
    {
        var result = new List<MapLocationRef>();
        NovelMap? root = book.Map;
        if (root == null) return result;

        foreach (MapMarker m in root.Markers ?? [])
            result.Add(new MapLocationRef(root.Id, m.Id, m.Name, m.Name, 1));

        if (root.SubMaps != null)
        {
            var subById = root.SubMaps.ToDictionary(s => s.Id);
            foreach (SubMapEntry sub in root.SubMaps.OrderBy(s => s.Depth).ThenBy(s => s.Name, StringComparer.Ordinal))
            {
                string prefix = BuildSubMapPath(sub, subById);
                foreach (MapMarker m in sub.Map?.Markers ?? [])
                {
                    string path = string.IsNullOrWhiteSpace(prefix) ? m.Name : $"{prefix} / {m.Name}";
                    result.Add(new MapLocationRef(sub.Id, m.Id, m.Name, path, sub.Depth));
                }
            }
        }
        return result;
    }

    public static MapLocationRef? FindMapLocation(Book book, Guid? mapId, Guid? markerId)
    {
        if (markerId is not { } mid || mid == Guid.Empty) return null;
        var all = EnumerateMapLocations(book);
        if (mapId is { } mapGuid && mapGuid != Guid.Empty)
            return all.FirstOrDefault(l => l.MapId == mapGuid && l.MarkerId == mid)
                ?? all.FirstOrDefault(l => l.MarkerId == mid);
        return all.FirstOrDefault(l => l.MarkerId == mid);
    }

    public static List<StoryProgressStep> BuildProgressSteps(Book book)
    {
        var steps = new List<StoryProgressStep>();
        List<TimelineEvent> events = GetOrderedEvents(book);
        if (events.Count > 0)
        {
            for (int i = 0; i < events.Count; i++)
            {
                TimelineEvent ev = events[i];
                string label = string.IsNullOrWhiteSpace(ev.DateLabel)
                    ? ev.Title
                    : $"{ev.DateLabel} · {ev.Title}";
                steps.Add(new StoryProgressStep(i, label, ev.Era, ev.Id, ev.ChapterId, ev.VolumeId));
            }
            return steps;
        }

        List<Entry> chapters = book.Entries.Where(e => e.Kind == "章节").ToList();
        for (int i = 0; i < chapters.Count; i++)
        {
            Entry ch = chapters[i];
            steps.Add(new StoryProgressStep(i, ch.Title, "", null, ch.Id, ch.VolumeId));
        }
        return steps;
    }

    public static int ResolveStepIndex(
        Book book,
        IReadOnlyList<StoryProgressStep> steps,
        Guid? eventId,
        Guid? chapterId,
        Guid? volumeId)
    {
        if (steps.Count == 0) return -1;

        if (eventId is { } eid && eid != Guid.Empty)
        {
            for (int i = 0; i < steps.Count; i++)
                if (steps[i].EventId == eid) return i;
        }

        if (chapterId is { } cid && cid != Guid.Empty)
        {
            for (int i = 0; i < steps.Count; i++)
                if (steps[i].ChapterId == cid) return i;
        }

        if (volumeId is { } vid && vid != Guid.Empty)
        {
            for (int i = 0; i < steps.Count; i++)
                if (steps[i].VolumeId == vid) return i;
        }

        return -1;
    }

    /// <summary>
    /// Builds a read-only evolved projection of the book's character relationship graph at stepIndex.
    /// Never mutates book.Knowledge.
    /// </summary>
    public static EvolvedGraphSnapshot BuildGraphAtStep(Book book, int stepIndex)
    {
        RelationGraph baseGraph = RelationGraph.BuildCharacters(book);
        var activeStates = new Dictionary<Guid, CharacterStateChange>();
        var appliedRelations = new List<RelationStageChange>();
        List<StoryProgressStep> steps = BuildProgressSteps(book);

        if (book.Timeline == null || steps.Count == 0 || stepIndex < 0)
            return new EvolvedGraphSnapshot(baseGraph, activeStates, appliedRelations);

        int clampedStep = Math.Clamp(stepIndex, 0, steps.Count - 1);

        // Apply character state changes whose resolved step <= clampedStep in step order
        var charChanges = book.Timeline.CharacterEvolutions
            .Select(c => (Change: c, Step: ResolveStepIndex(book, steps, c.TimelineEventId, c.ChapterId, c.VolumeId)))
            .Where(x => x.Step >= 0 && x.Step <= clampedStep)
            .OrderBy(x => x.Step)
            .ToList();

        foreach ((CharacterStateChange change, _) in charChanges)
            activeStates[change.CharacterId] = change;

        // Build cloned evolved nodes
        var evolvedNodes = new List<GraphNode>(baseGraph.Nodes.Count);
        foreach (GraphNode n in baseGraph.Nodes)
        {
            if (activeStates.TryGetValue(n.CardId, out CharacterStateChange? st))
            {
                var tags = n.Tags.ToList();
                if (!string.IsNullOrWhiteSpace(st.StageLabel) && !tags.Contains(st.StageLabel))
                    tags.Add(st.StageLabel);
                if (st.IsDeceased && !tags.Contains("已退场"))
                    tags.Add("已退场");

                string notes = n.Notes ?? "";
                if (!string.IsNullOrWhiteSpace(st.StatusSummary))
                    notes = string.IsNullOrWhiteSpace(notes)
                        ? $"[{st.StageLabel}] {st.StatusSummary}"
                        : $"[{st.StageLabel}] {st.StatusSummary}\n{notes}";

                evolvedNodes.Add(new GraphNode
                {
                    CardId = n.CardId,
                    TypeId = n.TypeId,
                    Title = st.IsDeceased ? $"{n.Title} (†)" : n.Title,
                    TypeName = n.TypeName,
                    Notes = notes,
                    Faction = !string.IsNullOrWhiteSpace(st.FactionOverride) ? st.FactionOverride!.Trim() : (n.Faction ?? ""),
                    Tags = tags
                });
            }
            else
            {
                evolvedNodes.Add(new GraphNode
                {
                    CardId = n.CardId,
                    TypeId = n.TypeId,
                    Title = n.Title,
                    TypeName = n.TypeName,
                    Notes = n.Notes ?? "",
                    Faction = n.Faction ?? "",
                    Tags = n.Tags.ToList()
                });
            }
        }

        // Start from cloned base edges, then apply relation stage changes up to clampedStep
        var edgeMap = new Dictionary<(Guid Src, Guid Dst), GraphEdge>();
        foreach (GraphEdge e in baseGraph.Edges)
        {
            edgeMap[(e.SourceId, e.TargetId)] = new GraphEdge
            {
                SourceId = e.SourceId,
                FieldId = e.FieldId,
                FieldName = e.FieldName,
                TargetId = e.TargetId,
                Category = e.Category,
                Strength = e.Strength,
                Note = e.Note
            };
        }

        var relChanges = book.Timeline.RelationEvolutions
            .Select(r => (Change: r, Step: ResolveStepIndex(book, steps, r.TimelineEventId, r.ChapterId, r.VolumeId)))
            .Where(x => x.Step >= 0 && x.Step <= clampedStep)
            .OrderBy(x => x.Step)
            .ToList();

        foreach ((RelationStageChange rc, _) in relChanges)
        {
            appliedRelations.Add(rc);
            var pair = (rc.SourceCharacterId, rc.TargetCharacterId);
            if (rc.Ended)
            {
                edgeMap.Remove(pair);
            }
            else
            {
                Guid fieldId = edgeMap.TryGetValue(pair, out GraphEdge? existing) ? existing.FieldId : rc.Id;
                edgeMap[pair] = new GraphEdge
                {
                    SourceId = rc.SourceCharacterId,
                    FieldId = fieldId,
                    FieldName = string.IsNullOrWhiteSpace(rc.Label)
                        ? (existing?.FieldName ?? "关系")
                        : rc.Label,
                    TargetId = rc.TargetCharacterId,
                    Category = rc.Category,
                    Strength = rc.Strength,
                    Note = rc.Note ?? ""
                };
            }
        }

        RelationGraph evolvedGraph = RelationGraph.CreateCustom(evolvedNodes, edgeMap.Values.ToList());
        return new EvolvedGraphSnapshot(evolvedGraph, activeStates, appliedRelations);
    }

    /// <summary>Parses optional AI-extracted timeline event drafts; returns empty list on malformed JSON.</summary>
    public static List<TimelineEvent> ParseAiTimelineDrafts(string rawJson, Guid? chapterId = null)
    {
        var drafts = new List<TimelineEvent>();
        if (string.IsNullOrWhiteSpace(rawJson)) return drafts;

        string cleaned = Regex.Replace(rawJson, @"<think>[\s\S]*?</think>", "", RegexOptions.IgnoreCase).Trim();
        var fenceMatch = Regex.Match(cleaned, @"```(?:json)?\s*([\s\S]*?)\s*```", RegexOptions.IgnoreCase);
        if (fenceMatch.Success)
            cleaned = fenceMatch.Groups[1].Value.Trim();

        try
        {
            using var doc = JsonDocument.Parse(cleaned);
            JsonElement arrayEl;
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                arrayEl = doc.RootElement;
            else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                     doc.RootElement.TryGetProperty("events", out JsonElement evProp) &&
                     evProp.ValueKind == JsonValueKind.Array)
                arrayEl = evProp;
            else
                return drafts;

            foreach (JsonElement item in arrayEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string title = GetString(item, "title");
                if (string.IsNullOrWhiteSpace(title)) continue;
                drafts.Add(new TimelineEvent
                {
                    Era = GetString(item, "era"),
                    DateLabel = GetString(item, "dateLabel"),
                    Title = title.Trim(),
                    Summary = GetString(item, "summary"),
                    ChapterId = chapterId
                });
            }
        }
        catch
        {
            return new List<TimelineEvent>();
        }
        return drafts;
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? "")
            : "";

    private static string BuildSubMapPath(SubMapEntry sub, Dictionary<Guid, SubMapEntry> byId)
    {
        var parts = new Stack<string>();
        SubMapEntry? cur = sub;
        var guard = new HashSet<Guid>();
        while (cur != null && guard.Add(cur.Id))
        {
            if (!string.IsNullOrWhiteSpace(cur.Name))
                parts.Push(cur.Name);
            cur = byId.TryGetValue(cur.ParentMapId, out SubMapEntry? parent) ? parent : null;
        }
        return string.Join(" / ", parts);
    }

    private static void NormalizeEventOrder(WorldTimeline timeline)
    {
        var ordered = timeline.Events
            .OrderBy(e => e.Order)
            .ThenBy(e => e.Title, StringComparer.Ordinal)
            .ToList();
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].Order = i + 1;
        timeline.Events = ordered;
    }
}
