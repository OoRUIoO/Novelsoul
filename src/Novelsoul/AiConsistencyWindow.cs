using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static Novelsoul.Localization;

namespace Novelsoul;

public enum ConsistencyScopeMode
{
    CurrentChapter,
    ChapterRange,
    AllChapters
}

/// <summary>
/// Consistency Checker review window for one <see cref="Book"/>.
/// Runs segmented Ollama JSON Schema checks with pause/resume/cancel, filters issues by
/// severity/category, jumps to exact manuscript quotes, and exports or archives reports.
/// </summary>
public sealed class AiConsistencyWindow : Window
{
    private readonly Book book;
    private readonly Entry? currentChapter;
    private readonly OllamaClient client;
    private readonly Func<AiSettings> getSettings;

    private readonly TextBlock subtitleText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock scopeLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ComboBox scopeCombo = new() { MinWidth = 140, Height = 26 };
    private readonly ComboBox startChapterCombo = new() { MinWidth = 130, Height = 26, Margin = new Thickness(6, 0, 4, 0), Visibility = Visibility.Collapsed };
    private readonly ComboBox endChapterCombo = new() { MinWidth = 130, Height = 26, Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed };
    private readonly Button startButton = new() { Padding = new Thickness(12, 4, 12, 4), FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button pauseButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0), IsEnabled = false };
    private readonly Button cancelButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0), IsEnabled = false };

    private readonly ProgressBar progressBar = new() { Height = 6, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 6, 0, 4) };
    private readonly TextBlock statusText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };

    private readonly TextBlock sevFilterLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
    private readonly ComboBox sevFilterCombo = new() { MinWidth = 90, Height = 24, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock catFilterLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
    private readonly ComboBox catFilterCombo = new() { MinWidth = 110, Height = 24 };

    private readonly ListBox issueList = new() { BorderThickness = new Thickness(1), Padding = new Thickness(4) };
    private readonly TextBlock emptyText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12) };

    private readonly StackPanel detailPanel = new() { Margin = new Thickness(10) };
    private readonly TextBlock detailTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock detailMeta = new() { FontSize = 11.5, Margin = new Thickness(0, 3, 0, 8) };
    private readonly TextBlock detailExplanation = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Border quoteBox = new() { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock detailQuote = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock detailFact = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock detailSuggestion = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
    private readonly Button jumpButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button resolveButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button ignoreButton = new() { Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 4) };

    private readonly Button saveCodexButton = new() { Padding = new Thickness(12, 5, 12, 5), IsEnabled = false };
    private readonly Button exportTxtButton = new() { Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };

    private readonly List<AiConsistencyIssue> allIssues = new();
    private readonly List<AiConsistencyIssue> filteredIssues = new();
    private readonly List<Entry> bookChapters;

    private CancellationTokenSource? activeCts;
    private TaskCompletionSource<bool>? pauseTcs;
    private bool isRunning;
    private bool isPaused;

    public AiConsistencyWindow(
        Book book,
        Entry? currentChapter,
        OllamaClient client,
        Func<AiSettings> getSettings)
    {
        this.book = book ?? throw new ArgumentNullException(nameof(book));
        this.currentChapter = currentChapter;
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.getSettings = getSettings ?? throw new ArgumentNullException(nameof(getSettings));

        bookChapters = book.Entries.Where(e => e.Kind == "章节").ToList();

        Width = 980;
        Height = 660;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        subtitleText.Foreground = Theme("Muted");
        Grid.SetRow(subtitleText, 0);
        root.Children.Add(subtitleText);

        // Top controls
        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        PopulateCombos();
        scopeCombo.SelectionChanged += (_, _) => UpdateRangeVisibility();
        topBar.Children.Add(scopeLabel);
        topBar.Children.Add(scopeCombo);
        topBar.Children.Add(startChapterCombo);
        topBar.Children.Add(endChapterCombo);

        startButton.Click += async (_, _) => await StartCheckAsync();
        pauseButton.Click += (_, _) => TogglePause();
        cancelButton.Click += (_, _) => CancelActive();
        topBar.Children.Add(startButton);
        topBar.Children.Add(pauseButton);
        topBar.Children.Add(cancelButton);
        Grid.SetRow(topBar, 1);
        root.Children.Add(topBar);

        var progStack = new StackPanel();
        progStack.Children.Add(progressBar);
        statusText.Foreground = Theme("Muted");
        progStack.Children.Add(statusText);
        Grid.SetRow(progStack, 2);
        root.Children.Add(progStack);

        var filterBar = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
        sevFilterCombo.SelectionChanged += (_, _) => RefreshIssueList();
        catFilterCombo.SelectionChanged += (_, _) => RefreshIssueList();
        filterBar.Children.Add(sevFilterLabel);
        filterBar.Children.Add(sevFilterCombo);
        filterBar.Children.Add(catFilterLabel);
        filterBar.Children.Add(catFilterCombo);
        Grid.SetRow(filterBar, 3);
        root.Children.Add(filterBar);

        // Main split
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });

        var listHost = new Grid();
        issueList.BorderBrush = Theme("Line");
        issueList.Background = Brushes.White;
        issueList.SelectionChanged += (_, _) => ShowSelectedDetail();
        listHost.Children.Add(issueList);
        emptyText.Foreground = Theme("Muted");
        listHost.Children.Add(emptyText);
        Grid.SetColumn(listHost, 0);
        body.Children.Add(listHost);

        var detailBorder = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.White
        };
        var detailScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        detailMeta.Foreground = Theme("Muted");
        quoteBox.BorderBrush = Theme("Line");
        quoteBox.Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xF7, 0xF2));
        quoteBox.Child = detailQuote;

        jumpButton.Click += (_, _) => JumpSelected();
        resolveButton.Click += (_, _) => SetSelectedStatus(ConsistencyIssueStatus.Resolved);
        ignoreButton.Click += (_, _) => SetSelectedStatus(ConsistencyIssueStatus.Ignored);
        var detailActions = new WrapPanel();
        detailActions.Children.Add(jumpButton);
        detailActions.Children.Add(resolveButton);
        detailActions.Children.Add(ignoreButton);

        detailPanel.Children.Add(detailTitle);
        detailPanel.Children.Add(detailMeta);
        detailPanel.Children.Add(detailExplanation);
        detailPanel.Children.Add(quoteBox);
        detailPanel.Children.Add(detailFact);
        detailPanel.Children.Add(detailSuggestion);
        detailPanel.Children.Add(detailActions);
        detailPanel.Visibility = Visibility.Collapsed;
        detailScroll.Content = detailPanel;
        detailBorder.Child = detailScroll;
        Grid.SetColumn(detailBorder, 2);
        body.Children.Add(detailBorder);

        Grid.SetRow(body, 4);
        root.Children.Add(body);

        // Footer
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        saveCodexButton.Click += (_, _) => SaveReportToCodex();
        exportTxtButton.Click += (_, _) => ExportReportTxt();
        footer.Children.Add(saveCodexButton);
        footer.Children.Add(exportTxtButton);
        Grid.SetRow(footer, 5);
        root.Children.Add(footer);

        ApplyLanguage();
        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            Localization.Changed -= OnLanguageChanged;
            CancelActive();
        };
    }

    public Guid BookId => book.Id;
    public IReadOnlyList<AiConsistencyIssue> Issues => allIssues;
    public Button StartButton => startButton;
    public ComboBox ScopeCombo => scopeCombo;
    public ComboBox SeverityFilterCombo => sevFilterCombo;
    public ComboBox CategoryFilterCombo => catFilterCombo;
    public ListBox IssueList => issueList;

    /// <summary>Invoked when the user clicks Jump to Text on an issue.</summary>
    public Action<AiConsistencyIssue>? JumpToChapterRequested { get; set; }

    /// <summary>Invoked when the user archives the report to Codex.</summary>
    public Func<string, string, bool>? SaveReportToCodexRequested { get; set; }

    public void CloseAndCancel()
    {
        CancelActive();
        Close();
    }

    public async Task<AiConsistencyCheckResult?> StartCheckAsync()
    {
        if (isRunning) return null;
        List<Entry> targets = ResolveTargetChapters();
        if (targets.Count == 0) return null;

        CancelActive();
        activeCts = new CancellationTokenSource();
        CancellationToken ct = activeCts.Token;

        allIssues.Clear();
        RefreshIssueList();
        progressBar.Value = 0;
        SetRunning(true);

        var progress = new Progress<AiConsistencyProgress>(p =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                double pct = p.TotalChapters > 0 ? (double)p.CompletedChapters * 100.0 / p.TotalChapters : 0;
                progressBar.Value = Math.Clamp(pct, 0, 100);
                statusText.Foreground = Theme("Muted");
                statusText.Text = T("Ai22.Cons.Progress", Math.Min(p.CompletedChapters + 1, p.TotalChapters), p.TotalChapters, p.CurrentChapterTitle);
            });
        });

        try
        {
            AiConsistencyCheckResult res = await AiConsistencyChecker.CheckChaptersAsync(
                book,
                targets,
                client,
                getSettings(),
                progress,
                WaitIfPausedAsync,
                ct);

            allIssues.AddRange(res.Issues);
            RefreshIssueList();
            progressBar.Value = res.Success ? 100 : progressBar.Value;
            if (res.Success)
            {
                statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
                statusText.Text = T("Ai22.Cons.Done", res.CheckedChapters, res.Issues.Count);
            }
            else
            {
                statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
                statusText.Text = res.ErrorMessage;
            }
            return res;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            SetRunning(false);
        }
    }

    private Task WaitIfPausedAsync()
    {
        TaskCompletionSource<bool>? tcs = pauseTcs;
        return tcs == null ? Task.CompletedTask : tcs.Task;
    }

    private void TogglePause()
    {
        if (!isRunning) return;
        if (!isPaused)
        {
            isPaused = true;
            pauseTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pauseButton.Content = T("Ai22.Cons.ResumeBtn");
        }
        else
        {
            isPaused = false;
            pauseTcs?.TrySetResult(true);
            pauseTcs = null;
            pauseButton.Content = T("Ai22.Cons.PauseBtn");
        }
    }

    private void CancelActive()
    {
        isPaused = false;
        pauseTcs?.TrySetCanceled();
        pauseTcs = null;
        activeCts?.Cancel();
        activeCts?.Dispose();
        activeCts = null;
    }

    private List<Entry> ResolveTargetChapters()
    {
        ConsistencyScopeMode mode = (scopeCombo.SelectedItem as ComboBoxItem)?.Tag is ConsistencyScopeMode m
            ? m
            : ConsistencyScopeMode.CurrentChapter;

        if (mode == ConsistencyScopeMode.AllChapters)
            return bookChapters;

        if (mode == ConsistencyScopeMode.ChapterRange &&
            startChapterCombo.SelectedIndex >= 0 &&
            endChapterCombo.SelectedIndex >= 0)
        {
            int a = Math.Min(startChapterCombo.SelectedIndex, endChapterCombo.SelectedIndex);
            int b = Math.Max(startChapterCombo.SelectedIndex, endChapterCombo.SelectedIndex);
            return bookChapters.Skip(a).Take(b - a + 1).ToList();
        }

        if (currentChapter != null && currentChapter.Kind == "章节")
            return new List<Entry> { currentChapter };
        return bookChapters.Take(1).ToList();
    }

    private void RefreshIssueList()
    {
        ConsistencySeverity? sev = (sevFilterCombo.SelectedItem as ComboBoxItem)?.Tag as ConsistencySeverity?;
        ConsistencyCategory? cat = (catFilterCombo.SelectedItem as ComboBoxItem)?.Tag as ConsistencyCategory?;

        filteredIssues.Clear();
        foreach (AiConsistencyIssue issue in allIssues)
        {
            if (sev != null && issue.Severity != sev) continue;
            if (cat != null && issue.Category != cat) continue;
            filteredIssues.Add(issue);
        }

        issueList.Items.Clear();
        foreach (AiConsistencyIssue issue in filteredIssues)
        {
            string sevText = SeverityText(issue.Severity);
            string statusTag = issue.Status switch
            {
                ConsistencyIssueStatus.Resolved => $"[{T("Ai22.Cons.StatusResolved")}] ",
                ConsistencyIssueStatus.Ignored => $"[{T("Ai22.Cons.StatusIgnored")}] ",
                _ => ""
            };
            var border = new Border
            {
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 5),
                Background = issue.Status == ConsistencyIssueStatus.Ignored
                    ? new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xEF))
                    : new SolidColorBrush(Color.FromRgb(0xFF, 0xFD, 0xF8))
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = $"{statusTag}[{sevText}] {issue.Title}",
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"{issue.EntryTitle} · {CategoryText(issue.Category)}",
                FontSize = 11,
                Foreground = Theme("Muted"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            border.Child = stack;
            issueList.Items.Add(border);
        }

        emptyText.Visibility = filteredIssues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        saveCodexButton.IsEnabled = allIssues.Count > 0;
        exportTxtButton.IsEnabled = allIssues.Count > 0;

        if (filteredIssues.Count > 0)
            issueList.SelectedIndex = 0;
        else
            detailPanel.Visibility = Visibility.Collapsed;
    }

    private void ShowSelectedDetail()
    {
        int idx = issueList.SelectedIndex;
        if (idx < 0 || idx >= filteredIssues.Count)
        {
            detailPanel.Visibility = Visibility.Collapsed;
            return;
        }
        AiConsistencyIssue issue = filteredIssues[idx];
        detailPanel.Visibility = Visibility.Visible;
        detailTitle.Text = issue.Title;
        detailMeta.Text = $"{issue.EntryTitle} · {CategoryText(issue.Category)} · {SeverityText(issue.Severity)}";
        detailExplanation.Text = issue.Explanation;
        quoteBox.Visibility = string.IsNullOrWhiteSpace(issue.ChapterQuote) ? Visibility.Collapsed : Visibility.Visible;
        detailQuote.Text = issue.ChapterQuote;
        detailFact.Text = string.IsNullOrWhiteSpace(issue.ConflictingFact) ? "" : "冲突依据：" + issue.ConflictingFact;
        detailSuggestion.Text = string.IsNullOrWhiteSpace(issue.Suggestion) ? "" : "建议：" + issue.Suggestion;
    }

    private void JumpSelected()
    {
        int idx = issueList.SelectedIndex;
        if (idx >= 0 && idx < filteredIssues.Count)
            JumpToChapterRequested?.Invoke(filteredIssues[idx]);
    }

    private void SetSelectedStatus(ConsistencyIssueStatus status)
    {
        int idx = issueList.SelectedIndex;
        if (idx < 0 || idx >= filteredIssues.Count) return;
        filteredIssues[idx].Status = status;
        RefreshIssueList();
        if (idx < issueList.Items.Count) issueList.SelectedIndex = idx;
    }

    private void SaveReportToCodex()
    {
        if (allIssues.Count == 0) return;
        string report = AiConsistencyChecker.FormatPlainTextReport(book, allIssues);
        if (SaveReportToCodexRequested?.Invoke($"一致性检查报告（{allIssues.Count} 条）", report) == true)
        {
            statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
            statusText.Text = T("Ai22.Rag.SavedToCodex");
        }
    }

    private void ExportReportTxt()
    {
        if (allIssues.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Title = T("Ai22.Cons.ExportTxtBtn"),
            Filter = "Text (*.txt)|*.txt",
            FileName = $"{book.Title}-一致性报告.txt"
        };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, AiConsistencyChecker.FormatPlainTextReport(book, allIssues), new UTF8Encoding(true));
    }

    private void PopulateCombos()
    {
        scopeCombo.Items.Clear();
        scopeCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyScopeMode.CurrentChapter, Content = T("Ai22.Cons.ScopeCurrent") });
        scopeCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyScopeMode.ChapterRange, Content = T("Ai22.Cons.ScopeRange") });
        scopeCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyScopeMode.AllChapters, Content = T("Ai22.Cons.ScopeAll") });
        scopeCombo.SelectedIndex = 0;

        startChapterCombo.Items.Clear();
        endChapterCombo.Items.Clear();
        foreach (Entry ch in bookChapters)
        {
            startChapterCombo.Items.Add(ch.Title);
            endChapterCombo.Items.Add(ch.Title);
        }
        if (bookChapters.Count > 0)
        {
            startChapterCombo.SelectedIndex = 0;
            endChapterCombo.SelectedIndex = bookChapters.Count - 1;
        }

        sevFilterCombo.Items.Clear();
        sevFilterCombo.Items.Add(new ComboBoxItem { Tag = null, Content = T("Ai22.Cons.FilterAll") });
        sevFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencySeverity.High, Content = T("Ai22.Cons.Sev.High") });
        sevFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencySeverity.Medium, Content = T("Ai22.Cons.Sev.Medium") });
        sevFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencySeverity.Low, Content = T("Ai22.Cons.Sev.Low") });
        sevFilterCombo.SelectedIndex = 0;

        catFilterCombo.Items.Clear();
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = null, Content = T("Ai22.Cons.FilterAll") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.CharacterTrait, Content = T("Ai22.Cons.Cat.CharacterTrait") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.RelationConflict, Content = T("Ai22.Cons.Cat.RelationConflict") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.Timeline, Content = T("Ai22.Cons.Cat.Timeline") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.Geography, Content = T("Ai22.Cons.Cat.Geography") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.WorldRule, Content = T("Ai22.Cons.Cat.WorldRule") });
        catFilterCombo.Items.Add(new ComboBoxItem { Tag = ConsistencyCategory.Other, Content = T("Ai22.Cons.Cat.Other") });
        catFilterCombo.SelectedIndex = 0;
    }

    private void UpdateRangeVisibility()
    {
        bool showRange = (scopeCombo.SelectedItem as ComboBoxItem)?.Tag is ConsistencyScopeMode.ChapterRange;
        Visibility vis = showRange ? Visibility.Visible : Visibility.Collapsed;
        startChapterCombo.Visibility = vis;
        endChapterCombo.Visibility = vis;
    }

    private void SetRunning(bool value)
    {
        isRunning = value;
        startButton.IsEnabled = !value;
        pauseButton.IsEnabled = value;
        cancelButton.IsEnabled = value;
        scopeCombo.IsEnabled = !value;
    }

    private string SeverityText(ConsistencySeverity s) => s switch
    {
        ConsistencySeverity.High => T("Ai22.Cons.Sev.High"),
        ConsistencySeverity.Low => T("Ai22.Cons.Sev.Low"),
        _ => T("Ai22.Cons.Sev.Medium")
    };

    private string CategoryText(ConsistencyCategory c) => c switch
    {
        ConsistencyCategory.CharacterTrait => T("Ai22.Cons.Cat.CharacterTrait"),
        ConsistencyCategory.RelationConflict => T("Ai22.Cons.Cat.RelationConflict"),
        ConsistencyCategory.Timeline => T("Ai22.Cons.Cat.Timeline"),
        ConsistencyCategory.Geography => T("Ai22.Cons.Cat.Geography"),
        ConsistencyCategory.WorldRule => T("Ai22.Cons.Cat.WorldRule"),
        _ => T("Ai22.Cons.Cat.Other")
    };

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Ai22.Cons.Title");
        subtitleText.Text = T("Ai22.Cons.Subtitle", book.Title);
        scopeLabel.Text = T("Ai22.Cons.ScopeLabel");
        startButton.Content = T("Ai22.Cons.StartBtn");
        pauseButton.Content = isPaused ? T("Ai22.Cons.ResumeBtn") : T("Ai22.Cons.PauseBtn");
        cancelButton.Content = T("Ai22.Cons.CancelBtn");
        sevFilterLabel.Text = T("Ai22.Cons.SeverityFilter");
        catFilterLabel.Text = T("Ai22.Cons.CategoryFilter");
        emptyText.Text = T("Ai22.Cons.Empty");
        jumpButton.Content = T("Ai22.Cons.JumpBtn");
        resolveButton.Content = T("Ai22.Cons.ResolveBtn");
        ignoreButton.Content = T("Ai22.Cons.IgnoreBtn");
        saveCodexButton.Content = T("Ai22.Cons.SaveCodexBtn");
        exportTxtButton.Content = T("Ai22.Cons.ExportTxtBtn");

        AutomationProperties.SetName(startButton, T("Ai22.Cons.StartBtn"));
        AutomationProperties.SetName(issueList, T("Ai22.Cons.Title"));
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
