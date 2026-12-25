using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>Modeless writing statistics, word-count goals, and focus timer dashboard.</summary>
public sealed class WritingStatsWindow : Window
{
    private readonly WritingStatsData stats;
    private readonly FocusTimerState timerState;
    private readonly Func<Book?> getCurrentBook;
    private readonly Action saveStats;
    private readonly Action onTimerChanged;

    public TextBlock TodayAddedText { get; } = new() { FontSize = 15, FontWeight = FontWeights.SemiBold };
    public TextBlock DailyGoalText { get; } = new() { Margin = new Thickness(0, 4, 0, 2) };
    public ProgressBar DailyProgressBar { get; } = new() { Height = 12, Minimum = 0, Maximum = 1 };
    public TextBlock StreakText { get; } = new() { Margin = new Thickness(0, 4, 0, 0) };
    public TextBlock FocusTodayText { get; } = new() { Margin = new Thickness(0, 2, 0, 0) };
    public TextBlock BookProgressText { get; } = new() { Margin = new Thickness(0, 6, 0, 2) };
    public ProgressBar BookProgressBar { get; } = new() { Height = 10, Minimum = 0, Maximum = 1 };

    public TextBox DailyGoalBox { get; } = new() { Width = 120, Margin = new Thickness(0, 2, 0, 6) };
    public TextBox BookGoalBox { get; } = new() { Width = 120, Margin = new Thickness(0, 2, 0, 6) };
    public TextBlock GoalStatusText { get; } = new() { FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };

