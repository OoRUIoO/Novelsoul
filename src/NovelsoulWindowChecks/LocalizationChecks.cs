using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Checks for the v11 interface language and the character browser. They use isolated settings
/// files and a copy of the review sample; neither the original sample nor any real book is written.
/// </summary>
internal static partial class Program
{
    private const string SampleId = "6fd9b7ce39ea49faa7a33730da380750";

    private static void RunLanguageChecks(WriterWindow window, BookStore store, Book bookA,
        Entry chapterOne, Entry settingMain, string root)
    {
        var settings = Path.Combine(root, "language", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        L.ResetForTests(settings);
        Invoke(window, "ApplyLanguage", true);
        Settle(window);

        // Resource catalog: same keys, same placeholders, three non-empty translations.
        var catalog = L.Catalog;
        Check(catalog.Count > 300, $"language catalog has a broad key set ({catalog.Count} keys)");
        Check(catalog.Select(item => item.Key).Distinct().Count() == catalog.Count,
            "language catalog keys are unique");
        var badPlaceholders = catalog.Where(item => !SamePlaceholders(item)).Select(item => item.Key).ToList();
        Check(badPlaceholders.Count == 0,
            "all languages keep the same placeholders" +
            (badPlaceholders.Count == 0 ? "" : ": " + string.Join(", ", badPlaceholders.Take(5))));
        Check(catalog.All(item => !string.IsNullOrWhiteSpace(item.Zh) && !string.IsNullOrWhiteSpace(item.Ja) &&
            !string.IsNullOrWhiteSpace(item.En)), "every catalog key has zh/ja/en text");
        Check(L.DisplayName("zh-CN") == "简体中文" && L.DisplayName("ja-JP") == "日本語" &&
            L.DisplayName("en-US") == "English", "languages are named in their own language");
        Check(L.Languages.SequenceEqual(new[] { "zh-CN", "ja-JP", "en-US" }),
            "language order is zh-CN, ja-JP, en-US");

        var languageMenu = Field<MenuItem>(window, "languageMenu");
        var menuItems = languageMenu.Items.OfType<MenuItem>().ToList();
        Check(menuItems.Count == 3 && menuItems.Select(item => (string)item.Header)
                .SequenceEqual(new[] { "简体中文", "日本語", "English" }),
            "the 更多 menu contains a three-language submenu named in each language");

        // Prepare drafts and focus state that must survive live switching.
        var loaded = SelectBook(window, bookA.Id);
        var chapters = Field<ListBox>(window, "chapters");
        chapters.SelectedItem = loaded.Entries.Single(entry => entry.Id == chapterOne.Id);
        Settle(window);
        var editor = Field<TextBox>(window, "editor");
        editor.Text = "语言切换前留下的草稿。";
        editor.Focus();
        editor.CaretIndex = 5;
        editor.SelectionStart = 3;
        editor.SelectionLength = 4;
        var search = Field<TextBox>(window, "chapterSearch");
        search.Text = "第一章";
        Settle(window);
        Invoke(window, "SetUserToolWidth", 372.0);
        Settle(window);
        var marker = new MapMarker { Name = "语言测试标记", X = 0.42, Y = 0.61 };
        Invoke(window, "ShowMapMarker", marker);
        Settle(window);

        string title = editor.Text;
        int caret = editor.CaretIndex, selStart = editor.SelectionStart, selLength = editor.SelectionLength;
        string query = search.Text;
        var railColumn = Field<ColumnDefinition>(window, "toolColumn");
        double rail = railColumn.Width.Value;
        var mapCanvas = Field<Border>(window, "mapCanvas");
        double mapWidth = mapCanvas.ActualWidth, mapHeight = mapCanvas.ActualHeight;
        var mapTitle = Field<TextBlock>(window, "mapInfoTitle");
        string markerTitle = mapTitle.Text;
        // Let the editor's 500 ms autosave debounce settle before taking the baseline hash; the
        // language switch itself must not touch the book, but a pending text edit may legitimately
        // reach disk while the window is being pumped.
        Wait(700);
        Settle(window);
        string hash = Hash(store.PathFor(bookA));

        Invoke(window, "ChangeLanguage", "ja-JP");
        Settle(window);
        Check(window.Title == "書魂 Novelsoul", "window title switches to Japanese");
        Check(Field<Button>(window, "navToggle").Content as string == "ナビを閉じる",
            "navigation toggle text switches to Japanese");
        Check(TabLabel(window, "characterTab") == L.T("W.TabCharacter"),
            "right rail tabs switch to Japanese");
        Check(editor.Text == title && editor.CaretIndex == caret &&
            editor.SelectionStart == selStart && editor.SelectionLength == selLength,
            "switching to Japanese keeps the chapter text, caret and selection");
        Check(search.Text == query, "switching to Japanese keeps the chapter search text");
        Check(Math.Abs(railColumn.Width.Value - rail) <= 0.6, "switching to Japanese keeps the right rail width");
        Check(Math.Abs(mapCanvas.ActualWidth - mapWidth) <= 0.6 && Math.Abs(mapCanvas.ActualHeight - mapHeight) <= 0.6,
            "switching to Japanese keeps the square map size");
        Check(mapTitle.Text == markerTitle, "switching to Japanese keeps the selected map marker");
        Check(Hash(store.PathFor(bookA)) == hash, "switching to Japanese never rewrites the book file");
        Check(L.T("W.StatusLanguage", "日本語") == Field<TextBlock>(window, "status").Text,
            "the status line reports the Japanese switch");
        var jaMenu = Field<MenuItem>(window, "languageMenu").Items.OfType<MenuItem>().ToList();
        Check(jaMenu[1].IsChecked && !jaMenu[0].IsChecked && !jaMenu[2].IsChecked,
            "the Japanese menu entry is checked");

        Invoke(window, "ChangeLanguage", "en-US");
        Settle(window);
        Check(window.Title == "Novelsoul", "window title switches to English");
        Check(Field<Button>(window, "navToggle").Content as string == "Hide navigation",
            "navigation toggle text switches to English");
        Check(TabLabel(window, "characterTab") == L.T("W.TabCharacter"),
            "right rail tabs switch to English");
        Check(editor.Text == title && editor.CaretIndex == caret &&
            editor.SelectionStart == selStart && editor.SelectionLength == selLength,
            "switching to English keeps the chapter text, caret and selection");
        Check(search.Text == query, "switching to English keeps the chapter search text");
        Check(Math.Abs(railColumn.Width.Value - rail) <= 0.6, "switching to English keeps the right rail width");
        Check(Math.Abs(mapCanvas.ActualWidth - mapWidth) <= 0.6 && Math.Abs(mapCanvas.ActualHeight - mapHeight) <= 0.6,
            "switching to English keeps the square map size");
        Check(mapTitle.Text == markerTitle, "switching to English keeps the selected map marker");
        Check(Hash(store.PathFor(bookA)) == hash, "switching to English never rewrites the book file");

        Invoke(window, "ChangeLanguage", "zh-CN");
        Settle(window);
        Check(window.Title == "书魂 Novelsoul" && Field<Button>(window, "navToggle").Content as string == "收起导航" &&
            TabLabel(window, "characterTab") == "角色",
            "switching back restores the Chinese interface");
        Check(editor.Text == title && editor.CaretIndex == caret &&
            editor.SelectionStart == selStart && editor.SelectionLength == selLength,
            "switching back keeps the chapter text, caret and selection");
        Check(Hash(store.PathFor(bookA)) == hash, "the zh → ja → en → zh round trip leaves the book file untouched");

        // A new window (same process, same settings path) starts in the stored language.
        Invoke(window, "ChangeLanguage", "en-US");
        Settle(window);
        var reopened = OpenWindow(store);
        try
        {
            Check(reopened.Title == "Novelsoul" &&
                TabLabel(reopened, "characterTab") == L.T("W.TabCharacter"),
                "a new window reuses the saved English interface language");
        }
        finally
        {
            reopened.Close();
            Pump();
        }
        Invoke(window, "ChangeLanguage", "zh-CN");
        Settle(window);

        // The knowledge and map windows are rebuilt from the same catalog.
        Invoke(window, "OpenKnowledge");
        Settle(window);
        var kbWindow = KnowledgeWindow(window);
        Check(kbWindow is { IsVisible: true }, "the knowledge window opens for language coverage");
        if (kbWindow != null)
        {
            Invoke(window, "ChangeLanguage", "ja-JP");
            Settle(window);
            Check(kbWindow.Title == L.T("K.Title", Field<Book>(window, "currentBook").Title) &&
                Descendants<Button>(kbWindow).Any(button => Equals(button.Content as string, L.T("K.ModeStructure"))),
                "the open knowledge window follows a Japanese switch");
            Invoke(window, "ChangeLanguage", "en-US");
            Settle(window);
            Check(kbWindow.Title == L.T("K.Title", Field<Book>(window, "currentBook").Title) &&
                Descendants<Button>(kbWindow).Any(button => Equals(button.Content as string, L.T("K.ModeStructure"))),
                "the open knowledge window follows an English switch");
            kbWindow.Close();
            Pump();
        }

        Invoke(window, "OpenMapEditor");
        Settle(window);
        var mapWindow = Field<MapEditorWindow?>(window, "mapEditor");
        Check(mapWindow is { IsVisible: true }, "the map editor opens for language coverage");
        if (mapWindow != null)
        {
            Invoke(window, "ChangeLanguage", "ja-JP");
            Settle(window);
            Check(mapWindow.Title == L.T("M.Title", Field<Book>(window, "currentBook").Title),
                "the open map editor follows a Japanese switch");
            Invoke(window, "ChangeLanguage", "en-US");
            Settle(window);
            Check(mapWindow.Title == L.T("M.Title", Field<Book>(window, "currentBook").Title),
                "the open map editor follows an English switch");
            mapWindow.Close();
            Pump();
        }
        Invoke(window, "ChangeLanguage", "zh-CN");
        Settle(window);

        // Data defaults stay Chinese so 章节/设定·… classification is language independent.
        Invoke(window, "ChangeLanguage", "ja-JP");
        Settle(window);
        var oldAsk = Field<Func<string, string, string?>>(window, "ask");
        string? initial = null;
        SetField(window, "ask", new Func<string, string, string?>((_, value) => { initial = value; return null; }));
        Invoke(window, "NewSetting");
        Check(initial == "角色", "a new setting still starts with the Chinese author-data category");
        initial = null;
        Invoke(window, "NewEntry", "章节");
        Check(initial == "新章节", "a new chapter still starts with the Chinese author-data title");
        SetField(window, "ask", oldAsk);
        Invoke(window, "ChangeLanguage", "zh-CN");
        Settle(window);

        // Missing keys fall back to Chinese and are reported to the tests.
        L.ClearMissingKeys();
        Check(L.T("W.Missing.Key.For.Test") == "W.Missing.Key.For.Test" &&
            L.MissingKeys.Contains("key:W.Missing.Key.For.Test"),
            "a missing key falls back visibly and is reported");

        // Corrupt settings never break startup.
        var corrupt = Path.Combine(root, "language", "corrupt.json");
        File.WriteAllText(corrupt, "{ this is not json");
        L.ResetForTests(corrupt);
        L.EnsureLoaded();
        Check(L.Current == "zh-CN" && !string.IsNullOrEmpty(L.LoadWarning),
            "corrupt language settings fall back to Chinese with a warning");

        // A read-only settings file still changes the language but reports the save failure.
        var readOnlyPath = Path.Combine(root, "language", "readonly.json");
        File.WriteAllText(readOnlyPath, "{\"language\":\"ja-JP\"}");
        File.SetAttributes(readOnlyPath, FileAttributes.ReadOnly);
        L.ResetForTests(readOnlyPath);
        L.EnsureLoaded();
        Check(L.Current == "ja-JP", "a valid read-only settings file is still read");
        string? saveError = L.Set("en-US");
        Check(L.Current == "en-US" && !string.IsNullOrEmpty(saveError),
            "a failed language save keeps the chosen language and returns a warning");
        File.SetAttributes(readOnlyPath, FileAttributes.Normal);

        // Restore a clean Chinese state for the remaining checks.
        L.ResetForTests(Path.Combine(root, "language", "settings.json"));
        L.Set("zh-CN");
        Settle(window);
        Check(window.Title == "书魂 Novelsoul", "the interface returns to Chinese for later checks");
    }

    private static bool SamePlaceholders(L.CatalogItem item)
    {
        static string Shape(string text) => string.Join(",", Regex.Matches(text, @"\{(\d+)\}")
            .Select(match => match.Groups[1].Value).OrderBy(value => value));
        string zh = Shape(item.Zh);
        return zh == Shape(item.Ja) && zh == Shape(item.En);
    }

    private static void RunCharacterBrowserChecks(string root)
    {
        string? sample = FindSampleBook();
        if (sample == null)
        {
            Check(false, "the review sample book is available in ../../review/task-07/Books");
            return;
        }
        string before = Hash(sample);
        var directory = Path.Combine(root, "character-browser");
        Directory.CreateDirectory(directory);
        string copy = Path.Combine(directory, SampleId + ".json");
        File.Copy(sample, copy, true);
        var store = new BookStore(directory);
        var other = new Book
        {
            Title = "角色测试·乙",
            Entries = { new Entry { Kind = "章节", Title = "乙章", Text = "乙正文" } }
        };
        store.Save(other);
        var errors = new List<string>();
        var books = store.Load(errors);
        Check(errors.Count == 0 && books.Count == 2, "the sample copy and a second book load cleanly");

        var window = OpenWindow(store);
        try
        {
            var sampleBook = books.Single(book => book.Id == Guid.Parse(SampleId));
            var shelf = Field<ListBox>(window, "shelf");
            shelf.SelectedItem = shelf.Items.OfType<Book>().Single(book => book.Id == sampleBook.Id);
            Settle(window);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "characterTab"));
            Settle(window);

            Check(sampleBook.Entries.Count == 50 && sampleBook.Entries[^1].Title.EndsWith("守墓人之戒") &&
                sampleBook.Entries.All(entry => !entry.Title.Contains("第51章")),
                "the sample has 50 chapters ending with 守墓人之戒 and no chapter 51");
            var kb = sampleBook.Knowledge!;
            Check(kb.Types.Count == 6 && kb.Cards.Count == 16, "the sample has 6 knowledge types and 16 cards");
            var characterType = kb.Types.Single(type => type.Name == "角色");
            var equipmentType = kb.Types.Single(type => type.Name == "装备");
            Check(kb.CardsOf(characterType.Id).Count() == 6 && kb.CardsOf(equipmentType.Id).Count() == 4,
                "the character type has 6 cards and the equipment type has 4");

            var axe = kb.CardsOf(equipmentType.Id).Single(card => card.Title == "微光战斧");
            Check(Number(kb, axe, "攻击下限") == 12 && Number(kb, axe, "攻击上限") == 18 &&
                Number(kb, axe, "力量加成") == 4 && Number(kb, axe, "需要等级") == 6,
                "微光战斧 keeps attack 12–18, strength +4 and required level 6");
            var axeSource = kb.ValueOf(axe, equipmentType.Fields.Single(field => field.Name == "信息适用章节").Id)?.Text ?? "";
            Check(axeSource.Contains("第8章"), "微光战斧 still points at chapter 8");
            var lingXue = kb.CardsOf(characterType.Id).Single(card => card.Title == "凌雪");
            var referenceField = characterType.Fields.Single(field => field.Name == "姐姐");
            var target = kb.ValueOf(lingXue, referenceField.Id)?.References?.FirstOrDefault();
            Check(target != null && kb.FindCard(target.Value)?.Title == "凌月",
                "凌雪's 姐姐 reference still opens 凌月");

            var typeBox = Field<ComboBox>(window, "characterType");
            var cardList = Field<ListBox>(window, "characterCards");
            var empty = Field<TextBlock>(window, "characterEmpty");
            var count = Field<TextBlock>(window, "characterCount");
            var search = Field<TextBox>(window, "characterSearch");
            Check(typeBox.Items.Count == 6, "the character tab offers all six knowledge types");
            typeBox.SelectedItem = typeBox.Items.OfType<KbType>().Single(type => type.Id == characterType.Id);
            Settle(window);
            Check(cardList.Items.Count == 6 && count.Text == L.T("W.CharacterCount", 6),
                "the character type lists its six saved cards");
            Check(cardList.Items.OfType<KbCard>().All(card => card.TypeId == characterType.Id),
                "the card list only contains the selected type");
            search.Text = "凌雪";
            Settle(window);
            Check(cardList.Items.Count == 1 && ((KbCard)cardList.Items[0]!).Title == "凌雪",
                "searching the character browser filters by card title");
            search.Text = "";
            Settle(window);

            cardList.SelectedItem = cardList.Items.OfType<KbCard>().Single(card => card.Title == "凌雪");
            Settle(window);
            RaiseClick(Field<Button>(window, "characterOpen"));
            Settle(window);
            var knowledge = KnowledgeWindow(window);
            Check(knowledge is { IsVisible: true }, "clicking a character card opens the knowledge window");
            if (knowledge != null)
            {
                var selected = KbField<KbCard>(knowledge, "selectedCard");
                Check(selected.Title == "凌雪", "the character browser opens the clicked card by its stable id");
                Check(KbField<TextBlock>(knowledge, "statusText").Text.StartsWith(L.T("K.OpenCardStatus")),
                    "opening from the character browser reports the generic 已打开资料卡 message");

                Check(KbField<TextBox?>(knowledge, "cardNotes") == null,
                    "a character card opens as a read-only wiki page before editing");
                RaiseClick(KbField<Button>(knowledge, "editButton"));
                Settle(window);
                var notes = KbField<TextBox>(knowledge, "cardNotes");
                notes.Text = "语言切换期间的卡片草稿";
                notes.Focus();
                notes.CaretIndex = 3;
                Settle(window);
                Invoke(window, "ChangeLanguage", "ja-JP");
                Settle(window);
                Check(KbField<KbCard>(knowledge, "selectedCard").Id == selected.Id &&
                    notes.Text == "语言切换期间的卡片草稿" && notes.CaretIndex == 3 &&
                    knowledge.Title == L.T("K.Title", sampleBook.Title),
                    "switching to Japanese keeps the open card, unsaved draft, caret, and focus");
                Invoke(window, "ChangeLanguage", "en-US");
                Settle(window);
                Check(KbField<KbCard>(knowledge, "selectedCard").Id == selected.Id &&
                    notes.Text == "语言切换期间的卡片草稿" &&
                    knowledge.Title == L.T("K.Title", sampleBook.Title),
                    "switching to English keeps the open card and its unsaved draft");
                Invoke(window, "ChangeLanguage", "zh-CN");
                Settle(window);
                Check(KbField<KbCard>(knowledge, "selectedCard").Id == selected.Id &&
                    notes.Text == "语言切换期间的卡片草稿", "switching back keeps the open card and its unsaved draft");
                var discard = typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard",
                    BindingFlags.Instance | BindingFlags.NonPublic)!;
                discard.SetValue(knowledge, (Func<bool>)(() => true));
                knowledge.Close();
                Pump();
            }

