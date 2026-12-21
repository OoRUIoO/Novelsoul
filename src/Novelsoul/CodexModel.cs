using System.IO;
using System.Text;
using System.Text.Json.Serialization;

namespace Novelsoul;

/// <summary>Template kind for a structured codex entry. Text uses Structure == null by default.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CodexTemplateKind
{
    Text,
    MindMap,
    OrgChart,
    FamilyTree,
    RelationDiagram,
    Timeline,
    StatTable
}

/// <summary>One hierarchical folder inside a book's codex.</summary>
public sealed class CodexFolder
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ParentId { get; set; }
    [JsonRequired] public string Name { get; set; } = "";
    public int Order { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SystemKey { get; set; }

    public CodexFolder Clone() => new()
    {
        Id = Id,
        ParentId = ParentId,
        Name = Name,
        Order = Order,
        SystemKey = SystemKey
    };

    public override string ToString() => Name;
}

/// <summary>Tree node shared by MindMap, OrgChart, and FamilyTree structures.</summary>
public sealed class CodexTreeNode
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ParentId { get; set; }
    public string Label { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
    public bool Collapsed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ColorKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RoleTitle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RelationLabel { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? LinkedCardId { get; set; }
    public int Order { get; set; }

    public CodexTreeNode Clone() => new()
    {
        Id = Id,
        ParentId = ParentId,
        Label = Label,
        Note = Note,
        Collapsed = Collapsed,
        ColorKey = ColorKey,
        RoleTitle = RoleTitle,
        RelationLabel = RelationLabel,
        LinkedCardId = LinkedCardId,
        Order = Order
    };
}

/// <summary>One positioned node in a free-form setting relation diagram.</summary>
public sealed class CodexDiagramNode
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Group { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    public CodexDiagramNode Clone() => new()
    {
        Id = Id,
        Label = Label,
        Group = Group,
        X = X,
        Y = Y,
        Note = Note
    };
}

/// <summary>One directed link in a setting relation diagram.</summary>
public sealed class CodexDiagramEdge
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    [JsonRequired] public Guid SourceId { get; set; }
    [JsonRequired] public Guid TargetId { get; set; }
    public string Label { get; set; } = "";
    public RelationCategory Category { get; set; } = RelationCategory.Neutral;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }

    public CodexDiagramEdge Clone() => new()
    {
        Id = Id,
        SourceId = SourceId,
        TargetId = TargetId,
        Label = Label,
        Category = Category,
        Note = Note
    };
}

/// <summary>One ordered milestone in a codex timeline.</summary>
public sealed class CodexTimelineEvent
{
    [JsonRequired] public Guid Id { get; set; } = Guid.NewGuid();
    public string TimeLabel { get; set; } = "";
    public string Title { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; set; }
    public int Order { get; set; }

    public CodexTimelineEvent Clone() => new()
    {
        Id = Id,
        TimeLabel = TimeLabel,
        Title = Title,
        Description = Description,
        Order = Order
    };
}

