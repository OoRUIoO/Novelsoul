using System.Net;
using System.Net.Http;
using System.Text;
using Novelsoul;

namespace NovelsoulChecks;

internal static class Task22CoreChecks
{
    private sealed class MockHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(handler(request, cancellationToken));
        }
    }

    public static void Run(string root, Action<bool, string> check)
    {
        // 1. OllamaClient.EmbedAsync (success, 404, cancellation)
        using (var okClient = new OllamaClient(new MockHandler((req, _) =>
        {
            string url = req.RequestUri?.AbsolutePath ?? "";
            if (url == "/api/embed")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"model":"nomic-embed-text","embeddings":[[1.0,0.0],[0.0,1.0]]}""", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        })))
        {
            AiEmbedResult res = okClient.EmbedAsync(new AiEmbedRequest(
                AiSettings.DefaultEndpoint, false, "nomic-embed-text", new[] { "hello", "world" })).GetAwaiter().GetResult();
            check(res.Success && res.Embeddings.Count == 2 && Math.Abs(res.Embeddings[0][0] - 1.0f) < 0.001f,
                "Task22: OllamaClient.EmbedAsync parses batch embeddings");
        }

        using (var errClient = new OllamaClient(new MockHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""{"error":"model 'missing' not found"}""", Encoding.UTF8, "application/json")
            })))
        {
            AiEmbedResult res = errClient.EmbedAsync(new AiEmbedRequest(
                AiSettings.DefaultEndpoint, false, "missing", new[] { "hi" })).GetAwaiter().GetResult();
            check(!res.Success && res.ErrorKind == AiErrorKind.ModelNotFound,
                "Task22: OllamaClient.EmbedAsync classifies 404 as ModelNotFound");
        }

        using (var cancelClient = new OllamaClient(new MockHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return new HttpResponseMessage(HttpStatusCode.OK);
        })))
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            bool canceled = false;
            try
            {
                cancelClient.EmbedAsync(new AiEmbedRequest(
                    AiSettings.DefaultEndpoint, false, "nomic-embed-text", new[] { "hi" }), cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            check(canceled, "Task22: OllamaClient.EmbedAsync honors CancellationToken");
        }

        // 2. AiMapPlanner.TryParsePlanJson (with <think> and code fence) + ProceduralMapGenerator
        string rawPlan = """
            <think>planning continent...</think>
            ```json
            {
              "world_style": "continent",
              "summary": "东临沧海的大陆",
              "regions": [
                {"name": "东海", "terrain": "water", "x": 0.9, "y": 0.5, "radius": 0.22},
                {"name": "青云山", "terrain": "rock", "x": 0.3, "y": 0.3, "radius": 0.16}
              ],
              "rivers": [
                {"name": "长川", "points": [{"x": 0.3, "y": 0.3}, {"x": 0.85, "y": 0.5}]}
              ],
              "roads": [
                {"name": "官道", "points": [{"x": 0.3, "y": 0.3}, {"x": 0.55, "y": 0.55}]}
              ],
              "markers": [
                {"name": "青云宗", "kind": "Sect", "x": 0.9, "y": 0.5, "notes": "山门"},
                {"name": "东海港", "kind": "Port", "x": 0.9, "y": 0.5, "notes": "商港"}
              ]
            }
            ```
            """;
        var planReq = new AiMapPlanRequest("测试地图", AiMapStyle.Continent, 32, 101);
        bool parsedOk = AiMapPlanner.TryParsePlanJson(rawPlan, planReq, out AiMapPlan plan, out string? parseErr);
        check(parsedOk && parseErr == null && plan.Regions.Count == 2 && plan.Markers.Count == 2,
            "Task22: AiMapPlanner.TryParsePlanJson strips think/fences and parses regions & markers");

        var geoBook = new Book { Title = "地理测试" };
        Memo codexPlace = MemoModel.New(geoBook, "青云宗", "位于青云山巅的古宗门");
        NovelMap mapA1 = ProceduralMapGenerator.Generate(plan, seedOverride: 101, sizeOverride: 32, linkBook: geoBook);
        NovelMap mapA2 = ProceduralMapGenerator.Generate(plan, seedOverride: 101, sizeOverride: 32, linkBook: geoBook);
        NovelMap mapB = ProceduralMapGenerator.Generate(plan, seedOverride: 202, sizeOverride: 32, linkBook: geoBook);
        string?[] keysA1 = mapA1.Terrain!.Cells.Select(id => id is { } g ? mapA1.Terrain.Find(g)?.AssetKey : null).ToArray();
        string?[] keysA2 = mapA2.Terrain!.Cells.Select(id => id is { } g ? mapA2.Terrain.Find(g)?.AssetKey : null).ToArray();
        string?[] keysB = mapB.Terrain!.Cells.Select(id => id is { } g ? mapB.Terrain.Find(g)?.AssetKey : null).ToArray();
        check(TerrainRules.Problem(mapA1.Terrain) == null &&
              keysA1.SequenceEqual(keysA2) &&
              !keysA1.SequenceEqual(keysB),
            "Task22: ProceduralMapGenerator is deterministic per seed and passes TerrainRules");

        Guid waterDefId = mapA1.Terrain!.Definitions.First(d => d.AssetKey == AiTerrainKeys.Water).Id;
        MapMarker sectMarker = mapA1.Markers.First(m => m.Name == "青云宗");
        int sx = Math.Clamp((int)Math.Round(sectMarker.X * 31), 0, 31);
        int sy = Math.Clamp((int)Math.Round(sectMarker.Y * 31), 0, 31);
        check(mapA1.Terrain.CellAt(sx, sy) != waterDefId && sectMarker.MemoId == codexPlace.Id,
            "Task22: ProceduralMapGenerator snaps non-port markers to land and links matching codex MemoId");

        // 3. BookRagChunker + BookRagRetriever (BM25, Hybrid RRF, Fallback, Cross-book Isolation)
        var bookA = new Book { Title = "甲书" };
        var chA = new Entry
        {
            Kind = "章节",
            Title = "第一回 隆中对策",
            Text = "诸葛亮隐居襄阳隆中卧龙岗，刘备三顾茅庐相请，共论天下三分之策。"
        };
        bookA.Entries.Add(chA);
        var bookB = new Book { Title = "乙书" };
        bookB.Entries.Add(new Entry
        {
            Kind = "章节",
            Title = "第一章 机甲出击",
            Text = "星际舰队在天鹅座轨道集结。"
        });

        List<RagChunk> chunksA = BookRagChunker.BuildChunks(bookA);
        List<RagHit> lexHits = BookRagRetriever.SearchLexical(chunksA, "卧龙岗 三顾茅庐", 4);
        check(lexHits.Count >= 1 && lexHits[0].Chunk.TargetId == chA.Id && lexHits[0].Chunk.BookId == bookA.Id,
            "Task22: BookRagRetriever BM25 finds CJK chapter chunk with exact BookId");
        check(lexHits.All(h => h.Chunk.BookId == bookA.Id) &&
              BookRagRetriever.SearchLexical(chunksA, "星际舰队 天鹅座", 4).Count == 0,
            "Task22: BookRagRetriever enforces strict cross-book isolation");

        string ragCacheDir = Path.Combine(root, "rag-cache");
        int embedCalls = 0;
        using (var ragClient = new OllamaClient(new MockHandler((req, _) =>
        {
            embedCalls++;
            string body = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult() ?? "";
            // Return 1 vector per input item
            int count = body.Contains("卧龙岗", StringComparison.Ordinal) && body.Contains("诸葛亮", StringComparison.Ordinal)
                ? chunksA.Count
                : 1;
            var vecs = Enumerable.Range(0, count).Select(_ => "[0.8, 0.2]");
            string json = "{\"model\":\"nomic-embed-text\",\"embeddings\":[" + string.Join(",", vecs) + "]}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        })))
        {
            var settings = new AiSettings { EmbeddingModel = "nomic-embed-text" };
            RagSearchResult hyb1 = BookRagRetriever.SearchAsync(
                bookA, chunksA, "卧龙岗", 4, RagRetrievalMode.AutoHybrid, ragClient, settings, ragCacheDir).GetAwaiter().GetResult();
            int callsAfterFirst = embedCalls;
            RagSearchResult hyb2 = BookRagRetriever.SearchAsync(
                bookA, chunksA, "卧龙岗", 4, RagRetrievalMode.AutoHybrid, ragClient, settings, ragCacheDir).GetAwaiter().GetResult();
            check(hyb1.UsedVector && hyb1.Hits.Count >= 1 && embedCalls == callsAfterFirst + 1,
                "Task22: BookRagRetriever hybrid RRF caches chunk vectors and only embeds query on second run");
        }

        using (var downClient = new OllamaClient(new MockHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("down") })))
        {
            var settings = new AiSettings { EmbeddingModel = "nomic-embed-text" };
            RagSearchResult fb = BookRagRetriever.SearchAsync(
                bookA, chunksA, "卧龙岗", 4, RagRetrievalMode.AutoHybrid, downClient, settings, ragCacheDir).GetAwaiter().GetResult();
            check(!fb.UsedVector && fb.Hits.Count >= 1 && !string.IsNullOrWhiteSpace(fb.FallbackReason),
                "Task22: BookRagRetriever falls back cleanly to BM25 when embedding endpoint fails");
        }

        // 4. AiConsistencyChecker
        string beforeText = chA.Text;
        string mockIssuesJson = """
            {
              "issues": [
                {
                  "category": "character_trait",
                  "severity": "high",
                  "title": "出场地点矛盾",
                  "explanation": "前文设定其身处许昌，此处却在卧龙岗。",
                  "chapter_quote": "诸葛亮隐居襄阳隆中卧龙岗",
                  "conflicting_fact": "角色卡：常驻许昌",
                  "suggestion": "核对时间线"
                }
              ]
            }
            """;
        bool consParsed = AiConsistencyChecker.TryParseIssuesJson(mockIssuesJson, chA, out List<AiConsistencyIssue> issues);
        check(consParsed && issues.Count == 1 &&
              issues[0].StartOffset == 0 &&
              issues[0].Length == "诸葛亮隐居襄阳隆中卧龙岗".Length &&
              chA.Text == beforeText,
            "Task22: AiConsistencyChecker parses structured issues, locates exact offset, and never mutates manuscript");

        // 5. Three-language localization completeness for Task 22
        Localization.ClearMissingKeys();
        string[] keysToCheck =
        {
            "Ai22.Panel.MapPlan", "Ai22.Panel.AskBook", "Ai22.Panel.Consistency",
            "Ai22.Map.Title", "Ai22.Rag.Title", "Ai22.Cons.Title", "Memo.SplitterAutomation"
        };
        bool locOk = true;
        foreach (string lang in Localization.Languages)
        {
            Localization.Set(lang);
            foreach (string k in keysToCheck)
            {
                string v = Localization.T(k);
                if (string.IsNullOrWhiteSpace(v) || v == k) locOk = false;
            }
        }
        Localization.Set(Localization.DefaultLanguage);
        check(locOk && Localization.MissingKeys.Count == 0,
            "Task22: all three-language UI strings exist with zero missing keys");
    }
}
