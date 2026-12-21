using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Novelsoul;
using L = Novelsoul.Localization;

namespace NovelsoulWindowChecks;

/// <summary>
/// Off-screen window checks for the v6 layout: chapter-only left column, settings in the upper right
/// rail, an always-visible square map below, and the existing collapse/autosave/focus behaviour.
/// Uses an isolated test data directory; no real books or layouts are touched.
/// </summary>
internal static partial class Program
{
    private static readonly List<string> Failures = new();
    private static string? lastNotice;
    private static string? lastNoticeCaption;

    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application();
        System.Xml.Linq.XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var appMarkup = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "CheckResources.xaml"));
        var dictionary = new System.Xml.Linq.XElement(presentation + "ResourceDictionary",
            new System.Xml.Linq.XAttribute(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"),
            appMarkup.Root!.Element(presentation + "Application.Resources")!.Nodes());
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(dictionary.ToString());
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        using var cleanup = new CheckWindowCleanup(app);

        if (args.Length > 0 && args[0] == "--maps-only")
        {
            RunMapChecks();
            RunTerrainChecks();
            RunPixelAssetChecks();
            MeasureTerrainRender();
            Console.WriteLine(Failures.Count == 0
                ? "All map window checks passed."
                : $"{Failures.Count} map window check(s) failed.");
            return FinishCheckProcess(cleanup);
        }

        var root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
        L.ResetForTests(Path.Combine(root, "config", "settings.json"));
        var store = new BookStore(root);
        if (args.Length >= 2 && args[0] == "--screenshots-only")
        {
            WriteDay16Screenshots(args[1], root);
            return FinishCheckProcess(cleanup);
        }
        RunDay16Checks(store, root);
        if (args.Length >= 2 && args[0] == "--screenshots")
            WriteDay16Screenshots(args[1], root);
        Console.WriteLine(Failures.Count == 0
            ? "All day-16 window checks passed. Test data retained at: " + root
            : $"{Failures.Count} day-16 window check(s) failed. Test data retained at: {root}");
        if (clipboardSkipped)
            Console.WriteLine("ENV-SKIP: the clipboard regression was skipped because this session cannot reach the clipboard.");
        return FinishCheckProcess(cleanup);
    }

    private static int FinishCheckProcess(CheckWindowCleanup cleanup)
    {
        int exitCode = Failures.Count == 0 ? 0 : 1;
        cleanup.Dispose();
        Console.WriteLine("exit-code: " + exitCode);
        Console.Out.Flush();
        // This console runner pumps individual dispatcher frames, not Application.Run. Once all
        // test windows and resources are closed, terminate its WPF process explicitly.
        // Dispatcher shutdown already drained WPF work; return normally so the process exits cleanly.
        return exitCode;
    }

    // Loading the application's resources must not run the normal startup path when a test pumps
    // the dispatcher: that path acquires the user-instance mutex and opens the default shelf.
    private sealed class CheckWindowCleanup(Application app) : IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // Only this isolated test process's windows are included. Product prompts remain intact.
            var windows = app.Windows.Cast<Window>().ToArray();
            Console.WriteLine($"[cleanup] remaining test windows: {windows.Length}");
            foreach (var window in windows)
            {
                if (window is KnowledgeBaseWindow knowledge) knowledge.ConfirmDiscard = () => true;
                if (window is MapEditorWindow map) map.ConfirmDiscard = () => true;
                if (window is CodexWindow codex) codex.CloseWithoutFlush();
                if (window is AiReviewWindow review) review.CloseAndCancel();
                if (window is AiImagePromptWindow imgWin) imgWin.CloseAndCancel();
                if (window is AiComicScriptWindow comicWin) comicWin.CloseAndCancel();
                if (window is AiMapPlanWindow mapPlanWin) mapPlanWin.CloseAndCancel();
                if (window is AiAskBookWindow askBookWin) askBookWin.CloseAndCancel();
                if (window is AiConsistencyWindow consWin) consWin.CloseAndCancel();
                if (window is AiDatasetExportWindow expWin) expWin.CloseAndCancel();
                if (window is CharacterWindow character)
                    typeof(CharacterWindow).GetField("dirty", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .SetValue(character, false);
            }
            foreach (var window in windows.Reverse())
            {
                Console.WriteLine("[cleanup] closing " + window.GetType().Name);
                window.Close();
            }
            Console.WriteLine("[cleanup] shutting down test application");
            app.Shutdown();
            Dispatcher.CurrentDispatcher.InvokeShutdown();
            Console.WriteLine("[cleanup] completed");
        }
    }

    private static void RunSupersededChecks()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
        L.ResetForTests(Path.Combine(root, "config", "settings.json"));
        var store = new BookStore(root);
        var chapterOne = new Entry { Kind = "章节", Title = "第一章", Text = "第一段正文。第二句。" };
        var chapterTwo = new Entry { Kind = "章节", Title = "第二章", Text = "第二章正文。" };
        var settingMain = new Entry { Kind = "设定·角色", Title = "主角", Text = "设定内容：主角姓林。" };
        var settingPlace = new Entry { Kind = "设定·地点", Title = "王都", Text = "坐落在北方雪原的旧都。" };
        var bookA = new Book { Title = "窗口测试·甲", Entries = { chapterOne, chapterTwo, settingMain, settingPlace } };
        for (int i = 1; i <= 9; i++)
            bookA.Entries.Add(new Entry { Kind = "设定·道具", Title = "道具" + i, Text = "道具正文" + i + "。" });
        var chapterB = new Entry { Kind = "章节", Title = "乙章", Text = "乙正文" };
        var settingB = new Entry { Kind = "设定·角色", Title = "乙设定", Text = "乙的设定内容" };
        var bookB = new Book { Title = "窗口测试·乙", Entries = { chapterB, settingB } };
        var bookC = new Book { Title = "窗口测试·丙" };
        store.Save(bookA);
        store.Save(bookB);
        store.Save(bookC);

        var window = OpenWindow(store);
        try
        {
            RunNavigationChecks(window, store, bookA, chapterOne, chapterTwo, settingMain, settingPlace);
            RunRailLayoutChecks(window, bookA, settingMain);
            RunToolWidthChecks(window, bookA);
            RunTabAndFocusChecks(window, store, bookA);
            RunSettingEditChecks(window, store, bookA, bookB, bookC, settingMain, settingPlace);
            RunKnowledgeBaseChecks(window, store, bookA, bookB, bookC, settingMain);
            RunWikiReadingChecks(root);
            RunGraphChecks(root);
            RunGraphScaleChecks(root);
            RunBookSwitchAndFailureChecks(window, store, bookA, bookB, chapterOne, chapterTwo, settingMain);
            RunReopenChecks(store, bookA, settingMain);
            RunMapChecks();
            RunTerrainChecks();
            RunPixelAssetChecks();
            MeasureTerrainRender();
            RunNoBookChecks(root);
            RunDeleteChecks(root);
            RunTemplateChecks(root);
            RunLanguageChecks(window, store, bookA, chapterOne, settingMain, root);
            RunCharacterBrowserChecks(root);
            RunMinimumLayoutChecks(window);
        }
        finally
        {
            window.Close();
            Pump();
        }

        Console.WriteLine("Superseded checks finished. Test data retained at: " + root);
    }

    /// <summary>Criterion 5: the chapter-only left column and its search/ordering regressions.</summary>
    private static void RunNavigationChecks(WriterWindow window, BookStore store, Book bookA,
        Entry chapterOne, Entry chapterTwo, Entry settingMain, Entry settingPlace)
    {
        var grid = (Grid)window.Content;
        var shelf = Field<ListBox>(window, "shelf");
        var chapters = Field<ListBox>(window, "chapters");
        var chapterSearch = Field<TextBox>(window, "chapterSearch");
        var chapterResults = Field<TextBlock>(window, "chapterResults");
        var editor = Field<TextBox>(window, "editor");
        var titleBox = Field<TextBox>(window, "title");
        var status = Field<TextBlock>(window, "status");
        var navToggle = Field<Button>(window, "navToggle");
        var moveUp = Field<Button>(window, "moveUp");
        var moveDown = Field<Button>(window, "moveDown");
        var indexFrame = Field<Border>(window, "indexFrame");

        Check(grid.ColumnDefinitions.Count == 5, "window now has five columns (separator before the rail)");
        Check(grid.ColumnDefinitions[0].Width.Value == 174 && grid.ColumnDefinitions[1].Width.Value == 228,
            "navigation starts expanded at 174+228 px");
        Check(grid.ColumnDefinitions[3].Width.Value == 0 && grid.ColumnDefinitions[4].Width.Value == 0,
            "a collapsed separator and rail take no width at startup");
        Check(!HasField("entries") && !HasField("mapTab") && !HasField("toolSection"),
            "old left entries list and old 地图/tool-section tabs are gone");
        Check(Descendants<Button>(indexFrame).All(button => !Equals(button.Content, "设定")),
            "the left column no longer offers a 设定 tab");

        var loadedA = SelectBook(window, bookA.Id);
        Settle(window);
        var chapterItems = chapters.Items.OfType<Entry>().ToList();
        Check(chapterItems.Count == 2 && chapterItems.All(entry => entry.Kind == "章节"),
            "the left list only shows the book's chapters");
        Check(!chapterItems.Any(entry => entry.Id == settingMain.Id || entry.Id == settingPlace.Id),
            "settings are never mixed into the left chapter list");
        Check(chapters.ItemsSource is ListCollectionView, "the chapter list stays filterable");

        var loadedOne = loadedA.Entries.Single(entry => entry.Id == chapterOne.Id);
        var loadedTwo = loadedA.Entries.Single(entry => entry.Id == chapterTwo.Id);
        Check(ReferenceEquals(chapters.SelectedItem, loadedOne) && editor.Text == loadedOne.Text,
            "selecting a book automatically opens its first chapter");
        chapters.SelectedItem = loadedOne;
        Settle(window);
        string loadedText = editor.Text;
        Check(ReferenceEquals(Field<Entry?>(window, "currentEntry"), loadedOne) && loadedText.Length > 0,
            "selecting a chapter loads it into the existing editor");

        // Chapter search covers title and body, only inside this book, without switching the editor.
        chapterSearch.Text = "北方雪原";
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        Check(chapters.Items.Count == 0 && chapterResults.Text == "找到 0 章",
            "chapter search ignores a setting-only phrase (找到 0 章)");
        Check(Field<Entry?>(window, "currentEntry") is { } stillOne && stillOne.Id == loadedOne.Id &&
            editor.Text == loadedText, "a chapter search that hides the target keeps the edit target and text");
        Check(chapters.SelectedItem == null, "a hidden chapter drops only the list highlight");

        chapterSearch.Clear();
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        chapterSearch.Text = "正文。";
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        Check(chapters.Items.Count == 2 && chapterResults.Text == "找到 2 章",
            "chapter body search matches both chapters (找到 2 章)");
        Check(ReferenceEquals(chapters.SelectedItem, loadedOne), "a chapter still in the results keeps its highlight");

        chapterSearch.Text = "第二章";
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        Check(chapters.Items.Count == 1 && chapterResults.Text == "找到 1 章" &&
            chapters.Items.OfType<Entry>().Single().Id == loadedTwo.Id,
            "chapter title search works and returns only the matching chapter");
        Check(editor.Text == loadedText, "chapter title search does not replace the editor text");

        chapterSearch.Clear();
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        Check(chapters.Items.Count == 2 && chapterResults.Text == "共 2 章",
            "clearing the chapter search restores all chapters");

        // Ordering still swaps neighbouring chapters and persists.
        chapters.SelectedItem = loadedTwo;
        Settle(window);
        Check(moveUp.IsEnabled && !moveDown.IsEnabled, "ordering buttons reflect the chapter position");
        RaiseClick(moveUp);
        Settle(window);
        Check(loadedA.Entries.IndexOf(loadedTwo) == 0 && loadedA.Entries.IndexOf(loadedOne) == 1,
            "上移 swaps the chapter with its predecessor");
        var reordered = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(reordered.Entries[0].Id == loadedTwo.Id, "the new chapter order is saved immediately");
        RaiseClick(moveDown);
        Settle(window);
        Check(loadedA.Entries.IndexOf(loadedOne) == 0 && loadedA.Entries.IndexOf(loadedTwo) == 1,
            "下移 restores the original order");

        // Collapsing the navigation still preserves the manuscript, caret, and selection.
        chapters.SelectedItem = loadedOne;
        Settle(window);
        editor.Focus();
        editor.CaretIndex = editor.Text.Length;
        editor.AppendText("临时新增");
        editor.Select(2, 3);
        int selectionStart = editor.SelectionStart, selectionLength = editor.SelectionLength, caret = editor.CaretIndex;
        string expected = editor.Text;
        Check(Field<bool>(window, "dirty") && status.Text.StartsWith("尚未保存", StringComparison.Ordinal),
            "typing still marks the chapter dirty and waits for autosave");

        navToggle.Focus();
        PressKey(navToggle, Key.Space);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 0 && grid.ColumnDefinitions[1].Width.Value == 0,
            "collapsing the left navigation takes zero width");
        Check(!Field<Border>(window, "shelfFrame").IsVisible && !indexFrame.IsVisible,
            "bookshelf and chapter list hide together");
        Check(Equals(navToggle.Content, "展开导航"), "navigation toggle switches to 展开导航");
        Check(ReferenceEquals(Keyboard.FocusedElement, navToggle), "keyboard collapse keeps focus on the visible toggle");
        PressKey(navToggle, Key.Space);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 174 && grid.ColumnDefinitions[1].Width.Value == 228,
            "expanding the navigation restores 174+228 px");
        Check(ReferenceEquals(shelf.SelectedItem, loadedA) && ReferenceEquals(chapters.SelectedItem, loadedOne),
            "top-level navigation toggling keeps the same book and chapter objects");
        Check(editor.Text == expected && titleBox.Text == loadedOne.Title,
            "chapter text and title survive navigation toggling");
        Check(editor.SelectionStart == selectionStart && editor.SelectionLength == selectionLength &&
            editor.CaretIndex == caret, "caret and selection survive navigation toggling");
        Check(Field<bool>(window, "dirty"), "the chapter edit is still pending after navigation toggling");
        Wait(700);
        Pump();
        var saved = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(saved.Entries.Single(entry => entry.Id == loadedOne.Id).Text == expected,
            "autosave writes the chapter edit after navigation toggling");
        Check(status.Text.StartsWith("已保存", StringComparison.Ordinal), "status reports the autosave");

        // Focus leaving the hidden pane and the mouse-style focus return still work.
        chapterSearch.Focus();
        RaiseClick(navToggle);
        Settle(window);
        Check(ReferenceEquals(Keyboard.FocusedElement, editor) && editor.IsVisible,
            "focus leaves a hidden navigation pane and lands in the visible editor");
        RaiseClick(navToggle);
        Settle(window);
        chapters.SelectedItem = loadedTwo;
        Settle(window);
        chapters.Focus();
        RaisePreviewMouseDown(navToggle);
        navToggle.Focus();
        RaiseClick(navToggle);
        Settle(window);
        Check(ReferenceEquals(Keyboard.FocusedElement, navToggle), "mouse-style collapse keeps focus on the toggle");
        RaisePreviewMouseDown(navToggle);
        RaiseClick(navToggle);
        Settle(window);
        Check(ReferenceEquals(Keyboard.FocusedElement, chapters),
            "expanding returns keyboard focus to the chapter list");
        Check(ReferenceEquals(chapters.SelectedItem, loadedTwo), "that chapter is still the selected one");
    }

    /// <summary>Criterion 1 and 2: settings above, a square map below, at the 850x500 minimum size.</summary>
    private static void RunRailLayoutChecks(WriterWindow window, Book bookA, Entry settingMain)
    {
        var grid = (Grid)window.Content;
        var editor = Field<TextBox>(window, "editor");
        var titleBox = Field<TextBox>(window, "title");
        var navToggle = Field<Button>(window, "navToggle");
        var toolToggle = Field<Button>(window, "toolToggle");
        var toolFrame = Field<Border>(window, "toolFrame");
        var splitter = Field<Thumb>(window, "toolSplitter");
        var splitColumn = grid.ColumnDefinitions[3];
        var toolColumn = grid.ColumnDefinitions[4];
        var settingsPanel = Field<DockPanel>(window, "settingsPanel");
        var settingsList = Field<ListBox>(window, "settingsList");
        var settingsResults = Field<TextBlock>(window, "settingResults");
        var mapHost = Field<Grid>(window, "mapHost");
        var mapCanvas = Field<Border>(window, "mapCanvas");
        var mapHint = Field<TextBlock>(window, "mapHint");
        var settingsTab = Field<Button>(window, "settingsTab");
        var characterTab = Field<Button>(window, "characterTab");
        var battleTab = Field<Button>(window, "battleTab");
        var newSetting = Field<Button>(window, "newSetting");
        var backToChapter = Field<Button>(window, "backToChapter");
        var shelf = Field<ListBox>(window, "shelf");

        Check(Field<bool>(window, "toolsCollapsed") && toolColumn.Width.Value == 0 && !toolFrame.IsVisible,
            "the right rail still starts collapsed");
        Check(splitColumn.Width.Value == 0 && !splitter.IsVisible && !splitter.IsTabStop,
            "the collapsed separator takes no space, is hidden and out of the Tab order");
        Check(Equals(toolToggle.Content, "展开右栏") && AutomationProperties.GetName(toolToggle) == "展开右栏",
            "the toolbar toggle reads 展开右栏 and is exposed to automation");
        Check(toolToggle.IsVisible && toolToggle.Focusable && toolToggle.IsTabStop &&
            settingsTab.IsTabStop && characterTab.IsTabStop && battleTab.IsTabStop,
            "the rail toggle and its three section buttons are tabbable");

        window.Width = 850;
        window.Height = 500;
        Settle(window);
        double editorWithRailClosed = editor.ActualWidth;

        toolToggle.Focus();
        PressKey(toolToggle, Key.Space);
        Settle(window);
        Check(!Field<bool>(window, "toolsCollapsed") && toolFrame.IsVisible && toolColumn.Width.Value > 0,
            "Space expands the right rail");
        Check(splitColumn.Width.Value == 6 && splitter.IsVisible && splitter.IsTabStop &&
            AutomationProperties.GetName(splitter) == "调整右栏宽度" && splitter.Cursor == Cursors.SizeWE,
            "expanding shows a tabbable 6 px separator with its automation name and left-right cursor");
        var splitterBounds = BoundsIn(splitter, grid);
        Check(splitterBounds.Left >= editor.TranslatePoint(new Point(editor.ActualWidth, 0), grid).X - 1.5 &&
            splitterBounds.Right <= toolFrame.TranslatePoint(new Point(0, 0), grid).X + 1.5,
            "the separator sits between the body editor and the right rail");
        Check(Equals(toolToggle.Content, "收起右栏") && AutomationProperties.GetName(toolToggle) == "收起右栏",
            "the rail toggle switches to 收起右栏");
        Check(Field<object>(window, "rightSection").ToString() == "Settings" && settingsPanel.IsVisible,
            "the rail opens on 设定 by default");
        Check(settingsList.IsVisible && settingsList.IsEnabled && settingsList.ActualHeight > 0,
            "the settings list is visible in the upper half");
        Check(settingsResults.Text == "共 11 条设定",
            $"the upper rail reports the current book's settings ({settingsResults.Text})");
        Check(newSetting.IsEnabled && backToChapter.IsEnabled && newSetting.IsVisible && backToChapter.IsVisible,
            "新建设定 and 返回章节 are available with a book selected");
        Check(editor.IsVisible && titleBox.IsVisible && editor.IsEnabled && titleBox.IsEnabled,
            "title and editor stay visible and editable with both rails open");
        Check(editor.ActualWidth >= 219.5,
            $"both rails open at 850x500 still leaves at least 220 logical units for the editor ({editor.ActualWidth:F1})");
        Check(editorWithRailClosed > editor.ActualWidth + 40,
            $"opening the rail narrows the editor at the minimum size ({editorWithRailClosed:F1} -> {editor.ActualWidth:F1})");
        Check(toolColumn.Width.Value >= 150 && toolColumn.Width.Value <= 240,
            $"the right rail narrows but stays usable at the minimum size ({toolColumn.Width.Value:F1})");
        Check(Page(editor).ActualWidth <= 790.5 && Page(editor).ActualWidth > 0,
            $"maximum line width still applies with both rails open ({Page(editor).ActualWidth:F1})");

        // Criterion 2: the square map fits the lower half and the settings list scrolls above it.
        var map = BoundsIn(mapCanvas, mapHost);
        var host = BoundsIn(mapHost, toolFrame);
        double expectedSide = Math.Min(mapHost.ActualWidth, mapHost.ActualHeight);
        Check(Math.Abs(map.Width - map.Height) <= 1.0,
            $"the map canvas is square ({map.Width:F1}x{map.Height:F1})");
        Check(Math.Abs(Math.Min(map.Width, map.Height) - expectedSide) <= 1.0,
            $"the map side is min(available width, height) ({map.Width:F1} vs {expectedSide:F1})");
        Check(Math.Abs(map.Left - (mapHost.ActualWidth - map.Right)) <= 1.5 &&
            Math.Abs(map.Top - (mapHost.ActualHeight - map.Bottom)) <= 1.5,
            "the square map is centred inside its lower-half host");
        Check(host.Top >= toolFrame.ActualHeight / 2 - 2,
            $"the map lives in the lower half of the rail (top {host.Top:F1} of {toolFrame.ActualHeight:F1})");
        Check(mapHint.Text.Contains("地图空态", StringComparison.Ordinal) &&
            mapHint.Text.Contains(bookA.Title, StringComparison.Ordinal),
            "the empty map state names the selected book");
        Check(mapHint.IsVisible, "the empty map prompt is visible");

        var scroll = Descendants<ScrollViewer>(settingsList).FirstOrDefault();
        Check(scroll != null && scroll.ScrollableHeight > 0,
            $"the upper settings list scrolls at the minimum size (scrollable {scroll?.ScrollableHeight:F1})");
        Check(Descendants<Button>(toolFrame).Any(button => ReferenceEquals(button, newSetting)) &&
            Descendants<Button>(toolFrame).Any(button => ReferenceEquals(button, backToChapter)),
            "the setting actions live inside the right rail");
        Check(Inside(toolFrame, grid) && Inside(editor, grid),
            "the rail and editor stay inside the window grid at the minimum size");
        var editorBounds = BoundsIn(editor, grid);
        var railBounds = BoundsIn(toolFrame, grid);
        Check(!Overlaps(editor, toolFrame),
            $"the editor never slides under the rail (editor {editorBounds.Right:F1} vs rail {railBounds.Left:F1})");
        Check(!Overlaps(navToggle, toolToggle) && !Overlaps(toolToggle, settingsTab),
            "the toolbar toggles never overlap each other or the rail tabs at the minimum size");
        Check(navToggle.IsVisible && navToggle.ActualWidth > 0 && toolToggle.IsVisible && toolToggle.ActualWidth > 0,
            "both rail toggles stay visible at the minimum size");
        Check(settingsTab.IsVisible && characterTab.IsVisible && battleTab.IsVisible &&
            settingsTab.ActualWidth > 0 && characterTab.ActualWidth > 0 && battleTab.ActualWidth > 0,
            "all three upper section buttons are visible and clickable at the minimum size");
        Check(Inside(settingsTab, toolFrame) && Inside(newSetting, toolFrame) && Inside(settingsList, toolFrame),
            "the upper settings controls stay inside the rail at the minimum size");

        // Criterion 1: the map stays put across 角色 / 对战 / 设定 switches.
        var before = BoundsIn(mapCanvas, mapHost);
        PressKey(characterTab, Key.Space);
        Settle(window);
        Check(Field<object>(window, "rightSection").ToString() == "Character" &&
            Field<StackPanel>(window, "characterPanel").IsVisible && !settingsPanel.IsVisible,
            "角色 switches the upper half to the placeholder");
        Check(mapCanvas.IsVisible && Same(before, BoundsIn(mapCanvas, mapHost)),
            "the map is unchanged when switching to 角色");
        PressKey(battleTab, Key.Space);
        Settle(window);
        Check(Field<object>(window, "rightSection").ToString() == "Battle" &&
            Field<StackPanel>(window, "battlePanel").IsVisible,
            "对战 switches the upper half to its placeholder");
        Check(mapCanvas.IsVisible && Same(before, BoundsIn(mapCanvas, mapHost)),
            "the map is unchanged when switching to 对战");
        PressKey(settingsTab, Key.Space);
        Settle(window);
        Check(Field<object>(window, "rightSection").ToString() == "Settings" && settingsPanel.IsVisible,
            "设定 returns and the settings panel is restored");
        Check(mapCanvas.IsVisible && Same(before, BoundsIn(mapCanvas, mapHost)) &&
            settingsTab.Background is not null && !Equals(settingsTab.Background, characterTab.Background),
            "the map persists and the selected section is highlighted");

        // A wide window keeps the line length and the square map.
        window.Width = 1500;
        window.Height = 800;
        Settle(window);
        Check(Page(editor).ActualWidth <= 790.5 && toolFrame.IsVisible && toolColumn.Width.Value <= 240,
            $"wide window keeps the 790 px maximum line width ({Page(editor).ActualWidth:F1})");
        Check(Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) <= 1.0 &&
            Math.Abs(mapCanvas.ActualWidth - Math.Min(mapHost.ActualWidth, mapHost.ActualHeight)) <= 1.0,
            "wide window keeps the map square and fitted");
        window.Width = 850;
        window.Height = 500;
        Settle(window);

        // Twenty rail toggles at the minimum size keep the layout stable.
        bool stable = true;
        for (int i = 0; i < 20; i++)
        {
            RaiseClick(toolToggle);
            Settle(window);
            bool open = !Field<bool>(window, "toolsCollapsed");
            stable &= open ? toolColumn.Width.Value > 0 && mapCanvas.ActualWidth > 0 &&
                Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) <= 1.0 &&
                editor.ActualWidth >= 219.5 && splitColumn.Width.Value == 6 && splitter.IsVisible
                : toolColumn.Width.Value == 0 && !toolFrame.IsVisible && Equals(toolToggle.Content, "展开右栏") &&
                splitColumn.Width.Value == 0 && !splitter.IsVisible;
            stable &= Page(editor).ActualWidth <= 790.5;
        }
        Check(stable && !Field<bool>(window, "toolsCollapsed"), "twenty rail toggles at 850x500 keep layout and map consistent");
    }

    /// <summary>
    /// Criterion 2/3/5: mouse drag and the arrow keys share one width model; 用户选定宽度 survives a
    /// temporary compression, collapse/reopen, and window resizing.
    /// </summary>
    private static void RunToolWidthChecks(WriterWindow window, Book bookA)
    {
        var grid = (Grid)window.Content;
        var editor = Field<TextBox>(window, "editor");
        var toolToggle = Field<Button>(window, "toolToggle");
        var navToggle = Field<Button>(window, "navToggle");
        var toolFrame = Field<Border>(window, "toolFrame");
        var splitter = Field<Thumb>(window, "toolSplitter");
        var splitColumn = grid.ColumnDefinitions[3];
        var toolColumn = grid.ColumnDefinitions[4];
        var mapHost = Field<Grid>(window, "mapHost");
        var mapCanvas = Field<Border>(window, "mapCanvas");

        window.Width = 1500;
        window.Height = 800;
        Settle(window);
        if (Field<bool>(window, "toolsCollapsed"))
        {
            RaiseClick(toolToggle);
            Settle(window);
        }

        Check(Math.Abs(Field<double>(window, "userToolWidth") - 240) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 240) <= 0.1,
            $"the first expansion keeps the default 240 user width ({Field<double>(window, "userToolWidth"):F1})");

        void Drag(double horizontalChange)
        {
            splitter.RaiseEvent(new DragStartedEventArgs(0, 0));
            splitter.RaiseEvent(new DragDeltaEventArgs(horizontalChange, 0));
            splitter.RaiseEvent(new DragCompletedEventArgs(horizontalChange, 0, false));
        }

        // Dragging left widens; 240 -> 300 is unobstructed in the wide window.
        Drag(-60);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 300) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 300) <= 0.1,
            $"dragging left widens the rail from 240 to 300 ({toolColumn.Width.Value:F1})");

        splitter.Focus();
        Check(ReferenceEquals(Keyboard.FocusedElement, splitter) && splitter.IsKeyboardFocused,
            "the separator takes keyboard focus");
        PressKey(splitter, Key.Right);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 290) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 290) <= 0.1,
            $"Right narrows the rail by 10 logical units ({toolColumn.Width.Value:F1})");
        PressKey(splitter, Key.Left);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 300) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 300) <= 0.1,
            $"Left widens the rail by 10 logical units ({toolColumn.Width.Value:F1})");
        Check(Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) <= 1.0 &&
            Math.Abs(mapCanvas.ActualWidth - Math.Min(mapHost.ActualWidth, mapHost.ActualHeight)) <= 1.0,
            "the map stays square and fitted while the rail is resized with the keyboard");

        // Both input paths stop at the documented 150-520 user range.
        Drag(-400);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 520) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 520) <= 0.1,
            $"dragging wide stops at the 520 maximum ({toolColumn.Width.Value:F1})");
        splitter.Focus();
        PressKey(splitter, Key.Left);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 520) <= 0.1,
            "the keyboard obeys the same 520 maximum");
        Drag(400);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 150) <= 0.1 &&
            Math.Abs(toolColumn.Width.Value - 150) <= 0.1,
            $"dragging narrow stops at the 150 minimum ({toolColumn.Width.Value:F1})");
        PressKey(splitter, Key.Right);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 150) <= 0.1,
            "the keyboard obeys the same 150 minimum");

        // Pick 300 again, then verify the two width concepts at the minimum window size.
        Drag(-150);
        Settle(window);
        Check(Math.Abs(toolColumn.Width.Value - 300) <= 0.1, "the rail is 300 wide before compression");
        window.Width = 850;
        window.Height = 500;
        Settle(window);
        double compressed = toolColumn.Width.Value;
        Check(compressed < 300 - 1 && Math.Abs(Field<double>(window, "userToolWidth") - 300) <= 0.1,
            $"850x500 compresses the display to {compressed:F1} while 用户选定宽度 stays 300");
        Check(editor.ActualWidth >= 219.5 && editor.ActualWidth <= 240,
            $"the editor keeps its 220 floor while the rail is compressed ({editor.ActualWidth:F1})");
        Check(Math.Abs(mapCanvas.ActualWidth - mapCanvas.ActualHeight) <= 1.0,
            "the compressed layout still keeps the map square");

        window.Width = 1500;
        window.Height = 800;
        Settle(window);
        Check(Math.Abs(toolColumn.Width.Value - 300) <= 0.1,
            "enlarging the window restores the 300 user width");

        // The left navigation changes the available space without touching the preference.
        window.Width = 850;
        window.Height = 500;
        Settle(window);
        double compressedWithNav = toolColumn.Width.Value;
        RaiseClick(navToggle);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 0 && Math.Abs(toolColumn.Width.Value - 300) <= 0.1,
            "collapsing the left navigation restores the 300 user width at 850x500");
        RaiseClick(navToggle);
        Settle(window);
        Check(Math.Abs(toolColumn.Width.Value - compressedWithNav) <= 0.5 &&
            Math.Abs(Field<double>(window, "userToolWidth") - 300) <= 0.1,
            "expanding the left navigation compresses the display again and keeps 300 selected");

        // A leftward drag while compressed must not adopt the compressed width as the preference.
        Drag(-40);
        Settle(window);
        Check(Math.Abs(Field<double>(window, "userToolWidth") - 300) <= 0.1,
            "dragging left while compressed never overwrites 用户选定宽度 with 当前显示宽度");
        Check(Math.Abs(toolColumn.Width.Value - compressedWithNav) <= 0.5,
            "that constrained leftward drag does not jump the rail back and forth");

        // Collapse from the separator, then reopen in the same window.
        window.Width = 1500;
        window.Height = 800;
        Settle(window);
        Check(Math.Abs(toolColumn.Width.Value - 300) <= 0.1, "the compressed rail returns to 300 after enlarging");
        splitter.Focus();
        RaiseClick(toolToggle);
        Settle(window);
        Check(Field<bool>(window, "toolsCollapsed") && splitColumn.Width.Value == 0 && !splitter.IsVisible &&
            !splitter.IsTabStop && !toolFrame.IsVisible,
            "collapsing hides the separator and removes its column and Tab stop");
        Check(ReferenceEquals(Keyboard.FocusedElement, toolToggle),
            "collapsing with the separator focused moves focus to the visible rail toggle");
        bool tabbedIntoSplitter = false;
        UIElement walker = toolToggle;
        for (int i = 0; i < 12; i++)
        {
            walker.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            if (Keyboard.FocusedElement is UIElement next) walker = next;
            if (ReferenceEquals(Keyboard.FocusedElement, splitter)) tabbedIntoSplitter = true;
        }
        Check(!tabbedIntoSplitter, "Tab never lands on the collapsed separator");
        RaiseClick(toolToggle);
        Settle(window);
        Check(Math.Abs(toolColumn.Width.Value - 300) <= 0.1 && splitColumn.Width.Value == 6 && splitter.IsVisible,
            "reopening the rail restores the 300 user width in the same window");

        // Tab reaches the handle while it is visible.
        editor.Focus();
        bool reachedSplitter = false;
        walker = editor;
        for (int i = 0; i < 10; i++)
        {
            walker.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            if (ReferenceEquals(Keyboard.FocusedElement, splitter)) { reachedSplitter = true; break; }
            if (Keyboard.FocusedElement is UIElement next) walker = next;
        }
        Check(reachedSplitter, "Tab from the editor reaches the visible separator");

        // Typing state is untouched by a rail resize, and the existing autosave still runs.
        editor.Focus();
        editor.CaretIndex = 1;
        editor.Select(2, 3);
        string text = editor.Text;
        int selectionStart = editor.SelectionStart, selectionLength = editor.SelectionLength, caret = editor.CaretIndex;
        splitter.Focus();
        PressKey(splitter, Key.Left);
        Settle(window);
        Check(editor.Text == text && editor.SelectionStart == selectionStart &&
            editor.SelectionLength == selectionLength && editor.CaretIndex == caret,
            "resizing the rail keeps the entry text, caret and selection");
        Check(Field<Book?>(window, "currentBook")?.Id == bookA.Id,
            "resizing the rail keeps the current book");

        // Hand the window back in its documented starting state for the later checks.
        SetField(window, "userToolWidth", 240.0);
        Invoke(window, "UpdateToolWidth");
        window.Width = 850;
        window.Height = 500;
        Settle(window);
    }

    /// <summary>Criterion 4/5: tabs, focus, automation, and a fresh window's default state.</summary>
    private static void RunTabAndFocusChecks(WriterWindow window, BookStore store, Book bookA)
    {
        var editor = Field<TextBox>(window, "editor");
        var toolToggle = Field<Button>(window, "toolToggle");
        var toolFrame = Field<Border>(window, "toolFrame");
        var characterTab = Field<Button>(window, "characterTab");
        var battleTab = Field<Button>(window, "battleTab");
        var grid = (Grid)window.Content;
        var shelf = Field<ListBox>(window, "shelf");
        var settingsTab = Field<Button>(window, "settingsTab");

        // Collapsing from a focused section button moves focus to the visible toggle.
        RaiseClick(characterTab);
        Settle(window);
        characterTab.Focus();
        Check(toolFrame.IsKeyboardFocusWithin, "a section button holds keyboard focus before collapsing");
        RaiseClick(toolToggle);
        Settle(window);
        Check(!toolFrame.IsVisible && !toolFrame.IsKeyboardFocusWithin &&
            ReferenceEquals(Keyboard.FocusedElement, toolToggle),
            "collapsing moves focus out of the hidden rail onto the toggle");
        bool moved = toolToggle.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        var afterTab = Keyboard.FocusedElement as UIElement;
        Check(moved && afterTab is { IsVisible: true } && !IsInPane(afterTab!, toolFrame),
            "Tab after collapsing never enters the hidden rail");

        // Collapsing with editor focus still leaves that focus alone.
        RaiseClick(toolToggle);
        Settle(window);
        editor.Focus();
        Check(ReferenceEquals(Keyboard.FocusedElement, editor), "the editor holds focus before collapsing the rail");
        RaiseClick(toolToggle);
        Settle(window);
        Check(ReferenceEquals(Keyboard.FocusedElement, editor) && Field<bool>(window, "toolsCollapsed"),
            "collapsing the rail keeps editor focus untouched");
        RaiseClick(toolToggle);
        Settle(window);
        Check(ReferenceEquals(Keyboard.FocusedElement, editor) && toolFrame.IsVisible,
            "expanding the rail does not steal focus from the editor");
        Check(Field<object>(window, "rightSection").ToString() == "Character",
            "reopening the rail returns to the last section (角色)");
        PressKey(settingsTab, Key.Space);
        Settle(window);

        // The toggle also works through UI Automation.
        var peer = new ButtonAutomationPeer(toolToggle);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        Settle(window);
        Check(Field<bool>(window, "toolsCollapsed") && Equals(toolToggle.Content, "展开右栏"),
            "automation Invoke collapses the rail");
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        Settle(window);
        Check(!Field<bool>(window, "toolsCollapsed") && toolFrame.IsVisible && Equals(toolToggle.Content, "收起右栏"),
            "automation Invoke expands the rail again");

        // The four left/right combinations stay independent.
        var navToggle = Field<Button>(window, "navToggle");
        Check(grid.ColumnDefinitions[0].Width.Value == 174 && grid.ColumnDefinitions[1].Width.Value == 228 &&
            grid.ColumnDefinitions[4].Width.Value > 0, "left open + right open");
        RaiseClick(navToggle);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 0 && grid.ColumnDefinitions[1].Width.Value == 0 &&
            toolFrame.IsVisible, "closing the left navigation leaves the right rail open");
        RaiseClick(toolToggle);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 0 && grid.ColumnDefinitions[4].Width.Value == 0,
            "left closed + right closed");
        RaiseClick(navToggle);
        Settle(window);
        Check(grid.ColumnDefinitions[0].Width.Value == 174 && grid.ColumnDefinitions[1].Width.Value == 228 &&
            !toolFrame.IsVisible, "opening the left navigation leaves the right rail closed");
        RaiseClick(toolToggle);
        Settle(window);
        Check(ReferenceEquals(shelf.SelectedItem, shelf.Items.OfType<Book>().Single(book => book.Id == bookA.Id)),
            "the four combinations keep the selected book");

        // A newly created window starts with both rails in their documented default state.
        var second = OpenWindow(new BookStore(Path.Combine(store.Root, "fresh-window")));
        Check(Field<bool>(second, "toolsCollapsed") &&
            ((Grid)second.Content).ColumnDefinitions[4].Width.Value == 0 &&
            ((Grid)second.Content).ColumnDefinitions[3].Width.Value == 0 &&
            Equals(Field<Button>(second, "toolToggle").Content, "展开右栏"),
            "a newly opened window starts with the right rail collapsed");
        second.Close();
        Pump();
    }

    /// <summary>Criterion 3 and 4: setting search, editing, creating, 返回章节, and per-book data.</summary>
    private static void RunSettingEditChecks(WriterWindow window, BookStore store, Book bookA, Book bookB,
        Book bookC, Entry settingMain, Entry settingPlace)
    {
        var shelf = Field<ListBox>(window, "shelf");
        var chapters = Field<ListBox>(window, "chapters");
        var settingsList = Field<ListBox>(window, "settingsList");
        var settingSearch = Field<TextBox>(window, "settingSearch");
        var settingResults = Field<TextBlock>(window, "settingResults");
        var chapterSearch = Field<TextBox>(window, "chapterSearch");
        var chapterResults = Field<TextBlock>(window, "chapterResults");
        var editor = Field<TextBox>(window, "editor");
        var titleBox = Field<TextBox>(window, "title");
        var editMode = Field<TextBlock>(window, "editMode");
        var breadcrumb = Field<TextBlock>(window, "breadcrumb");
        var backToChapter = Field<Button>(window, "backToChapter");
        var newSetting = Field<Button>(window, "newSetting");
        var mapHint = Field<TextBlock>(window, "mapHint");
        var status = Field<TextBlock>(window, "status");
        var toolToggle = Field<Button>(window, "toolToggle");
        var settingsTab = Field<Button>(window, "settingsTab");
        var characterTab = Field<Button>(window, "characterTab");

        SetTools(window, true);
        var loadedA = SelectBook(window, bookA.Id);
        Settle(window);
        var loadedMain = loadedA.Entries.Single(entry => entry.Id == settingMain.Id);
        var loadedPlace = loadedA.Entries.Single(entry => entry.Id == settingPlace.Id);
        var loadedOne = loadedA.Entries.First(entry => entry.Kind == "章节");
        var loadedTwo = loadedA.Entries.Last(entry => entry.Kind == "章节");

        // Settings are grouped by 设定·分类, in the right rail, not the left list.
        var source = settingsList.ItemsSource as ListCollectionView;
        var viewGroups = source?.Groups.Cast<CollectionViewGroup>()
            .Select(group => group.Name?.ToString() ?? "").ToList() ?? new List<string>();
        settingsList.UpdateLayout();
        Settle(window);
        var groupHeaders = Descendants<TextBlock>(settingsList).Select(text => text.Text).ToList();
        Check(viewGroups.Contains("设定·角色") && viewGroups.Contains("设定·地点") && viewGroups.Contains("设定·道具") &&
            groupHeaders.Contains("设定·角色") && groupHeaders.Contains("设定·地点") && groupHeaders.Contains("设定·道具"),
            $"the right settings list keeps the existing 设定·分类 groups ({string.Join("|", viewGroups)}) " +
            $"headers {string.Join("|", groupHeaders)}");
        Check(!viewGroups.Contains("章节") && chapters.Items.OfType<Entry>().All(entry => entry.Kind == "章节"),
            "章节 and 设定 stay separated in their own lists");

        // Only the current edit target is highlighted.
        settingsList.SelectedItem = loadedMain;
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } currentMain && currentMain.Id == loadedMain.Id,
            "clicking a setting edits it in the centre");
        Check(editor.Text == loadedMain.Text && titleBox.Text == loadedMain.Title &&
            editMode.Text == "正在编辑设定" && breadcrumb.Text.Contains("设定·角色", StringComparison.Ordinal),
            "the centre clearly shows that a setting is being edited");
        Check(settingsList.SelectedItem == loadedMain && chapters.SelectedItem == null,
            "only the edited setting is highlighted, the chapter list clears");
        settingsList.ScrollIntoView(loadedMain);

        // Criterion 4: rail open/close and upper-tab switches preserve the setting target, text, caret, and selection.
        editor.Focus();
        editor.CaretIndex = 4;
        editor.Select(2, 5);
        int settingCaret = editor.CaretIndex, settingSelection = editor.SelectionStart,
            settingSelectionLength = editor.SelectionLength;
        string settingText = editor.Text;
        RaiseClick(characterTab);
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } afterTabTarget && afterTabTarget.Id == loadedMain.Id &&
            editor.Text == settingText && editor.CaretIndex == settingCaret &&
            editor.SelectionStart == settingSelection && editor.SelectionLength == settingSelectionLength &&
            editMode.Text == "正在编辑设定",
            "switching the upper tab keeps the setting target, text, caret, and selection in the centre");
        RaiseClick(toolToggle);
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } afterCloseTarget && afterCloseTarget.Id == loadedMain.Id &&
            editor.Text == settingText && editor.CaretIndex == settingCaret &&
            editor.SelectionStart == settingSelection && editor.SelectionLength == settingSelectionLength &&
            editor.IsEnabled,
            "closing the right rail keeps the current setting and its caret/selection in the centre");
        RaiseClick(toolToggle);
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } afterOpenTarget && afterOpenTarget.Id == loadedMain.Id &&
            editor.Text == settingText && editor.CaretIndex == settingCaret &&
            editor.SelectionStart == settingSelection && editor.SelectionLength == settingSelectionLength &&
            settingsList.SelectedItem == loadedMain && chapters.SelectedItem == null,
            "reopening the rail keeps the setting target, text, caret, selection, and highlight");
        RaiseClick(settingsTab);
        Settle(window);

        chapters.SelectedItem = loadedOne;
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } currentChapter && currentChapter.Id == loadedOne.Id &&
            chapters.SelectedItem == loadedOne && settingsList.SelectedItem == null &&
            editMode.Text == "正在写章节",
            "clicking a chapter returns to it, clears the setting highlight, and shows 正在写章节");

        // Setting search covers title and body and never switches the edit target.
        settingSearch.Text = "北方雪原";
        Invoke(window, "ApplySettingSearch");
        Settle(window);
        Check(settingResults.Text == "找到 1 条设定",
            $"setting body search matches one entry ({settingResults.Text})");
        Check(editor.Text == loadedOne.Text && Field<Entry?>(window, "currentEntry") is { } kept &&
            kept.Id == loadedOne.Id, "setting search does not replace the chapter in the editor");
        Check(settingsList.Items.Cast<object>().OfType<CollectionViewGroup>()
                .All(group => group.Name?.ToString() == "设定·地点"),
            "only the matching setting group remains in the results");
        settingSearch.Text = "主角";
        Invoke(window, "ApplySettingSearch");
        Settle(window);
        Check(settingResults.Text == "找到 1 条设定" && settingsList.Items.Cast<object>()
            .OfType<CollectionViewGroup>().All(group => group.Name?.ToString() == "设定·角色"),
            "setting title search works as well");
        settingSearch.Text = "不存在的设定";
        Invoke(window, "ApplySettingSearch");
        Settle(window);
        Check(settingResults.Text == "找到 0 条设定" && settingsList.SelectedItem == null && chapters.SelectedItem == loadedOne,
            "a setting search with no hits keeps the chapter target");
        settingSearch.Clear();
        Invoke(window, "ApplySettingSearch");
        Settle(window);
        Check(settingResults.Text == "共 11 条设定", "clearing the setting search restores all settings");

        // Editing a setting saves before switching back to a chapter.
        settingsList.SelectedItem = loadedMain;
        Settle(window);
        editor.Focus();
        editor.AppendText("后来补写的身世。");
        string expectedSetting = editor.Text;
        chapters.SelectedItem = loadedTwo;
        Settle(window);
        var afterSwitch = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(afterSwitch.Entries.Single(entry => entry.Id == loadedMain.Id).Text == expectedSetting,
            "switching from a setting to a chapter saves the setting text first");
        settingsList.SelectedItem = loadedMain;
        Settle(window);
        Check(editor.Text == expectedSetting, "returning to the setting shows the saved text");

        // 返回章节 goes back to the last edited chapter, not merely the first.
        chapters.SelectedItem = loadedTwo;
        Settle(window);
        editor.Focus();
        editor.AppendText("返回目标章节。");
        String expectedTwo = editor.Text;
        settingsList.SelectedItem = loadedPlace;
        Settle(window);
        RaiseClick(backToChapter);
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } back && back.Id == loadedTwo.Id &&
            chapters.SelectedItem == loadedTwo && settingsList.SelectedItem == null,
            "返回章节 returns to the last edited chapter (第二章)");
        Check(editor.Text == expectedTwo && editMode.Text == "正在写章节",
            "返回章节 restores that chapter's saved text in the centre");

        // A book that never edited a chapter falls back to its first chapter.
        var fallback = OpenWindow(store);
        try
        {
            var loadedB = SelectBook(fallback, bookB.Id);
            Settle(fallback);
            var bSetting = loadedB.Entries.Single(entry => entry.Kind != "章节");
            var bChapter = loadedB.Entries.Single(entry => entry.Kind == "章节");
            Field<ListBox>(fallback, "settingsList").SelectedItem = bSetting;
            Settle(fallback);
            RaiseClick(Field<Button>(fallback, "backToChapter"));
            Settle(fallback);
            Check(Field<Entry?>(fallback, "currentEntry") is { } first && first.Id == bChapter.Id &&
                Field<ListBox>(fallback, "chapters").SelectedItem == bChapter,
                "with no edited chapter, 返回章节 chooses the first chapter");
        }
        finally
        {
            fallback.Close();
            Pump();
        }

        // A book with no chapters gets a clear prompt and stays put.
        lastNotice = null;
        SetField(window, "notice", new Action<string, string>((message, caption) =>
        {
            lastNotice = message;
            lastNoticeCaption = caption;
        }));
        var loadedC = SelectBook(window, bookC.Id);
        Settle(window);
        Check(Field<ListBox>(window, "chapters").Items.Count == 0 &&
            chapterResults.Text.Contains("还没有章节", StringComparison.Ordinal),
            "a book without chapters shows an empty chapter prompt");
        Check(settingResults.Text.Contains("还没有设定", StringComparison.Ordinal),
            "the right rail also shows an empty setting prompt");
        RaiseClick(backToChapter);
        Settle(window);
        Check(lastNotice != null && lastNotice.Contains("还没有章节", StringComparison.Ordinal) &&
            status.Text.Contains("还没有章节", StringComparison.Ordinal),
            "返回章节 on a chapterless book prompts clearly instead of failing silently");
        Check(mapHint.Text.Contains(bookC.Title, StringComparison.Ordinal),
            "the map empty state follows the newly selected book");

        // New setting uses the existing category/id storage and immediately saves.
        var loadedAgain = SelectBook(window, bookA.Id);
        Settle(window);
        var expectedCount = loadedAgain.Entries.Count(entry => entry.Kind != "章节") + 1;
        SetField(window, "ask", new Func<string, string, string?>((caption, initial) =>
            caption.Contains("分类", StringComparison.Ordinal) ? "世界观" : "王都史"));
        RaiseClick(newSetting);
        Settle(window);
        var created = loadedAgain.Entries.Last();
        Check(created.Kind == "设定·世界观" && created.Title == "王都史" &&
            Field<Entry?>(window, "currentEntry") is { } newCurrent && newCurrent.Id == created.Id &&
            settingsList.SelectedItem == created,
            "新建设定 stores 设定·世界观 in the right list and opens it in the centre");
        Check(editMode.Text == "正在编辑设定" && settingResults.Text == $"共 {expectedCount} 条设定",
            "the new setting is counted in the upper rail");
        editor.Focus();
        editor.AppendText("王都建于三百年前。");
        Invoke(window, "Save");
        Settle(window);
        var withNew = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        var savedNew = withNew.Entries.SingleOrDefault(entry => entry.Id == created.Id);
        Check(savedNew != null && savedNew.Kind == "设定·世界观" && savedNew.Title == "王都史" &&
            savedNew.Text == "王都建于三百年前。",
            "the new setting keeps its id, category, title, and text after saving");

        // Criterion 3: two books only ever show their own entries.
        chapterSearch.Text = "正文";
        Invoke(window, "ApplyChapterSearch");
        settingSearch.Text = "雪原";
        Invoke(window, "ApplySettingSearch");
        Settle(window);
        var loadedB2 = SelectBook(window, bookB.Id);
        Settle(window);
        Check(chapterSearch.Text.Length == 0 && settingSearch.Text.Length == 0 &&
            !Field<bool>(window, "chapterSearchActive") && !Field<bool>(window, "settingSearchActive"),
            "switching books clears both search boxes and their active state");
        Check(chapters.Items.OfType<Entry>().Count() == 1 &&
            chapters.Items.OfType<Entry>().All(entry => entry.Kind == "章节") &&
            settingsList.ItemsSource is ListCollectionView bView &&
            ReferenceEquals(bView.SourceCollection, loadedB2.Entries),
            "the second book lists only its own chapters and settings");
        Check(chapterResults.Text == "共 1 章" && settingResults.Text == "共 1 条设定",
            "results are recomputed for the newly selected book");
        Check(mapHint.Text.Contains(loadedB2.Title, StringComparison.Ordinal),
            "the map empty state matches the second book");
        chapterSearch.Text = "主角";
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        Check(chapters.Items.Count == 0 && chapterResults.Text == "找到 0 章",
            "the second book cannot find the first book's settings through chapter search");
        chapterSearch.Clear();
        Invoke(window, "ApplyChapterSearch");
        Settle(window);
        SelectBook(window, bookA.Id);
        Settle(window);
        Check(settingResults.Text == $"共 {expectedCount} 条设定",
            "switching back restores the first book's settings");
    }

    /// <summary>
    /// Drives the real knowledge-base window with mouse/keyboard-style input: types, fields,
    /// values, reference links, validation failures, rename safety, legacy settings as sources,
    /// and the unsaved-changes guard when switching books.
    /// </summary>
    private static void RunKnowledgeBaseChecks(WriterWindow window, BookStore store, Book bookA,
        Book bookB, Book bookC, Entry settingMain)
    {
        SetTools(window, true);
        SelectBook(window, bookC.Id);
        Settle(window);
        var knowledgeButton = Field<Button>(window, "knowledgeButton");
        var settingCardButton = Field<Button>(window, "settingCardButton");
        Check(knowledgeButton.IsEnabled, "knowledge entry is available for the selected book");

        RaiseClick(knowledgeButton);
        Settle(window);
        var kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("knowledge window did not open");
        Check(!KbField<FrameworkElement>(kb, "manageHost").IsVisible &&
            KbField<FrameworkElement>(kb, "navPane").IsVisible &&
            KbField<FrameworkElement>(kb, "contentHost").IsVisible,
            "knowledge base opens as a reading browser with type management hidden");
        Check(kb.Title.Contains(bookC.Title, StringComparison.Ordinal),
            "knowledge window is titled for the current book");
        Check(KbDraft(kb).Types.Count == 0 && KbDraft(kb).Cards.Count == 0,
            "a new book starts with an empty knowledge draft");
        Check(KbField<TextBlock>(kb, "statusText").Text.Contains("还没有", StringComparison.Ordinal) ||
            KbField<TextBlock>(kb, "summaryText").Text.Contains("0 个资料类型", StringComparison.Ordinal),
            "the empty knowledge base explains what to do");
        Check(Descendants<TextBlock>(kb).Any(block => block.IsVisible && block.Text == L.T("K.OverviewLead")) &&
            Descendants<TextBlock>(kb).Any(block => block.IsVisible && block.Text == L.T("K.OverviewEmpty")),
            "the first opening shows a short overview with guidance instead of an editor");

        var role = AddKbType(kb, "角色");
        var effect = AddKbType(kb, "效果");
        var soul = AddKbType(kb, "武魂");
        Check(KbDraft(kb).Types.Count == 3, "three material types can be created from blank");

        SelectKbType(kb, role);
        var level = AddKbField(kb, role, "魂力等级");
        SetKbKind(kb, 2);
        KbField<TextBox>(kb, "fieldUnit").Text = "级";
        KbField<TextBox>(kb, "fieldMin").Text = "0";
        KbField<TextBox>(kb, "fieldMax").Text = "99";
        KbField<TextBox>(kb, "fieldDecimals").Text = "1";
        SetKbClick(kb, "fieldRequired", true);
        var soulRef = AddKbField(kb, role, "武魂");
        SetKbKind(kb, 5);
        SetKbTarget(kb, soul);
        SetKbClick(kb, "fieldRequired", true);

        SelectKbType(kb, effect);
        var effectNote = AddKbField(kb, effect, "说明");
        SetKbKind(kb, 1);

        SelectKbType(kb, soul);
        var effectsRef = AddKbField(kb, soul, "附带效果");
        SetKbKind(kb, 5);
        SetKbTarget(kb, effect);
        SetKbClick(kb, "fieldMultiple", true);

        SelectKbType(kb, effect);
        var burst = AddKbCard(kb, "爆裂");
        SetKbValueText(kb, "说明", "火属性爆炸");
        var ice = AddKbCard(kb, "冰封");
        SetKbValueText(kb, "说明", "寒气冻结");
        var cardSearch = KbField<TextBox>(kb, "searchBox");
        var openBeforeSearch = KbField<KbCard>(kb, "selectedCard");
        cardSearch.Text = "爆";
        Settle(kb);
        Check(Descendants<Button>(kb).Any(button => button.IsVisible &&
                AutomationProperties.GetName(button) == "爆裂") &&
            !Descendants<Button>(kb).Any(button => button.IsVisible &&
                AutomationProperties.GetName(button) == "冰封"),
            "book-wide search narrows the tree to matching material");
        Check(KbField<KbCard>(kb, "selectedCard").Id == openBeforeSearch.Id,
            "searching the tree does not switch the card being read");
        RaiseClick(KbField<Button>(kb, "modeButton"));
        Settle(kb);
        Check(KbField<FrameworkElement>(kb, "fieldPane").IsVisible &&
            !KbField<FrameworkElement>(kb, "cardListPane").IsVisible,
            "manage types and fields opens as a separate view");
        RaiseClick(KbField<Button>(kb, "modeButton"));
        Settle(kb);
        Check(KbField<KbCard>(kb, "selectedCard").Id == openBeforeSearch.Id &&
            cardSearch.Text == "爆", "returning from management keeps the open card and search");
        cardSearch.Clear();
        Settle(kb);

        SelectKbType(kb, soul);
        var flameSoul = AddKbCard(kb, "赤炎");
        SetKbCheck(kb, "引用：爆裂", true);
        var frostSoul = AddKbCard(kb, "玄冰");
        SetKbCheck(kb, "引用：冰封", true);

        SelectKbType(kb, role);
        var lin = AddKbCard(kb, "林尘");
        SetKbValueText(kb, "魂力等级", "9.5");
        SetKbSingleReference(kb, "武魂", 1);
        var su = AddKbCard(kb, "苏晚");
        SetKbValueText(kb, "魂力等级", "3");
        SetKbSingleReference(kb, "武魂", 1);

        // Adding a field after values must keep every stored value, and reordering must not move values.
        SelectKbType(kb, role);
        var note = AddKbField(kb, role, "备注");
        SetKbKind(kb, 1);
        SelectKbCard(kb, "林尘");
        Check(KbValueBox(kb, "魂力等级").Text == "9.5",
            "adding a field preserves an existing number value");
        KbField<ListBox>(kb, "fieldList").SelectedItem = note;
        Settle(kb);
        int noteIndex = role.Fields.IndexOf(note);
        RaiseClick(KbField<Button>(kb, "fieldUp"));
        Settle(kb);
        Check(role.Fields.IndexOf(note) == noteIndex - 1,
            "field order can be changed without touching values");
        SelectKbCard(kb, "林尘");
        Check(KbValueBox(kb, "魂力等级").Text == "9.5",
            "reordering fields keeps the number value in place");

        // A dropdown and a boolean exercise the generic editors, including option rename.
        var cases = AddKbType(kb, "案件");
        SelectKbType(kb, cases);
        var statusField = AddKbField(kb, cases, "状态");
        SetKbKind(kb, 4);
        KbField<ListBox>(kb, "optionList").SelectedItem = statusField.Options[0];
        Settle(kb);
        KbField<TextBox>(kb, "optionName").Text = "未解";
        RaiseClick(KbField<Button>(kb, "renameOption"));
        KbField<TextBox>(kb, "optionName").Text = "侦破";
        RaiseClick(KbField<Button>(kb, "addOption"));
        Settle(kb);
        var closedField = AddKbField(kb, cases, "已结案");
        SetKbKind(kb, 3);
        var rainy = AddKbCard(kb, "雨夜案");
        SetKbComboIndex(kb, "字段值：状态", 1);
        SetKbComboIndex(kb, "字段值：已结案", 1);
        Guid unresolvedId = statusField.Options.Single(option => option.Label == "未解").Id;

        var current = Field<Book>(window, "currentBook");
        var path = store.PathFor(current);
        byte[] beforeSave = File.ReadAllBytes(path);
        RaiseClick(KbField<Button>(kb, "saveButton"));
        Settle(kb);
        Check(current.SchemaVersion == 2 && current.Knowledge != null,
            "the first knowledge save writes an explicit version 2");
        Check(store.LastUpgradeBackup != null && File.Exists(store.LastUpgradeBackup),
            "the first knowledge save keeps a pre-upgrade copy");
        var upgrade = BookStore.ReadBackup(store.LastUpgradeBackup!);
        Check(upgrade.SchemaVersion == 1 && upgrade.Knowledge == null &&
            upgrade.Entries.Count == 0, "the pre-upgrade copy is the untouched version 1 file");
        Check(!KbField<bool>(kb, "changed"),
            "a successful save clears the knowledge draft's dirty state");
        Check(KbField<TextBlock>(kb, "statusText").Text.StartsWith("已保存", StringComparison.Ordinal),
            "the knowledge window reports a successful save");

        Check(lin.Values.Single(value => value.FieldId == level.Id).Number == 9.5m &&
            su.Values.Single(value => value.FieldId == level.Id).Number == 3m,
            "two cards can share one referenced card with independent numbers");
        Check(lin.Values.Single(value => value.FieldId == soulRef.Id).References!.Single() == flameSoul.Id &&
            su.Values.Single(value => value.FieldId == soulRef.Id).References!.Single() == flameSoul.Id,
            "single references keep the same target on both cards");
        Check(flameSoul.Values.Single(value => value.FieldId == effectsRef.Id).References!.SequenceEqual(new[] { burst.Id }) &&
            frostSoul.Values.Single(value => value.FieldId == effectsRef.Id).References!.SequenceEqual(new[] { ice.Id }),
            "two referenced cards each link a different effect");
        Check(rainy.Values.Single(value => value.FieldId == statusField.Id).OptionId == unresolvedId &&
            rainy.Values.Single(value => value.FieldId == closedField.Id).Flag == true,
            "dropdown and boolean values are stored by stable ids");

        // Closing and reopening reloads the same ids and values from the book file.
        kb.Close();
        Settle(window);
        RaiseClick(knowledgeButton);
        Settle(window);
        kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("knowledge window did not reopen");
        var reopened = KbDraft(kb);
        Check(reopened.Types.Count == 4 && reopened.Cards.Count == 7,
            "reopening the knowledge window reloads all types and cards");
        Check(reopened.FindCard(lin.Id)?.Title == "林尘" &&
            reopened.ValueOf(reopened.FindCard(lin.Id)!, level.Id)?.Number == 9.5m,
            "reopened knowledge keeps card ids and decimal values");
        Check(reopened.FindCard(flameSoul.Id)?.Values.Single(value => value.FieldId == effectsRef.Id)
            .References!.Single() == burst.Id, "reopened knowledge keeps reference ids");

        var role2 = reopened.Types.Single(type => type.Id == role.Id);
        var level2 = role2.Fields.Single(field => field.Id == level.Id);
        var cases2 = reopened.Types.Single(type => type.Id == cases.Id);
        var status2 = cases2.Fields.Single(field => field.Id == statusField.Id);

        // Invalid input is refused, the window keeps the edit, and the file is not replaced.
        SelectKbType(kb, role2);
        SelectKbCard(kb, "林尘");
        KbValueBox(kb, "魂力等级").Text = "abc";
        Settle(kb);
        byte[] beforeFailure = File.ReadAllBytes(path);
        RaiseClick(KbField<Button>(kb, "saveButton"));
        Settle(kb);
        Check(KbField<TextBlock>(kb, "statusText").Text.Contains("不是有效数字", StringComparison.Ordinal),
            "an invalid number is explained in the window");
        Check(File.ReadAllBytes(path).SequenceEqual(beforeFailure) && KbValueBox(kb, "魂力等级").Text == "abc",
            "a failed knowledge save keeps the edit and leaves the old file byte-identical");
        KbValueBox(kb, "魂力等级").Text = "9.5";
        Settle(kb);

        // Lossy deletes are blocked with a concrete reason.
        SelectKbType(kb, role2);
        RaiseClick(KbField<Button>(kb, "deleteType"));
        Check(KbField<TextBlock>(kb, "statusText").Text.Contains("资料", StringComparison.Ordinal) &&
            KbDraft(kb).Types.Any(type => type.Id == role.Id),
            "deleting a type with cards is blocked and keeps the type");
        SelectKbField(kb, level.Id);
        RaiseClick(KbField<Button>(kb, "deleteField"));
        Check(KbField<TextBlock>(kb, "statusText").Text.Contains("字段", StringComparison.Ordinal) &&
            role2.Fields.Any(field => field.Id == level.Id),
            "deleting a used field is blocked and keeps the field and its value");

        // Renaming a type and an option keeps ids and links valid.
        KbField<TextBox>(kb, "typeName").Text = "修士";
        SelectKbType(kb, cases2);
        SelectKbField(kb, statusField.Id);
        KbField<ListBox>(kb, "optionList").SelectedItem =
            status2.Options.Single(option => option.Id == unresolvedId);
        Settle(kb);
        KbField<TextBox>(kb, "optionName").Text = "待查";
        RaiseClick(KbField<Button>(kb, "renameOption"));
        RaiseClick(KbField<Button>(kb, "saveButton"));
        Settle(kb);
        Check(KbField<TextBlock>(kb, "statusText").Text.StartsWith("已保存", StringComparison.Ordinal),
            "renames save without breaking references");

        var stored = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookC.Id);
        var storedRole = stored.Knowledge!.Types.Single(type => type.Id == role.Id);
        var storedLin = stored.Knowledge.FindCard(lin.Id)!;
        var storedRainy = stored.Knowledge.FindCard(rainy.Id)!;
        Check(storedRole.Name == "修士" && storedLin.TypeId == role.Id &&
            storedLin.Values.Single(value => value.FieldId == level.Id).Number == 9.5m,
            "renaming a type updates display text while card type ids and values stay intact");
        Check(storedRainy.Values.Single(value => value.FieldId == statusField.Id).OptionId == unresolvedId &&
            stored.Knowledge.Types.Single(type => type.Id == cases.Id).Fields
                .Single(field => field.Id == statusField.Id).Options
                .Single(option => option.Id == unresolvedId).Label == "待查",
            "renaming an option updates its label while the stored option id stays intact");

        kb.Close();
        Settle(window);

        // An existing legacy setting can seed a card, and its original text is not modified.
        var loadedA = SelectBook(window, bookA.Id);
        Settle(window);
        SetTools(window, true);
        RaiseClick(knowledgeButton);
        Settle(window);
        kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("book A knowledge window did not open");
        AddKbType(kb, "人物");
        RaiseClick(KbField<Button>(kb, "saveButton"));
        Settle(kb);
        kb.Close();
        Settle(window);
        RaiseClick(Field<Button>(window, "settingsTab"));
        Settle(window);
        var settingsList = Field<ListBox>(window, "settingsList");
        var loadedMain = loadedA.Entries.Single(entry => entry.Id == settingMain.Id);
        settingsList.SelectedItem = loadedMain;
        Settle(window);
        Check(settingCardButton.IsEnabled, "存为卡片 is enabled for a selected legacy setting");
        RaiseClick(settingCardButton);
        Settle(window);
        kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("setting card window did not open");
        var seeded = KbDraft(kb).Cards.SingleOrDefault(card =>
            card.Sources.Any(source => source.EntryId == settingMain.Id));
        Check(seeded != null && seeded.Title == loadedMain.Title && seeded.Notes == loadedMain.Text,
            "a legacy setting becomes a card draft with its current text as notes");
        var chapterA = loadedA.Entries.First(entry => entry.Kind == "章节");
        var sourceCombo = KbField<ComboBox>(kb, "sourceCombo");
        sourceCombo.SelectedItem = sourceCombo.Items.OfType<object>().First(item =>
            ((Entry)item.GetType().GetProperty("Entry")!.GetValue(item)!).Id == chapterA.Id);
        Settle(kb);
        RaiseClick(KbField<Button>(kb, "addSource"));
        Settle(kb);
        Check(seeded!.Sources.Any(source => source.EntryId == chapterA.Id),
            "a chapter of the current book can be linked as a card source");
        RaiseClick(KbField<Button>(kb, "saveButton"));
        Settle(kb);
        var storedA = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(storedA.Entries.Single(entry => entry.Id == settingMain.Id).Text == loadedMain.Text &&
            storedA.Entries.Single(entry => entry.Id == chapterA.Id).Text == chapterA.Text &&
            storedA.Knowledge!.Cards.Any(card => card.Sources.Any(source => source.EntryId == settingMain.Id)) &&
            storedA.Knowledge!.Cards.Any(card => card.Sources.Any(source => source.EntryId == chapterA.Id)),
            "linking a setting and a chapter records source snapshots without changing the original text");

        // Unsaved knowledge blocks a book switch and stays open.
        lastNotice = null;
        SetField(window, "notice", new Action<string, string>((message, caption) =>
        {
            lastNotice = message;
            lastNoticeCaption = caption;
        }));
        KbField<TextBox>(kb, "typeName").Text += "未保存";
        Settle(kb);
        var shelf = Field<ListBox>(window, "shelf");
        var bookBBefore = shelf.Items.OfType<Book>().Single(book => book.Id == bookB.Id);
        var stillA = Field<Book>(window, "currentBook");
        shelf.SelectedItem = bookBBefore;
        Settle(window);
        Check(ReferenceEquals(Field<Book>(window, "currentBook"), stillA) &&
            ReferenceEquals(shelf.SelectedItem, stillA) && KnowledgeWindow(window) != null &&
            lastNotice != null && lastNotice.Contains("未保存", StringComparison.Ordinal),
            "switching books with an unsaved knowledge draft is refused with a clear notice");
        lastNotice = null;
        Invoke(window, "RestoreBook");
        Check(lastNotice?.Contains("未保存", StringComparison.Ordinal) == true &&
            ReferenceEquals(KnowledgeWindow(window), kb),
            "restore is blocked before replacing files while a knowledge draft is unsaved");
        var discardProperty = typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.NonPublic)!;
        discardProperty.SetValue(kb, new Func<bool>(() => false));
        kb.Close();
        Settle(window);
        Check(ReferenceEquals(KnowledgeWindow(window), kb) && kb.IsVisible,
            "declining discard keeps the unsaved knowledge editor open");
        discardProperty.SetValue(kb, new Func<bool>(() => true));
        kb.Close();
        Settle(window);
        var afterDiscard = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(afterDiscard.Knowledge!.Types.All(type => !type.Name.Contains("未保存", StringComparison.Ordinal)),
            "closing an unsaved knowledge draft discards only the draft");
    }

    /// <summary>Exercises the wiki reading page: dense properties, references, history, search, and flow layout.</summary>
    private static void RunWikiReadingChecks(string root)
    {
        string directory = Path.Combine(root, "wiki-data");
        Directory.CreateDirectory(directory);
        var chapter = new Entry
        {
            Kind = "章节",
            Title = "第一章 潮声",
            Text = "潮声从灯塔下面传上来，像有人在数着台阶。"
        };
        var chapterTwo = new Entry
        {
            Kind = "章节",
            Title = "第二章 退潮",
            Text = "退潮以后，石阶上留下了一层盐。"
        };
        var role = new KbType { Name = "角色", Description = "本书的虚构人物" };
        var place = new KbType { Name = "地点", Description = "本书的虚构地点" };
        var age = new KbField { Name = "年龄", Kind = KbFieldKind.Number, Unit = "岁", Min = 0, Max = 300, Decimals = 0 };
        var alive = new KbField { Name = "仍在世", Kind = KbFieldKind.Boolean };
        var faction = new KbField { Name = "阵营", Kind = KbFieldKind.SingleLine };
        var stance = new KbField
        {
            Name = "立场", Kind = KbFieldKind.Choice,
            Options =
            {
                new KbOption { Label = "守灯" },
                new KbOption { Label = "离港" },
                new KbOption { Label = "观望" }
            }
        };
        var bond = new KbField
        {
            Name = "同伴", Kind = KbFieldKind.Reference, Multiple = true, TargetTypeId = role.Id
        };
        var origin = new KbField
        {
            Name = "故乡", Kind = KbFieldKind.Reference, TargetTypeId = place.Id
        };
        var bio = new KbField { Name = "简介", Kind = KbFieldKind.Multiline };
        role.Fields.AddRange(new[] { age, alive, faction, stance, bond, origin, bio });
        for (int i = 0; i < 25; i++)
            role.Fields.Add(new KbField { Name = $"补充资料{i + 1:00}", Kind = KbFieldKind.SingleLine });
        var climate = new KbField { Name = "气候", Kind = KbFieldKind.SingleLine };
        place.Fields.Add(climate);
        string longTitle = "潮汐灯塔下守着最后一盏灯的守夜人";
        string longNotes = string.Join("\n", Enumerable.Range(1, 40).Select(index =>
            $"第{index}行：潮声沿着石阶往上，记录里刻意保留的换行不会被合并。"));
        var keeper = new KbCard
        {
            TypeId = role.Id,
            Title = longTitle,
            Notes = longNotes,
            Sources =
            {
                new KbSource
                {
                    EntryId = chapter.Id, Kind = chapter.Kind, Title = chapter.Title, Text = chapter.Text
                }
            },
            Values =
            {
                new KbValue { FieldId = age.Id, Number = 31 },
                new KbValue { FieldId = alive.Id, Flag = true },
                new KbValue { FieldId = faction.Id, Text = "潮汐会" },
                new KbValue { FieldId = stance.Id, OptionId = stance.Options[0].Id },
                new KbValue { FieldId = bio.Id, Text = "在灯塔下长大。\n负责记录每一次潮汐。" },
                new KbValue { FieldId = role.Fields[7].Id, Text = "" }
            }
        };
        var silent = new KbCard
        {
            TypeId = role.Id,
            Title = "岚",
            Values =
            {
                new KbValue { FieldId = age.Id, Number = 0 },
                new KbValue { FieldId = alive.Id, Flag = false },
                new KbValue { FieldId = faction.Id, Text = "无" }
            }
        };
        keeper.Values.Add(new KbValue { FieldId = bond.Id, References = new List<Guid> { silent.Id } });
        var harbour = new KbCard
        {
            TypeId = place.Id,
            Title = "雾港",
            Notes = "潮声整天不散，旧码头只剩一排系船柱。",
            Values = { new KbValue { FieldId = climate.Id, Text = "湿冷多雾" } },
            Sources =
            {
                new KbSource
                {
                    EntryId = chapter.Id, Kind = chapter.Kind, Title = chapter.Title, Text = chapter.Text
                }
            }
        };
        keeper.Values.Add(new KbValue { FieldId = origin.Id, References = new List<Guid> { harbour.Id } });
        var book = new Book
        {
            Title = "维基测试·潮汐档案",
            Entries = { chapter, chapterTwo },
            Knowledge = new KnowledgeBase
            {
                Types = { role, place },
                Cards = { keeper, silent, harbour }
            }
        };
        var store = new BookStore(directory);
        store.Save(book);

        var window = OpenWindow(store);
        try
        {
            var loaded = window.ShelfBooks().First();
            SelectBook(window, loaded.Id);
            Settle(window);
            SetTools(window, true);
            string path = store.PathFor(loaded);
            byte[] beforeBrowsing = File.ReadAllBytes(path);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            var kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("wiki window did not open");
            kb.Width = 1180;
            kb.Height = 760;
            Settle(kb);

            Check(Descendants<TextBlock>(kb).Any(block => block.IsVisible && block.Text == L.T("K.OverviewTypes")),
                "a non-empty library first shows type tiles instead of opening a random card");
            KbOpenCard(kb, longTitle);
            var search = KbField<TextBox>(kb, "searchBox");
            Check(!Descendants<TextBox>(kb).Any(box => box.IsVisible && box != search),
                "the default wiki page shows no editable property text box");
            Check(KbField<bool>(kb, "readingHasAside"),
                "a wide default window keeps the relation and source aside beside the article");
            var articleText = Descendants<TextBlock>(kb).Where(block => block.IsVisible)
                .Select(block => block.Text).ToList();
            Check(articleText.Any(text => text.Contains("31 岁", StringComparison.Ordinal)) &&
                articleText.Contains("守灯") && articleText.Contains("潮汐会"),
                "filled properties render numbers with units, choice labels, and author text");
            Check(Descendants<TextBlock>(kb).Any(block => block.IsVisible && block.Text == longNotes),
                "multi-line notes keep their original line breaks");
            Check(Descendants<TextBlock>(kb).Any(block => block.IsVisible &&
                    block.Text == "在灯塔下长大。\n负责记录每一次潮汐。"),
                "multi-line field values keep their original line breaks");
            var notesBlock = Descendants<TextBlock>(kb).First(block => block.Text == longNotes);
            var copyItem = notesBlock.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault();
            Check(copyItem != null && Equals(copyItem.Header, L.T("K.Copy")),
                "reading notes expose a copy command");
            copyItem?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(Clipboard.ContainsText() && Clipboard.GetText() == longNotes,
                "copying a multi-line value puts the complete text on the clipboard");

            var treeRow = Descendants<Button>(kb).First(button =>
                AutomationProperties.GetName(button) == longTitle);
            Check(Equals(treeRow.ToolTip, longTitle) &&
                Descendants<TextBlock>(treeRow).Any(block => block.TextTrimming == TextTrimming.CharacterEllipsis),
                "a long card title is ellipsised in the tree and keeps the full title in a tooltip");

            var unfilled = Descendants<Expander>(kb).First(expander =>
                expander.Header?.ToString()?.Contains("25", StringComparison.Ordinal) == true);
            Check(unfilled.IsExpanded == false, "unfilled properties start collapsed behind a count");
            unfilled.IsExpanded = true;
            Settle(kb);
            Check(Descendants<TextBlock>(kb).Any(block => block.Text == "补充资料25" && block.IsVisible),
                "expanding the unfilled group reveals all remaining fields");

            Check(Descendants<Button>(kb).Any(button => AutomationProperties.GetName(button) == "打开资料「岚」"),
                "a single reference is rendered as a link to its target card");

            KbOpenCard(kb, "岚");
            var silentText = Descendants<TextBlock>(kb).Where(block => block.IsVisible)
                .Select(block => block.Text).ToList();
            Check(silentText.Any(text => text.Contains("0 岁", StringComparison.Ordinal)) &&
                silentText.Contains("否"),
                "a stored zero and false are shown instead of looking unfilled");

            RaiseClick(KbField<Button>(kb, "backButton"));
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Title == longTitle,
                "back restores the previously read card by its stable id");
            var scroll = KbField<ScrollViewer>(kb, "readingScroll");
            scroll.ScrollToVerticalOffset(120);
            Settle(kb);
            double remembered = scroll.VerticalOffset;
            Check(remembered > 50, "the wiki article is long enough to scroll");
            var link = Descendants<Button>(kb).First(button =>
                AutomationProperties.GetName(button) == "打开资料「岚」");
            RaiseClick(link);
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Title == "岚",
                "clicking a reference opens the target by card id");
            RaiseClick(KbField<Button>(kb, "backButton"));
            Settle(kb);
            Settle(kb);
            scroll = KbField<ScrollViewer>(kb, "readingScroll");
            Check(Math.Abs(scroll.VerticalOffset - remembered) <= 4,
                $"back restores the reading scroll position (expected {remembered:F1}, actual {scroll.VerticalOffset:F1})");
            RaiseClick(KbField<Button>(kb, "forwardButton"));
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Title == "岚",
                "forward returns to the card visited after it");

            var beforeSearch = KbField<KbCard>(kb, "selectedCard");
            search.Text = "潮声";
            Settle(kb);
            var hit = Descendants<Button>(kb).First(button =>
                AutomationProperties.GetName(button) == "雾港");
            Check(hit.IsVisible && Descendants<TextBlock>(hit).Any(block => block.Text.Contains("地点")),
                "cross-type search shows the owning type on each hit");
            Check(KbField<KbCard>(kb, "selectedCard").Id == beforeSearch.Id,
                "search does not change the card being read");
            RaiseClick(hit);
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Title == "雾港" &&
                KbField<KbType>(kb, "selectedType").Name == "地点",
                "clicking a cross-type hit opens that card and its type");
            search.Clear();
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Title == "雾港" &&
                Descendants<Button>(kb).Any(button => AutomationProperties.GetName(button) == "岚" && button.IsVisible),
                "clearing search restores the expanded tree without changing the reading card");

            kb.Width = 900;
            kb.Height = 600;
            Settle(kb);
            Check(!KbField<bool>(kb, "readingHasAside"),
                "at 900×600 the relation and source block moves below the article instead of covering it");
            var readingLayout = KbField<Grid>(kb, "readingLayout");
            Check(readingLayout.ColumnDefinitions.Count == 2 &&
                readingLayout.ColumnDefinitions[1].Width.Value == 0,
                "the narrow layout reserves no overlay column for the aside");

            KbOpenCard(kb, longTitle);
            RaiseClick(KbField<Button>(kb, "editButton"));
            Settle(kb);
            var notesBox = KbField<TextBox>(kb, "cardNotes");
            notesBox.Text += "\n编辑中的新行";
            Settle(kb);
            RaiseClick(KbField<Button>(kb, "modeButton"));
            Settle(kb);
            Check(KbField<bool>(kb, "changed") &&
                KbDraft(kb).FindCard(keeper.Id)!.Notes.EndsWith("编辑中的新行", StringComparison.Ordinal),
                "leaving the editor for type management collects the pending input into the draft");
            RaiseClick(KbField<Button>(kb, "modeButton"));
            Settle(kb);
            Check(KbField<KbCard>(kb, "selectedCard").Id == keeper.Id &&
                Descendants<TextBlock>(kb).Any(block => block.IsVisible &&
                    block.Text.EndsWith("编辑中的新行", StringComparison.Ordinal)),
                "returning from management restores the same card and shows the unsaved draft");

            byte[] afterBrowsing = File.ReadAllBytes(path);
            Check(afterBrowsing.SequenceEqual(beforeBrowsing),
                "browsing, searching, history, and editing the draft never write the book file");

            kb.Width = 1180;
            kb.Height = 760;
            Settle(kb);
            var sourceGroup = Descendants<Expander>(kb).First(expander =>
                expander.Header?.ToString()?.Contains(chapter.Title, StringComparison.Ordinal) == true);
            sourceGroup.IsExpanded = true;
            Settle(kb);
            var openSource = Descendants<Button>(kb).First(button =>
                AutomationProperties.GetName(button) == L.T("K.OpenSource"));
            RaiseClick(openSource);
            Settle(kb);
            Check(Field<Entry>(window, "currentEntry").Id == chapter.Id,
                "opening a source chapter reuses the main editor's guarded switch");

            var chapters = Field<ListBox>(window, "chapters");
            chapters.SelectedItem = chapters.Items.OfType<Entry>().First(entry => entry.Id == chapterTwo.Id);
            Settle(window);
            var editor = Field<TextBox>(window, "editor");
            string originalChapterText = editor.Text;
            editor.Text = originalChapterText + "\n未保存的正文改动";
            Settle(window);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                RaiseClick(Descendants<Button>(kb).First(button =>
                    AutomationProperties.GetName(button) == L.T("K.OpenSource")));
                Settle(kb);
            }
            Check(Field<Entry>(window, "currentEntry").Id == chapterTwo.Id,
                "a failed chapter save blocks opening the source and keeps the editor on its chapter");
            editor.Text = originalChapterText;
            Settle(window);
            Invoke(window, "Save");
            Settle(window);

            typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(kb, (Func<bool>)(() => true));
            kb.Close();
            Settle(window);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void KbOpenCard(KnowledgeBaseWindow window, string title)
    {
        var card = KbDraft(window).Cards.Single(candidate => candidate.Title == title);
        typeof(KnowledgeBaseWindow).GetMethod("OpenCard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, new object[] { card.Id });
        Settle(window);
    }

    /// <summary>Saves across book switches, and keeps the original entry when a save fails.</summary>
    private static void RunBookSwitchAndFailureChecks(WriterWindow window, BookStore store, Book bookA,
        Book bookB, Entry chapterOne, Entry chapterTwo, Entry settingMain)
    {
        var shelf = Field<ListBox>(window, "shelf");
        var chapters = Field<ListBox>(window, "chapters");
        var settingsList = Field<ListBox>(window, "settingsList");
        var editor = Field<TextBox>(window, "editor");
        var status = Field<TextBlock>(window, "status");

        var loadedA = SelectBook(window, bookA.Id);
        Settle(window);
        var loadedOne = loadedA.Entries.Single(entry => entry.Id == chapterOne.Id);
        var loadedMain = loadedA.Entries.Single(entry => entry.Id == settingMain.Id);
        chapters.SelectedItem = loadedOne;
        Settle(window);
        editor.Focus();
        editor.AppendText("切书前必须保存。");
        string expected = editor.Text;
        SelectBook(window, bookB.Id);
        Settle(window);
        var reloaded = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(reloaded.Entries.Single(entry => entry.Id == loadedOne.Id).Text == expected,
            "switching books saves the current chapter first");

        // Lock the file so the atomic replace fails, then try to switch to a setting.
        SelectBook(window, bookA.Id);
        Settle(window);
        chapters.SelectedItem = loadedOne;
        Settle(window);
        editor.Focus();
        editor.AppendText("锁定时写入。");
        string lockedText = editor.Text;
        using (var lockFile = new FileStream(store.PathFor(loadedA), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Invoke(window, "Save");
            Settle(window);
            Check(Field<bool>(window, "dirty") && status.Text.StartsWith("保存失败", StringComparison.Ordinal),
                "a failed save is reported and keeps the pending state");
            settingsList.SelectedItem = loadedMain;
            Settle(window);
            Check(Field<Entry?>(window, "currentEntry") is { } still && still.Id == loadedOne.Id &&
                chapters.SelectedItem == loadedOne && settingsList.SelectedItem == null,
                "on save failure the window stays on the original chapter");
            Check(editor.Text == lockedText && Field<bool>(window, "dirty"),
                "the locked text is kept in the editor so nothing is lost");
        }
        settingsList.SelectedItem = loadedMain;
        Settle(window);
        Check(Field<Entry?>(window, "currentEntry") is { } switched && switched.Id == loadedMain.Id &&
            Field<bool>(window, "dirty") == false,
            "after the file is writable, the same switch saves and opens the setting");
        var unlocked = new BookStore(store.Root).Load(new()).Single(book => book.Id == bookA.Id);
        Check(unlocked.Entries.Single(entry => entry.Id == loadedOne.Id).Text == lockedText,
            "the retried save wrote the locked text");
    }

    /// <summary>Criterion 3: close and reopen with the same data directory and ids.</summary>
    private static void RunReopenChecks(BookStore store, Book bookA, Entry settingMain)
    {
        var reopen = OpenWindow(new BookStore(store.Root));
        try
        {
            var loadedA = reopen.ShelfBooks().Single(book => book.Id == bookA.Id);
            SelectBook(reopen, bookA.Id);
            SetTools(reopen, true);
            Settle(reopen);
            var settingsList = Field<ListBox>(reopen, "settingsList");
            var loadedMain = loadedA.Entries.Single(entry => entry.Id == settingMain.Id);
            Check(loadedMain.Kind == "设定·角色" && loadedMain.Text.Contains("后来补写的身世", StringComparison.Ordinal),
                "reopening keeps the existing setting category, id, and edited text");
            settingsList.SelectedItem = loadedMain;
            Settle(reopen);
            Check(Field<TextBox>(reopen, "editor").Text == loadedMain.Text &&
                Field<TextBlock>(reopen, "editMode").Text == "正在编辑设定",
                "a reopened window can select and edit that setting in the right rail");
            var created = loadedA.Entries.Single(entry => entry.Kind == "设定·世界观");
            Check(created.Id != Guid.Empty && created.Title == "王都史",
                "the newly created setting survives a new window with its id intact");
        }
        finally
        {
            reopen.Close();
            Pump();
        }
    }

    /// <summary>Criterion 3/5: no book selected -> disabled actions and clear prompts.</summary>
    private static void RunPixelAssetChecks()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-data", "assets-window-" + Guid.NewGuid().ToString("N"));
        var store = new BookStore(root);
        var type = new KbType { Name = "地点" };
        var card = new KbCard { TypeId = type.Id, Title = "潮村" };
        var book = new Book { Title = "像素素材·潮村" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "潮声。" });
        book.Knowledge = new KnowledgeBase();
        book.Knowledge.Types.Add(type);
        book.Knowledge.Cards.Add(card);
        var map = book.EnsureMap();
        map.Markers.Add(new MapMarker { Name = "旧码头", Kind = MapMarkerKind.Port, X = .2, Y = .2, CardId = card.Id });
        store.Save(book);

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, book.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "editMapButton"));
            Settle(window);
            var editor = Field<MapEditorWindow?>(window, "mapEditor");
            if (editor == null) { Check(false, "the map editor opens for pixel asset checks"); return; }
            Settle(editor);
            var surface = EditorField<MapSurface>(editor, "surface");
            var draft = EditorField<NovelMap>(editor, "draft");
            var status = EditorField<TextBlock>(editor, "statusText");

            var assetButtons = Descendants<Button>(editor).Where(button => button.Content is Image).ToList();
            Check(assetButtons.Count == 9 && assetButtons.All(button => ((Image)button.Content).Width == 30),
                "the editor shows nine nearest-neighbour pixel asset thumbnails");
            editor.Width = 760;
            editor.Height = 520;
            Settle(editor);
            bool assetsInside = assetButtons.All(button =>
            {
                Rect bounds = button.TransformToAncestor(editor)
                    .TransformBounds(new Rect(0, 0, button.ActualWidth, button.ActualHeight));
                return bounds.Left >= 0 && bounds.Right <= editor.ActualWidth &&
                    bounds.Top >= 0 && bounds.Bottom <= editor.ActualHeight;
            });
            Check(assetsInside, "all nine asset buttons stay reachable at 760×520");
            editor.Width = 960;
            editor.Height = 700;
            Settle(editor);
            var villageButton = assetButtons.First(button =>
                AutomationProperties.GetName(button).Contains(L.T("Asset.Village"), StringComparison.Ordinal));
            var cityButton = assetButtons.First(button =>
                AutomationProperties.GetName(button).Contains(L.T("Asset.City"), StringComparison.Ordinal));
            var lakeButton = assetButtons.First(button =>
                AutomationProperties.GetName(button).Contains(L.T("Asset.Lake"), StringComparison.Ordinal));

            RaiseClick(villageButton);
            Settle(editor);
            Check(surface.ArmedAsset?.Id == "village" && status.Text.Contains("已选择", StringComparison.Ordinal),
                "clicking an asset arms it for placement and explains the next click");
            RaiseClick(villageButton);
            Settle(editor);
            Check(surface.ArmedAsset == null, "clicking the armed asset again cancels placement");

            RaiseClick(villageButton);
            var plot = (Rect)InvokeOn(surface, "PlotRect")!;
            Point centre = new(plot.Left + plot.Width * .5, plot.Top + plot.Height * .5);
            int before = draft.Markers.Count;
            InvokeOn(surface, "PlaceAssetAt", centre, MapAssets.Find("village")!, 0);
            Settle(editor);
            var placed = draft.Markers.Last();
            Check(draft.Markers.Count == before + 1 && placed.Kind == MapMarkerKind.Village &&
                Math.Abs(placed.X - .5) < .02 && Math.Abs(placed.Y - .5) < .02,
                "a place asset adds one ordinary marker at the clicked normalised coordinates");

            Point lower = new(plot.Left + plot.Width * .35, plot.Top + plot.Height * .7);
            surface.PreviewAsset("city", lower);
            Check(draft.Markers.Count == before + 1,
                "dragging an asset over the map previews it without adding a marker");
            surface.DropAsset("city", lower);
            Settle(editor);
            Check(draft.Markers.Count == before + 2 && draft.Markers.Last().Kind == MapMarkerKind.City,
                "dropping an asset adds exactly one marker at the drop point");
            bool placeOutside = (bool)InvokeOn(surface, "PlaceAssetAt",
                new Point(plot.Left - 40, plot.Top - 40), MapAssets.Find("village")!, 0)!;
            Check(!placeOutside && draft.Markers.Count == before + 2 &&
                status.Text.Contains("超出", StringComparison.Ordinal),
                "a place asset dropped outside the drawing area is rejected instead of clamping a marker");

            RaiseClick(EditorField<Button>(editor, "terrainModeButton"));
            Settle(editor);
            Check(draft.Terrain != null && surface.SelectedTerrainId != null,
                "switching to terrain mode creates the editable layer and selects a definition");
            var terrain = draft.Terrain!;
            var beforeCells = terrain.Cells.ToArray();
            int undoBefore = surface.History.UndoCount;
            surface.PreviewAsset("lake", centre);
            Check(terrain.Cells.SequenceEqual(beforeCells) && surface.History.UndoCount == undoBefore,
                "previewing a terrain stamp paints nothing until it is dropped");
            RaiseClick(lakeButton);
            Settle(editor);
            Check(surface.ArmedAsset?.Id == "lake" && surface.TerrainMode,
                "a stamp can be armed while the terrain layer is active");
            Check(surface.DropAsset("lake", centre),
                "dropping an armed stamp stamps it through the same path as a drag");
            Settle(editor);
            int stamped = terrain.Cells.Count(cell => cell == surface.SelectedTerrainId);
            Check(stamped >= 60 && surface.History.UndoCount == undoBefore + 1,
                "a water stamp paints its mask as one undoable edit");
            surface.UndoTerrain();
            Settle(editor);
            Check(terrain.Cells.SequenceEqual(beforeCells) && surface.History.UndoCount == undoBefore,
                "undoing a stamp restores every cell it covered");

            RaiseClick(EditorField<Button>(editor, "rotateAssetButton"));
            Settle(editor);
            Check(surface.AssetRotation == 1 && status.Text.Contains("90", StringComparison.Ordinal),
                "the rotate action turns the next stamp by ninety degrees");
            RaiseClick(EditorField<Button>(editor, "rotateAssetButton"));
            RaiseClick(EditorField<Button>(editor, "rotateAssetButton"));
            Settle(editor);
            Check(surface.AssetRotation == 3, "four rotation steps wrap around");
            InvokeOn(surface, "PlaceAssetAt", centre, MapAssets.Find("river-bend")!, 3);
            Settle(editor);
            Check(surface.History.UndoCount == undoBefore + 1,
                "a rotated stamp is still a single undoable operation");

            int undoStable = surface.History.UndoCount;
            bool outside = (bool)InvokeOn(surface, "PlaceAssetAt",
                new Point(plot.Left - 80, plot.Top - 80), MapAssets.Find("lake")!, 0)!;
            Check(!outside && surface.History.UndoCount == undoStable &&
                status.Text.Contains("超出", StringComparison.Ordinal),
                "a stamp dropped completely outside the terrain is rejected with a clear status");

            surface.ArmedAsset = null;
            RaiseClick(EditorField<Button>(editor, "saveButton"));
            Pump();
            var saved = new BookStore(root).Load(new()).Single(loaded => loaded.Id == book.Id);
            Check(saved.Map != null && saved.Map.Markers.Count == 3 &&
                saved.Map.Markers.Any(marker => marker.Kind == MapMarkerKind.City) &&
                saved.Map.Markers.Single(marker => marker.Name == "旧码头").CardId == card.Id,
                "pixel placements save as ordinary markers and keep the existing card link");
            string json = File.ReadAllText(Path.Combine(root, book.Id.ToString("N") + ".json"));
            Check(!json.Contains("village", StringComparison.OrdinalIgnoreCase) &&
                !json.Contains(root, StringComparison.OrdinalIgnoreCase),
                "book JSON stores no asset file path or external texture reference");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static object? InvokeOn(object target, string name, params object?[] args) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(target, args);

    private static void RunNoBookChecks(string root)
    {
        var emptyStore = new BookStore(Path.Combine(root, "no-books"));
        var window = OpenWindow(emptyStore);
        try
        {
            var shelf = Field<ListBox>(window, "shelf");
            var editor = Field<TextBox>(window, "editor");
            var mapHint = Field<TextBlock>(window, "mapHint");
            var settingsResults = Field<TextBlock>(window, "settingResults");
            var newSetting = Field<Button>(window, "newSetting");
            var backToChapter = Field<Button>(window, "backToChapter");
            Check(shelf.Items.Count == 0, "an empty data directory shows an empty bookshelf");
            SetTools(window, true);
            Settle(window);
            Check(!editor.IsEnabled && Field<Button>(window, "toolToggle").IsVisible,
                "with no book the editor is disabled but the rail still opens");
            Check(!newSetting.IsEnabled && !backToChapter.IsEnabled,
                "新建设定 and 返回章节 are disabled without a book");
            Check(settingsResults.Text.Contains("请先在左侧选择一本小说", StringComparison.Ordinal),
                "the upper rail asks the user to pick a book first");
            Check(mapHint.Text.Contains("尚未选择小说", StringComparison.Ordinal),
                "the map empty state asks the user to pick a book first");
            lastNotice = null;
            SetField(window, "notice", new Action<string, string>((message, caption) =>
            {
                lastNotice = message;
                lastNoticeCaption = caption;
            }));
            Invoke(window, "NewSetting");
            Check(lastNotice != null && lastNotice.Contains("请先选择一本小说", StringComparison.Ordinal),
                "新建设定 without a book explains what to do");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    /// <summary>A: shelf delete confirmation, local trash, restore, last-book state, and autosave race.</summary>
    private static void RunDeleteChecks(string root)
    {
        var dataRoot = Path.Combine(root, "delete-window");
        var trashRoot = Path.Combine(root, "delete-window-trash");
        var store = new BookStore(dataRoot, trashRoot);
        var books = new List<Book>();
        for (int i = 1; i <= 3; i++)
        {
            var book = new Book
            {
                Title = "删除窗口·" + i,
                Entries =
                {
                    new Entry { Kind = "章节", Title = "第" + i + "章", Text = "正文" + i },
                    new Entry { Kind = "设定·角色", Title = "角色" + i, Text = "设定" + i }
                }
            };
            store.Save(book);
            books.Add(book);
        }

        var window = OpenWindow(store);
        try
        {
            var shelf = Field<ListBox>(window, "shelf");
            var editor = Field<TextBox>(window, "editor");
            var status = Field<TextBlock>(window, "status");
            lastNotice = null;
            SetField(window, "notice", new Action<string, string>((message, caption) =>
            {
                lastNotice = message;
                lastNoticeCaption = caption;
            }));
            bool allow = false;
            Book? asked = null;
            SetField(window, "confirmDelete", new Func<Book, bool>(book => { asked = book; return allow; }));

            SelectBook(window, books[0].Id);
            allow = false;
            Invoke(window, "DeleteCurrentBook");
            Check(asked?.Id == books[0].Id && shelf.Items.Count == 3 && File.Exists(store.PathFor(books[0])) &&
                store.ListTrash().Count == 0,
                "declining the delete dialog keeps the book on the shelf and out of the trash");

            var dialog = CreateDeleteDialog(books[0], 1);
            var cancel = ObjectField<Button>(dialog, "cancelButton");
            var confirm = ObjectField<Button>(dialog, "deleteButton");
            var message = ObjectField<TextBlock>(dialog, "message");
            Check(cancel.IsDefault && cancel.IsCancel && !confirm.IsDefault &&
                message.Text.Contains(books[0].Title, StringComparison.Ordinal) &&
                message.Text.Contains("1 章", StringComparison.Ordinal),
                "the delete dialog defaults to cancel and names the book and chapter count");
            dialog.Close();
            Pump();

            allow = true;
            editor.Text = "删除前的草稿文字";
            Settle(window);
            Invoke(window, "DeleteCurrentBook");
            Wait(750);
            var firstTrash = store.ListTrash();
            Check(shelf.Items.Count == 2 && !File.Exists(store.PathFor(books[0])) &&
                firstTrash.Count == 1 && firstTrash[0].BookId == books[0].Id,
                "a deleted book leaves the shelf and a late autosave does not write it back");
            Check(Field<Book>(window, "currentBook")?.Id == books[1].Id && status.Text.Contains("已移入回收站", StringComparison.Ordinal),
                "after deleting, the next book is selected and the status names the trash move");

            FileStream? held = null;
            SetField(window, "confirmDelete", new Func<Book, bool>(book =>
            {
                held = new FileStream(store.PathFor(book), FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }));
            SelectBook(window, books[1].Id);
            editor.Text = "锁定时不能丢的草稿";
            Settle(window);
            Invoke(window, "DeleteCurrentBook");
            Check(held != null && shelf.Items.Count == 2 && File.Exists(store.PathFor(books[1])) &&
                Field<Book>(window, "currentBook")?.Id == books[1].Id,
                "a move that fails keeps the book selected on the shelf");
            Check(lastNotice?.Contains("删除失败", StringComparison.Ordinal) == true &&
                editor.Text == "锁定时不能丢的草稿",
                "a failed delete explains itself and keeps the manuscript draft in the editor");
            held?.Dispose();
            Pump();

            SetField(window, "confirmDelete", new Func<Book, bool>(_ => true));
            lastNotice = null;
            Invoke(window, "DeleteCurrentBook");
            Check(shelf.Items.Count == 1 && Field<Book>(window, "currentBook")?.Id == books[2].Id &&
                status.Text.Contains("已移入回收站", StringComparison.Ordinal),
                "retrying after the lock is released deletes the book");
            Invoke(window, "DeleteCurrentBook");
            Check(shelf.Items.Count == 0 && Field<Book>(window, "currentBook") == null &&
                !editor.IsEnabled && !Field<TextBox>(window, "title").IsEnabled &&
                Field<Button>(window, "newChapter").IsEnabled == false,
                "deleting the last book leaves a complete empty state");

            Invoke(window, "OpenTrash");
            Pump();
            var trash = Field<Window?>(window, "trashWindow");
            Check(trash is { IsVisible: true }, "the trash window opens from the more menu");
            var trashList = ObjectField<ListBox>(trash!, "list");
            var restore = ObjectField<Button>(trash!, "restoreButton");
            for (int i = 0; i < 3; i++)
            {
                trashList.SelectedIndex = 0;
                Settle(trash!);
                RaiseClick(restore);
                Settle(trash!);
            }
            Check(shelf.Items.Count == 3 && ObjectField<List<TrashEntry>>(trash!, "entries").Count == 0 &&
                !restore.IsEnabled,
                "restoring from the trash puts every deleted book back on the shelf");
            trash!.Close();
            Pump();
            var restored = new BookStore(dataRoot, trashRoot).Load(new());
            Check(restored.Count == 3 && restored.All(book => book.Entries.Count == 2),
                "restored books reload with their chapters and settings intact");

            L.Set("ja-JP");
            Settle(window);
            var deleteMenu = Field<MenuItem>(window, "deleteMenuItem");
            var trashMenu = Field<MenuItem>(window, "trashMenuItem");
            Check(Equals(deleteMenu.Header, L.T("W.DeleteBook")) &&
                Equals(trashMenu.Header, L.T("W.TrashMenu")) &&
                Equals(deleteMenu.ToolTip, L.T("W.DeleteHelp")),
                "the delete and trash menu entries follow the interface language");
            L.Set("zh-CN");
            Settle(window);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    /// <summary>Optional templates: preview without mutation, blank default, apply once, and persistence.</summary>
    private static void RunTemplateChecks(string root)
    {
        var dataRoot = Path.Combine(root, "template-window");
        var store = new BookStore(dataRoot);
        var book = new Book { Title = "模板窗口", Knowledge = new KnowledgeBase() };
        store.Save(book);
        var undoBook = new Book { Title = "模板撤销", Knowledge = new KnowledgeBase() };
        var oldType = new KbType { Name = "旧类型" };
        undoBook.Knowledge.Types.Add(oldType);
        undoBook.Knowledge.Cards.Add(new KbCard { TypeId = oldType.Id, Title = "旧卡片", Notes = "旧备注" });
        store.Save(undoBook);
        var window = OpenWindow(store);
        try
        {
            SelectBook(window, book.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            var kb = KnowledgeWindow(window) ?? throw new InvalidOperationException("knowledge window did not open");

            var templateButton = Descendants<Button>(kb)
                .FirstOrDefault(button => Equals(button.Content, L.T("K.TemplateButton")));
            Check(templateButton is { IsVisible: true },
                "an empty knowledge base offers starting from a template");
            var menu = KbField<Button>(kb, "moreButton").ContextMenu;
            Check(menu != null && menu.Items.OfType<MenuItem>()
                    .Any(item => Equals(item.Header, L.T("K.TemplateMenu"))),
                "the knowledge menu also offers templates");

            bool sawPreview = false, blankIsDefault = false;
            var timer = DriveTemplatePicker(false, dialog =>
            {
                var list = ObjectField<ListBox>(dialog, "templateList");
                var body = ObjectField<TextBlock>(dialog, "previewBody");
                sawPreview = list.Items.Count == 4 && body.Text.Length > 40 &&
                    body.Text.Contains("角色", StringComparison.Ordinal) &&
                    body.Text.Contains("等级", StringComparison.Ordinal);
                blankIsDefault = ObjectField<Button>(dialog, "skipButton").IsDefault &&
                    !ObjectField<Button>(dialog, "applyButton").IsDefault;
            });
            KbInvoke(kb, "OpenTemplatePicker");
            Check(sawPreview && blankIsDefault,
                "the template picker previews types and fields and defaults to starting blank");
            Check(KbDraft(kb).Types.Count == 0 && !KbField<bool>(kb, "changed"),
                "closing the template picker leaves the empty draft untouched");

            foreach ((double width, double height) in new[] { (680d, 520d), (560d, 440d) })
            {
                Window layoutDialog = CreateTemplatePicker(new KnowledgeBase());
                layoutDialog.Width = width;
                layoutDialog.Height = height;
                layoutDialog.Show();
                Pump();
                var list = ObjectField<ListBox>(layoutDialog, "templateList");
                var scroll = ObjectField<ScrollViewer>(layoutDialog, "previewScroll");
                var body = ObjectField<TextBlock>(layoutDialog, "previewBody");
                var apply = ObjectField<Button>(layoutDialog, "applyButton");
                bool reachable = true;
                for (int index = 0; index < list.Items.Count; index++)
                {
                    list.SelectedIndex = index;
                    Pump();
                    scroll.UpdateLayout();
                    if (scroll.ExtentHeight > scroll.ViewportHeight + 1)
                    {
                        scroll.ScrollToTop();
                        Pump();
                        double top = scroll.VerticalOffset;
                        scroll.Focus();
                        PressKey(scroll, Key.PageDown);
                        Pump();
                        reachable &= scroll.VerticalOffset > top;
                        scroll.ScrollToEnd();
                        Pump();
                        reachable &= scroll.VerticalOffset + scroll.ViewportHeight >= scroll.ExtentHeight - 1;
                    }
                    string lastType = NovelTemplates.All[index].Types[^1].Name;
                    string lastField = NovelTemplates.All[index].Types[^1].Fields[^1].Name;
                    reachable &= body.Text.Contains(lastType, StringComparison.Ordinal) &&
                        body.Text.Contains(lastField, StringComparison.Ordinal);
                    Rect applyBounds = BoundsIn(apply, layoutDialog);
                    reachable &= apply.IsVisible && applyBounds.Bottom <= layoutDialog.ActualHeight + 0.5 &&
                        applyBounds.Right <= layoutDialog.ActualWidth + 0.5;
                }
                Check(reachable, $"the template preview scrolls to the last type and field at {width:0}×{height:0}");
                layoutDialog.Close();
                Pump();
            }
            foreach (string language in new[] { "ja-JP", "en-US" })
            {
                L.Set(language);
                Window languageDialog = CreateTemplatePicker(new KnowledgeBase());
                languageDialog.Width = 560;
                languageDialog.Height = 440;
                languageDialog.Show();
                Pump();
                var list = ObjectField<ListBox>(languageDialog, "templateList");
                var scroll = ObjectField<ScrollViewer>(languageDialog, "previewScroll");
                var body = ObjectField<TextBlock>(languageDialog, "previewBody");
                bool languageReachable = true;
                for (int index = 0; index < list.Items.Count; index++)
                {
                    list.SelectedIndex = index;
                    Pump();
                    scroll.UpdateLayout();
                    scroll.ScrollToEnd();
                    Pump();
                    languageReachable &= body.Text.Length > 0 &&
                        scroll.VerticalOffset + scroll.ViewportHeight >= scroll.ExtentHeight - 1;
                }
                Check(languageReachable, $"the template preview remains reachable in {language} at the minimum size");
                languageDialog.Close();
                Pump();
            }
            L.Set("zh-CN");

            timer.Stop();
            timer = DriveTemplatePicker(true);
            KbInvoke(kb, "OpenTemplatePicker");
            KnowledgeBase draft = KbDraft(kb);
            Check(draft.Types.Count == 7 && draft.AppliedTemplates.Count == 1 &&
                draft.AppliedTemplates[0].TemplateId == "wangyou" && KbField<bool>(kb, "changed") &&
                KbField<Button>(kb, "saveButton").IsVisible,
                "applying a template fills the draft and asks for an explicit save");
            Check(KbField<TextBlock>(kb, "statusText").Text.Contains("网游", StringComparison.Ordinal),
                "applying a template reports which template was used");

            RaiseClick(KbField<Button>(kb, "saveButton"));
            Settle(kb);
            Book saved = new BookStore(dataRoot).Load(new()).Single(candidate => candidate.Id == book.Id);
            Check(saved.SchemaVersion == 5 && saved.Knowledge!.Types.Count == 7 &&
                saved.Knowledge.AppliedTemplates.Single().TemplateId == "wangyou",
                "saved template types and their version record reload as schema v5");

            timer.Stop();
            timer = DriveTemplatePicker(true);
            KbInvoke(kb, "OpenTemplatePicker");
            Check(KbDraft(kb).Types.Count == 7 && !KbField<bool>(kb, "changed"),
                "reapplying the same template changes nothing and keeps the draft clean");
            timer.Stop();

            kb.Close();
            Pump();
            int created = 0;
            SetField(window, "ask", new Func<string, string, string?>((_, _) => "模板新书" + (++created)));
            timer = DriveTemplatePicker(false);
            Invoke(window, "NewBook");
            Pump();
            Book blankBook = new BookStore(dataRoot).Load(new()).Single(reloaded => reloaded.Title == "模板新书1");
            Check(blankBook.Knowledge == null || blankBook.Knowledge.Types.Count == 0,
                "a new novel starts blank when the template step is skipped");

            timer.Stop();
            timer = DriveTemplatePicker(true);
            Invoke(window, "NewBook");
            Pump();
            Book templatedBook = new BookStore(dataRoot).Load(new()).Single(reloaded => reloaded.Title == "模板新书2");
            Check(templatedBook.SchemaVersion == 5 && templatedBook.Knowledge!.Types.Count == 7,
                "a new novel can start from a template");
            timer.Stop();

            SelectBook(window, undoBook.Id);
            SetTools(window, true);
            RaiseClick(Field<Button>(window, "knowledgeButton"));
            Settle(window);
            var undoCandidate = KnowledgeWindow(window) ?? throw new InvalidOperationException("undo knowledge window did not open");
            KnowledgeBase undoDraft = KbDraft(undoCandidate);
            undoDraft.Cards[0].Title = "改过的标题";
            KbInvoke(undoCandidate, "MarkChanged");
            timer = DriveTemplatePicker(true);
            KbInvoke(undoCandidate, "OpenTemplatePicker");
            Check(KbDraft(undoCandidate).Types.Count == 8 && KbDraft(undoCandidate).AppliedTemplates.Count == 1,
                "installing a template into an existing library adds its types");
            var undoMenu = KbField<Button>(undoCandidate, "moreButton").ContextMenu!;
            Check(undoMenu.Items.OfType<MenuItem>().Any(item =>
                    Equals(item.Header, L.T("K.TemplateUndo")) && item.IsEnabled),
                "the knowledge menu exposes an enabled undo after a template install");
            KbInvoke(undoCandidate, "UndoTemplateInstall");
            Settle(undoCandidate);
            undoDraft = KbDraft(undoCandidate);
            Check(undoDraft.Types.Count == 1 && undoDraft.Types[0].Name == "旧类型" &&
                undoDraft.Cards.Single().Title == "改过的标题" && undoDraft.AppliedTemplates.Count == 0 &&
                KbField<bool>(undoCandidate, "changed") && KbField<Button>(undoCandidate, "saveButton").IsVisible,
                "undoing a template removes its additions and record but keeps the earlier unsaved card edit");
            Check(undoMenu.Items.OfType<MenuItem>().Any(item =>
                    Equals(item.Header, L.T("K.TemplateUndo")) && !item.IsEnabled),
                "the undo entry disables itself after the install has been undone");
            undoDraft.Cards[0].Title = "";
            KbInvoke(undoCandidate, "MarkChanged");
            RaiseClick(KbField<Button>(undoCandidate, "saveButton"));
            Settle(undoCandidate);
            Check(undoCandidate.IsVisible && KbDraft(undoCandidate).Types.Count == 1 &&
                KbField<bool>(undoCandidate, "changed") &&
                KbField<TextBlock>(undoCandidate, "statusText").Text.Length > 0,
                "a failed save after undo keeps the manageable draft open instead of losing the undo result");
            undoCandidate.Close();
            Pump();
            timer.Stop();
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static DispatcherTimer DriveTemplatePicker(bool apply, Action<Window>? inspect = null)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        int ticks = 0;
        timer.Tick += (_, _) =>
        {
            ticks++;
            Window? dialog = Application.Current.Windows.OfType<Window>()
                .FirstOrDefault(candidate => candidate.GetType().Name == "TemplatePickerDialog" && candidate.IsLoaded);
            if (dialog == null)
            {
                if (ticks > 300) timer.Stop();
                return;
            }
            timer.Stop();
            inspect?.Invoke(dialog);
            if (!apply)
            {
                dialog.Close();
                return;
            }
            var applyButton = ObjectField<Button>(dialog, "applyButton");
            if (applyButton.IsEnabled) RaiseClick(applyButton);
            else dialog.Close();
        };
        timer.Start();
        return timer;
    }

    private static Window CreateDeleteDialog(Book book, int chapters)
    {
        var type = typeof(WriterWindow).Assembly.GetType("Novelsoul.DeleteBookDialog")
            ?? throw new InvalidOperationException("DeleteBookDialog not found");
        var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(Book), typeof(int) }, null)
            ?? throw new InvalidOperationException("DeleteBookDialog constructor not found");
        return (Window)ctor.Invoke(new object[] { book, chapters });
    }

    private static Window CreateTemplatePicker(KnowledgeBase target)
    {
        var type = typeof(WriterWindow).Assembly.GetType("Novelsoul.TemplatePickerDialog")
            ?? throw new InvalidOperationException("TemplatePickerDialog not found");
        var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(KnowledgeBase) }, null)
            ?? throw new InvalidOperationException("TemplatePickerDialog constructor not found");
        return (Window)ctor.Invoke(new object[] { target });
    }

    private static Window CreateTrashWindow(BookStore store)
    {
        var type = typeof(WriterWindow).Assembly.GetType("Novelsoul.TrashWindow")
            ?? throw new InvalidOperationException("TrashWindow not found");
        var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(BookStore) }, null)
            ?? throw new InvalidOperationException("TrashWindow constructor not found");
        return (Window)ctor.Invoke(new object[] { store });
    }

    private static T ObjectField<T>(object instance, string name) =>
        (T)(instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("field not found: " + name)).GetValue(instance)!;

    /// <summary>Map editor, preview, card link, per-book isolation, and draft safety.</summary>
    private static void RunMapChecks()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-data", "map-window-" + Guid.NewGuid().ToString("N"));
        var store = new BookStore(root);
        var placeType = new KbType { Name = "地点" };
        var fogCard = new KbCard { TypeId = placeType.Id, Title = "雾港" };
        var mapBook = new Book { Title = "地图窗口·灰潮" };
        mapBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "潮声" });
        mapBook.Knowledge = new KnowledgeBase();
        mapBook.Knowledge.Types.Add(placeType);
        mapBook.Knowledge.Cards.Add(fogCard);
        var mapA = mapBook.EnsureMap();
        mapA.Markers.Add(new MapMarker
        {
            Name = "雾港", Kind = MapMarkerKind.Port, X = .28, Y = .62,
            Notes = "潮声整夜不歇。", CardId = fogCard.Id
        });
        store.Save(mapBook);

        var otherType = new KbType { Name = "地点" };
        var otherCard = new KbCard { TypeId = otherType.Id, Title = "别书港" };
        var otherBook = new Book { Title = "地图窗口·别册" };
        otherBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "别书正文" });
        otherBook.Knowledge = new KnowledgeBase();
        otherBook.Knowledge.Types.Add(otherType);
        otherBook.Knowledge.Cards.Add(otherCard);
        var mapB = otherBook.EnsureMap();
        mapB.Markers.Add(new MapMarker
        {
            Name = "别书港", Kind = MapMarkerKind.City, X = .7, Y = .3, Notes = "另一本书的港。", CardId = otherCard.Id
        });
        store.Save(otherBook);

        var window = OpenWindow(store);
        try
        {
            SelectBook(window, mapBook.Id);
            SetTools(window, true);
            var preview = Field<MapSurface>(window, "mapSurface");
            var hint = Field<TextBlock>(window, "mapHint");
            Check(preview.IsVisible && !hint.IsVisible && preview.Map?.Markers.Single().Name == "雾港",
                "a saved map marker replaces the empty prompt in the preview");
            var editButton = Field<Button>(window, "editMapButton");
            Check(editButton.IsEnabled, "the map edit button is enabled for the selected book");

            RaiseClick(editButton);
            Pump();
            var editor = Field<MapEditorWindow?>(window, "mapEditor");
            Check(editor is { IsVisible: true } && editor.Title.Contains(mapBook.Title, StringComparison.Ordinal),
                "编辑地图 opens a larger editor for the current book");
            if (editor == null) return;
            Settle(editor);
            var surface = EditorField<MapSurface>(editor, "surface");
            var draft = EditorField<NovelMap>(editor, "draft");
            var marker = draft.Markers.Single();
            Check(surface.Editable && EditorField<TextBox>(editor, "nameBox").Text == "雾港" &&
                EditorField<ComboBox>(editor, "kindBox").SelectedIndex == (int)MapMarkerKind.Port &&
                EditorField<ComboBox>(editor, "cardBox").SelectedIndex == 1,
                "the editor loads the marker name, icon, and same-book card link");

            RaiseClick(ByAutomation<Button>(editor, "新增地图标记"));
            Settle(editor);
            Check(draft.Markers.Count == 2 && EditorField<TextBox>(editor, "nameBox").Text == "新标记",
                "the editor can add a marker and selects it for naming");
            RaiseClick(EditorField<Button>(editor, "deleteButton"));
            Settle(editor);
            Check(draft.Markers.Count == 1 && draft.Markers.Single().Name == "雾港",
                "a newly added marker can be deleted before saving");

            EditorField<TextBox>(editor, "nameBox").Text = "雾港北码头";
            EditorField<TextBox>(editor, "notesBox").Text = "潮声更近了。";
            EditorField<ComboBox>(editor, "cardBox").SelectedIndex = 0;
            Settle(editor);
            Check(marker.CardId == null, "a marker can unlink its knowledge card");
            EditorField<ComboBox>(editor, "cardBox").SelectedIndex = 1;
            EditorField<ComboBox>(editor, "kindBox").SelectedIndex = (int)MapMarkerKind.Custom;
            EditorField<TextBox>(editor, "customIconBox").Text = "灯塔";
            Settle(editor);
            Check(marker.CardId == fogCard.Id && marker.DisplayIcon == "灯塔",
                "a marker can relink a card and use a custom icon name");
            EditorField<ComboBox>(editor, "kindBox").SelectedIndex = (int)MapMarkerKind.Port;
            var move = typeof(MapSurface).GetMethod("MoveMarker", BindingFlags.Instance | BindingFlags.NonPublic)!;
            move.Invoke(surface, new object[] { marker, .71, .29 });
            Settle(editor);
            Check(marker.X == .71 && marker.Y == .29 && EditorProperty<bool>(editor, "HasUnsavedChanges"),
                "dragging a marker updates its normalised coordinates and marks the draft dirty");
            RaiseClick(EditorField<Button>(editor, "saveButton"));
            Pump();
            Check(Field<MapEditorWindow?>(window, "mapEditor") == null,
                "saving the map closes the editor and returns to the preview");

            var saved = new BookStore(root).Load(new()).Single(book => book.Id == mapBook.Id);
            Check(saved.SchemaVersion == 3 && saved.Map?.Markers.Single().Name == "雾港北码头" &&
                saved.Map.Markers.Single().X == .71 && saved.Map.Markers.Single().Y == .29 &&
                saved.Map.Markers.Single().CardId == fogCard.Id,
                "saved map edits, coordinates, and card link survive a reload");

            RaiseClick(Field<Button>(window, "editMapButton"));
            Settle(window);
            var editorForText = Field<MapEditorWindow?>(window, "mapEditor");
            Check(editorForText != null, "the map editor can stay open while chapter text changes");
            Field<TextBox>(window, "editor").Text = "地图编辑器打开时继续写的正文。";
            Settle(window);
            Check(Field<bool>(window, "dirty"), "typing with the map editor open marks the chapter dirty");
            if (editorForText != null) RaiseClick(EditorField<Button>(editorForText, "saveButton"));
            Settle(window);
            Check(Field<bool>(window, "dirty"), "saving a map does not clear a chapter edit made after opening it");

            var currentMap = Field<Book>(window, "currentBook").Map!;
            var shown = currentMap.Markers.Single();
            Invoke(window, "ShowMapMarker", shown);
            Settle(window);
            Check(Field<Border>(window, "mapInfo").Visibility == Visibility.Visible &&
                Field<TextBlock>(window, "mapInfoTitle").Text == "雾港北码头" &&
                Field<TextBlock>(window, "mapInfoNotes").Text == "潮声更近了。",
                "clicking a preview marker reveals its name and notes");
            Check(Field<Button>(window, "mapOpenCard").IsVisible, "a linked marker offers an open-card action");

            RaiseClick(Field<Button>(window, "mapOpenCard"));
            Settle(window);
            var kb = KnowledgeWindow(window);
            Check(kb != null && KbField<KbCard>(kb, "selectedCard").Title == "雾港",
                "开卡打开 the linked card by its stable ID, not by the map label");
            if (kb == null) return;
            Check(kb.Content is Grid && KbField<TextBox?>(kb, "cardTitle") == null,
                "the linked card opens as a read-only wiki page before editing");
            RaiseClick(KbField<Button>(kb, "editButton"));
            Settle(kb);
            Check(KbField<TextBox>(kb, "cardTitle").Text == "雾港",
                "the edit action exposes the linked card's fields");
            RaiseClick(KbField<Button>(kb, "deleteCard"));
            Settle(kb);
            Check(KbField<TextBlock>(kb, "statusText").Text.Contains("仍被地图标记", StringComparison.Ordinal) &&
                KbDraft(kb).Cards.Any(card => card.Id == fogCard.Id),
                "a card referenced by the saved map cannot be deleted until unlinked");
            var draftBefore = KbDraft(kb);
            var cardNotes = KbField<TextBox>(kb, "cardNotes");
            cardNotes.Text = "知识库草稿中的新说明";
            Settle(kb);
            Check(KbField<bool>(kb, "changed"), "editing the opened card leaves an unsaved knowledge draft");
            RaiseClick(Field<Button>(window, "mapOpenCard"));
            Settle(window);
            Check(ReferenceEquals(KbDraft(kb), draftBefore) && cardNotes.Text == "知识库草稿中的新说明" &&
                KbField<TextBox>(kb, "cardTitle").Text == "雾港",
                "opening the map link again does not reload or discard the unsaved knowledge draft");
            typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(kb, (Func<bool>)(() => true));
            kb.Close();
            Pump();

            SelectBook(window, otherBook.Id);
            Check(Field<MapSurface>(window, "mapSurface").Map?.Markers.Single().Name == "别书港" &&
                Field<Book>(window, "currentBook").Map!.Id == mapB.Id,
                "another book shows only its own map and marker");
            SelectBook(window, mapBook.Id);
            Check(Field<MapSurface>(window, "mapSurface").Map?.Markers.Single().Name == "雾港北码头" &&
                Field<Book>(window, "currentBook").Map!.Id == mapA.Id,
                "switching back restores the first book's independent map");

            RaiseClick(Field<Button>(window, "editMapButton"));
            Settle(window);
            Check(Field<MapEditorWindow?>(window, "mapEditor") != null, "a clean map editor can reopen");
            SelectBook(window, otherBook.Id);
            Check(Field<MapEditorWindow?>(window, "mapEditor") == null,
                "switching books closes a clean map editor instead of leaving it on the old book");
            SelectBook(window, mapBook.Id);

            RaiseClick(Field<Button>(window, "editMapButton"));
            Pump();
            editor = Field<MapEditorWindow?>(window, "mapEditor")!;
            Settle(editor);
            RaiseClick(EditorField<Button>(editor, "deleteButton"));
            Settle(editor);
            RaiseClick(EditorField<Button>(editor, "saveButton"));
            Pump();
            Check(!Field<MapSurface>(window, "mapSurface").IsVisible && Field<TextBlock>(window, "mapHint").IsVisible &&
                Field<TextBlock>(window, "mapHint").Text.Contains("地图空态", StringComparison.Ordinal),
                "deleting the last marker returns the preview to the book-named empty state");
            window.Close();
            Pump();

            window = OpenWindow(store);
            SelectBook(window, mapBook.Id);
            SetTools(window, true);
            Check(new BookStore(root).Load(new()).Single(book => book.Id == mapBook.Id).SchemaVersion == 3 &&
                !Field<MapSurface>(window, "mapSurface").IsVisible,
                "reopening keeps the map's version and shows its empty state");

            RaiseClick(Field<Button>(window, "editMapButton"));
            Pump();
            editor = Field<MapEditorWindow?>(window, "mapEditor")!;
            Settle(editor);
            RaiseClick(ByAutomation<Button>(editor, "新增地图标记"));
            Settle(editor);
            EditorField<TextBox>(editor, "nameBox").Text = "失败点";
            using (var locked = new FileStream(store.PathFor(Field<Book>(window, "currentBook")),
                       FileMode.Open, FileAccess.Read, FileShare.None))
            {
                RaiseClick(EditorField<Button>(editor, "saveButton"));
                Pump();
            }
            Check(Field<MapEditorWindow?>(window, "mapEditor") == editor &&
                EditorField<TextBlock>(editor, "statusText").Text.Contains("地图保存失败", StringComparison.Ordinal),
                "a failed map save keeps the editor and its draft open");
            typeof(MapEditorWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(editor, (Func<bool>)(() => true));
            editor.Close();
            Pump();
            Check(new BookStore(root).Load(new()).Single(book => book.Id == mapBook.Id).Map!.IsEmpty,
                "discarding a failed map draft leaves the last saved empty map on disk");
        }
        finally
        {
            if (KnowledgeWindow(window) is { } openKb)
            {
                typeof(KnowledgeBaseWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .SetValue(openKb, (Func<bool>)(() => true));
                openKb.Close();
            }
            if (Field<MapEditorWindow?>(window, "mapEditor") is { } openEditor)
            {
                typeof(MapEditorWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .SetValue(openEditor, (Func<bool>)(() => true));
                openEditor.Close();
            }
            window.Close();
            Pump();
        }
    }

    private static void RunTerrainChecks()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "test-data", "terrain-window-" + Guid.NewGuid().ToString("N"));
        var store = new BookStore(root);

        var placeType = new KbType { Name = "地点" };
        var fogCard = new KbCard { TypeId = placeType.Id, Title = "雾港" };
        var mapBook = new Book { Title = "地形窗口·灰潮" };
        mapBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "潮声与礁石。" });
        mapBook.Knowledge = new KnowledgeBase();
        mapBook.Knowledge.Types.Add(placeType);
        mapBook.Knowledge.Cards.Add(fogCard);
        var map = mapBook.EnsureMap();
        map.Markers.Add(new MapMarker
        {
            Name = "雾港", Kind = MapMarkerKind.Port, X = .28, Y = .62,
            Notes = "潮声整夜不歇。", CardId = fogCard.Id
        });
        store.Save(mapBook);

        var onlyBook = new Book { Title = "地形窗口·珊瑚" };
        onlyBook.Entries.Add(new Entry { Kind = "章节", Title = "第一章", Text = "只有浅滩。" });
        var onlyLayer = TerrainPresets.Create();
        onlyLayer.Cells[onlyLayer.Index(0, 0)] = onlyLayer.Definitions[1].Id;
        onlyBook.EnsureMap().Terrain = onlyLayer;
        store.Save(onlyBook);

        var window = OpenWindow(store);
        MapEditorWindow? editor = null;
        try
        {
            SelectBook(window, mapBook.Id);
            SetTools(window, true);
            var editButton = Field<Button>(window, "editMapButton");
            var preview = Field<MapSurface>(window, "mapSurface");
            Check(preview.IsVisible && preview.Map?.Terrain == null,
                "a v3 map without terrain still previews its markers");

            var mapPath = store.PathFor(mapBook);
            var beforeTerrainSave = File.ReadAllBytes(mapPath);
            RaiseClick(editButton);
            Pump();
            editor = Field<MapEditorWindow?>(window, "mapEditor");
            Check(editor is { IsVisible: true }, "the terrain checks open the map editor");
            if (editor == null) return;
            Settle(editor);
            var surface = EditorField<MapSurface>(editor, "surface");
            var draft = EditorField<NovelMap>(editor, "draft");
            var terrainModeButton = EditorField<Button>(editor, "terrainModeButton");
            var markerModeButton = EditorField<Button>(editor, "markerModeButton");
            var toolbar = EditorField<Border>(editor, "terrainToolbarBorder");
            var markerPanel = EditorField<FrameworkElement>(editor, "markerPanel");
            var terrainPanel = EditorField<FrameworkElement>(editor, "terrainPanel");
            var brushButton = EditorField<Button>(editor, "brushButton");
            var eraserButton = EditorField<Button>(editor, "eraserButton");
            var fillButton = EditorField<Button>(editor, "fillButton");
            var undoButton = EditorField<Button>(editor, "undoButton");
            var redoButton = EditorField<Button>(editor, "redoButton");
            var brushSizeBox = EditorField<ComboBox>(editor, "brushSizeBox");
            var gridButton = EditorField<CheckBox>(editor, "gridButton");
            var terrainList = EditorField<StackPanel>(editor, "terrainList");
            var terrainNameBox = EditorField<TextBox>(editor, "terrainNameBox");
            var terrainColorBox = EditorField<TextBox>(editor, "terrainColorBox");
            var terrainUsage = EditorField<TextBlock>(editor, "terrainUsage");
            var deleteTerrainButton = EditorField<Button>(editor, "deleteTerrainButton");
            var replaceButton = EditorField<Button>(editor, "replaceButton");
            var replaceBox = EditorField<ComboBox>(editor, "replaceBox");
            var saveButton = EditorField<Button>(editor, "saveButton");
            var statusText = EditorField<TextBlock>(editor, "statusText");

            RaiseClick(terrainModeButton);
            Settle(editor);
            var terrain = draft.Terrain;
            Check(terrain is { Width: 64, Height: 64 } && terrain.Definitions.Count == 6 &&
                terrain.Definitions.Select(definition => definition.Name)
                    .SequenceEqual(new[] { "陆地", "水域", "山地", "森林", "沙地", "雪地" }),
                "opening terrain mode creates the six 64×64 presets in the draft");
            Check(toolbar.IsVisible && terrainPanel.IsVisible && !markerPanel.IsVisible &&
                !EditorProperty<bool>(editor, "HasUnsavedChanges"),
                "terrain mode shows its tools without marking the map dirty yet");
            Check(AutomationProperties.GetName(terrainModeButton) == L.T("M.Mode.TerrainAutomation") &&
                AutomationProperties.GetName(brushButton) == L.T("M.Tool.BrushAutomation") &&
                AutomationProperties.GetName(eraserButton) == L.T("M.Tool.EraserAutomation") &&
                AutomationProperties.GetName(fillButton) == L.T("M.Tool.FillAutomation") &&
                AutomationProperties.GetName(brushSizeBox) == L.T("M.BrushAutomation") &&
                AutomationProperties.GetName(undoButton) == L.T("M.UndoAutomation") &&
                AutomationProperties.GetName(redoButton) == L.T("M.RedoAutomation") &&
                AutomationProperties.GetName(gridButton) == L.T("M.GridAutomation"),
                "terrain tools expose automation names for keyboard and screen-reader use");
            Check(brushButton.Focusable && brushSizeBox.Focusable && terrainList.Children.OfType<Button>().All(button => button.Focusable),
                "terrain tools and the terrain library are keyboard reachable");

            RaiseClick(saveButton);
            Pump();
            Check(Field<MapEditorWindow?>(window, "mapEditor") == null,
                "saving after only creating the terrain preset closes the editor");
            var untouched = new BookStore(root).Load(new()).Single(book => book.Id == mapBook.Id);
            Check(untouched.SchemaVersion == 3 && untouched.Map?.Terrain == null,
                "merely entering terrain mode and saving keeps a v3 map free of a terrain payload");
            Check(File.ReadAllBytes(mapPath).SequenceEqual(beforeTerrainSave),
                "entering terrain mode without painting leaves the v3 file byte-identical");

            RaiseClick(editButton);
            Pump();
            editor = Field<MapEditorWindow?>(window, "mapEditor");
            if (editor == null) { Check(false, "the editor reopens for terrain painting"); return; }
            Settle(editor);
            surface = EditorField<MapSurface>(editor, "surface");
            draft = EditorField<NovelMap>(editor, "draft");
            toolbar = EditorField<Border>(editor, "terrainToolbarBorder");
            markerPanel = EditorField<FrameworkElement>(editor, "markerPanel");
            terrainPanel = EditorField<FrameworkElement>(editor, "terrainPanel");
            terrainModeButton = EditorField<Button>(editor, "terrainModeButton");
            brushButton = EditorField<Button>(editor, "brushButton");
            eraserButton = EditorField<Button>(editor, "eraserButton");
            fillButton = EditorField<Button>(editor, "fillButton");
            undoButton = EditorField<Button>(editor, "undoButton");
            redoButton = EditorField<Button>(editor, "redoButton");
            brushSizeBox = EditorField<ComboBox>(editor, "brushSizeBox");
            gridButton = EditorField<CheckBox>(editor, "gridButton");
            terrainList = EditorField<StackPanel>(editor, "terrainList");
            terrainNameBox = EditorField<TextBox>(editor, "terrainNameBox");
            terrainColorBox = EditorField<TextBox>(editor, "terrainColorBox");
            terrainUsage = EditorField<TextBlock>(editor, "terrainUsage");
            deleteTerrainButton = EditorField<Button>(editor, "deleteTerrainButton");
            replaceButton = EditorField<Button>(editor, "replaceButton");
            replaceBox = EditorField<ComboBox>(editor, "replaceBox");
            saveButton = EditorField<Button>(editor, "saveButton");
            statusText = EditorField<TextBlock>(editor, "statusText");

            RaiseClick(terrainModeButton);
            Settle(editor);
            terrain = draft.Terrain!;
            Button Row(string name) => Descendants<Button>(terrainList)
                .First(button => AutomationProperties.GetName(button) == name);
            void Paint(int column, int row)
            {
                typeof(MapSurface).GetMethod("BeginTerrainStroke", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(surface, new object[] { column, row });
                surface.FinishPendingStroke();
                Settle(editor!);
            }

            var water = terrain.Definitions.Single(definition => definition.Name == "水域");
            RaiseClick(Row("水域"));
            Settle(editor);
            Check(surface.SelectedTerrainId == water.Id,
                "selecting a terrain row makes it the active brush");
            brushSizeBox.SelectedIndex = 1;
            Settle(editor);
            Check(surface.BrushSize == 3, "the brush-size selector drives the surface");

            Paint(10, 10);
            Check(surface.History.UndoCount == 1 && terrain.CountUsage(water.Id) == 9 &&
                EditorProperty<bool>(editor, "HasUnsavedChanges"),
                "a 3×3 brush stroke commits one terrain history entry and marks the draft dirty");
            Check(terrainUsage.Text == L.T("M.Terrain.Usage", 9),
                "the terrain panel reports the selected terrain's cell usage");

            var waterId = water.Id;
            terrainNameBox.Text = "深水";
            Settle(editor);
            terrainColorBox.Text = "#123456";
            Settle(editor);
            Check(water.Name == "深水" && water.Color == "#123456" &&
                terrain.Cells[terrain.Index(10, 10)] == waterId,
                "renaming or recolouring a terrain keeps every cell's stable terrain id");
            Check(Descendants<TextBlock>(terrainList).Any(block => block.Text == "深水"),
                "the terrain library shows the author's renamed terrain");

            surface.SetFocusCell(20, 20);
            PressKey(surface, Key.Right);
            Check(surface.FocusCell is { Column: 21, Row: 20 },
                "arrow keys move the focused terrain cell");
            PressKey(surface, Key.Space);
            Settle(editor);
            Check(terrain.Cells[terrain.Index(21, 20)] == waterId && surface.History.UndoCount == 2,
                "Space applies the current terrain tool at the focused cell");
            gridButton.IsChecked = false;
            Settle(editor);
            Check(!surface.ShowGrid, "the grid toggle can hide the editing grid");

            RaiseClick(eraserButton);
            Paint(10, 10);
            Check(terrain.Cells[terrain.Index(10, 10)] == null && draft.Markers.Count == 1,
                "the eraser clears terrain cells without deleting place markers");
            RaiseClick(undoButton);
            Settle(editor);
            Check(terrain.Cells[terrain.Index(10, 10)] == waterId,
                "undo restores cells erased in one stroke");

            RaiseClick(brushButton);
            brushSizeBox.SelectedIndex = 2;
            var beforeCorner = terrain.CountUsage(waterId);
            Paint(0, 0);
            Check(terrain.CountUsage(waterId) == beforeCorner + 9,
                "a 5×5 brush at the corner is clipped to the nine in-bounds cells");
            RaiseClick(undoButton);
            Settle(editor);
            Check(terrain.CountUsage(waterId) == beforeCorner,
                "undo also reverses a clipped boundary stroke");

            RaiseClick(fillButton);
            Paint(40, 40);
            Check(terrain.Cells[terrain.Index(40, 40)] == waterId,
                "the fill tool paints a four-connected empty region");
            RaiseClick(undoButton);
            Settle(editor);
            Check(terrain.Cells[terrain.Index(40, 40)] == null,
                "a fill operation is one undoable terrain history entry");

            RaiseClick(brushButton);
            brushSizeBox.SelectedIndex = 0;
            var land = terrain.Definitions.Single(definition => definition.Name == "陆地");
            RaiseClick(Row("陆地"));
            Settle(editor);
            Paint(5, 5);
            Check(terrain.CountUsage(land.Id) == 1, "single-cell brush painting uses the selected land terrain");
            RaiseClick(deleteTerrainButton);
            Settle(editor);
            Check(terrain.Definitions.Contains(land) && statusText.Text.Contains("不能删除", StringComparison.Ordinal),
                "a terrain still used by cells cannot be deleted and the status explains why");
            Check(terrainUsage.Text == L.T("M.Terrain.Usage", 1),
                "the blocked deletion reports the in-use cell count");

            replaceBox.SelectedIndex = 0;
            RaiseClick(replaceButton);
            Settle(editor);
            Check(terrain.CountUsage(land.Id) == 0 && terrain.Cells[terrain.Index(5, 5)] == waterId &&
                statusText.Text.Contains("可撤销", StringComparison.Ordinal),
                "the replace tool moves every cell from one terrain to another");
            RaiseClick(undoButton);
            Settle(editor);
            Check(terrain.CountUsage(land.Id) == 1 && terrain.Cells[terrain.Index(5, 5)] == land.Id,
                "a terrain replacement can be undone as one stroke");
            RaiseClick(redoButton);
            Settle(editor);
            Check(terrain.CountUsage(land.Id) == 0 && terrain.Cells[terrain.Index(5, 5)] == waterId,
                "redo re-applies the terrain replacement");
            RaiseClick(deleteTerrainButton);
            Settle(editor);
            Check(terrain.Definitions.All(definition => definition.Id != land.Id) &&
                statusText.Text.Contains("已删除", StringComparison.Ordinal),
                "after replacement the now-unused terrain can be deleted");

            var definitionsBeforeNew = terrain.Definitions.Count;
            var newButton = Descendants<Button>(EditorField<FrameworkElement>(editor, "terrainPanel"))
                .First(button => Equals(button.Content, "＋ 新建地形"));
            RaiseClick(newButton);
            Settle(editor);
            Check(terrain.Definitions.Count == definitionsBeforeNew + 1,
                "the terrain library can add a custom terrain");
            terrainNameBox.Text = "河口";
            Settle(editor);
            terrainColorBox.Text = "#334455";
            Settle(editor);
            var custom = terrain.Definitions.Single(definition => definition.Name == "河口");
            RaiseClick(Row("河口"));
            Settle(editor);
            Paint(30, 30);
            Check(terrain.Cells[terrain.Index(30, 30)] == custom.Id &&
                terrain.Definitions.Count(definition => definition.Name == "河口") == 1,
                "a custom terrain paints cells and keeps a unique name");

            var nameBeforeLanguage = custom.Name;
            var undoBeforeLanguage = surface.History.UndoCount;
            var dirtyBeforeLanguage = EditorProperty<bool>(editor, "HasUnsavedChanges");
            L.Set("ja-JP");
            Settle(editor);
            Check(Equals(terrainModeButton.Content, "地形") && Equals(brushButton.Content, "ブラシ") &&
                custom.Name == nameBeforeLanguage && surface.History.UndoCount == undoBeforeLanguage &&
                EditorProperty<bool>(editor, "HasUnsavedChanges") == dirtyBeforeLanguage,
                "switching to Japanese relabels terrain tools without translating author names or dropping history");
            L.Set("en-US");
            Settle(editor);
            Check(Equals(terrainModeButton.Content, "Terrain") && Equals(brushButton.Content, "Brush"),
                "terrain tool labels switch to English");
            L.Set("zh-CN");
            Settle(editor);

            RaiseClick(markerModeButton);
            Settle(editor);
            var markerNameBox = EditorField<TextBox>(editor, "nameBox");
            markerNameBox.Text = "半途输入";
            RaiseClick(terrainModeButton);
            Settle(editor);
            RaiseClick(markerModeButton);
            Settle(editor);
            Check(markerNameBox.Text == "半途输入",
                "switching marker and terrain modes keeps an unfinished marker name");
            markerNameBox.Text = "雾港";
            RaiseClick(terrainModeButton);
            Settle(editor);

            editor.Width = 760;
            editor.Height = 520;
            Pump();
            Settle(editor);
            Pump();
            Settle(editor);
            var content = (FrameworkElement)editor.Content;
            var saveBounds = BoundsIn(saveButton, content);
            Check(saveButton.IsVisible && saveBounds.Bottom <= content.ActualHeight + 1 &&
                saveBounds.Right <= content.ActualWidth + 1,
                "at the minimum 760×520 editor size the save button remains fully visible");
            Check(toolbar.ActualWidth <= content.ActualWidth + 1,
                $"the terrain toolbar stays inside the minimum editor width (toolbar {toolbar.ActualWidth:0.#}, content {content.ActualWidth:0.#})");

            typeof(MapEditorWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(editor, (Func<bool>)(() => false));
            editor.Close();
            Pump();
            Check(Field<MapEditorWindow?>(window, "mapEditor") == editor && editor.IsVisible,
                "closing a dirty terrain draft can be cancelled by the discard guard");
            typeof(MapEditorWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .SetValue(editor, (Func<bool>)(() => true));

            RaiseClick(saveButton);
            Pump();
            Check(Field<MapEditorWindow?>(window, "mapEditor") == null,
                "saving a painted terrain map closes the editor");
            var saved = new BookStore(root).Load(new()).Single(book => book.Id == mapBook.Id);
            Check(saved.SchemaVersion == 4 && saved.Map?.Terrain is { } savedLayer &&
                savedLayer.Cells[savedLayer.Index(30, 30)] == custom.Id &&
                savedLayer.Cells[savedLayer.Index(10, 10)] == waterId && saved.Map.Markers.Count == 1,
                "saving upgrades the map to v4 and round-trips terrain cells and markers");
            Check(saved.Map?.Terrain?.Definitions.Any(definition => definition.Name == "河口") == true,
                "the author's custom terrain definition is part of the saved v4 payload");

            SelectBook(window, mapBook.Id);
            var savedPreview = Field<MapSurface>(window, "mapSurface");
            Check(savedPreview.IsVisible && savedPreview.Map?.Terrain is { IsEmpty: false },
                "the writer preview shows a map that has terrain");

            SelectBook(window, onlyBook.Id);
            var onlyPreview = Field<MapSurface>(window, "mapSurface");
            var onlyHint = Field<TextBlock>(window, "mapHint");
            Check(onlyPreview.IsVisible && !onlyHint.IsVisible &&
                onlyPreview.Map?.Terrain?.Cells[0] != null,
                "a map with terrain but no markers is not treated as empty in the preview");
            RaiseClick(editButton);
            Pump();
            editor = Field<MapEditorWindow?>(window, "mapEditor");
            if (editor == null) { Check(false, "the terrain-only map opens in the editor"); return; }
            Settle(editor);
            surface = EditorField<MapSurface>(editor, "surface");
            Check(EditorField<NovelMap>(editor, "draft").Terrain?.Cells[0] != null &&
                !surface.History.CanUndo,
                "reopening a terrain-only map loads its cells with a fresh history");
            RaiseClick(EditorField<Button>(editor, "saveButton"));
            Pump();
            var onlySaved = new BookStore(root).Load(new()).Single(book => book.Id == onlyBook.Id);
            Check(onlySaved.SchemaVersion == 4 && onlySaved.Map?.Terrain?.Cells[0] != null &&
                onlySaved.Map.Markers.Count == 0,
                "saving a v4 terrain-only map without edits keeps v4 and its terrain");
        }
        finally
        {
            if (Field<MapEditorWindow?>(window, "mapEditor") is { } openEditor)
            {
                typeof(MapEditorWindow).GetProperty("ConfirmDiscard", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .SetValue(openEditor, (Func<bool>)(() => true));
                openEditor.Close();
            }
            window.Close();
            Pump();
        }
    }

    /// <summary>
    /// Off-screen terrain render timing for the README. This is deliberately not an assertion: the
    /// number depends on the machine, and the checks only record it.
    /// </summary>
    private static void MeasureTerrainRender()
    {
        foreach (int size in new[] { 64, 256 })
        {
            var layer = new TerrainLayer { Width = size, Height = size, Cells = new Guid?[size * size] };
            var definition = new TerrainDefinition { Name = "基准", Color = "#C9DEE6" };
            layer.Definitions.Add(definition);
            for (int i = 0; i < layer.Cells.Length; i++) layer.Cells[i] = definition.Id;
            var surface = new MapSurface
            {
                Width = 880,
                Height = 880,
                Map = new NovelMap { Terrain = layer },
                ShowGrid = false
            };
            surface.Measure(new Size(880, 880));
            surface.Arrange(new Rect(0, 0, 880, 880));
            surface.UpdateLayout();
            var bitmap = new RenderTargetBitmap(880, 880, 96, 96, PixelFormats.Pbgra32);
            for (int i = 0; i < 2; i++)
            {
                bitmap.Render(surface);
                Pump();
            }
            var samples = new List<double>();
            for (int i = 0; i < 5; i++)
            {
                var watch = Stopwatch.StartNew();
                bitmap.Render(surface);
                watch.Stop();
                samples.Add(watch.Elapsed.TotalMilliseconds);
                Pump();
            }
            samples.Sort();
            Console.WriteLine(
                $"TERRAIN-RENDER {size}x{size} @880x880 DIP: min {samples[0]:0.0} ms, " +
                $"median {samples[2]:0.0} ms, max {samples[^1]:0.0} ms");
        }
    }

    // ---------- helpers ----------

    private static Book SelectBook(WriterWindow window, Guid id)
    {
        var shelf = Field<ListBox>(window, "shelf");
        var book = shelf.Items.OfType<Book>().Single(candidate => candidate.Id == id);
        shelf.SelectedItem = book;
        Settle(window);
        return book;
    }

    private static IEnumerable<Book> ShelfBooks(this WriterWindow window) =>
        Field<ListBox>(window, "shelf").Items.OfType<Book>();

    private static bool HasField(string name) =>
        typeof(WriterWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) != null;

    private static void SetTools(WriterWindow window, bool open)
    {
        var toggle = Field<Button>(window, "toolToggle");
        if (Field<bool>(window, "toolsCollapsed") == open) RaiseClick(toggle);
        Settle(window);
    }

    private static bool Same(Rect first, Rect second) =>
        Math.Abs(first.X - second.X) <= 0.6 && Math.Abs(first.Y - second.Y) <= 0.6 &&
        Math.Abs(first.Width - second.Width) <= 0.6 && Math.Abs(first.Height - second.Height) <= 0.6;

    private static WriterWindow OpenWindow(BookStore store)
    {
        var ctor = typeof(WriterWindow).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(BookStore) }, null)
            ?? throw new InvalidOperationException("internal WriterWindow(BookStore) constructor not found");
        var window = (WriterWindow)ctor.Invoke(new object[] { store });
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -3000;
        window.Top = 100;
        window.ShowInTaskbar = false;
        window.Show();
        window.Activate();
        Pump();
        return window;
    }

    private static void Settle(WriterWindow window)
    {
        window.UpdateLayout();
        Pump();
    }

    private static bool Inside(FrameworkElement element, FrameworkElement container)
    {
        var bounds = BoundsIn(element, container);
        const double tolerance = 1.0;
        return bounds.Left >= -tolerance && bounds.Top >= -tolerance &&
            bounds.Right <= container.ActualWidth + tolerance && bounds.Bottom <= container.ActualHeight + tolerance;
    }

    private static bool Overlaps(FrameworkElement first, FrameworkElement second)
    {
        if (!first.IsVisible || !second.IsVisible) return false;
        var root = (FrameworkElement)Window.GetWindow(first).Content;
        var a = BoundsIn(first, root);
        var b = BoundsIn(second, root);
        return a.IntersectsWith(b) && a.Width > 0 && b.Width > 0;
    }

    private static Rect BoundsIn(FrameworkElement element, FrameworkElement container)
    {
        var origin = element.TranslatePoint(new Point(0, 0), container);
        return new Rect(origin, new Size(element.ActualWidth, element.ActualHeight));
    }

    private static T Field<T>(object instance, string name) =>
        (T)(instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new InvalidOperationException("field not found: " + name)).GetValue(instance)!;

    private static void Settle(FrameworkElement element)
    {
        element.UpdateLayout();
        Pump();
    }

    private static void WriteDay16Screenshots(string folder, string root)
    {
        Directory.CreateDirectory(folder);
        string books = Path.Combine(root, "showcase-books");
        Directory.CreateDirectory(books);
        var store = new BookStore(books);
        Book book = BuildShowcaseBook(store);

        var window = new WriterWindow(store);
        window.Show();
        Settle(window);
        SelectBook(window, book.Id);
        Settle(window);
        typeof(WriterWindow).GetMethod("ExpandTools", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
        Settle(window);
        Console.WriteLine($"[debug] collapsed={Field<bool>(window, "toolsCollapsed")} column={Field<ColumnDefinition>(window, "toolColumn").Width} frame={Field<FrameworkElement>(window, "toolFrame").ActualWidth}");
        Capture(window, Path.Combine(folder, "day16-main-zh.png"));
        CaptureCharacterList("zh");

        foreach ((string language, string name) in new[] { ("ja-JP", "ja"), ("en-US", "en") })
        {
            L.Set(language);
            Settle(window);
            Capture(window, Path.Combine(folder, "day16-main-" + name + ".png"));
            CaptureCharacterList(name);
        }

        L.Set("zh-CN");
        Settle(window);

        KbCard character = CharacterModel.Characters(book).First(card => card.Title == "林岚");
        var characterWindow = new CharacterWindow(book, character.Id);
        characterWindow.Show();
        Settle(characterWindow);
        Capture(characterWindow, Path.Combine(folder, "day16-character.png"));
        characterWindow.Close();
        Pump();

        var graph = new CharacterGraphWindow(book, character.Id);
        graph.Show();
        Settle(graph);
        graph.Surface.Fit();
        Settle(graph);
        Capture(graph, Path.Combine(folder, "day16-character-graph.png"));
        graph.Close();
        Pump();

        var editor = new MapEditorWindow(book, store, null, null);
        editor.Show();
        Settle(editor);
        Capture(editor, Path.Combine(folder, "day16-map-editor.png"));
        editor.Width = 760;
        editor.Height = 520;
        Settle(editor);
        Capture(editor, Path.Combine(folder, "day16-map-editor-min.png"));
        editor.Close();
        Pump();

        window.Width = 760;
        window.Height = 520;
        Settle(window);
        Capture(window, Path.Combine(folder, "day16-minimum.png"));
        CaptureCharacterList("minimum");
        window.Close();
        Pump();
        string sampleDir = Path.Combine(Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar))!, "samples", "showcase-library");
        Directory.CreateDirectory(sampleDir);
        foreach (string stale in Directory.GetFiles(sampleDir, "*.json")) File.Delete(stale);
        File.Copy(store.PathFor(book), Path.Combine(sampleDir, Path.GetFileName(store.PathFor(book))), true);
        Console.WriteLine("Screenshots written to " + folder);

        void CaptureCharacterList(string suffix)
        {
            RaiseClick(Field<Button>(window, "characterTab"));
            var panel = Field<CharacterPanel>(window, "characterHost");
            panel.CharacterList.SelectedIndex = 0;
            Settle(window);
            Capture(window, Path.Combine(folder, "day16-character-list-" + suffix + ".png"));
            RaiseClick(Field<Button>(window, "memoTab"));
            Settle(window);
        }
    }

    private static Book BuildShowcaseBook(BookStore store)
    {
        var book = new Book { Title = "灯港纪事" };
        book.Entries.Add(new Entry { Kind = "章节", Title = "第一章 · 潮生", Text = "灯港的潮水在夜里涨过石阶。\n林岚提着灯，沿着旧码头一直走到尽头。" });
        book.Entries.Add(new Entry { Kind = "章节", Title = "第二章 · 守灯", Text = "守灯人把最后一盏风灯挂上桅杆。" });
        book.EnsureKnowledge();
        book.EnsureMap();

        KbCard lynn = CharacterModel.Create(book, "林岚");
        KbCard shen = CharacterModel.Create(book, "沈砚");
        KbCard qiao = CharacterModel.Create(book, "乔五");
        KbCard mu = CharacterModel.Create(book, "穆婆婆");
        KbType role = book.Knowledge!.FindType(lynn.TypeId)!;
        CharacterModel.WriteText(lynn, CharacterModel.RoleField(book.Knowledge, lynn, RoleFields.Summary)!, "守灯人的女儿，能听见潮里的低语。");
        CharacterModel.WriteText(lynn, CharacterModel.RoleField(book.Knowledge, lynn, RoleFields.Appearance)!, "总穿深蓝短袄，提一盏铜灯。");
        CharacterModel.WriteText(shen, CharacterModel.RoleField(book.Knowledge, shen, RoleFields.Summary)!, "外来的修船匠。");
        CharacterModel.WriteText(qiao, CharacterModel.RoleField(book.Knowledge, qiao, RoleFields.History)!, "二十年前替灯港修过堤。");
        CharacterModel.WriteText(mu, CharacterModel.RoleField(book.Knowledge, mu, RoleFields.Personality)!, "寡言，记得每条船的名字。");
        KbField craft = CharacterModel.EnsureAttribute(role, "手艺", KbFieldKind.Number, "年");
        CharacterModel.WriteText(qiao, craft, "12");
        CharacterModel.AddRelation(book.Knowledge, lynn, shen, "师父");
        CharacterModel.AddRelation(book.Knowledge, lynn, mu, "邻里");
        CharacterModel.AddRelation(book.Knowledge, shen, qiao, "旧识");

        MemoModel.New(book, "潮汐时间", "涨潮：子时与午时。落潮后旧码头露出石阶。");
        MemoModel.New(book, "风灯要点", "第三盏风灯不能对着北面，否则灯芯会灭。");
        MemoModel.New(book, "待确认", "沈砚为什么在灯港停留？第二章给出线索。");

        TerrainLayer terrain = TerrainPresets.Create();
        book.Map!.Terrain = terrain;
        Guid grass = terrain.Definitions.First().Id;
        Guid water = terrain.Definitions.First(definition => definition.AssetKey == "water").Id;
        Guid road = terrain.Definitions.First(definition => definition.AssetKey == "mud-road").Id;
        Guid sand = terrain.Definitions.First(definition => definition.AssetKey == "sand").Id;
        for (int row = 0; row < terrain.Height; row++)
        {
            for (int column = 0; column < terrain.Width; column++)
            {
                terrain.Cells[row * terrain.Width + column] = grass;
            }
        }
        for (int row = 0; row < 10; row++)
        {
            for (int column = 0; column < terrain.Width; column++)
            {
                terrain.Cells[row * terrain.Width + column] = water;
            }
        }
        for (int row = 10; row < 12; row++)
        {
            for (int column = 0; column < terrain.Width; column++)
            {
                terrain.Cells[row * terrain.Width + column] = sand;
            }
        }
        for (int row = 12; row < terrain.Height; row++)
        {
            terrain.Cells[row * terrain.Width + 15] = road;
            terrain.Cells[row * terrain.Width + 16] = road;
        }
        for (int column = 0; column < terrain.Width; column++)
        {
            terrain.Cells[20 * terrain.Width + column] = road;
        }

        var placeType = new KbType { Name = "地点" };
        var harbor = new KbCard { TypeId = placeType.Id, Title = "灯港", Notes = "旧码头与灯楼都在这一带。" };
        book.Knowledge!.Types.Add(placeType);
        book.Knowledge.Cards.Add(harbor);

        book.Map.Markers.Add(new MapMarker { Name = "灯港村", Kind = MapMarkerKind.Village, X = 0.42, Y = 0.66, Notes = "沿湾而建，约百户。", CardId = harbor.Id });
        book.Map.Markers.Add(new MapMarker { Name = "望潮峰", Kind = MapMarkerKind.Mountain, X = 0.74, Y = 0.3, Notes = "峰顶可望见外海。" });
        book.Map.Markers.Add(new MapMarker { Name = "旧码头", Kind = MapMarkerKind.Port, X = 0.22, Y = 0.78, Notes = "落潮后露出石阶。" });
        store.Save(book);
        return store.Load(new List<string>()).Single(loaded => loaded.Id == book.Id);
    }

    private static KnowledgeBaseWindow? KnowledgeWindow(WriterWindow window) =>
        (KnowledgeBaseWindow?)typeof(WriterWindow)
            .GetField("knowledgeWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);

    private static T KbField<T>(KnowledgeBaseWindow window, string name) =>
        (T)(typeof(KnowledgeBaseWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("knowledge field not found: " + name)).GetValue(window)!;

    private static KnowledgeBase KbDraft(KnowledgeBaseWindow window) => KbField<KnowledgeBase>(window, "draft");

    private static T EditorField<T>(MapEditorWindow window, string name) =>
        (T)(typeof(MapEditorWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("map editor field not found: " + name)).GetValue(window)!;

    private static T EditorProperty<T>(MapEditorWindow window, string name) =>
        (T)(typeof(MapEditorWindow).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("map editor property not found: " + name)).GetValue(window)!;

    private static T ByAutomation<T>(DependencyObject root, string name) where T : DependencyObject =>
        Descendants<T>(root).Single(element => AutomationProperties.GetName(element) == name);

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        Pump();
    }

    private static KbType AddKbType(KnowledgeBaseWindow window, string name)
    {
        RaiseClick(KbField<Button>(window, "newType"));
        Settle(window);
        KbField<TextBox>(window, "typeName").Text = name;
        Settle(window);
        return KbDraft(window).Types.Single(type => type.Name == name);
    }

    private static void SelectKbType(KnowledgeBaseWindow window, KbType type)
    {
        if (!KbField<bool>(window, "structureMode")) RaiseClick(KbField<Button>(window, "modeButton"));
        var current = KbDraft(window).Types.Single(candidate => candidate.Id == type.Id);
        KbField<ListBox>(window, "typeList").SelectedItem = current;
        Settle(window);
    }

    private static void SelectKbField(KnowledgeBaseWindow window, Guid fieldId)
    {
        var type = KbDraft(window).Types.Single(candidate => candidate.Fields.Any(field => field.Id == fieldId));
        SelectKbType(window, type);
        KbField<ListBox>(window, "fieldList").SelectedItem =
            type.Fields.Single(field => field.Id == fieldId);
        Settle(window);
    }

    private static KbField AddKbField(KnowledgeBaseWindow window, KbType type, string name)
    {
        if (!KbField<bool>(window, "structureMode")) RaiseClick(KbField<Button>(window, "modeButton"));
        SelectKbType(window, type);
        RaiseClick(KbField<Button>(window, "newField"));
        Settle(window);
        KbField<TextBox>(window, "fieldName").Text = name;
        Settle(window);
        return KbDraft(window).Types.Single(candidate => candidate.Id == type.Id)
            .Fields.Single(field => field.Name == name);
    }

    private static void SetKbKind(KnowledgeBaseWindow window, int index)
    {
        KbField<ComboBox>(window, "fieldKind").SelectedIndex = index;
        Settle(window);
    }

    private static void SetKbTarget(KnowledgeBaseWindow window, KbType target)
    {
        var current = KbDraft(window).Types.Single(type => type.Id == target.Id);
        KbField<ComboBox>(window, "targetType").SelectedItem = current;
        Settle(window);
    }

    private static void SetKbClick(KnowledgeBaseWindow window, string name, bool value)
    {
        var box = KbField<CheckBox>(window, name);
        box.IsChecked = value;
        Settle(window);
    }

    private static KbCard AddKbCard(KnowledgeBaseWindow window, string title)
    {
        if (KbField<bool>(window, "structureMode"))
        {
            var chosen = KbField<KbType?>(window, "selectedType");
            RaiseClick(KbField<Button>(window, "modeButton"));
            if (chosen != null)
                typeof(KnowledgeBaseWindow).GetMethod("ShowDirectory", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(window, new object[] { chosen });
            Settle(window);
        }
        RaiseClick(KbField<Button>(window, "newCard"));
        Settle(window);
        KbField<TextBox>(window, "cardTitle").Text = title;
        Settle(window);
        return KbDraft(window).Cards.Last();
    }

    private static void SelectKbCard(KnowledgeBaseWindow window, string title)
    {
        if (KbField<bool>(window, "structureMode")) RaiseClick(KbField<Button>(window, "modeButton"));
        var search = KbField<TextBox>(window, "searchBox");
        if (search.Text.Length > 0) search.Clear();
        Settle(window);
        var card = KbDraft(window).Cards.Single(candidate => candidate.Title == title);
        typeof(KnowledgeBaseWindow).GetMethod("OpenCard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, new object[] { card.Id });
        Settle(window);
        if (!KbField<bool>(window, "editing")) RaiseClick(KbField<Button>(window, "editButton"));
        Settle(window);
    }

    private static T KbByAutomation<T>(KnowledgeBaseWindow window, string name) where T : DependencyObject =>
        Descendants<T>(window).FirstOrDefault(element => AutomationProperties.GetName(element) == name)
        ?? throw new InvalidOperationException("automation element not found: " + name);

    private static TextBox KbValueBox(KnowledgeBaseWindow window, string fieldName) =>
        KbByAutomation<TextBox>(window, "字段值：" + fieldName);

    private static void SetKbValueText(KnowledgeBaseWindow window, string fieldName, string text)
    {
        KbValueBox(window, fieldName).Text = text;
        Settle(window);
    }

    private static void SetKbSingleReference(KnowledgeBaseWindow window, string fieldName, int index)
    {
        var combo = KbByAutomation<ComboBox>(window, "字段值：" + fieldName);
        combo.SelectedIndex = index;
        Settle(window);
    }

    private static void SetKbCheck(KnowledgeBaseWindow window, string name, bool value)
    {
        KbByAutomation<CheckBox>(window, name).IsChecked = value;
        Settle(window);
    }

    private static void SetKbComboIndex(KnowledgeBaseWindow window, string name, int index)
    {
        KbByAutomation<ComboBox>(window, name).SelectedIndex = index;
        Settle(window);
    }

    private static void SetField(object instance, string name, object? value) =>
        (typeof(WriterWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("field not found: " + name)).SetValue(instance, value);

    private static object? Invoke(object instance, string method, params object[] arguments) =>
        (typeof(WriterWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("method not found: " + method)).Invoke(instance, arguments);

    private static FrameworkElement Page(TextBox editor) =>
        (FrameworkElement)VisualTreeHelper.GetParent(editor);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static bool IsInPane(UIElement element, Border pane) => pane.IsAncestorOf(element);

    private static void RaiseClick(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));

    private static void RaisePreviewMouseDown(UIElement target)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
        target.RaiseEvent(args);
    }

    private static void PressKey(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target)
            ?? throw new InvalidOperationException("no presentation source for key input");
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        { RoutedEvent = Keyboard.KeyDownEvent });
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        { RoutedEvent = Keyboard.KeyUpEvent });
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS: " : "FAIL: ") + name);
        if (!condition) Failures.Add(name);
    }
}



