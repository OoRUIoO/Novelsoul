using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Novelsoul;

public enum RagSourceKind
{
    Chapter,
    Character,
    Codex,
    MapMarker
}

public enum RagRetrievalMode
{
    AutoHybrid,
    LexicalOnly
}

public sealed record RagChunk(
    string ChunkId,
    Guid BookId,
    RagSourceKind SourceKind,
    Guid TargetId,
    string Title,
    string SubTitle,
    string Text,
    int StartOffset,
    int Length,
    string ContentHash);

public sealed record RagHit(
    RagChunk Chunk,
    double Score,
    bool MatchedByVector,
    string Snippet);

public sealed record RagSearchResult(
    IReadOnlyList<RagHit> Hits,
    bool UsedVector,
    string FallbackReason);

public sealed record RagCitationVerification(
    IReadOnlyList<int> ValidCitations,
    IReadOnlyList<int> OutOfRangeCitations,
    bool HasOutOfRange);

public sealed record AiAskBookResult(
    bool Success,
    string Answer,
    IReadOnlyList<RagHit> Hits,
    bool UsedVector,
    string FallbackReason,
    AiErrorKind ErrorKind,
    string ErrorMessage,
    RagCitationVerification? CitationCheck = null);

/// <summary>
/// Pure C# single-book chunker (zero WPF dependencies). Indexes chapters (with exact offsets),
/// characters, codex entries, and multi-level map markers from one <see cref="Book"/> only.
/// </summary>
public static class BookRagChunker
{
    public const int TargetChunkChars = 360;
    public const int OverlapChars = 60;

    public static List<RagChunk> BuildChunks(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        var chunks = new List<RagChunk>();

        // 1. Chapters
        foreach (Entry entry in book.Entries)
        {
            if (entry.Kind != "章节") continue;
            string text = entry.Text ?? "";
            if (string.IsNullOrWhiteSpace(text)) continue;

            int pos = 0;
            int idx = 0;
            while (pos < text.Length)
            {
                int end = Math.Min(text.Length, pos + TargetChunkChars);
                if (end < text.Length)
                {
                    int nl = text.LastIndexOf('\n', end - 1, Math.Min(120, end - pos));
                    if (nl > pos + 120) end = nl + 1;
                    else
                    {
                        int punc = FindSentenceBreak(text, pos + 120, end);
                        if (punc > pos + 120) end = punc;
                    }
                }

                int len = end - pos;
                string slice = text.Substring(pos, len);
                if (!string.IsNullOrWhiteSpace(slice))
                {
                    chunks.Add(MakeChunk(
                        $"ch:{entry.Id:N}:{idx}",
                        book.Id,
                        RagSourceKind.Chapter,
                        entry.Id,
                        entry.Title,
                        "",
                        slice,
                        pos,
                        len));
                    idx++;
                }

                if (end >= text.Length) break;
                int nextPos = Math.Max(pos + 1, end - OverlapChars);
                pos = nextPos;
            }
        }

        // 2. Characters
        foreach (KbCard ch in CharacterModel.Characters(book))
        {
            var sb = new StringBuilder();
            sb.Append(ch.Title);
            string alias = CharacterModel.ReadText(ch, CharacterModel.RoleField(book.Knowledge, ch, RoleFields.Alias));
            if (!string.IsNullOrWhiteSpace(alias)) sb.Append("（别名：").Append(alias).Append('）');
            string faction = ch.Faction ?? "";
            if (!string.IsNullOrWhiteSpace(faction)) sb.Append(" 阵营：").Append(faction);
            string app = CharacterModel.ReadText(ch, CharacterModel.RoleField(book.Knowledge, ch, RoleFields.Appearance));
            if (!string.IsNullOrWhiteSpace(app)) sb.Append("\n外貌：").Append(app);
            string pers = CharacterModel.ReadText(ch, CharacterModel.RoleField(book.Knowledge, ch, RoleFields.Personality));
            if (!string.IsNullOrWhiteSpace(pers)) sb.Append("\n性格：").Append(pers);
            string sum = CharacterModel.ReadText(ch, CharacterModel.RoleField(book.Knowledge, ch, RoleFields.Summary));
            if (!string.IsNullOrWhiteSpace(sum)) sb.Append("\n简介：").Append(sum);
            if (!string.IsNullOrWhiteSpace(ch.Notes)) sb.Append("\n备注：").Append(ch.Notes.Trim());
            foreach (var attr in CharacterModel.Attributes(book.Knowledge, ch))
                sb.Append('\n').Append(attr.Field.Name).Append("：").Append(attr.Text);

            string body = sb.ToString().Trim();
            if (body.Length > 0)
            {
                chunks.Add(MakeChunk(
                    $"char:{ch.Id:N}",
                    book.Id,
                    RagSourceKind.Character,
                    ch.Id,
                    ch.Title,
                    faction,
                    body,
                    0,
                    0));
            }
        }

        // 3. Codex memos (skip character-projected memos already covered above)
        foreach (Memo memo in MemoModel.Active(book))
        {
            string? sysKey = CodexRules.FindFolder(book, memo.FolderId)?.SystemKey;
            if (string.Equals(sysKey, CodexRules.CharactersKey, StringComparison.OrdinalIgnoreCase)) continue;
            string title = string.IsNullOrWhiteSpace(memo.Title) ? "未命名设定" : memo.Title.Trim();
            string text = (memo.Text ?? "").Trim();
            string combined = text.Length > 0 ? $"{title}\n{text}" : title;
            chunks.Add(MakeChunk(
                $"codex:{memo.Id:N}",
                book.Id,
                RagSourceKind.Codex,
                memo.Id,
                title,
                CodexRules.FindFolder(book, memo.FolderId)?.Name ?? "",
                combined,
                0,
                0));
        }

        // 4. Map markers (depth 1 + sub-maps)
        if (book.Map != null)
        {
            AppendMapChunks(book.Id, book.Map, book.Map.Id, book.Title, chunks);
            if (book.Map.SubMaps != null)
            {
                foreach (SubMapEntry sub in book.Map.SubMaps)
                {
                    var chain = book.Map.GetBreadcrumbPath(sub.Id, book.Title);
                    string path = string.Join(" › ", chain.Select(c => c.Name));
                    AppendMapChunks(book.Id, sub.Map, sub.Id, path, chunks);
                }
            }
        }

        return chunks;
    }

