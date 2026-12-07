using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Novelsoul;

/// <summary>
/// Non-modal per-book review inbox for AI-extracted character, relation, and Codex suggestions.
/// Supports single-chapter extraction, chapter-range batch extraction (progress, pause/resume/cancel),
/// jump-to-source provenance, per-item accept/edit-and-accept/ignore, batch accept, and multi-step undo.
/// </summary>
public sealed class AiReviewWindow : Window
{
    private sealed record FilterOption<T>(T? Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ChapterItem(Entry Entry, int Index)
    {
        public override string ToString() => $"{Index + 1}. {Entry.Title}";
    }

    private static readonly SolidColorBrush WindowBg = new(Color.FromRgb(0xF4, 0xF3, 0xEC));
    private static readonly SolidColorBrush SurfaceBg = new(Color.FromRgb(0xFA, 0xF9, 0xF4));
    private static readonly SolidColorBrush CardBg = new(Color.FromRgb(0xFF, 0xFD, 0xF8));
    private static readonly SolidColorBrush CardHighlightBg = new(Color.FromRgb(0xF0, 0xF7, 0xF2));
    private static readonly SolidColorBrush LineBrush = new(Color.FromRgb(0xD8, 0xDC, 0xD2));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x58, 0x63, 0x5A));
    private static readonly SolidColorBrush AccentBrush = new(Color.FromRgb(0x2E, 0x5A, 0x44));
    private static readonly SolidColorBrush DangerBrush = new(Color.FromRgb(0xB8, 0x3B, 0x3B));
    private static readonly SolidColorBrush WarnBrush = new(Color.FromRgb(0x9A, 0x6B, 0x1F));

    private readonly Book book;
    private readonly AiBookLoreSession session;
    private readonly Func<OllamaClient> getClient;
    private readonly Func<AiSettings> getSettings;
    private readonly Func<Entry?> getCurrentChapter;

    private readonly Button extractCurrentButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 4) };
    private readonly TextBlock fromChapterLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox fromChapterCombo = new() { Width = 170, Margin = new Thickness(0, 0, 8, 4) };
    private readonly TextBlock toChapterLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox toChapterCombo = new() { Width = 170, Margin = new Thickness(0, 0, 8, 4) };
    private readonly Button startBatchButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 4) };
    private readonly Button pauseResumeButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 4), IsEnabled = false };
    private readonly Button cancelJobButton = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 4), IsEnabled = false };

    private readonly ProgressBar progressBar = new() { Height = 8, Minimum = 0, Maximum = 1, Value = 0, Margin = new Thickness(0, 4, 0, 2) };
    private readonly TextBlock progressText = new() { FontSize = 11.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };

    private readonly TextBlock kindFilterLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox kindFilterCombo = new() { Width = 120, Margin = new Thickness(0, 0, 10, 4) };
    private readonly TextBlock statusFilterLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 4), Foreground = MutedBrush };
    private readonly ComboBox statusFilterCombo = new() { Width = 110, Margin = new Thickness(0, 0, 12, 4) };

    private readonly CheckBox selectAllCheck = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 4) };
    private readonly Button acceptSelectedButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button acceptAllButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button undoLastButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button clearResolvedButton = new() { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 0, 4) };

    private readonly ScrollViewer listScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly StackPanel suggestionsPanel = new() { Margin = new Thickness(2) };
    private readonly TextBlock feedbackText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    private readonly Dictionary<Guid, Border> cardElementsById = new();
    private Guid? focusedSuggestionId;
    private bool suppressFilterEvents;
    private bool suppressSelectAll;
    private AiSuggestionKind? selectedKindFilter;
    private AiSuggestionStatus? selectedStatusFilter = AiSuggestionStatus.Pending;

    public AiReviewWindow(
        Book book,
        AiBookLoreSession session,
        Func<OllamaClient> getClient,
        Func<AiSettings> getSettings,
        Func<Entry?> getCurrentChapter)
    {
        this.book = book;
        this.session = session;
        this.getClient = getClient;
        this.getSettings = getSettings;
        this.getCurrentChapter = getCurrentChapter;

        Width = 940;
        Height = 660;
        MinWidth = 720;
        MinHeight = 480;
        Background = WindowBg;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // extraction toolbar + progress
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // filter & batch actions
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // suggestion list
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // feedback

        // Row 0: Extraction toolbar & progress
        var extractCard = new Border
        {
            Background = CardBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var extractStack = new StackPanel();
        var extractRow = new WrapPanel { Orientation = Orientation.Horizontal };
        extractCurrentButton.Click += async (_, _) => await StartExtractCurrentChapterAsync();
        startBatchButton.Click += async (_, _) => await StartBatchExtractionAsync();
        pauseResumeButton.Click += (_, _) => PauseOrResumeExtraction();
        cancelJobButton.Click += (_, _) => CancelExtraction();

        extractRow.Children.Add(extractCurrentButton);
        extractRow.Children.Add(fromChapterLabel);
        extractRow.Children.Add(fromChapterCombo);
        extractRow.Children.Add(toChapterLabel);
        extractRow.Children.Add(toChapterCombo);
        extractRow.Children.Add(startBatchButton);
        extractRow.Children.Add(pauseResumeButton);
        extractRow.Children.Add(cancelJobButton);

        extractStack.Children.Add(extractRow);
        extractStack.Children.Add(progressBar);
        extractStack.Children.Add(progressText);
        extractCard.Child = extractStack;
        Grid.SetRow(extractCard, 0);
        root.Children.Add(extractCard);

        // Row 1: Filters & Batch actions
        var actionBar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        kindFilterCombo.SelectionChanged += (_, _) =>
        {
            if (suppressFilterEvents) return;
            if (kindFilterCombo.SelectedItem is FilterOption<AiSuggestionKind?> opt)
                selectedKindFilter = opt.Value;
            RefreshSuggestionsList();
        };
        statusFilterCombo.SelectionChanged += (_, _) =>
        {
            if (suppressFilterEvents) return;
            if (statusFilterCombo.SelectedItem is FilterOption<AiSuggestionStatus?> opt)
                selectedStatusFilter = opt.Value;
            RefreshSuggestionsList();
        };
        selectAllCheck.Checked += (_, _) => ToggleSelectAllPending(true);
        selectAllCheck.Unchecked += (_, _) => ToggleSelectAllPending(false);
        acceptSelectedButton.Click += (_, _) => ApplySelectedSuggestions();
        acceptAllButton.Click += (_, _) => ApplyAllPendingSuggestions();
        undoLastButton.Click += (_, _) => UndoLastApply();
        clearResolvedButton.Click += (_, _) => ClearResolvedSuggestions();

        actionBar.Children.Add(kindFilterLabel);
        actionBar.Children.Add(kindFilterCombo);
        actionBar.Children.Add(statusFilterLabel);
        actionBar.Children.Add(statusFilterCombo);
        actionBar.Children.Add(selectAllCheck);
        actionBar.Children.Add(acceptSelectedButton);
        actionBar.Children.Add(acceptAllButton);
        actionBar.Children.Add(undoLastButton);
        actionBar.Children.Add(clearResolvedButton);
        Grid.SetRow(actionBar, 1);
        root.Children.Add(actionBar);

        // Row 2: Suggestions list
        var listBorder = new Border
        {
            Background = SurfaceBg,
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8)
        };
        listScroll.Content = suggestionsPanel;
        listBorder.Child = listScroll;
        Grid.SetRow(listBorder, 2);
        root.Children.Add(listBorder);

        // Row 3: Feedback
        Grid.SetRow(feedbackText, 3);
        root.Children.Add(feedbackText);

        Content = root;

        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            Localization.Changed -= OnLanguageChanged;
        };

        SyncChaptersFromBook();
        ApplyLanguage();
        RefreshView();
    }

    public Guid BookId => book.Id;
    public AiBookLoreSession Session => session;
    public Button ExtractCurrentButton => extractCurrentButton;
    public ComboBox FromChapterCombo => fromChapterCombo;
    public ComboBox ToChapterCombo => toChapterCombo;
    public Button StartBatchButton => startBatchButton;
    public ProgressBar BatchProgressBar => progressBar;
    public TextBlock ProgressStatusText => progressText;
    public Button PauseResumeButton => pauseResumeButton;
    public Button CancelJobButton => cancelJobButton;
    public ComboBox KindFilterCombo => kindFilterCombo;
    public ComboBox StatusFilterCombo => statusFilterCombo;
    public CheckBox SelectAllCheck => selectAllCheck;
    public Button AcceptSelectedButton => acceptSelectedButton;
    public Button AcceptAllPendingButton => acceptAllButton;
    public Button UndoLastApplyButton => undoLastButton;
    public Button ClearResolvedButton => clearResolvedButton;
    public StackPanel SuggestionsPanel => suggestionsPanel;
    public TextBlock FeedbackText => feedbackText;
    public bool IsExtracting => session.ActiveJob?.IsRunning == true;
    public bool IsPaused => session.ActiveJob?.IsPaused == true;

    public Func<string?>? SaveBookRequested { get; set; }
    public Action? BookLoreChanged { get; set; }
    public Action<Guid, AiLoreSuggestion>? JumpToSourceRequested { get; set; }
    public Action<AiSuggestionEditDialog>? ConfigureEditDialog { get; set; }

    public void SyncChaptersFromBook()
    {
        List<ChapterItem> chapters = book.Entries
            .Where(e => e.Kind == "章节")
            .Select((e, idx) => new ChapterItem(e, idx))
            .ToList();

        Guid? prevFrom = (fromChapterCombo.SelectedItem as ChapterItem)?.Entry.Id;
        Guid? prevTo = (toChapterCombo.SelectedItem as ChapterItem)?.Entry.Id;

        fromChapterCombo.ItemsSource = chapters;
        toChapterCombo.ItemsSource = chapters;

        if (chapters.Count > 0)
        {
            fromChapterCombo.SelectedItem = chapters.FirstOrDefault(c => c.Entry.Id == prevFrom) ?? chapters[0];
            toChapterCombo.SelectedItem = chapters.FirstOrDefault(c => c.Entry.Id == prevTo) ?? chapters[^1];
        }
        else
        {
            fromChapterCombo.SelectedIndex = -1;
            toChapterCombo.SelectedIndex = -1;
        }
    }

    public Task StartExtractCurrentChapterAsync()
    {
        if (IsExtracting) return Task.CompletedTask;
        Entry? current = getCurrentChapter?.Invoke();
        if (current == null || current.Kind != "章节" || book.Entries.All(e => e.Id != current.Id))
        {
            ShowFeedback(T("AiRev.NoCurrentChapter"), isError: true);
            return Task.CompletedTask;
        }
        return RunExtractionRangeAsync(new[] { current });
    }

    public Task StartBatchExtractionAsync()
    {
        if (IsExtracting) return Task.CompletedTask;
        List<Entry> allChapters = book.Entries.Where(e => e.Kind == "章节").ToList();
        if (allChapters.Count == 0)
        {
            ShowFeedback(T("AiRev.NoChapters"), isError: true);
            return Task.CompletedTask;
        }

        int fromIdx = Math.Clamp(fromChapterCombo.SelectedIndex, 0, allChapters.Count - 1);
        int toIdx = Math.Clamp(toChapterCombo.SelectedIndex, 0, allChapters.Count - 1);
        if (fromIdx > toIdx) (fromIdx, toIdx) = (toIdx, fromIdx);

        List<Entry> range = allChapters.GetRange(fromIdx, toIdx - fromIdx + 1);
        return RunExtractionRangeAsync(range);
    }

    public void PauseOrResumeExtraction()
    {
        AiBatchExtractionJob? job = session.ActiveJob;
        if (job == null || !job.IsRunning) return;
        if (job.IsPaused) job.Resume();
        else job.Pause();
        UpdateExtractionControls();
    }

    public void CancelExtraction()
    {
        session.CancelActiveJob();
        UpdateExtractionControls();
    }

    public void CloseAndCancel()
    {
        session.CancelActiveJob();
        Close();
    }

    public void FocusSuggestion(Guid suggestionId)
    {
        focusedSuggestionId = suggestionId;
        AiLoreSuggestion? match = session.Suggestions.FirstOrDefault(s => s.Id == suggestionId);
        if (match != null)
        {
            // Ensure current filters do not hide the focused suggestion.
            if (selectedKindFilter != null && selectedKindFilter != match.Kind)
                selectedKindFilter = null;
            if (selectedStatusFilter != null && selectedStatusFilter != match.Status)
                selectedStatusFilter = null;
            PopulateFilterCombos();
        }
        RefreshSuggestionsList();
        if (cardElementsById.TryGetValue(suggestionId, out Border? card))
            card.BringIntoView();
    }

    public void RefreshView()
    {
        UpdateExtractionControls();
        RefreshSuggestionsList();
        UpdateBatchButtons();
    }

    private async Task RunExtractionRangeAsync(IReadOnlyList<Entry> chapters)
    {
        ClearFeedback();
        var job = new AiBatchExtractionJob();
        session.ActiveJob = job;

        progressBar.Minimum = 0;
        progressBar.Maximum = Math.Max(1, chapters.Count);
        progressBar.Value = 0;
        UpdateExtractionControls();

        try
        {
            AiBatchProgress finalProgress = await job.RunAsync(
                getClient(),
                getSettings(),
                book,
                session,
                chapters,
                prog => Dispatcher.Invoke(() => ApplyProgressToUi(prog)));

            ApplyProgressToUi(finalProgress);
            if (finalProgress.FatalErrorKind != AiErrorKind.None && !finalProgress.IsCanceled)
                ShowFeedback(finalProgress.Message ?? "", isError: true);
            else if (!string.IsNullOrWhiteSpace(finalProgress.Message))
                ShowFeedback(finalProgress.Message, isError: false);
        }
        finally
        {
            if (ReferenceEquals(session.ActiveJob, job))
                session.ActiveJob = null;
            UpdateExtractionControls();
            RefreshSuggestionsList();
            UpdateBatchButtons();
            BookLoreChanged?.Invoke();
        }
    }

    private void ApplyProgressToUi(AiBatchProgress progress)
    {
        progressBar.Maximum = Math.Max(1, progress.TotalChapters);
        progressBar.Value = Math.Clamp(progress.CompletedChapters, 0, progressBar.Maximum);
        progressText.Text = progress.Message ?? T("AiRev.Prog.Idle", session.PendingCount);
        UpdateExtractionControls();
        RefreshSuggestionsList();
        UpdateBatchButtons();
    }

    private void UpdateExtractionControls()
    {
        bool running = IsExtracting;
        bool paused = IsPaused;
        extractCurrentButton.IsEnabled = !running;
        startBatchButton.IsEnabled = !running;
        fromChapterCombo.IsEnabled = !running;
        toChapterCombo.IsEnabled = !running;
        pauseResumeButton.IsEnabled = running;
        pauseResumeButton.Content = T(paused ? "AiRev.Resume" : "AiRev.Pause");
        AutomationProperties.SetName(pauseResumeButton, T(paused ? "AiRev.Resume" : "AiRev.Pause"));
        cancelJobButton.IsEnabled = running;

        if (!running && string.IsNullOrWhiteSpace(progressText.Text))
            progressText.Text = T("AiRev.Prog.Idle", session.PendingCount);
    }

    private void UpdateBatchButtons()
    {
        int pendingCount = session.PendingCount;
        int selectedPendingCount = session.Suggestions.Count(s => s.Status == AiSuggestionStatus.Pending && s.IsSelected);
        int resolvedCount = session.Suggestions.Count(s => s.Status != AiSuggestionStatus.Pending);

        acceptSelectedButton.IsEnabled = selectedPendingCount > 0;
        acceptAllButton.IsEnabled = pendingCount > 0;
        clearResolvedButton.IsEnabled = resolvedCount > 0;

        undoLastButton.IsEnabled = session.CanUndo;
        string undoLabel = session.CanUndo ? T("AiRev.UndoLastCount", session.UndoCount) : T("AiRev.UndoLast");
        undoLastButton.Content = undoLabel;
        AutomationProperties.SetName(undoLastButton, undoLabel);

        suppressSelectAll = true;
        try
        {
            selectAllCheck.IsEnabled = pendingCount > 0;
            selectAllCheck.IsChecked = pendingCount > 0 && selectedPendingCount == pendingCount;
        }
        finally
        {
            suppressSelectAll = false;
        }
    }

    private void ToggleSelectAllPending(bool selectAll)
    {
        if (suppressSelectAll) return;
        foreach (AiLoreSuggestion s in session.Suggestions)
        {
            if (s.Status == AiSuggestionStatus.Pending)
                s.IsSelected = selectAll;
        }
        RefreshSuggestionsList();
        UpdateBatchButtons();
    }

    private void ApplySingleSuggestion(AiLoreSuggestion suggestion)
    {
        if (AiLoreApplier.ApplySuggestions(book, session, new[] { suggestion }, SaveBookRequested, out int count, out string? error))
        {
            ShowFeedback(T("AiRev.Apply.Done", count), isError: false);
            RefreshView();
            BookLoreChanged?.Invoke();
        }
        else
        {
            ShowFeedback(T("AiRev.Apply.SaveFailed", error ?? ""), isError: true);
        }
    }

    private void EditAndAcceptSuggestion(AiLoreSuggestion suggestion)
    {
        var dialog = new AiSuggestionEditDialog(book, suggestion) { Owner = this };
        if (ConfigureEditDialog != null)
            dialog.Loaded += (_, _) => ConfigureEditDialog(dialog);

        bool accepted = dialog.ShowDialog() == true || dialog.Confirmed;
        if (!accepted) return;

        dialog.ApplyEditsTo(suggestion);
        ApplySingleSuggestion(suggestion);
    }

    private void IgnoreSuggestion(AiLoreSuggestion suggestion)
    {
        suggestion.Status = AiSuggestionStatus.Ignored;
        suggestion.IsSelected = false;
        RefreshView();
        BookLoreChanged?.Invoke();
    }

    private void ApplySelectedSuggestions()
    {
        List<AiLoreSuggestion> selected = session.Suggestions
            .Where(s => s.Status == AiSuggestionStatus.Pending && s.IsSelected)
            .ToList();
        if (selected.Count == 0)
        {
            ShowFeedback(T("AiRev.Apply.NoneSelected"), isError: true);
            return;
        }
        if (AiLoreApplier.ApplySuggestions(book, session, selected, SaveBookRequested, out int count, out string? error))
        {
            ShowFeedback(T("AiRev.Apply.Done", count), isError: false);
            RefreshView();
            BookLoreChanged?.Invoke();
        }
        else
        {
            ShowFeedback(T("AiRev.Apply.SaveFailed", error ?? ""), isError: true);
        }
    }

    private void ApplyAllPendingSuggestions()
    {
        List<AiLoreSuggestion> allPending = session.Suggestions
            .Where(s => s.Status == AiSuggestionStatus.Pending)
            .ToList();
        if (allPending.Count == 0)
        {
            ShowFeedback(T("AiRev.Apply.NoneSelected"), isError: true);
            return;
        }
        if (AiLoreApplier.ApplySuggestions(book, session, allPending, SaveBookRequested, out int count, out string? error))
        {
            ShowFeedback(T("AiRev.Apply.Done", count), isError: false);
            RefreshView();
            BookLoreChanged?.Invoke();
        }
        else
        {
            ShowFeedback(T("AiRev.Apply.SaveFailed", error ?? ""), isError: true);
        }
    }

    private void UndoLastApply()
    {
        if (AiLoreApplier.UndoLastApply(book, session, SaveBookRequested, out int restoredCount, out string? error))
        {
            ShowFeedback(T("AiRev.Undo.Done", restoredCount), isError: false);
            RefreshView();
            BookLoreChanged?.Invoke();
        }
        else
        {
            ShowFeedback(T("AiRev.Undo.Failed", error ?? ""), isError: true);
        }
    }

    private void ClearResolvedSuggestions()
    {
        session.ClearResolved();
        RefreshView();
        BookLoreChanged?.Invoke();
    }

    private void RefreshSuggestionsList()
    {
        suggestionsPanel.Children.Clear();
        cardElementsById.Clear();

        if (session.Suggestions.Count == 0)
        {
            suggestionsPanel.Children.Add(new TextBlock
            {
                Text = T("AiRev.EmptyNoSuggestions"),
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 14, 8, 14)
            });
            return;
        }

        List<AiLoreSuggestion> filtered = session.Suggestions
            .Where(s => (selectedKindFilter == null || s.Kind == selectedKindFilter.Value) &&
                        (selectedStatusFilter == null || s.Status == selectedStatusFilter.Value))
            .ToList();

        if (filtered.Count == 0)
        {
            suggestionsPanel.Children.Add(new TextBlock
            {
                Text = T("AiRev.EmptyFiltered"),
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 14, 8, 14)
            });
            return;
        }

        foreach (AiLoreSuggestion item in filtered)
        {
            Border card = BuildSuggestionCard(item);
            cardElementsById[item.Id] = card;
            suggestionsPanel.Children.Add(card);
        }
    }

    private Border BuildSuggestionCard(AiLoreSuggestion item)
    {
        bool isFocused = focusedSuggestionId == item.Id;
        var card = new Border
        {
            Background = isFocused ? CardHighlightBg : CardBg,
            BorderBrush = isFocused ? AccentBrush : LineBrush,
            BorderThickness = new Thickness(isFocused ? 1.5 : 1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8),
            DataContext = item
        };

        var stack = new StackPanel();

        // Header row: checkbox + kind pill + title + status pill + actions
        var header = new DockPanel { LastChildFill = true };

        var actionsPanel = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (item.Status == AiSuggestionStatus.Pending)
        {
            var acceptBtn = new Button
            {
                Content = T("AiRev.Card.Accept"),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Tag = "AcceptSuggestion",
                DataContext = item
            };
            acceptBtn.Click += (_, _) => ApplySingleSuggestion(item);

            var editBtn = new Button
            {
                Content = T("AiRev.Card.EditAccept"),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Tag = "EditAndAcceptSuggestion",
                DataContext = item
            };
            editBtn.Click += (_, _) => EditAndAcceptSuggestion(item);

            var ignoreBtn = new Button
            {
                Content = T("AiRev.Card.Ignore"),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                Tag = "IgnoreSuggestion",
                DataContext = item
            };
            ignoreBtn.Click += (_, _) => IgnoreSuggestion(item);

            actionsPanel.Children.Add(acceptBtn);
            actionsPanel.Children.Add(editBtn);
            actionsPanel.Children.Add(ignoreBtn);
        }
        else
        {
            actionsPanel.Children.Add(MakePill(
                item.Status == AiSuggestionStatus.Applied ? T("AiRev.Status.Applied") : T("AiRev.Status.Ignored"),
                item.Status == AiSuggestionStatus.Applied ? Color.FromRgb(0xE6, 0xF3, 0xEA) : Color.FromRgb(0xED, 0xED, 0xEB),
                item.Status == AiSuggestionStatus.Applied ? AccentBrush : MutedBrush));
        }
        DockPanel.SetDock(actionsPanel, Dock.Right);
        header.Children.Add(actionsPanel);

        var leftHeader = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (item.Status == AiSuggestionStatus.Pending)
        {
            var check = new CheckBox
            {
                IsChecked = item.IsSelected,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Tag = "SelectSuggestion",
                DataContext = item
            };
            check.Checked += (_, _) => { item.IsSelected = true; UpdateBatchButtons(); };
            check.Unchecked += (_, _) => { item.IsSelected = false; UpdateBatchButtons(); };
            leftHeader.Children.Add(check);
        }

        leftHeader.Children.Add(MakeKindPill(item.Kind));
        leftHeader.Children.Add(new TextBlock
        {
            Text = item.DisplayTitle,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 6, 0)
        });
        header.Children.Add(leftHeader);
        stack.Children.Add(header);

        // Body details
        if (item.Kind == AiSuggestionKind.CharacterUpdate)
        {
            stack.Children.Add(new TextBlock
            {
                Text = T("AiRev.Card.IncrementalHint"),
                FontSize = 11,
                Foreground = AccentBrush,
                Margin = new Thickness(0, 4, 0, 2)
            });
        }

        string details = FormatSuggestionDetails(item);
        if (details.Length > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = details,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(0, 4, 0, 4)
            });
        }

        // Provenance row
        var sourceRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 3, 0, 0) };
        var jumpBtn = new Button
        {
            Content = T("AiRev.Card.JumpSource"),
            Padding = new Thickness(7, 2, 7, 2),
            FontSize = 11,
            Margin = new Thickness(8, 0, 0, 0),
            Tag = "JumpSource",
            DataContext = item
        };
        jumpBtn.Click += (_, _) => JumpToSourceRequested?.Invoke(item.Id, item);
        DockPanel.SetDock(jumpBtn, Dock.Right);
        sourceRow.Children.Add(jumpBtn);

        string excerptPreview = (item.Excerpt ?? "").Replace("\r\n", " ").Replace('\n', ' ').Trim();
        if (excerptPreview.Length > 80) excerptPreview = excerptPreview[..80] + "…";
        sourceRow.Children.Add(new TextBlock
        {
            Text = T("AiRev.Card.SourceFormat", item.ChapterTitle, excerptPreview),
            FontSize = 11,
            Foreground = MutedBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(sourceRow);

        card.Child = stack;
        return card;
    }

    private string FormatSuggestionDetails(AiLoreSuggestion item)
    {
        var lines = new List<string>();
        switch (item.Kind)
        {
            case AiSuggestionKind.NewCharacter:
            case AiSuggestionKind.CharacterUpdate:
                if (!string.IsNullOrWhiteSpace(item.Alias)) lines.Add($"{T("AiEdit.Alias")}：{item.Alias}");
                if (!string.IsNullOrWhiteSpace(item.Faction)) lines.Add($"{T("AiEdit.Faction")}：{item.Faction}");
                if (item.Tags.Count > 0) lines.Add($"{T("AiEdit.Tags")}：{string.Join("、", item.Tags)}");
                if (!string.IsNullOrWhiteSpace(item.Summary)) lines.Add($"{T("AiEdit.Summary")}：{item.Summary}");
                if (!string.IsNullOrWhiteSpace(item.Appearance)) lines.Add($"{T("AiEdit.Appearance")}：{item.Appearance}");
                if (!string.IsNullOrWhiteSpace(item.Personality)) lines.Add($"{T("AiEdit.Personality")}：{item.Personality}");
                if (!string.IsNullOrWhiteSpace(item.History)) lines.Add($"{T("AiEdit.History")}：{item.History}");
                break;
            case AiSuggestionKind.NewRelation:
                lines.Add($"{T("AiEdit.RelationCat")}：{CharacterModel.CategoryLabel(item.RelationCategory)} · {T("AiEdit.RelationStr")}：{CharacterModel.StrengthLabel(item.RelationStrength)}");
                if (!string.IsNullOrWhiteSpace(item.RelationNote))
                    lines.Add($"{T("AiEdit.RelationNote")}：{item.RelationNote}");
                break;
            case AiSuggestionKind.CodexEntry:
                lines.Add(T("AiRev.Card.TargetFolder", item.ResolveFolderDisplayName(book)));
                if (!string.IsNullOrWhiteSpace(item.CodexContent))
                    lines.Add(item.CodexContent);
                break;
        }
        return string.Join("\n", lines);
    }

    private static Border MakeKindPill(AiSuggestionKind kind) => kind switch
    {
        AiSuggestionKind.NewCharacter => MakePill(T("AiRev.Kind.NewCharacter"), Color.FromRgb(0xE6, 0xF3, 0xEA), AccentBrush),
        AiSuggestionKind.CharacterUpdate => MakePill(T("AiRev.Kind.CharacterUpdate"), Color.FromRgb(0xE8, 0xF1, 0xFA), new SolidColorBrush(Color.FromRgb(0x2B, 0x5E, 0x8E))),
        AiSuggestionKind.NewRelation => MakePill(T("AiRev.Kind.NewRelation"), Color.FromRgb(0xFB, 0xF1, 0xE2), WarnBrush),
        _ => MakePill(T("AiRev.Kind.CodexEntry"), Color.FromRgb(0xF1, 0xEC, 0xFA), new SolidColorBrush(Color.FromRgb(0x5E, 0x45, 0x8F)))
    };

    private static Border MakePill(string text, Color bg, Brush fg) => new()
    {
        Background = new SolidColorBrush(bg),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(6, 1, 6, 1),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = fg }
    };

    private void PopulateFilterCombos()
    {
        suppressFilterEvents = true;
        try
        {
            var kindOpts = new List<FilterOption<AiSuggestionKind?>>
            {
                new(null, T("AiRev.Filter.All")),
                new(AiSuggestionKind.NewCharacter, T("AiRev.Kind.NewCharacter")),
                new(AiSuggestionKind.CharacterUpdate, T("AiRev.Kind.CharacterUpdate")),
                new(AiSuggestionKind.NewRelation, T("AiRev.Kind.NewRelation")),
                new(AiSuggestionKind.CodexEntry, T("AiRev.Kind.CodexEntry"))
            };
            kindFilterCombo.ItemsSource = kindOpts;
            kindFilterCombo.SelectedItem = kindOpts.FirstOrDefault(o => o.Value == selectedKindFilter) ?? kindOpts[0];

            var statusOpts = new List<FilterOption<AiSuggestionStatus?>>
            {
                new(AiSuggestionStatus.Pending, T("AiRev.Status.Pending")),
                new(AiSuggestionStatus.Applied, T("AiRev.Status.Applied")),
                new(AiSuggestionStatus.Ignored, T("AiRev.Status.Ignored")),
                new(null, T("AiRev.Filter.All"))
            };
            statusFilterCombo.ItemsSource = statusOpts;
            statusFilterCombo.SelectedItem = statusOpts.FirstOrDefault(o => o.Value == selectedStatusFilter) ?? statusOpts[0];
        }
        finally
        {
            suppressFilterEvents = false;
        }
    }

    private void ShowFeedback(string message, bool isError)
    {
        feedbackText.Text = message;
        feedbackText.Foreground = isError ? DangerBrush : AccentBrush;
    }

    private void ClearFeedback()
    {
        feedbackText.Text = "";
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("AiRev.Title", book.Title);
        extractCurrentButton.Content = T("AiRev.ExtractCurrent");
        fromChapterLabel.Text = T("AiRev.FromChapter");
        toChapterLabel.Text = T("AiRev.ToChapter");
        startBatchButton.Content = T("AiRev.StartBatch");
        cancelJobButton.Content = T("AiRev.Cancel");
        kindFilterLabel.Text = T("AiRev.FilterKindLabel");
        statusFilterLabel.Text = T("AiRev.FilterStatusLabel");
        selectAllCheck.Content = T("AiRev.SelectAll");
        acceptSelectedButton.Content = T("AiRev.AcceptSelected");
        acceptAllButton.Content = T("AiRev.AcceptAll");
        clearResolvedButton.Content = T("AiRev.ClearResolved");

        AutomationProperties.SetName(extractCurrentButton, T("AiRev.ExtractCurrent"));
        AutomationProperties.SetName(startBatchButton, T("AiRev.StartBatch"));
        AutomationProperties.SetName(cancelJobButton, T("AiRev.Cancel"));
        AutomationProperties.SetName(acceptSelectedButton, T("AiRev.AcceptSelected"));
        AutomationProperties.SetName(acceptAllButton, T("AiRev.AcceptAll"));
        AutomationProperties.SetName(clearResolvedButton, T("AiRev.ClearResolved"));

        PopulateFilterCombos();
        if (!IsExtracting)
            progressText.Text = T("AiRev.Prog.Idle", session.PendingCount);
        RefreshView();
    }

    private static string T(string key, params object[] args) => Localization.T(key, args);
}