/// <summary>
/// Self-contained structured payload attached to a <see cref="Memo"/> when it uses one of the
/// non-text structural templates. Plain text notes leave <see cref="Memo.Structure"/> as null.
/// </summary>
public sealed class CodexStructure
{
    [JsonRequired] public CodexTemplateKind Kind { get; set; } = CodexTemplateKind.Text;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CodexTreeNode>? Nodes { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CodexDiagramNode>? DiagramNodes { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CodexDiagramEdge>? DiagramEdges { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CodexTimelineEvent>? Events { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Columns { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<List<string>>? Rows { get; set; }

    public CodexStructure Clone() => new()
    {
        Kind = Kind,
        Nodes = Nodes?.Select(n => n.Clone()).ToList(),
        DiagramNodes = DiagramNodes?.Select(n => n.Clone()).ToList(),
        DiagramEdges = DiagramEdges?.Select(e => e.Clone()).ToList(),
        Events = Events?.Select(ev => ev.Clone()).ToList(),
        Columns = Columns?.ToList(),
        Rows = Rows?.Select(row => row.ToList()).ToList()
    };

    /// <summary>Creates a fresh copy with brand-new Guids and remapped parent/edge links.</summary>
    public CodexStructure CloneWithFreshIds()
    {
        var copy = new CodexStructure { Kind = Kind };
        if (Nodes != null)
        {
            var idMap = new Dictionary<Guid, Guid>();
            foreach (CodexTreeNode node in Nodes) idMap[node.Id] = Guid.NewGuid();
            copy.Nodes = Nodes.Select(node => new CodexTreeNode
            {
                Id = idMap[node.Id],
                ParentId = node.ParentId is { } pid && idMap.TryGetValue(pid, out Guid mapped) ? mapped : null,
                Label = node.Label,
                Note = node.Note,
                Collapsed = node.Collapsed,
                ColorKey = node.ColorKey,
                RoleTitle = node.RoleTitle,
                RelationLabel = node.RelationLabel,
                LinkedCardId = node.LinkedCardId,
                Order = node.Order
            }).ToList();
        }
        if (DiagramNodes != null)
        {
            var idMap = new Dictionary<Guid, Guid>();
            foreach (CodexDiagramNode node in DiagramNodes) idMap[node.Id] = Guid.NewGuid();
            copy.DiagramNodes = DiagramNodes.Select(node => new CodexDiagramNode
            {
                Id = idMap[node.Id],
                Label = node.Label,
                Group = node.Group,
                X = node.X,
                Y = node.Y,
                Note = node.Note
            }).ToList();
            copy.DiagramEdges = DiagramEdges?.Select(edge => new CodexDiagramEdge
            {
                Id = Guid.NewGuid(),
                SourceId = idMap.TryGetValue(edge.SourceId, out Guid s) ? s : Guid.NewGuid(),
                TargetId = idMap.TryGetValue(edge.TargetId, out Guid t) ? t : Guid.NewGuid(),
                Label = edge.Label,
                Category = edge.Category,
                Note = edge.Note
            }).ToList() ?? new List<CodexDiagramEdge>();
        }
        if (Events != null)
        {
            copy.Events = Events.Select(ev => new CodexTimelineEvent
            {
                Id = Guid.NewGuid(),
                TimeLabel = ev.TimeLabel,
                Title = ev.Title,
                Description = ev.Description,
                Order = ev.Order
            }).ToList();
        }
        if (Columns != null) copy.Columns = Columns.ToList();
        if (Rows != null) copy.Rows = Rows.Select(row => row.ToList()).ToList();
        return copy;
    }

    public bool MatchesQuery(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        string needle = query.Trim();
        static bool Has(string? value, string n) =>
            !string.IsNullOrEmpty(value) && value.Contains(n, StringComparison.OrdinalIgnoreCase);

        if (Nodes != null)
        {
            foreach (CodexTreeNode node in Nodes)
            {
                if (Has(node.Label, needle) || Has(node.Note, needle) ||
                    Has(node.RoleTitle, needle) || Has(node.RelationLabel, needle))
                    return true;
            }
        }
        if (DiagramNodes != null)
        {
            foreach (CodexDiagramNode node in DiagramNodes)
            {
                if (Has(node.Label, needle) || Has(node.Group, needle) || Has(node.Note, needle))
                    return true;
            }
        }
        if (DiagramEdges != null)
        {
            foreach (CodexDiagramEdge edge in DiagramEdges)
            {
                if (Has(edge.Label, needle) || Has(edge.Note, needle))
                    return true;
            }
        }
        if (Events != null)
        {
            foreach (CodexTimelineEvent ev in Events)
            {
                if (Has(ev.TimeLabel, needle) || Has(ev.Title, needle) || Has(ev.Description, needle))
                    return true;
            }
        }
        if (Columns != null && Columns.Any(col => Has(col, needle))) return true;
        if (Rows != null && Rows.Any(row => row != null && row.Any(cell => Has(cell, needle)))) return true;
        return false;
    }

    public string BuildSummary()
    {
        switch (Kind)
        {
            case CodexTemplateKind.MindMap:
            case CodexTemplateKind.OrgChart:
            case CodexTemplateKind.FamilyTree:
            {
                int count = Nodes?.Count ?? 0;
                if (count == 0) return string.Empty;
                string names = string.Join(" · ", Nodes!
                    .Select(n => string.IsNullOrWhiteSpace(n.RoleTitle) ? n.Label : $"{n.RoleTitle}:{n.Label}")
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Take(4));
                return Localization.T("Codex.Summary.Nodes", count, names);
            }
            case CodexTemplateKind.RelationDiagram:
            {
                int nCount = DiagramNodes?.Count ?? 0;
                int eCount = DiagramEdges?.Count ?? 0;
                return Localization.T("Codex.Summary.Diagram", nCount, eCount);
            }
            case CodexTemplateKind.Timeline:
            {
                int count = Events?.Count ?? 0;
                if (count == 0) return string.Empty;
                string first = Events!.OrderBy(e => e.Order).Select(e =>
                    string.IsNullOrWhiteSpace(e.TimeLabel) ? e.Title : $"{e.TimeLabel} {e.Title}")
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "";
                return Localization.T("Codex.Summary.Timeline", count, first);
            }
            case CodexTemplateKind.StatTable:
            {
                int cols = Columns?.Count ?? 0;
                int rows = Rows?.Count ?? 0;
                return Localization.T("Codex.Summary.Table", rows, cols);
            }
            default:
                return string.Empty;
        }
    }
}

/// <summary>One built-in structural template entry in <see cref="CodexTemplateCatalog"/>.</summary>
public sealed record CodexTemplateEntry(
    string Id,
    CodexTemplateKind Kind,
    string Icon,
    string NameKey,
    string DescriptionKey,
    string DefaultColorKey);

/// <summary>
/// Pure C# rules for codex folders, memo-to-folder routing, cycle prevention, and structural validation.
/// </summary>
public static class CodexRules
{
    public const string CharactersKey = "characters";
    public const string FactionsKey = "factions";
    public const string WorldKey = "world";
    public const string PlacesKey = "places";
    public const string IdeasKey = "ideas";

    public static bool IsProtectedSystemFolder(CodexFolder? folder) =>
        folder?.SystemKey is CharactersKey or IdeasKey;

    public static bool CanAcceptMemos(CodexFolder? folder) =>
        folder != null && !string.Equals(folder.SystemKey, CharactersKey, StringComparison.Ordinal);

    public static bool CanHaveSubfolders(CodexFolder? folder) =>
        folder != null && !string.Equals(folder.SystemKey, CharactersKey, StringComparison.Ordinal);

    public static string DefaultChineseName(string? systemKey) => systemKey switch
    {
        CharactersKey => "人物",
        FactionsKey => "势力宗门",
        WorldKey => "世界设定",
        PlacesKey => "地理",
        IdeasKey => "灵感随记",
        _ => ""
    };

    public static string DisplayName(CodexFolder folder)
    {
        if (!string.IsNullOrWhiteSpace(folder.SystemKey))
        {
            string defaultZh = DefaultChineseName(folder.SystemKey);
            if (string.Equals(folder.Name, defaultZh, StringComparison.Ordinal))
            {
                string key = folder.SystemKey switch
                {
                    CharactersKey => "Codex.Folder.Characters",
                    FactionsKey => "Codex.Folder.Factions",
                    WorldKey => "Codex.Folder.World",
                    PlacesKey => "Codex.Folder.Places",
                    IdeasKey => "Codex.Folder.Ideas",
                    _ => ""
                };
                if (key.Length > 0) return Localization.T(key);
            }
        }
        return folder.Name;
    }

    public static string KindIcon(CodexTemplateKind kind) => kind switch
    {
        CodexTemplateKind.MindMap => "🌿",
        CodexTemplateKind.OrgChart => "🏛",
        CodexTemplateKind.FamilyTree => "🌳",
        CodexTemplateKind.RelationDiagram => "🕸",
        CodexTemplateKind.Timeline => "⏳",
        CodexTemplateKind.StatTable => "📊",
        _ => "📝"
    };

    public static string KindName(CodexTemplateKind kind) => kind switch
    {
        CodexTemplateKind.MindMap => Localization.T("Codex.Tpl.MindMap.Name"),
        CodexTemplateKind.OrgChart => Localization.T("Codex.Tpl.OrgChart.Name"),
        CodexTemplateKind.FamilyTree => Localization.T("Codex.Tpl.FamilyTree.Name"),
        CodexTemplateKind.RelationDiagram => Localization.T("Codex.Tpl.RelationDiagram.Name"),
        CodexTemplateKind.Timeline => Localization.T("Codex.Tpl.Timeline.Name"),
        CodexTemplateKind.StatTable => Localization.T("Codex.Tpl.StatTable.Name"),
        _ => Localization.T("Codex.Tpl.Text.Name")
    };

    /// <summary>
    /// Creates a fresh default folder list. <paramref name="genrePreset"/> is reserved as an
    /// extension hook for future genre-specific default folder sets without changing the schema.
    /// </summary>
    public static List<CodexFolder> CreateDefaultFolders(string? genrePreset = null)
    {
        _ = genrePreset;
        return new List<CodexFolder>
        {
            new() { Name = DefaultChineseName(CharactersKey), Order = 0, SystemKey = CharactersKey },
            new() { Name = DefaultChineseName(FactionsKey), Order = 1, SystemKey = FactionsKey },
            new() { Name = DefaultChineseName(WorldKey), Order = 2, SystemKey = WorldKey },
            new() { Name = DefaultChineseName(PlacesKey), Order = 3, SystemKey = PlacesKey },
            new() { Name = DefaultChineseName(IdeasKey), Order = 4, SystemKey = IdeasKey }
        };
    }

    /// <summary>
    /// Initializes <see cref="Book.CodexFolders"/> if empty, or ensures the protected system folders
    /// exist. Call only when mutating codex folder state; read-only browsing should never call this.
    /// </summary>
    public static List<CodexFolder> EnsureDefaultFolders(Book book, string? genrePreset = null)
    {
        List<CodexFolder> folders = book.EnsureCodexFolders();
        if (folders.Count == 0)
        {
            folders.AddRange(CreateDefaultFolders(genrePreset));
            return folders;
        }
        if (folders.All(f => f.SystemKey != CharactersKey))
        {
            folders.Insert(0, new CodexFolder { Name = DefaultChineseName(CharactersKey), Order = -1, SystemKey = CharactersKey });
        }
        if (folders.All(f => f.SystemKey != IdeasKey))
        {
            int nextOrder = folders.Max(f => f.Order) + 1;
            folders.Add(new CodexFolder { Name = DefaultChineseName(IdeasKey), Order = nextOrder, SystemKey = IdeasKey });
        }
        return folders;
    }

    public static CodexFolder? FindFolder(Book book, Guid? folderId) =>
        folderId is { } id ? book.CodexFolders?.FirstOrDefault(f => f.Id == id) : null;

    public static CodexFolder? FindSystemFolder(IEnumerable<CodexFolder>? folders, string systemKey) =>
        folders?.FirstOrDefault(f => string.Equals(f.SystemKey, systemKey, StringComparison.Ordinal));

    public static CodexFolder? CreateFolder(Book book, string name, Guid? parentId = null)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return null;
        List<CodexFolder> folders = EnsureDefaultFolders(book);
        if (parentId is { } pid)
        {
            CodexFolder? parent = folders.FirstOrDefault(f => f.Id == pid);
            if (parent == null || !CanHaveSubfolders(parent)) return null;
        }
        int nextOrder = folders.Where(f => f.ParentId == parentId).Select(f => f.Order).DefaultIfEmpty(-1).Max() + 1;
        var created = new CodexFolder
        {
            ParentId = parentId,
            Name = trimmed,
            Order = nextOrder,
            SystemKey = null
        };
        folders.Add(created);
        return created;
    }

    public static bool RenameFolder(Book book, Guid folderId, string newName)
    {
        string trimmed = (newName ?? "").Trim();
        if (trimmed.Length == 0) return false;
        CodexFolder? folder = FindFolder(book, folderId);
        if (folder == null) return false;
        folder.Name = trimmed;
        return true;
    }

    public static bool CanMoveFolder(IReadOnlyList<CodexFolder> folders, Guid folderId, Guid? newParentId)
    {
        CodexFolder? folder = folders.FirstOrDefault(f => f.Id == folderId);
        if (folder == null || IsProtectedSystemFolder(folder)) return false;
        if (newParentId == null) return true;
        if (newParentId == folderId) return false;
        CodexFolder? parent = folders.FirstOrDefault(f => f.Id == newParentId.Value);
        if (parent == null || !CanHaveSubfolders(parent)) return false;

        var byId = folders.ToDictionary(f => f.Id);
        var visited = new HashSet<Guid> { folderId };
        Guid? curr = newParentId;
        while (curr is { } id)
        {
            if (!visited.Add(id)) return false;
            curr = byId.TryGetValue(id, out CodexFolder? f) ? f.ParentId : null;
        }
        return true;
    }

    public static bool MoveFolder(Book book, Guid folderId, Guid? newParentId)
    {
        if (book.CodexFolders == null) return false;
        if (!CanMoveFolder(book.CodexFolders, folderId, newParentId)) return false;
        CodexFolder folder = book.CodexFolders.First(f => f.Id == folderId);
        folder.ParentId = newParentId;
        folder.Order = book.CodexFolders.Where(f => f.ParentId == newParentId && f.Id != folderId)
            .Select(f => f.Order).DefaultIfEmpty(-1).Max() + 1;
        return true;
    }

    public static bool ReorderFolder(Book book, Guid folderId, int direction)
    {
        if (book.CodexFolders == null || direction is not (-1 or 1)) return false;
        CodexFolder? target = FindFolder(book, folderId);
        if (target == null) return false;
        List<CodexFolder> siblings = book.CodexFolders
            .Where(f => f.ParentId == target.ParentId)
            .OrderBy(f => f.Order)
            .ThenBy(f => f.Name, StringComparer.CurrentCulture)
            .ToList();
        int idx = siblings.FindIndex(f => f.Id == folderId);
        int swap = idx + direction;
        if (idx < 0 || swap < 0 || swap >= siblings.Count) return false;
        (siblings[idx], siblings[swap]) = (siblings[swap], siblings[idx]);
        for (int i = 0; i < siblings.Count; i++) siblings[i].Order = i;
        return true;
    }

    /// <summary>
    /// Deletes a non-protected folder and its descendant subfolders, safely migrating all memos
    /// (active or soft-deleted) in that subtree back to the system Ideas folder (FolderId = null).
    /// </summary>
    public static bool DeleteFolder(Book book, Guid folderId)
    {
        if (book.CodexFolders == null) return false;
        CodexFolder? target = FindFolder(book, folderId);
        if (target == null || IsProtectedSystemFolder(target)) return false;

        var removed = CollectSubtreeIds(book.CodexFolders, folderId);
        if (book.Memos != null)
        {
            foreach (Memo memo in book.Memos)
            {
                if (memo.FolderId is { } fid && removed.Contains(fid))
                {
                    memo.FolderId = null;
                    memo.UpdatedAt = DateTimeOffset.Now;
                }
            }
        }
        book.CodexFolders.RemoveAll(f => removed.Contains(f.Id));
        return true;
    }

    public static HashSet<Guid> CollectSubtreeIds(IReadOnlyList<CodexFolder> folders, Guid rootId)
    {
        var result = new HashSet<Guid> { rootId };
        bool added = true;
        while (added)
        {
            added = false;
            foreach (CodexFolder folder in folders)
            {
                if (folder.ParentId is { } pid && result.Contains(pid) && result.Add(folder.Id))
                    added = true;
            }
        }
        return result;
    }

    /// <summary>Moves a memo to the target folder. Ideas folder normalizes FolderId to null.</summary>
    public static bool MoveMemoToFolder(Book book, Guid memoId, Guid? targetFolderId)
    {
        Memo? memo = MemoModel.Find(book, memoId);
        if (memo == null) return false;
        if (targetFolderId is { } tid)
        {
            CodexFolder? folder = FindFolder(book, tid);
            if (folder == null || !CanAcceptMemos(folder)) return false;
            memo.FolderId = string.Equals(folder.SystemKey, IdeasKey, StringComparison.Ordinal) ? null : tid;
        }
        else
        {
            memo.FolderId = null;
        }
        memo.UpdatedAt = DateTimeOffset.Now;
        return true;
    }

    /// <summary>
    /// Resolves whether a memo belongs to <paramref name="folder"/> given the active folder list.
    /// Memos with FolderId == null (or pointing to a non-existent folder) belong to the Ideas folder.
    /// </summary>
    public static bool MemoBelongsToFolder(
        IReadOnlyList<CodexFolder> folders,
        MemoRow row,
        CodexFolder folder,
        bool includeSubfolders = false)
    {
        if (row.Legacy)
            return string.Equals(folder.SystemKey, IdeasKey, StringComparison.Ordinal);

        CodexFolder? ideas = FindSystemFolder(folders, IdeasKey);
        Guid? effectiveId = row.FolderId;
        if (effectiveId == null || folders.All(f => f.Id != effectiveId.Value))
            effectiveId = ideas?.Id;

        if (effectiveId == null) return false;
        if (!includeSubfolders) return effectiveId == folder.Id;
        return CollectSubtreeIds(folders, folder.Id).Contains(effectiveId.Value);
    }

    /// <summary>Flattens folders into display tree order with nesting depth.</summary>
    public static List<(CodexFolder Folder, int Depth)> FlattenTree(
        IReadOnlyList<CodexFolder> folders,
        IReadOnlySet<Guid>? collapsedIds = null)
    {
        var result = new List<(CodexFolder, int)>();
        var visited = new HashSet<Guid>();
        void Visit(Guid? parentId, int depth)
        {
            var children = folders
                .Where(f => f.ParentId == parentId)
                .OrderBy(f => f.Order)
                .ThenBy(f => f.Name, StringComparer.CurrentCulture);
            foreach (CodexFolder folder in children)
            {
                if (!visited.Add(folder.Id)) continue;
                result.Add((folder, depth));
                if (collapsedIds == null || !collapsedIds.Contains(folder.Id))
                    Visit(folder.Id, depth + 1);
            }
        }
        Visit(null, 0);
        return result;
    }

    /// <summary>Structural validation applied on book load and save.</summary>
    public static string? StructuralProblem(Book book)
    {
        if (book.CodexFolders != null)
        {
            var byId = new Dictionary<Guid, CodexFolder>();
            foreach (CodexFolder? folder in book.CodexFolders)
            {
                if (folder == null) return "设定集文件夹列表包含空项";
                if (folder.Id == Guid.Empty) return "设定集文件夹编号为空";
                if (!byId.TryAdd(folder.Id, folder)) return "设定集文件夹编号重复";
                if (string.IsNullOrWhiteSpace(folder.Name)) return "设定集文件夹名称为空";
            }
            foreach (CodexFolder folder in book.CodexFolders)
            {
                if (folder.ParentId is { } pid)
                {
                    if (!byId.ContainsKey(pid)) return "设定集文件夹的父文件夹不存在";
                    var chain = new HashSet<Guid> { folder.Id };
                    Guid? curr = pid;
                    while (curr is { } id)
                    {
                        if (!chain.Add(id)) return "设定集文件夹存在循环嵌套";
                        curr = byId.TryGetValue(id, out CodexFolder? parent) ? parent.ParentId : null;
                    }
                }
            }
        }

        if (book.Memos != null)
        {
            foreach (Memo? memo in book.Memos)
            {
                if (memo == null) continue;
                if (memo.FolderId == Guid.Empty) return "设定条目所属文件夹编号为空";
                if (memo.Structure != null && StructureProblem(memo.Structure) is { } problem)
                    return problem;
            }
        }
        return null;
    }

    public static string? StructureProblem(CodexStructure structure)
    {
        if (!Enum.IsDefined(typeof(CodexTemplateKind), structure.Kind))
            return "设定结构模板类型无效";

        if (structure.Nodes != null)
        {
            var byId = new Dictionary<Guid, CodexTreeNode>();
            foreach (CodexTreeNode? node in structure.Nodes)
            {
                if (node == null) return "树形结构节点包含空项";
                if (node.Id == Guid.Empty) return "树形结构节点编号为空";
                if (!byId.TryAdd(node.Id, node)) return "树形结构节点编号重复";
                if (node.Label == null) return "树形结构节点缺少名称";
            }
            foreach (CodexTreeNode node in structure.Nodes)
            {
                if (node.ParentId is { } pid)
                {
                    if (!byId.ContainsKey(pid)) return "树形结构父节点不存在";
                    var chain = new HashSet<Guid> { node.Id };
                    Guid? curr = pid;
                    while (curr is { } id)
                    {
                        if (!chain.Add(id)) return "树形结构存在循环引用";
                        curr = byId.TryGetValue(id, out CodexTreeNode? p) ? p.ParentId : null;
                    }
                }
            }
        }

        if (structure.DiagramNodes != null)
        {
            var nodeIds = new HashSet<Guid>();
            foreach (CodexDiagramNode? node in structure.DiagramNodes)
            {
                if (node == null) return "关系图节点包含空项";
                if (node.Id == Guid.Empty) return "关系图节点编号为空";
                if (!nodeIds.Add(node.Id)) return "关系图节点编号重复";
                if (node.Label == null) return "关系图节点缺少名称";
                if (double.IsNaN(node.X) || double.IsInfinity(node.X) ||
                    double.IsNaN(node.Y) || double.IsInfinity(node.Y))
                    return "关系图节点坐标无效";
            }
            if (structure.DiagramEdges != null)
            {
                var edgeIds = new HashSet<Guid>();
                foreach (CodexDiagramEdge? edge in structure.DiagramEdges)
                {
                    if (edge == null) return "关系图连线包含空项";
                    if (edge.Id == Guid.Empty) return "关系图连线编号为空";
                    if (!edgeIds.Add(edge.Id)) return "关系图连线编号重复";
                    if (!nodeIds.Contains(edge.SourceId) || !nodeIds.Contains(edge.TargetId))
                        return "关系图连线指向不存在的节点";
                    if (edge.Label == null) return "关系图连线缺少标签";
                }
            }
        }

        if (structure.Events != null)
        {
            var evIds = new HashSet<Guid>();
            foreach (CodexTimelineEvent? ev in structure.Events)
            {
                if (ev == null) return "时间线事件包含空项";
                if (ev.Id == Guid.Empty) return "时间线事件编号为空";
                if (!evIds.Add(ev.Id)) return "时间线事件编号重复";
                if (ev.TimeLabel == null || ev.Title == null) return "时间线事件缺少时间标记或标题";
            }
        }

        if (structure.Columns != null && structure.Columns.Any(c => c == null))
            return "属性表表头包含空项";
        if (structure.Rows != null && structure.Rows.Any(r => r == null))
            return "属性表数据行包含空项";

        return null;
    }
}

/// <summary>
/// Built-in 7-kind structural template catalog. Instantiating a template always produces a deep
/// copy with brand-new Guids so templates and user entries never interfere with one another.
/// </summary>
public static class CodexTemplateCatalog
{
    public static readonly IReadOnlyList<CodexTemplateEntry> All = new[]
    {
        new CodexTemplateEntry("text", CodexTemplateKind.Text, "📝",
            "Codex.Tpl.Text.Name", "Codex.Tpl.Text.Desc", "paper"),
        new CodexTemplateEntry("mindmap", CodexTemplateKind.MindMap, "🌿",
            "Codex.Tpl.MindMap.Name", "Codex.Tpl.MindMap.Desc", "sage"),
        new CodexTemplateEntry("relation", CodexTemplateKind.RelationDiagram, "🕸",
            "Codex.Tpl.RelationDiagram.Name", "Codex.Tpl.RelationDiagram.Desc", "mist"),
        new CodexTemplateEntry("orgchart", CodexTemplateKind.OrgChart, "🏛",
            "Codex.Tpl.OrgChart.Name", "Codex.Tpl.OrgChart.Desc", "apricot"),
        new CodexTemplateEntry("timeline", CodexTemplateKind.Timeline, "⏳",
            "Codex.Tpl.Timeline.Name", "Codex.Tpl.Timeline.Desc", "lavender"),
        new CodexTemplateEntry("stattable", CodexTemplateKind.StatTable, "📊",
            "Codex.Tpl.StatTable.Name", "Codex.Tpl.StatTable.Desc", "paper"),
        new CodexTemplateEntry("familytree", CodexTemplateKind.FamilyTree, "🌳",
            "Codex.Tpl.FamilyTree.Name", "Codex.Tpl.FamilyTree.Desc", "sakura")
    };

    public static CodexTemplateEntry? Find(string? templateId) =>
        string.IsNullOrWhiteSpace(templateId)
            ? null
            : All.FirstOrDefault(t => string.Equals(t.Id, templateId.Trim(), StringComparison.OrdinalIgnoreCase));

    public static CodexTemplateEntry FindByKind(CodexTemplateKind kind) =>
        All.FirstOrDefault(t => t.Kind == kind) ?? All[0];

    public static CodexStructure? CreateStarterStructure(CodexTemplateKind kind)
    {
        switch (kind)
        {
            case CodexTemplateKind.MindMap:
            {
                var root = new CodexTreeNode { Label = "核心主题", Note = "围绕中心向外发散灵感分支", Order = 0 };
                var b1 = new CodexTreeNode { ParentId = root.Id, Label = "核心设定", Note = "世界观基石", Order = 0 };
                var b2 = new CodexTreeNode { ParentId = root.Id, Label = "冲突伏笔", Note = "主线矛盾来源", Order = 1 };
                var b1a = new CodexTreeNode { ParentId = b1.Id, Label = "规则与代价", Order = 0 };
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.MindMap,
                    Nodes = new List<CodexTreeNode> { root, b1, b2, b1a }
                };
            }
            case CodexTemplateKind.OrgChart:
            {
                var head = new CodexTreeNode { Label = "青云宗", RoleTitle = "宗主", Note = "执掌宗门大印", Order = 0 };
                var left = new CodexTreeNode { ParentId = head.Id, Label = "执法堂", RoleTitle = "大长老", Note = "监察戒律", Order = 0 };
                var right = new CodexTreeNode { ParentId = head.Id, Label = "丹剑阁", RoleTitle = "阁主", Note = "炼器传功", Order = 1 };
                var sub = new CodexTreeNode { ParentId = left.Id, Label = "外门巡察队", RoleTitle = "执事", Order = 0 };
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.OrgChart,
                    Nodes = new List<CodexTreeNode> { head, left, right, sub }
                };
            }
            case CodexTemplateKind.FamilyTree:
            {
                var ancestor = new CodexTreeNode { Label = "沈氏先祖", RelationLabel = "家主", Note = "开宗立族", Order = 0 };
                var elder = new CodexTreeNode { ParentId = ancestor.Id, Label = "长房", RelationLabel = "长子", Order = 0 };
                var younger = new CodexTreeNode { ParentId = ancestor.Id, Label = "二房", RelationLabel = "次子", Order = 1 };
                var heir = new CodexTreeNode { ParentId = elder.Id, Label = "当代少主", RelationLabel = "嫡孙", Order = 0 };
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.FamilyTree,
                    Nodes = new List<CodexTreeNode> { ancestor, elder, younger, heir }
                };
            }
            case CodexTemplateKind.RelationDiagram:
            {
                var n1 = new CodexDiagramNode { Label = "潮汐会", Group = "海上势力", X = 120, Y = 120, Note = "掌控灯塔航线" };
                var n2 = new CodexDiagramNode { Label = "黑帆帮", Group = "敌对势力", X = 420, Y = 120, Note = "走私与劫掠" };
                var n3 = new CodexDiagramNode { Label = "雾港商会", Group = "中立势力", X = 270, Y = 290, Note = "提供补给与情报" };
                var e1 = new CodexDiagramEdge { SourceId = n1.Id, TargetId = n2.Id, Label = "宿敌对峙", Category = RelationCategory.Hostile, Note = "争夺外海航权" };
                var e2 = new CodexDiagramEdge { SourceId = n1.Id, TargetId = n3.Id, Label = "贸易同盟", Category = RelationCategory.Friendly };
                var e3 = new CodexDiagramEdge { SourceId = n3.Id, TargetId = n2.Id, Label = "暗中往来", Category = RelationCategory.Neutral };
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.RelationDiagram,
                    DiagramNodes = new List<CodexDiagramNode> { n1, n2, n3 },
                    DiagramEdges = new List<CodexDiagramEdge> { e1, e2, e3 }
                };
            }
            case CodexTemplateKind.Timeline:
            {
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.Timeline,
                    Events = new List<CodexTimelineEvent>
                    {
                        new() { TimeLabel = "纪元初年", Title = "旧都建立", Description = "各方势力签订盟约。", Order = 0 },
                        new() { TimeLabel = "第三百年", Title = "潮汐大变", Description = "外海雾起，航路断绝。", Order = 1 },
                        new() { TimeLabel = "故事开篇", Title = "灯塔重燃", Description = "主角抵达雾港。", Order = 2 }
                    }
                };
            }
            case CodexTemplateKind.StatTable:
            {
                return new CodexStructure
                {
                    Kind = CodexTemplateKind.StatTable,
                    Columns = new List<string> { "境界 / 等级", "核心特征", "寿元 / 战力", "突破条件" },
                    Rows = new List<List<string>>
                    {
                        new() { "一阶 · 启明", "初次感应灵息", "常人二倍", "引气入体" },
                        new() { "二阶 · 凝脉", "灵力贯通经脉", "百岁", "打通十二正经" },
                        new() { "三阶 · 破虚", "可御空而行", "三百岁", "心魔试炼" }
                    }
                };
            }
            default:
                return null;
        }
    }

    /// <summary>Creates a new independent memo in <paramref name="book"/> from a catalog template.</summary>
    public static Memo Instantiate(string templateId, Book book, Guid? folderId = null, string? customTitle = null)
    {
        CodexTemplateEntry entry = Find(templateId) ?? All[0];
        return Instantiate(entry.Kind, book, folderId, customTitle);
    }

    public static Memo Instantiate(CodexTemplateKind kind, Book book, Guid? folderId = null, string? customTitle = null)
    {
        CodexTemplateEntry entry = FindByKind(kind);
        string title = string.IsNullOrWhiteSpace(customTitle)
            ? Localization.T(entry.NameKey)
            : customTitle.Trim();
        Memo memo = MemoModel.New(book, title, string.Empty, entry.DefaultColorKey);
        memo.Structure = CreateStarterStructure(kind)?.CloneWithFreshIds();

        if (folderId is { } fid && book.CodexFolders != null)
        {
            CodexFolder? target = CodexRules.FindFolder(book, fid);
            if (target != null && CodexRules.CanAcceptMemos(target) &&
                !string.Equals(target.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal))
            {
                memo.FolderId = fid;
            }
        }
        return memo;
    }
}