    private static void AppendMapChunks(Guid bookId, NovelMap map, Guid mapId, string path, List<RagChunk> chunks)
    {
        foreach (MapMarker mk in map.Markers)
        {
            string name = string.IsNullOrWhiteSpace(mk.Name) ? "未命名地点" : mk.Name.Trim();
            string body = string.IsNullOrWhiteSpace(mk.Notes)
                ? $"{path} · {name} ({mk.DisplayIcon})"
                : $"{path} · {name} ({mk.DisplayIcon})：{mk.Notes.Trim()}";
            chunks.Add(MakeChunk(
                $"map:{mapId:N}:{mk.Id:N}",
                bookId,
                RagSourceKind.MapMarker,
                mk.Id,
                name,
                path,
                body,
                0,
                0));
        }
    }

    private static int FindSentenceBreak(string text, int minIdx, int maxIdx)
    {
        for (int i = maxIdx - 1; i >= minIdx; i--)
        {
            char c = text[i];
            if (c is '。' or '！' or '？' or '；' or '.' or '!' or '?')
                return i + 1;
        }
        return -1;
    }

    private static RagChunk MakeChunk(
        string chunkId,
        Guid bookId,
        RagSourceKind kind,
        Guid targetId,
        string title,
        string subTitle,
        string text,
        int startOffset,
        int length)
    {
        byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        string hash = Convert.ToHexString(hashBytes, 0, 8);
        return new RagChunk(chunkId, bookId, kind, targetId, title, subTitle, text, startOffset, length, hash);
    }
}

/// <summary>
/// CJK bigram + unigram and alphanumeric word tokenizer for zero-dependency BM25 search.
/// </summary>
public static class BookRagTokenizer
{
    public static List<string> Tokenize(string? text)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return tokens;

        var word = new StringBuilder();
        var cjkRun = new List<char>();

        void FlushWord()
        {
            if (word.Length > 0)
            {
                tokens.Add(word.ToString().ToLowerInvariant());
                word.Clear();
            }
        }

        void FlushCjk()
        {
            if (cjkRun.Count == 0) return;
            if (cjkRun.Count == 1)
            {
                tokens.Add(cjkRun[0].ToString());
            }
            else
            {
                for (int i = 0; i < cjkRun.Count - 1; i++)
                {
                    tokens.Add(new string(new[] { cjkRun[i], cjkRun[i + 1] }));
                }
            }
            cjkRun.Clear();
        }

        foreach (char ch in text)
        {
            if (IsCjk(ch))
            {
                FlushWord();
                cjkRun.Add(ch);
            }
            else if (char.IsLetterOrDigit(ch))
            {
                FlushCjk();
                word.Append(ch);
            }
            else
            {
                FlushWord();
                FlushCjk();
            }
        }
        FlushWord();
        FlushCjk();
        return tokens;
    }

    private static bool IsCjk(char c) =>
        (c >= '\u4E00' && c <= '\u9FFF') ||
        (c >= '\u3040' && c <= '\u30FF') ||
        (c >= '\u3400' && c <= '\u4DBF');
}

