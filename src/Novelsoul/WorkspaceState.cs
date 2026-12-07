using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novelsoul;

/// <summary>Per-entry editor scroll and caret position saved outside the book file.</summary>
public sealed class EntryViewState
{
    public double VerticalOffset { get; set; }
    public int CaretIndex { get; set; }
}

/// <summary>Persisted position and pin state for one character node in the relationship graph.</summary>
public sealed class GraphNodeLayout
{
    public double X { get; set; }
    public double Y { get; set; }
    public bool Pinned { get; set; }
}

/// <summary>Per-book persisted relationship graph viewport and manual/pinned node layout.</summary>
public sealed class GraphViewState
{
    public double Zoom { get; set; } = 1;
    public double PanX { get; set; }
    public double PanY { get; set; }
    public Dictionary<Guid, GraphNodeLayout> Nodes { get; set; } = new();

    public GraphViewState Clone() => new()
    {
        Zoom = Zoom,
        PanX = PanX,
        PanY = PanY,
        Nodes = Nodes.ToDictionary(
            pair => pair.Key,
            pair => new GraphNodeLayout { X = pair.Value.X, Y = pair.Value.Y, Pinned = pair.Value.Pinned })
    };
}

/// <summary>Per-book remembered active entry and per-entry scroll/caret positions.</summary>
public sealed class BookViewState
{
    public Guid? LastEntryId { get; set; }
    public Dictionary<Guid, EntryViewState> Entries { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GraphViewState? Graph { get; set; }
}

/// <summary>
/// Persisted workspace UI &amp; reading-position state stored alongside the shelf, never inside
/// individual book files so read-only opening never alters manuscript bytes or SchemaVersion.
/// </summary>
public sealed class WorkspaceState
{
    public const int CurrentVersion = 1;
    public const double MinToolWidth = 150;
    public const double MaxToolWidth = 520;
    public const double DefaultToolWidth = 240;
    public const int DefaultFontSize = 18;
    public static readonly int[] AllowedFontSizes = { 14, 16, 18, 20, 22, 24, 28, 32 };

    public int Version { get; set; } = CurrentVersion;
    public Guid? LastBookId { get; set; }
    public bool NavCollapsed { get; set; }
    public bool ToolsCollapsed { get; set; } = true;
    public double ToolWidth { get; set; } = DefaultToolWidth;
    public string RightSection { get; set; } = "Memo";
    public int FontSize { get; set; } = DefaultFontSize;
    public Dictionary<Guid, BookViewState> Books { get; set; } = new();
}

/// <summary>Atomic, fault-tolerant reader/writer for <see cref="WorkspaceState"/>.</summary>
public static class WorkspaceStateStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static WorkspaceState Load(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new WorkspaceState();
            string raw = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<WorkspaceState>(raw);
            if (parsed == null || parsed.Version != WorkspaceState.CurrentVersion)
                return new WorkspaceState();
            Normalize(parsed);
            return parsed;
        }
        catch
        {
            return new WorkspaceState();
        }
    }

    public static void Save(string path, WorkspaceState state)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Normalize(state);
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(state, Options);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    public static void Normalize(WorkspaceState state)
    {
        state.Version = WorkspaceState.CurrentVersion;
        if (double.IsNaN(state.ToolWidth) || double.IsInfinity(state.ToolWidth) || state.ToolWidth <= 0)
            state.ToolWidth = WorkspaceState.DefaultToolWidth;
        else
            state.ToolWidth = Math.Clamp(state.ToolWidth, WorkspaceState.MinToolWidth, WorkspaceState.MaxToolWidth);

        state.RightSection = state.RightSection switch
        {
            "Memo" or "Character" or "Ai" => state.RightSection,
            _ => "Memo"
        };

        if (!WorkspaceState.AllowedFontSizes.Contains(state.FontSize))
            state.FontSize = WorkspaceState.DefaultFontSize;

        state.Books ??= new Dictionary<Guid, BookViewState>();
        var invalidBookKeys = state.Books.Where(pair => pair.Key == Guid.Empty || pair.Value == null)
            .Select(pair => pair.Key).ToList();
        foreach (Guid key in invalidBookKeys) state.Books.Remove(key);

        foreach (BookViewState bookState in state.Books.Values)
        {
            bookState.Entries ??= new Dictionary<Guid, EntryViewState>();
            var invalidEntries = bookState.Entries.Where(pair => pair.Key == Guid.Empty || pair.Value == null)
                .Select(pair => pair.Key).ToList();
            foreach (Guid key in invalidEntries) bookState.Entries.Remove(key);

            foreach (EntryViewState entryState in bookState.Entries.Values)
            {
                if (double.IsNaN(entryState.VerticalOffset) || double.IsInfinity(entryState.VerticalOffset) ||
                    entryState.VerticalOffset < 0)
                    entryState.VerticalOffset = 0;
                if (entryState.CaretIndex < 0)
                    entryState.CaretIndex = 0;
            }

            if (bookState.Graph != null) NormalizeGraph(bookState.Graph);
        }
    }

    public static void NormalizeGraph(GraphViewState graph)
    {
        if (double.IsNaN(graph.Zoom) || double.IsInfinity(graph.Zoom) || graph.Zoom <= 0)
            graph.Zoom = 1;
        else
            graph.Zoom = Math.Clamp(graph.Zoom, 0.05, 2.0);

        if (double.IsNaN(graph.PanX) || double.IsInfinity(graph.PanX)) graph.PanX = 0;
        if (double.IsNaN(graph.PanY) || double.IsInfinity(graph.PanY)) graph.PanY = 0;

        graph.Nodes ??= new Dictionary<Guid, GraphNodeLayout>();
        var invalidNodes = graph.Nodes
            .Where(pair => pair.Key == Guid.Empty || pair.Value == null ||
                           double.IsNaN(pair.Value.X) || double.IsInfinity(pair.Value.X) ||
                           double.IsNaN(pair.Value.Y) || double.IsInfinity(pair.Value.Y))
            .Select(pair => pair.Key)
            .ToList();
        foreach (Guid key in invalidNodes) graph.Nodes.Remove(key);
    }

    public static GraphViewState? LoadGraphLayout(string? path, Guid bookId)
    {
        if (string.IsNullOrWhiteSpace(path) || bookId == Guid.Empty) return null;
        WorkspaceState state = Load(path);
        return state.Books.TryGetValue(bookId, out BookViewState? bookState) && bookState.Graph != null
            ? bookState.Graph.Clone()
            : null;
    }

    public static void SaveGraphLayout(string? path, Guid bookId, GraphViewState graphState)
    {
        if (string.IsNullOrWhiteSpace(path) || bookId == Guid.Empty || graphState == null) return;
        WorkspaceState state = Load(path);
        if (!state.Books.TryGetValue(bookId, out BookViewState? bookState))
        {
            bookState = new BookViewState();
            state.Books[bookId] = bookState;
        }
        GraphViewState copy = graphState.Clone();
        NormalizeGraph(copy);
        bookState.Graph = copy;
        Save(path, state);
    }
}