    public TextBlock TimerDisplayText { get; } = new() { FontSize = 36, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 4) };
    public TextBlock SessionWordsText { get; } = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
    public Button StartPauseButton { get; } = new() { Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 6, 0) };
    public Button ResetTimerButton { get; } = new() { Padding = new Thickness(12, 5, 12, 5) };

    private readonly TextBlock goalsHeading = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock dailyGoalLabel = new();
    private readonly TextBlock bookGoalLabel = new();
    private readonly Button saveGoalsButton = new() { Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock focusHeading = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly List<(Button Btn, int Minutes)> presetButtons = new();
    private readonly TextBlock chartHeading = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
    private readonly Grid chartGrid = new() { Height = 120 };
    private readonly Button closeButton = new() { Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Right };

    private int selectedMinutes;

    public WritingStatsWindow(
        WritingStatsData stats,
        FocusTimerState timerState,
        Func<Book?> getCurrentBook,
        Action saveStats,
        Action onTimerChanged)
    {
        this.stats = stats;
        this.timerState = timerState;
        this.getCurrentBook = getCurrentBook;
        this.saveStats = saveStats;
        this.onTimerChanged = onTimerChanged;
        selectedMinutes = stats.FocusDefaultMinutes;

        Width = 680;
        Height = 520;
        MinWidth = 540;
        MinHeight = 440;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;

        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        closeButton.Click += (_, _) => Close();
        bottom.Children.Add(closeButton);
        root.Children.Add(bottom);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(scroll);

        var body = new StackPanel();
        scroll.Content = body;

        // Summary card
        var summaryCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF6, 0xF0)),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var summaryStack = new StackPanel();
        summaryStack.Children.Add(TodayAddedText);
        summaryStack.Children.Add(DailyGoalText);
        summaryStack.Children.Add(DailyProgressBar);
        var metaRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        StreakText.Margin = new Thickness(0, 0, 16, 0);
        FocusTodayText.Margin = new Thickness(0);
        metaRow.Children.Add(StreakText);
        metaRow.Children.Add(FocusTodayText);
        summaryStack.Children.Add(metaRow);
        summaryStack.Children.Add(BookProgressText);
        summaryStack.Children.Add(BookProgressBar);
        summaryCard.Child = summaryStack;
        body.Children.Add(summaryCard);

        // Goals + Focus Timer side by side
        var middle = new Grid();
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

        var goalCard = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12)
        };
        var goalStack = new StackPanel();
        goalStack.Children.Add(goalsHeading);
        goalStack.Children.Add(dailyGoalLabel);
        goalStack.Children.Add(DailyGoalBox);
        goalStack.Children.Add(bookGoalLabel);
        goalStack.Children.Add(BookGoalBox);
        saveGoalsButton.Click += (_, _) => SaveGoals();
        goalStack.Children.Add(saveGoalsButton);
        goalStack.Children.Add(GoalStatusText);
        goalCard.Child = goalStack;
        Grid.SetColumn(goalCard, 0);
        middle.Children.Add(goalCard);

        var focusCard = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12)
        };
        var focusStack = new StackPanel();
        focusStack.Children.Add(focusHeading);

        var presetsRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        foreach (int min in new[] { 15, 25, 45, 60 })
        {
            int captured = min;
            var btn = new Button { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(2) };
            btn.Click += (_, _) => SelectPreset(captured);
            presetButtons.Add((btn, captured));
            presetsRow.Children.Add(btn);
        }
        focusStack.Children.Add(presetsRow);
        focusStack.Children.Add(TimerDisplayText);
        focusStack.Children.Add(SessionWordsText);

        var timerButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        StartPauseButton.Click += (_, _) => ToggleStartPause();
        ResetTimerButton.Click += (_, _) => ResetTimer();
        timerButtons.Children.Add(StartPauseButton);
        timerButtons.Children.Add(ResetTimerButton);
        focusStack.Children.Add(timerButtons);
        focusCard.Child = focusStack;
        Grid.SetColumn(focusCard, 2);
        middle.Children.Add(focusCard);

        body.Children.Add(middle);

        // 14-day chart
        body.Children.Add(chartHeading);
        var chartBorder = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Child = chartGrid
        };
        body.Children.Add(chartBorder);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        LoadGoalInputs();
        ApplyLanguage();
        RefreshView();
    }

    public void LoadGoalInputs()
    {
        DailyGoalBox.Text = stats.DailyGoalWords.ToString();
        Book? book = getCurrentBook();
        int bookGoal = book != null && stats.BookGoals.TryGetValue(book.Id, out int g) ? g : 0;
        BookGoalBox.Text = bookGoal.ToString();
        BookGoalBox.IsEnabled = book != null;
    }

    public bool SaveGoals()
    {
        if (!int.TryParse(DailyGoalBox.Text.Trim(), out int daily) || daily < 100)
        {
            GoalStatusText.Text = T("Stats.GoalsInvalid");
            return false;
        }
        if (!int.TryParse(BookGoalBox.Text.Trim(), out int bookGoal) || bookGoal < 0)
        {
            GoalStatusText.Text = T("Stats.GoalsInvalid");
            return false;
        }

        WritingStatsStore.SetDailyGoal(stats, daily);
        if (getCurrentBook() is { } book)
            WritingStatsStore.SetBookGoal(stats, book.Id, bookGoal);

        saveStats();
        GoalStatusText.Text = T("Stats.GoalsSaved");
        RefreshView();
        return true;
    }

    public void SelectPreset(int minutes)
    {
        selectedMinutes = minutes;
        stats.FocusDefaultMinutes = minutes;
        saveStats();
        if (timerState.Status is FocusTimerStatus.Idle or FocusTimerStatus.Completed)
            timerState.Reset(minutes);
        onTimerChanged();
        RefreshView();
    }

    public void ToggleStartPause()
    {
        if (timerState.Status is FocusTimerStatus.Idle or FocusTimerStatus.Completed)
            timerState.Start(selectedMinutes, 0, FocusTimerMode.Countdown);
        else if (timerState.Status == FocusTimerStatus.Running)
            timerState.Pause();
        else if (timerState.Status == FocusTimerStatus.Paused)
            timerState.Resume();

        onTimerChanged();
        RefreshView();
    }

    public void ResetTimer()
    {
        timerState.Reset(selectedMinutes);
        onTimerChanged();
        RefreshView();
    }

    public void RefreshView()
    {
        Book? book = getCurrentBook();
        int bookTotal = book != null ? VolumeOutlineModel.GetBookWordCount(book) : 0;
        WritingStatsSummary summary = WritingStatsStore.GetSummary(stats, book?.Id, bookTotal, DateOnly.FromDateTime(DateTime.Now));

        TodayAddedText.Text = T("Stats.TodayAdded", summary.TodayAddedWords);
        DailyGoalText.Text = T("Stats.TodayGoalProgress", summary.TodayAddedWords, summary.DailyGoalWords, (int)Math.Round(summary.DailyProgress * 100));
        DailyProgressBar.Value = summary.DailyProgress;
        StreakText.Text = T("Stats.Streak", summary.StreakDays);
        FocusTodayText.Text = T("Stats.TodayFocus", summary.TodayFocusMinutes);

        if (summary.BookGoalWords > 0)
        {
            BookProgressText.Text = T("Stats.BookProgress", summary.BookTotalWords, summary.BookGoalWords, (int)Math.Round(summary.BookProgress * 100));
            BookProgressBar.Value = summary.BookProgress;
            BookProgressBar.Visibility = Visibility.Visible;
        }
        else
        {
            BookProgressText.Text = T("Stats.BookNoGoal", summary.BookTotalWords);
            BookProgressBar.Visibility = Visibility.Collapsed;
        }

        TimerDisplayText.Text = timerState.FormatDisplay();
        SessionWordsText.Text = T("Stats.FocusSessionWords", timerState.SessionWordsAdded);
        StartPauseButton.Content = timerState.Status switch
        {
            FocusTimerStatus.Running => T("Stats.FocusPause"),
            FocusTimerStatus.Paused => T("Stats.FocusResume"),
            _ => T("Stats.FocusStart")
        };

        BuildChart(summary.DailyGoalWords);
    }

    private void BuildChart(int dailyGoal)
    {
        chartGrid.Children.Clear();
        chartGrid.ColumnDefinitions.Clear();
        List<DailyWritingRecord> days = WritingStatsStore.GetRecentDays(stats, 14, DateOnly.FromDateTime(DateTime.Now));
        int maxVal = Math.Max(dailyGoal, days.Max(d => d.AddedWords));
        if (maxVal <= 0) maxVal = 1;

        Brush reachedBrush = Theme("Accent");
        Brush partialBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xB8, 0xA8));
        Brush emptyBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE2, 0xD8));

        for (int i = 0; i < days.Count; i++)
        {
            DailyWritingRecord rec = days[i];
            chartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            double barHeight = rec.AddedWords > 0
                ? Math.Max(6, (double)rec.AddedWords / maxVal * 82)
                : 3;

            var col = new Grid { Margin = new Thickness(2, 0, 2, 0) };
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var bar = new Border
            {
                Height = barHeight,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(2, 2, 0, 0),
                Background = rec.AddedWords >= dailyGoal ? reachedBrush : rec.AddedWords > 0 ? partialBrush : emptyBrush,
                ToolTip = T("Stats.ChartTip", rec.Date, rec.AddedWords, rec.FocusSeconds / 60)
            };
            Grid.SetRow(bar, 0);
            col.Children.Add(bar);

            string shortDate = rec.Date.Length >= 10 ? rec.Date[8..10] : rec.Date;
            var label = new TextBlock
            {
                Text = shortDate,
                FontSize = 10,
                Foreground = Theme("Muted"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            };
            Grid.SetRow(label, 1);
            col.Children.Add(label);

            Grid.SetColumn(col, i);
            chartGrid.Children.Add(col);
        }
    }

    public void ApplyLanguage()
    {
        Title = T("Stats.WindowTitle");
        goalsHeading.Text = T("Stats.GoalsHeading");
        dailyGoalLabel.Text = T("Stats.DailyGoalLabel");
        bookGoalLabel.Text = T("Stats.BookGoalLabel");
        saveGoalsButton.Content = T("Stats.SaveGoalsButton");
        focusHeading.Text = T("Stats.FocusHeading");
        ResetTimerButton.Content = T("Stats.FocusReset");
        chartHeading.Text = T("Stats.ChartHeading");
        closeButton.Content = T("Stats.CloseButton");
        foreach ((Button btn, int min) in presetButtons)
            btn.Content = T("Stats.FocusPreset", min);
        RefreshView();
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