/// <summary>
/// Hybrid BM25 + optional Ollama vector retriever with per-book vector cache and automatic BM25 fallback.
/// </summary>
public static class BookRagRetriever
{
    private sealed class CachedVectorStore
    {
        public string Model { get; set; } = "";
        public Dictionary<string, CachedVectorEntry> Entries { get; set; } = new(StringComparer.Ordinal);
    }

    private sealed class CachedVectorEntry
    {
        public string Hash { get; set; } = "";
        public float[] Vector { get; set; } = Array.Empty<float>();
    }

    public static List<RagHit> SearchLexical(IReadOnlyList<RagChunk> chunks, string query, int topK)
    {
        if (chunks.Count == 0 || string.IsNullOrWhiteSpace(query) || topK <= 0)
            return new List<RagHit>();

        List<string> queryTokens = BookRagTokenizer.Tokenize(query).Distinct(StringComparer.Ordinal).ToList();
        if (queryTokens.Count == 0)
            return new List<RagHit>();

        var docTokens = new List<Dictionary<string, int>>(chunks.Count);
        var df = new Dictionary<string, int>(StringComparer.Ordinal);
        double totalLen = 0;

        foreach (RagChunk chunk in chunks)
        {
            List<string> toks = BookRagTokenizer.Tokenize(chunk.Title + "\n" + chunk.Text);
            totalLen += toks.Count;
            var tf = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string t in toks)
            {
                tf[t] = tf.TryGetValue(t, out int c) ? c + 1 : 1;
            }
            foreach (string qt in queryTokens)
            {
                if (tf.ContainsKey(qt))
                    df[qt] = df.TryGetValue(qt, out int d) ? d + 1 : 1;
            }
            docTokens.Add(tf);
        }

        double avgDl = Math.Max(1.0, totalLen / chunks.Count);
        const double k1 = 1.5;
        const double b = 0.75;
        int n = chunks.Count;

