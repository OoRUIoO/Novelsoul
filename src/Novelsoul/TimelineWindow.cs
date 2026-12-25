using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Modeless global story timeline window with character/relation evolution editing
/// and three-way navigation: Timeline &lt;-&gt; Three-Level Map &lt;-&gt; Chapter Prose.
/// </summary>
public sealed class TimelineWindow : Window
{
    private readonly Book book;
    private readonly Func<bool> saveRequested;
    private readonly Action<Guid, string?, Guid>? jumpToChapter;
    private readonly Action<Guid, Guid>? jumpToMapMarker;
    private readonly Action<Guid>? openGraphAtEvent;

    public ComboBox EraFilterBox { get; } = new() { MinWidth = 110, Margin = new Thickness(0, 0, 6, 4) };
    public ComboBox CharFilterBox { get; } = new() { MinWidth = 110, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox SearchBox { get; } = new() { MinWidth = 140, Margin = new Thickness(0, 0, 6, 4) };
    public ListBox EventsList { get; } = new() { MinWidth = 240 };

    public TextBox EraBox { get; } = new() { Margin = new Thickness(0, 2, 0, 6) };
    public TextBox DateLabelBox { get; } = new() { Margin = new Thickness(0, 2, 0, 6) };
    public TextBox TitleBox { get; } = new() { Margin = new Thickness(0, 2, 0, 6) };
    public TextBox SummaryBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72, Margin = new Thickness(0, 2, 0, 6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public ComboBox ChapterBox { get; } = new() { Margin = new Thickness(0, 2, 8, 0) };
    public TextBox ExcerptBox { get; } = new() { Margin = new Thickness(0, 2, 0, 6) };
    public ComboBox LocationBox { get; } = new() { Margin = new Thickness(0, 2, 8, 0) };
    public StackPanel CharactersCheckPanel { get; } = new();
    public TextBlock StatusText { get; } = new() { VerticalAlignment = VerticalAlignment.Center };

    // Evolution tab controls
    public ListBox CharChangesList { get; } = new() { MinHeight = 96, MaxHeight = 140, Margin = new Thickness(0, 2, 0, 6) };
    public ComboBox EvoCharBox { get; } = new() { MinWidth = 120, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox EvoStageBox { get; } = new() { MinWidth = 130, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox EvoFactionBox { get; } = new() { MinWidth = 110, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox EvoSummaryBox { get; } = new() { MinWidth = 150, Margin = new Thickness(0, 0, 6, 4) };
    public CheckBox EvoDeceasedCheck { get; } = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) };

    public ListBox RelChangesList { get; } = new() { MinHeight = 96, MaxHeight = 140, Margin = new Thickness(0, 2, 0, 6) };
    public ComboBox EvoSrcBox { get; } = new() { MinWidth = 100, Margin = new Thickness(0, 0, 4, 4) };
    public ComboBox EvoDstBox { get; } = new() { MinWidth = 100, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox EvoRelLabelBox { get; } = new() { MinWidth = 120, Margin = new Thickness(0, 0, 6, 4) };
    public ComboBox EvoRelCategoryBox { get; } = new() { MinWidth = 96, Margin = new Thickness(0, 0, 6, 4) };
    public ComboBox EvoRelStrengthBox { get; } = new() { MinWidth = 84, Margin = new Thickness(0, 0, 6, 4) };
    public TextBox EvoRelNoteBox { get; } = new() { MinWidth = 120, Margin = new Thickness(0, 0, 6, 4) };
    public CheckBox EvoRelEndedCheck { get; } = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) };

    private readonly Button clearFilterButton = new();
    private readonly Button newEventButton = new();
    private readonly Button moveUpButton = new();
    private readonly Button moveDownButton = new();
    private readonly Button deleteEventButton = new();
    private readonly Button replayGraphButton = new();
    private readonly Button saveEventButton = new();
    private readonly Button jumpChapterButton = new();
    private readonly Button jumpMapButton = new();
    private readonly Button addCharChangeButton = new();
    private readonly Button removeCharChangeButton = new();
    private readonly Button addRelChangeButton = new();
    private readonly Button removeRelChangeButton = new();
    private readonly TextBlock emptyHint = new() { Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBlock markerFilterBanner = new() { FontSize = 11.5, Margin = new Thickness(0, 2, 0, 4), Visibility = Visibility.Collapsed };
    private readonly TextBlock noSelectionText = new() { Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap };
    private readonly TabItem tabDetail = new();
    private readonly TabItem tabEvolution = new();
    private readonly TabControl rightTabs = new();
    private readonly TextBlock eraLabel = new(), dateLabel = new(), titleLabel = new(), summaryLabel = new();
    private readonly TextBlock chapterLabel = new(), excerptLabel = new(), locationLabel = new(), charsLabel = new();
    private readonly TextBlock charEvoHeading = new(), relEvoHeading = new();

    private List<TimelineEvent> displayedEvents = new();
    private List<CharacterStateChange> currentCharChanges = new();
    private List<RelationStageChange> currentRelChanges = new();
    private Guid? filterMarkerId;
    private bool syncingFilters;
    private bool loadingDetail;

    public TimelineEvent? SelectedEvent =>
        EventsList.SelectedIndex >= 0 && EventsList.SelectedIndex < displayedEvents.Count
            ? displayedEvents[EventsList.SelectedIndex]
            : null;

    public TimelineWindow(
        Book book,
        Func<bool> saveRequested,
        Action<Guid, string?, Guid>? jumpToChapter = null,
        Action<Guid, Guid>? jumpToMapMarker = null,
        Action<Guid>? openGraphAtEvent = null)
    {
        this.book = book;
        this.saveRequested = saveRequested;
        this.jumpToChapter = jumpToChapter;
        this.jumpToMapMarker = jumpToMapMarker;
        this.openGraphAtEvent = openGraphAtEvent;

        Width = 980;
        Height = 640;
        MinWidth = 720;
        MinHeight = 480;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(12) };
        Content = root;

        // Top toolbar
        var topStack = new StackPanel();
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        EraFilterBox.SelectionChanged += (_, _) => { if (!syncingFilters) ReloadEvents(SelectedEvent?.Id); };
        CharFilterBox.SelectionChanged += (_, _) => { if (!syncingFilters) ReloadEvents(SelectedEvent?.Id); };
        SearchBox.TextChanged += (_, _) => { if (!syncingFilters) ReloadEvents(SelectedEvent?.Id); };
        clearFilterButton.Click += (_, _) => ClearFilters();
        newEventButton.Click += (_, _) => CreateNewEvent();
        moveUpButton.Click += (_, _) => MoveSelectedEvent(-1);
        moveDownButton.Click += (_, _) => MoveSelectedEvent(1);
        deleteEventButton.Click += (_, _) => DeleteSelectedEvent();
        replayGraphButton.Click += (_, _) => ReplaySelectedInGraph();

        toolbar.Children.Add(EraFilterBox);
        toolbar.Children.Add(CharFilterBox);
        toolbar.Children.Add(SearchBox);
        foreach (var b in new[] { clearFilterButton, newEventButton, moveUpButton, moveDownButton, deleteEventButton, replayGraphButton })
        {
            b.Padding = new Thickness(8, 3, 8, 3);
            b.Margin = new Thickness(0, 0, 6, 4);
            toolbar.Children.Add(b);
        }
        topStack.Children.Add(toolbar);
        markerFilterBanner.Foreground = Theme("Accent");
        topStack.Children.Add(markerFilterBanner);
        DockPanel.SetDock(topStack, Dock.Top);
        root.Children.Add(topStack);

        // Bottom status bar
        var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        StatusText.Foreground = Theme("Muted");
        bottom.Children.Add(StatusText);
        root.Children.Add(bottom);

        // Main split grid
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290), MinWidth = 200 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 340 });
        root.Children.Add(grid);

