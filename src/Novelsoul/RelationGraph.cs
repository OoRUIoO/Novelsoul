namespace Novelsoul;

/// <summary>
/// One material card shown in the relationship graph. Identity is always the card id, so renaming
/// a card or its type only changes display text.
/// </summary>
public sealed class GraphNode
{
    public Guid CardId { get; init; }
    public Guid TypeId { get; init; }
    public string Title { get; init; } = string.Empty;
    /// <summary>Empty when the draft has no type with this id; the window shows a placeholder.</summary>
    public string TypeName { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string Faction { get; init; } = string.Empty;
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public int Outgoing { get; internal set; }
    public int Incoming { get; internal set; }
}

/// <summary>
/// A single stored reference: source card, the Reference field that holds it, and the target card.
/// The identity is the triple, so two cards can be linked by several fields without losing meaning.
/// </summary>
public sealed class GraphEdge
{
    public Guid SourceId { get; init; }
    public Guid FieldId { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public Guid TargetId { get; init; }
    public RelationCategory Category { get; init; } = RelationCategory.Neutral;
    public RelationStrength Strength { get; init; } = RelationStrength.Medium;
    public string Note { get; init; } = string.Empty;
    public bool IsSelfLoop => SourceId == TargetId;
    public GraphEdgeKey Key => new(SourceId, FieldId, TargetId);
}

public readonly record struct GraphEdgeKey(Guid SourceId, Guid FieldId, Guid TargetId);

/// <summary>A stored reference whose target card is not in the draft. It is reported, never drawn.</summary>
public sealed class GraphMissingReference
{
    public Guid SourceId { get; init; }
    public string SourceTitle { get; init; } = string.Empty;
    public Guid FieldId { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public Guid TargetId { get; init; }
}

/// <summary>
/// Read-only projection of the in-memory knowledge draft. Only Reference field values create
/// edges; notes, chapters, names and numbers are never turned into relationships.
/// </summary>
public sealed class RelationGraph
{
    private readonly Dictionary<Guid, GraphNode> byId;
    private readonly Dictionary<Guid, List<GraphEdge>> outgoing;
    private readonly Dictionary<Guid, List<GraphEdge>> incoming;

    public IReadOnlyList<GraphNode> Nodes { get; }
    public IReadOnlyList<GraphEdge> Edges { get; }
    public IReadOnlyList<GraphMissingReference> Missing { get; }
    public IReadOnlyDictionary<Guid, GraphNode> ById => byId;

    private RelationGraph(List<GraphNode> nodes, List<GraphEdge> edges, List<GraphMissingReference> missing)
    {
        Nodes = nodes;
        Edges = edges;
        Missing = missing;
        byId = new Dictionary<Guid, GraphNode>();
        outgoing = new Dictionary<Guid, List<GraphEdge>>();
        incoming = new Dictionary<Guid, List<GraphEdge>>();
        foreach (GraphNode node in nodes)
        {
            byId.TryAdd(node.CardId, node);
            outgoing[node.CardId] = new List<GraphEdge>();
            incoming[node.CardId] = new List<GraphEdge>();
        }
        foreach (GraphEdge edge in edges)
        {
            outgoing[edge.SourceId].Add(edge);
            incoming[edge.TargetId].Add(edge);
            byId[edge.SourceId].Outgoing++;
            byId[edge.TargetId].Incoming++;
        }
    }

    public IReadOnlyList<GraphEdge> OutgoingOf(Guid cardId) =>
        outgoing.TryGetValue(cardId, out List<GraphEdge>? list) ? list : Array.Empty<GraphEdge>();

    public IReadOnlyList<GraphEdge> IncomingOf(Guid cardId) =>
        incoming.TryGetValue(cardId, out List<GraphEdge>? list) ? list : Array.Empty<GraphEdge>();

    /// <summary>Every stored edge between the pair, in either direction.</summary>
    public IReadOnlyList<GraphEdge> Between(Guid first, Guid second) =>
        Edges.Where(edge =>
            (edge.SourceId == first && edge.TargetId == second) ||
            (edge.SourceId == second && edge.TargetId == first)).ToList();

    public static RelationGraph Build(KnowledgeBase? knowledge) => Build(knowledge, null);

    /// <summary>Creates a read-only graph projection from custom nodes and edges (e.g. timeline evolution replay).</summary>
    public static RelationGraph CreateCustom(List<GraphNode> nodes, List<GraphEdge> edges)
    {
        var nodeIds = nodes.Select(n => n.CardId).ToHashSet();
        var validEdges = edges
            .Where(e => nodeIds.Contains(e.SourceId) && nodeIds.Contains(e.TargetId))
            .ToList();
        return new RelationGraph(nodes, validEdges, new List<GraphMissingReference>());
    }

    /// <summary>
    /// Character-only projection: nodes and edges are limited to recognised character cards, so
    /// equipment and place references that share the same card store never appear in the people
    /// graph. Non-character targets are preserved data, not missing references.
    /// </summary>
    public static RelationGraph BuildCharacters(Book book) =>
        Build(book.Knowledge, card => CharacterModel.IsCharacter(book, card));

    public static RelationGraph Build(KnowledgeBase? knowledge, Func<KbCard, bool>? include)
    {
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        var missing = new List<GraphMissingReference>();
        if (knowledge == null) return new RelationGraph(nodes, edges, missing);

        var cards = new Dictionary<Guid, KbCard>();
        foreach (KbCard card in knowledge.Cards)
        {
            if (!cards.TryAdd(card.Id, card)) continue; // duplicate id is a structural problem; show the first
            if (include != null && !include(card)) continue;
            KbType? type = knowledge.FindType(card.TypeId);
            nodes.Add(new GraphNode
            {
                CardId = card.Id,
                TypeId = card.TypeId,
                Title = card.Title,
                TypeName = type?.Name ?? string.Empty,
                Notes = card.Notes,
                Faction = CharacterModel.GetFaction(card),
                Tags = CharacterModel.GetTags(card).ToList()
            });
        }

        var seen = new HashSet<GraphEdgeKey>();
        foreach (KbCard card in cards.Values)
        {
            if (include != null && !include(card)) continue;
            KbType? type = knowledge.FindType(card.TypeId);
            if (type == null) continue;
            foreach (KbField field in type.Fields)
            {
                if (field.Kind != KbFieldKind.Reference) continue;
                KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
                if (value?.References == null) continue;
                foreach (Guid target in value.References)
                {
                    if (target == Guid.Empty) continue;
                    var key = new GraphEdgeKey(card.Id, field.Id, target);
                    if (!seen.Add(key)) continue; // exact triple repeated in the stored list
                    if (!cards.ContainsKey(target))
                    {
                        if (include != null) continue;
                        missing.Add(new GraphMissingReference
                        {
                            SourceId = card.Id,
                            SourceTitle = card.Title,
                            FieldId = field.Id,
                            FieldName = field.Name,
                            TargetId = target
                        });
                        continue;
                    }
                    if (include != null && (!cards.TryGetValue(target, out KbCard? targetCard) || !include(targetCard)))
                        continue;
                    KbRelationMeta meta = CharacterModel.GetRelationMeta(card, field.Id, target);
                    edges.Add(new GraphEdge
                    {
                        SourceId = card.Id,
                        FieldId = field.Id,
                        FieldName = field.Name,
                        TargetId = target,
                        Category = meta.Category,
                        Strength = meta.EffectiveStrength,
                        Note = meta.Note ?? string.Empty
                    });
                }
            }
        }
        return new RelationGraph(nodes, edges, missing);
    }
}