        var scored = new List<(int Index, double Score)>();
        for (int i = 0; i < chunks.Count; i++)
        {
            Dictionary<string, int> tf = docTokens[i];
            int dl = tf.Values.Sum();
            double score = 0;
            foreach (string qt in queryTokens)
            {
                if (!tf.TryGetValue(qt, out int freq)) continue;
                int docFreq = df.TryGetValue(qt, out int d) ? d : 0;
                double idf = Math.Log(1.0 + (n - docFreq + 0.5) / (docFreq + 0.5));
                double denom = freq + k1 * (1.0 - b + b * dl / avgDl);
                double termWeight = qt.Length >= 2 ? 1.35 : 0.65;
                score += idf * (freq * (k1 + 1.0) / Math.Max(0.0001, denom)) * termWeight;
            }
            if (score > 0) scored.Add((i, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .Select(x => new RagHit(chunks[x.Index], x.Score, MatchedByVector: false, BuildSnippet(chunks[x.Index].Text)))
            .ToList();
    }

    public static async Task<RagSearchResult> SearchAsync(
        Book book,
        IReadOnlyList<RagChunk> chunks,
        string query,
        int topK,
        RagRetrievalMode mode,
        OllamaClient? client,
        AiSettings? settings,
        string? cacheRootDir = null,
        CancellationToken ct = default)
    {
        List<RagHit> lexical = SearchLexical(chunks, query, Math.Max(topK * 2, 12));
        if (mode == RagRetrievalMode.LexicalOnly || client == null || settings == null ||
            string.IsNullOrWhiteSpace(settings.EmbeddingModel) || chunks.Count == 0 || string.IsNullOrWhiteSpace(query))
        {
            return new RagSearchResult(lexical.Take(topK).ToList(), UsedVector: false, "");
        }

        string embedModel = settings.EmbeddingModel.Trim();
        string? cachePath = string.IsNullOrWhiteSpace(cacheRootDir)
            ? null
            : Path.Combine(cacheRootDir, $"{book.Id:N}.json");

        CachedVectorStore cache = LoadCache(cachePath, embedModel);
        var missing = new List<RagChunk>();
        foreach (RagChunk chunk in chunks)
        {
            if (!cache.Entries.TryGetValue(chunk.ChunkId, out CachedVectorEntry? entry) ||
                entry.Hash != chunk.ContentHash || entry.Vector.Length == 0)
            {
                missing.Add(chunk);
            }
        }

        // Batch embed missing chunks (up to 24 per request)
        const int batchSize = 24;
        for (int i = 0; i < missing.Count; i += batchSize)
        {
            ct.ThrowIfCancellationRequested();
            List<RagChunk> batch = missing.Skip(i).Take(batchSize).ToList();
            AiProfile activeProfile = settings.GetActiveProfile();
            string resolvedApiKey = SecretProtector.ResolveApiKey(activeProfile);
            AiEmbedResult embedRes = await client.EmbedAsync(new AiEmbedRequest(
                activeProfile.Endpoint,
                activeProfile.AllowLanEndpoint,
                embedModel,
                batch.Select(c => $"{c.Title}\n{c.Text}").ToList(),
                Provider: activeProfile.Provider,
                ApiKey: resolvedApiKey), ct).ConfigureAwait(false);

            if (!embedRes.Success || embedRes.Embeddings.Count != batch.Count)
            {
                return new RagSearchResult(
                    lexical.Take(topK).ToList(),
                    UsedVector: false,
                    embedRes.Success ? "embedding count mismatch" : embedRes.ErrorMessage);
            }

            for (int j = 0; j < batch.Count; j++)
            {
                cache.Entries[batch[j].ChunkId] = new CachedVectorEntry
                {
                    Hash = batch[j].ContentHash,
                    Vector = embedRes.Embeddings[j]
                };
            }
        }

        if (missing.Count > 0 && cachePath != null)
        {
            SaveCache(cachePath, cache);
        }

        AiProfile queryProfile = settings.GetActiveProfile();
        string queryApiKey = SecretProtector.ResolveApiKey(queryProfile);
        AiEmbedResult queryEmbed = await client.EmbedAsync(new AiEmbedRequest(
            queryProfile.Endpoint,
            queryProfile.AllowLanEndpoint,
            embedModel,
            new[] { query.Trim() },
            Provider: queryProfile.Provider,
            ApiKey: queryApiKey), ct).ConfigureAwait(false);

        if (!queryEmbed.Success || queryEmbed.Embeddings.Count == 0)
        {
            return new RagSearchResult(
                lexical.Take(topK).ToList(),
                UsedVector: false,
                queryEmbed.Success ? "empty query vector" : queryEmbed.ErrorMessage);
        }

        float[] qVec = queryEmbed.Embeddings[0];
        var vecRanked = new List<(int Index, double Sim)>();
        for (int i = 0; i < chunks.Count; i++)
        {
            if (cache.Entries.TryGetValue(chunks[i].ChunkId, out CachedVectorEntry? entry) &&
                entry.Vector.Length == qVec.Length && qVec.Length > 0)
            {
                double sim = CosineSimilarity(qVec, entry.Vector);
                if (sim > 0.05) vecRanked.Add((i, sim));
            }
        }
        vecRanked.Sort((a, b) => b.Sim.CompareTo(a.Sim));

        // Reciprocal Rank Fusion (RRF)
        const double rrfK = 60.0;
        var rrfScores = new Dictionary<string, (RagChunk Chunk, double Score, bool Vec)>(StringComparer.Ordinal);

        for (int rank = 0; rank < lexical.Count; rank++)
        {
            RagChunk c = lexical[rank].Chunk;
            double add = 1.0 / (rrfK + rank + 1);
            rrfScores[c.ChunkId] = (c, add, false);
        }

        int vecTake = Math.Min(vecRanked.Count, Math.Max(topK * 2, 12));
        for (int rank = 0; rank < vecTake; rank++)
        {
            RagChunk c = chunks[vecRanked[rank].Index];
            double add = 1.0 / (rrfK + rank + 1);
            if (rrfScores.TryGetValue(c.ChunkId, out var existing))
                rrfScores[c.ChunkId] = (c, existing.Score + add, true);
            else
                rrfScores[c.ChunkId] = (c, add, true);
        }

        List<RagHit> fused = rrfScores.Values
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .Select(x => new RagHit(x.Chunk, x.Score, x.Vec, BuildSnippet(x.Chunk.Text)))
            .ToList();

        return new RagSearchResult(fused, UsedVector: true, "");
    }

    public static double CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        double dot = 0, normA = 0, normB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }
        double denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        return denom > 1e-9 ? dot / denom : 0;
    }

    private static string BuildSnippet(string text)
    {
        string compact = (text ?? "").Replace("\r", "").Replace("\n", " ").Trim();
        return compact.Length > 150 ? compact[..150] + "…" : compact;
    }

