namespace Novelsoul;

/// <summary>
/// All interface strings. Keys are stable and semantic; every language must keep the same
/// {0}/{1} placeholders as Chinese. Author content never goes through this catalog.
/// </summary>
internal static partial class Strings
{
    public sealed record Entry(string Key, string Zh, string Ja, string En)
    {
        public string? For(string language) => language switch
        {
            "ja-JP" => Ja,
            "en-US" => En,
            _ => Zh
        };
    }

    private static Entry E(string key, string zh, string ja, string en) => new(key, zh, ja, en);

    public static readonly IReadOnlyDictionary<string, Entry> ByKey;
    public static readonly IReadOnlyDictionary<string, Entry> KeyForChinese;
    public static IReadOnlyList<Entry> All { get; private set; } = Array.Empty<Entry>();

    static Strings()
    {
        var all = new List<Entry>();
        all.AddRange(WriterEntries());
        all.AddRange(KnowledgeEntries());
        all.AddRange(MapEntries());
        all.AddRange(GraphEntries());
        all.AddRange(Day16Entries());
        all.AddRange(CodexEntries());
        all.AddRange(Task19Entries());
        all.AddRange(Task20Entries());
        all.AddRange(Task20_5Entries());
        all.AddRange(Task21Entries());
        all.AddRange(Task22Entries());
        all.AddRange(Task23Entries());
        all.AddRange(Task24Entries());
        all.AddRange(Task25Entries());
        all.AddRange(Task26Entries());
        all.AddRange(Task27Entries());
        var byKey = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var byChinese = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var entry in all)
        {
            byKey[entry.Key] = entry;
            byChinese.TryAdd(entry.Zh, entry);
        }
        ByKey = byKey;
        KeyForChinese = byChinese;
        All = all;
    }

    public static bool TryGet(string key, out Entry entry) => ByKey.TryGetValue(key, out entry!);
}
