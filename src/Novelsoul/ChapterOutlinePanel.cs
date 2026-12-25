using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Side-by-side chapter outline &amp; plot-beat panel shown inside WriterWindow.
/// Edits Entry.Synopsis and Entry.Beats only; never modifies Entry.Text.
/// </summary>
public sealed class ChapterOutlinePanel : Border
{
    private readonly TextBlock headingText = new() { FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button closeButton = new() { Padding = new Thickness(7, 2, 7, 2), FontSize = 11.5 };
    private readonly TextBlock noChapterText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly StackPanel bodyPanel = new();

    private readonly TextBlock synopsisLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox synopsisBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 96,
        MaxHeight = 200,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(7, 6, 7, 6),
        FontSize = 12.5
    };

    private readonly TextBlock beatsLabel = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 12, 0, 4) };
    private readonly StackPanel beatsListPanel = new();
    private readonly TextBlock emptyBeatsText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };

    private readonly TextBox newBeatTitleBox = new() { Padding = new Thickness(6, 4, 6, 4), FontSize = 12 };
    private readonly TextBox newBeatSummaryBox = new() { Padding = new Thickness(6, 4, 6, 4), FontSize = 12, Margin = new Thickness(0, 4, 0, 4) };
    private readonly Button addBeatButton = new() { Padding = new Thickness(10, 4, 10, 4), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock savedHintText = new() { FontSize = 11, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };

    private readonly DispatcherTimer saveDebounce = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private Entry? currentChapter;
    private bool loading;

    public ChapterOutlinePanel()
    {
        BorderThickness = new Thickness(1, 0, 0, 0);
        BorderBrush = Theme("Line");
        Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xF7, 0xF2));
        Padding = new Thickness(12, 10, 12, 10);

        var root = new DockPanel { LastChildFill = true };
        Child = root;

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        closeButton.Click += (_, _) => CloseRequested?.Invoke();
        DockPanel.SetDock(closeButton, Dock.Right);
        header.Children.Add(closeButton);
        headingText.Foreground = Theme("Accent");
        header.Children.Add(headingText);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var content = new StackPanel();
        scroll.Content = content;
        root.Children.Add(scroll);

        noChapterText.Foreground = Theme("Muted");
        content.Children.Add(noChapterText);

        synopsisBox.TextChanged += (_, _) => OnSynopsisChanged();
        AutomationProperties.SetAutomationId(synopsisBox, "Outline.SynopsisBox");
        bodyPanel.Children.Add(synopsisLabel);
        bodyPanel.Children.Add(synopsisBox);

        bodyPanel.Children.Add(beatsLabel);
        emptyBeatsText.Foreground = Theme("Muted");
        bodyPanel.Children.Add(emptyBeatsText);
        bodyPanel.Children.Add(beatsListPanel);

        var addCard = new Border
        {
            Background = Theme("Paper"),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var addStack = new StackPanel();
        AutomationProperties.SetAutomationId(newBeatTitleBox, "Outline.NewBeatTitle");
        AutomationProperties.SetAutomationId(newBeatSummaryBox, "Outline.NewBeatSummary");
        AutomationProperties.SetAutomationId(addBeatButton, "Outline.AddBeatButton");
        addBeatButton.Click += (_, _) => AddBeatFromInputs();
        newBeatTitleBox.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                AddBeatFromInputs();
                e.Handled = true;
            }
        };
        addStack.Children.Add(newBeatTitleBox);
        addStack.Children.Add(newBeatSummaryBox);
        addStack.Children.Add(addBeatButton);
        addCard.Child = addStack;
        bodyPanel.Children.Add(addCard);

        savedHintText.Foreground = Theme("Muted");
        bodyPanel.Children.Add(savedHintText);
        content.Children.Add(bodyPanel);

        saveDebounce.Tick += (_, _) =>
        {
            saveDebounce.Stop();
            CommitOutlineChange();
        };

        ApplyLanguage();
        UpdateChapterUi();
    }

    public event Action? CloseRequested;
    public Func<bool>? SaveRequested { get; set; }

    public Entry? CurrentChapter => currentChapter;
    public TextBox SynopsisBox => synopsisBox;
    public TextBox NewBeatTitleBox => newBeatTitleBox;
    public TextBox NewBeatSummaryBox => newBeatSummaryBox;
    public Button AddBeatButton => addBeatButton;
    public StackPanel BeatsListPanel => beatsListPanel;

    public void SetChapter(Entry? chapter)
    {
        FlushPendingSynopsis();
        currentChapter = chapter != null && chapter.Kind == VolumeOutlineModel.ChapterKind ? chapter : null;
        UpdateChapterUi();
    }

    public void FlushPendingSynopsis()
    {
        if (!saveDebounce.IsEnabled) return;
        saveDebounce.Stop();
        CommitOutlineChange();
    }

    public void AddBeatFromInputs()
    {
        if (currentChapter == null) return;
        string beatTitle = (newBeatTitleBox.Text ?? "").Trim();
        string beatSummary = (newBeatSummaryBox.Text ?? "").Trim();
        if (beatTitle.Length == 0 && beatSummary.Length == 0) return;

        VolumeOutlineModel.AddBeat(currentChapter, beatTitle, beatSummary);
        newBeatTitleBox.Clear();
        newBeatSummaryBox.Clear();
        RebuildBeatsList();
        CommitOutlineChange();
    }

    private void OnSynopsisChanged()
    {
        if (loading || currentChapter == null) return;
        string text = synopsisBox.Text ?? "";
        currentChapter.Synopsis = string.IsNullOrWhiteSpace(text) ? null : text;
        savedHintText.Visibility = Visibility.Collapsed;
        saveDebounce.Stop();
        saveDebounce.Start();
    }

    private void CommitOutlineChange()
    {
        if (currentChapter == null) return;
        if (SaveRequested?.Invoke() == true)
        {
            savedHintText.Text = T("Outline.Saved");
            savedHintText.Visibility = Visibility.Visible;
        }
    }

    private void UpdateChapterUi()
    {
        loading = true;
        try
        {
            bool hasChapter = currentChapter != null;
            noChapterText.Visibility = hasChapter ? Visibility.Collapsed : Visibility.Visible;
            bodyPanel.Visibility = hasChapter ? Visibility.Visible : Visibility.Collapsed;
            synopsisBox.Text = currentChapter?.Synopsis ?? "";
            savedHintText.Visibility = Visibility.Collapsed;
            RebuildBeatsList();
        }
        finally
        {
            loading = false;
        }
    }

    private void RebuildBeatsList()
    {
        beatsListPanel.Children.Clear();
        List<ChapterBeat>? beats = currentChapter?.Beats;
        if (beats == null || beats.Count == 0)
        {
            emptyBeatsText.Visibility = Visibility.Visible;
            return;
        }

        emptyBeatsText.Visibility = Visibility.Collapsed;
        for (int i = 0; i < beats.Count; i++)
        {
            ChapterBeat beat = beats[i];
            int idx = i;
            var card = new Border
            {
                Background = Theme("Paper"),
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var stack = new StackPanel();
            var topRow = new DockPanel { LastChildFill = true };

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var upBtn = new Button { Content = "↑", Padding = new Thickness(5, 1, 5, 1), FontSize = 11, Margin = new Thickness(2, 0, 0, 0), IsEnabled = idx > 0, ToolTip = T("Outline.Up") };
            upBtn.Click += (_, _) =>
            {
                if (currentChapter != null && VolumeOutlineModel.MoveBeat(currentChapter, beat.Id, -1))
                {
                    RebuildBeatsList();
                    CommitOutlineChange();
                }
            };
            var downBtn = new Button { Content = "↓", Padding = new Thickness(5, 1, 5, 1), FontSize = 11, Margin = new Thickness(2, 0, 0, 0), IsEnabled = idx < beats.Count - 1, ToolTip = T("Outline.Down") };
            downBtn.Click += (_, _) =>
            {
                if (currentChapter != null && VolumeOutlineModel.MoveBeat(currentChapter, beat.Id, 1))
                {
                    RebuildBeatsList();
                    CommitOutlineChange();
                }
            };
            var delBtn = new Button { Content = "×", Padding = new Thickness(5, 1, 5, 1), FontSize = 11, Margin = new Thickness(2, 0, 0, 0), ToolTip = T("Outline.Delete") };
            delBtn.Click += (_, _) =>
            {
                if (currentChapter != null && VolumeOutlineModel.RemoveBeat(currentChapter, beat.Id))
                {
                    RebuildBeatsList();
                    CommitOutlineChange();
                }
            };
            actions.Children.Add(upBtn);
            actions.Children.Add(downBtn);
            actions.Children.Add(delBtn);
            DockPanel.SetDock(actions, Dock.Right);
            topRow.Children.Add(actions);

            var doneCheck = new CheckBox
            {
                IsChecked = beat.Done,
                Content = new TextBlock
                {
                    Text = beat.Title,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    TextDecorations = beat.Done ? TextDecorations.Strikethrough : null
                },
                VerticalContentAlignment = VerticalAlignment.Center
            };
            doneCheck.Checked += (_, _) => ToggleBeat(beat.Id, true);
            doneCheck.Unchecked += (_, _) => ToggleBeat(beat.Id, false);
            topRow.Children.Add(doneCheck);
            stack.Children.Add(topRow);

            if (!string.IsNullOrWhiteSpace(beat.Summary))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = beat.Summary,
                    FontSize = 11.5,
                    Foreground = Theme("Muted"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(20, 3, 0, 0)
                });
            }

            card.Child = stack;
            beatsListPanel.Children.Add(card);
        }
    }

    private void ToggleBeat(Guid beatId, bool done)
    {
        if (currentChapter?.Beats == null) return;
        ChapterBeat? beat = currentChapter.Beats.FirstOrDefault(b => b.Id == beatId);
        if (beat == null || beat.Done == done) return;
        beat.Done = done;
        RebuildBeatsList();
        CommitOutlineChange();
    }

    public void ApplyLanguage()
    {
        headingText.Text = T("Outline.Heading");
        closeButton.Content = T("Outline.Close");
        noChapterText.Text = T("Outline.NoChapter");
        synopsisLabel.Text = T("Outline.SynopsisLabel");
        beatsLabel.Text = T("Outline.BeatsLabel");
        emptyBeatsText.Text = T("Outline.EmptyBeats");
        newBeatTitleBox.ToolTip = T("Outline.BeatTitlePlaceholder");
        newBeatSummaryBox.ToolTip = T("Outline.BeatSummaryPlaceholder");
        addBeatButton.Content = T("Outline.AddBeat");
        AutomationProperties.SetName(synopsisBox, T("Outline.SynopsisLabel"));
        AutomationProperties.SetName(addBeatButton, T("Outline.AddBeat"));
        if (currentChapter != null) RebuildBeatsList();
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