    private static CachedVectorStore LoadCache(string? path, string model)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new CachedVectorStore { Model = model };
        try
        {
            var store = JsonSerializer.Deserialize<CachedVectorStore>(File.ReadAllText(path));
            if (store != null && string.Equals(store.Model, model, StringComparison.OrdinalIgnoreCase))
                return store;
        }
        catch
        {
        }
        return new CachedVectorStore { Model = model };
    }

    private static void SaveCache(string path, CachedVectorStore store)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(store));
        }
        catch
        {
        }
    }
}

/// <summary>
/// Streams grounded answers from local Ollama using retrieved single-book RAG evidence.
/// </summary>
public static class AiAskBookService
{
    private static readonly Regex CitationBracketRegex = new(@"\[(\d+)\]", RegexOptions.Compiled);

    public static int TopKForTier(AiHardwareTier tier) => tier switch
    {
        AiHardwareTier.Light => 4,
        AiHardwareTier.Enhanced => 10,
        _ => 6
    };

    /// <summary>
    /// Host-side post-stream verification of [1]..[K] citation numbers so real-time streaming is never blocked.
    /// </summary>
    public static RagCitationVerification VerifyCitations(string? answer, int hitCount)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return new RagCitationVerification(Array.Empty<int>(), Array.Empty<int>(), false);

        var valid = new SortedSet<int>();
        var outOfRange = new SortedSet<int>();
        foreach (Match match in CitationBracketRegex.Matches(answer))
        {
            if (!int.TryParse(match.Groups[1].Value, out int n)) continue;
            if (n >= 1 && n <= hitCount)
                valid.Add(n);
            else
                outOfRange.Add(n);
        }

        return new RagCitationVerification(
            valid.ToList(),
            outOfRange.ToList(),
            outOfRange.Count > 0);
    }

    public static List<AiChatMessage> BuildAskMessages(Book book, string question, IReadOnlyList<RagHit> hits)
    {
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.AskBookRag);
        var sys = new StringBuilder();
        sys.Append(skill.SystemPrompt).Append("\n\n");
        sys.Append("【当前作品】《").Append(book.Title).Append("》\n");

        if (hits.Count == 0)
        {
            sys.Append("【检索证据】无匹配片段。");
        }
        else
        {
            sys.Append("【检索证据】\n");
            for (int i = 0; i < hits.Count; i++)
            {
                RagChunk c = hits[i].Chunk;
                string kindLabel = c.SourceKind switch
                {
                    RagSourceKind.Chapter => "章节",
                    RagSourceKind.Character => "角色",
                    RagSourceKind.Codex => "设定集",
                    RagSourceKind.MapMarker => "地图",
                    _ => "资料"
                };
                sys.Append('[').Append(i + 1).Append("] (").Append(kindLabel).Append(") ").Append(c.Title);
                if (!string.IsNullOrWhiteSpace(c.SubTitle)) sys.Append(" · ").Append(c.SubTitle);
                sys.Append('\n').Append(c.Text.Trim()).Append("\n\n");
            }
        }

        return new List<AiChatMessage>
        {
            new("system", sys.ToString().Trim()),
            new("user", question.Trim())
        };
    }

    public static async Task<AiAskBookResult> AskAsync(
        Book book,
        string question,
        RagRetrievalMode mode,
        OllamaClient client,
        AiSettings settings,
        string? ragCacheDir,
        Action<string>? onDelta,
        CancellationToken ct = default)
    {
        List<RagChunk> chunks = BookRagChunker.BuildChunks(book);
        int topK = TopKForTier(settings.Tier);
        RagSearchResult searchRes = await BookRagRetriever.SearchAsync(
            book, chunks, question, topK, mode, client, settings, ragCacheDir, ct).ConfigureAwait(false);

        AiTierPreset preset = AiSettingsRules.GetPreset(settings.Tier);
        AiSkillDefinition skill = AiSkillRegistry.GetSkill(AiSkillIds.AskBookRag);
        var chatReq = new AiChatRequest { Messages = BuildAskMessages(book, question, searchRes.Hits) };
        chatReq.ApplySettings(settings);
        chatReq.Temperature = AiSkillRegistry.ResolveTemperature(skill, settings.Temperature);

        AiChatResult chatRes = await client.StreamChatAsync(chatReq, onDelta, ct).ConfigureAwait(false);
        RagCitationVerification? citationCheck = chatRes.Success
            ? VerifyCitations(chatRes.Content, searchRes.Hits.Count)
            : null;
        return new AiAskBookResult(
            chatRes.Success,
            chatRes.Content,
            searchRes.Hits,
            searchRes.UsedVector,
            searchRes.FallbackReason,
            chatRes.ErrorKind,
            chatRes.ErrorMessage,
            citationCheck);
    }
}
