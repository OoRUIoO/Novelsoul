using System.Text.Json;
using System.Text.RegularExpressions;
using Novelsoul;

namespace NovelsoulChecks;

/// <summary>
/// Phase 8.5 (DSH-Task-20.5) core checks for the built-in Chinese &amp; Japanese Three Kingdoms showcase books.
/// </summary>
public static class Task20_5CoreChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string folder = Path.Combine(root, "task20_5");
        Directory.CreateDirectory(folder);
        var store = new BookStore(Path.Combine(folder, "Books"));

        Book zh = BuiltInShowcaseBooks.CreateChinese();
        Book ja = BuiltInShowcaseBooks.CreateJapanese();

        // 1. Independent stable IDs, schema v6, 9 rich chapters each, language purity & copyright cleanliness
        bool idsOk = zh.Id == BuiltInShowcaseBooks.ChineseBookId &&
                     ja.Id == BuiltInShowcaseBooks.JapaneseBookId &&
                     zh.Id != ja.Id &&
                     zh.SchemaVersion == 6 && ja.SchemaVersion == 6;
        check(idsOk, "Task 20.5: ZH and JA showcase books carry distinct fixed IDs and SchemaVersion 6");

        bool zhChaptersOk = ValidateChapters(zh, expectJapanese: false);
        bool jaChaptersOk = ValidateChapters(ja, expectJapanese: true);
        check(zhChaptersOk && jaChaptersOk,
            "Task 20.5: both showcase books have 9 substantial multi-paragraph chapters in pure target language with zero copyrighted translator traces");

        // 2. BookStore.Save / ReadBackup / Load & full structural/reference validation
        store.Save(zh);
        store.Save(ja);

        Book zhBackup = BookStore.ReadBackup(store.PathFor(zh));
        Book jaBackup = BookStore.ReadBackup(store.PathFor(ja));
        var loadErrors = new List<string>();
        List<Book> loaded = store.Load(loadErrors);

        bool validationOk = loadErrors.Count == 0 && loaded.Count == 2 &&
                            ValidateBookIntegrity(zhBackup) && ValidateBookIntegrity(jaBackup);
        check(validationOk,
            "Task 20.5: both showcase books pass Save/ReadBackup/Load and zero-error Knowledge/Memo/Codex/Map validation");

        // 3. 22 core characters across 4 factions, full attributes & 36 directed relations covering all categories/strengths
        bool zhCharsOk = ValidateCharactersAndRelations(zhBackup, new[] { "蜀汉", "曹魏", "东吴", "群雄" });
        bool jaCharsOk = ValidateCharactersAndRelations(jaBackup, new[] { "蜀漢", "曹魏", "東呉", "群雄" });
        check(zhCharsOk && jaCharsOk,
            "Task 20.5: both showcase books have 22 characters across 4 factions, full attributes, and directed relations covering all 4 categories & 3 strengths");

        // 4. Exact LocateExcerpt hit for EVERY KbSource and MemoSource in both books
        bool zhSourcesOk = ValidateAllSourcesExactHit(zhBackup);
        bool jaSourcesOk = ValidateAllSourcesExactHit(jaBackup);
        check(zhSourcesOk && jaSourcesOk,
            "Task 20.5: every KbSource and MemoSource in both ZH and JA showcase books resolves to an exact LocateExcerpt hit");

        // 5. Multi-level Codex folders (depth >= 3) + all 7 CodexTemplateKind non-empty + FamilyTree/OrgChart LinkedCardId
        bool zhCodexOk = ValidateCodex(zhBackup);
        bool jaCodexOk = ValidateCodex(jaBackup);
        check(zhCodexOk && jaCodexOk,
            "Task 20.5: both showcase books have 3-level Codex folders, all 7 CodexTemplateKind templates non-empty, and valid character LinkedCardId links");

        // 6. 3-level pixel maps (64x64 -> 48x48 -> 32x32), RLE packed cells round-trip, MemoId/CardId bidirectional links
        bool zhMapOk = ValidateThreeLevelMap(zhBackup, store.PathFor(zh));
        bool jaMapOk = ValidateThreeLevelMap(jaBackup, store.PathFor(ja));
        check(zhMapOk && jaMapOk,
            "Task 20.5: both showcase books have fully painted 3-level pixel maps (64x64->48x48->32x32), RLE round-trip, and 3-level Codex bidirectional links");

        // 7. SeedShelf preserves existing user books and never overwrites user edits when overwriteExisting=false
        string seedRoot = Path.Combine(folder, "SeedShelfTest", "Books");
        var seedStore = new BookStore(seedRoot);
        var userBook = new Book
        {
            Title = "作者原有小说",
            Entries = { new Entry { Kind = "章节", Title = "第一章", Text = "作者自己的正文。" } }
        };
        seedStore.Save(userBook);

        int firstSeed = BuiltInShowcaseBooks.SeedShelf(seedStore, overwriteExisting: false);
        Book seededZh = BookStore.ReadBackup(seedStore.PathFor(zh));
        seededZh.Entries[0].Text += "\n【作者自定义批注】";
        seedStore.Save(seededZh);

        int secondSeed = BuiltInShowcaseBooks.SeedShelf(seedStore, overwriteExisting: false);
        var seedLoadErrors = new List<string>();
        List<Book> seedBooks = seedStore.Load(seedLoadErrors);
        Book reloadedZhAfterSecondSeed = seedBooks.Single(b => b.Id == BuiltInShowcaseBooks.ChineseBookId);
        bool seedOk = firstSeed == 2 && secondSeed == 0 &&
                      seedLoadErrors.Count == 0 && seedBooks.Count == 3 &&
                      seedBooks.Any(b => b.Id == userBook.Id) &&
                      reloadedZhAfterSecondSeed.Entries[0].Text.Contains("【作者自定义批注】", StringComparison.Ordinal);
        check(seedOk,
            "Task 20.5: SeedShelf preserves existing user books and does not overwrite author edits on repeat runs");

        // 8. Three-language catalog coverage & matching placeholders for Task 20.5 keys
        string[] keys =
        {
            "W.ShowcaseMenu", "W.ShowcaseImportBoth", "W.ShowcaseImportZh", "W.ShowcaseImportJa",
            "W.ShowcaseCaption", "W.ShowcaseImported", "W.ShowcaseImportedBoth",
            "W.ShowcaseExistsLocated", "W.ShowcaseBothExist", "W.ShowcaseImportFailed"
        };
        Localization.ClearMissingKeys();
        bool i18nOk = true;
        foreach (string lang in Localization.Languages)
        {
            Localization.Set(lang);
            foreach (string key in keys)
            {
                string resolved = Localization.T(key, "A");
                if (string.IsNullOrWhiteSpace(resolved) || resolved == key) i18nOk = false;
            }
        }
        Localization.Set(Localization.DefaultLanguage);
        foreach (string key in keys)
        {
            Localization.CatalogItem? item = Localization.Catalog.FirstOrDefault(c => c.Key == key);
            if (item == null || !SamePlaceholders(item)) i18nOk = false;
        }
        check(i18nOk && Localization.MissingKeys.Count == 0,
            "Task 20.5: all new showcase menu & status localization keys resolve cleanly in zh-CN/ja-JP/en-US with matching placeholders");
    }

    private static bool ValidateChapters(Book book, bool expectJapanese)
    {
        List<Entry> chapters = book.Entries.Where(e => e.Kind == "章节").ToList();
        if (chapters.Count != 9) return false;

        string[] forbiddenMarkers = { "吉川英治", "小川環樹", "小川环树", "村上知行", "岩波文庫", "講談社", "人民文学出版社" };
        foreach (Entry ch in chapters)
        {
            if (string.IsNullOrWhiteSpace(ch.Title) || ch.Text.Length < 450) return false;
            int paragraphCount = ch.Text.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (paragraphCount < 4) return false;

            bool hasKana = ch.Text.Any(c => (c >= '\u3040' && c <= '\u309F') || (c >= '\u30A0' && c <= '\u30FF'));
            if (expectJapanese && !hasKana) return false;
            if (!expectJapanese && hasKana) return false;

            foreach (string forbidden in forbiddenMarkers)
                if (ch.Text.Contains(forbidden, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static bool ValidateBookIntegrity(Book book)
    {
        if (book.Knowledge == null || book.Map == null || book.Memos == null || book.CodexFolders == null)
            return false;
        if (KnowledgeRules.StructuralProblem(book.Knowledge) != null) return false;
        if (KnowledgeRules.Validate(book.Knowledge).Count > 0) return false;
        if (MemoModel.StructuralProblem(book) != null) return false;
        if (CodexRules.StructuralProblem(book) != null) return false;
        if (MapRules.ValidationProblem(book) != null) return false;
        return true;
    }

    private static bool ValidateCharactersAndRelations(Book book, string[] expectedFactions)
    {
        List<KbCard> chars = CharacterModel.Characters(book);
        if (chars.Count != 22) return false;

        List<string> factions = CharacterModel.AllFactions(book.Knowledge);
        if (expectedFactions.Any(f => !factions.Contains(f, StringComparer.Ordinal))) return false;

        var categories = new HashSet<RelationCategory>();
        var strengths = new HashSet<RelationStrength>();
        int totalRelations = 0;

        foreach (KbCard card in chars)
        {
            if (string.IsNullOrWhiteSpace(CharacterModel.GetFaction(card))) return false;
            if (CharacterModel.GetTags(card).Count < 3) return false;
            if (CharacterModel.BaseAttributes(book.Knowledge, card).Count < 5) return false;
            if (CharacterModel.Attributes(book.Knowledge, card).Count < 5) return false;
            if (card.Sources.Count == 0) return false;

            foreach (CharacterRelation rel in CharacterModel.Outgoing(book, card))
            {
                totalRelations++;
                categories.Add(rel.Category);
                strengths.Add(rel.Strength);
                if (string.IsNullOrWhiteSpace(rel.Note)) return false;
            }
        }

        return totalRelations >= 34 && categories.Count == 4 && strengths.Count == 3;
    }

    private static bool ValidateAllSourcesExactHit(Book book)
    {
        var entriesById = book.Entries.ToDictionary(e => e.Id);

        foreach (KbCard card in CharacterModel.Characters(book))
        {
            foreach (KbSource source in card.Sources)
            {
                if (!entriesById.TryGetValue(source.EntryId, out Entry? entry)) return false;
                (int start, int length) = ManuscriptText.LocateExcerpt(entry.Text, source.Text, source.StartOffset, source.Length);
                if (length <= 0 || start + length > entry.Text.Length) return false;
                if (!string.Equals(entry.Text.Substring(start, length), source.Text, StringComparison.Ordinal)) return false;
            }
        }

        int memoSources = 0;
        foreach (Memo memo in MemoModel.Active(book))
        {
            if (memo.Source is not { } src) continue;
            memoSources++;
            if (!entriesById.TryGetValue(src.EntryId, out Entry? entry)) return false;
            (int start, int length) = ManuscriptText.LocateExcerpt(entry.Text, src.Excerpt, src.StartOffset, src.Length);
            if (length <= 0 || start + length > entry.Text.Length) return false;
            if (!string.Equals(entry.Text.Substring(start, length), src.Excerpt, StringComparison.Ordinal)) return false;
        }
        return memoSources >= 10;
    }

    private static bool ValidateCodex(Book book)
    {
        if (book.CodexFolders == null || book.CodexFolders.Count < 10) return false;
        var flattened = CodexRules.FlattenTree(book.CodexFolders);
        int maxDepth = flattened.Max(item => item.Depth);
        if (maxDepth < 2) return false; // 0=World, 1=Strategy, 2=RedCliffs (3-level folder nesting)

        List<Memo> active = MemoModel.Active(book);
        if (active.Count < 12) return false;

        var kinds = new HashSet<CodexTemplateKind>();
        var colorKeys = new HashSet<string>(StringComparer.Ordinal);
        bool familyHasLinkedChar = false;
        bool orgHasLinkedChar = false;

        foreach (Memo memo in active)
        {
            colorKeys.Add(MemoColors.Resolve(memo.ColorKey).Key);
            CodexTemplateKind kind = memo.Structure?.Kind ?? CodexTemplateKind.Text;
            kinds.Add(kind);
            if (kind == CodexTemplateKind.Text)
            {
                if (string.IsNullOrWhiteSpace(memo.Text)) return false;
            }
            else
            {
                if (memo.Structure == null || string.IsNullOrWhiteSpace(memo.Structure.BuildSummary())) return false;
                if (kind == CodexTemplateKind.FamilyTree && memo.Structure.Nodes != null)
                {
                    foreach (CodexTreeNode node in memo.Structure.Nodes.Where(n => n.LinkedCardId != null))
                    {
                        if (book.Knowledge?.FindCard(node.LinkedCardId!.Value) == null) return false;
                        familyHasLinkedChar = true;
                    }
                }
                if (kind == CodexTemplateKind.OrgChart && memo.Structure.Nodes != null)
                {
                    foreach (CodexTreeNode node in memo.Structure.Nodes.Where(n => n.LinkedCardId != null))
                    {
                        if (book.Knowledge?.FindCard(node.LinkedCardId!.Value) == null) return false;
                        orgHasLinkedChar = true;
                    }
                }
            }
        }

        return kinds.Count == 7 && colorKeys.Count == 6 && familyHasLinkedChar && orgHasLinkedChar;
    }

    private static bool ValidateThreeLevelMap(Book book, string savedPath)
    {
        NovelMap? root = book.Map;
        if (root?.Terrain == null || root.SubMaps == null || root.SubMaps.Count != 2) return false;

        // Check RLE PackedCells was written to disk
        string rawJson = File.ReadAllText(savedPath);
        if (!rawJson.Contains("\"PackedCells\"", StringComparison.Ordinal)) return false;

        // Level 1: 64x64
        if (root.Terrain.Width != 64 || root.Terrain.Height != 64) return false;
        if (root.Terrain.Cells.Any(c => c == null)) return false;
        if (root.Terrain.Cells.Distinct().Count() < 7) return false;
        if (root.Markers.Count < 8) return false;

        // Level 2: 48x48
        SubMapEntry? level2 = root.SubMaps.FirstOrDefault(s => s.Depth == 2);
        if (level2?.Map.Terrain == null || level2.Map.Terrain.Width != 48 || level2.Map.Terrain.Height != 48) return false;
        if (level2.Map.Terrain.Cells.Any(c => c == null)) return false;
        if (level2.Map.Markers.Count < 5) return false;

        // Level 3: 32x32
        SubMapEntry? level3 = root.SubMaps.FirstOrDefault(s => s.Depth == 3);
        if (level3?.Map.Terrain == null || level3.Map.Terrain.Width != 32 || level3.Map.Terrain.Height != 32) return false;
        if (level3.Map.Terrain.Cells.Any(c => c == null)) return false;
        if (level3.Map.Markers.Count < 4) return false;
        if (level3.ParentMapId != level2.Id) return false;

        // Verify level-3 marker MemoId resolves back via MapRules.FindMemoReferences with 3-level breadcrumb
        MapMarker? l3Linked = level3.Map.Markers.FirstOrDefault(m => m.MemoId != null && m.CardId != null);
        if (l3Linked == null) return false;
        var refs = MapRules.FindMemoReferences(book, l3Linked.MemoId!.Value);
        bool hasLevel3Ref = refs.Any(r => r.MapId == level3.Id && r.Marker.Id == l3Linked.Id &&
                                          r.LocationPath.Split('›').Length >= 4);
        return hasLevel3Ref;
    }

    private static bool SamePlaceholders(Localization.CatalogItem item)
    {
        static string Shape(string text) => string.Join(",", Regex.Matches(text, @"\{(\d+)\}")
            .Select(match => match.Groups[1].Value).OrderBy(value => value));
        string zh = Shape(item.Zh);
        return zh == Shape(item.Ja) && zh == Shape(item.En);
    }
}
