using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// Wiki-style lore browser: a searchable card tree on the left, a readable card page on the right,
/// an on-demand edit form, and a separate manage view for types and fields.
/// All edits live in a per-window draft until "Save library" writes the book.
/// </summary>
public sealed partial class KnowledgeBaseWindow : Window
{
    private static readonly Brush Ink = ColorBrush(0x20242B);
    private static readonly Brush Muted = ColorBrush(0x68727D);
    private static readonly Brush Accent = ColorBrush(0x315A42);
    private static readonly Brush AccentSoft = ColorBrush(0xE7EFE9);
    private static readonly Brush AccentText = ColorBrush(0x28553D);
    private static readonly Brush Paper = Brushes.White;
    private static readonly Brush Wash = ColorBrush(0xF6F7F9);
    private static readonly Brush NavWash = ColorBrush(0xFAFBFC);
    private static readonly Brush Line = ColorBrush(0xE5E7EB);
    private static readonly Brush Hover = ColorBrush(0xF0F2F4);
    private static readonly Brush Pressed = ColorBrush(0xE8EBEE);
    private static readonly Brush Danger = ColorBrush(0x9B2C2C);

    private readonly Book book;
    private readonly BookStore store;
    private readonly Action? saved;
    private readonly KnowledgeBase draft;
    private readonly LocalizedWindow localizer = new();

    private KbType? selectedType;
    private KbField? selectedField;
    private KbCard? selectedCard;
    private bool loading;
    private bool changed;
    private bool structureMode;
    private bool editing;
    private KnowledgeBase? templateBefore;
    private string? templateAfterJson;
    private MenuItem? templateUndoItem;

    private readonly List<Guid> backStack = new();
    private readonly List<Guid> forwardStack = new();
    private readonly HashSet<Guid> expandedTypes = new();
    private HashSet<Guid>? expandedBeforeSearch;
    private readonly Dictionary<Guid, double> scrollMemory = new();
    private bool navigatingHistory;

    private Grid contentHost = null!;
    private Grid manageHost = null!;
    private Grid bodyGrid = null!;
    private Border navPane = null!;
    private StackPanel treePanel = null!;
    private TextBox searchBox = null!;
    private TextBlock? searchPlaceholder;
    private Border searchFrame = null!;
    private Button searchClear = null!;
    private Button allButton = null!;
    private TextBlock searchSummary = null!;
    private Button editButton = null!;
    private Button moreButton = null!;
    private Button modeButton = null!;
    private Button newCardButton = null!;
    private TextBlock wikiTitle = null!;
    private TextBlock bookTitleText = null!;
    private TextBlock editIndicator = null!;
    private TextBlock navHint = null!;
    private TextBlock statusText = null!;
    private TextBlock summaryText = null!;
    private Button backButton = null!;
    private Button forwardButton = null!;
    private ScrollViewer? readingScroll;
    private Grid? readingLayout;
    private bool readingHasAside;
    private int readingColumns = 2;

    private Button saveButton = null!;
    private Button closeButton = null!;

    // Edit form controls (built on demand, never rebuilt by a language switch).
    private TextBox? cardTitle;
    private TextBox? cardNotes;
    private StackPanel? valuesPanel;
    private TextBlock? editIndicatorInline;
    private Button? deleteCard;

    // Manage view controls.
    private ListBox typeList = null!;
    private ListBox fieldList = null!;
    private ListBox cardList = null!;
    private ListBox optionList = null!;
    private ListBox sourceList = null!;
    private TextBox typeName = null!;
    private TextBox typeDescription = null!;
    private TextBox fieldName = null!;
    private TextBox fieldDescription = null!;
    private TextBox fieldUnit = null!;
    private TextBox fieldMin = null!;
    private TextBox fieldMax = null!;
    private TextBox fieldDecimals = null!;
    private TextBox optionName = null!;
    private ComboBox fieldKind = null!;
    private ComboBox targetType = null!;
    private ComboBox sourceCombo = null!;
    private CheckBox fieldRequired = null!;
    private CheckBox fieldMultiple = null!;
    private StackPanel numberPanel = null!;
    private StackPanel choicePanel = null!;
    private StackPanel referencePanel = null!;
    private TextBlock numberUnitText = null!;
    private TextBlock referenceHint = null!;
    private TextBlock sourceHint = null!;
    private TextBlock cardHeading = null!;
    private TextBlock cardEmpty = null!;
    private FrameworkElement? cardForm;
    private Border? cardPane;
    private Border? cardListPane;
    private Border? fieldPane;
    private StackPanel? typeDetails;
    private Expander? sources;
    private ColumnDefinition cardListColumn = new() { Width = new GridLength(0) };
    private Button newType = null!;
    private Button deleteType = null!;
    private Button typeUp = null!;
    private Button typeDown = null!;
    private Button newField = null!;
    private Button deleteField = null!;
    private Button fieldUp = null!;
    private Button fieldDown = null!;
    private Button newCard = null!;
    private Button addOption = null!;
    private Button renameOption = null!;
    private Button deleteOption = null!;
    private Button addSource = null!;
    private Button removeSource = null!;
    private TextBlock manageHeading = null!;
    private TextBlock manageIntro = null!;

    private readonly List<KindChoice> kindChoices = new();

    internal KnowledgeBaseWindow(Book book, BookStore store, Action? saved = null)
    {
        this.book = book;
        this.store = store;
        this.saved = saved;
        draft = book.Knowledge?.Clone() ?? new KnowledgeBase();

        Title = T("K.Title", book.Title);
        Width = 1180;
        Height = 760;
        MinWidth = 900;
        MinHeight = 600;
        Background = Paper;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BuildChrome();

        closeButton = new Button { Visibility = Visibility.Collapsed };
        closeButton.Click += (_, _) => Close();

        PreviewKeyDown += OnPreviewKeyDown;
        Localization.Changed += OnLanguageChanged;
        Closing += OnClosing;
        Closed += (_, _) => CancelGraphLayout();

        ShowOverview();
        UpdateStatus(draft.Types.Count == 0 ? T("K.StatusEmpty") : T("K.StatusBrowse"));
        UpdateSummary();
        UpdateSaveState();
        localizer.Capture(this);
    }

    /// <summary>Called by the main window when the user asks to open a source chapter.</summary>
    internal Func<Guid, bool>? OpenEntryRequested { get; set; }

    internal KnowledgeBase Draft => draft;
    internal KbType? SelectedType => selectedType;
    internal KbField? SelectedField => selectedField;
    internal KbCard? SelectedCard => selectedCard;
    internal bool HasUnsavedChanges => changed;
    internal bool IsEditing => editing;
    internal bool InStructureMode => structureMode;
    internal Func<bool>? ConfirmDiscard { get; set; }

    private static string T(string key, params object?[] args) => Localization.T(key, args);

    // ---------------------------------------------------------------- chrome