        var leftLayer = new Grid();
        EventsList.SelectionChanged += (_, _) => LoadSelectedDetail();
        emptyHint.Foreground = Theme("Muted");
        leftLayer.Children.Add(EventsList);
        leftLayer.Children.Add(emptyHint);
        Grid.SetColumn(leftLayer, 0);
        grid.Children.Add(leftLayer);

        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch, Background = Theme("Line") };
        Grid.SetColumn(splitter, 1);
        grid.Children.Add(splitter);

        var rightLayer = new Grid();
        rightTabs.Items.Add(tabDetail);
        rightTabs.Items.Add(tabEvolution);
        BuildDetailTab();
        BuildEvolutionTab();
        rightLayer.Children.Add(rightTabs);
        noSelectionText.Foreground = Theme("Muted");
        noSelectionText.HorizontalAlignment = HorizontalAlignment.Center;
        noSelectionText.VerticalAlignment = VerticalAlignment.Center;
        rightLayer.Children.Add(noSelectionText);
        Grid.SetColumn(rightLayer, 2);
        grid.Children.Add(rightLayer);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        ApplyLanguage();
        RefreshReferenceCombos();
        ReloadEvents();
    }

    private void BuildDetailTab()
    {
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var stack = new StackPanel { Margin = new Thickness(10) };
        scroll.Content = stack;

        var timeRow = new Grid();
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var eraPanel = new StackPanel();
        eraPanel.Children.Add(eraLabel);
        eraPanel.Children.Add(EraBox);
        Grid.SetColumn(eraPanel, 0);
        var datePanel = new StackPanel();
        datePanel.Children.Add(dateLabel);
        datePanel.Children.Add(DateLabelBox);
        Grid.SetColumn(datePanel, 2);
        timeRow.Children.Add(eraPanel);
        timeRow.Children.Add(datePanel);
        stack.Children.Add(timeRow);

        stack.Children.Add(titleLabel);
        stack.Children.Add(TitleBox);
        stack.Children.Add(summaryLabel);
        stack.Children.Add(SummaryBox);

        stack.Children.Add(chapterLabel);
        var chapterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        jumpChapterButton.Padding = new Thickness(10, 3, 10, 3);
        jumpChapterButton.Click += (_, _) => JumpSelectedToChapter();
        DockPanel.SetDock(jumpChapterButton, Dock.Right);
        chapterRow.Children.Add(jumpChapterButton);
        chapterRow.Children.Add(ChapterBox);
        stack.Children.Add(chapterRow);

        stack.Children.Add(excerptLabel);
        stack.Children.Add(ExcerptBox);

        stack.Children.Add(locationLabel);
        var mapRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        jumpMapButton.Padding = new Thickness(10, 3, 10, 3);
        jumpMapButton.Click += (_, _) => JumpSelectedToMap();
        DockPanel.SetDock(jumpMapButton, Dock.Right);
        mapRow.Children.Add(jumpMapButton);
        mapRow.Children.Add(LocationBox);
        stack.Children.Add(mapRow);

        stack.Children.Add(charsLabel);
        var charBorder = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            MaxHeight = 120,
            Margin = new Thickness(0, 2, 0, 8),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = CharactersCheckPanel }
        };
        stack.Children.Add(charBorder);

        saveEventButton.Padding = new Thickness(14, 5, 14, 5);
        saveEventButton.HorizontalAlignment = HorizontalAlignment.Left;
        saveEventButton.Click += (_, _) => SaveCurrentEventEdits();
        stack.Children.Add(saveEventButton);

        tabDetail.Content = scroll;
    }

    private void BuildEvolutionTab()
    {
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var stack = new StackPanel { Margin = new Thickness(10) };
        scroll.Content = stack;

        charEvoHeading.FontWeight = FontWeights.SemiBold;
        stack.Children.Add(charEvoHeading);
        stack.Children.Add(CharChangesList);

        var charForm = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        charForm.Children.Add(EvoCharBox);
        charForm.Children.Add(EvoStageBox);
        charForm.Children.Add(EvoFactionBox);
        charForm.Children.Add(EvoSummaryBox);
        charForm.Children.Add(EvoDeceasedCheck);
        addCharChangeButton.Padding = new Thickness(8, 3, 8, 3);
        addCharChangeButton.Margin = new Thickness(0, 0, 6, 4);
        addCharChangeButton.Click += (_, _) => AddCharacterChangeFromInputs();
        removeCharChangeButton.Padding = new Thickness(8, 3, 8, 3);
        removeCharChangeButton.Margin = new Thickness(0, 0, 0, 4);
        removeCharChangeButton.Click += (_, _) => RemoveSelectedCharacterChange();
        charForm.Children.Add(addCharChangeButton);
        charForm.Children.Add(removeCharChangeButton);
        stack.Children.Add(charForm);

        stack.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 8) });

        relEvoHeading.FontWeight = FontWeights.SemiBold;
        stack.Children.Add(relEvoHeading);
        stack.Children.Add(RelChangesList);

        var relForm = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        relForm.Children.Add(EvoSrcBox);
        relForm.Children.Add(EvoDstBox);
        relForm.Children.Add(EvoRelLabelBox);
        relForm.Children.Add(EvoRelCategoryBox);
        relForm.Children.Add(EvoRelStrengthBox);
        relForm.Children.Add(EvoRelNoteBox);
        relForm.Children.Add(EvoRelEndedCheck);
        addRelChangeButton.Padding = new Thickness(8, 3, 8, 3);
        addRelChangeButton.Margin = new Thickness(0, 0, 6, 4);
        addRelChangeButton.Click += (_, _) => AddRelationChangeFromInputs();
        removeRelChangeButton.Padding = new Thickness(8, 3, 8, 3);
        removeRelChangeButton.Margin = new Thickness(0, 0, 0, 4);
        removeRelChangeButton.Click += (_, _) => RemoveSelectedRelationChange();
        relForm.Children.Add(addRelChangeButton);
        relForm.Children.Add(removeRelChangeButton);
        stack.Children.Add(relForm);

        tabEvolution.Content = scroll;
    }

    public void RefreshReferenceCombos()
    {
        syncingFilters = true;
        try
        {
            string? curEra = (EraFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
            Guid? curCharFilter = (CharFilterBox.SelectedItem as ComboBoxItem)?.Tag as Guid?;

            EraFilterBox.Items.Clear();
            EraFilterBox.Items.Add(new ComboBoxItem { Content = T("Tl.FilterEraAll"), Tag = null });
            foreach (string era in TimelineEvolutionModel.GetOrderedEvents(book)
                .Select(e => e.Era?.Trim())
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Distinct(StringComparer.OrdinalIgnoreCase)!)
            {
                EraFilterBox.Items.Add(new ComboBoxItem { Content = era, Tag = era });
            }
            EraFilterBox.SelectedIndex = Math.Max(0, EraFilterBox.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => string.Equals(i.Tag as string, curEra, StringComparison.OrdinalIgnoreCase)));

            var chars = CharacterModel.Characters(book);
            CharFilterBox.Items.Clear();
            CharFilterBox.Items.Add(new ComboBoxItem { Content = T("Tl.FilterCharAll"), Tag = null });
            EvoCharBox.Items.Clear();
            EvoSrcBox.Items.Clear();
            EvoDstBox.Items.Clear();
            foreach (KbCard ch in chars)
            {
                CharFilterBox.Items.Add(new ComboBoxItem { Content = ch.Title, Tag = (Guid?)ch.Id });
                EvoCharBox.Items.Add(new ComboBoxItem { Content = ch.Title, Tag = (Guid?)ch.Id });
                EvoSrcBox.Items.Add(new ComboBoxItem { Content = ch.Title, Tag = (Guid?)ch.Id });
                EvoDstBox.Items.Add(new ComboBoxItem { Content = ch.Title, Tag = (Guid?)ch.Id });
            }
            CharFilterBox.SelectedIndex = Math.Max(0, CharFilterBox.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => Equals(i.Tag, curCharFilter)));
            if (EvoCharBox.Items.Count > 0 && EvoCharBox.SelectedIndex < 0) EvoCharBox.SelectedIndex = 0;
            if (EvoSrcBox.Items.Count > 0 && EvoSrcBox.SelectedIndex < 0) EvoSrcBox.SelectedIndex = 0;
            if (EvoDstBox.Items.Count > 1 && EvoDstBox.SelectedIndex < 0) EvoDstBox.SelectedIndex = 1;
            else if (EvoDstBox.Items.Count > 0 && EvoDstBox.SelectedIndex < 0) EvoDstBox.SelectedIndex = 0;

            ChapterBox.Items.Clear();
            ChapterBox.Items.Add(new ComboBoxItem { Content = T("Tl.NoneOption"), Tag = null });
            foreach (Entry entry in book.Entries.Where(e => e.Kind == "章节"))
                ChapterBox.Items.Add(new ComboBoxItem { Content = entry.Title, Tag = (Guid?)entry.Id });
            ChapterBox.SelectedIndex = 0;

            LocationBox.Items.Clear();
            LocationBox.Items.Add(new ComboBoxItem { Content = T("Tl.NoneOption"), Tag = null });
            foreach (MapLocationRef loc in TimelineEvolutionModel.EnumerateMapLocations(book))
                LocationBox.Items.Add(new ComboBoxItem { Content = loc.PathLabel, Tag = loc });
            LocationBox.SelectedIndex = 0;

            EvoRelCategoryBox.Items.Clear();
            foreach (RelationCategory cat in Enum.GetValues<RelationCategory>())
                EvoRelCategoryBox.Items.Add(new ComboBoxItem { Content = cat.ToString(), Tag = cat });
            EvoRelCategoryBox.SelectedIndex = 0;

            EvoRelStrengthBox.Items.Clear();
            foreach (RelationStrength st in Enum.GetValues<RelationStrength>())
                EvoRelStrengthBox.Items.Add(new ComboBoxItem { Content = st.ToString(), Tag = st });
            if (EvoRelStrengthBox.Items.Count > 1) EvoRelStrengthBox.SelectedIndex = 1;
        }
        finally
        {
            syncingFilters = false;
        }
    }

    public void FilterByMarker(Guid markerId)
    {
        filterMarkerId = markerId;
        MapLocationRef? loc = TimelineEvolutionModel.FindMapLocation(book, null, markerId);
        markerFilterBanner.Text = T("Tl.MarkerFilterActive", loc?.PathLabel ?? markerId.ToString("N")[..8]);
        markerFilterBanner.Visibility = Visibility.Visible;
        ReloadEvents();
    }

    public void ClearFilters()
    {
        syncingFilters = true;
        try
        {
            filterMarkerId = null;
            markerFilterBanner.Visibility = Visibility.Collapsed;
            SearchBox.Clear();
            if (EraFilterBox.Items.Count > 0) EraFilterBox.SelectedIndex = 0;
            if (CharFilterBox.Items.Count > 0) CharFilterBox.SelectedIndex = 0;
        }
        finally { syncingFilters = false; }
        ReloadEvents(SelectedEvent?.Id);
    }

    public void SelectEventById(Guid eventId)
    {
        int idx = displayedEvents.FindIndex(e => e.Id == eventId);
        if (idx >= 0)
        {
            EventsList.SelectedIndex = idx;
            EventsList.ScrollIntoView(EventsList.SelectedItem);
        }
    }

    public void ReloadEvents(Guid? selectId = null)
    {
        string? era = (EraFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
        Guid? charId = (CharFilterBox.SelectedItem as ComboBoxItem)?.Tag as Guid?;
        displayedEvents = TimelineEvolutionModel.QueryEvents(book, era, charId, filterMarkerId, SearchBox.Text);

        EventsList.Items.Clear();
        int targetIdx = -1;
        for (int i = 0; i < displayedEvents.Count; i++)
        {
            TimelineEvent ev = displayedEvents[i];
            int evoCount = (book.Timeline?.CharacterEvolutions.Count(c => c.TimelineEventId == ev.Id) ?? 0) +
                           (book.Timeline?.RelationEvolutions.Count(r => r.TimelineEventId == ev.Id) ?? 0);
            string when = string.Join(" ", new[] { ev.Era, ev.DateLabel }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (string.IsNullOrWhiteSpace(when)) when = $"#{ev.Order}";
            EventsList.Items.Add($"{ev.Order}. {ev.Title}\n   {T("Tl.EventRowMeta", when, evoCount)}");
            if (selectId is { } id && ev.Id == id) targetIdx = i;
        }

        emptyHint.Visibility = displayedEvents.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (displayedEvents.Count > 0)
            EventsList.SelectedIndex = targetIdx >= 0 ? targetIdx : 0;
        else
            LoadSelectedDetail();
    }

    public TimelineEvent CreateNewEvent(string? titleOverride = null)
    {
        int nextNum = (book.Timeline?.Events.Count ?? 0) + 1;
        var ev = new TimelineEvent
        {
            Title = string.IsNullOrWhiteSpace(titleOverride) ? T("Tl.DefaultEventTitle", nextNum) : titleOverride.Trim()
        };
        TimelineEvolutionModel.AddEvent(book, ev);
        saveRequested();
        RefreshReferenceCombos();
        ReloadEvents(ev.Id);
        return ev;
    }

    private void MoveSelectedEvent(int delta)
    {
        if (SelectedEvent is not { } ev) return;
        if (TimelineEvolutionModel.MoveEvent(book, ev.Id, delta))
        {
            saveRequested();
            ReloadEvents(ev.Id);
        }
    }

    private void DeleteSelectedEvent()
    {
        if (SelectedEvent is not { } ev) return;
        if (TimelineEvolutionModel.RemoveEvent(book, ev.Id))
        {
            saveRequested();
            RefreshReferenceCombos();
            ReloadEvents();
        }
    }

    public bool SaveCurrentEventEdits()
    {
        if (loadingDetail || SelectedEvent is not { } ev) return false;
        ev.Era = EraBox.Text.Trim();
        ev.DateLabel = DateLabelBox.Text.Trim();
        ev.Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? T("Tl.DefaultEventTitle", ev.Order) : TitleBox.Text.Trim();
        ev.Summary = SummaryBox.Text;
        ev.ChapterId = (ChapterBox.SelectedItem as ComboBoxItem)?.Tag as Guid?;
        ev.VolumeId = ev.ChapterId is { } cid
            ? book.Entries.FirstOrDefault(e => e.Id == cid)?.VolumeId
            : null;
        ev.ChapterExcerpt = string.IsNullOrWhiteSpace(ExcerptBox.Text) ? null : ExcerptBox.Text.Trim();

        if ((LocationBox.SelectedItem as ComboBoxItem)?.Tag is MapLocationRef loc)
        {
            ev.MapId = loc.MapId;
            ev.MarkerId = loc.MarkerId;
        }
        else
        {
            ev.MapId = null;
            ev.MarkerId = null;
        }

        ev.CharacterIds = CharactersCheckPanel.Children
            .OfType<CheckBox>()
            .Where(cb => cb.IsChecked == true && cb.Tag is Guid)
            .Select(cb => (Guid)cb.Tag!)
            .ToList();

        bool saved = saveRequested();
        StatusText.Text = T("Tl.Saved");
        RefreshReferenceCombos();
        ReloadEvents(ev.Id);
        return saved;
    }

    public CharacterStateChange? AddCharacterChangeFromInputs()
    {
        if (SelectedEvent is not { } ev) return null;
        if ((EvoCharBox.SelectedItem as ComboBoxItem)?.Tag is not Guid charId)
        {
            StatusText.Text = T("Evo.NeedCharacter");
            return null;
        }

        var change = new CharacterStateChange
        {
            CharacterId = charId,
            TimelineEventId = ev.Id,
            ChapterId = ev.ChapterId,
            VolumeId = ev.VolumeId,
            StageLabel = EvoStageBox.Text.Trim(),
            FactionOverride = string.IsNullOrWhiteSpace(EvoFactionBox.Text) ? null : EvoFactionBox.Text.Trim(),
            StatusSummary = EvoSummaryBox.Text.Trim(),
            IsDeceased = EvoDeceasedCheck.IsChecked == true
        };
        TimelineEvolutionModel.AddCharacterChange(book, change);
        EvoStageBox.Clear();
        EvoFactionBox.Clear();
        EvoSummaryBox.Clear();
        EvoDeceasedCheck.IsChecked = false;
        saveRequested();
        ReloadEvolutionLists(ev);
        ReloadEvents(ev.Id);
        return change;
    }

    private void RemoveSelectedCharacterChange()
    {
        if (SelectedEvent is not { } ev) return;
        if (CharChangesList.SelectedIndex < 0 || CharChangesList.SelectedIndex >= currentCharChanges.Count) return;
        TimelineEvolutionModel.RemoveCharacterChange(book, currentCharChanges[CharChangesList.SelectedIndex].Id);
        saveRequested();
        ReloadEvolutionLists(ev);
        ReloadEvents(ev.Id);
    }

    public RelationStageChange? AddRelationChangeFromInputs()
    {
        if (SelectedEvent is not { } ev) return null;
        if ((EvoSrcBox.SelectedItem as ComboBoxItem)?.Tag is not Guid srcId ||
            (EvoDstBox.SelectedItem as ComboBoxItem)?.Tag is not Guid dstId)
        {
            StatusText.Text = T("Evo.NeedCharacter");
            return null;
        }

        var change = new RelationStageChange
        {
            SourceCharacterId = srcId,
            TargetCharacterId = dstId,
            TimelineEventId = ev.Id,
            ChapterId = ev.ChapterId,
            VolumeId = ev.VolumeId,
            Label = EvoRelLabelBox.Text.Trim(),
            Category = (EvoRelCategoryBox.SelectedItem as ComboBoxItem)?.Tag is RelationCategory c ? c : RelationCategory.Neutral,
            Strength = (EvoRelStrengthBox.SelectedItem as ComboBoxItem)?.Tag is RelationStrength s ? s : RelationStrength.Medium,
            Note = EvoRelNoteBox.Text.Trim(),
            Ended = EvoRelEndedCheck.IsChecked == true
        };
        TimelineEvolutionModel.AddRelationChange(book, change);
        EvoRelLabelBox.Clear();
        EvoRelNoteBox.Clear();
        EvoRelEndedCheck.IsChecked = false;
        saveRequested();
        ReloadEvolutionLists(ev);
        ReloadEvents(ev.Id);
        return change;
    }

    private void RemoveSelectedRelationChange()
    {
        if (SelectedEvent is not { } ev) return;
        if (RelChangesList.SelectedIndex < 0 || RelChangesList.SelectedIndex >= currentRelChanges.Count) return;
        TimelineEvolutionModel.RemoveRelationChange(book, currentRelChanges[RelChangesList.SelectedIndex].Id);
        saveRequested();
        ReloadEvolutionLists(ev);
        ReloadEvents(ev.Id);
    }

    private void LoadSelectedDetail()
    {
        TimelineEvent? ev = SelectedEvent;
        bool hasSel = ev != null;
        rightTabs.Visibility = hasSel ? Visibility.Visible : Visibility.Collapsed;
        noSelectionText.Visibility = hasSel ? Visibility.Collapsed : Visibility.Visible;
        moveUpButton.IsEnabled = hasSel;
        moveDownButton.IsEnabled = hasSel;
        deleteEventButton.IsEnabled = hasSel;
        replayGraphButton.IsEnabled = hasSel && openGraphAtEvent != null;
        if (ev == null) return;

        loadingDetail = true;
        try
        {
            EraBox.Text = ev.Era ?? "";
            DateLabelBox.Text = ev.DateLabel ?? "";
            TitleBox.Text = ev.Title ?? "";
            SummaryBox.Text = ev.Summary ?? "";
            ExcerptBox.Text = ev.ChapterExcerpt ?? "";

            int chIdx = ChapterBox.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => Equals(i.Tag, ev.ChapterId));
            ChapterBox.SelectedIndex = Math.Max(0, chIdx);
            jumpChapterButton.IsEnabled = ev.ChapterId != null && jumpToChapter != null;

            int locIdx = LocationBox.Items.Cast<ComboBoxItem>().ToList().FindIndex(i =>
                i.Tag is MapLocationRef loc && loc.MarkerId == ev.MarkerId);
            LocationBox.SelectedIndex = Math.Max(0, locIdx);
            jumpMapButton.IsEnabled = ev.MapId != null && ev.MarkerId != null && jumpToMapMarker != null;

            CharactersCheckPanel.Children.Clear();
            foreach (KbCard card in CharacterModel.Characters(book))
            {
                CharactersCheckPanel.Children.Add(new CheckBox
                {
                    Content = card.Title,
                    Tag = card.Id,
                    IsChecked = ev.CharacterIds.Contains(card.Id),
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }

            ReloadEvolutionLists(ev);
        }
        finally
        {
            loadingDetail = false;
        }
    }

    private void ReloadEvolutionLists(TimelineEvent ev)
    {
        var nameById = CharacterModel.Characters(book).ToDictionary(c => c.Id, c => c.Title);

        currentCharChanges = book.Timeline?.CharacterEvolutions
            .Where(c => c.TimelineEventId == ev.Id)
            .ToList() ?? new List<CharacterStateChange>();
        CharChangesList.Items.Clear();
        foreach (CharacterStateChange c in currentCharChanges)
        {
            string name = nameById.GetValueOrDefault(c.CharacterId, "?");
            string dec = c.IsDeceased ? T("Evo.DeceasedTag") : "";
            CharChangesList.Items.Add(T("Evo.CharRowFormat", name, c.StageLabel, dec, c.StatusSummary));
        }

        currentRelChanges = book.Timeline?.RelationEvolutions
            .Where(r => r.TimelineEventId == ev.Id)
            .ToList() ?? new List<RelationStageChange>();
        RelChangesList.Items.Clear();
        foreach (RelationStageChange r in currentRelChanges)
        {
            string src = nameById.GetValueOrDefault(r.SourceCharacterId, "?");
            string dst = nameById.GetValueOrDefault(r.TargetCharacterId, "?");
            string ended = r.Ended ? T("Evo.EndedTag") : "";
            RelChangesList.Items.Add(T("Evo.RelRowFormat", src, dst, r.Label, ended));
        }
    }

    private void JumpSelectedToChapter()
    {
        if (SelectedEvent is not { ChapterId: { } cid } ev) return;
        jumpToChapter?.Invoke(cid, ev.ChapterExcerpt, ev.Id);
    }

    private void JumpSelectedToMap()
    {
        if (SelectedEvent is not { MapId: { } mapId, MarkerId: { } markerId }) return;
        jumpToMapMarker?.Invoke(mapId, markerId);
    }

    private void ReplaySelectedInGraph()
    {
        if (SelectedEvent is not { } ev) return;
        openGraphAtEvent?.Invoke(ev.Id);
    }

    public void ApplyLanguage()
    {
        Title = $"{T("Tl.WindowTitle")} — {book.Title}";
        SearchBox.ToolTip = T("Tl.SearchPlaceholder");
        clearFilterButton.Content = T("Tl.ClearFilter");
        newEventButton.Content = T("Tl.NewEvent");
        moveUpButton.Content = T("Tl.MoveUp");
        moveDownButton.Content = T("Tl.MoveDown");
        deleteEventButton.Content = T("Tl.DeleteEvent");
        replayGraphButton.Content = T("Tl.ReplayInGraph");
        emptyHint.Text = T("Tl.EmptyHint");
        noSelectionText.Text = T("Tl.NoSelection");
        tabDetail.Header = T("Tl.TabDetail");
        tabEvolution.Header = T("Tl.TabEvolution");
        eraLabel.Text = T("Tl.EraLabel");
        dateLabel.Text = T("Tl.DateLabel");
        titleLabel.Text = T("Tl.TitleLabel");
        summaryLabel.Text = T("Tl.SummaryLabel");
        chapterLabel.Text = T("Tl.ChapterLabel");
        excerptLabel.Text = T("Tl.ExcerptLabel");
        locationLabel.Text = T("Tl.LocationLabel");
        charsLabel.Text = T("Tl.CharactersLabel");
        saveEventButton.Content = T("Tl.SaveEvent");
        jumpChapterButton.Content = T("Tl.JumpToChapter");
        jumpMapButton.Content = T("Tl.JumpToMap");
        charEvoHeading.Text = T("Evo.CharacterHeading");
        relEvoHeading.Text = T("Evo.RelationHeading");
        EvoStageBox.ToolTip = T("Evo.CharStagePlaceholder");
        EvoFactionBox.ToolTip = T("Evo.CharFactionPlaceholder");
        EvoSummaryBox.ToolTip = T("Evo.CharSummaryPlaceholder");
        EvoDeceasedCheck.Content = T("Evo.Deceased");
        addCharChangeButton.Content = T("Evo.AddCharChange");
        removeCharChangeButton.Content = T("Evo.DeleteItem");
        EvoRelLabelBox.ToolTip = T("Evo.RelLabelPlaceholder");
        EvoRelNoteBox.ToolTip = T("Evo.RelNotePlaceholder");
        EvoRelEndedCheck.Content = T("Evo.RelEnded");
        addRelChangeButton.Content = T("Evo.AddRelChange");
        removeRelChangeButton.Content = T("Evo.DeleteItem");
        RefreshReferenceCombos();
        ReloadEvents(SelectedEvent?.Id);
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