/// <summary>
/// Pure C# plain-text and RFC-4180 CSV exporter for Codex entries and <see cref="CodexTemplateKind.StatTable"/>
/// structures (including AI comic storyboard tables). Produces Markdown-free plain text.
/// </summary>
public static class CodexExport
{
    public static string FormatTableAsPlainText(string? title, CodexStructure? structure)
    {
        if (structure == null) return string.Empty;
        IReadOnlyList<string> cols = structure.Columns ?? (IReadOnlyList<string>)Array.Empty<string>();
        IReadOnlyList<List<string>> rows = structure.Rows ?? (IReadOnlyList<List<string>>)Array.Empty<List<string>>();

        if (cols.Count == 0 && rows.Count == 0)
            return string.IsNullOrWhiteSpace(title) ? string.Empty : title.Trim();

        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title))
        {
            sb.AppendLine(title.Trim());
            sb.AppendLine(new string('-', Math.Clamp(title.Trim().Length * 2, 12, 48)));
        }

        if (rows.Count == 0)
        {
            sb.AppendLine(string.Join(" | ", cols));
            return sb.ToString().TrimEnd();
        }

        for (int r = 0; r < rows.Count; r++)
        {
            List<string> row = rows[r] ?? new List<string>();
            int colTotal = Math.Max(cols.Count, row.Count);
            if (r > 0) sb.AppendLine();
            sb.Append('[').Append(r + 1).AppendLine("]");
            for (int c = 0; c < colTotal; c++)
            {
                string colName = c < cols.Count && !string.IsNullOrWhiteSpace(cols[c])
                    ? cols[c].Trim()
                    : $"列 {c + 1}";
                string val = c < row.Count ? (row[c] ?? string.Empty).Trim() : string.Empty;
                if (val.Contains('\n'))
                {
                    sb.Append(colName).AppendLine("：");
                    foreach (string line in val.Replace("\r\n", "\n").Split('\n'))
                        sb.Append("  ").AppendLine(line);
                }
                else
                {
                    sb.Append(colName).Append("：").AppendLine(val);
                }
            }
        }

        return sb.ToString().TrimEnd();
    }

    public static string FormatTableAsCsv(CodexStructure? structure)
    {
        if (structure == null) return string.Empty;
        List<string> cols = structure.Columns ?? new List<string>();
        List<List<string>> rows = structure.Rows ?? new List<List<string>>();
        if (cols.Count == 0 && rows.Count == 0) return string.Empty;

        int colCount = cols.Count;
        foreach (List<string> row in rows)
            if (row != null && row.Count > colCount) colCount = row.Count;

        var sb = new StringBuilder();
        if (colCount > 0)
        {
            for (int c = 0; c < colCount; c++)
            {
                if (c > 0) sb.Append(',');
                string header = c < cols.Count ? (cols[c] ?? string.Empty) : $"Column {c + 1}";
                sb.Append(EscapeCsvCell(header));
            }
            sb.Append("\r\n");
        }

        foreach (List<string> row in rows)
        {
            for (int c = 0; c < colCount; c++)
            {
                if (c > 0) sb.Append(',');
                string cell = row != null && c < row.Count ? (row[c] ?? string.Empty) : string.Empty;
                sb.Append(EscapeCsvCell(cell));
            }
            sb.Append("\r\n");
        }

        return sb.ToString();
    }

    public static string FormatMemoAsPlainText(Memo? memo)
    {
        if (memo == null) return string.Empty;
        string title = (memo.Title ?? string.Empty).Trim();
        CodexStructure? s = memo.Structure;
        if (s == null || s.Kind == CodexTemplateKind.Text)
        {
            string body = (memo.Text ?? string.Empty).Trim();
            if (title.Length == 0) return body;
            if (body.Length == 0) return title;
            return title + "\r\n\r\n" + body;
        }

        if (s.Kind == CodexTemplateKind.StatTable)
            return FormatTableAsPlainText(title, s);

        var sb = new StringBuilder();
        if (title.Length > 0)
        {
            sb.AppendLine(title);
            sb.AppendLine(new string('-', Math.Clamp(title.Length * 2, 12, 48)));
        }

        switch (s.Kind)
        {
            case CodexTemplateKind.Timeline:
                foreach (CodexTimelineEvent ev in (s.Events ?? new List<CodexTimelineEvent>()).OrderBy(e => e.Order))
                {
                    sb.Append('[').Append((ev.TimeLabel ?? string.Empty).Trim()).Append("] ").AppendLine((ev.Title ?? string.Empty).Trim());
                    if (!string.IsNullOrWhiteSpace(ev.Description))
                        sb.Append("  ").AppendLine(ev.Description.Trim());
                }
                break;

            case CodexTemplateKind.MindMap:
            case CodexTemplateKind.OrgChart:
            case CodexTemplateKind.FamilyTree:
                List<CodexTreeNode> nodes = s.Nodes ?? new List<CodexTreeNode>();
                var byParent = new Dictionary<Guid, List<CodexTreeNode>>();
                var roots = new List<CodexTreeNode>();
                var idSet = new HashSet<Guid>(nodes.Select(n => n.Id));
                foreach (CodexTreeNode n in nodes.OrderBy(n => n.Order))
                {
                    if (n.ParentId is { } pid && idSet.Contains(pid))
                    {
                        if (!byParent.TryGetValue(pid, out List<CodexTreeNode>? list))
                        {
                            list = new List<CodexTreeNode>();
                            byParent[pid] = list;
                        }
                        list.Add(n);
                    }
                    else
                    {
                        roots.Add(n);
                    }
                }
                void AppendTree(CodexTreeNode node, int depth)
                {
                    sb.Append(new string(' ', depth * 2));
                    sb.Append("- ").Append((node.Label ?? string.Empty).Trim());
                    if (!string.IsNullOrWhiteSpace(node.RoleTitle))
                        sb.Append("（").Append(node.RoleTitle.Trim()).Append('）');
                    if (!string.IsNullOrWhiteSpace(node.RelationLabel))
                        sb.Append(" [").Append(node.RelationLabel.Trim()).Append(']');
                    if (!string.IsNullOrWhiteSpace(node.Note))
                        sb.Append("：").Append(node.Note.Trim());
                    sb.AppendLine();
                    if (byParent.TryGetValue(node.Id, out List<CodexTreeNode>? children))
                        foreach (CodexTreeNode child in children) AppendTree(child, depth + 1);
                }
                foreach (CodexTreeNode root in roots) AppendTree(root, 0);
                break;

            case CodexTemplateKind.RelationDiagram:
                List<CodexDiagramNode> dNodes = s.DiagramNodes ?? new List<CodexDiagramNode>();
                List<CodexDiagramEdge> dEdges = s.DiagramEdges ?? new List<CodexDiagramEdge>();
                var nodeNames = dNodes.ToDictionary(n => n.Id, n => n.Label ?? string.Empty);
                foreach (CodexDiagramNode n in dNodes)
                {
                    sb.Append("- ").Append((n.Label ?? string.Empty).Trim());
                    if (!string.IsNullOrWhiteSpace(n.Group)) sb.Append(" [").Append(n.Group.Trim()).Append(']');
                    if (!string.IsNullOrWhiteSpace(n.Note)) sb.Append("：").Append(n.Note.Trim());
                    sb.AppendLine();
                }
                if (dEdges.Count > 0)
                {
                    sb.AppendLine();
                    foreach (CodexDiagramEdge e in dEdges)
                    {
                        string from = nodeNames.GetValueOrDefault(e.SourceId, "?");
                        string to = nodeNames.GetValueOrDefault(e.TargetId, "?");
                        sb.Append(from).Append(" -> ").Append(to);
                        if (!string.IsNullOrWhiteSpace(e.Label)) sb.Append("：").Append(e.Label.Trim());
                        if (!string.IsNullOrWhiteSpace(e.Note)) sb.Append("（").Append(e.Note.Trim()).Append('）');
                        sb.AppendLine();
                    }
                }
                break;
        }

        return sb.ToString().TrimEnd();
    }

    public static void WriteUtf8BomFile(string path, string content)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, content ?? string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public static string SanitizeFileName(string? raw, string fallback = "codex-export")
    {
        string text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return fallback;
        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(text.Length);
        foreach (char ch in text)
        {
            sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
        }
        string cleaned = sb.ToString().Trim(' ', '.');
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    private static string EscapeCsvCell(string value)
    {
        string s = value ?? string.Empty;
        if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0)
            return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