    private void BuildChrome()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });

        root.Children.Add(BuildHeader());

        bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        navPane = BuildNav();
        bodyGrid.Children.Add(navPane);

        contentHost = new Grid { Background = Wash, ClipToBounds = true };
        Grid.SetColumn(contentHost, 1);
        contentHost.SizeChanged += ContentHostSizeChanged;
        bodyGrid.Children.Add(contentHost);

        manageHost = BuildManageView();
        Grid.SetColumn(manageHost, 0);
        Grid.SetColumnSpan(manageHost, 2);
        manageHost.Visibility = Visibility.Collapsed;
        bodyGrid.Children.Add(manageHost);

        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);

        var footer = new Border
        {
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 0, 16, 0)
        };
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        summaryText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        footerGrid.Children.Add(statusText);
        Grid.SetColumn(summaryText, 1);
        footerGrid.Children.Add(summaryText);
        footer.Child = footerGrid;
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
        ApplyChrome();
    }

    private UIElement BuildHeader()
    {
        var header = new Border
        {
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 0, 14, 0)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var mark = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(6),
            Background = Accent,
            Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock
            {
                Text = "书",
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 300 };
        wikiTitle = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        bookTitleText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Muted,
            Margin = new Thickness(0, 1, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titles.Children.Add(wikiTitle);
        titles.Children.Add(bookTitleText);
        brand.Children.Add(mark);
        brand.Children.Add(titles);
        grid.Children.Add(brand);

        var nav = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 0, 0, 0)
        };
        backButton = IconButton("←", () => GoBack(), out _);
        forwardButton = IconButton("→", () => GoForward(), out _);
        nav.Children.Add(backButton);
        nav.Children.Add(forwardButton);
        viewSwitch = BuildViewSwitcher();
        nav.Children.Add(viewSwitch);
        Grid.SetColumn(nav, 1);
        grid.Children.Add(nav);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        editIndicator = new TextBlock
        {
            FontSize = 11.5,
            Foreground = AccentText,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            Visibility = Visibility.Collapsed
        };
        saveButton = MakeButton(T("K.Save"), SaveKnowledge, PrimaryButtonStyle());
        saveButton.Padding = new Thickness(12, 7, 12, 7);
        saveButton.Margin = new Thickness(0, 0, 8, 0);
        saveButton.Visibility = Visibility.Collapsed;
        editButton = MakeButton(T("K.EditCard"), ToggleEditing, OutlineButtonStyle());
        editButton.Padding = new Thickness(12, 7, 12, 7);
        editButton.Margin = new Thickness(0, 0, 8, 0);
        moreButton = MakeButton(T("K.More"), ShowMoreMenu, OutlineButtonStyle());
        moreButton.Padding = new Thickness(10, 6, 10, 6);
        var menu = new ContextMenu();
        var manageItem = new MenuItem { Header = T("K.ModeStructure") };
        manageItem.Click += (_, _) => SetStructureMode(true);
        var templateItem = new MenuItem { Header = T("K.TemplateMenu") };
        templateItem.Click += (_, _) => OpenTemplatePicker();
        templateUndoItem = new MenuItem { Header = T("K.TemplateUndo"), IsEnabled = false };
        templateUndoItem.Click += (_, _) => UndoTemplateInstall();
        var closeItem = new MenuItem { Header = T("K.CloseLibrary") };
        closeItem.Click += (_, _) => Close();
        menu.Items.Add(manageItem);
        menu.Items.Add(templateItem);
        menu.Items.Add(templateUndoItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(closeItem);
        moreButton.ContextMenu = menu;
        actions.Children.Add(editIndicator);
        actions.Children.Add(saveButton);
        actions.Children.Add(editButton);
        actions.Children.Add(moreButton);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        header.Child = grid;
        return header;
    }

    private void ShowMoreMenu()
    {
        if (moreButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = moreButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private Border BuildNav()
    {
        var outer = new Border
        {
            Background = NavWash,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 1, 0)
        };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var searchWrap = new StackPanel { Margin = new Thickness(12, 14, 12, 8) };
        searchBox = new TextBox
        {
            Height = 32,
            Padding = new Thickness(8, 4, 26, 4),
            FontSize = 13,
            Background = Paper,
            BorderThickness = new Thickness(1),
            BorderBrush = Line,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(searchBox, T("K.SearchAutomation"));
        searchBox.TextChanged += (_, _) => OnSearchChanged();
        searchClear = FlatIconButton("×", () =>
        {
            searchBox.Text = string.Empty;
            searchBox.Focus();
        });
        searchClear.Width = 22;
        searchClear.Height = 22;
        searchClear.HorizontalAlignment = HorizontalAlignment.Right;
        searchClear.VerticalAlignment = VerticalAlignment.Center;
        searchClear.Margin = new Thickness(0, 0, 4, 0);
        AutomationProperties.SetName(searchClear, T("K.ClearSearchAutomation"));
        searchClear.ToolTip = T("K.ClearSearch");
        searchClear.Visibility = Visibility.Collapsed;

        searchPlaceholder = new TextBlock
        {
            Text = T("K.SearchPlaceholder"),
            FontSize = 12.5,
            Foreground = Muted,
            Margin = new Thickness(10, 0, 26, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            IsHitTestVisible = false
        };
        searchFrame = new Border
        {
            Background = Paper,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Child = new Grid { Children = { searchPlaceholder, searchBox, searchClear } }
        };
        // The TextBox draws its own border inside the frame; keep only the frame visible.
        searchBox.BorderThickness = new Thickness(0);
        searchBox.Background = Brushes.Transparent;
        searchWrap.Children.Add(searchFrame);
        searchSummary = new TextBlock
        {
            FontSize = 11,
            Foreground = Muted,
            Margin = new Thickness(2, 5, 0, 0),
            Visibility = Visibility.Collapsed
        };
        searchWrap.Children.Add(searchSummary);
        grid.Children.Add(searchWrap);

        allButton = MakeButton(T("K.AllCards"), ShowOverview, FlatButtonStyle());
        allButton.Margin = new Thickness(8, 0, 8, 4);
        allButton.Padding = new Thickness(9, 6, 9, 6);
        Grid.SetRow(allButton, 1);
        grid.Children.Add(allButton);

        treePanel = new StackPanel { Margin = new Thickness(8, 2, 8, 8) };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = treePanel,
            Padding = new Thickness(0, 0, 2, 0)
        };
        Grid.SetRow(scroll, 2);
        grid.Children.Add(scroll);

        var bottom = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
        newCardButton = MakeButton(T("K.OverviewNew"), StartNewCardFromBrowse, OutlineButtonStyle());
        newCardButton.Margin = new Thickness(0, 0, 0, 6);
        newCardButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        newCardButton.Padding = new Thickness(8, 7, 8, 7);
        modeButton = MakeButton(T("K.ModeStructure"), () => SetStructureMode(!structureMode), FlatButtonStyle());
        modeButton.Foreground = Muted;
        modeButton.FontSize = 12.5;
        modeButton.Padding = new Thickness(6, 4, 6, 4);
        navHint = new TextBlock
        {
            FontSize = 11,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 6, 2, 0),
            LineHeight = 16
        };
        bottom.Children.Add(newCardButton);
        bottom.Children.Add(modeButton);
        bottom.Children.Add(navHint);
        Grid.SetRow(bottom, 3);
        grid.Children.Add(bottom);

        outer.Child = grid;
        return outer;
    }

    private void ApplyChrome()
    {
        Title = T("K.Title", book.Title);
        if (wikiTitle != null) wikiTitle.Text = T("K.WikiTitle");
        if (bookTitleText != null)
        {
            bookTitleText.Text = book.Title;
            bookTitleText.ToolTip = book.Title;
        }
        if (saveButton != null)
        {
            saveButton.Content = changed ? T("K.SaveAllDirty") : T("K.Save");
            saveButton.IsEnabled = changed;
            saveButton.Visibility = editing || changed ? Visibility.Visible : Visibility.Collapsed;
            saveButton.ToolTip = T("K.SaveHelp");
        }
        if (editButton != null)
        {
            editButton.Content = editing ? T("K.DoneEditing") : T("K.EditCard");
            editButton.Style = editing ? OutlineButtonStyle() : PrimaryButtonStyle();
            editButton.ToolTip = editing ? T("K.DoneEditingTip") : T("K.EditCardTip");
            AutomationProperties.SetName(editButton, editButton.Content as string ?? string.Empty);
            editButton.Visibility = structureMode || graphMode ? Visibility.Collapsed : Visibility.Visible;
        }
        if (editIndicator != null)
        {
            editIndicator.Text = changed ? T("K.EditIndicator") : T("K.EditIndicatorClean");
            editIndicator.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        }
        if (backButton != null)
        {
            backButton.ToolTip = T("K.BackTip");
            AutomationProperties.SetName(backButton, T("K.BackAutomation"));
            backButton.IsEnabled = backStack.Count > 0;
        }
        if (forwardButton != null)
        {
            forwardButton.ToolTip = T("K.ForwardTip");
            AutomationProperties.SetName(forwardButton, T("K.ForwardAutomation"));
            forwardButton.IsEnabled = forwardStack.Count > 0;
        }
        if (moreButton != null)
        {
            moreButton.Content = T("K.More");
            moreButton.ToolTip = T("K.MoreTip");
        }
        if (modeButton != null) modeButton.Content = structureMode ? T("K.ModeBrowse") : T("K.ModeStructure");
        if (navHint != null) navHint.Text = T("K.NavHint");
        if (searchBox != null) AutomationProperties.SetName(searchBox, T("K.SearchAutomation"));
        if (searchClear != null)
        {
            searchClear.ToolTip = T("K.ClearSearch");
            AutomationProperties.SetName(searchClear, T("K.ClearSearchAutomation"));
        }
        if (newCardButton != null) newCardButton.Content = T("K.OverviewNew");
        if (NavMenuItems() is { } items)
        {
            items[0].Header = T("K.ModeStructure");
            items[1].Header = T("K.TemplateMenu");
            items[2].Header = T("K.TemplateUndo");
            items[2].IsEnabled = templateBefore != null;
            items[3].Header = T("K.CloseLibrary");
        }
        UpdateEditChrome();
        UpdateViewSwitcher();
    }

    private MenuItem[]? NavMenuItems()
    {
        if (moreButton?.ContextMenu is not { } menu) return null;
        var items = menu.Items.OfType<MenuItem>().ToArray();
        return items.Length >= 4 ? items : null;
    }

    private void UpdateEditChrome()
    {
        if (editIndicatorInline != null)
            editIndicatorInline.Text = changed ? T("K.EditIndicator") : T("K.EditIndicatorClean");
        if (saveButton != null)
            saveButton.Content = changed ? T("K.SaveAllDirty") : T("K.Save");
    }

    // ---------------------------------------------------------------- navigation state

    private bool SearchActive => !string.IsNullOrWhiteSpace(searchBox?.Text);
    private List<KbCard> SearchHits() =>
        draft.Cards.Where(MatchesSearch).ToList();

    private bool MatchesSearch(KbCard card)
    {
        string query = searchBox.Text.Trim();
        if (query.Length == 0) return true;
        if (Contains(card.Title, query) || Contains(card.Notes, query)) return true;
        KbType? type = draft.FindType(card.TypeId);
        if (type == null) return false;
        foreach (KbValue value in card.Values)
        {
            KbField? field = type.Fields.FirstOrDefault(f => f.Id == value.FieldId);
            if (field is not { Kind: KbFieldKind.SingleLine or KbFieldKind.Multiline }) continue;
            if (Contains(value.Text, query)) return true;
        }
        return false;
    }

    private static bool Contains(string? text, string query) =>
        !string.IsNullOrEmpty(text) && text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    private void OnSearchChanged()
    {
        if (searchPlaceholder != null)
            searchPlaceholder.Visibility = string.IsNullOrEmpty(searchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        if (loading) return;
        if (SearchActive)
        {
            expandedBeforeSearch ??= new HashSet<Guid>(expandedTypes);
        }
        else if (expandedBeforeSearch is { } previously)
        {
            expandedTypes.Clear();
            expandedTypes.UnionWith(previously);
            expandedBeforeSearch = null;
        }
        if (searchClear != null) searchClear.Visibility = SearchActive ? Visibility.Visible : Visibility.Collapsed;
        RefreshTree();
    }

    private void RefreshTree()
    {
        if (treePanel == null) return;
        treePanel.Children.Clear();
        bool search = SearchActive;
        List<KbCard> hits = search ? SearchHits() : new List<KbCard>();

        if (searchSummary != null)
        {
            searchSummary.Visibility = search ? Visibility.Visible : Visibility.Collapsed;
            searchSummary.Text = string.Format(CultureInfo.CurrentCulture, T("K.SearchSummary"), hits.Count);
        }

        allButton.Background = !search && selectedType == null && selectedCard == null ? AccentSoft : Brushes.Transparent;
        allButton.Foreground = !search && selectedType == null && selectedCard == null ? AccentText : Ink;
        allButton.Content = BuildAllLabel(search ? draft.Cards.Count : draft.Cards.Count);

        if (search && hits.Count == 0)
        {
            treePanel.Children.Add(new TextBlock
            {
                Text = T("K.SearchEmpty"),
                FontSize = 12.5,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10, 12, 8, 0)
            });
            return;
        }

        foreach (KbType type in draft.Types)
        {
            List<KbCard> typeHits = search ? hits.Where(card => card.TypeId == type.Id).ToList() : draft.CardsOf(type.Id).ToList();
            if (search && typeHits.Count == 0) continue;
            bool expanded = search || expandedTypes.Contains(type.Id);
            treePanel.Children.Add(BuildTypeRow(type, expanded, typeHits.Count));
            if (!expanded) continue;
            foreach (KbCard card in typeHits)
                treePanel.Children.Add(BuildCardRow(card, type, search));
        }
    }

    private UIElement BuildAllLabel(int count)
    {
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.Children.Add(new TextBlock
        {
            Text = T("K.AllCards"),
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var badge = new TextBlock
        {
            Text = count.ToString(CultureInfo.CurrentCulture),
            FontSize = 11,
            Foreground = Muted,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(badge, 1);
        panel.Children.Add(badge);
        return panel;
    }

    private UIElement BuildTypeRow(KbType type, bool expanded, int count)
    {
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.Children.Add(new TextBlock
        {
            Text = expanded ? "▾" : "▸",
            FontSize = 10,
            Foreground = Muted,
            Margin = new Thickness(0, 1, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        var name = new TextBlock
        {
            Text = type.Name,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = selectedType?.Id == type.Id && selectedCard == null ? AccentText : Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(name, 1);
        panel.Children.Add(name);
        var number = new TextBlock
        {
            Text = count.ToString(CultureInfo.CurrentCulture),
            FontSize = 11,
            Foreground = Muted,
            Margin = new Thickness(6, 0, 2, 0)
        };
        Grid.SetColumn(number, 2);
        panel.Children.Add(number);

        var button = MakeButton(string.Empty, () => ToggleType(type), FlatButtonStyle());
        button.Content = panel;
        button.Padding = new Thickness(6, 5, 4, 5);
        button.Margin = new Thickness(0, 1, 0, 0);
        button.Background = selectedType?.Id == type.Id && selectedCard == null ? AccentSoft : Brushes.Transparent;
        AutomationProperties.SetName(button, expanded ? T("K.CollapseType", type.Name) : T("K.ExpandType", type.Name));
        button.ToolTip = type.Description.Length > 0 ? type.Description : type.Name;
        return button;
    }

    private UIElement BuildCardRow(KbCard card, KbType type, bool showType)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = card.Title,
            FontSize = 13,
            Foreground = selectedCard?.Id == card.Id ? AccentText : Ink,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        });
        if (showType)
            panel.Children.Add(new TextBlock
            {
                Text = string.Format(CultureInfo.CurrentCulture, T("K.SearchType"), type.Name),
                FontSize = 10.5,
                Foreground = Muted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            });
        var button = MakeButton(string.Empty, () => NavigateToCard(card), FlatButtonStyle());
        button.Content = panel;
        button.Padding = new Thickness(10, 5, 4, 5);
        button.Margin = new Thickness(14, 0, 0, 0);
        button.Background = selectedCard?.Id == card.Id ? AccentSoft : Brushes.Transparent;
        button.ToolTip = card.Title;
        AutomationProperties.SetName(button, card.Title);
        return button;
    }

    private void ToggleType(KbType type)
    {
        if (expandedTypes.Contains(type.Id)) expandedTypes.Remove(type.Id);
        else expandedTypes.Add(type.Id);
        if (selectedType == null || selectedType.Id != type.Id || selectedCard != null)
        {
            selectedType = type;
            selectedCard = null;
            editing = false;
            structureMode = false;
            RenderCurrentView();
            UpdateStatus(string.Format(CultureInfo.CurrentCulture, T("K.StatusTypeDirectory"), type.Name));
        }
        else
        {
            // Keep the open directory; only the tree branch changed.
            if (selectedCard == null && !editing) RenderCurrentView();
        }
        RefreshTree();
        ApplyChrome();
    }

    private void ShowOverview()
    {
        selectedCard = null;
        selectedType = null;
        selectedField = null;
        editing = false;
        structureMode = false;
        ShowBrowseChrome();
        RenderCurrentView();
        RefreshTree();
        ApplyChrome();
    }

    private void ShowDirectory(KbType type)
    {
        if (editing) CollectEditForm();
        CaptureScroll();
        selectedType = type;
        selectedCard = null;
        editing = false;
        structureMode = false;
        expandedTypes.Add(type.Id);
        ShowBrowseChrome();
        RenderCurrentView();
        RefreshTree();
        ApplyChrome();
        UpdateStatus(string.Format(CultureInfo.CurrentCulture, T("K.StatusTypeDirectory"), type.Name));
    }

    private void ShowBrowseChrome()
    {
        if (bodyGrid == null) return;
        navPane.Visibility = Visibility.Visible;
        contentHost.Visibility = Visibility.Visible;
        manageHost.Visibility = Visibility.Collapsed;
    }

    private void ShowManageChrome()
    {
        navPane.Visibility = Visibility.Collapsed;
        contentHost.Visibility = Visibility.Collapsed;
        manageHost.Visibility = Visibility.Visible;
    }

    private void RenderCurrentView()
    {
        if (contentHost == null) return;
        graphMode = false;
        contentHost.Children.Clear();
        readingScroll = null;
        readingLayout = null;
        if (selectedCard != null && draft.FindCard(selectedCard.Id) is { } card && draft.FindType(card.TypeId) is { } type)
        {
            selectedCard = card;
            selectedType = type;
            contentHost.Children.Add(BuildReading(card, type));
        }
        else if (selectedType != null && draft.FindType(selectedType.Id) is { } directoryType)
        {
            selectedType = directoryType;
            contentHost.Children.Add(BuildDirectory(directoryType));
        }
        else
        {
            contentHost.Children.Add(BuildOverview());
        }
        ApplyChrome();
    }

    // ---------------------------------------------------------------- reading page

    private UIElement BuildReading(KbCard card, KbType type)
    {
        double width = contentHost.ActualWidth > 0 ? contentHost.ActualWidth : 940;
        readingColumns = width >= 720 ? 2 : 1;
        readingHasAside = width >= 900;

        var layout = new Grid();
        readingLayout = layout;
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = readingHasAside ? new GridLength(242) : new GridLength(0)
        });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(40, 22, 40, 40),
            Focusable = true
        };
        readingScroll = scroll;
        scroll.ScrollChanged += (_, _) => CaptureScroll();
        var article = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        scroll.Content = article;
        layout.Children.Add(scroll);

        // Breadcrumb
        var crumb = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var typeCrumb = MakeButton(type.Name, () => ShowDirectory(type), FlatButtonStyle());
        typeCrumb.Padding = new Thickness(0);
        typeCrumb.Foreground = AccentText;
        typeCrumb.FontSize = 12.5;
        crumb.Children.Add(typeCrumb);
        crumb.Children.Add(new TextBlock
        {
            Text = " / ",
            FontSize = 12.5,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center
        });
        crumb.Children.Add(new TextBlock
        {
            Text = card.Title,
            FontSize = 12.5,
            Foreground = Muted,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        article.Children.Add(crumb);

        article.Children.Add(new TextBlock
        {
            Text = card.Title,
            FontSize = 27,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 8)
        });

        var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        meta.Children.Add(new Border
        {
            Background = AccentSoft,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2),
            Child = new TextBlock { Text = type.Name, FontSize = 11.5, Foreground = AccentText }
        });
        if (changed)
            meta.Children.Add(new TextBlock
            {
                Text = T("K.EditIndicator"),
                FontSize = 11,
                Foreground = Muted,
                Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        var relationButton = MakeButton(T("K.ViewRelations"), () => ShowGraph(true), FlatButtonStyle());
        relationButton.FontSize = 11.5;
        relationButton.Foreground = AccentText;
        relationButton.Padding = new Thickness(6, 2, 6, 2);
        relationButton.Margin = new Thickness(10, 0, 0, 0);
        relationButton.ToolTip = T("K.ViewRelationsTip");
        AutomationProperties.SetName(relationButton, T("K.ViewRelations"));
        meta.Children.Add(relationButton);
        article.Children.Add(meta);

        if (!string.IsNullOrWhiteSpace(card.Notes))
        {
            var notesBlock = new TextBlock
            {
                Text = card.Notes,
                FontSize = 15,
                LineHeight = 24,
                Foreground = Ink,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            };
            AttachCopy(notesBlock, card.Notes);
            article.Children.Add(notesBlock);
        }
        else
        {
            article.Children.Add(new TextBlock
            {
                Text = T("K.NoNotes"),
                FontSize = 13,
                Foreground = Muted,
                Margin = new Thickness(0, 12, 0, 0)
            });
        }

        article.Children.Add(BuildProperties(card, type));
        article.Children.Add(new TextBlock
        {
            Text = T("K.ReadingOnly"),
            FontSize = 11.5,
            Foreground = Muted,
            Margin = new Thickness(0, 24, 0, 0)
        });

        if (readingHasAside)
        {
            var aside = BuildAside(card, type);
            Grid.SetColumn(aside, 1);
            layout.Children.Add(aside);
        }
        else
        {
            article.Children.Add(new Border
            {
                BorderBrush = Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = new Thickness(0, 28, 0, 0),
                Padding = new Thickness(0, 8, 0, 0),
                Child = BuildAside(card, type, inFlow: true)
            });
        }

        double target = scrollMemory.TryGetValue(card.Id, out double saved) ? saved : 0;
        if (target > 0)
            Dispatcher.BeginInvoke(new Action(() => scroll.ScrollToVerticalOffset(target)), System.Windows.Threading.DispatcherPriority.Loaded);
        return layout;
    }

    private UIElement BuildProperties(KbCard card, KbType type)
    {
        var section = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
        section.Children.Add(new Border
        {
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 14, 0, 0),
            Child = new TextBlock
            {
                Text = T("K.Properties"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Ink
            }
        });

        if (type.Fields.Count == 0)
        {
            section.Children.Add(new TextBlock
            {
                Text = T("K.NoProperties"),
                FontSize = 12.5,
                Foreground = Muted,
                Margin = new Thickness(0, 8, 0, 0)
            });
            return section;
        }

        var filled = new List<KbField>();
        var unfilled = new List<KbField>();
        foreach (KbField field in type.Fields)
        {
            if (HasValue(card, field)) filled.Add(field);
            else unfilled.Add(field);
        }

        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        int columns = readingColumns;
        for (int i = 0; i < columns; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < filled.Count; i++)
        {
            int row = i / columns;
            int column = i % columns;
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = BuildPropertyCell(card, type, filled[i]);
            cell.Margin = new Thickness(0, 0, column == 0 && columns == 2 ? 24 : 0, 0);
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
        section.Children.Add(grid);

        List<KbField> missingRequired = unfilled.Where(field => field.Required).ToList();
        if (missingRequired.Count > 0)
        {
            section.Children.Add(new Border
            {
                Background = ColorBrush(0xFDF3E7),
                BorderBrush = ColorBrush(0xE9C08A),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 12, 0, 0),
                Child = new TextBlock
                {
                    Text = string.Format(CultureInfo.CurrentCulture, T("K.RequiredMissing"),
                        string.Join("、", missingRequired.Select(field => field.Name))),
                    FontSize = 12.5,
                    Foreground = ColorBrush(0x7A4A12),
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }

        if (unfilled.Count > 0)
        {
            var expander = new Expander
            {
                Margin = new Thickness(0, 12, 0, 0),
                IsExpanded = false,
                Header = string.Format(CultureInfo.CurrentCulture, T("K.UnfilledGroup"), unfilled.Count)
            };
            var panel = new StackPanel();
            foreach (KbField field in unfilled)
            {
                var line = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                line.Children.Add(new TextBlock
                {
                    Text = field.Required ? field.Name + " *" : field.Name,
                    FontSize = 12.5,
                    Foreground = field.Required ? Danger : Muted
                });
                line.Children.Add(new TextBlock
                {
                    Text = T("K.UnfilledValue"),
                    FontSize = 13,
                    Foreground = Muted
                });
                panel.Children.Add(line);
            }
            expander.Content = panel;
            section.Children.Add(expander);
        }

        return section;
    }

    private Border BuildPropertyCell(KbCard card, KbType type, KbField field)
    {
        var panel = new StackPanel();
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(new TextBlock
        {
            Text = field.Name,
            FontSize = 11.5,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap
        });
        if (field.Required)
            label.Children.Add(new TextBlock
            {
                Text = " *",
                FontSize = 11.5,
                Foreground = Danger
            });
        panel.Children.Add(label);
        panel.Children.Add(BuildValueView(card, field));
        return new Border
        {
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 7),
            Margin = new Thickness(0, 8, 0, 0),
            Child = panel
        };
    }

    private UIElement BuildValueView(KbCard card, KbField field)
    {
        KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        switch (field.Kind)
        {
            case KbFieldKind.Number:
                return ValueText(FormatNumber(value, field));
            case KbFieldKind.Boolean:
                return ValueText(value?.Flag == true ? T("K.Yes") : value?.Flag == false ? T("K.No") : T("K.UnfilledValue"));
            case KbFieldKind.Choice:
                string? option = field.Options.FirstOrDefault(item => item.Id == value?.OptionId)?.Label;
                return ValueText(option ?? T("K.UnfilledValue"));
            case KbFieldKind.Reference:
                return ReferenceView(card, field, value);
            default:
                return ValueText(string.IsNullOrWhiteSpace(value?.Text) ? T("K.UnfilledValue") : value.Text);
        }
    }

    private TextBlock ValueText(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 14.5,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 21,
            Margin = new Thickness(0, 2, 0, 0)
        };
        AttachCopy(block, text);
        return block;
    }

    private void AttachCopy(TextBlock block, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var copy = new MenuItem { Header = T("K.Copy") };
        copy.Click += (_, _) =>
        {
            // 剪贴板可能被远程桌面或安全策略禁用；只拦截这类环境错误并提示，其它异常继续上抛。
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException
                                           or System.Security.SecurityException
                                           or UnauthorizedAccessException)
            {
                UpdateStatus(T("K.CopyUnavailable", ex.Message));
            }
        };
        block.ContextMenu = new ContextMenu { Items = { copy } };
        block.ToolTip = T("K.CopyHint");
    }

    private string FormatNumber(KbValue? value, KbField field)
    {
        if (value == null) return T("K.UnfilledValue");
        if (value.Number is not { } number)
            return string.IsNullOrWhiteSpace(value.Text) ? T("K.UnfilledValue") : value.Text!;
        string text = number.ToString("0." + new string('#', Math.Max(0, field.Decimals ?? 0)), CultureInfo.CurrentCulture);
        if (canonical(field) is { Length: > 0 } unit) text += " " + unit;
        return text;

        static string canonical(KbField f) => f.Unit?.Trim() ?? string.Empty;
    }

    private UIElement ReferenceView(KbCard card, KbField field, KbValue? value)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        List<Guid> ids = value?.References?.ToList() ?? new List<Guid>();
        if (ids.Count == 0)
        {
            panel.Children.Add(ValueText(T("K.UnfilledValue")));
            return panel;
        }
        foreach (Guid id in ids)
        {
            KbCard? target = draft.FindCard(id);
            string label = target?.Title ?? T("K.UnknownTarget");
            var link = MakeButton(label, () =>
            {
                if (target != null) NavigateToCard(target);
            }, FlatButtonStyle());
            link.Padding = new Thickness(0, 1, 0, 1);
            link.Foreground = target != null ? AccentText : Muted;
            link.FontSize = 14.5;
            link.HorizontalContentAlignment = HorizontalAlignment.Left;
            link.Content = new TextBlock
            {
                Text = label,
                FontSize = 14.5,
                Foreground = target != null ? AccentText : Muted,
                TextDecorations = target != null ? TextDecorations.Underline : null,
                TextWrapping = TextWrapping.Wrap
            };
            link.IsEnabled = target != null;
            AutomationProperties.SetName(link, string.Format(CultureInfo.CurrentCulture, T("K.OpenTarget"), label));
            panel.Children.Add(link);
        }
        return panel;
    }

    private UIElement BuildAside(KbCard card, KbType type, bool inFlow = false)
    {
        var panel = new StackPanel { Margin = inFlow ? new Thickness(0, 6, 0, 0) : new Thickness(0, 24, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = T("K.AsideHeading"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 0, 0, 6)
        });

        AddAsideSection(panel, T("K.OutgoingHeading"), BuildOutgoing(card));
        AddAsideSection(panel, T("K.IncomingHeading"), BuildIncoming(card));
        AddAsideSection(panel, T("K.SourcesHeading"), BuildSources(card));
        panel.Children.Add(new TextBlock
        {
            Text = T("K.AsideHint"),
            FontSize = 11,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16,
            Margin = new Thickness(0, 14, 0, 0)
        });
        return panel;
    }

    private void AddAsideSection(StackPanel panel, string title, UIElement content)
    {
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Muted,
            Margin = new Thickness(0, 12, 0, 4)
        });
        panel.Children.Add(content);
    }

    private UIElement BuildOutgoing(KbCard card)
    {
        var panel = new StackPanel();
        bool any = false;
        foreach (KbField field in (draft.FindType(card.TypeId)?.Fields ?? new List<KbField>()))
        {
            KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
            foreach (Guid id in value?.References ?? new List<Guid>())
            {
                any = true;
                KbCard? target = draft.FindCard(id);
                panel.Children.Add(BuildLinkRow(field.Name, target?.Title ?? T("K.UnknownTarget"), target, true));
            }
        }
        if (!any) panel.Children.Add(EmptyAside(T("K.NoOutgoing")));
        return panel;
    }

    private UIElement BuildIncoming(KbCard card)
    {
        var panel = new StackPanel();
        bool any = false;
        foreach (KbCard source in draft.Cards)
        {
            if (source.Id == card.Id) continue;
            KbType? sourceType = draft.FindType(source.TypeId);
            if (sourceType == null) continue;
            foreach (KbField field in sourceType.Fields)
            {
                KbValue? value = source.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
                if (value?.References == null || !value.References.Contains(card.Id)) continue;
                any = true;
                string label = string.Format(CultureInfo.CurrentCulture, T("K.TypeDotFormat"), source.Title, sourceType.Name);
                panel.Children.Add(BuildLinkRow(field.Name, label, source, false));
            }
        }
        if (!any) panel.Children.Add(EmptyAside(T("K.NoIncoming")));
        return panel;
    }

    private UIElement BuildLinkRow(string fieldName, string label, KbCard? target, bool outgoing)
    {
        var button = MakeButton(string.Empty, () =>
        {
            if (target != null) NavigateToCard(target);
        }, FlatButtonStyle());
        button.Padding = new Thickness(0, 3, 0, 3);
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.IsEnabled = target != null;
        AutomationProperties.SetName(button, string.Format(CultureInfo.CurrentCulture, T("K.OpenTarget"), label));
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = outgoing ? fieldName + " → " + label : label,
            FontSize = 12.5,
            Foreground = target != null ? AccentText : Muted,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = fieldName,
            FontSize = 10.5,
            Foreground = Muted,
            Visibility = outgoing ? Visibility.Collapsed : Visibility.Visible
        });
        button.Content = stack;
        return button;
    }

    private UIElement BuildSources(KbCard card)
    {
        var panel = new StackPanel();
        if (card.Sources.Count == 0)
        {
            panel.Children.Add(EmptyAside(T("K.NoSources")));
            return panel;
        }
        foreach (KbSource source in card.Sources)
        {
            Entry? entry = book.Entries.FirstOrDefault(item => item.Id == source.EntryId);
            var content = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
            content.Children.Add(new TextBlock
            {
                Text = Preview(source.Text, 180),
                FontSize = 12,
                Foreground = Ink,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18,
                Margin = new Thickness(0, 2, 0, 6)
            });
            content.Children.Add(new TextBlock
            {
                Text = T("K.SourceSnapshotHint"),
                FontSize = 10.5,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
            if (entry == null)
            {
                content.Children.Add(new TextBlock
                {
                    Text = T("K.SourceMissing"),
                    FontSize = 11,
                    Foreground = Muted,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                var open = MakeButton(T("K.OpenSource"), () => OpenSource(source), FlatButtonStyle());
                open.Padding = new Thickness(0, 2, 0, 2);
                open.Foreground = AccentText;
                open.FontSize = 12;
                content.Children.Add(open);
            }
            var expander = new Expander
            {
                Header = source.Display,
                Content = new Border
                {
                    Background = Wash,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 4, 0, 0),
                    Child = content
                },
                Margin = new Thickness(0, 2, 0, 2)
            };
            panel.Children.Add(expander);
        }
        return panel;
    }

    private static TextBlock EmptyAside(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Muted,
        TextWrapping = TextWrapping.Wrap
    };

    private static string Preview(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text)) return T("K.SourcePreviewFallback");
        string single = Regex.Replace(text, @"\s+", " ").Trim();
        return single.Length <= limit ? single : single[..limit] + "…";
    }

    private void OpenSource(KbSource source)
    {
        Entry? entry = book.Entries.FirstOrDefault(item => item.Id == source.EntryId);
        if (entry == null)
        {
            UpdateStatus(T("K.StatusSourceMissing"));
            return;
        }
        if (OpenEntryRequested == null)
        {
            UpdateStatus(T("K.StatusSourceMissing"));
            return;
        }
        bool opened = OpenEntryRequested(source.EntryId);
        UpdateStatus(opened
            ? string.Format(CultureInfo.CurrentCulture, T("K.StatusSourceOpened"), entry.Title)
            : T("K.StatusSourceBlocked"));
    }

    // ---------------------------------------------------------------- overview and directory

    private UIElement BuildOverview()
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(44, 38, 44, 40)
        };
        var panel = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        scroll.Content = panel;

        panel.Children.Add(new TextBlock
        {
            Text = T("K.WikiLead"),
            FontSize = 20,
            LineHeight = 30,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = T("K.OverviewLead"),
            FontSize = 13,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0)
        });

        if (draft.Types.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = T("K.OverviewEmpty"),
                FontSize = 13,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 26, 0, 0)
            });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var templateButton = MakeButton(T("K.TemplateButton"), OpenTemplatePicker, FlatButtonStyle());
            templateButton.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(templateButton);
            actions.Children.Add(MakeButton(T("K.OverviewManage"), () => SetStructureMode(true), PrimaryButtonStyle()));
            panel.Children.Add(actions);
            return scroll;
        }

        panel.Children.Add(new TextBlock
        {
            Text = T("K.OverviewTypes"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 30, 0, 10)
        });

        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 0) };
        foreach (KbType type in draft.Types)
        {
            int count = draft.CardsOf(type.Id).Count();
            var tile = MakeButton(string.Empty, () => ShowDirectory(type), TileButtonStyle());
            tile.Margin = new Thickness(0, 0, 10, 10);
            tile.Padding = new Thickness(14, 12, 14, 12);
            AutomationProperties.SetName(tile, type.Name);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = type.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ink, TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(new TextBlock
            {
                Text = count == 0 ? T("K.OverviewEmptyCount") : string.Format(CultureInfo.CurrentCulture, T("K.OverviewCount"), count),
                FontSize = 11.5,
                Foreground = Muted,
                Margin = new Thickness(0, 3, 0, 0)
            });
            if (!string.IsNullOrWhiteSpace(type.Description))
                stack.Children.Add(new TextBlock
                {
                    Text = Preview(type.Description, 90),
                    FontSize = 11,
                    Foreground = Muted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            tile.Content = stack;
            grid.Children.Add(tile);
        }
        panel.Children.Add(grid);

        panel.Children.Add(new TextBlock
        {
            Text = T("K.OverviewPick"),
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 12, 0, 0)
        });

        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
        bottom.Children.Add(MakeButton(T("K.OverviewNew"), StartNewCardFromBrowse, PrimaryButtonStyle()));
        var manage = MakeButton(T("K.OverviewManage"), () => SetStructureMode(true), FlatButtonStyle());
        manage.Foreground = Muted;
        manage.Margin = new Thickness(8, 0, 0, 0);
        bottom.Children.Add(manage);
        panel.Children.Add(bottom);
        return scroll;
    }

    /// <summary>
    /// Applies an optional template to the current draft. Applying only adds missing types and
    /// fields; the whole change is discarded if the author closes without saving.
    /// </summary>
    private void OpenTemplatePicker()
    {
        // Keep a deep copy before the dialog mutates the draft so the install has a real undo.
        KnowledgeBase before = draft.Clone();
        var picker = new TemplatePickerDialog(draft) { Owner = this };
        if (picker.ShowDialog() != true || picker.Applied is not { } template) return;
        templateBefore = before;
        templateAfterJson = JsonSerializer.Serialize(draft);
        MarkChanged();
        if (structureMode)
        {
            RebuildTypes(selectedType ?? draft.Types.FirstOrDefault());
            UpdateManageChrome();
        }
        else
        {
            RefreshTree();
            RenderCurrentView();
        }
        UpdateSummary();
        UpdateStatus(T("K.TemplateApplied", template.DisplayName));
    }

    /// <summary>
    /// Restores the draft captured just before the last template install. If the author edited the
    /// template content afterwards, the confirmation makes that loss explicit instead of silent.
    /// </summary>
    internal void UndoTemplateInstall()
    {
        if (templateBefore is not { } before) return;
        if (templateAfterJson != null && JsonSerializer.Serialize(draft) != templateAfterJson)
        {
            var choice = MessageBox.Show(this, T("K.TemplateUndoDirty"), T("K.TemplateUndo"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (choice != MessageBoxResult.Yes) return;
        }
        draft.Types.Clear();
        draft.Types.AddRange(before.Types);
        draft.Cards.Clear();
        draft.Cards.AddRange(before.Cards);
        draft.AppliedTemplates.Clear();
        draft.AppliedTemplates.AddRange(before.AppliedTemplates);
        templateBefore = null;
        templateAfterJson = null;
        selectedType = null;
        selectedField = null;
        selectedCard = null;
        editing = false;
        MarkChanged();
        if (structureMode)
        {
            RebuildTypes(draft.Types.FirstOrDefault());
            UpdateManageChrome();
        }
        else
        {
            RefreshTree();
            RenderCurrentView();
        }
        UpdateSummary();
        UpdateStatus(T("K.TemplateUndone"));
    }

    private UIElement BuildDirectory(KbType type)
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(44, 30, 44, 40)
        };
        var panel = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        scroll.Content = panel;

        panel.Children.Add(new TextBlock
        {
            Text = type.Name,
            FontSize = 25,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrWhiteSpace(type.Description))
            panel.Children.Add(new TextBlock
            {
                Text = type.Description,
                FontSize = 13,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });
        var cards = draft.CardsOf(type.Id).ToList();
        panel.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.CurrentCulture, T("K.DirectoryCount"), cards.Count),
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 8, 0, 0)
        });

        if (cards.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = T("K.DirectoryEmpty"),
                FontSize = 13,
                Foreground = Muted,
                Margin = new Thickness(0, 26, 0, 0)
            });
        }
        else
        {
            var list = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            foreach (KbCard card in cards)
            {
                var row = MakeButton(string.Empty, () => NavigateToCard(card), RowButtonStyle());
                row.Padding = new Thickness(2, 11, 2, 11);
                row.Margin = new Thickness(0, 0, 0, 0);
                AutomationProperties.SetName(row, card.Title);
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = card.Title,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Ink,
                    TextWrapping = TextWrapping.Wrap
                });
                string summary = CardSummary(card, type);
                if (summary.Length > 0)
                    stack.Children.Add(new TextBlock
                    {
                        Text = summary,
                        FontSize = 12.5,
                        Foreground = Muted,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextWrapping = TextWrapping.NoWrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                row.Content = stack;
                var wrapped = new Border
                {
                    BorderBrush = Line,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Child = row
                };
                list.Children.Add(wrapped);
            }
            panel.Children.Add(list);
        }

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 20, 0, 0) };
        actions.Children.Add(MakeButton(T("K.DirectoryNew"), () => StartNewCard(type), OutlineButtonStyle()));
        panel.Children.Add(actions);
        panel.Children.Add(new TextBlock
        {
            Text = T("K.DirectoryLead"),
            FontSize = 11.5,
            Foreground = Muted,
            Margin = new Thickness(0, 16, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        return scroll;
    }

    private string CardSummary(KbCard card, KbType type)
    {
        if (!string.IsNullOrWhiteSpace(card.Notes)) return Preview(card.Notes, 90);
        foreach (KbField field in type.Fields)
        {
            KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
            if (field.Kind is KbFieldKind.SingleLine or KbFieldKind.Multiline && !string.IsNullOrWhiteSpace(value?.Text))
                return Preview(value.Text, 90);
        }
        return string.Empty;
    }

    // ---------------------------------------------------------------- history and card switching

    private void NavigateToCard(KbCard card, bool recordHistory = true)
    {
        if (selectedCard?.Id == card.Id)
        {
            if (!editing) return;
            // Clicking the open card while editing keeps the form untouched.
            return;
        }
        if (editing) CollectEditForm();
        if (recordHistory && !navigatingHistory && selectedCard != null)
        {
            CaptureScroll();
            backStack.Add(selectedCard.Id);
            forwardStack.Clear();
            if (backStack.Count > 50) backStack.RemoveAt(0);
        }
        CaptureScroll();
        editing = false;
        structureMode = false;
        selectedCard = card;
        selectedType = draft.FindType(card.TypeId);
        if (selectedType != null) expandedTypes.Add(selectedType.Id);
        ShowBrowseChrome();
        RenderCurrentView();
        RefreshTree();
        ApplyChrome();
    }

    private void CaptureScroll()
    {
        if (selectedCard != null && readingScroll != null)
            scrollMemory[selectedCard.Id] = readingScroll.VerticalOffset;
    }

    private void GoBack()
    {
        NavigateHistory(back: true);
    }

    private void GoForward()
    {
        NavigateHistory(back: false);
    }

    private void NavigateHistory(bool back)
    {
        List<Guid> from = back ? backStack : forwardStack;
        List<Guid> to = back ? forwardStack : backStack;
        if (selectedCard != null) CaptureScroll();
        while (from.Count > 0)
        {
            Guid id = from[^1];
            from.RemoveAt(from.Count - 1);
            KbCard? card = draft.FindCard(id);
            if (card == null) continue;
            if (selectedCard != null) to.Add(selectedCard.Id);
            navigatingHistory = true;
            try
            {
                selectedCard = card;
                selectedType = draft.FindType(card.TypeId);
                if (selectedType != null) expandedTypes.Add(selectedType.Id);
                editing = false;
                structureMode = false;
                ShowBrowseChrome();
                RenderCurrentView();
                RefreshTree();
                ApplyChrome();
            }
            finally
            {
                navigatingHistory = false;
            }
            UpdateStatus(back ? T("K.StatusBack") : T("K.StatusForward"));
            return;
        }
        ApplyChrome();
        RefreshTree();
    }

    internal bool OpenCard(Guid cardId)
    {
        KbCard? card = draft.FindCard(cardId);
        if (card == null)
        {
            UpdateStatus(T("K.MapCardMissing"));
            return false;
        }
        KbType? type = draft.FindType(card.TypeId);
        if (type == null)
        {
            UpdateStatus(T("K.MapCardTypeMissing"));
            return false;
        }
        selectedType = type;
        expandedTypes.Add(type.Id);
        NavigateToCard(card);
        UpdateStatus(T("K.OpenCardStatus"));
        Activate();
        return true;
    }

    internal void BeginCardFromEntry(Entry entry)
    {
        KbCard? existing = draft.Cards.FirstOrDefault(card => card.Sources.Any(source => source.EntryId == entry.Id));
        if (existing != null)
        {
            OpenCard(existing.Id);
            UpdateStatus(T("K.SettingAlreadyLinked"));
            return;
        }
        if (draft.Types.Count == 0)
        {
            UpdateStatus(T("K.SettingNoType"));
            SetStructureMode(true);
            return;
        }
        KbType type = selectedType ?? draft.Types[0];
        var card = new KbCard
        {
            TypeId = type.Id,
            Title = UniqueCardName(type, entry.Title),
            Notes = entry.Text
        };
        card.Sources.Add(new KbSource { EntryId = entry.Id, Kind = entry.Kind, Title = entry.Title, Text = entry.Text });
        draft.Cards.Add(card);
        changed = true;
        selectedType = type;
        expandedTypes.Add(type.Id);
        RefreshTree();
        UpdateSummary();
        ShowEditCard(card);
        UpdateStatus(T("K.SettingDraftCreated"));
        Activate();
    }

    private void StartNewCardFromBrowse()
    {
        if (draft.Types.Count == 0)
        {
            UpdateStatus(T("K.StatusNoTypes"));
            SetStructureMode(true);
            return;
        }
        StartNewCard(selectedType ?? draft.Types[0]);
    }

    private void StartNewCard(KbType type)
    {
        var card = new KbCard
        {
            TypeId = type.Id,
            Title = UniqueCardName(type, T("K.DefaultCardName"))
        };
        draft.Cards.Add(card);
        changed = true;
        selectedType = type;
        selectedCard = card;
        expandedTypes.Add(type.Id);
        RefreshTree();
        UpdateSummary();
        UpdateSaveState();
        ShowEditCard(card);
        UpdateStatus(T("K.StatusNewCard"));
    }

    private void ToggleEditing()
    {
        if (structureMode)
        {
            SetStructureMode(false);
            return;
        }
        if (editing)
        {
            CollectEditForm();
            editing = false;
            RenderCurrentView();
            RefreshTree();
            ApplyChrome();
            UpdateStatus(T("K.StatusBrowse"));
            return;
        }
        if (selectedCard == null)
        {
            UpdateStatus(draft.Types.Count == 0 ? T("K.StatusNoTypes") : T("K.SelectTypeFirst"));
            return;
        }
        ShowEditCard(selectedCard);
    }

    private void ShowEditCard(KbCard card)
    {
        KbType? type = draft.FindType(card.TypeId);
        if (type == null) return;
        selectedCard = card;
        selectedType = type;
        editing = true;
        structureMode = false;
        ShowBrowseChrome();
        contentHost.Children.Clear();
        readingScroll = null;
        readingLayout = null;
        contentHost.Children.Add(BuildEdit(card, type));
        ApplyChrome();
        localizer.Capture(this);
        FocusTitle();
    }

    private void FocusTitle()
    {
        if (cardTitle == null) return;
        cardTitle.Focus();
        cardTitle.SelectAll();
    }

    private void ShowOverviewFromNavigation() => ShowOverview();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            CollectEditForm();
            SaveKnowledge();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (graphMode)
            {
                if (graphSelected != null || graphSelectedEdge != null)
                {
                    SelectGraphNode(null, center: false);
                }
                else
                {
                    graphSurface?.CancelDrag();
                    ShowWikiView();
                }
                e.Handled = true;
                return;
            }
            if (editing)
            {
                CollectEditForm();
                editing = false;
                RenderCurrentView();
                ApplyChrome();
                e.Handled = true;
            }
            else if (structureMode)
            {
                SetStructureMode(false);
                e.Handled = true;
            }
            else
            {
                Close();
                e.Handled = true;
            }
            return;
        }
        if (Keyboard.FocusedElement is TextBox) return;
        if (graphMode && graphSelected is Guid moving &&
            e.Key is Key.Left or Key.Right or Key.Up or Key.Down &&
            Keyboard.FocusedElement is not ListBox and not ListBoxItem)
        {
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 2 : 14;
            Point current = graphPositions.TryGetValue(moving, out Point stored) ? stored : new Point();
            Point next = e.Key switch
            {
                Key.Left => new Point(current.X - step, current.Y),
                Key.Right => new Point(current.X + step, current.Y),
                Key.Up => new Point(current.X, current.Y - step),
                _ => new Point(current.X, current.Y + step)
            };
            graphPositions[moving] = next;
            graphPinned.Add(moving);
            graphSurface?.MoveNode(moving, next);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt) { GoBack(); e.Handled = true; }
        else if (e.Key == Key.Right && Keyboard.Modifiers == ModifierKeys.Alt) { GoForward(); e.Handled = true; }
    }

    // ---------------------------------------------------------------- status, summary, save

    private void UpdateStatus(string text)
    {
        if (statusText != null) statusText.Text = text;
    }

    private void UpdateSummary()
    {
        if (summaryText == null) return;
        if (draft.Types.Count == 0)
        {
            summaryText.Text = T("K.SummaryEmpty");
            return;
        }
        int fields = draft.Types.Sum(type => type.Fields.Count);
        summaryText.Text = string.Format(CultureInfo.CurrentCulture, T("K.Summary"), draft.Types.Count, fields, draft.Cards.Count);
    }

    private void UpdateSaveState()
    {
        UpdateEditChrome();
        ApplyChrome();
    }

    private void MarkChanged()
    {
        changed = true;
        UpdateSaveState();
    }

    private void SaveKnowledge()
    {
        CollectEditForm();
        List<KbIssue> issues = KnowledgeRules.Validate(draft);
        List<KbIssue> errors = issues.Where(issue => issue.Level == KbIssueLevel.Error).ToList();
        if (errors.Count > 0)
        {
            UpdateStatus(T("K.SaveBlocked", errors[0].Message));
            if (errors.Count > 1) UpdateStatus(T("K.SaveBlocked", errors[0].Message) + " " + T("K.SaveBlockedMore", errors.Count - 1));
            SelectIssue(errors[0]);
            return;
        }
        if (draft.IsEmpty && book.Knowledge == null)
        {
            UpdateStatus(T("K.SaveEmpty"));
            return;
        }
        KnowledgeBase? previous = book.Knowledge;
        int previousVersion = book.SchemaVersion;
        try
        {
            book.Knowledge = draft.Clone();
            store.Save(book);
        }
        catch (Exception ex)
        {
            book.Knowledge = previous;
            book.SchemaVersion = previousVersion;
            UpdateStatus(T("K.SaveFailed", ex.Message));
            return;
        }
        changed = false;
        // A saved draft is authoritative: the pre-template snapshot must not stay undoable, or a
        // later "undo template" would silently roll back content the author already saved.
        templateBefore = null;
        templateAfterJson = null;
        string suffix = store.LastUpgradeBackup == null ? string.Empty : T("K.SavedBackupSuffix");
        UpdateStatus(T("K.Saved", draft.Types.Count, draft.Cards.Count,
            DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture)) + suffix);
        UpdateSaveState();
        UpdateSummary();
        RefreshTree();
        if (graphMode) RefreshGraphKeepState();
        else if (editing && selectedCard != null) UpdateEditChrome();
        else RenderCurrentView();
        saved?.Invoke();
    }

    private void SelectIssue(KbIssue issue)
    {
        if (issue.CardId is Guid cardId)
        {
            KbCard? card = draft.FindCard(cardId);
            if (card != null)
            {
                if (editing && selectedCard?.Id == card.Id) return;
                selectedType = draft.FindType(card.TypeId);
                selectedCard = card;
                ShowEditCard(card);
                return;
            }
        }
        if (issue.TypeId is Guid typeId && draft.FindType(typeId) is { } type)
        {
            selectedType = type;
            selectedField = issue.FieldId is Guid fieldId ? type.Fields.FirstOrDefault(field => field.Id == fieldId) : null;
            SetStructureMode(true);
        }
    }

    // ---------------------------------------------------------------- language and close

    private void OnLanguageChanged()
    {
        localizer.Refresh();
        ApplyChrome();
        UpdateSummary();
        UpdateSaveState();
        if (structureMode)
        {
            UpdateManageChrome();
            UpdateStatus(T("K.StatusManage"));
            return;
        }
        if (graphMode)
        {
            RefreshGraphKeepState();
            UpdateStatus(T(graphScope == GraphScope.Direct ? "K.GraphStatusDirect" : "K.GraphStatusAll"));
            localizer.Capture(this);
            return;
        }
        if (editing)
        {
            UpdateStatus(T("K.StatusEdit"));
            return;
        }
        RefreshTree();
        RenderCurrentView();
        localizer.Capture(this);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        CollectEditForm();
        if (!changed) return;
        bool discard = ConfirmDiscard?.Invoke() ?? MessageBox.Show(
            T("K.DiscardPrompt"), T("K.DiscardCaption"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        if (!discard) e.Cancel = true;
    }

    private string UniqueTypeName(string baseName)
    {
        string name = baseName;
        int suffix = 2;
        while (draft.Types.Any(type => type.Name == name)) name = baseName + " " + suffix++;
        return name;
    }

    private string UniqueFieldName(KbType type, string baseName)
    {
        string name = baseName;
        int suffix = 2;
        while (type.Fields.Any(field => field.Name == name)) name = baseName + " " + suffix++;
        return name;
    }

    private string UniqueCardName(KbType type, string baseName)
    {
        string name = baseName;
        int suffix = 2;
        while (draft.CardsOf(type.Id).Any(card => card.Title == name)) name = baseName + "（" + suffix++ + "）";
        return name;
    }

    private static bool HasValue(KbCard card, KbField field)
    {
        KbValue? value = card.Values.FirstOrDefault(candidate => candidate.FieldId == field.Id);
        return KnowledgeRules.HasStoredValue(value);
    }

    // ---------------------------------------------------------------- shared visuals

    private static Brush ColorBrush(int rgb) => new SolidColorBrush(Color.FromRgb(
        (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)));

    private static Style FocusRing()
    {
        var style = new Style(typeof(Control));
        var template = new ControlTemplate(typeof(Control));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BorderBrushProperty, Accent);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.MarginProperty, new Thickness(-3));
        template.VisualTree = border;
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static Style FlatButtonStyle()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(ForegroundProperty, Ink));
        style.Setters.Add(new Setter(PaddingProperty, new Thickness(8, 5, 8, 5)));
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
        style.Setters.Add(new Setter(CursorProperty, Cursors.Hand));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, FocusRing()));
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(PaddingProperty));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(HorizontalContentAlignmentProperty));
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Hover, "bg"));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Pressed, "bg"));
        template.Triggers.Add(pressed);
        style.Setters.Add(new Setter(TemplateProperty, template));
        return style;
    }

    private static Style PrimaryButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(BackgroundProperty, Accent));
        style.Setters.Add(new Setter(ForegroundProperty, Brushes.White));
        style.Setters.Add(new Setter(FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, FocusRing()));
        return style;
    }

    private static Style OutlineButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(BorderBrushProperty, Line));
        style.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(BackgroundProperty, Brushes.White));
        style.Setters.Add(new Setter(FocusVisualStyleProperty, FocusRing()));
        return style;
    }

    private static Style TileButtonStyle()
    {
        var style = new Style(typeof(Button), OutlineButtonStyle());
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(PaddingProperty, new Thickness(14, 12, 14, 12)));
        return style;
    }

    private static Style RowButtonStyle()
    {
        var style = new Style(typeof(Button), FlatButtonStyle());
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(PaddingProperty, new Thickness(2, 10, 2, 10)));
        return style;
    }

    private static Button MakeButton(string label, Action action, Style? style = null)
    {
        var button = new Button { Content = label };
        button.Style = style ?? FlatButtonStyle();
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }

    private static Button IconButton(string label, Action action, out TextBlock glyph)
    {
        glyph = new TextBlock { Text = label, FontSize = 15, Foreground = Ink };
        var button = MakeButton(string.Empty, action, FlatButtonStyle());
        button.Content = glyph;
        button.Width = 30;
        button.Height = 28;
        button.Padding = new Thickness(0);
        button.Margin = new Thickness(0, 0, 4, 0);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        return button;
    }

    private static Button FlatIconButton(string label, Action action)
    {
        var button = MakeButton(label, action, FlatButtonStyle());
        button.Padding = new Thickness(0);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.Foreground = Muted;
        button.FontSize = 13;
        return button;
    }

    private static TextBlock Caption(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = Muted,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private static TextBox Input(string name, int height = 0, bool multiline = false)
    {
        var box = new TextBox
        {
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            Background = Paper
        };
        if (height > 0) box.Height = height;
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.VerticalContentAlignment = VerticalAlignment.Top;
        }
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static Border Pane(UIElement child) => new()
    {
        Background = Paper,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(10),
        Child = child
    };

    private FrameworkElement SectionHeader(string title, out WrapPanel buttons)
    {
        var panel = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
        var label = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(label, Dock.Left);
        panel.Children.Add(label);
        buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right);
        panel.Children.Add(buttons);
        return panel;
    }

    private void ContentHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (graphMode)
        {
            bool narrow = e.NewSize.Width < 900;
            if (narrow == graphNarrow) return;
            graphNarrow = narrow;
            RefreshGraphKeepState(fit: true);
            return;
        }
        if (editing || structureMode || selectedCard == null) return;
        bool wideAside = e.NewSize.Width >= 900;
        int columns = e.NewSize.Width >= 720 ? 2 : 1;
        if (wideAside == readingHasAside && columns == readingColumns) return;
        double offset = readingScroll?.VerticalOffset ?? 0;
        RenderCurrentView();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (readingScroll != null) readingScroll.ScrollToVerticalOffset(offset);
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private sealed record KindChoice(KbFieldKind Kind)
    {
        public string Label => KbFieldKindLabels.Of(Kind);
        public override string ToString() => Label;
    }

    private sealed record RefChoice(Guid? CardId, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record SourceChoice(Entry Entry, string Label)
    {
        public override string ToString() => Label;
    }
}
