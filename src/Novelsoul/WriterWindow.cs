using System.IO;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;
public sealed class WriterWindow : Window
{
    private const double DefaultToolWidth = 240, MinUserToolWidth = 150, MaxUserToolWidth = 520;
    private const double MinEditorWidth = 220, PageHorizontalMargins = 36, SplitterWidth = 6, ToolWidthStep = 10;
    private readonly BookStore store;
    private readonly List<Book> books;
    private readonly ListBox shelf = new(), chapters = new(), settingsList = new();
    private readonly TextBox title = new(), editor = new();
    private readonly TextBox chapterSearch = new(), settingSearch = new();
    private readonly TextBlock chapterResults = new(), settingResults = new();
    private readonly TextBlock status = new(), count = new();
    private readonly TextBlock breadcrumb = new(), editMode = new();
    private readonly Button newChapter, newVolume, moveUp, moveDown, newSetting, backToChapter;
    private readonly TextBlock bookTotalWords = new() { FontSize = 11, Margin = new Thickness(0, 3, 0, 2), HorizontalAlignment = HorizontalAlignment.Center };
    private Button outlineToggle = null!;
    private ColumnDefinition outlineSplitColumn = null!, outlineColumn = null!;
    private GridSplitter outlineSplitter = null!;
    private ChapterOutlinePanel outlinePanel = null!;
    private bool outlineVisible;
    private Point chapterDragStart;
    private Entry? draggedChapter;
    private readonly Button knowledgeButton, settingCardButton;
    private readonly TextBlock knowledgeSummary = new();
    private readonly Button navToggle, toolToggle;
    private readonly Button characterTab;
    private readonly Grid layout = new();
    private readonly LocalizedWindow localizer = new();
    private MenuItem languageMenu = null!;
    private ComboBox characterType = null!;
    private TextBox characterSearch = null!;
    private ListBox characterCards = null!;
    private TextBlock characterEmpty = null!, characterCount = null!;
    private Button characterOpen = null!;
    private Grid characterBody = null!, toolTabs = null!;
    private readonly Dictionary<Guid, Guid> characterTypesByBook = new();
    private bool characterRefreshing, characterMissingType, characterOpening;
    private readonly ColumnDefinition shelfColumn = new(), indexColumn = new(), writingColumn = new(),
        splitColumn = new(), toolColumn = new();
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private Border shelfFrame = null!, indexFrame = null!, toolFrame = null!;
    private Thumb toolSplitter = null!;
    private Grid mapHost = null!;
    private Border mapCanvas = null!;
    private TextBlock mapHint = null!, battleHint = null!;
    private MapSurface mapSurface = null!;
    private Border mapInfo = null!;
    private TextBlock mapInfoTitle = null!, mapInfoNotes = null!;
    private Button editMapButton = null!, mapOpenCard = null!, mapInfoClose = null!;
    private MapEditorWindow? mapEditor;
    private DockPanel settingsPanel = null!;
    private StackPanel characterPanel = null!, battlePanel = null!;
    private MemoPanel memoPanel = null!;
    private CharacterPanel characterHost = null!;
    private AiPanel aiPanel = null!;
    private Button memoTab = null!, aiTab = null!;
    private GridLength shelfWidth = new(174), indexWidth = new(228);
    private ListBox? navigationListBeforeToggle;
    private IInputElement? focusBeforeToggle;
    private bool draggingToolWidth;
    private bool navCollapsed;
    private bool toolsCollapsed = true;
    // 用户选定宽度 survives collapsing, reopening and window shrinking; 当前显示宽度 is derived from
    // it and the space the window actually has, so a temporarily compressed rail never overwrites it.
    private double userToolWidth = DefaultToolWidth;
    private RightSection rightSection = RightSection.Memo;
    private Book? currentBook;
    private Entry? currentEntry;
    private KnowledgeBaseWindow? knowledgeWindow;
    private bool loading, dirty, chapterSearchActive, settingSearchActive;
    private string chapterQuery = "", settingQuery = "";
    private readonly Dictionary<Guid, Guid> lastChapters = new();
    private readonly HashSet<Guid> deletedBooks = new();
    private readonly List<MemoTileWindow> memoTiles = new();
    private CodexWindow? codexWindow;
    public CodexWindow? ActiveCodexWindow => codexWindow;
    private AiReviewWindow? aiReviewWindow;
    public AiReviewWindow? ActiveAiReviewWindow => aiReviewWindow;
    private AiImagePromptWindow? aiImagePromptWindow;
    public AiImagePromptWindow? ActiveAiImagePromptWindow => aiImagePromptWindow;
    private AiComicScriptWindow? aiComicScriptWindow;
    public AiComicScriptWindow? ActiveAiComicScriptWindow => aiComicScriptWindow;
    private AiMapPlanWindow? aiMapPlanWindow;
    public AiMapPlanWindow? ActiveAiMapPlanWindow => aiMapPlanWindow;
    private AiAskBookWindow? aiAskBookWindow;
    public AiAskBookWindow? ActiveAiAskBookWindow => aiAskBookWindow;
    private AiConsistencyWindow? aiConsistencyWindow;
    public AiConsistencyWindow? ActiveAiConsistencyWindow => aiConsistencyWindow;
    private AiDatasetExportWindow? aiDatasetExportWindow;
    public AiDatasetExportWindow? ActiveAiDatasetExportWindow => aiDatasetExportWindow;
    private FindReplaceWindow? findReplaceWindow;
    public FindReplaceWindow? ActiveFindReplaceWindow => findReplaceWindow;
    private ChapterSnapshotWindow? snapshotWindow;
    public ChapterSnapshotWindow? ActiveSnapshotWindow => snapshotWindow;
    private WritingStatsWindow? writingStatsWindow;
    public WritingStatsWindow? ActiveWritingStatsWindow => writingStatsWindow;
    private TimelineWindow? timelineWindow;
    public TimelineWindow? ActiveTimelineWindow => timelineWindow;
    private Button timelineButton = null!;
    private MenuItem timelineMenuItem = null!;
    private WritingStatsData writingStats = new();
    private readonly FocusTimerState focusTimerState = new();
    private readonly DispatcherTimer statsSaveDebounce = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer focusTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<Guid, DateTimeOffset> lastAutoSnapshotAt = new();
    private int lastTrackedChapterWords;
    private Button findButton = null!, snapshotButton = null!;
    private Button statsTodayButton = null!, focusTimerButton = null!;
    private TextBlock statsTodayText = null!, focusTimerCapsuleText = null!;
    private ProgressBar statsTodayProgress = null!;
    private MenuItem findMenuItem = null!, snapshotMenuItem = null!, statsMenuItem = null!;
    private ComboBox fontSizeBox = null!;
    private DockPanel selectionBar = null!;
    private Button selectionToMemoButton = null!, selectionLinkCharButton = null!, returnToSourceButton = null!;
    private MenuItem ctxCut = null!, ctxCopy = null!, ctxPaste = null!, ctxSelectAll = null!, ctxToMemo = null!, ctxLinkChar = null!, ctxScenePrompt = null!, ctxComicExcerpt = null!;
    private WorkspaceState workspaceState = new();
    private readonly DispatcherTimer stateSaveDebounce = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private (Guid BookId, EntryViewState State)? pendingEntryRestore;
    private bool restoringEntryView, restoringWorkspace;
    private JumpReturnTarget? lastJumpReturn;
    private MenuItem deleteMenuItem = null!, shelfDeleteMenuItem = null!, trashMenuItem = null!, shelfTrashMenuItem = null!, oldDataMenuItem = null!;
    private MenuItem aiImagePromptMenuItem = null!, aiComicScriptMenuItem = null!, aiMapPlanMenuItem = null!, aiAskBookMenuItem = null!, aiConsistencyMenuItem = null!, aiDatasetExportMenuItem = null!;
    private MenuItem showcaseMenu = null!, showcaseBothItem = null!, showcaseZhItem = null!, showcaseJaItem = null!;
    private Func<Book, bool>? confirmDelete = null;
    private DeleteBookDialog? deleteDialog;
    private TrashWindow? trashWindow;
    private Action<string, string>? notice = null;
    internal Func<string, string?>? ChooseRecoveryFolder { get; set; }
    internal Func<string?>? PickSmartImportFile { get; set; }
    internal Action<TxtImportDialog>? ConfigureSmartImportDialog { get; set; }
    private Func<string, string, string?>? ask = null;

    public WriterWindow() : this(new BookStore()) { }