            Check(cardList.Items.Count == 6, "an unsaved knowledge draft does not change the character list");

            // Per-window, per-book type memory.
            typeBox.SelectedItem = typeBox.Items.OfType<KbType>().Single(type => type.Id == equipmentType.Id);
            Settle(window);
            Check(cardList.Items.Count == 4, "selecting the equipment type lists its four cards");
            shelf.SelectedItem = shelf.Items.OfType<Book>().Single(book => book.Id == other.Id);
            Settle(window);
            shelf.SelectedItem = shelf.Items.OfType<Book>().Single(book => book.Id == sampleBook.Id);
            Settle(window);
            Check((typeBox.SelectedItem as KbType)?.Id == equipmentType.Id,
                "each book remembers its last character type");

            // A deleted type produces the empty state instead of a crash.
            var current = (Book)Field<object>(window, "currentBook");
            current.Knowledge!.Types.RemoveAll(type => type.Id == equipmentType.Id);
            current.Knowledge.Cards.RemoveAll(card => card.TypeId == equipmentType.Id);
            Invoke(window, "RefreshCharacterBrowser");
            Settle(window);
            Check(empty.Visibility == Visibility.Visible &&
                empty.Text == L.T("W.CharacterHintDeletedType"),
                "deleting the remembered type shows the fallback empty state");
            Check(Field<Border>(window, "mapCanvas").ActualWidth > 0 &&
                Math.Abs(Field<Border>(window, "mapCanvas").ActualWidth -
                    Field<Border>(window, "mapCanvas").ActualHeight) <= 1,
                "the map stays a visible square in the character tab");
        }
        finally
        {
            window.Close();
            Pump();
        }

        Check(Hash(sample) == before, "the review sample book is byte-identical after the browser checks");
        Check(Hash(copy) == before, "the copied sample is byte-identical because the browser never saved");
    }

    private static decimal? Number(KnowledgeBase kb, KbCard card, string fieldName)
    {
        var field = kb.FindType(card.TypeId)?.Fields.FirstOrDefault(candidate => candidate.Name == fieldName);
        return field == null ? null : kb.ValueOf(card, field.Id)?.Number;
    }

    private static void RunMinimumLayoutChecks(WriterWindow window)
    {
        SelectBook(window, window.ShelfBooks().First().Id);
        window.Width = 850;
        window.Height = 500;
        Settle(window);
        if (Field<bool>(window, "navCollapsed")) Invoke(window, "ExpandNavigation");
        if (Field<bool>(window, "toolsCollapsed")) Invoke(window, "ExpandTools");
        Settle(window);
        var editor = Field<TextBox>(window, "editor");
        var page = Page(editor);
        foreach ((string code, string name) in new[] { ("zh-CN", "Chinese"), ("ja-JP", "Japanese"), ("en-US", "English") })
        {
            Invoke(window, "ChangeLanguage", code);
            Settle(window);
            Check(page.ActualHeight >= 220,
                $"at 850×500 with both rails open, the {name} writing page keeps at least 220 px height (actual {page.ActualHeight:F1})");
            Check(editor.ActualWidth >= 219,
                $"at 850×500 with both rails open, the {name} editor keeps at least 220 px width within 1 DIP (actual {editor.ActualWidth:F1})");
        }
        Invoke(window, "ChangeLanguage", "zh-CN");
        Settle(window);
        var mapCanvas = Field<Border>(window, "mapCanvas");
        Check(Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) <= 1 &&
            mapCanvas.ActualWidth > 0, "at 850×500 the map is still a visible square");
        var rail = Field<FrameworkElement>(window, "settingsPanel");
        var mapHost = Field<FrameworkElement>(window, "mapHost");
        var root = (FrameworkElement)window.Content;
        var overlap = Rect.Intersect(BoundsIn(rail, root), BoundsIn(mapHost, root));
        Check(overlap.IsEmpty || overlap.Width <= 1 || overlap.Height <= 1,
            "at 850×500 the settings panel and the map do not overlap");
        window.Width = 1150;
        window.Height = 760;
        Settle(window);
    }

    private static void WriteScreenshots(string directory, string root)
    {
        string shotsRoot = Path.Combine(root, "screenshots-data");
        Directory.CreateDirectory(shotsRoot);
        var chapterOne = new Entry
        {
            Kind = "章节", Title = "第一章 雾港",
            Text = "这是为界面截图准备的示例正文，不含试读样例的文字。\n\n海风穿过旧码头，灯塔在雨里亮起。"
        };
        var chapterTwo = new Entry { Kind = "章节", Title = "第二章 灯下", Text = "示例正文第二段。" };
        var placeEntry = new Entry { Kind = "设定·地点", Title = "雾港", Text = "虚构地点。" };
        var terrain = new TerrainLayer();
        var land = new TerrainDefinition { Name = "陆地", Color = "#E7E3CF" };
        var water = new TerrainDefinition { Name = "水域", Color = "#C9DEE6" };
        var mountain = new TerrainDefinition { Name = "山地", Color = "#D9D2C5" };
        var forest = new TerrainDefinition { Name = "森林", Color = "#CFE0CD" };
        var sand = new TerrainDefinition { Name = "沙地", Color = "#F1E4C3" };
        var salt = new TerrainDefinition { Name = "盐碱滩", Color = "#D8D3E8" };
        terrain.Definitions.AddRange(new[] { land, water, mountain, forest, sand, salt });
        void Rect(TerrainDefinition definition, int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    terrain.Cells[terrain.Index(x, y)] = definition.Id;
        }
        void Blob(TerrainDefinition definition, int cx, int cy, int rx, int ry)
        {
            for (int y = cy - ry; y <= cy + ry; y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                    if (x >= 0 && y >= 0 && x < terrain.Width && y < terrain.Height &&
                        Math.Pow(x - cx, 2) / (rx * rx) + Math.Pow(y - cy, 2) / (ry * ry) <= 1)
                        terrain.Cells[terrain.Index(x, y)] = definition.Id;
        }
        Rect(land, 0, 0, 63, 63);
        Rect(water, 0, 38, 63, 63);
        Rect(water, 52, 20, 63, 37);
        Rect(sand, 0, 36, 63, 37);
        Rect(sand, 50, 18, 51, 63);
        Blob(forest, 14, 28, 11, 8);
        Blob(mountain, 30, 7, 15, 6);
        Blob(mountain, 46, 10, 8, 5);
        Blob(salt, 7, 10, 5, 4);
        var sample = new Book
        {
            SchemaVersion = 4,
            Title = "界面示例",
            Entries = { chapterOne, chapterTwo, placeEntry },
            Map = new NovelMap
            {
                Markers = { new MapMarker { Name = "雾港", X = 0.4, Y = 0.55, Notes = "示例标记" } },
                Terrain = terrain
            }
        };
        var role = new KbType { Name = "角色", Description = "虚构角色" };
        var place = new KbType { Name = "地点", Description = "虚构地点" };
        var age = new KbField { Name = "年龄", Kind = KbFieldKind.Number, Unit = "岁", Min = 0, Max = 200, Decimals = 0 };
        var alive = new KbField { Name = "仍在世", Kind = KbFieldKind.Boolean };
        var faction = new KbField { Name = "阵营", Kind = KbFieldKind.SingleLine };
        var temper = new KbField { Name = "性格", Kind = KbFieldKind.Multiline };
        var stance = new KbField
        {
            Name = "立场", Kind = KbFieldKind.Choice,
            Options =
            {
                new KbOption { Label = "守灯" }, new KbOption { Label = "离港" }, new KbOption { Label = "观望" }
            }
        };
        var bond = new KbField { Name = "同伴", Kind = KbFieldKind.Reference, Multiple = true, TargetTypeId = role.Id };
        var partner = new KbField { Name = "搭档", Kind = KbFieldKind.Reference, Multiple = true, TargetTypeId = role.Id };
        var oldName = new KbField { Name = "旧名", Kind = KbFieldKind.Reference, TargetTypeId = role.Id };
        var origin = new KbField { Name = "故乡", Kind = KbFieldKind.Reference, TargetTypeId = place.Id };
        var habit = new KbField { Name = "口头禅", Kind = KbFieldKind.SingleLine };
        role.Fields.AddRange(new[] { age, alive, faction, temper, stance, bond, partner, oldName, origin, habit });
        var climate = new KbField { Name = "气候", Kind = KbFieldKind.SingleLine };
        var guard = new KbField { Name = "守夜人", Kind = KbFieldKind.Reference, Multiple = true, TargetTypeId = role.Id };
        place.Fields.Add(climate);
        place.Fields.Add(guard);
        sample.Knowledge = new KnowledgeBase { Types = { role, place } };
        var keeper = new KbCard
        {
            TypeId = role.Id,
            Title = "雾港灯塔下守着最后一盏灯的守夜人阿澄",
            Notes = "她在灯塔下长大。\n记录每一次潮汐，也记录每一个离港的人。\n\n灯油只够再点三夜。",
            Sources =
            {
                new KbSource { EntryId = chapterOne.Id, Kind = chapterOne.Kind, Title = chapterOne.Title, Text = chapterOne.Text }
            },
            Values =
            {
                new KbValue { FieldId = age.Id, Number = 27 },
                new KbValue { FieldId = alive.Id, Flag = true },
                new KbValue { FieldId = faction.Id, Text = "潮汐会" },
                new KbValue { FieldId = temper.Id, Text = "寡言。\n对陌生船只保持警惕。" },
                new KbValue { FieldId = stance.Id, OptionId = stance.Options[0].Id },
                new KbValue { FieldId = habit.Id, Text = "灯还亮着，就还有路。" }
            }
        };
        var silent = new KbCard
        {
            TypeId = role.Id,
            Title = "岚",
            Notes = "在雾里替人引路，从不收钱。",
            Values =
            {
                new KbValue { FieldId = age.Id, Number = 0 },
                new KbValue { FieldId = alive.Id, Flag = false },
                new KbValue { FieldId = faction.Id, Text = "无" }
            }
        };
        var harbour = new KbCard
        {
            TypeId = place.Id,
            Title = "雾港",
            Notes = "潮声整天不散，旧码头只剩一排系船柱。",
            Values = { new KbValue { FieldId = climate.Id, Text = "湿冷多雾" } },
            Sources =
            {
                new KbSource { EntryId = chapterOne.Id, Kind = chapterOne.Kind, Title = chapterOne.Title, Text = chapterOne.Text }
            }
        };
        var autumn = new KbCard { TypeId = role.Id, Title = "秋" };
        autumn.Values.Add(new KbValue { FieldId = oldName.Id, References = new List<Guid> { autumn.Id } });
        keeper.Values.Add(new KbValue { FieldId = bond.Id, References = new List<Guid> { silent.Id } });
        keeper.Values.Add(new KbValue { FieldId = partner.Id, References = new List<Guid> { silent.Id } });
        silent.Values.Add(new KbValue { FieldId = partner.Id, References = new List<Guid> { keeper.Id } });
        harbour.Values.Add(new KbValue { FieldId = guard.Id, References = new List<Guid> { keeper.Id } });
        keeper.Values.Add(new KbValue { FieldId = origin.Id, References = new List<Guid> { harbour.Id } });
        sample.Knowledge.Cards.AddRange(new[] {
            keeper, silent,
            autumn,
            new KbCard { TypeId = role.Id, Title = "老周" },
            harbour
        });
        var store = new BookStore(shotsRoot);
        store.Save(sample);
        var trashDemo = new Book
        {
            Title = "回收站示例",
            Entries =
            {
                new Entry { Kind = "章节", Title = "第一章 旧信", Text = "示例正文。" },
                new Entry { Kind = "章节", Title = "第二章 空屋", Text = "示例正文。" },
                new Entry { Kind = "章节", Title = "第三章 归途", Text = "示例正文。" }
            }
        };
        store.Save(trashDemo);
        store.Delete(trashDemo);
        Directory.CreateDirectory(directory);
        L.ResetForTests(Path.Combine(root, "screenshots-settings.json"));
        var window = OpenWindow(store);
        try
        {
            var book = window.ShelfBooks().First();
            SelectBook(window, book.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "characterTab"));
            var typeBox = Field<ComboBox>(window, "characterType");
            var character = typeBox.Items.OfType<KbType>().FirstOrDefault(type => type.Name == "角色");
            if (character != null) typeBox.SelectedItem = character;
            window.Width = 1100;
            window.Height = 720;
            Settle(window);
            foreach (string language in L.Languages)
            {
                L.Set(language);
                Settle(window);
                Capture(window, Path.Combine(directory, "writer-" + language + ".png"));
                RaiseClick(Field<Button>(window, "settingsTab"));
                Settle(window);
                Capture(window, Path.Combine(directory, "settings-" + language + ".png"));
                Invoke(window, "OpenKnowledge");
                Settle(window);
                var kb = KnowledgeWindow(window)!;
                kb.Width = 1180;
                kb.Height = 760;
                Settle(kb);
                Capture(kb, Path.Combine(directory, "wiki-overview-" + language + ".png"));
                RaiseClick(KbField<Button>(kb, "viewGraphButton"));
                Settle(kb);
                Capture(kb, Path.Combine(directory, "graph-all-" + language + ".png"));
                KbSelectGraphNode(kb, (Guid?)keeper.Id, true);
                Settle(kb);
                Capture(kb, Path.Combine(directory, "graph-selected-" + language + ".png"));
                KbInvoke(kb, "ZoomGraph", 1.35);
                Settle(kb);
                Capture(kb, Path.Combine(directory, "graph-zoom-" + language + ".png"));
                var pair = KbField<RelationGraph>(kb, "graph").Between(keeper.Id, silent.Id);
                if (pair.Count > 1)
                {
                    KbInvoke(kb, "SelectGraphEdge", pair[0].Key);
                    Settle(kb);
                    Capture(kb, Path.Combine(directory, "graph-multi-edge-" + language + ".png"));
                }
                KbField<TextBox>(kb, "graphSearch").Text = "zzz";
                Settle(kb);
                Capture(kb, Path.Combine(directory, "graph-empty-" + language + ".png"));
                KbField<TextBox>(kb, "graphSearch").Clear();
                Settle(kb);
                kb.Width = 900;
                kb.Height = 600;
                Settle(kb);
                Capture(kb, Path.Combine(directory, "graph-narrow-" + language + "-900x600.png"));
                kb.Width = 1180;
                kb.Height = 760;
                Settle(kb);
                RaiseClick(KbField<Button>(kb, "viewWikiButton"));
                Settle(kb);
                KbOpenCard(kb, keeper.Title);
                Capture(kb, Path.Combine(directory, "wiki-reading-" + language + ".png"));
                kb.Width = 900;
                kb.Height = 600;
                Settle(kb);
                Capture(kb, Path.Combine(directory, "wiki-reading-" + language + "-900x600.png"));
                var reading = KbField<ScrollViewer>(kb, "readingScroll");
                reading.ScrollToEnd();
                Settle(kb);
                Capture(kb, Path.Combine(directory, "wiki-narrow-source-" + language + "-900x600.png"));
                reading.ScrollToTop();
                RaiseClick(KbField<Button>(kb, "editButton"));
                Settle(kb);
                KbField<TextBox>(kb, "cardNotes").Text += "\n（截图用草稿，不写入本书）";
                Settle(kb);
                Capture(kb, Path.Combine(directory, "wiki-edit-" + language + "-900x600.png"));
                kb.Width = 1180;
                kb.Height = 760;
                Settle(kb);
                RaiseClick(KbField<Button>(kb, "modeButton"));
                Settle(kb);
                Capture(kb, Path.Combine(directory, "wiki-manage-" + language + ".png"));
                typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard",
                        BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(kb, (Func<bool>)(() => true));
                kb.Close();
                Settle(window);
                RaiseClick(Field<Button>(window, "characterTab"));
                Settle(window);
                Capture(window, Path.Combine(directory, "map-preview-" + language + ".png"));
                RaiseClick(Field<Button>(window, "editMapButton"));
                Settle(window);
                var editor = Field<MapEditorWindow?>(window, "mapEditor");
                if (editor != null)
                {
                    editor.Width = 960;
                    editor.Height = 700;
                    Settle(editor);
                    var pixelSurface = EditorField<MapSurface>(editor, "surface");
                    var pixelPlot = pixelSurface.PlotRect();
                    Point pixelPoint(double x, double y) =>
                        new(pixelPlot.Left + pixelPlot.Width * x, pixelPlot.Top + pixelPlot.Height * y);
                    RaiseClick(EditorField<Button>(editor, "markerModeButton"));
                    Settle(editor);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.28, .3), MapAssets.Find("village")!, 0);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.52, .24), MapAssets.Find("city")!, 0);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.4, .55), MapAssets.Find("forest")!, 0);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.7, .62), MapAssets.Find("harbor")!, 0);
                    Settle(editor);
                    RaiseClick(EditorField<Button>(editor, "terrainModeButton"));
                    Settle(editor);
                    var waterRow = Descendants<Button>(EditorField<StackPanel>(editor, "terrainList"))
                        .FirstOrDefault(button => AutomationProperties.GetName(button) == L.T("M.Terrain.Preset.Water"));
                    if (waterRow != null) RaiseClick(waterRow);
                    Settle(editor);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.5, .78), MapAssets.Find("lake")!, 0);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.22, .72), MapAssets.Find("river-bend")!, 0);
                    InvokeOn(pixelSurface, "PlaceAssetAt", pixelPoint(.78, .36), MapAssets.Find("river-fork")!, 1);
                    Settle(editor);
                    Capture(editor, Path.Combine(directory, "map-pixel-assets-" + language + ".png"));
                    editor.Width = 760;
                    editor.Height = 520;
                    Settle(editor);
                    Capture(editor, Path.Combine(directory, "map-pixel-assets-" + language + "-760x520.png"));
                    editor.Width = 960;
                    editor.Height = 700;
                    Settle(editor);
                    RaiseClick(EditorField<Button>(editor, "terrainModeButton"));
                    Settle(editor);
                    var saltRow = Descendants<Button>(EditorField<StackPanel>(editor, "terrainList"))
                        .FirstOrDefault(button => AutomationProperties.GetName(button) == "盐碱滩");
                    if (saltRow != null) RaiseClick(saltRow);
                    Settle(editor);
                    Capture(editor, Path.Combine(directory, "map-editor-" + language + ".png"));
                    editor.Width = 760;
                    editor.Height = 520;
                    Settle(editor);
                    Capture(editor, Path.Combine(directory, "map-editor-min-" + language + ".png"));
                    editor.Width = 960;
                    editor.Height = 700;
                    Settle(editor);
                    var newTerrain = Descendants<Button>(EditorField<StackPanel>(editor, "terrainPanel"))
                        .FirstOrDefault(button => button.Content is string text && text == L.T("M.Terrain.New"));
                    if (newTerrain != null)
                    {
                        RaiseClick(newTerrain);
                        Settle(editor);
                    }
                    Capture(editor, Path.Combine(directory, "map-terrain-manage-" + language + ".png"));
                    typeof(MapEditorWindow).GetProperty("ConfirmDiscard",
                            BindingFlags.Instance | BindingFlags.NonPublic)!
                        .SetValue(editor, (Func<bool>)(() => true));
                    editor.Close();
                    Settle(window);
                }
                var templateDialog = CreateTemplatePicker(new KnowledgeBase());
                templateDialog.Owner = window;
                templateDialog.Show();
                Settle(templateDialog);
                Capture(templateDialog, Path.Combine(directory, "templates-" + language + ".png"));
                templateDialog.Width = 560;
                templateDialog.Height = 440;
                templateDialog.UpdateLayout();
                Settle(templateDialog);
                Capture(templateDialog, Path.Combine(directory, "templates-" + language + "-560x440.png"));
                templateDialog.Close();
                Settle(window);
                var deleteDialog = CreateDeleteDialog(trashDemo, 3);
                deleteDialog.Owner = window;
                deleteDialog.Show();
                Settle(deleteDialog);
                Capture(deleteDialog, Path.Combine(directory, "delete-confirm-" + language + ".png"));
                deleteDialog.Close();
                Settle(window);
                var trashWindow = CreateTrashWindow(store);
                trashWindow.Owner = window;
                trashWindow.Width = 720;
                trashWindow.Height = 460;
                trashWindow.Show();
                Settle(trashWindow);
                Capture(trashWindow, Path.Combine(directory, "trash-" + language + ".png"));
                trashWindow.Close();
                Settle(window);
            }
            var trashItem = store.ListTrash().FirstOrDefault(entry => entry.BookId == trashDemo.Id);
            if (trashItem != null)
            {
                store.RestoreTrash(trashItem);
                File.Delete(store.PathFor(trashDemo));
            }
            window.Width = 850;
            window.Height = 500;
            foreach (string language in L.Languages)
            {
                L.Set(language);
                Settle(window);
                Capture(window, Path.Combine(directory, "writer-" + language + "-850x500.png"));
            }
            L.Set("zh-CN");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void Capture(Window window, string path)
    {
        // A pending native resize may land after the last dispatcher pump; arrange once more against
        // the final client size so the image never shows children laid out for the old outer width.
        window.UpdateLayout();
        Pump();
        window.UpdateLayout();
        var element = (FrameworkElement)window.Content;
        // window.Content keeps its layout margin outside ActualWidth/Height, so a dialog whose root
        // has a margin would lose that margin (and clip its buttons) without adding it back here.
        var margin = element.Margin;
        int width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth + margin.Left + margin.Right));
        int height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight + margin.Top + margin.Bottom));
        var page = new DrawingVisual();
        using (var context = page.RenderOpen())
        {
            context.DrawRectangle(window.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
            context.DrawRectangle(new VisualBrush(element) { ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, element.ActualWidth, element.ActualHeight) }, null,
                new Rect(margin.Left, margin.Top, element.ActualWidth, element.ActualHeight));
        }
        var inner = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        inner.Render(page);

        // Rendering window.Content drops the root grid's outer margin, which leaves the title and
        // footer text flush against the image edge (and can clip descenders). Recompose the same
        // 14 DIP paper margin around the rendered content so the screenshots show the full page.
        const int padding = 14;
        var composed = new DrawingVisual();
        using (var context = composed.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width + padding * 2, height + padding * 2));
            context.DrawImage(inner, new Rect(padding, padding, width, height));
        }
        var bitmap = new RenderTargetBitmap(width + padding * 2, height + padding * 2, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(composed);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine("screenshot: " + path);
    }

    private static string? FindSampleBook()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && directory != null; i++)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TASK.md")))
            {
                string path = Path.GetFullPath(Path.Combine(directory.FullName, "..", "..",
                    "review", "task-07", "Books", SampleId + ".json"));
                if (File.Exists(path)) return path;
            }
            directory = directory.Parent;
        }
        return null;
    }

    private static string TabLabel(WriterWindow window, string field) =>
        AutomationProperties.GetName(Field<Button>(window, field));

    private static string Hash(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