/// <summary>Modal dialog for editing one extracted lore suggestion before accepting it.</summary>
public sealed class AiSuggestionEditDialog : Window
{
    public sealed record FolderChoice(Guid? FolderId, string? SystemKey, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly AiSuggestionKind kind;

    public TextBox NameBox { get; } = new();
    public TextBox AliasBox { get; } = new();
    public TextBox FactionBox { get; } = new();
    public TextBox TagsBox { get; } = new();
    public TextBox SummaryBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 56, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public TextBox AppearanceBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 46, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public TextBox PersonalityBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 46, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public TextBox HistoryBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 56, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public TextBox SourceNameBox { get; } = new();
    public TextBox TargetNameBox { get; } = new();
    public TextBox RelationNameBox { get; } = new();
    public ComboBox RelationCategoryCombo { get; } = new();
    public ComboBox RelationStrengthCombo { get; } = new();
    public TextBox RelationNoteBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 56, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public TextBox CodexTitleBox { get; } = new();
    public ComboBox CodexFolderCombo { get; } = new();
    public TextBox CodexContentBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public TextBox ExcerptBox { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 44, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public Button ConfirmButton { get; } = new() { IsDefault = true, Padding = new Thickness(12, 4, 12, 4) };
    public bool Confirmed { get; private set; }

    private readonly TextBlock errorText = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0x3B, 0x3B)), FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };

    public AiSuggestionEditDialog(Book book, AiLoreSuggestion suggestion)
    {
        kind = suggestion.Kind;
        Title = Localization.T("AiEdit.Title");
        Width = 520;
        Height = kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate ? 610 : 470;
        MinWidth = 440;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF3, 0xEC));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;

        var root = new DockPanel { Margin = new Thickness(14) };

        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(errorText);
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        ConfirmButton.Content = Localization.T("AiEdit.Confirm");
        ConfirmButton.Click += (_, _) => ConfirmAndClose();
        var cancelBtn = new Button { Content = Localization.T("AiRev.Cancel"), IsCancel = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
        btnRow.Children.Add(ConfirmButton);
        btnRow.Children.Add(cancelBtn);
        footer.Children.Add(btnRow);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var form = new StackPanel();
        if (kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)
        {
            NameBox.Text = suggestion.CharacterName;
            AliasBox.Text = suggestion.Alias;
            FactionBox.Text = suggestion.Faction;
            TagsBox.Text = string.Join("、", suggestion.Tags);
            SummaryBox.Text = suggestion.Summary;
            AppearanceBox.Text = suggestion.Appearance;
            PersonalityBox.Text = suggestion.Personality;
            HistoryBox.Text = suggestion.History;

            AddRow(form, Localization.T("AiEdit.Name"), NameBox);
            AddRow(form, Localization.T("AiEdit.Alias"), AliasBox);
            AddRow(form, Localization.T("AiEdit.Faction"), FactionBox);
            AddRow(form, Localization.T("AiEdit.Tags"), TagsBox);
            AddRow(form, Localization.T("AiEdit.Summary"), SummaryBox);
            AddRow(form, Localization.T("AiEdit.Appearance"), AppearanceBox);
            AddRow(form, Localization.T("AiEdit.Personality"), PersonalityBox);
            AddRow(form, Localization.T("AiEdit.History"), HistoryBox);
        }
        else if (kind == AiSuggestionKind.NewRelation)
        {
            SourceNameBox.Text = suggestion.SourceName;
            TargetNameBox.Text = suggestion.TargetName;
            RelationNameBox.Text = suggestion.RelationName;
            RelationNoteBox.Text = suggestion.RelationNote;

            var catItems = Enum.GetValues<RelationCategory>()
                .Select(c => new KeyValuePair<RelationCategory, string>(c, CharacterModel.CategoryLabel(c)))
                .ToList();
            RelationCategoryCombo.ItemsSource = catItems;
            RelationCategoryCombo.DisplayMemberPath = "Value";
            RelationCategoryCombo.SelectedValuePath = "Key";
            RelationCategoryCombo.SelectedValue = suggestion.RelationCategory;

            var strItems = Enum.GetValues<RelationStrength>()
                .Select(s => new KeyValuePair<RelationStrength, string>(s, CharacterModel.StrengthLabel(s)))
                .ToList();
            RelationStrengthCombo.ItemsSource = strItems;
            RelationStrengthCombo.DisplayMemberPath = "Value";
            RelationStrengthCombo.SelectedValuePath = "Key";
            RelationStrengthCombo.SelectedValue = suggestion.RelationStrength;

            AddRow(form, Localization.T("AiEdit.SourceChar"), SourceNameBox);
            AddRow(form, Localization.T("AiEdit.TargetChar"), TargetNameBox);
            AddRow(form, Localization.T("AiEdit.RelationName"), RelationNameBox);
            AddRow(form, Localization.T("AiEdit.RelationCat"), RelationCategoryCombo);
            AddRow(form, Localization.T("AiEdit.RelationStr"), RelationStrengthCombo);
            AddRow(form, Localization.T("AiEdit.RelationNote"), RelationNoteBox);
        }
        else
        {
            CodexTitleBox.Text = suggestion.CodexTitle;
            CodexContentBox.Text = suggestion.CodexContent;

            List<FolderChoice> choices = BuildFolderChoices(book);
            CodexFolderCombo.ItemsSource = choices;
            FolderChoice? preselected = ResolvePreselectedFolderChoice(book, suggestion, choices);
            CodexFolderCombo.SelectedItem = preselected ?? choices.FirstOrDefault();

            AddRow(form, Localization.T("AiEdit.CodexTitle"), CodexTitleBox);
            AddRow(form, Localization.T("AiEdit.CodexFolder"), CodexFolderCombo);
            AddRow(form, Localization.T("AiEdit.CodexContent"), CodexContentBox);
        }

        ExcerptBox.Text = suggestion.Excerpt;
        AddRow(form, Localization.T("AiEdit.Excerpt"), ExcerptBox);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = form };
        root.Children.Add(scroll);
        Content = root;
    }

    public void ConfirmAndClose()
    {
        bool valid = kind switch
        {
            AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate => !string.IsNullOrWhiteSpace(NameBox.Text),
            AiSuggestionKind.NewRelation => !string.IsNullOrWhiteSpace(SourceNameBox.Text) &&
                                            !string.IsNullOrWhiteSpace(TargetNameBox.Text) &&
                                            !string.IsNullOrWhiteSpace(RelationNameBox.Text),
            AiSuggestionKind.CodexEntry => !string.IsNullOrWhiteSpace(CodexTitleBox.Text) &&
                                           !string.IsNullOrWhiteSpace(CodexContentBox.Text),
            _ => false
        };

        if (!valid)
        {
            errorText.Text = Localization.T("AiEdit.RequiredField");
            return;
        }

        Confirmed = true;
        try { DialogResult = true; } catch (InvalidOperationException) { Close(); }
    }

    public void ApplyEditsTo(AiLoreSuggestion target)
    {
        target.Excerpt = (ExcerptBox.Text ?? "").Trim();
        if (kind is AiSuggestionKind.NewCharacter or AiSuggestionKind.CharacterUpdate)
        {
            target.CharacterName = (NameBox.Text ?? "").Trim();
            target.Alias = (AliasBox.Text ?? "").Trim();
            target.Faction = (FactionBox.Text ?? "").Trim();
            target.Tags = CharacterModel.ParseTags(TagsBox.Text);
            target.Summary = (SummaryBox.Text ?? "").Trim();
            target.Appearance = (AppearanceBox.Text ?? "").Trim();
            target.Personality = (PersonalityBox.Text ?? "").Trim();
            target.History = (HistoryBox.Text ?? "").Trim();
        }
        else if (kind == AiSuggestionKind.NewRelation)
        {
            target.SourceName = (SourceNameBox.Text ?? "").Trim();
            target.TargetName = (TargetNameBox.Text ?? "").Trim();
            target.RelationName = (RelationNameBox.Text ?? "").Trim();
            if (RelationCategoryCombo.SelectedValue is RelationCategory cat)
                target.RelationCategory = cat;
            if (RelationStrengthCombo.SelectedValue is RelationStrength str)
                target.RelationStrength = str;
            target.RelationNote = (RelationNoteBox.Text ?? "").Trim();
        }
        else
        {
            target.CodexTitle = (CodexTitleBox.Text ?? "").Trim();
            target.CodexContent = (CodexContentBox.Text ?? "").Trim();
            if (CodexFolderCombo.SelectedItem is FolderChoice choice)
            {
                if (!string.IsNullOrWhiteSpace(choice.SystemKey))
                {
                    target.CustomFolderId = null;
                    target.RecommendedFolderKey = choice.SystemKey;
                }
                else
                {
                    target.CustomFolderId = choice.FolderId;
                }
            }
        }
    }

    internal static List<FolderChoice> BuildFolderChoices(Book book)
    {
        List<CodexFolder> folders = book.CodexFolders is { Count: > 0 }
            ? book.CodexFolders
            : CodexRules.CreateDefaultFolders();
        var result = new List<FolderChoice>();
        foreach ((CodexFolder folder, int depth) in CodexRules.FlattenTree(folders))
        {
            if (!CodexRules.CanAcceptMemos(folder)) continue;
            string indent = depth > 0 ? new string('　', depth) + "↳ " : "";
            Guid? id = string.Equals(folder.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal)
                ? null
                : folder.Id;
            result.Add(new FolderChoice(id, folder.SystemKey, indent + "📁 " + CodexRules.DisplayName(folder)));
        }
        return result;
    }

    private static FolderChoice? ResolvePreselectedFolderChoice(Book book, AiLoreSuggestion suggestion, List<FolderChoice> choices)
    {
        if (suggestion.CustomFolderId is { } cid)
            return choices.FirstOrDefault(c => c.FolderId == cid);
        string key = AiLoreSuggestion.NormalizeFolderKey(suggestion.RecommendedFolderKey);
        return choices.FirstOrDefault(c => string.Equals(c.SystemKey, key, StringComparison.Ordinal));
    }

    private static void AddRow(StackPanel parent, string label, UIElement control)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0x63, 0x5A)),
            Margin = new Thickness(0, 6, 0, 2)
        });
        parent.Children.Add(control);
    }
}