    internal WriterWindow(BookStore store)
    {
        Localization.EnsureLoaded();
        this.store = store;
        Title = T("W.WindowTitle"); Width = 1150; Height = 760; MinWidth = 760; MinHeight = 520;
        Background = ColorBrush(0xF4F3EC);
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI"); FontSize = 14;
        UseLayoutRounding = true;
        var errors = new List<string>(); books = store.Load(errors);

        var grid = layout; Content = grid;
        shelfColumn.Width = new GridLength(174);
        indexColumn.Width = new GridLength(228);
        toolColumn.Width = new GridLength(0);
        grid.ColumnDefinitions.Add(shelfColumn);
        grid.ColumnDefinitions.Add(indexColumn);
        grid.ColumnDefinitions.Add(writingColumn);
        grid.ColumnDefinitions.Add(splitColumn);
        grid.ColumnDefinitions.Add(toolColumn);
        splitColumn.Width = new GridLength(0);
        grid.SizeChanged += (_, _) => UpdateToolWidth();
        // Inside SizeChanged the grid can still report a mid-layout width. Re-check at the end of
        // every layout pass so 当前显示宽度 always matches the space that actually remains.
        layout.LayoutUpdated += (_, _) => UpdateToolWidth();
        var bookshelf = AddPane(grid, 0, ColorBrush(0xF0F0E8), out shelfFrame);
        AddTop(bookshelf, new TextBlock { Text = T("W.Brand"), FontSize = 27, FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Accent"), Margin = new Thickness(7, 5, 0, 20) });
        AddTop(bookshelf, new TextBlock { Text = T("W.Shelf"), FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Muted"), Margin = new Thickness(8, 0, 0, 8) });
        var newBook = MakeButton(T("W.NewBook"), NewBook);
        DockPanel.SetDock(newBook, Dock.Bottom); bookshelf.Children.Add(newBook);
        shelf.DisplayMemberPath = nameof(Book.Title);
        bookshelf.Children.Add(shelf);
        var shelfMenu = new ContextMenu();
        shelfDeleteMenuItem = new MenuItem { Header = T("W.DeleteBook") };
        shelfDeleteMenuItem.Click += (_, _) => DeleteCurrentBook();
        shelfTrashMenuItem = new MenuItem { Header = T("W.TrashMenu") };
        shelfTrashMenuItem.Click += (_, _) => OpenTrash();
        shelfMenu.Items.Add(shelfDeleteMenuItem);
        shelfMenu.Items.Add(shelfTrashMenuItem);
        shelfMenu.Opened += (_, _) => UpdateDeleteActions();
        shelf.ContextMenu = shelfMenu;
        shelf.SetValue(AutomationProperties.HelpTextProperty, T("W.DeleteHelp"));

        var index = AddPane(grid, 1, ColorBrush(0xF7F6F0), out indexFrame);
        AddTop(index, new Label { Content = T("W.SearchChapterLabel"), Target = chapterSearch, Foreground = Theme("Muted") });
        AddTop(index, chapterSearch);
        var chapterSearchButtons = new StackPanel { Orientation = Orientation.Horizontal };
        AddTop(index, chapterSearchButtons);
        chapterSearchButtons.Children.Add(MakeButton(T("W.Search"), ApplyChapterSearch));
        chapterSearchButtons.Children.Add(MakeButton(T("W.Clear"), () => { chapterSearch.Clear(); ApplyChapterSearch(); }));
        chapterResults.Foreground = Theme("Muted");
        chapterResults.TextWrapping = TextWrapping.Wrap;
        chapterResults.Margin = new Thickness(6, 3, 0, 4);
        AddTop(index, chapterResults);
        // The old chapter/settings tabs are gone: the left column only lists chapters.
        var chapterHeader = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var chapterActions = new StackPanel { Orientation = Orientation.Horizontal };
        newVolume = MakeButton(T("Vol.NewButton"), () => PromptCreateVolume());
        newVolume.Padding = new Thickness(6, 4, 6, 4);
        newVolume.Margin = new Thickness(0, 0, 4, 0);
        newVolume.SetValue(AutomationProperties.NameProperty, T("Vol.NewAutomation"));
        newVolume.SetValue(AutomationProperties.AutomationIdProperty, "Writer.NewVolumeButton");
        newChapter = MakeButton(T("W.NewChapter"), NewChapter);
        newChapter.Padding = new Thickness(6, 4, 6, 4);
        newChapter.SetValue(AutomationProperties.NameProperty, T("W.NewChapterAutomation"));
        chapterActions.Children.Add(newVolume);
        chapterActions.Children.Add(newChapter);
        DockPanel.SetDock(chapterActions, Dock.Right);
        chapterHeader.Children.Add(chapterActions);
        chapterHeader.Children.Add(new TextBlock { Text = T("W.Chapters"), FontWeight = FontWeights.SemiBold,
            Foreground = Theme("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) });
        AddTop(index, chapterHeader);
        var chapterBottom = new StackPanel();
        var ordering = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        moveUp = MakeButton(T("W.MoveUp"), () => MoveChapter(-1));
        moveDown = MakeButton(T("W.MoveDown"), () => MoveChapter(1));
        ordering.Children.Add(moveUp); ordering.Children.Add(moveDown);
        bookTotalWords.Foreground = Theme("Muted");
        chapterBottom.Children.Add(ordering);
        chapterBottom.Children.Add(bookTotalWords);
        DockPanel.SetDock(chapterBottom, Dock.Bottom); index.Children.Add(chapterBottom);
        chapters.DisplayMemberPath = nameof(Entry.Title);
        ConfigureChapterGroupingAndDragDrop();
        index.Children.Add(chapters);
        chapterSearch.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            ApplyChapterSearch();
            e.Handled = true;
        };

        var writing = new DockPanel { Background = Theme("Paper") };
        Grid.SetColumn(writing, 2); grid.Children.Add(writing);
        var toolbar = new DockPanel { Margin = new Thickness(14, 10, 14, 6) };
        var menu = new Menu { Background = Brushes.Transparent, Foreground = Theme("Accent"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(menu, Dock.Right); toolbar.Children.Add(menu);
        var more = new MenuItem { Header = T("W.More"), Padding = new Thickness(9, 6, 9, 6) };
        menu.Items.Add(more);
        AddMenu(more, T("W.SaveNow"), () => Save());
        findMenuItem = AddMenu(more, T("Find.Menu"), () => OpenFindReplaceWindow(focusReplace: false));
        snapshotMenuItem = AddMenu(more, T("Snap.Menu"), () => OpenChapterSnapshotWindow());
        statsMenuItem = AddMenu(more, T("Stats.Menu"), () => OpenWritingStatsWindow());
        timelineMenuItem = AddMenu(more, T("Tl.Menu"), () => OpenTimelineWindow());
        AddMenu(more, T("Codex.OpenWindowMenu"), () => OpenCodexWindow(null));
        AddMenu(more, T("W.AiReviewMenu"), () => OpenAiReviewWindow(autoExtractCurrent: false));
        aiImagePromptMenuItem = AddMenu(more, T("W.AiImagePromptMenu"), () => OpenAiImagePromptWindow());
        aiComicScriptMenuItem = AddMenu(more, T("W.AiComicScriptMenu"), () => OpenAiComicScriptWindow());
        aiMapPlanMenuItem = AddMenu(more, T("Ai22.Menu.MapPlan"), () => OpenAiMapPlanWindow());
        aiAskBookMenuItem = AddMenu(more, T("Ai22.Menu.AskBook"), () => OpenAiAskBookWindow());
        aiConsistencyMenuItem = AddMenu(more, T("Ai22.Menu.Consistency"), () => OpenAiConsistencyWindow());
        aiDatasetExportMenuItem = AddMenu(more, T("Ai23.Menu.DatasetExport"), () => OpenAiDatasetExportWindow());
        AddMenu(more, T("W.Knowledge"), OpenKnowledge);
        oldDataMenuItem = AddMenu(more, T("W.OldData"), OpenOldData);
        AddMenu(more, T("W.EditMap"), OpenMapEditor);
        AddMenu(more, T("W.RenameBook"), RenameBook);
        deleteMenuItem = AddMenu(more, T("W.DeleteBook"), DeleteCurrentBook);
        deleteMenuItem.SetValue(AutomationProperties.NameProperty, T("W.DeleteAutomation"));
        more.Items.Add(new Separator());
        showcaseMenu = new MenuItem { Header = T("W.ShowcaseMenu") };
        showcaseBothItem = AddMenu(showcaseMenu, T("W.ShowcaseImportBoth"), () => ImportAllShowcaseBooks());
        showcaseZhItem = AddMenu(showcaseMenu, T("W.ShowcaseImportZh"), () => ImportShowcaseBook(ShowcaseEdition.Chinese));
        showcaseJaItem = AddMenu(showcaseMenu, T("W.ShowcaseImportJa"), () => ImportShowcaseBook(ShowcaseEdition.Japanese));
        more.Items.Add(showcaseMenu);
        AddMenu(more, T("W.ImportSmartTxt"), ImportSmartTxt);
        AddMenu(more, T("W.ImportTxt"), ImportChapter);
        AddMenu(more, T("W.ExportCurrent"), Export);
        AddMenu(more, T("W.ExportWholeBook"), ExportBook);
        more.Items.Add(new Separator());
        AddMenu(more, T("W.BackupBook"), BackupBook);
        AddMenu(more, T("W.RestoreBackup"), RestoreBook);
        trashMenuItem = AddMenu(more, T("W.TrashMenu"), OpenTrash);
        AddMenu(more, T("W.OpenDataFolder"), OpenDataFolder);
        more.Items.Add(new Separator());
        languageMenu = new MenuItem { Header = T("W.Language") };
        more.Items.Add(languageMenu);
        // The left toolbar items wrap when the writing column gets narrow (right rail open at 850x500).
        var toolbarItems = new WrapPanel { Orientation = Orientation.Horizontal };
        navToggle = MakeButton(T("W.NavCollapse"), ToggleNavigation);
        navToggle.Margin = new Thickness(0, 0, 8, 0);
        navToggle.PreviewMouseLeftButtonDown += (_, _) => RememberFocusBeforeToggle();
        toolbarItems.Children.Add(navToggle);
        toolToggle = MakeButton(T("W.RailExpand"), ToggleTools);
        toolToggle.Margin = new Thickness(0, 0, 8, 0);
        toolbarItems.Children.Add(toolToggle);
        UpdateNavigationToggle();
        var typography = new StackPanel { Orientation = Orientation.Horizontal };
        fontSizeBox = new ComboBox { ItemsSource = WorkspaceState.AllowedFontSizes, SelectedItem = WorkspaceState.DefaultFontSize,
            Width = 62, VerticalAlignment = VerticalAlignment.Center };
        typography.Children.Add(new Label { Content = T("W.FontSize"), Target = fontSizeBox, Foreground = Theme("Muted") });
        typography.Children.Add(fontSizeBox);
        fontSizeBox.SelectionChanged += (_, _) =>
        {
            if (fontSizeBox.SelectedItem is int size)
            {
                editor.FontSize = size;
                if (!restoringWorkspace)
                {
                    workspaceState.FontSize = size;
                    ScheduleWorkspaceStateSave();
                }
            }
        };
        toolbarItems.Children.Add(typography);
        outlineToggle = MakeButton(T("Outline.Toggle"), () => ToggleOutlinePanel());
        outlineToggle.Margin = new Thickness(8, 0, 0, 0);
        outlineToggle.SetValue(AutomationProperties.NameProperty, T("Outline.Heading"));
        outlineToggle.SetValue(AutomationProperties.AutomationIdProperty, "Writer.OutlineToggle");
        toolbarItems.Children.Add(outlineToggle);
        findButton = MakeButton(T("Find.ToolbarButton"), () => OpenFindReplaceWindow(focusReplace: false));
        findButton.Padding = new Thickness(6, 4, 6, 4);
        findButton.Margin = new Thickness(6, 0, 0, 0);
        findButton.SetValue(AutomationProperties.AutomationIdProperty, "Writer.FindButton");
        toolbarItems.Children.Add(findButton);
        snapshotButton = MakeButton(T("Snap.ToolbarButton"), () => OpenChapterSnapshotWindow());
        snapshotButton.Padding = new Thickness(6, 4, 6, 4);
        snapshotButton.Margin = new Thickness(4, 0, 0, 0);
        snapshotButton.SetValue(AutomationProperties.AutomationIdProperty, "Writer.SnapshotButton");
        toolbarItems.Children.Add(snapshotButton);
        timelineButton = MakeButton(T("Tl.ToolbarButton"), () => OpenTimelineWindow());
        timelineButton.Padding = new Thickness(6, 4, 6, 4);
        timelineButton.Margin = new Thickness(4, 0, 0, 0);
        timelineButton.SetValue(AutomationProperties.AutomationIdProperty, "Writer.TimelineButton");
        toolbarItems.Children.Add(timelineButton);
        toolbar.Children.Add(toolbarItems);
        AddTop(writing, toolbar);

        var footer = new DockPanel { Margin = new Thickness(18, 9, 18, 10) };
        status.Foreground = count.Foreground = Theme("Muted");
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = status });
        count.Margin = new Thickness(10, 0, 0, 0);
        statsTodayText = new TextBlock { FontSize = 11.5, Foreground = Theme("Muted"), VerticalAlignment = VerticalAlignment.Center };
        statsTodayProgress = new ProgressBar { Width = 44, Height = 5, Minimum = 0, Maximum = 1, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var statsTodayStack = new StackPanel { Orientation = Orientation.Horizontal };
        statsTodayStack.Children.Add(statsTodayText);
        statsTodayStack.Children.Add(statsTodayProgress);
        statsTodayButton = new Button
        {
            Content = statsTodayStack,
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(8, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = Theme("Line"),
            ToolTip = T("Stats.FooterTip")
        };
        statsTodayButton.SetValue(AutomationProperties.AutomationIdProperty, "Writer.StatsTodayButton");
        statsTodayButton.Click += (_, _) => OpenWritingStatsWindow();
        focusTimerCapsuleText = new TextBlock { FontSize = 11.5, Foreground = Theme("Accent"), VerticalAlignment = VerticalAlignment.Center };
        focusTimerButton = new Button
        {
            Content = focusTimerCapsuleText,
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(4, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = Theme("Line"),
            ToolTip = T("Stats.FooterTip")
        };
        focusTimerButton.SetValue(AutomationProperties.AutomationIdProperty, "Writer.FocusTimerButton");
        focusTimerButton.Click += (_, _) => OpenWritingStatsWindow();
        DockPanel.SetDock(footer, Dock.Bottom); writing.Children.Add(footer);
        DockPanel.SetDock(count, Dock.Right); footer.Children.Add(count);
        DockPanel.SetDock(focusTimerButton, Dock.Right); footer.Children.Add(focusTimerButton);
        DockPanel.SetDock(statsTodayButton, Dock.Right); footer.Children.Add(statsTodayButton);
        footer.Children.Add(status);

        var writingSplit = new Grid();
        writingSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 220 });
        outlineSplitColumn = new ColumnDefinition { Width = new GridLength(0) };
        outlineColumn = new ColumnDefinition { Width = new GridLength(0) };
        writingSplit.ColumnDefinitions.Add(outlineSplitColumn);
        writingSplit.ColumnDefinitions.Add(outlineColumn);
        writing.Children.Add(writingSplit);

        var page = new DockPanel { MaxWidth = 790, Margin = new Thickness(18, 14, 18, 10) };
        Grid.SetColumn(page, 0);
        writingSplit.Children.Add(page);

        outlineSplitter = new GridSplitter
        {
            Width = 5,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Theme("Line"),
            ResizeDirection = GridResizeDirection.Columns,
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(outlineSplitter, 1);
        writingSplit.Children.Add(outlineSplitter);

        outlinePanel = new ChapterOutlinePanel { Visibility = Visibility.Collapsed };
        outlinePanel.CloseRequested += () => ToggleOutlinePanel(false);
        outlinePanel.SaveRequested = () =>
        {
            dirty = true;
            return Save();
        };
        Grid.SetColumn(outlinePanel, 2);
        writingSplit.Children.Add(outlinePanel);
        var crumbRow = new DockPanel { Margin = new Thickness(8, 0, 8, 8) };
        editMode.FontWeight = FontWeights.SemiBold;
        editMode.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(editMode, Dock.Right);
        crumbRow.Children.Add(editMode);
        breadcrumb.Foreground = Theme("Accent");
        breadcrumb.TextTrimming = TextTrimming.CharacterEllipsis;
        crumbRow.Children.Add(breadcrumb);
        AddTop(page, crumbRow);
        title.FontSize = 30; title.FontWeight = FontWeights.SemiBold;
        title.BorderThickness = new Thickness(0, 0, 0, 1);
        title.Margin = new Thickness(0, 0, 0, 8);
        title.SetValue(AutomationProperties.NameProperty, T("W.EntryTitleAutomation"));
        AddTop(page, title);

        selectionBar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
        returnToSourceButton = MakeButton(T("W.ReturnToMemo"), ReturnToJumpSource);
        returnToSourceButton.Padding = new Thickness(8, 3, 8, 3);
        returnToSourceButton.FontSize = 12;
        returnToSourceButton.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(returnToSourceButton, Dock.Right);
        selectionBar.Children.Add(returnToSourceButton);

        var selectionActions = new WrapPanel { Orientation = Orientation.Horizontal };
        selectionToMemoButton = MakeButton(T("W.SelectionToMemo"), SaveSelectionAsMemo);
        selectionToMemoButton.Padding = new Thickness(8, 3, 8, 3);
        selectionToMemoButton.Margin = new Thickness(0, 0, 6, 0);
        selectionToMemoButton.FontSize = 12;
        selectionToMemoButton.ToolTip = T("W.SelectionToMemoTip");
        selectionToMemoButton.SetValue(AutomationProperties.NameProperty, T("W.SelectionToMemo"));

        selectionLinkCharButton = MakeButton(T("W.SelectionLinkChar"), LinkSelectionToCharacter);
        selectionLinkCharButton.Padding = new Thickness(8, 3, 8, 3);
        selectionLinkCharButton.FontSize = 12;
        selectionLinkCharButton.ToolTip = T("W.SelectionLinkCharTip");
        selectionLinkCharButton.SetValue(AutomationProperties.NameProperty, T("W.SelectionLinkChar"));

        selectionActions.Children.Add(selectionToMemoButton);
        selectionActions.Children.Add(selectionLinkCharButton);
        selectionBar.Children.Add(selectionActions);
        AddTop(page, selectionBar);

        editor.FontSize = 18; editor.AcceptsReturn = true; editor.AcceptsTab = true;
        editor.FontFamily = new FontFamily("Microsoft YaHei UI");
        editor.TextWrapping = TextWrapping.Wrap; editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        editor.BorderThickness = new Thickness(0);
        editor.SetValue(AutomationProperties.NameProperty, T("W.BodyAutomation"));
        editor.SelectionChanged += (_, _) => UpdateSelectionActionState();
        editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnEditorScrollChanged));
        BuildEditorContextMenu();
        page.Children.Add(editor);

        // The separator is added before the rail so Tab reaches it before the rail's controls.
        // It only occupies a column and hit-tests while the rail is open.
        toolSplitter = new Thumb
        {
            Width = SplitterWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = Cursors.SizeWE,
            Focusable = true,
            // Collapsed by default: no column width, no hit-testing, and not in the Tab order.
            IsTabStop = false,
            Visibility = Visibility.Collapsed,
            Template = SplitterTemplate(),
            ToolTip = T("W.SplitterTip")
        };
        Grid.SetColumn(toolSplitter, 3);
        toolSplitter.SetValue(AutomationProperties.NameProperty, T("W.SplitterAutomation"));
        toolSplitter.SetValue(AutomationProperties.HelpTextProperty, T("W.SplitterHelp"));
        toolSplitter.DragStarted += (_, _) => draggingToolWidth = true;
        toolSplitter.DragDelta += (_, e) => NudgeToolWidth(-e.HorizontalChange);
        toolSplitter.DragCompleted += (_, _) => draggingToolWidth = false;
        toolSplitter.KeyDown += ToolSplitterKeyDown;
        grid.Children.Add(toolSplitter);

        // Right rail: settings/search/new setting on top, a square map canvas below. The rail is
        // still collapsed by default; 角色/对战 stay as placeholders in the same upper area.
        var tools = AddPane(grid, 4, Theme("Paper"), out toolFrame, borderOnRight: false);
        var toolBody = new Grid();
        toolBody.RowDefinitions.Add(new RowDefinition { MinHeight = 330 });
        toolBody.RowDefinitions.Add(new RowDefinition());
        tools.Children.Add(toolBody);

        var upper = new Grid();
        upper.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        upper.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(upper, 0); toolBody.Children.Add(upper);

        toolTabs = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        toolTabs.ColumnDefinitions.Add(new ColumnDefinition());
        toolTabs.ColumnDefinitions.Add(new ColumnDefinition());
        toolTabs.ColumnDefinitions.Add(new ColumnDefinition());
        memoTab = MakeToolTab(T("Memo.Tab"), RightSection.Memo);
        characterTab = MakeToolTab(T("Char.Tab"), RightSection.Character);
        aiTab = MakeToolTab(T("Ai.Tab"), RightSection.Ai);
        Grid.SetColumn(memoTab, 0); Grid.SetColumn(characterTab, 1); Grid.SetColumn(aiTab, 2);
        toolTabs.Children.Add(memoTab); toolTabs.Children.Add(characterTab); toolTabs.Children.Add(aiTab);
        upper.Children.Add(toolTabs);

        // day16: the upper rail holds memos, characters and the local-AI placeholder. The old
        // generic setting browser and the themed template flow left the main window; the settings
        // panel below is still built (for the read-only archive entry) but stays detached.
        memoPanel = new MemoPanel { Visibility = Visibility.Collapsed };
        memoPanel.SaveRequested = SaveMemoDraft;
        memoPanel.OpenTileRequested = OpenMemoTile;
        memoPanel.OpenCodexRequested = OpenCodexWindow;
        memoPanel.MemoChanged = id => { SyncMemoTiles(id); codexWindow?.SyncFromBook(); };
        memoPanel.QuickCaptureRequested = OpenQuickMemo;
        memoPanel.JumpToSourceRequested = (memoId, source) => JumpToSource(
            source.EntryId, source.Excerpt, source.StartOffset, source.Length,
            new JumpReturnTarget(currentBook?.Id ?? Guid.Empty, JumpReturnKind.Memo, memoId));
        Grid.SetRow(memoPanel, 1); upper.Children.Add(memoPanel);

        settingsPanel = new DockPanel();
        Grid.SetRow(settingsPanel, 1);
        settingSearch.SetValue(AutomationProperties.NameProperty, T("W.SettingSearchAutomation"));
        settingSearch.SetValue(AutomationProperties.HelpTextProperty, T("W.SettingSearchHelp"));
        AddTop(settingsPanel, settingSearch);
        var settingSearchButtons = new StackPanel { Orientation = Orientation.Horizontal };
        AddTop(settingsPanel, settingSearchButtons);
        settingSearchButtons.Children.Add(MakeButton(T("W.Search"), ApplySettingSearch));
        settingSearchButtons.Children.Add(MakeButton(T("W.Clear"), () => { settingSearch.Clear(); ApplySettingSearch(); }));
        settingResults.Foreground = Theme("Muted");
        settingResults.TextWrapping = TextWrapping.Wrap;
        settingResults.Margin = new Thickness(6, 3, 0, 4);
        AddTop(settingsPanel, settingResults);
        knowledgeSummary.Foreground = Theme("Muted");
        knowledgeSummary.TextWrapping = TextWrapping.NoWrap;
        knowledgeSummary.TextTrimming = TextTrimming.CharacterEllipsis;
        knowledgeSummary.FontSize = 11.5;
        knowledgeSummary.VerticalAlignment = VerticalAlignment.Center;
        knowledgeSummary.Margin = new Thickness(4, 0, 4, 0);
        var knowledgeActions = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        knowledgeActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        knowledgeActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        knowledgeActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        knowledgeActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        knowledgeButton = MakeButton(T("W.Knowledge"), OpenKnowledge);
        knowledgeButton.Padding = new Thickness(4, 4, 4, 4);
        knowledgeButton.Margin = new Thickness(0, 2, 2, 0);
        knowledgeButton.FontSize = 11.5;
        knowledgeButton.SetValue(AutomationProperties.NameProperty, T("W.OpenKnowledgeAutomation"));
        knowledgeButton.ToolTip = T("W.KnowledgeTooltip");
        settingCardButton = MakeButton(T("W.SaveAsCard"), SettingToCard);
        settingCardButton.Padding = new Thickness(4, 4, 4, 4);
        settingCardButton.Margin = new Thickness(2, 2, 0, 0);
        settingCardButton.FontSize = 11.5;
        settingCardButton.SetValue(AutomationProperties.NameProperty, T("W.SaveAsCardAutomation"));
        settingCardButton.ToolTip = T("W.SaveAsCardTooltip");
        Grid.SetRow(knowledgeSummary, 0);
        Grid.SetColumnSpan(knowledgeSummary, 2);
        Grid.SetRow(knowledgeButton, 1); Grid.SetRow(settingCardButton, 1);
        Grid.SetColumn(knowledgeButton, 0); Grid.SetColumn(settingCardButton, 1);
        knowledgeActions.Children.Add(knowledgeSummary);
        knowledgeActions.Children.Add(knowledgeButton); knowledgeActions.Children.Add(settingCardButton);
        AddTop(settingsPanel, knowledgeActions);
        var settingActions = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        settingActions.ColumnDefinitions.Add(new ColumnDefinition());
        settingActions.ColumnDefinitions.Add(new ColumnDefinition());
        newSetting = MakeButton(T("W.NewSetting"), NewSetting);
        newSetting.Padding = new Thickness(6, 4, 6, 4);
        newSetting.SetValue(AutomationProperties.NameProperty, T("W.NewSettingAutomation"));
        backToChapter = MakeButton(T("W.BackToChapter"), BackToChapter);
        backToChapter.Padding = new Thickness(6, 4, 6, 4);
        backToChapter.SetValue(AutomationProperties.NameProperty, T("W.BackToChapter"));
        Grid.SetColumn(newSetting, 0); Grid.SetColumn(backToChapter, 1);
        settingActions.Children.Add(newSetting); settingActions.Children.Add(backToChapter);
        AddTop(settingsPanel, settingActions);
        settingsList.DisplayMemberPath = nameof(Entry.Title);
        settingsList.GroupStyle.Add((GroupStyle)Application.Current.FindResource("EntryGroupStyle"));
        settingsPanel.Children.Add(settingsList);
        settingSearch.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            ApplySettingSearch();
            e.Handled = true;
        };

        characterPanel = new StackPanel { Visibility = Visibility.Collapsed };
        characterBody = new Grid { Margin = new Thickness(2, 0, 4, 0) };
        for (int row = 0; row < 4; row++) characterBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        characterBody.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        characterBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        characterBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var typeLabel = new Label { Content = T("W.CharacterTypeLabel"), Foreground = Theme("Muted"), Padding = new Thickness(0) };
        Grid.SetRow(typeLabel, 0); characterBody.Children.Add(typeLabel);
        characterType = new ComboBox
        {
            DisplayMemberPath = nameof(KbType.Name), Margin = new Thickness(0, 0, 0, 6)
        };
        characterType.SetValue(AutomationProperties.NameProperty, T("W.CharacterTypeAutomation"));
        characterType.SetValue(AutomationProperties.HelpTextProperty, T("W.CharacterTypeHelp"));
        typeLabel.Target = characterType;
        characterType.SelectionChanged += (_, _) =>
        {
            if (characterRefreshing) return;
            if (characterType.SelectedItem is KbType type && currentBook != null)
                characterTypesByBook[currentBook.Id] = type.Id;
            characterMissingType = false;
            UpdateCharacterCards();
        };
        Grid.SetRow(characterType, 1); characterBody.Children.Add(characterType);
        characterSearch = new TextBox
        {
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = T("W.CharacterSearchPlaceholder")
        };
        characterSearch.SetValue(AutomationProperties.NameProperty, T("W.CharacterSearchAutomation"));
        characterSearch.SetValue(AutomationProperties.HelpTextProperty, T("W.CharacterSearchHelp"));
        characterSearch.TextChanged += (_, _) => UpdateCharacterCards();
        Grid.SetRow(characterSearch, 2); characterBody.Children.Add(characterSearch);
        characterCount = new TextBlock { Foreground = Theme("Muted"), Margin = new Thickness(2, 0, 0, 4), FontSize = 11.5 };
        Grid.SetRow(characterCount, 3); characterBody.Children.Add(characterCount);
        var listLayer = new Grid { MinHeight = 80 };
        characterCards = new ListBox
        {
            DisplayMemberPath = nameof(KbCard.Title)
        };
        characterCards.SetValue(AutomationProperties.NameProperty, T("W.CharacterListAutomation"));
        characterCards.SetValue(AutomationProperties.HelpTextProperty, T("W.CharacterListHelp"));
        characterCards.PreviewMouseLeftButtonUp += (_, e) =>
        {
            var item = ItemsControl.ContainerFromElement(characterCards, e.OriginalSource as DependencyObject) as ListBoxItem;
            if (item?.DataContext is not KbCard card) return;
            characterCards.SelectedItem = card;
            OpenCharacterCard();
        };
        characterCards.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            OpenCharacterCard();
            e.Handled = true;
        };
        listLayer.Children.Add(characterCards);
        characterEmpty = new TextBlock
        {
            Foreground = Theme("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 6, 6, 6),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed
        };
        listLayer.Children.Add(characterEmpty);
        Grid.SetRow(listLayer, 4); characterBody.Children.Add(listLayer);
        characterOpen = MakeButton(T("W.CharacterOpenLabel"), OpenCharacterCard);
        characterOpen.Padding = new Thickness(6, 5, 6, 5);
        characterOpen.Margin = new Thickness(0, 6, 0, 0);
        characterOpen.HorizontalAlignment = HorizontalAlignment.Left;
        characterOpen.SetValue(AutomationProperties.NameProperty, T("W.CharacterOpenAutomation"));
        characterOpen.SetValue(AutomationProperties.HelpTextProperty, T("W.CharacterOpenHelp"));
        Grid.SetRow(characterOpen, 5); characterBody.Children.Add(characterOpen);
        characterPanel.Children.Add(characterBody);
        Grid.SetRow(characterPanel, 1);
        void FitCharacterBody()
        {
            double available = upper.ActualHeight - toolTabs.ActualHeight - 8;
            characterBody.Height = Math.Max(0, available);
        }
        upper.SizeChanged += (_, _) => FitCharacterBody();
        toolTabs.SizeChanged += (_, _) => FitCharacterBody();

        battlePanel = new StackPanel { Visibility = Visibility.Collapsed };
        battleHint = new TextBlock { Foreground = Theme("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 0) };
        battlePanel.Children.Add(battleHint);
        Grid.SetRow(battlePanel, 1);

        characterHost = new CharacterPanel { Visibility = Visibility.Collapsed };
        characterHost.SaveRequested = SaveCharacterDraft;
        characterHost.OpenCharacter = OpenCharacterEditor;
        characterHost.OpenCharacterGraph = OpenCharacterGraph;
        characterHost.CharactersChanged = () => codexWindow?.SyncFromBook();
        characterHost.OpenSourceRequested = (cardId, source) => JumpToSource(
            source.EntryId, source.Text, source.StartOffset, source.Length,
            new JumpReturnTarget(currentBook?.Id ?? Guid.Empty, JumpReturnKind.Character, cardId));
        Grid.SetRow(characterHost, 1); upper.Children.Add(characterHost);

        aiPanel = new AiPanel { Visibility = Visibility.Collapsed };
        aiPanel.ConfigureSettingsPath(store.AiSettingsPath);
        aiPanel.GetCurrentChapter = () => currentEntry is { Kind: "章节" } ch ? ch : null;
        aiPanel.SaveMemoRequested = SaveMemoDraft;
        aiPanel.MemoSaved = id =>
        {
            if (!memoPanel.HasUnsavedChanges) memoPanel.ReloadFromBook();
            SyncMemoTiles(id);
            codexWindow?.SyncFromBook();
        };
        aiPanel.OpenReviewInboxRequested = () => OpenAiReviewWindow(autoExtractCurrent: false);
        aiPanel.ExtractCurrentChapterRequested = () => OpenAiReviewWindow(autoExtractCurrent: true);
        aiPanel.OpenImagePromptRequested = () => OpenAiImagePromptWindow();
        aiPanel.OpenComicScriptRequested = () => OpenAiComicScriptWindow();
        aiPanel.OpenMapPlanRequested = () => OpenAiMapPlanWindow();
        aiPanel.OpenAskBookRequested = () => OpenAiAskBookWindow();
        aiPanel.OpenConsistencyRequested = () => OpenAiConsistencyWindow();
        aiPanel.OpenDatasetExportRequested = () => OpenAiDatasetExportWindow();
        Grid.SetRow(aiPanel, 1); upper.Children.Add(aiPanel);

        mapHost = new Grid { ClipToBounds = true };
        Grid.SetRow(mapHost, 1); toolBody.Children.Add(mapHost);
        mapCanvas = new Border
        {
            Background = ColorBrush(0xEEF2EA), BorderBrush = Theme("Line"), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        mapHint = new TextBlock
        {
            Foreground = Theme("Muted"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(10)
        };
        mapSurface = new MapSurface { Visibility = Visibility.Collapsed };
        mapSurface.MarkerClicked += marker => ShowMapMarker(marker);
        mapInfo = BuildMapInfo();
        var mapLayer = new Grid();
        mapLayer.Children.Add(mapSurface);
        mapLayer.Children.Add(mapHint);
        mapLayer.Children.Add(mapInfo);
        mapCanvas.Child = mapLayer;
        mapHost.Children.Add(mapCanvas);
        editMapButton = MakeButton(T("W.EditMap"), OpenMapEditor);
        editMapButton.Padding = new Thickness(6, 3, 6, 3);
        editMapButton.FontSize = 12;
        editMapButton.HorizontalAlignment = HorizontalAlignment.Right;
        editMapButton.VerticalAlignment = VerticalAlignment.Top;
        editMapButton.Margin = new Thickness(0, 4, 4, 0);
        editMapButton.SetValue(AutomationProperties.NameProperty, T("W.EditMap"));
        editMapButton.SetValue(AutomationProperties.HelpTextProperty, T("W.EditMapTooltip"));
        mapHost.Children.Add(editMapButton);
        mapHost.SizeChanged += (_, _) => UpdateMapSize();

        toolFrame.Visibility = Visibility.Collapsed;
        UpdateToolToggle();
        UpdateRightRail();
        UpdateNavigation();
        title.IsEnabled = editor.IsEnabled = false;
        shelf.ItemsSource = books;
        shelf.SelectionChanged += (_, _) => SelectBook();
        chapters.SelectionChanged += (_, _) => SelectChapter();
        settingsList.SelectionChanged += (_, _) => SelectSetting();
        title.TextChanged += (_, _) => Changed(); editor.TextChanged += (_, _) => Changed();
        debounce.Tick += (_, _) => { debounce.Stop(); Save(); };
        stateSaveDebounce.Tick += (_, _) => { stateSaveDebounce.Stop(); SaveWorkspaceStateNow(); };
        statsSaveDebounce.Tick += (_, _) => { statsSaveDebounce.Stop(); SaveWritingStatsNow(); };
        focusTimer.Tick += (_, _) => OnFocusTimerTick();
        writingStats = WritingStatsStore.Load(store.WritingStatsPath);
        focusTimerState.Reset(writingStats.FocusDefaultMinutes);
        UpdateFooterStats();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { Save(); e.Handled = true; }
            else if (e.Key == Key.S && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { OpenChapterSnapshotWindow(); e.Handled = true; }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { OpenFindReplaceWindow(focusReplace: false); e.Handled = true; }
            else if (e.Key == Key.H && Keyboard.Modifiers == ModifierKeys.Control) { OpenFindReplaceWindow(focusReplace: true); e.Handled = true; }
            else if (e.Key == Key.M && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { OpenQuickMemo(); e.Handled = true; }
            else if (e.Key == Key.M && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt)) { SaveSelectionAsMemo(); e.Handled = true; }
            else if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt)) { LinkSelectionToCharacter(); e.Handled = true; }
        };
        Closing += (_, e) =>
        {
            if (!CanLeaveKnowledge()) { e.Cancel = true; return; }
            if (!CanLeaveMap()) { e.Cancel = true; return; }
            if (!Save())
            {
                if (!RecoverBookForExit()) { e.Cancel = true; return; }
                aiPanel.CancelActiveGeneration();
                aiPanel.LoreSessions.CancelAllJobs();
                CloseAiReviewWindowAndCancel();
                CloseAiImagePromptWindowAndCancel();
                CloseAiComicScriptWindowAndCancel();
                CloseAiMapPlanWindowAndCancel();
                CloseAiAskBookWindowAndCancel();
                CloseAiConsistencyWindowAndCancel();
                CloseAiDatasetExportWindowAndCancel();
                CloseTask26Windows(closeStats: true);
                CloseMemoTilesWithoutFlush();
                CloseCodexWindowWithoutFlush();
                return;
            }
            aiPanel.CancelActiveGeneration();
            aiPanel.LoreSessions.CancelAllJobs();
            CloseAiReviewWindowAndCancel();
            CloseAiImagePromptWindowAndCancel();
            CloseAiComicScriptWindowAndCancel();
            CloseAiMapPlanWindowAndCancel();
            CloseAiAskBookWindowAndCancel();
            CloseAiConsistencyWindowAndCancel();
            CloseAiDatasetExportWindowAndCancel();
            CloseTask26Windows(closeStats: true);
            focusTimer.Stop();
            SaveWritingStatsNow();
            CaptureCurrentEntryViewState();
            SaveWorkspaceStateNow();
            CloseMemoTilesWithoutFlush();
            CloseCodexWindowWithoutFlush();
        };
        BuildLanguageMenu();
        // The shelf context menu is not part of the window's logical tree, so its two headers and
        // enabled states are refreshed explicitly on every language change.
        localizer.Add(() =>
        {
            shelfDeleteMenuItem.Header = T("W.DeleteBook");
            shelfTrashMenuItem.Header = T("W.TrashMenu");
            shelfDeleteMenuItem.ToolTip = T("W.DeleteHelp");
            shelfTrashMenuItem.ToolTip = T("W.TrashHelp");
            showcaseMenu.Header = T("W.ShowcaseMenu");
            showcaseBothItem.Header = T("W.ShowcaseImportBoth");
            showcaseZhItem.Header = T("W.ShowcaseImportZh");
            showcaseJaItem.Header = T("W.ShowcaseImportJa");
            aiImagePromptMenuItem.Header = T("W.AiImagePromptMenu");
            aiComicScriptMenuItem.Header = T("W.AiComicScriptMenu");
            aiMapPlanMenuItem.Header = T("Ai22.Menu.MapPlan");
            aiAskBookMenuItem.Header = T("Ai22.Menu.AskBook");
            aiConsistencyMenuItem.Header = T("Ai22.Menu.Consistency");
            aiDatasetExportMenuItem.Header = T("Ai23.Menu.DatasetExport");
            findMenuItem.Header = T("Find.Menu");
            snapshotMenuItem.Header = T("Snap.Menu");
            statsMenuItem.Header = T("Stats.Menu");
            findButton.Content = T("Find.ToolbarButton");
            snapshotButton.Content = T("Snap.ToolbarButton");
            timelineMenuItem.Header = T("Tl.Menu");
            timelineButton.Content = T("Tl.ToolbarButton");
            statsTodayButton.ToolTip = T("Stats.FooterTip");
            focusTimerButton.ToolTip = T("Stats.FooterTip");
            UpdateFooterStats();
            findReplaceWindow?.ApplyLanguage();
            snapshotWindow?.ApplyLanguage();
            writingStatsWindow?.ApplyLanguage();
            timelineWindow?.ApplyLanguage();
            UpdateDeleteActions();
        });
        localizer.Capture(this);
        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            debounce.Stop();
            stateSaveDebounce.Stop();
            statsSaveDebounce.Stop();
            focusTimer.Stop();
            Localization.Changed -= OnLanguageChanged;
        };
        status.Text = T("W.StatusChooseBook");
        RestoreWorkspaceStateAtStartup();
        ApplyLanguage(startup: true);
        UpdateSelectionActionState();
        Loaded += (_, _) => ApplyPendingEntryViewState();
        if (errors.Count > 0) Loaded += (_, _) => Notify(
            T("W.LoadErrorsBody", string.Join("\n", errors), store.Root),
            T("W.LoadErrorsCaption"));
    }
    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
    private static Brush ColorBrush(int rgb) => new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    private static DockPanel AddPane(Grid grid, int column, Brush background, out Border frame, bool borderOnRight = true)
    {
        var content = new DockPanel();
        frame = new Border { Background = background, BorderBrush = Theme("Line"),
            BorderThickness = borderOnRight ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0),
            Padding = new Thickness(10, 14, 10, 12), Child = content };
        Grid.SetColumn(frame, column);
        grid.Children.Add(frame);
        return content;
    }
    private static void AddTop(DockPanel panel, UIElement element)
    {
        DockPanel.SetDock(element, Dock.Top);
        panel.Children.Add(element);
    }
    private static Button MakeButton(string label, Action action)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) => action();
        return button;
    }
    private static MenuItem AddMenu(MenuItem parent, string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => action();
        parent.Items.Add(item);
        return item;
    }
    private Button MakeToolTab(string label, RightSection section)
    {
        var text = new TextBlock
        {
            Text = label,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var button = MakeButton("", () => SelectRightSection(section));
        button.Content = text;
        button.Padding = new Thickness(2, 4, 2, 4);
        button.Margin = new Thickness(1);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.ToolTip = label;
        button.SetValue(AutomationProperties.NameProperty, label);
        button.SetValue(AutomationProperties.HelpTextProperty, T("W.SwitchTabHelp", label));
        return button;
    }
    private void ToggleTools()
    {
        if (toolsCollapsed) ExpandTools();
        else CollapseTools();
    }
    private void ExpandTools()
    {
        if (!toolsCollapsed) return;
        toolsCollapsed = false;
        toolFrame.Visibility = Visibility.Visible;
        toolSplitter.Visibility = Visibility.Visible;
        toolSplitter.IsTabStop = true;
        splitColumn.Width = new GridLength(SplitterWidth);
        // Reapply 用户选定宽度; the display width may be compressed again by the current window size.
        UpdateToolWidth();
        UpdateToolToggle();
        UpdateRightRail();
        UpdateLayout();
        UpdateMapSize();
        if (!restoringWorkspace)
        {
            workspaceState.ToolsCollapsed = false;
            ScheduleWorkspaceStateSave();
        }
    }
    private void CollapseTools()
    {
        if (toolsCollapsed) return;
        bool focusInTools = toolFrame.IsKeyboardFocusWithin || toolSplitter.IsKeyboardFocusWithin;
        // The separator must take no space and drop out of hit-testing/Tab when the rail is gone.
        toolSplitter.Visibility = Visibility.Collapsed;
        toolSplitter.IsTabStop = false;
        splitColumn.Width = new GridLength(0);
        toolColumn.Width = new GridLength(0);
        toolFrame.Visibility = Visibility.Collapsed;
        toolsCollapsed = true;
        UpdateToolToggle();
        // Focus must leave the pane that is becoming invisible; the toggle is always on screen.
        if (focusInTools) toolToggle.Focus();
        UpdateLayout();
        UpdateMapSize();
        if (!restoringWorkspace)
        {
            workspaceState.ToolsCollapsed = true;
            ScheduleWorkspaceStateSave();
        }
    }
    private void SelectRightSection(RightSection section)
    {
        if (rightSection == section) return;
        rightSection = section;
        UpdateRightRail();
        UpdateLayout();
        UpdateMapSize();
        if (!restoringWorkspace)
        {
            workspaceState.RightSection = section.ToString();
            ScheduleWorkspaceStateSave();
        }
    }
    private void UpdateToolToggle()
    {
        string label = T(toolsCollapsed ? "W.RailExpand" : "W.RailCollapse");
        string help = T(toolsCollapsed ? "W.RailExpandTip" : "W.RailCollapseTip");
        toolToggle.Content = label;
        toolToggle.ToolTip = help;
        toolToggle.SetValue(AutomationProperties.NameProperty, label);
        toolToggle.SetValue(AutomationProperties.HelpTextProperty, help);
    }
    private void UpdateRightRail()
    {
        memoTab.Background = rightSection == RightSection.Memo ? Theme("Selected") : Brushes.Transparent;
        characterTab.Background = rightSection == RightSection.Character ? Theme("Selected") : Brushes.Transparent;
        aiTab.Background = rightSection == RightSection.Ai ? Theme("Selected") : Brushes.Transparent;
        memoPanel.Visibility = rightSection == RightSection.Memo ? Visibility.Visible : Visibility.Collapsed;
        characterHost.Visibility = rightSection == RightSection.Character ? Visibility.Visible : Visibility.Collapsed;
        aiPanel.Visibility = rightSection == RightSection.Ai ? Visibility.Visible : Visibility.Collapsed;
        bool hasBook = currentBook != null;
        mapHint.Text = currentBook == null
            ? T("W.MapEmptyNoBook")
            : T("W.MapEmpty", currentBook.Title);
        editMapButton.IsEnabled = hasBook;
        editMapButton.ToolTip = T(hasBook ? "W.EditMapTooltip" : "W.EditMapTooltipNoBook");
        UpdateMapPreview();
        UpdateMapSize();
    }
    private void BuildLanguageMenu()
    {
        languageMenu.Items.Clear();
        foreach (string code in Localization.Languages)
        {
            var item = new MenuItem
            {
                Header = Localization.DisplayName(code),
                IsCheckable = true,
                IsChecked = Localization.Current == code,
                Tag = code
            };
            item.Click += (_, _) => ChangeLanguage(code);
            languageMenu.Items.Add(item);
        }
    }
    private void ChangeLanguage(string code)
    {
        string? error = Localization.Set(code);
        if (error != null) Notify(T("W.LanguageSaveFailed", error));
        BuildLanguageMenu();
    }
    private void OnLanguageChanged() => ApplyLanguage();
    private void ApplyLanguage(bool startup = false)
    {
        localizer.Refresh();
        BuildLanguageMenu();
        UpdateToolToggle();
        UpdateNavigationToggle();
        UpdateNavigation();
        UpdateCount();
        RefreshCharacterBrowser();
        UpdateToolTabs();
        memoPanel.ApplyLanguage();
        characterHost.ApplyLanguage();
        aiPanel.ApplyLanguage();
        RefreshSelectionBarLocalization();
        if (!startup) status.Text = T("W.StatusLanguage", Localization.DisplayName(Localization.Current));
    }

    /// <summary>The three upper tabs are plain buttons, so their labels are re-applied on a language change.</summary>
    private void UpdateToolTabs()
    {
        SetTabLabel(memoTab, T("Memo.Tab"));
        SetTabLabel(characterTab, T("Char.Tab"));
        SetTabLabel(aiTab, T("Ai.Tab"));
    }

    private static void SetTabLabel(Button tab, string label)
    {
        if (tab.Content is TextBlock text) text.Text = label;
        else tab.Content = label;
        tab.ToolTip = label;
        tab.SetValue(AutomationProperties.NameProperty, label);
        tab.SetValue(AutomationProperties.HelpTextProperty, T("W.SwitchTabHelp", label));
    }
    private void RefreshCharacterBrowser()
    {
        if (characterType == null) return;
        characterRefreshing = true;
        try
        {
            var kb = currentBook?.Knowledge;
            var types = kb?.Types ?? new List<KbType>();
            characterType.ItemsSource = types;
            characterType.IsEnabled = types.Count > 0;
            Guid? remembered = null;
            if (currentBook != null && characterTypesByBook.TryGetValue(currentBook.Id, out Guid id)) remembered = id;
            KbType? selected = remembered.HasValue ? types.FirstOrDefault(type => type.Id == remembered.Value) : null;
            characterMissingType = remembered.HasValue && selected == null;
            if (selected == null && !remembered.HasValue && currentBook != null && types.Count > 0)
            {
                selected = types.FirstOrDefault(type => type.Name == "角色" && kb!.CardsOf(type.Id).Any())
                    ?? types.FirstOrDefault(type => kb!.CardsOf(type.Id).Any())
                    ?? types[0];
                characterTypesByBook[currentBook.Id] = selected.Id;
            }
            characterType.SelectedItem = selected;
            if (selected == null) characterType.SelectedIndex = -1;
            UpdateCharacterCards();
        }
        finally { characterRefreshing = false; }
    }
    private void UpdateCharacterCards()
    {
        if (characterCards == null) return;
        var kb = currentBook?.Knowledge;
        KbType? type = characterType.SelectedItem as KbType;
        var cards = type != null && kb != null ? kb.CardsOf(type.Id) : new List<KbCard>();
        string query = characterSearch.Text.Trim();
        var filtered = query.Length == 0
            ? cards.ToList()
            : cards.Where(card => card.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        Guid? keep = (characterCards.SelectedItem as KbCard)?.Id;
        characterCards.ItemsSource = filtered;
        characterCards.SelectedItem = filtered.FirstOrDefault(card => card.Id == keep) ?? filtered.FirstOrDefault();
        if (currentBook == null) characterEmpty.Text = T("W.CharacterHintNoBook");
        else if (kb == null || kb.Types.Count == 0) characterEmpty.Text = T("W.CharacterHintNoTypes");
        else if (characterMissingType) characterEmpty.Text = T("W.CharacterHintDeletedType");
        else if (type == null) characterEmpty.Text = T("W.CharacterHintNoTypes");
        else if (!cards.Any()) characterEmpty.Text = T("W.CharacterHintNoCards");
        else if (filtered.Count == 0) characterEmpty.Text = T("W.CharacterHintNoMatch");
        else characterEmpty.Text = "";
        characterEmpty.Visibility = characterEmpty.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        characterCards.Visibility = characterEmpty.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        characterCount.Text = type == null ? "" : T("W.CharacterCount", filtered.Count);
        characterOpen.IsEnabled = characterCards.SelectedItem != null;
        characterOpen.ToolTip = T(characterOpen.IsEnabled ? "W.CharacterOpenTip" : "W.CharacterOpenTipNone");
    }
    private void OpenCharacterCard()
    {
        if (characterOpening) return;
        if (characterCards.SelectedItem is not KbCard card) return;
        if (currentBook?.Knowledge?.FindCard(card.Id) == null)
        {
            Notify(T("W.CharacterOpenFailed"), T("W.CharacterOpenCaption"));
            UpdateCharacterCards();
            return;
        }
        characterOpening = true;
        try { OpenKnowledgeCard(card.Id); }
        finally { characterOpening = false; }
    }
    private Border BuildMapInfo()
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xFF, 0xFD, 0xF8)), BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(6, 4, 6, 5),
            VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed
        };
        var panel = new StackPanel();
        var head = new DockPanel();
        mapInfoTitle = new TextBlock
        {
            FontWeight = FontWeights.SemiBold, Foreground = Theme("Accent"),
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        };
        mapInfoClose = MakeButton("×", ClearMapSelection);
        mapInfoClose.Padding = new Thickness(3, 0, 3, 0);
        mapInfoClose.Margin = new Thickness(3, 0, 0, 0);
        mapInfoClose.FontSize = 13;
        mapInfoClose.ToolTip = T("W.MapCloseInfo");
        DockPanel.SetDock(mapInfoClose, Dock.Right);
        head.Children.Add(mapInfoClose);
        head.Children.Add(mapInfoTitle);
        panel.Children.Add(head);
        mapInfoNotes = new TextBlock
        {
            Foreground = Theme("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap,
            MaxHeight = 32, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 2)
        };
        panel.Children.Add(mapInfoNotes);
        mapOpenCard = MakeButton(T("W.MapOpenCard"), OpenSelectedMapCard);
        mapOpenCard.Padding = new Thickness(5, 2, 5, 2);
        mapOpenCard.FontSize = 11;
        mapOpenCard.HorizontalAlignment = HorizontalAlignment.Left;
        mapOpenCard.Visibility = Visibility.Collapsed;
        panel.Children.Add(mapOpenCard);
        border.Child = panel;
        return border;
    }

    private void UpdateMapPreview()
    {
        if (mapSurface == null || mapHint == null || mapInfo == null) return;
        var map = currentBook?.Map;
        bool hasMap = map is { IsEmpty: false };
        mapSurface.Map = map;
        mapSurface.Visibility = hasMap ? Visibility.Visible : Visibility.Collapsed;
        mapHint.Visibility = hasMap ? Visibility.Collapsed : Visibility.Visible;
        if (!hasMap)
        {
            ClearMapSelection();
            return;
        }
        if (mapSurface.SelectedId is { } selectedId && map!.FindMarker(selectedId) is { } marker)
            ShowMapMarker(marker);
        else
            ClearMapSelection();
    }

    private void ShowMapMarker(MapMarker marker)
    {
        mapSurface.SelectedId = marker.Id;
        mapInfoTitle.Text = marker.Name;
        mapInfoNotes.Text = string.IsNullOrWhiteSpace(marker.Notes) ? T("W.MapNoNotes") : marker.Notes;
        mapOpenCard.Visibility = (marker.MemoId != null || marker.CardId != null) ? Visibility.Visible : Visibility.Collapsed;
        mapOpenCard.Content = marker.MemoId != null ? T("M.OpenCodex") : T("W.MapOpenCard");
        mapInfo.Visibility = Visibility.Visible;
        mapSurface.InvalidateVisual();
    }

    private void ClearMapSelection()
    {
        if (mapSurface == null) return;
        mapSurface.SelectedId = null;
        if (mapInfo != null) mapInfo.Visibility = Visibility.Collapsed;
        mapSurface.InvalidateVisual();
    }

    private void OpenSelectedMapCard()
    {
        if (mapSurface.SelectedId is not { } markerId ||
            currentBook?.Map?.FindMarker(markerId) is not { } marker)
            return;
        if (marker.MemoId is { } memoId)
            OpenCodexWindow(memoId);
        else if (marker.CardId is { } cardId)
            OpenKnowledgeCard(cardId);
    }

    private void UpdateMapSize()
    {
        double side = Math.Min(mapHost.ActualWidth, mapHost.ActualHeight);
        if (double.IsNaN(side) || double.IsInfinity(side) || side < 0) side = 0;
        if (double.IsNaN(mapCanvas.Width) || Math.Abs(mapCanvas.Width - side) > 0.05)
        {
            mapCanvas.Width = side;
            mapCanvas.Height = side;
        }
    }
    private double MaxDisplayToolWidth()
    {
        double available = layout.ActualWidth;
        if (double.IsNaN(available) || available <= 0) return userToolWidth;
        // Work in whole logical units: the content width can be reported with a fraction of a
        // device pixel depending on when the layout pass runs, and the rail should not drift.
        available = Math.Floor(available);
        double navigation = shelfColumn.Width.Value + indexColumn.Width.Value;
        // Left columns + separator + the body's two 18 px page margins + the 220 px editor floor.
        // Keep 220 px for the editor plus its 36 px page margins. The extra unit absorbs Grid's
        // layout rounding so the editor never dips below the 220 logical-unit floor.
        double limit = available - navigation - SplitterWidth - (MinEditorWidth + PageHorizontalMargins + 1);
        return Math.Max(0, limit);
    }
    private double EffectiveToolWidth() => Math.Min(userToolWidth, MaxDisplayToolWidth());
    private void UpdateToolWidth()
    {
        if (toolsCollapsed) return;
        // A sliver of rail hides actions entirely. At the narrowest size show one side at a time;
        // the navigation toggle brings the chapter list back and folds the tools when necessary.
        if (!navCollapsed && layout.ActualWidth > 0 && MaxDisplayToolWidth() < MinUserToolWidth)
        {
            CollapseNavigation();
            return;
        }
        double width = EffectiveToolWidth();
        if (Math.Abs(toolColumn.Width.Value - width) > 0.1) toolColumn.Width = new GridLength(width);
    }
    private void SetUserToolWidth(double width)
    {
        if (double.IsNaN(width) || double.IsInfinity(width)) return;
        userToolWidth = Math.Clamp(width, MinUserToolWidth, MaxUserToolWidth);
        UpdateToolWidth();
        // The map follows the rail immediately; its own SizeChanged keeps it square while dragging.
        UpdateMapSize();
        if (!restoringWorkspace)
        {
            workspaceState.ToolWidth = userToolWidth;
            ScheduleWorkspaceStateSave();
        }
    }
    private void NudgeToolWidth(double units)
    {
        // Both the mouse and the arrow keys go through one constraint path. The base is 当前显示宽度
        // so the handle follows the pointer even when the rail is temporarily compressed. Dragging
        // left never lowers 用户选定宽度 that is still pending behind a narrow window.
        double target = EffectiveToolWidth() + units;
        if (units > 0) target = Math.Max(target, userToolWidth);
        SetUserToolWidth(target);
    }
    private void ToolSplitterKeyDown(object sender, KeyEventArgs e)
    {
        // A drag in progress owns the width; arrow keys must not fight it.
        if (draggingToolWidth) return;
        if (e.Key != Key.Left && e.Key != Key.Right) return;
        NudgeToolWidth(e.Key == Key.Left ? ToolWidthStep : -ToolWidthStep);
        e.Handled = true;
    }
    private static ControlTemplate SplitterTemplate()
    {
        var root = new FrameworkElementFactory(typeof(Border));
        root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        root.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var grip = new FrameworkElementFactory(typeof(Border), "Grip");
        grip.SetValue(FrameworkElement.WidthProperty, 2.0);
        grip.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        grip.SetValue(Border.BackgroundProperty, Theme("Line"));
        root.AppendChild(grip);
        var template = new ControlTemplate(typeof(Thumb)) { VisualTree = root };
        template.Triggers.Add(SplitterTrigger(UIElement.IsMouseOverProperty, Theme("Accent"), 3.0));
        template.Triggers.Add(SplitterTrigger(UIElement.IsKeyboardFocusedProperty, Theme("Accent"), 3.0));
        return template;
    }
    private static Trigger SplitterTrigger(DependencyProperty property, Brush brush, double width)
    {
        var trigger = new Trigger { Property = property, Value = true };
        trigger.Setters.Add(new Setter(Border.BackgroundProperty, brush, "Grip"));
        trigger.Setters.Add(new Setter(FrameworkElement.WidthProperty, width, "Grip"));
        return trigger;
    }
    private void ToggleNavigation()
    {
        if (navCollapsed) ExpandNavigation();
        else CollapseNavigation();
    }
    private void CollapseNavigation()
    {
        if (navCollapsed) return;
        bool focusInNavigation = shelfFrame.IsKeyboardFocusWithin || indexFrame.IsKeyboardFocusWithin;
        if (focusInNavigation) RememberFocusBeforeToggle();
        shelfWidth = shelfColumn.Width;
        indexWidth = indexColumn.Width;
        shelfColumn.Width = new GridLength(0);
        indexColumn.Width = new GridLength(0);
        shelfFrame.Visibility = Visibility.Collapsed;
        indexFrame.Visibility = Visibility.Collapsed;
        navCollapsed = true;
        UpdateToolWidth();
        UpdateNavigationToggle();
        if (focusInNavigation) MoveFocusIntoWriting();
        if (!restoringWorkspace)
        {
            workspaceState.NavCollapsed = true;
            ScheduleWorkspaceStateSave();
        }
    }
    private void ExpandNavigation()
    {
        if (!navCollapsed) return;
        double required = shelfWidth.Value + indexWidth.Value + SplitterWidth +
            MinEditorWidth + PageHorizontalMargins + 1 + MinUserToolWidth;
        if (!toolsCollapsed && layout.ActualWidth > 0 && layout.ActualWidth < required) CollapseTools();
        shelfColumn.Width = shelfWidth;
        indexColumn.Width = indexWidth;
        shelfFrame.Visibility = Visibility.Visible;
        indexFrame.Visibility = Visibility.Visible;
        navCollapsed = false;
        UpdateToolWidth();
        UpdateNavigationToggle();
        UpdateLayout();
        RestoreFocusAfterToggle();
        if (!restoringWorkspace)
        {
            workspaceState.NavCollapsed = false;
            ScheduleWorkspaceStateSave();
        }
    }
    private void UpdateNavigationToggle()
    {
        string label = T(navCollapsed ? "W.NavExpand" : "W.NavCollapse");
        string help = T(navCollapsed ? "W.NavExpandTip" : "W.NavCollapseTip");
        navToggle.Content = label;
        navToggle.ToolTip = help;
        navToggle.SetValue(AutomationProperties.NameProperty, label);
        navToggle.SetValue(AutomationProperties.HelpTextProperty, help);
    }
    private void RememberFocusBeforeToggle()
    {
        // Runs on mouse down, while the element that had focus is still the old one. Expanding keeps
        // the state captured when the navigation was collapsed.
        if (navCollapsed) return;
        navigationListBeforeToggle = shelf.IsKeyboardFocusWithin ? shelf
            : chapters.IsKeyboardFocusWithin ? chapters : null;
        focusBeforeToggle = Keyboard.FocusedElement == navToggle ? null : Keyboard.FocusedElement;
    }
    private void MoveFocusIntoWriting()
    {
        if (editor.IsEnabled && editor.Focus()) return;
        navToggle.Focus();
    }
    private void RestoreFocusAfterToggle()
    {
        var element = focusBeforeToggle;
        var list = navigationListBeforeToggle;
        focusBeforeToggle = null;
        navigationListBeforeToggle = null;
        // Only restore when the toggle still holds focus; otherwise the user has moved on.
        if (Keyboard.FocusedElement != navToggle) return;
        if (element is UIElement target && target.IsVisible && target.IsEnabled && target.Focus()) return;
        list?.Focus();
    }
    private void UpdateNavigation()
    {
        newChapter.IsEnabled = currentBook != null;
        newChapter.ToolTip = T(currentBook == null ? "W.NewChapterDisabled" : "W.NewChapterTooltip");
        bool chapterSelected = currentEntry is { Kind: "章节" };
        moveUp.IsEnabled = !chapterSearchActive && chapterSelected && currentBook?.AdjacentChapter(currentEntry!, -1) != null;
        moveDown.IsEnabled = !chapterSearchActive && chapterSelected && currentBook?.AdjacentChapter(currentEntry!, 1) != null;
        breadcrumb.Text = currentBook == null ? T("W.BreadcrumbNone") :
            currentEntry == null ? currentBook.Title : T("W.Breadcrumb", currentBook.Title, currentEntry.Kind, currentEntry.Title);
        editMode.Text = currentEntry == null ? "" : currentEntry.Kind == "章节" ? T("W.EditingChapter") : T("W.EditingSetting");
        editMode.Foreground = currentEntry is { Kind: "章节" } ? Theme("Accent") : Theme("Muted");
        UpdateDeleteActions();
        UpdateChapterResults();
        UpdateRightRail();
    }
    private void UpdateChapterResults()
    {
        if (currentBook == null) { chapterResults.Text = ""; return; }
        // Grouping is only used by the settings list, so counting entries (not view items) stays precise.
        int count = currentBook.Entries.Count(entry => entry.Kind == "章节" &&
            (chapterQuery.Length == 0 || ManuscriptText.Matches(entry, chapterQuery)));
        chapterResults.Text = chapterSearchActive ? T("W.ChaptersFound", count) :
            count == 0 ? T("W.ChaptersEmpty") : T("W.ChaptersTotal", count);
    }
    private void UpdateSettingResults()
    {
        if (currentBook == null) { settingResults.Text = T("W.SettingsNoBook"); return; }
        int count = currentBook.Entries.Count(entry => entry.Kind != "章节" &&
            (settingQuery.Length == 0 || ManuscriptText.Matches(entry, settingQuery)));
        settingResults.Text = settingSearchActive ? T("W.SettingsFound", count) :
            count == 0 ? T("W.SettingsEmpty") : T("W.SettingsTotal", count);
    }

    private static ListCollectionView CreateChapterView(Book book)
    {
        var view = new ListCollectionView(book.Entries);
        if (VolumeOutlineModel.HasVolumes(book))
        {
            view.GroupDescriptions.Add(new VolumeGroupDescription(book));
        }
        return view;
    }
    private static ListCollectionView CreateSettingView(Book book)
    {
        var view = new ListCollectionView(book.Entries);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Entry.Kind)));
        return view;
    }
    private void ApplyChapterFilter(string query)
    {
        chapterQuery = query;
        if (chapters.ItemsSource is not ListCollectionView view) return;
        view.Filter = item => ((Entry)item).Kind == "章节" &&
            (query.Length == 0 || ManuscriptText.Matches((Entry)item, query));
    }
    private void ApplySettingFilter(string query)
    {
        settingQuery = query;
        if (settingsList.ItemsSource is not ListCollectionView view) return;
        view.Filter = item => ((Entry)item).Kind != "章节" &&
            (query.Length == 0 || ManuscriptText.Matches((Entry)item, query));
    }
    private static bool InView(ListBox list, Entry entry) =>
        list.ItemsSource is ListCollectionView view && view.Contains(entry);

    private void SelectBook()
    {
        if (loading) return;
        if (!Save()) { loading = true; shelf.SelectedItem = currentBook; loading = false; return; }
        if (!CanLeaveKnowledge())
        {
            loading = true; shelf.SelectedItem = currentBook; loading = false;
            return;
        }
        if (!CanLeaveMap())
        {
            loading = true; shelf.SelectedItem = currentBook; loading = false;
            return;
        }
        if (!FlushAndCloseMemoTiles())
        {
            loading = true; shelf.SelectedItem = currentBook; loading = false;
            return;
        }
        if (!FlushAndCloseCodexWindow())
        {
            loading = true; shelf.SelectedItem = currentBook; loading = false;
            return;
        }
        CaptureCurrentEntryViewState();
        ClearJumpReturn();
        CloseAiReviewWindowAndCancel();
        CloseAiImagePromptWindowAndCancel();
        CloseAiComicScriptWindowAndCancel();
        CloseAiMapPlanWindowAndCancel();
        CloseAiAskBookWindowAndCancel();
        CloseAiConsistencyWindowAndCancel();
        CloseAiDatasetExportWindowAndCancel();
        CloseTask26Windows(closeStats: false);
        knowledgeWindow?.Close();
        knowledgeWindow = null;
        // A clean map editor belongs to the old book; close it before the rail switches books.
        // An editor with unsaved marks was already blocked by CanLeaveMap above.
        mapEditor?.Close();
        mapEditor = null;
        loading = true;
        currentBook = shelf.SelectedItem as Book;
        currentEntry = null;
        memoPanel.SetBook(currentBook);
        characterHost.SetBook(currentBook);
        aiPanel.SetBook(currentBook);
        chapterSearch.Clear(); settingSearch.Clear();
        chapterSearchActive = settingSearchActive = false;
        chapters.ItemsSource = currentBook == null ? null : CreateChapterView(currentBook);
        settingsList.ItemsSource = currentBook == null ? null : CreateSettingView(currentBook);
        ApplyChapterFilter("");
        ApplySettingFilter("");
        chapters.SelectedItem = null; settingsList.SelectedItem = null;
        title.Text = editor.Text = "";
        title.IsEnabled = editor.IsEnabled = false;
        ClearMapSelection();
        loading = false;

        Entry? targetEntry = null;
        if (currentBook != null)
        {
            workspaceState.LastBookId = currentBook.Id;
            if (workspaceState.Books.TryGetValue(currentBook.Id, out BookViewState? bookState) &&
                bookState.LastEntryId is { } lastEntryId)
            {
                targetEntry = currentBook.Entries.FirstOrDefault(entry => entry.Id == lastEntryId);
            }
            targetEntry ??= currentBook.Entries.FirstOrDefault(entry => entry.Kind == "章节");
        }
        ShowEntry(targetEntry);
        writingStatsWindow?.LoadGoalInputs();
        writingStatsWindow?.RefreshView();
        UpdateFooterStats();
        if (!restoringWorkspace) ScheduleWorkspaceStateSave();
    }
    private void SelectChapter()
    {
        if (loading) return;
        if (!Save())
        {
            loading = true;
            chapters.SelectedItem = currentEntry is { Kind: "章节" } ? currentEntry : null;
            loading = false;
            return;
        }
        ShowEntry(chapters.SelectedItem as Entry);
    }
    private void SelectSetting()
    {
        if (loading) return;
        if (!Save())
        {
            loading = true;
            settingsList.SelectedItem = currentEntry is { Kind: not "章节" } ? currentEntry : null;
            loading = false;
            return;
        }
        ShowEntry(settingsList.SelectedItem as Entry);
    }
    private void ShowEntry(Entry? entry, bool restoreViewState = true)
    {
        if (!loading && currentBook != null && currentEntry != null)
            CaptureCurrentEntryViewState();

        loading = true;
        currentEntry = entry;
        title.Text = currentEntry?.Title ?? ""; editor.Text = currentEntry?.Text ?? "";
        title.IsEnabled = editor.IsEnabled = currentEntry != null;
        if (entry == null)
        {
            chapters.SelectedItem = null;
            settingsList.SelectedItem = null;
        }
        else if (entry.Kind == "章节")
        {
            chapters.SelectedItem = InView(chapters, entry) ? entry : null;
            settingsList.SelectedItem = null;
        }
        else
        {
            settingsList.SelectedItem = InView(settingsList, entry) ? entry : null;
            chapters.SelectedItem = null;
        }
        loading = false;

        if (currentBook != null && entry != null)
        {
            if (entry.Kind == "章节") lastChapters[currentBook.Id] = entry.Id;
            BookViewState bookState = EnsureBookViewState(currentBook.Id);
            bookState.LastEntryId = entry.Id;
            if (restoreViewState && bookState.Entries.TryGetValue(entry.Id, out EntryViewState? saved))
            {
                pendingEntryRestore = (currentBook.Id, new EntryViewState
                {
                    VerticalOffset = saved.VerticalOffset,
                    CaretIndex = saved.CaretIndex
                });
                ScheduleRestoreEntryViewState();
            }
            else
            {
                pendingEntryRestore = null;
                ResetEditorToTop();
            }
            if (!restoringWorkspace) ScheduleWorkspaceStateSave();
        }
        else
        {
            pendingEntryRestore = null;
            ResetEditorToTop();
        }

        UpdateCount();
        ResetTrackedChapterWords();
        UpdateBookTotalWords();
        outlinePanel.SetChapter(entry);
        UpdateNavigation();
        UpdateSelectionActionState();
    }
    private void ApplyChapterSearch()
    {
        if (!Save()) return;
        string query = chapterSearch.Text.Trim();
        chapterSearchActive = query.Length != 0;
        // Guard the refresh: hiding the selected row must not clear the edit target.
        loading = true;
        ApplyChapterFilter(query);
        if (chapters.ItemsSource is ListCollectionView view)
            chapters.SelectedItem = currentEntry is { Kind: "章节" } && view.Contains(currentEntry) ? currentEntry : null;
        loading = false;
        UpdateChapterResults();
        UpdateNavigation();
    }
    private void ApplySettingSearch()
    {
        if (!Save()) return;
        string query = settingSearch.Text.Trim();
        settingSearchActive = query.Length != 0;
        loading = true;
        ApplySettingFilter(query);
        if (settingsList.ItemsSource is ListCollectionView view)
            settingsList.SelectedItem = currentEntry is { Kind: not "章节" } && view.Contains(currentEntry) ? currentEntry : null;
        loading = false;
        UpdateSettingResults();
        UpdateNavigation();
    }
    private void Changed()
    {
        if (loading || currentEntry == null) return;
        currentEntry.Title = string.IsNullOrWhiteSpace(title.Text) ? "未命名" : title.Text;
        currentEntry.Text = editor.Text; dirty = true; status.Text = T("W.StatusUnsaved");
        if (currentEntry.Kind == "章节" && currentBook != null)
        {
            lastChapters[currentBook.Id] = currentEntry.Id;
            TrackChapterWordDelta(currentBook.Id, currentEntry.Text);
        }
        debounce.Stop(); debounce.Start(); UpdateCount();
    }
    private void UpdateCount()
    {
        count.Text = currentEntry == null ? "" : T("W.Count", editor.Text.Count(c => !char.IsWhiteSpace(c)));
        UpdateBookTotalWords();
    }

    private void UpdateBookTotalWords()
    {
        bookTotalWords.Text = currentBook == null
            ? ""
            : T("Vol.BookTotalWords", VolumeOutlineModel.GetBookWordCount(currentBook));
    }
    private bool Save()
    {
        debounce.Stop();
        // A book that was just moved to the trash must never be written back by a late autosave.
        if (deletedBooks.Contains(currentBook?.Id ?? Guid.Empty)) return true;
        if (currentBook == null) return true;
        // The memo and character panels own drafts that have not reached the Book yet. Commit them
        // before the shared save so one 保存 covers every editor in the window.
        foreach (MemoTileWindow tile in memoTiles.ToArray())
        {
            if (tile.HasUnsavedChanges && !tile.FlushNow())
            {
                status.Text = tile.TileStatusText.Text;
                return false;
            }
        }
        if (codexWindow is { HasUnsavedChanges: true } && !codexWindow.FlushNow())
        {
            status.Text = codexWindow.StatusText.Text;
            return false;
        }
        if (memoPanel.HasUnsavedChanges && !memoPanel.FlushNow())
        {
            status.Text = memoPanel.MemoStatus.Text;
            return false;
        }
        if (characterHost.HasUnsavedChanges && !characterHost.FlushNow())
        {
            status.Text = T("W.StatusSaveFailed", T("W.PanelDraftKept"));
            return false;
        }
        if (!dirty) return true;
        try
        {
            store.Save(currentBook); dirty = false;
            status.Text = T("W.StatusSaved", DateTime.Now.ToString("HH:mm:ss"), currentBook.Title);
            TryCreateAutoSnapshot(currentBook, currentEntry);
            return true;
        }
        catch (Exception ex) { status.Text = T("W.StatusSaveFailed", FormatSaveError(currentBook, ex)); return false; }
    }

    private string FormatSaveError(Book book, Exception ex) =>
        ex.Message.Contains(store.Root, StringComparison.OrdinalIgnoreCase)
            ? ex.Message
            : $"{ex.Message} ({store.PathFor(book)})";

    /// <summary>Called by the memo panel and tiles after they write a draft into the Book.</summary>
    private string? SaveMemoDraft()
    {
        if (currentBook is not { } book) return T("W.SelectBookFirst");
        if (deletedBooks.Contains(book.Id)) return null;
        try
        {
            store.Save(book);
            dirty = false;
            status.Text = T("W.StatusSaved", DateTime.Now.ToString("HH:mm:ss"), book.Title);
            return null;
        }
        catch (Exception ex)
        {
            string message = FormatSaveError(book, ex);
            status.Text = T("W.StatusSaveFailed", message);
            return message;
        }
    }

    private void OpenQuickMemo()
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        var dialog = new QuickMemoDialog(memoPanel.ActiveColorFilter) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not { } created) return;
        Memo memo = MemoModel.New(book, created.Title, created.Text, created.ColorKey);
        string? error = SaveMemoDraft();
        if (error != null)
        {
            book.Memos?.Remove(memo);
            Notify(T("Memo.SaveFailed", error));
            return;
        }
        memoPanel.SelectMemoById(memo.Id);
        codexWindow?.SyncFromBook();
        if (editor.IsEnabled) editor.Focus();
    }

    private void OpenMemoTile(Guid memoId)
    {
        if (currentBook is not { } book) return;
        if (MemoModel.List(book, string.Empty, deletedToo: false).All(r => r.Id != memoId)) return;
        MemoTileWindow? existing = memoTiles.FirstOrDefault(t => t.BookId == book.Id && t.MemoId == memoId);
        if (existing != null)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }
        if (!memoPanel.FlushNow()) return;
        var tile = new MemoTileWindow(book, memoId)
        {
            Owner = this,
            SaveRequested = SaveMemoDraft,
            MemoChanged = OnTileMemoChanged,
            JumpToSourceRequested = (id, source) => JumpToSource(
                source.EntryId, source.Excerpt, source.StartOffset, source.Length,
                new JumpReturnTarget(book.Id, JumpReturnKind.Memo, id))
        };
        int offset = memoTiles.Count * 24;
        tile.Left = Left + Math.Max(40, Width - tile.Width - 28 - offset);
        tile.Top = Top + 76 + offset;
        tile.Closed += (_, _) => memoTiles.Remove(tile);
        memoTiles.Add(tile);
        tile.Show();
    }

    private void SyncMemoTiles(Guid? memoId)
    {
        foreach (MemoTileWindow tile in memoTiles.ToArray())
        {
            if (memoId == null || tile.MemoId == memoId.Value)
                tile.SyncFromBook();
        }
    }

    private void OnTileMemoChanged(Guid memoId)
    {
        memoPanel.RefreshAfterTileChange(memoId);
        codexWindow?.SyncFromBook();
        foreach (MemoTileWindow tile in memoTiles.ToArray())
        {
            if (tile.MemoId == memoId) tile.SyncFromBook();
        }
    }

    public void OpenCodexWindow(Guid? focusItemId = null)
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (codexWindow != null)
        {
            if (codexWindow.WindowState == WindowState.Minimized) codexWindow.WindowState = WindowState.Normal;
            if (focusItemId is { } targetId) codexWindow.SelectItemById(targetId);
            codexWindow.Activate();
            return;
        }
        if (!memoPanel.FlushNow()) return;
        var window = new CodexWindow(book)
        {
            Owner = this,
            SaveRequested = SaveMemoDraft,
            OpenTileRequested = OpenMemoTile,
            OpenCharacterRequested = OpenCharacterEditor,
            OpenCharacterGraphRequested = OpenCharacterGraph,
            JumpToSourceRequested = (id, source) => JumpToSource(
                source.EntryId, source.Excerpt, source.StartOffset, source.Length,
                new JumpReturnTarget(book.Id, JumpReturnKind.Memo, id)),
            OpenMapMarkerRequested = OpenMapAtMarker,
            DataChanged = OnCodexDataChanged
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(codexWindow, window)) codexWindow = null;
        };
        codexWindow = window;
        window.Show();
        if (focusItemId is { } initialId) window.SelectItemById(initialId);
        window.Activate();
    }

    private void OnCodexDataChanged(Guid? memoId)
    {
        if (memoId is { } id) memoPanel.RefreshAfterTileChange(id);
        else if (!memoPanel.HasUnsavedChanges) memoPanel.ReloadFromBook();
        characterHost.ReloadFromBook();
        SyncMemoTiles(memoId);
        UpdateMapPreview();
    }

    private bool FlushAndCloseCodexWindow()
    {
        if (codexWindow == null) return true;
        if (!codexWindow.FlushNow())
        {
            status.Text = codexWindow.StatusText.Text;
            return false;
        }
        CloseCodexWindowWithoutFlush();
        return true;
    }

    private void CloseCodexWindowWithoutFlush()
    {
        if (codexWindow == null) return;
        CodexWindow win = codexWindow;
        codexWindow = null;
        win.CloseWithoutFlush();
    }

    public void OpenAiReviewWindow(bool autoExtractCurrent = false)
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiReviewWindow != null && aiReviewWindow.BookId == book.Id)
        {
            if (aiReviewWindow.WindowState == WindowState.Minimized) aiReviewWindow.WindowState = WindowState.Normal;
            aiReviewWindow.SyncChaptersFromBook();
            aiReviewWindow.RefreshView();
            aiReviewWindow.Activate();
            if (autoExtractCurrent) _ = aiReviewWindow.StartExtractCurrentChapterAsync();
            return;
        }

        CloseAiReviewWindowAndCancel();
        AiBookLoreSession session = aiPanel.LoreSessions.GetOrCreate(book.Id);
        var window = new AiReviewWindow(
            book,
            session,
            () => aiPanel.Client,
            () => aiPanel.CurrentSettings,
            () => currentEntry is { Kind: "章节" } ch ? ch : null)
        {
            Owner = this,
            SaveBookRequested = SaveMemoDraft,
            BookLoreChanged = OnAiLoreDataChanged,
            JumpToSourceRequested = (suggestionId, suggestion) => JumpToSource(
                suggestion.ChapterId,
                suggestion.Excerpt,
                suggestion.StartOffset,
                suggestion.Length,
                new JumpReturnTarget(book.Id, JumpReturnKind.AiReview, suggestionId))
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiReviewWindow, window)) aiReviewWindow = null;
            aiPanel.RefreshReviewBadge();
        };
        aiReviewWindow = window;
        window.Show();
        window.Activate();
        if (autoExtractCurrent) _ = window.StartExtractCurrentChapterAsync();
    }

    private void OnAiLoreDataChanged()
    {
        characterHost.ReloadFromBook();
        if (!memoPanel.HasUnsavedChanges) memoPanel.ReloadFromBook();
        SyncMemoTiles(null);
        codexWindow?.SyncFromBook();
        UpdateMapPreview();
        aiPanel.RefreshReviewBadge();
    }

    private void CloseAiReviewWindowAndCancel()
    {
        if (aiReviewWindow == null) return;
        AiReviewWindow win = aiReviewWindow;
        aiReviewWindow = null;
        win.CloseAndCancel();
    }

    private (Entry? Chapter, string Excerpt, int? StartOffset, int? Length) CaptureCurrentSelectionForAi()
    {
        Entry? chapter = currentEntry is { Kind: "章节" } ch ? ch : null;
        if (HasUsableSelection())
            return (chapter, editor.SelectedText, editor.SelectionStart, editor.SelectionLength);
        return (chapter, "", null, null);
    }

    public void OpenAiImagePromptWindow(Guid? initialCharacterId = null, bool useSelectedScene = false)
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiImagePromptWindow != null && aiImagePromptWindow.BookId == book.Id)
        {
            if (aiImagePromptWindow.WindowState == WindowState.Minimized) aiImagePromptWindow.WindowState = WindowState.Normal;
            aiImagePromptWindow.RefreshBookTargets();
            if (initialCharacterId is { } cid) aiImagePromptWindow.SelectCharacter(cid);
            else if (useSelectedScene)
            {
                (Entry? ch, string ex, int? s, int? l) = CaptureCurrentSelectionForAi();
                aiImagePromptWindow.SelectSceneExcerpt(ch, ex, s, l);
            }
            aiImagePromptWindow.Activate();
            return;
        }

        CloseAiImagePromptWindowAndCancel();
        var window = new AiImagePromptWindow(
            book,
            () => aiPanel.Client,
            () => aiPanel.CurrentSettings,
            CaptureCurrentSelectionForAi)
        {
            Owner = this,
            SaveBookRequested = SaveMemoDraft,
            MemoSaved = OnAiVisualMemoSaved
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiImagePromptWindow, window)) aiImagePromptWindow = null;
        };
        aiImagePromptWindow = window;
        if (initialCharacterId is { } targetCharId)
        {
            window.SelectCharacter(targetCharId);
        }
        else if (useSelectedScene)
        {
            (Entry? ch, string ex, int? s, int? l) = CaptureCurrentSelectionForAi();
            window.SelectSceneExcerpt(ch, ex, s, l);
        }
        window.Show();
        window.Activate();
    }

    public void OpenAiComicScriptWindow(bool useSelectedExcerpt = false)
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiComicScriptWindow != null && aiComicScriptWindow.BookId == book.Id)
        {
            if (aiComicScriptWindow.WindowState == WindowState.Minimized) aiComicScriptWindow.WindowState = WindowState.Normal;
            aiComicScriptWindow.SyncChaptersFromBook();
            if (useSelectedExcerpt)
            {
                (Entry? ch, string ex, int? s, int? l) = CaptureCurrentSelectionForAi();
                aiComicScriptWindow.LoadSelectionSource(ch, ex, s, l);
            }
            aiComicScriptWindow.Activate();
            return;
        }

        CloseAiComicScriptWindowAndCancel();
        var window = new AiComicScriptWindow(
            book,
            () => aiPanel.Client,
            () => aiPanel.CurrentSettings,
            () => currentEntry is { Kind: "章节" } ch ? ch : null,
            CaptureCurrentSelectionForAi)
        {
            Owner = this,
            SaveBookRequested = SaveMemoDraft,
            MemoSaved = OnAiVisualMemoSaved,
            JumpToSourceRequested = (entryId, excerpt, startOffset, length) => JumpToSource(
                entryId,
                excerpt,
                startOffset,
                length,
                new JumpReturnTarget(book.Id, JumpReturnKind.AiComicScript, entryId))
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiComicScriptWindow, window)) aiComicScriptWindow = null;
        };
        aiComicScriptWindow = window;
        if (useSelectedExcerpt)
        {
            (Entry? ch, string ex, int? s, int? l) = CaptureCurrentSelectionForAi();
            window.LoadSelectionSource(ch, ex, s, l);
        }
        window.Show();
        window.Activate();
    }

    private void OnAiVisualMemoSaved(Guid memoId)
    {
        if (!memoPanel.HasUnsavedChanges) memoPanel.ReloadFromBook();
        SyncMemoTiles(memoId);
        codexWindow?.SyncFromBook();
    }

    private void CloseAiImagePromptWindowAndCancel()
    {
        if (aiImagePromptWindow == null) return;
        AiImagePromptWindow win = aiImagePromptWindow;
        aiImagePromptWindow = null;
        win.CloseAndCancel();
    }

    private void CloseAiComicScriptWindowAndCancel()
    {
        if (aiComicScriptWindow == null) return;
        AiComicScriptWindow win = aiComicScriptWindow;
        aiComicScriptWindow = null;
        win.CloseAndCancel();
    }

    public void OpenAiMapPlanWindow(MapEditorWindow? targetEditor = null)
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiMapPlanWindow != null && aiMapPlanWindow.BookId == book.Id)
        {
            if (aiMapPlanWindow.WindowState == WindowState.Minimized) aiMapPlanWindow.WindowState = WindowState.Normal;
            aiMapPlanWindow.Activate();
            return;
        }

        CloseAiMapPlanWindowAndCancel();
        MapEditorWindow? editorRef = targetEditor ?? mapEditor;
        bool canSub = editorRef != null && editorRef.CanCreateSubMapFromSelected;
        var window = new AiMapPlanWindow(
            book,
            aiPanel.Client,
            () => aiPanel.CurrentSettings,
            canCreateSubMap: canSub)
        {
            Owner = editorRef ?? (Window)this,
            ApplyRequested = (generated, mode) =>
            {
                if (editorRef == null && mapEditor == null)
                    OpenMapEditor();
                MapEditorWindow? activeEditor = editorRef ?? mapEditor;
                if (activeEditor != null)
                    return activeEditor.ApplyAiGeneratedMap(generated, mode);

                NovelMap? prevMap = book.Map;
                book.Map = generated;
                string? err = SaveMemoDraft();
                if (err != null)
                {
                    book.Map = prevMap;
                    Notify(err);
                    return false;
                }
                UpdateRightRail();
                return true;
            }
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiMapPlanWindow, window)) aiMapPlanWindow = null;
        };
        aiMapPlanWindow = window;
        window.Show();
        window.Activate();
    }

    public void OpenAiAskBookWindow()
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiAskBookWindow != null && aiAskBookWindow.BookId == book.Id)
        {
            if (aiAskBookWindow.WindowState == WindowState.Minimized) aiAskBookWindow.WindowState = WindowState.Normal;
            aiAskBookWindow.Activate();
            return;
        }

        CloseAiAskBookWindowAndCancel();
        string cacheDir = System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(store.AiSettingsPath) ?? store.Root,
            "RagCache");
        var window = new AiAskBookWindow(
            book,
            aiPanel.Client,
            () => aiPanel.CurrentSettings,
            cacheDir)
        {
            Owner = this,
            JumpToSourceRequested = hit =>
            {
                switch (hit.Chunk.SourceKind)
                {
                    case RagSourceKind.Chapter:
                        JumpToSource(hit.Chunk.TargetId, hit.Chunk.Text, hit.Chunk.StartOffset, hit.Chunk.Length,
                            new JumpReturnTarget(book.Id, JumpReturnKind.Memo, hit.Chunk.TargetId));
                        break;
                    case RagSourceKind.Character:
                        OpenCharacterEditor(hit.Chunk.TargetId);
                        break;
                    case RagSourceKind.Codex:
                        OpenCodexWindow(hit.Chunk.TargetId);
                        break;
                    case RagSourceKind.MapMarker:
                        OpenMapEditor();
                        break;
                }
            },
            SaveAnswerToCodexRequested = (title, body) => SaveAiTextToCodex(book, title, body)
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiAskBookWindow, window)) aiAskBookWindow = null;
        };
        aiAskBookWindow = window;
        window.Show();
        window.Activate();
    }

    public void OpenAiConsistencyWindow()
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        if (aiConsistencyWindow != null && aiConsistencyWindow.BookId == book.Id)
        {
            if (aiConsistencyWindow.WindowState == WindowState.Minimized) aiConsistencyWindow.WindowState = WindowState.Normal;
            aiConsistencyWindow.Activate();
            return;
        }

        CloseAiConsistencyWindowAndCancel();
        var window = new AiConsistencyWindow(
            book,
            currentEntry is { Kind: "章节" } ch ? ch : null,
            aiPanel.Client,
            () => aiPanel.CurrentSettings)
        {
            Owner = this,
            JumpToChapterRequested = issue =>
            {
                JumpToSource(
                    issue.EntryId,
                    issue.ChapterQuote,
                    issue.StartOffset,
                    issue.Length,
                    new JumpReturnTarget(book.Id, JumpReturnKind.Memo, issue.EntryId));
            },
            SaveReportToCodexRequested = (title, body) => SaveAiTextToCodex(book, title, body)
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiConsistencyWindow, window)) aiConsistencyWindow = null;
        };
        aiConsistencyWindow = window;
        window.Show();
        window.Activate();
    }

    private bool SaveAiTextToCodex(Book book, string title, string body)
    {
        Memo memo = MemoModel.New(book, title, body, colorKey: null, source: null);
        string? err = SaveMemoDraft();
        if (err != null)
        {
            book.Memos?.Remove(memo);
            Notify(err);
            return false;
        }
        OnAiVisualMemoSaved(memo.Id);
        return true;
    }

    public void OpenAiDatasetExportWindow()
    {
        if (currentBook is not { } book) return;
        if (aiDatasetExportWindow != null && aiDatasetExportWindow.BookId == book.Id)
        {
            if (aiDatasetExportWindow.WindowState == WindowState.Minimized) aiDatasetExportWindow.WindowState = WindowState.Normal;
            aiDatasetExportWindow.RefreshPreview();
            aiDatasetExportWindow.Activate();
            return;
        }

        CloseAiDatasetExportWindowAndCancel();
        var window = new AiDatasetExportWindow(book, aiPanel.CurrentSettings)
        {
            Owner = this
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(aiDatasetExportWindow, window)) aiDatasetExportWindow = null;
        };
        aiDatasetExportWindow = window;
        window.Show();
        window.Activate();
    }

    private void CloseAiMapPlanWindowAndCancel()
    {
        if (aiMapPlanWindow == null) return;
        AiMapPlanWindow win = aiMapPlanWindow;
        aiMapPlanWindow = null;
        win.CloseAndCancel();
    }

    private void CloseAiAskBookWindowAndCancel()
    {
        if (aiAskBookWindow == null) return;
        AiAskBookWindow win = aiAskBookWindow;
        aiAskBookWindow = null;
        win.CloseAndCancel();
    }

    private void CloseAiConsistencyWindowAndCancel()
    {
        if (aiConsistencyWindow == null) return;
        AiConsistencyWindow win = aiConsistencyWindow;
        aiConsistencyWindow = null;
        win.CloseAndCancel();
    }

    private void CloseAiDatasetExportWindowAndCancel()
    {
        if (aiDatasetExportWindow == null) return;
        AiDatasetExportWindow win = aiDatasetExportWindow;
        aiDatasetExportWindow = null;
        win.CloseAndCancel();
    }

    private bool FlushAndCloseMemoTiles()
    {
        foreach (MemoTileWindow tile in memoTiles.ToArray())
        {
            if (!tile.FlushNow())
            {
                status.Text = tile.TileStatusText.Text;
                return false;
            }
        }
        CloseMemoTilesWithoutFlush();
        return true;
    }

    private void CloseMemoTilesWithoutFlush()
    {
        foreach (MemoTileWindow tile in memoTiles.ToArray())
        {
            tile.CloseWithoutFlush();
        }
        memoTiles.Clear();
    }

    /// <summary>Called by the character panel and the character form after they write into the Book.</summary>
    private string? SaveCharacterDraft()
    {
        if (currentBook is not { } book) return T("W.SelectBookFirst");
        try
        {
            store.Save(book);
            dirty = false;
            status.Text = T("W.StatusSaved", DateTime.Now.ToString("HH:mm:ss"), book.Title);
            return null;
        }
        catch (Exception ex)
        {
            string message = FormatSaveError(book, ex);
            status.Text = T("W.StatusSaveFailed", message);
            return message;
        }
    }

    private void OpenCharacterEditor(Guid cardId)
    {
        if (currentBook is not { } book || book.Knowledge?.FindCard(cardId) == null) return;
        if (!Save()) return;
        var window = new CharacterWindow(book, cardId)
        {
            Owner = this,
            SaveRequested = SaveCharacterDraft,
            WorkspaceStatePath = store.WorkspaceStatePath
        };
        KbSource? jumpSource = null;
        Guid? pendingImagePromptCardId = null;
        try
        {
            window.ShowDialog();
            jumpSource = window.PendingJumpSource;
            pendingImagePromptCardId = window.PendingImagePromptCardId;
        }
        finally
        {
            characterHost.ReloadFromBook();
            if (!memoPanel.HasUnsavedChanges) memoPanel.ReloadFromBook();
            codexWindow?.SyncFromBook();
            SyncGraphLayoutFromDisk(book.Id);
            // Mutations already save through SaveCharacterDraft. Viewing or cancelling a form
            // must not manufacture an unsaved book and prevent an otherwise clean exit.
            UpdateMapPreview();
        }
        if (pendingImagePromptCardId is { } promptCardId)
        {
            OpenAiImagePromptWindow(initialCharacterId: promptCardId);
        }
        else if (jumpSource != null)
        {
            JumpToSource(jumpSource.EntryId, jumpSource.Text, jumpSource.StartOffset, jumpSource.Length,
                new JumpReturnTarget(book.Id, JumpReturnKind.CharacterWindow, cardId));
        }
    }

    private void OpenCharacterGraph(Guid focus)
    {
        if (currentBook is not { } book) return;
        if (!Save()) return;
        var window = new CharacterGraphWindow(book, focus, store.WorkspaceStatePath)
        {
            Owner = this,
            SaveRequested = SaveCharacterDraft,
            OpenCard = OpenCharacterEditor
        };
        try { window.ShowDialog(); }
        finally
        {
            characterHost.ReloadFromBook();
            codexWindow?.SyncFromBook();
            SyncGraphLayoutFromDisk(book.Id);
        }
    }

    private void SyncGraphLayoutFromDisk(Guid bookId)
    {
        GraphViewState? persisted = WorkspaceStateStore.LoadGraphLayout(store.WorkspaceStatePath, bookId);
        if (persisted != null)
        {
            EnsureBookViewState(bookId).Graph = persisted;
        }
    }
    private void Notify(string message, string? caption = null)
    {
        caption ??= T("W.AppCaption");
        if (notice != null) { notice(message, caption); return; }
        MessageBox.Show(this, message, caption);
    }
    private string? Ask(string caption, string initial)
    {
        if (ask != null) return ask(caption, initial);
        var dialog = new Window { Title = caption, Owner = this, Width = 420, Height = 170, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new Thickness(15) }; var input = new TextBox { Text = initial };
        panel.Children.Add(input); var ok = new Button { Content = T("W.DialogOk"), IsDefault = true };
        ok.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(input.Text)) dialog.DialogResult = true; };
        panel.Children.Add(ok); dialog.Content = panel; dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }
    private void NewBook()
    {
        if (!Save()) return; string? name = Ask(T("W.NewBookTitle"), T("W.NewBookDefault")); if (name == null) return;
        // day16: a new book no longer opens the 题材 template picker; the template tools stay
        // reachable from the old-data archive instead.
        var book = new Book { Title = name, Knowledge = new KnowledgeBase() };
        try { store.Save(book); }
        catch (Exception ex) { Notify(T("W.CreateFailed", ex.Message)); return; }
        books.Add(book); shelf.Items.Refresh(); shelf.SelectedItem = book;
    }
    private void RenameBook()
    {
        if (currentBook == null || !Save()) return;
        string? name = Ask(T("W.RenameTitle"), currentBook.Title);
        if (name != null) { currentBook.Title = name; UpdateNavigation(); dirty = true; Save(); }
    }
    /// <summary>
    /// Takes the current book off the shelf by moving its file to the local trash. The manuscript,
    /// its knowledge base and its map travel together as one file; nothing is permanently erased.
    /// </summary>
    private void DeleteCurrentBook()
    {
        if (currentBook is not { } book) { Notify(T("W.SelectBookFirst")); return; }
        debounce.Stop();
        if (!CanLeaveKnowledge() || !CanLeaveMap())
        {
            Notify(T("W.DeleteBusy"), T("W.DeleteTitle"));
            return;
        }
        if (!Save())
        {
            Notify(T("W.DeleteDraftKept"), T("W.DeleteTitle"));
            return;
        }
        int chapters = book.Entries.Count(entry => entry.Kind == "章节");
        bool confirmed;
        if (confirmDelete != null) confirmed = confirmDelete(book);
        else
        {
            var dialog = new DeleteBookDialog(book, chapters) { Owner = this };
            deleteDialog = dialog;
            try { confirmed = dialog.ShowDialog() == true; }
            finally { deleteDialog = null; }
        }
        if (!confirmed) return;
        int index = books.IndexOf(book);
        // Mark the book as gone before the move so neither the debounce timer nor a queued save
        // can write it back after it has left the shelf.
        debounce.Stop();
        currentBook = null;
        dirty = false;
        try { store.Delete(book); }
        catch (Exception ex)
        {
            currentBook = book;
            status.Text = T("W.DeleteFailed", ex.Message);
            Notify(T("W.DeleteFailed", ex.Message), T("W.DeleteTitle"));
            UpdateNavigation();
            return;
        }
        deletedBooks.Add(book.Id);
        CloseTask26Windows(closeStats: false);
        lastChapters.Remove(book.Id);
        characterTypesByBook.Remove(book.Id);
        aiPanel.RemoveBookSession(book.Id);
        CloseAiReviewWindowAndCancel();
        CloseAiImagePromptWindowAndCancel();
        CloseAiComicScriptWindowAndCancel();
        CloseAiMapPlanWindowAndCancel();
        CloseAiAskBookWindowAndCancel();
        CloseAiConsistencyWindowAndCancel();
        CloseAiDatasetExportWindowAndCancel();
        workspaceState.Books.Remove(book.Id);
        if (workspaceState.LastBookId == book.Id) workspaceState.LastBookId = null;
        ClearJumpReturn();
        CloseMemoTilesWithoutFlush();
        CloseCodexWindowWithoutFlush();
        knowledgeWindow?.Close();
        knowledgeWindow = null;
        mapEditor?.Close();
        mapEditor = null;
        loading = true;
        books.Remove(book);
        Book? next = books.Count == 0 ? null : books[Math.Min(index, books.Count - 1)];
        currentEntry = null;
        shelf.Items.Refresh();
        shelf.SelectedItem = next;
        loading = false;
        if (next != null) SelectBook();
        else ClearBookSelection();
        status.Text = T("W.DeleteDone", book.Title);
        UpdateNavigation();
    }
    private void ClearBookSelection()
    {
        loading = true;
        currentBook = null;
        currentEntry = null;
        CloseAiReviewWindowAndCancel();
        CloseAiImagePromptWindowAndCancel();
        CloseAiComicScriptWindowAndCancel();
        CloseAiMapPlanWindowAndCancel();
        CloseAiAskBookWindowAndCancel();
        CloseAiConsistencyWindowAndCancel();
        CloseAiDatasetExportWindowAndCancel();
        aiPanel.SetBook(null);
        shelf.SelectedItem = null;
        chapters.ItemsSource = null;
        settingsList.ItemsSource = null;
        chapterSearch.Clear();
        settingSearch.Clear();
        chapterSearchActive = settingSearchActive = false;
        title.Text = "";
        editor.Text = "";
        title.IsEnabled = editor.IsEnabled = false;
        loading = false;
        ClearJumpReturn();
        workspaceState.LastBookId = null;
        ScheduleWorkspaceStateSave();
        ClearMapSelection();
        UpdateCount();
        UpdateBookTotalWords();
        outlinePanel.SetChapter(null);
        UpdateNavigation();
        UpdateSelectionActionState();
        status.Text = T("W.StatusChooseBook");
    }
    private void OpenTrash()
    {
        if (trashWindow != null) { trashWindow.Activate(); return; }
        if (!CanLeaveKnowledge() || !CanLeaveMap()) return;
        if (!Save()) return;
        var window = new TrashWindow(store) { Owner = this };
        window.Restored += book =>
        {
            deletedBooks.Remove(book.Id);
            loading = true;
            if (books.All(existing => existing.Id != book.Id)) books.Add(book);
            shelf.Items.Refresh();
            shelf.SelectedItem = books.FirstOrDefault(existing => existing.Id == book.Id);
            loading = false;
            SelectBook();
            status.Text = T("W.TrashRestored", book.Title);
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(trashWindow, window)) trashWindow = null;
            UpdateDeleteActions();
        };
        trashWindow = window;
        window.Show();
        window.Activate();
    }
    private void UpdateDeleteActions()
    {
        bool hasBook = currentBook != null;
        string deleteHelp = T(hasBook ? "W.DeleteHelp" : "W.SelectBookFirst");
        deleteMenuItem.IsEnabled = hasBook;
        shelfDeleteMenuItem.IsEnabled = hasBook;
        deleteMenuItem.ToolTip = deleteHelp;
        shelfDeleteMenuItem.ToolTip = deleteHelp;
        trashMenuItem.IsEnabled = true;
        shelfTrashMenuItem.IsEnabled = true;
        trashMenuItem.ToolTip = T("W.TrashHelp");
        shelfTrashMenuItem.ToolTip = T("W.TrashHelp");
    }
    private void NewChapter()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        NewEntry("章节");
    }
    private void OpenKnowledge()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (!Save()) return;
        ShowKnowledgeWindow(null);
    }
    private bool RecoverBookForExit()
    {
        if (currentBook is not { } book) return false;
        string message = T("W.RecoverBook") + "\n\n" + status.Text + "\n" + store.Root;
        string? folder;
        if (ChooseRecoveryFolder != null) folder = ChooseRecoveryFolder(message);
        else
        {
            if (MessageBox.Show(this, message, T("W.AppCaption"), MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return false;
            var picker = new OpenFolderDialog { Title = T("W.RecoveryFolder") };
            folder = picker.ShowDialog(this) == true ? picker.FolderName : null;
        }
        if (folder == null) return false;
        try
        {
            var recovery = new BookStore(Path.Combine(folder, "Novelsoul-Recovery-" + Guid.NewGuid().ToString("N"), "Books"));
            recovery.Save(book);
            string path = recovery.PathFor(book);
            BookStore.ReadBackup(path);
            Notify(T("W.RecoverySaved", path));
            return true;
        }
        catch (Exception ex) { Notify(T("W.BackupFailed", ex.Message)); return false; }
    }
    private void OpenMapEditor()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (mapEditor != null) { mapEditor.Activate(); return; }
        var editor = new MapEditorWindow(currentBook, store, MapSaved, OpenKnowledgeCard, id => OpenCodexWindow(id),
            (mapId, markerId) => OpenTimelineWindow(filterMarkerId: markerId))
        {
            Owner = this
        };
        editor.AiPlanRequested = () => OpenAiMapPlanWindow(editor);
        editor.Closed += (_, _) =>
        {
            if (ReferenceEquals(mapEditor, editor)) mapEditor = null;
            UpdateRightRail();
        };
        mapEditor = editor;
        editor.Show();
        editor.Activate();
    }

    public void OpenMapAtMarker(Guid mapId, Guid markerId)
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        OpenMapEditor();
        if (mapEditor == null) return;
        if (mapEditor.WindowState == WindowState.Minimized) mapEditor.WindowState = WindowState.Normal;
        mapEditor.FocusMarker(mapId, markerId);
        mapEditor.Activate();
    }

    private void MapSaved()
    {
        // Saving a map must not clear a text edit made after the editor was opened. Leave the
        // normal autosave pending so a later typing burst still reaches disk.
        if (currentBook != null) status.Text = T("W.SavedMap", currentBook.Title);
        UpdateRightRail();
        codexWindow?.SyncFromBook();
    }
    private void OpenOldData()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (!Save()) return;
        var window = new OldDataWindow(currentBook) { Owner = this };
        window.ShowDialog();
    }
    private void OpenKnowledgeCard(Guid cardId)
    {
        if (currentBook == null) return;
        if (!Save()) return;
        ShowKnowledgeWindow(null);
        knowledgeWindow?.OpenCard(cardId);
    }
    private bool CanLeaveMap()
    {
        if (mapEditor is not { HasUnsavedChanges: true } editor) return true;
        editor.Activate();
        Notify(T("W.MapUnsaved"), T("W.MapCaption"));
        return false;
    }
    private void SettingToCard()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (currentEntry is not { Kind: not "章节" } entry)
        {
            Notify(T("W.SettingCardNoSelection"), T("W.SettingCardCaption"));
            return;
        }
        if (!Save()) return;
        ShowKnowledgeWindow(entry);
    }
    private void ShowKnowledgeWindow(Entry? entry)
    {
        if (knowledgeWindow != null)
        {
            if (entry != null) knowledgeWindow.BeginCardFromEntry(entry);
            knowledgeWindow.Activate();
            return;
        }
        var window = new KnowledgeBaseWindow(currentBook!, store, KnowledgeSaved)
        {
            Owner = this,
            OpenEntryRequested = OpenKnowledgeSource
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(knowledgeWindow, window)) knowledgeWindow = null;
            UpdateRightRail();
        };
        knowledgeWindow = window;
        window.Show();
        if (entry != null) window.BeginCardFromEntry(entry);
        else window.Activate();
    }
    private void KnowledgeSaved()
    {
        dirty = false;
        if (currentBook != null) status.Text = T("W.SavedKnowledge", currentBook.Title);
        UpdateRightRail();
    }
    /// <summary>Opens a source chapter without bypassing the manuscript draft protection.</summary>
    private bool OpenKnowledgeSource(Guid entryId)
    {
        Entry? entry = currentBook?.Entries.FirstOrDefault(candidate => candidate.Id == entryId);
        if (entry == null) return false;
        if (!Save()) return false;
        ShowEntry(entry);
        return true;
    }
    private void NewSetting()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        // Category and default title are stored author data, so they stay Chinese
        // regardless of the interface language.
        string? kind = Ask(T("W.SettingCategoryTitle"), "角色");
        if (kind != null) NewEntry("设定·" + kind);
    }
    private void NewEntry(string kind)
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (!Save()) return;
        string label = kind == "章节" ? T("W.Chapters") : kind;
        string? name = Ask(T("W.NewEntryTitle", label), kind == "章节" ? "新章节" : "新设定");
        if (name == null) return;
        AddEntry(new Entry { Kind = kind, Title = name });
    }
    private void AddEntry(Entry entry)
    {
        currentBook!.Entries.Add(entry);
        chapterSearch.Clear(); settingSearch.Clear();
        chapterSearchActive = settingSearchActive = false;
        loading = true;
        ApplyChapterFilter("");
        ApplySettingFilter("");
        // A legacy text setting is shown as a memo row; opening it there keeps one editing surface.
        if (entry.Kind != "章节") rightSection = RightSection.Memo;
        loading = false;
        UpdateRightRail();
        ShowEntry(entry);
        dirty = true; Save(); editor.Focus(); UpdateCount();
        if (entry.Kind == "章节") chapters.ScrollIntoView(entry); else settingsList.ScrollIntoView(entry);
    }
    private void BackToChapter()
    {
        if (currentBook is not { } book)
        {
            Notify(T("W.SelectBookFirst"));
            return;
        }
        if (!Save()) return;
        Entry? target = null;
        if (lastChapters.TryGetValue(book.Id, out Guid id))
            target = book.Entries.FirstOrDefault(entry => entry.Id == id && entry.Kind == "章节");
        target ??= book.Entries.FirstOrDefault(entry => entry.Kind == "章节");
        if (target == null)
        {
            status.Text = T("W.NoChaptersStatus");
            Notify(T("W.NoChaptersNotify"), T("W.BackToChapterCaption"));
            return;
        }
        chapterSearch.Clear(); chapterSearchActive = false;
        loading = true;
        ApplyChapterFilter("");
        chapters.SelectedItem = target;
        loading = false;
        if (!ReferenceEquals(currentEntry, target)) ShowEntry(target);
        else UpdateNavigation();
        chapters.ScrollIntoView(target);
        editor.Focus();
    }
    private void MoveChapter(int direction)
    {
        if (currentBook is not { } book || currentEntry is not { Kind: "章节" } chapter ||
            book.AdjacentChapter(chapter, direction) is not { } neighbor || !Save()) return;
        book.SwapChapters(chapter, neighbor);
        dirty = true;
        if (!Save())
        {
            book.SwapChapters(chapter, neighbor);
            dirty = false;
            Notify(T("W.ChapterOrderRestoreFailed", status.Text));
            status.Text = T("W.ChapterMoveFailed");
            return;
        }
        loading = true;
        ((ListCollectionView)chapters.ItemsSource).Refresh();
        chapters.SelectedItem = chapter;
        loading = false;
        UpdateNavigation();
        chapters.ScrollIntoView(chapter);
    }
    private void BackupBook()
    {
        if (currentBook == null || !Save()) return;
        var dialog = new SaveFileDialog { Filter = T("W.BackupFilter"), DefaultExt = ".novelsoul.json",
            FileName = T("W.BackupFileName"), OverwritePrompt = false };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            store.ExportBackup(currentBook, dialog.FileName);
            status.Text = T("W.BackedUp", currentBook.Title);
        }
        catch (Exception ex) { Notify(T("W.BackupFailed", ex.Message)); }
    }
    private void RestoreBook()
    {
        if (!CanLeaveKnowledge() || !Save()) return;
        var dialog = new OpenFileDialog { Filter = T("W.RestoreFilter"), CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        Book restored;
        try { restored = BookStore.ReadBackup(dialog.FileName); }
        catch (Exception ex) { Notify(T("W.ReadBackupFailed", ex.Message)); return; }
        int index = books.FindIndex(book => book.Id == restored.Id);
        string prompt = index < 0
            ? T("W.RestoreNewPrompt", restored.Title)
            : T("W.RestoreReplacePrompt", restored.Title, books[index].Title);
        if (MessageBox.Show(this, prompt, T("W.RestoreCaption"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        string? snapshot;
        try { snapshot = store.RestoreBackup(restored, index >= 0); }
        catch (Exception ex) { Notify(T("W.RestoreFailed", ex.Message)); return; }
        loading = true;
        lastChapters.Remove(restored.Id);
        if (index < 0) books.Add(restored);
        else books[index] = restored;
        shelf.Items.Refresh();
        shelf.SelectedItem = restored;
        loading = false;
        SelectBook();
        status.Text = T("W.Restored", restored.Title);
        if (snapshot != null)
            Notify(T("W.RestoreSnapshotSaved", Path.GetFileName(snapshot)), T("W.RestoreSnapshotCaption"));
    }
    private bool CanLeaveKnowledge()
    {
        if (knowledgeWindow is not { HasUnsavedChanges: true }) return true;
        knowledgeWindow.Activate();
        Notify(T("W.KnowledgeUnsaved"), T("W.KnowledgeCaption"));
        return false;
    }
    private void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo(store.Root) { UseShellExecute = true }); }
        catch (Exception ex) { Notify(T("W.DataFolderFailed", ex.Message)); }
    }

    internal Book? ImportShowcaseBook(ShowcaseEdition edition, bool suppressNoticeIfExists = false)
    {
        if (!CanLeaveKnowledge() || !CanLeaveMap() || !Save()) return null;

        Guid targetId = BuiltInShowcaseBooks.IdFor(edition);
        Book? existing = books.FirstOrDefault(b => b.Id == targetId);
        if (existing == null)
        {
            string diskPath = Path.Combine(store.Root, targetId.ToString("N") + ".json");
            if (File.Exists(diskPath))
            {
                try
                {
                    existing = BookStore.ReadBackup(diskPath);
                    deletedBooks.Remove(existing.Id);
                    books.Add(existing);
                    shelf.Items.Refresh();
                }
                catch
                {
                    // If the existing file is unreadable, fall through to surface save error or keep safe.
                }
            }
        }

        if (existing != null)
        {
            shelf.SelectedItem = existing;
            shelf.ScrollIntoView(existing);
            string msg = T("W.ShowcaseExistsLocated", existing.Title);
            status.Text = msg;
            if (!suppressNoticeIfExists) Notify(msg, T("W.ShowcaseCaption"));
            return existing;
        }

        Book created = BuiltInShowcaseBooks.Create(edition);
        try
        {
            store.Save(created);
        }
        catch (Exception ex)
        {
            Notify(T("W.ShowcaseImportFailed", ex.Message), T("W.ShowcaseCaption"));
            return null;
        }

        deletedBooks.Remove(created.Id);
        lastChapters.Remove(created.Id);
        books.Add(created);
        shelf.Items.Refresh();
        shelf.SelectedItem = created;
        shelf.ScrollIntoView(created);
        status.Text = T("W.ShowcaseImported", created.Title);
        return created;
    }

    internal int ImportAllShowcaseBooks()
    {
        if (!CanLeaveKnowledge() || !CanLeaveMap() || !Save()) return 0;

        ShowcaseEdition[] order = string.Equals(Localization.Current, "ja-JP", StringComparison.Ordinal)
            ? new[] { ShowcaseEdition.Japanese, ShowcaseEdition.Chinese }
            : new[] { ShowcaseEdition.Chinese, ShowcaseEdition.Japanese };

        int imported = 0;
        Book? focus = null;
        foreach (ShowcaseEdition edition in order)
        {
            Guid targetId = BuiltInShowcaseBooks.IdFor(edition);
            bool existedBefore = books.Any(b => b.Id == targetId) ||
                File.Exists(Path.Combine(store.Root, targetId.ToString("N") + ".json"));
            Book? result = ImportShowcaseBook(edition, suppressNoticeIfExists: true);
            if (result != null)
            {
                if (!existedBefore) imported++;
                focus ??= result;
            }
        }

        if (focus != null)
        {
            shelf.SelectedItem = focus;
            shelf.ScrollIntoView(focus);
        }

        if (imported == 0 && focus != null)
        {
            string msg = T("W.ShowcaseBothExist", focus.Title);
            status.Text = msg;
            Notify(msg, T("W.ShowcaseCaption"));
        }
        else if (imported > 0)
        {
            status.Text = T("W.ShowcaseImportedBoth", imported);
        }
        return imported;
    }

    private void ImportSmartTxt()
    {
        if (!CanLeaveKnowledge() || !CanLeaveMap() || !Save()) return;
        string? path;
        if (PickSmartImportFile != null)
        {
            path = PickSmartImportFile();
        }
        else
        {
            var picker = new OpenFileDialog { Filter = T("W.ImportFilter"), CheckFileExists = true };
            path = picker.ShowDialog(this) == true ? picker.FileName : null;
        }
        if (string.IsNullOrWhiteSpace(path)) return;

        TxtImportDialog dialog;
        try
        {
            dialog = new TxtImportDialog(path, currentBook) { Owner = this };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Notify(T("Txt.ImportReadFailed", ex.Message));
            return;
        }

        if (ConfigureSmartImportDialog != null)
        {
            dialog.Loaded += (_, _) => ConfigureSmartImportDialog(dialog);
        }

        bool accepted = dialog.ShowDialog() == true || dialog.Confirmed;
        if (!accepted) return;

        ApplyTxtImport(dialog.CurrentPreview, dialog.SelectedMode, dialog.ResultBookTitle);
    }

    internal bool ApplyTxtImport(TxtImportPreview preview, TxtImportMode mode, string? customBookTitle = null)
    {
        if (mode == TxtImportMode.AppendToCurrent)
        {
            if (currentBook is not { } targetBook)
            {
                Notify(T("W.SelectBookFirst"));
                return false;
            }
            if (!Save()) return false;

            List<Entry> added = TxtBookImporter.CreateEntries(preview);
            if (added.Count == 0) return false;
            int beforeCount = targetBook.Entries.Count;
            targetBook.Entries.AddRange(added);
            try
            {
                store.Save(targetBook);
                dirty = false;
            }
            catch (Exception ex)
            {
                targetBook.Entries.RemoveRange(beforeCount, added.Count);
                Notify(T("Txt.ImportSaveFailed", ex.Message));
                return false;
            }

            chapterSearch.Clear();
            chapterSearchActive = false;
            loading = true;
            ApplyChapterFilter("");
            if (chapters.ItemsSource is ListCollectionView view) view.Refresh();
            loading = false;
            ShowEntry(added[0], restoreViewState: false);
            chapters.ScrollIntoView(added[0]);
            status.Text = T("Txt.ImportAppendDone", targetBook.Title, added.Count);
            return true;
        }

        Book created = TxtBookImporter.CreateBook(preview, customBookTitle);
        try
        {
            store.Save(created);
        }
        catch (Exception ex)
        {
            Notify(T("Txt.ImportSaveFailed", ex.Message));
            return false;
        }

        books.Add(created);
        shelf.Items.Refresh();
        shelf.SelectedItem = created;
        status.Text = T("Txt.ImportNewDone", created.Title, created.Entries.Count);
        return true;
    }

    private void ImportChapter()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        if (!Save()) return;
        var dialog = new OpenFileDialog { Filter = T("W.ImportFilter"), CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        Entry entry;
        try { entry = ManuscriptText.ReadChapter(dialog.FileName); }
        catch (DecoderFallbackException) { Notify(T("W.ImportUtf8")); return; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { Notify(T("W.ImportFailed", ex.Message)); return; }
        AddEntry(entry);
    }
    private void Export()
    {
        if (currentEntry == null) return;
        ExportText(title.Text + Environment.NewLine + editor.Text, T("W.ExportDefaultName"));
    }
    private void ExportBook()
    {
        if (currentBook == null || !currentBook.Entries.Any(entry => entry.Kind == "章节"))
        {
            Notify(T("W.NoExportChapters"));
            return;
        }
        ExportText(ManuscriptText.FormatBook(currentBook), T("W.WholeBookFileName"));
    }
    private void ExportText(string text, string fileName)
    {
        var dialog = new SaveFileDialog { Filter = T("W.ExportFilter"), DefaultExt = ".txt", AddExtension = true, OverwritePrompt = true, FileName = fileName };
        if (dialog.ShowDialog(this) != true) return;
        try { ManuscriptText.WriteExport(dialog.FileName, text); }
        catch (Exception ex) { Notify(T("W.ExportFailed", ex.Message)); }
    }

    // ---------------------------------------------------------------- workspace link & state

    private void BuildEditorContextMenu()
    {
        var contextMenu = new ContextMenu();
        ctxCut = new MenuItem { Header = T("W.ContextCut") };
        ctxCut.Click += (_, _) => editor.Cut();
        ctxCopy = new MenuItem { Header = T("W.ContextCopy") };
        ctxCopy.Click += (_, _) => editor.Copy();
        ctxPaste = new MenuItem { Header = T("W.ContextPaste") };
        ctxPaste.Click += (_, _) => editor.Paste();
        ctxSelectAll = new MenuItem { Header = T("W.ContextSelectAll") };
        ctxSelectAll.Click += (_, _) => editor.SelectAll();
        ctxToMemo = new MenuItem { Header = T("W.SelectionToMemo"), InputGestureText = "Ctrl+Alt+M" };
        ctxToMemo.Click += (_, _) => SaveSelectionAsMemo();
        ctxLinkChar = new MenuItem { Header = T("W.SelectionLinkChar"), InputGestureText = "Ctrl+Alt+C" };
        ctxLinkChar.Click += (_, _) => LinkSelectionToCharacter();
        ctxScenePrompt = new MenuItem { Header = T("W.CtxScenePrompt") };
        ctxScenePrompt.Click += (_, _) => OpenAiImagePromptWindow(useSelectedScene: true);
        ctxComicExcerpt = new MenuItem { Header = T("W.CtxComicExcerpt") };
        ctxComicExcerpt.Click += (_, _) => OpenAiComicScriptWindow(useSelectedExcerpt: true);

        contextMenu.Items.Add(ctxCut);
        contextMenu.Items.Add(ctxCopy);
        contextMenu.Items.Add(ctxPaste);
        contextMenu.Items.Add(ctxSelectAll);
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(ctxToMemo);
        contextMenu.Items.Add(ctxLinkChar);
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(ctxScenePrompt);
        contextMenu.Items.Add(ctxComicExcerpt);
        contextMenu.Opened += (_, _) => RefreshEditorContextMenuState();
        editor.ContextMenu = contextMenu;
    }

    private void RefreshEditorContextMenuState()
    {
        bool hasSelection = HasUsableSelection();
        bool hasText = editor.IsEnabled && !string.IsNullOrEmpty(editor.Text);
        ctxCut.IsEnabled = editor.IsEnabled && editor.SelectionLength > 0 && !editor.IsReadOnly;
        ctxCopy.IsEnabled = editor.IsEnabled && editor.SelectionLength > 0;
        ctxPaste.IsEnabled = editor.IsEnabled && !editor.IsReadOnly;
        ctxSelectAll.IsEnabled = hasText;
        ctxToMemo.IsEnabled = hasSelection;
        ctxLinkChar.IsEnabled = hasSelection;
        ctxScenePrompt.IsEnabled = hasSelection;
        ctxComicExcerpt.IsEnabled = hasSelection;
    }

    private void RefreshSelectionBarLocalization()
    {
        selectionToMemoButton.Content = T("W.SelectionToMemo");
        selectionToMemoButton.ToolTip = T("W.SelectionToMemoTip");
        AutomationProperties.SetName(selectionToMemoButton, T("W.SelectionToMemo"));

        selectionLinkCharButton.Content = T("W.SelectionLinkChar");
        selectionLinkCharButton.ToolTip = T("W.SelectionLinkCharTip");
        AutomationProperties.SetName(selectionLinkCharButton, T("W.SelectionLinkChar"));

        if (lastJumpReturn != null)
        {
            string key = lastJumpReturn.Kind switch
            {
                JumpReturnKind.Memo => "W.ReturnToMemo",
                JumpReturnKind.AiReview => "W.ReturnToAiReview",
                JumpReturnKind.AiComicScript => "W.ReturnToAiComic",
                JumpReturnKind.Timeline => "W.ReturnToTimeline",
                _ => "W.ReturnToCharacter"
            };
            returnToSourceButton.Content = T(key);
            AutomationProperties.SetName(returnToSourceButton, T(key));
        }

        if (ctxCut != null)
        {
            ctxCut.Header = T("W.ContextCut");
            ctxCopy.Header = T("W.ContextCopy");
            ctxPaste.Header = T("W.ContextPaste");
            ctxSelectAll.Header = T("W.ContextSelectAll");
            ctxToMemo.Header = T("W.SelectionToMemo");
            ctxLinkChar.Header = T("W.SelectionLinkChar");
            ctxScenePrompt.Header = T("W.CtxScenePrompt");
            ctxComicExcerpt.Header = T("W.CtxComicExcerpt");
        }
    }

    private bool HasUsableSelection() =>
        currentBook != null && currentEntry != null && editor.IsEnabled &&
        editor.SelectionLength > 0 && !string.IsNullOrWhiteSpace(editor.SelectedText);

    private void UpdateSelectionActionState()
    {
        bool hasSelection = HasUsableSelection();
        selectionToMemoButton.IsEnabled = hasSelection;
        selectionLinkCharButton.IsEnabled = hasSelection;
    }

    private (string Excerpt, int StartOffset, int Length)? CaptureEditorSelection()
    {
        if (currentBook == null || currentEntry == null || !HasUsableSelection())
        {
            Notify(T("W.SelectTextFirst"));
            return null;
        }
        return (editor.SelectedText, editor.SelectionStart, editor.SelectionLength);
    }

    private void SaveSelectionAsMemo()
    {
        if (currentBook is not { } book || currentEntry is not { } entry)
        {
            Notify(T("W.SelectTextFirst"));
            return;
        }
        if (CaptureEditorSelection() is not { } picked) return;
        if (!Save()) return;

        var source = new MemoSource
        {
            EntryId = entry.Id,
            EntryTitle = entry.Title,
            Excerpt = picked.Excerpt,
            StartOffset = picked.StartOffset,
            Length = picked.Length
        };
        string defaultTitle = MemoModel.BuildDefaultTitle(picked.Excerpt, entry.Title);
        string? initialColor = memoPanel.ActiveColorFilter != null && MemoColors.IsValid(memoPanel.ActiveColorFilter)
            ? memoPanel.ActiveColorFilter
            : null;
        Memo memo = MemoModel.New(book, defaultTitle, picked.Excerpt.Trim(), initialColor, source);
        string? error = SaveMemoDraft();
        if (error != null)
        {
            book.Memos?.Remove(memo);
            Notify(T("Memo.SaveFailed", error));
            return;
        }

        if (toolsCollapsed) ExpandTools();
        SelectRightSection(RightSection.Memo);
        memoPanel.SelectMemoById(memo.Id);
        codexWindow?.SyncFromBook();
        status.Text = T("W.SavedSelectionToMemo");
    }

    private void LinkSelectionToCharacter()
    {
        if (currentBook is not { } book || currentEntry is not { } entry)
        {
            Notify(T("W.SelectTextFirst"));
            return;
        }
        if (CaptureEditorSelection() is not { } picked) return;
        if (!Save()) return;

        List<KbCard> characters = CharacterModel.Characters(book);
        LinkCharacterChoice? choice = LinkCharacterDialog.Ask(this, characters, entry.Title, picked.Excerpt);
        if (choice == null) return;

        KnowledgeBase previous = book.EnsureKnowledge().Clone();
        try
        {
            KbCard? target = null;
            if (choice.ExistingCardId is { } existingId)
            {
                target = book.Knowledge?.FindCard(existingId);
            }
            else if (!string.IsNullOrWhiteSpace(choice.NewCharacterName))
            {
                KbType roleType = CharacterModel.EnsureRoleType(book);
                target = CharacterModel.Create(book, choice.NewCharacterName, roleType);
            }
            if (target == null) return;

            bool added = CharacterModel.AddSource(target, entry, picked.Excerpt, picked.StartOffset, picked.Length);
            string? error = SaveCharacterDraft();
            if (error != null)
            {
                book.Knowledge = previous;
                Notify(T("Char.SaveFailed", error));
                return;
            }

            if (toolsCollapsed) ExpandTools();
            SelectRightSection(RightSection.Character);
            characterHost.ReloadFromBook();
            characterHost.Select(target.Id);
            codexWindow?.SyncFromBook();
            status.Text = added
                ? T("W.LinkedSelectionToCharacter", target.Title)
                : T("W.LinkedSelectionDuplicate", target.Title);
        }
        catch (Exception ex)
        {
            book.Knowledge = previous;
            Notify(T("Char.SaveFailed", ex.Message));
        }
    }

    private void JumpToSource(Guid entryId, string? excerpt, int? startOffset, int? length, JumpReturnTarget returnTarget)
    {
        if (currentBook is not { } book) return;
        Entry? entry = book.Entries.FirstOrDefault(candidate => candidate.Id == entryId);
        if (entry == null)
        {
            status.Text = T("W.SourceEntryMissing");
            Notify(T("W.SourceEntryMissing"));
            return;
        }
        if (!Save()) return;

        if (entry.Kind == "章节" && chapterSearchActive)
        {
            chapterSearch.Clear();
            chapterSearchActive = false;
            loading = true;
            ApplyChapterFilter("");
            loading = false;
            UpdateChapterResults();
        }

        ShowEntry(entry, restoreViewState: false);
        if (entry.Kind == "章节") chapters.ScrollIntoView(entry);

        (int start, int hitLength) = ManuscriptText.LocateExcerpt(editor.Text, excerpt, startOffset, length);
        editor.Focus();
        editor.Select(start, hitLength);
        int line = editor.GetLineIndexFromCharacterIndex(Math.Clamp(start, 0, editor.Text.Length));
        if (line >= 0) editor.ScrollToLine(line);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (currentBook?.Id != book.Id || currentEntry?.Id != entry.Id) return;
            int retryLine = editor.GetLineIndexFromCharacterIndex(Math.Clamp(start, 0, editor.Text.Length));
            if (retryLine >= 0) editor.ScrollToLine(retryLine);
        }), DispatcherPriority.Loaded);

        lastJumpReturn = returnTarget.BookId == book.Id ? returnTarget : null;
        UpdateJumpReturnChrome();
        status.Text = T("W.JumpedToSource", entry.Title);
    }

    private void ReturnToJumpSource()
    {
        if (lastJumpReturn is not { } target || currentBook is not { } book || target.BookId != book.Id)
        {
            ClearJumpReturn();
            return;
        }

        if (target.Kind == JumpReturnKind.AiReview)
        {
            Guid suggestionId = target.TargetId;
            ClearJumpReturn();
            OpenAiReviewWindow(autoExtractCurrent: false);
            aiReviewWindow?.FocusSuggestion(suggestionId);
            return;
        }

        if (target.Kind == JumpReturnKind.AiComicScript)
        {
            ClearJumpReturn();
            OpenAiComicScriptWindow(useSelectedExcerpt: false);
            return;
        }

        if (target.Kind == JumpReturnKind.Timeline)
        {
            Guid evId = target.TargetId;
            ClearJumpReturn();
            OpenTimelineWindow(selectEventId: evId);
            return;
        }

        if (target.Kind == JumpReturnKind.Memo)
        {
            if (MemoModel.Find(book, target.TargetId) is not { Deleted: false } &&
                MemoModel.FindLegacy(book, target.TargetId) == null)
            {
                ClearJumpReturn();
                status.Text = T("W.ReturnTargetMissing");
                Notify(T("W.ReturnTargetMissing"));
                return;
            }
            if (toolsCollapsed) ExpandTools();
            SelectRightSection(RightSection.Memo);
            memoPanel.SelectMemoById(target.TargetId);
            ClearJumpReturn();
            return;
        }

        if (book.Knowledge?.FindCard(target.TargetId) == null)
        {
            ClearJumpReturn();
            status.Text = T("W.ReturnTargetMissing");
            Notify(T("W.ReturnTargetMissing"));
            return;
        }

        if (toolsCollapsed) ExpandTools();
        SelectRightSection(RightSection.Character);
        characterHost.Select(target.TargetId);
        bool openWindow = target.Kind == JumpReturnKind.CharacterWindow;
        Guid cardId = target.TargetId;
        ClearJumpReturn();
        if (openWindow) OpenCharacterEditor(cardId);
    }

    private void ClearJumpReturn()
    {
        lastJumpReturn = null;
        UpdateJumpReturnChrome();
    }

    private void UpdateJumpReturnChrome()
    {
        if (returnToSourceButton == null) return;
        if (lastJumpReturn == null || currentBook == null || lastJumpReturn.BookId != currentBook.Id)
        {
            returnToSourceButton.Visibility = Visibility.Collapsed;
            return;
        }
        string key = lastJumpReturn.Kind switch
        {
            JumpReturnKind.Memo => "W.ReturnToMemo",
            JumpReturnKind.AiReview => "W.ReturnToAiReview",
            JumpReturnKind.AiComicScript => "W.ReturnToAiComic",
            JumpReturnKind.Timeline => "W.ReturnToTimeline",
            _ => "W.ReturnToCharacter"
        };
        returnToSourceButton.Content = T(key);
        AutomationProperties.SetName(returnToSourceButton, T(key));
        returnToSourceButton.Visibility = Visibility.Visible;
    }

    private void RestoreWorkspaceStateAtStartup()
    {
        workspaceState = WorkspaceStateStore.Load(store.WorkspaceStatePath);
        restoringWorkspace = true;
        try
        {
            fontSizeBox.SelectedItem = workspaceState.FontSize;
            editor.FontSize = workspaceState.FontSize;

            SetUserToolWidth(workspaceState.ToolWidth);
            rightSection = ParseRightSection(workspaceState.RightSection);
            if (!workspaceState.ToolsCollapsed) ExpandTools();
            else UpdateRightRail();

            if (workspaceState.NavCollapsed) CollapseNavigation();

            if (books.Count > 0)
            {
                Book? preferred = workspaceState.LastBookId is { } lastId
                    ? books.FirstOrDefault(b => b.Id == lastId)
                    : null;
                shelf.SelectedItem = preferred ?? books[0];
            }
        }
        finally
        {
            restoringWorkspace = false;
        }
    }

    private static RightSection ParseRightSection(string? raw) => raw switch
    {
        "Character" => RightSection.Character,
        "Ai" => RightSection.Ai,
        _ => RightSection.Memo
    };

    private BookViewState EnsureBookViewState(Guid bookId)
    {
        if (!workspaceState.Books.TryGetValue(bookId, out BookViewState? state))
        {
            state = new BookViewState();
            workspaceState.Books[bookId] = state;
        }
        return state;
    }

    private void CaptureCurrentEntryViewState()
    {
        if (loading || restoringEntryView || currentBook == null || currentEntry == null) return;
        if (pendingEntryRestore is { } pending && pending.BookId == currentBook.Id) return;
        BookViewState bookState = EnsureBookViewState(currentBook.Id);
        bookState.LastEntryId = currentEntry.Id;
        double offset = FindEditorScrollViewer()?.VerticalOffset
            ?? (bookState.Entries.TryGetValue(currentEntry.Id, out EntryViewState? prev) ? prev.VerticalOffset : 0);
        bookState.Entries[currentEntry.Id] = new EntryViewState
        {
            VerticalOffset = Math.Max(0, offset),
            CaretIndex = Math.Clamp(editor.CaretIndex, 0, editor.Text.Length)
        };
    }

    private void OnEditorScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (loading || restoringEntryView || restoringWorkspace || pendingEntryRestore != null) return;
        if (currentBook == null || currentEntry == null) return;
        CaptureCurrentEntryViewState();
        ScheduleWorkspaceStateSave();
    }

    private void ScheduleRestoreEntryViewState()
    {
        if (pendingEntryRestore == null) return;
        ApplyPendingEntryViewState(clearPending: false);
        Dispatcher.BeginInvoke(new Action(() => ApplyPendingEntryViewState(clearPending: true)),
            DispatcherPriority.Loaded);
    }

    private void ResetEditorToTop()
    {
        void ApplyReset()
        {
            if (pendingEntryRestore != null) return;
            restoringEntryView = true;
            try
            {
                editor.CaretIndex = 0;
                editor.ScrollToHome();
                ScrollViewer? viewer = FindEditorScrollViewer();
                if (viewer != null)
                {
                    editor.UpdateLayout();
                    viewer.UpdateLayout();
                    viewer.ScrollToVerticalOffset(0);
                }
            }
            finally
            {
                restoringEntryView = false;
            }
        }

        ApplyReset();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (editor.SelectionLength > 0 || editor.CaretIndex > 0) return;
            ApplyReset();
        }), DispatcherPriority.Loaded);
    }

    private void ApplyPendingEntryViewState(bool clearPending = true)
    {
        if (pendingEntryRestore is not { } pending || currentBook == null || currentEntry == null ||
            pending.BookId != currentBook.Id)
            return;

        ScrollViewer? viewer = FindEditorScrollViewer();
        if (viewer == null && !clearPending) return;

        restoringEntryView = true;
        try
        {
            int caret = Math.Clamp(pending.State.CaretIndex, 0, editor.Text.Length);
            editor.CaretIndex = caret;
            if (viewer != null)
            {
                editor.UpdateLayout();
                viewer.UpdateLayout();
                viewer.ScrollToVerticalOffset(Math.Max(0, pending.State.VerticalOffset));
            }
        }
        finally
        {
            restoringEntryView = false;
            if (clearPending && viewer != null) pendingEntryRestore = null;
        }
    }

    private ScrollViewer? FindEditorScrollViewer()
    {
        if (editor.Template?.FindName("PART_ContentHost", editor) is ScrollViewer direct)
            return direct;
        return FindDescendant<ScrollViewer>(editor);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed) return typed;
            T? nested = FindDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private void ScheduleWorkspaceStateSave()
    {
        if (restoringWorkspace) return;
        stateSaveDebounce.Stop();
        stateSaveDebounce.Start();
    }

    private void SaveWorkspaceStateNow()
    {
        stateSaveDebounce.Stop();
        if (restoringWorkspace) return;
        try
        {
            workspaceState.NavCollapsed = navCollapsed;
            workspaceState.ToolsCollapsed = toolsCollapsed;
            workspaceState.ToolWidth = userToolWidth;
            workspaceState.RightSection = rightSection.ToString();
            if (fontSizeBox.SelectedItem is int size) workspaceState.FontSize = size;
            if (currentBook != null && !deletedBooks.Contains(currentBook.Id))
                workspaceState.LastBookId = currentBook.Id;
            WorkspaceStateStore.Save(store.WorkspaceStatePath, workspaceState);
        }
        catch
        {
            // Workspace state persistence must never block editing, book saving, or exiting.
        }
    }

    private sealed class VolumeGroupDescription(Book book) : System.ComponentModel.GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, System.Globalization.CultureInfo culture)
            => item is Entry entry ? VolumeOutlineModel.GetVolumeGroupKey(book, entry) : "__ungrouped__";
    }

    public Button NewVolumeButton => newVolume;
    public Button OutlineToggleButton => outlineToggle;
    public ChapterOutlinePanel OutlinePanel => outlinePanel;
    public TextBlock BookTotalWordsText => bookTotalWords;
    public bool IsOutlineVisible => outlineVisible;

    public void ToggleOutlinePanel(bool? show = null)
    {
        outlineVisible = show ?? !outlineVisible;
        outlineSplitter.Visibility = outlineVisible ? Visibility.Visible : Visibility.Collapsed;
        outlinePanel.Visibility = outlineVisible ? Visibility.Visible : Visibility.Collapsed;
        if (outlineVisible)
        {
            outlineSplitColumn.Width = new GridLength(5);
            outlineColumn.Width = new GridLength(250);
            outlinePanel.SetChapter(currentEntry);
        }
        else
        {
            outlinePanel.FlushPendingSynopsis();
            outlineSplitColumn.Width = new GridLength(0);
            outlineColumn.Width = new GridLength(0);
        }
    }

    public BookVolume? CreateVolumeForCurrentBook(string? volumeTitle)
    {
        if (currentBook == null) return null;
        BookVolume vol = VolumeOutlineModel.CreateVolume(currentBook, volumeTitle);
        dirty = true;
        Save();
        RebuildChapterView();
        return vol;
    }

    public bool RenameVolumeForCurrentBook(Guid volumeId, string newTitle)
    {
        if (currentBook == null) return false;
        if (!VolumeOutlineModel.RenameVolume(currentBook, volumeId, newTitle)) return false;
        dirty = true;
        Save();
        RebuildChapterView();
        return true;
    }

    public bool DeleteVolumeForCurrentBook(Guid volumeId)
    {
        if (currentBook == null) return false;
        if (!VolumeOutlineModel.DeleteVolume(currentBook, volumeId)) return false;
        dirty = true;
        Save();
        RebuildChapterView();
        return true;
    }

    public bool AssignChapterToVolumeForCurrentBook(Entry chapter, Guid? volumeId)
    {
        if (currentBook == null) return false;
        if (!VolumeOutlineModel.AssignChapterToVolume(currentBook, chapter, volumeId)) return false;
        dirty = true;
        Save();
        RebuildChapterView(chapter);
        return true;
    }

    private void RebuildChapterView(Entry? keepSelected = null)
    {
        Entry? target = keepSelected ?? currentEntry;
        loading = true;
        try
        {
            chapters.ItemsSource = currentBook == null ? null : CreateChapterView(currentBook);
            ApplyChapterFilter(chapterSearchActive ? chapterQuery : "");
            if (target is { Kind: "章节" } && chapters.ItemsSource is ListCollectionView view && view.Contains(target))
                chapters.SelectedItem = target;
            UpdateBookTotalWords();
        }
        finally
        {
            loading = false;
        }
        UpdateNavigation();
    }

    private void PromptCreateVolume()
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return; }
        string defaultName = T("Vol.DefaultTitle", (currentBook.Volumes?.Count ?? 0) + 1);
        string? name = Ask(T("Vol.PromptTitle"), defaultName);
        if (string.IsNullOrWhiteSpace(name)) return;
        CreateVolumeForCurrentBook(name);
    }

    private void PromptRenameVolume(Guid volumeId)
    {
        if (currentBook == null) return;
        BookVolume? vol = VolumeOutlineModel.FindVolume(currentBook, volumeId);
        if (vol == null) return;
        string? name = Ask(T("Vol.PromptTitle"), vol.Title);
        if (string.IsNullOrWhiteSpace(name)) return;
        RenameVolumeForCurrentBook(volumeId, name);
    }

    private void ConfirmDeleteVolume(Guid volumeId)
    {
        if (currentBook == null) return;
        BookVolume? vol = VolumeOutlineModel.FindVolume(currentBook, volumeId);
        if (vol == null) return;
        if (MessageBox.Show(this, T("Vol.DeleteConfirm", vol.Title), T("Vol.Delete"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        DeleteVolumeForCurrentBook(volumeId);
    }

    private void AddChapterInVolume(Guid? volumeId)
    {
        if (currentBook == null) return;
        NewChapter();
        if (currentEntry is { Kind: "章节" } entry && volumeId != null)
            AssignChapterToVolumeForCurrentBook(entry, volumeId);
    }

    private void ConfigureChapterGroupingAndDragDrop()
    {
        chapters.AllowDrop = true;
        chapters.PreviewMouseLeftButtonDown += (_, e) =>
        {
            chapterDragStart = e.GetPosition(chapters);
            draggedChapter = FindAncestorDataContext<Entry>(e.OriginalSource as DependencyObject);
        };
        chapters.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || draggedChapter is not { Kind: "章节" }) return;
            Vector diff = e.GetPosition(chapters) - chapterDragStart;
            if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                Entry toDrag = draggedChapter;
                draggedChapter = null;
                DragDrop.DoDragDrop(chapters, new DataObject(typeof(Entry), toDrag), DragDropEffects.Move);
            }
        };
        chapters.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(typeof(Entry)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        chapters.Drop += (_, e) =>
        {
            if (currentBook == null || !e.Data.GetDataPresent(typeof(Entry))) return;
            if (e.Data.GetData(typeof(Entry)) is not Entry source || source.Kind != "章节") return;
            Entry? target = FindAncestorDataContext<Entry>(e.OriginalSource as DependencyObject);
            if (target == null || target.Kind != "章节" || ReferenceEquals(source, target)) return;

            VolumeOutlineModel.ReorderChapter(currentBook, source, target, insertAfter: true);
            dirty = true;
            Save();
            RebuildChapterView(source);
            e.Handled = true;
        };

        var chapterMenu = new ContextMenu();
        chapterMenu.Opened += (_, _) => RebuildChapterContextMenu(chapterMenu);
        chapters.ContextMenu = chapterMenu;

        var groupStyle = new GroupStyle
        {
            ContainerStyle = BuildVolumeGroupContainerStyle()
        };
        chapters.GroupStyle.Add(groupStyle);
    }

    private void RebuildChapterContextMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        if (currentBook == null || chapters.SelectedItem is not Entry chapter || chapter.Kind != "章节") return;

        var moveSub = new MenuItem { Header = T("Vol.MoveChapterTo") };
        if (currentBook.Volumes != null)
        {
            foreach (BookVolume vol in currentBook.Volumes)
            {
                Guid capturedId = vol.Id;
                var item = new MenuItem { Header = vol.Title, IsChecked = chapter.VolumeId == capturedId };
                item.Click += (_, _) => AssignChapterToVolumeForCurrentBook(chapter, capturedId);
                moveSub.Items.Add(item);
            }
        }
        var ungrouped = new MenuItem { Header = T("Vol.Ungrouped"), IsChecked = chapter.VolumeId == null };
        ungrouped.Click += (_, _) => AssignChapterToVolumeForCurrentBook(chapter, null);
        moveSub.Items.Add(ungrouped);
        menu.Items.Add(moveSub);
        var snapItem = new MenuItem { Header = T("Snap.ContextMenu") };
        snapItem.Click += (_, _) => OpenChapterSnapshotWindow(chapter);
        menu.Items.Add(new Separator());
        menu.Items.Add(snapItem);
    }

    private Style BuildVolumeGroupContainerStyle()
    {
        var style = new Style(typeof(GroupItem));
        var template = new ControlTemplate(typeof(GroupItem));
        var expanderFactory = new FrameworkElementFactory(typeof(Expander));
        expanderFactory.SetValue(Expander.IsExpandedProperty, true);
        expanderFactory.SetValue(Control.PaddingProperty, new Thickness(0, 2, 0, 2));
        expanderFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 2));
        expanderFactory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is not Expander exp || exp.DataContext is not CollectionViewGroup grp || currentBook == null) return;
            string key = grp.Name as string ?? "__ungrouped__";
            if (Guid.TryParseExact(key, "N", out Guid volId))
            {
                BookVolume? vol = VolumeOutlineModel.FindVolume(currentBook, volId);
                if (vol != null)
                {
                    VolumeStats stats = VolumeOutlineModel.GetVolumeStats(currentBook, vol.Id);
                    exp.Header = $"{vol.Title}  ({T("Vol.StatsFormat", stats.ChapterCount, stats.WordCount)})";
                    exp.IsExpanded = !vol.Collapsed;
                    exp.Expanded += (_, _) => { vol.Collapsed = false; dirty = true; debounce.Stop(); debounce.Start(); };
                    exp.Collapsed += (_, _) => { vol.Collapsed = true; dirty = true; debounce.Stop(); debounce.Start(); };

                    var volMenu = new ContextMenu();
                    var addCh = new MenuItem { Header = T("Vol.AddChapterHere") };
                    addCh.Click += (_, _) => AddChapterInVolume(vol.Id);
                    var ren = new MenuItem { Header = T("Vol.Rename") };
                    ren.Click += (_, _) => PromptRenameVolume(vol.Id);
                    var up = new MenuItem { Header = T("Vol.MoveUp") };
                    up.Click += (_, _) => { if (VolumeOutlineModel.MoveVolume(currentBook, vol.Id, -1)) { dirty = true; Save(); RebuildChapterView(); } };
                    var down = new MenuItem { Header = T("Vol.MoveDown") };
                    down.Click += (_, _) => { if (VolumeOutlineModel.MoveVolume(currentBook, vol.Id, 1)) { dirty = true; Save(); RebuildChapterView(); } };
                    var del = new MenuItem { Header = T("Vol.Delete") };
                    del.Click += (_, _) => ConfirmDeleteVolume(vol.Id);
                    volMenu.Items.Add(addCh);
                    volMenu.Items.Add(ren);
                    volMenu.Items.Add(up);
                    volMenu.Items.Add(down);
                    volMenu.Items.Add(new Separator());
                    volMenu.Items.Add(del);
                    exp.ContextMenu = volMenu;
                    return;
                }
            }

            VolumeStats ugStats = VolumeOutlineModel.GetVolumeStats(currentBook, null);
            exp.Header = $"{T("Vol.Ungrouped")}  ({T("Vol.StatsFormat", ugStats.ChapterCount, ugStats.WordCount)})";
        }));
        expanderFactory.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        template.VisualTree = expanderFactory;
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static T? FindAncestorDataContext<T>(DependencyObject? start) where T : class
    {
        DependencyObject? cur = start;
        while (cur != null)
        {
            if (cur is FrameworkElement fe && fe.DataContext is T match)
                return match;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return null;
    }

    // ── Task 26: Find & Replace, Chapter Snapshots & Diff, Writing Stats & Focus Timer ──

    internal FindReplaceWindow? OpenFindReplaceWindow(bool focusReplace = false)
    {
        if (currentBook == null) { Notify(T("Find.NoBook")); return null; }
        if (findReplaceWindow != null)
        {
            findReplaceWindow.Activate();
            if (focusReplace) findReplaceWindow.FocusReplace();
            else findReplaceWindow.FocusQuery(editor.SelectedText.Length is > 0 and < 120 ? editor.SelectedText : null);
            return findReplaceWindow;
        }

        var win = new FindReplaceWindow(
            currentBook,
            () => currentEntry is { Kind: "章节" } ch ? ch : null,
            NavigateToFindMatch,
            OnFindTextReplaced,
            () => Save())
        {
            Owner = this
        };
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(findReplaceWindow, win))
                findReplaceWindow = null;
        };
        findReplaceWindow = win;
        win.Show();
        if (focusReplace) win.FocusReplace();
        else win.FocusQuery(editor.SelectedText.Length is > 0 and < 120 ? editor.SelectedText : null);
        return win;
    }

    private void NavigateToFindMatch(Entry entry, int startOffset, int length)
    {
        if (currentBook == null || !currentBook.Entries.Contains(entry)) return;
        if (!ReferenceEquals(currentEntry, entry))
        {
            if (!Save()) return;
            ShowEntry(entry, restoreViewState: false);
        }
        if (startOffset >= 0 && startOffset <= editor.Text.Length)
        {
            int safeLen = Math.Clamp(length, 0, editor.Text.Length - startOffset);
            editor.Focus();
            editor.Select(startOffset, safeLen);
            int line = editor.GetLineIndexFromCharacterIndex(startOffset);
            if (line >= 0) editor.ScrollToLine(line);
        }
    }

    private void OnFindTextReplaced(IReadOnlyCollection<Guid> entryIds)
    {
        if (currentEntry != null && entryIds.Contains(currentEntry.Id))
        {
            loading = true;
            editor.Text = currentEntry.Text;
            loading = false;
            ResetTrackedChapterWords();
            UpdateCount();
        }
        dirty = true;
        UpdateBookTotalWords();
        UpdateFooterStats();
        writingStatsWindow?.RefreshView();
    }

    internal ChapterSnapshotWindow? OpenChapterSnapshotWindow(Entry? chapterOverride = null)
    {
        if (currentBook == null) { Notify(T("Find.NoBook")); return null; }
        Entry? target = chapterOverride ?? (currentEntry is { Kind: "章节" } ch ? ch : null);
        if (target == null || target.Kind != "章节") { Notify(T("Snap.SelectChapterFirst")); return null; }

        if (snapshotWindow != null)
        {
            snapshotWindow.Close();
            snapshotWindow = null;
        }

        var win = new ChapterSnapshotWindow(
            currentBook,
            target,
            store.SnapshotsRoot,
            OnSnapshotRestored)
        {
            Owner = this
        };
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(snapshotWindow, win))
                snapshotWindow = null;
        };
        snapshotWindow = win;
        win.Show();
        return win;
    }

    private void OnSnapshotRestored(Entry restoredChapter)
    {
        if (ReferenceEquals(currentEntry, restoredChapter))
        {
            loading = true;
            title.Text = restoredChapter.Title;
            editor.Text = restoredChapter.Text;
            loading = false;
            ResetTrackedChapterWords();
            UpdateCount();
        }
        dirty = true;
        Save();
        UpdateBookTotalWords();
        UpdateFooterStats();
        writingStatsWindow?.RefreshView();
    }

    internal WritingStatsWindow OpenWritingStatsWindow()
    {
        if (writingStatsWindow != null)
        {
            writingStatsWindow.Activate();
            writingStatsWindow.LoadGoalInputs();
            writingStatsWindow.RefreshView();
            return writingStatsWindow;
        }

        var win = new WritingStatsWindow(
            writingStats,
            focusTimerState,
            () => currentBook,
            SaveWritingStatsNow,
            OnFocusTimerStateChanged)
        {
            Owner = this
        };
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(writingStatsWindow, win))
                writingStatsWindow = null;
        };
        writingStatsWindow = win;
        win.Show();
        return win;
    }

    private void CloseTask26Windows(bool closeStats)
    {
        if (findReplaceWindow != null)
        {
            findReplaceWindow.Close();
            findReplaceWindow = null;
        }
        if (snapshotWindow != null)
        {
            snapshotWindow.Close();
            snapshotWindow = null;
        }
        if (closeStats && writingStatsWindow != null)
        {
            writingStatsWindow.Close();
            writingStatsWindow = null;
        }
        if (timelineWindow != null)
        {
            timelineWindow.Close();
            timelineWindow = null;
        }
    }

    internal TimelineWindow? OpenTimelineWindow(Guid? selectEventId = null, Guid? filterMarkerId = null)
    {
        if (currentBook == null) { Notify(T("W.SelectBookFirst")); return null; }
        if (timelineWindow != null)
        {
            timelineWindow.Activate();
            timelineWindow.RefreshReferenceCombos();
            if (filterMarkerId is { } mid) timelineWindow.FilterByMarker(mid);
            else timelineWindow.ReloadEvents(selectEventId);
            return timelineWindow;
        }

        var win = new TimelineWindow(
            currentBook,
            () => { dirty = true; return Save(); },
            (chapterId, excerpt, eventId) => JumpToSource(
                chapterId, excerpt, null, null,
                new JumpReturnTarget(currentBook.Id, JumpReturnKind.Timeline, eventId)),
            OpenMapAtMarker,
            id => OpenCharacterGraphAtEvent(id))
        {
            Owner = this
        };
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(timelineWindow, win))
                timelineWindow = null;
        };
        timelineWindow = win;
        if (filterMarkerId is { } fmid) win.FilterByMarker(fmid);
        else if (selectEventId is { } seid) win.SelectEventById(seid);
        win.Show();
        return win;
    }

    internal CharacterGraphWindow? OpenCharacterGraphAtEvent(Guid eventId)
    {
        if (currentBook == null) return null;
        var graphWin = new CharacterGraphWindow(currentBook, null, store.WorkspaceStatePath)
        {
            Owner = this,
            OpenCard = id => OpenCharacterEditor(id),
            SaveRequested = () => SaveMemoDraft()
        };
        graphWin.Show();
        graphWin.FocusTimelineEvent(eventId);
        return graphWin;
    }

    private void ResetTrackedChapterWords()
    {
        lastTrackedChapterWords = currentEntry is { Kind: "章节" } ch
            ? (ch.Text ?? "").Count(c => !char.IsWhiteSpace(c))
            : 0;
    }

    private void TrackChapterWordDelta(Guid bookId, string text)
    {
        int currentWords = (text ?? "").Count(c => !char.IsWhiteSpace(c));
        int delta = currentWords - lastTrackedChapterWords;
        lastTrackedChapterWords = currentWords;
        if (delta == 0) return;

        WritingStatsStore.RecordDelta(writingStats, bookId, delta, DateOnly.FromDateTime(DateTime.Now));
        if (delta > 0)
            focusTimerState.RecordWordsAdded(delta);

        ScheduleWritingStatsSave();
        UpdateFooterStats();
        writingStatsWindow?.RefreshView();
    }

    private void TryCreateAutoSnapshot(Book book, Entry? entry)
    {
        if (entry == null || entry.Kind != "章节") return;
        DateTimeOffset now = DateTimeOffset.Now;
        if (lastAutoSnapshotAt.TryGetValue(entry.Id, out DateTimeOffset last) &&
            (now - last).TotalMinutes < 5)
            return;

        try
        {
            ChapterSnapshot? snap = ChapterSnapshotStore.CreateSnapshot(
                store.SnapshotsRoot, book.Id, entry, "", isAuto: true);
            if (snap != null)
                lastAutoSnapshotAt[entry.Id] = now;
        }
        catch
        {
            // Non-fatal: auto-snapshot failure must never block manuscript saving.
        }
    }

    private void OnFocusTimerStateChanged()
    {
        if (focusTimerState.Status == FocusTimerStatus.Running)
            focusTimer.Start();
        else
            focusTimer.Stop();
        UpdateFooterStats();
    }

    private void OnFocusTimerTick()
    {
        bool completed = focusTimerState.Tick(1);
        if (focusTimerState.Status is FocusTimerStatus.Running or FocusTimerStatus.Completed)
        {
            WritingStatsStore.RecordFocusSeconds(writingStats, 1, DateOnly.FromDateTime(DateTime.Now));
            if (focusTimerState.ElapsedSeconds % 15 == 0 || completed)
                ScheduleWritingStatsSave();
        }
        if (completed)
        {
            focusTimer.Stop();
            SaveWritingStatsNow();
            status.Text = T("Stats.FocusCompleted", focusTimerState.SessionWordsAdded);
        }
        UpdateFooterStats();
        writingStatsWindow?.RefreshView();
    }

    private void UpdateFooterStats()
    {
        if (statsTodayText == null) return;
        int bookTotal = currentBook != null ? VolumeOutlineModel.GetBookWordCount(currentBook) : 0;
        WritingStatsSummary summary = WritingStatsStore.GetSummary(
            writingStats, currentBook?.Id, bookTotal, DateOnly.FromDateTime(DateTime.Now));
        statsTodayText.Text = T("Stats.FooterToday", summary.TodayAddedWords, summary.DailyGoalWords);
        statsTodayProgress.Value = summary.DailyProgress;
        focusTimerCapsuleText.Text = focusTimerState.Status is FocusTimerStatus.Running or FocusTimerStatus.Paused
            ? T("Stats.FooterFocusRunning", focusTimerState.FormatDisplay())
            : T("Stats.FooterFocusIdle");
    }

    private void ScheduleWritingStatsSave()
    {
        statsSaveDebounce.Stop();
        statsSaveDebounce.Start();
    }

    private void SaveWritingStatsNow()
    {
        statsSaveDebounce.Stop();
        try
        {
            WritingStatsStore.Save(store.WritingStatsPath, writingStats);
        }
        catch
        {
            // Non-fatal: stats persistence must never block manuscript saving or exit.
        }
    }

    private enum JumpReturnKind { Memo, Character, CharacterWindow, AiReview, AiComicScript, Timeline }
    private sealed record JumpReturnTarget(Guid BookId, JumpReturnKind Kind, Guid TargetId);
    private enum RightSection { Memo, Character, Ai }
}