/// <summary>Modal dialog for archiving a selected AI reply into any chosen Codex folder.</summary>
public sealed class AiArchiveDialog : Window
{
    private readonly TextBlock errorText = new()
    {
        Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0x3B, 0x3B)),
        FontSize = 11.5,
        Margin = new Thickness(0, 4, 0, 0)
    };

    public TextBox TitleBox { get; } = new();
    public ComboBox FolderCombo { get; } = new();
    public TextBox ContentBox { get; } = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        Height = 160,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    public CheckBox AttachChapterCheck { get; } = new() { Margin = new Thickness(0, 8, 0, 0) };
    public Button ConfirmButton { get; } = new() { IsDefault = true, Padding = new Thickness(12, 4, 12, 4) };

    public bool Confirmed { get; private set; }
    public string ResultTitle => (TitleBox.Text ?? "").Trim();
    public string ResultContent => (ContentBox.Text ?? "").Trim();
    public Guid? ResultFolderId => (FolderCombo.SelectedItem as AiSuggestionEditDialog.FolderChoice)?.FolderId;
    public string? ResultFolderSystemKey => (FolderCombo.SelectedItem as AiSuggestionEditDialog.FolderChoice)?.SystemKey;
    public bool ResultAttachChapter => AttachChapterCheck.IsChecked == true;

    public AiArchiveDialog(Book book, string initialTitle, string initialContent, Entry? currentChapter)
    {
        Title = Localization.T("Ai.Archive.Title");
        Width = 500;
        Height = 430;
        MinWidth = 420;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF3, 0xEC));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 12.5;

        var root = new DockPanel { Margin = new Thickness(14) };

        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(errorText);
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        ConfirmButton.Content = Localization.T("Ai.Archive.Confirm");
        ConfirmButton.Click += (_, _) => ConfirmArchive();
        var cancelBtn = new Button { Content = Localization.T("AiRev.Cancel"), IsCancel = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
        btnRow.Children.Add(ConfirmButton);
        btnRow.Children.Add(cancelBtn);
        footer.Children.Add(btnRow);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var form = new StackPanel();
        TitleBox.Text = initialTitle;
        ContentBox.Text = initialContent;

        // Materialize default folders in the picker (Ideas is represented by FolderId == null)
        List<AiSuggestionEditDialog.FolderChoice> choices = AiSuggestionEditDialog.BuildFolderChoices(book);
        FolderCombo.ItemsSource = choices;
        FolderCombo.SelectedItem = choices.FirstOrDefault(c => c.FolderId == null) ?? choices.FirstOrDefault();

        AttachChapterCheck.Content = Localization.T("Ai.Archive.AttachChapter");
        AttachChapterCheck.IsEnabled = currentChapter != null;
        AttachChapterCheck.IsChecked = currentChapter != null;

        form.Children.Add(new TextBlock { Text = Localization.T("Ai.Archive.EntryTitle"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0x63, 0x5A)), Margin = new Thickness(0, 0, 0, 2) });
        form.Children.Add(TitleBox);
        form.Children.Add(new TextBlock { Text = Localization.T("Ai.Archive.FolderLabel"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0x63, 0x5A)), Margin = new Thickness(0, 8, 0, 2) });
        form.Children.Add(FolderCombo);
        form.Children.Add(new TextBlock { Text = Localization.T("Ai.Archive.ContentLabel"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0x63, 0x5A)), Margin = new Thickness(0, 8, 0, 2) });
        form.Children.Add(ContentBox);
        form.Children.Add(AttachChapterCheck);

        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = form });
        Content = root;
    }

    public void SelectFolderBySystemKey(Book book, string systemKey)
    {
        _ = book;
        if (FolderCombo.ItemsSource is IEnumerable<AiSuggestionEditDialog.FolderChoice> items)
        {
            FolderCombo.SelectedItem = items.FirstOrDefault(c => string.Equals(c.SystemKey, systemKey, StringComparison.Ordinal));
        }
    }

    public void SelectFolderById(Guid? folderId)
    {
        if (FolderCombo.ItemsSource is IEnumerable<AiSuggestionEditDialog.FolderChoice> items)
        {
            FolderCombo.SelectedItem = items.FirstOrDefault(c => c.FolderId == folderId);
        }
    }

    public void ConfirmArchive()
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            errorText.Text = Localization.T("Ai.Archive.TitleRequired");
            return;
        }
        if (string.IsNullOrWhiteSpace(ContentBox.Text))
        {
            errorText.Text = Localization.T("Ai.Archive.ContentRequired");
            return;
        }
        Confirmed = true;
        try { DialogResult = true; } catch (InvalidOperationException) { Close(); }
    }
}
