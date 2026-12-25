using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>Modeless find &amp; replace window scoped strictly to the active book's chapters.</summary>
public sealed class FindReplaceWindow : Window
{
    private readonly Book book;
    private readonly Func<Entry?> getCurrentChapter;
    private readonly Action<Entry, int, int> navigateToMatch;
    private readonly Action<IReadOnlyCollection<Guid>> onTextReplaced;
    private readonly Func<bool> saveBook;

    public TextBox QueryBox { get; } = new() { Margin = new Thickness(0, 0, 0, 6) };
    public TextBox ReplaceBox { get; } = new() { Margin = new Thickness(0, 0, 0, 6) };
    public CheckBox MatchCaseCheck { get; } = new() { Margin = new Thickness(0, 0, 12, 0) };
    public CheckBox RegexCheck { get; } = new() { Margin = new Thickness(0, 0, 12, 0) };
    public CheckBox WholeBookCheck { get; } = new();
    public ListBox ResultsList { get; } = new() { MinHeight = 140 };
    public TextBlock StatusText { get; } = new() { Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };

    private readonly Label queryLabel = new() { Padding = new Thickness(0, 0, 0, 2) };
    private readonly Label replaceLabel = new() { Padding = new Thickness(0, 0, 0, 2) };
    private readonly Button searchButton = new();
    private readonly Button prevButton = new();
    private readonly Button nextButton = new();
    private readonly Button replaceOneButton = new();
    private readonly Button replaceAllButton = new();
    private readonly Button undoButton = new();
    private readonly Button closeButton = new();

    private readonly List<ReplacePreviewItem> previewItems = new();
    private ReplaceUndoBatch? lastUndoBatch;

    internal Func<string, bool>? ConfirmReplaceAll { get; set; }

    public FindReplaceWindow(
        Book book,
        Func<Entry?> getCurrentChapter,
        Action<Entry, int, int> navigateToMatch,
        Action<IReadOnlyCollection<Guid>> onTextReplaced,
        Func<bool> saveBook)
    {
        this.book = book;
        this.getCurrentChapter = getCurrentChapter;
        this.navigateToMatch = navigateToMatch;
        this.onTextReplaced = onTextReplaced;
        this.saveBook = saveBook;

        Width = 620;
        Height = 460;
        MinWidth = 480;
        MinHeight = 360;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(14) };
        Content = root;

        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        queryLabel.Target = QueryBox;
        replaceLabel.Target = ReplaceBox;
        QueryBox.SetValue(AutomationProperties.AutomationIdProperty, "Find.QueryBox");
        ReplaceBox.SetValue(AutomationProperties.AutomationIdProperty, "Find.ReplaceBox");
        QueryBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { RunPreview(); e.Handled = true; } };
        ReplaceBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { RunPreview(); e.Handled = true; } };

        top.Children.Add(queryLabel);
        top.Children.Add(QueryBox);
        top.Children.Add(replaceLabel);
        top.Children.Add(ReplaceBox);

        var optionsRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
        optionsRow.Children.Add(MatchCaseCheck);
        optionsRow.Children.Add(RegexCheck);
        optionsRow.Children.Add(WholeBookCheck);
        top.Children.Add(optionsRow);

        var actionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        searchButton.Click += (_, _) => RunPreview();
        prevButton.Click += (_, _) => StepSelection(-1);
        nextButton.Click += (_, _) => StepSelection(1);
        replaceOneButton.Click += (_, _) => ReplaceSelected();
        replaceAllButton.Click += (_, _) => ReplaceAllMatches();
        undoButton.Click += (_, _) => UndoLastReplace();

        foreach (var btn in new[] { searchButton, prevButton, nextButton, replaceOneButton, replaceAllButton, undoButton })
        {
            btn.Padding = new Thickness(8, 4, 8, 4);
            btn.Margin = new Thickness(0, 0, 6, 4);
            actionRow.Children.Add(btn);
        }
        top.Children.Add(actionRow);

        StatusText.Foreground = Theme("Muted");
        top.Children.Add(StatusText);

        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        closeButton.Padding = new Thickness(12, 4, 12, 4);
        closeButton.HorizontalAlignment = HorizontalAlignment.Right;
        closeButton.Click += (_, _) => Close();
        bottom.Children.Add(closeButton);
        root.Children.Add(bottom);

        ResultsList.MouseDoubleClick += (_, _) => NavigateSelected();
        ResultsList.KeyDown += (_, e) => { if (e.Key == Key.Enter) { NavigateSelected(); e.Handled = true; } };
        root.Children.Add(ResultsList);

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        ApplyLanguage();
        UpdateButtons();
    }

    public FindReplaceOptions CurrentOptions => new(
        QueryBox.Text,
        ReplaceBox.Text,
        MatchCaseCheck.IsChecked == true,
        RegexCheck.IsChecked == true,
        WholeBookCheck.IsChecked == true);

    public int MatchCount => previewItems.Count;

    public void FocusQuery(string? initialQuery = null)
    {
        if (!string.IsNullOrEmpty(initialQuery))
        {
            QueryBox.Text = initialQuery;
            RunPreview();
        }
        QueryBox.Focus();
        QueryBox.SelectAll();
    }

    public void FocusReplace()
    {
        ReplaceBox.Focus();
        ReplaceBox.SelectAll();
    }

    public void RunPreview()
    {
        previewItems.Clear();
        ResultsList.Items.Clear();

        FindReplaceOptions opts = CurrentOptions;
        if (string.IsNullOrEmpty(opts.Query))
        {
            StatusText.Text = T("Find.StatusReady");
            UpdateButtons();
            return;
        }

        List<ReplacePreviewItem> items = FindReplaceEngine.PreviewReplacements(book, getCurrentChapter(), opts, out string? error, 500);
        if (error != null)
        {
            StatusText.Text = T("Find.StatusError", error);
            UpdateButtons();
            return;
        }

        previewItems.AddRange(items);
        bool showAfter = !string.IsNullOrEmpty(opts.Replacement);
        foreach (ReplacePreviewItem item in previewItems)
        {
            string line = T("Find.PreviewRow", item.Match.EntryTitle, item.Match.LineNumber, item.Match.PreviewLine);
            if (showAfter)
                line += T("Find.PreviewAfter", item.AfterText);
            ResultsList.Items.Add(line);
        }

        if (previewItems.Count == 0)
        {
            StatusText.Text = T("Find.StatusNone");
        }
        else
        {
            int chapters = previewItems.Select(i => i.Match.EntryId).Distinct().Count();
            StatusText.Text = T("Find.StatusCount", previewItems.Count, chapters);
            ResultsList.SelectedIndex = 0;
        }
        UpdateButtons();
    }

    public bool ReplaceSelected()
    {
        if (ResultsList.SelectedIndex < 0 || ResultsList.SelectedIndex >= previewItems.Count) return false;
        FindMatch match = previewItems[ResultsList.SelectedIndex].Match;
        Entry? entry = book.Entries.FirstOrDefault(e => e.Id == match.EntryId);
        if (entry == null) return false;

        ReplaceUndoBatch? batch = FindReplaceEngine.ReplaceSingle(book, entry, match, CurrentOptions, out string? error);
        if (error != null || batch == null)
        {
            StatusText.Text = T("Find.StatusError", error ?? "");
            return false;
        }

        lastUndoBatch = batch;
        onTextReplaced(batch.OriginalTexts.Keys.ToList());
        saveBook();
        StatusText.Text = T("Find.StatusReplacedOne");
        RunPreview();
        return true;
    }

    public bool ReplaceAllMatches()
    {
        FindReplaceOptions opts = CurrentOptions;
        if (string.IsNullOrEmpty(opts.Query)) return false;

        List<FindMatch> matches = FindReplaceEngine.FindAll(book, getCurrentChapter(), opts, out string? error);
        if (error != null)
        {
            StatusText.Text = T("Find.StatusError", error);
            return false;
        }
        if (matches.Count == 0)
        {
            StatusText.Text = T("Find.StatusNone");
            return false;
        }

        int chapterCount = matches.Select(m => m.EntryId).Distinct().Count();
        if (opts.WholeBook && chapterCount > 1)
        {
            string body = T("Find.ConfirmReplaceAllBody", matches.Count, chapterCount);
            bool ok = ConfirmReplaceAll != null
                ? ConfirmReplaceAll(body)
                : MessageBox.Show(this, body, T("Find.ConfirmReplaceAllTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
            if (!ok) return false;
        }

        ReplaceUndoBatch? batch = FindReplaceEngine.ReplaceAll(book, getCurrentChapter(), opts, out int replaced, out int affected, out error);
        if (error != null || batch == null)
        {
            StatusText.Text = T("Find.StatusError", error ?? "");
            return false;
        }

        lastUndoBatch = batch;
        onTextReplaced(batch.OriginalTexts.Keys.ToList());
        saveBook();
        StatusText.Text = T("Find.StatusReplacedAll", replaced, affected);
        RunPreview();
        return true;
    }

    public bool UndoLastReplace()
    {
        if (lastUndoBatch == null) return false;
        ReplaceUndoBatch batch = lastUndoBatch;
        int restored = FindReplaceEngine.UndoReplace(book, batch);
        if (restored == 0) return false;
        lastUndoBatch = null;
        onTextReplaced(batch.OriginalTexts.Keys.ToList());
        saveBook();
        StatusText.Text = T("Find.StatusUndone", restored);
        RunPreview();
        return true;
    }

    private void StepSelection(int delta)
    {
        if (previewItems.Count == 0) return;
        int next = ResultsList.SelectedIndex;
        if (next < 0) next = 0;
        else next = (next + delta + previewItems.Count) % previewItems.Count;
        ResultsList.SelectedIndex = next;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
        NavigateSelected();
    }

    private void NavigateSelected()
    {
        if (ResultsList.SelectedIndex < 0 || ResultsList.SelectedIndex >= previewItems.Count) return;
        FindMatch match = previewItems[ResultsList.SelectedIndex].Match;
        Entry? entry = book.Entries.FirstOrDefault(e => e.Id == match.EntryId);
        if (entry != null)
            navigateToMatch(entry, match.StartOffset, match.Length);
    }

    private void UpdateButtons()
    {
        bool hasMatches = previewItems.Count > 0;
        prevButton.IsEnabled = hasMatches;
        nextButton.IsEnabled = hasMatches;
        replaceOneButton.IsEnabled = hasMatches && ResultsList.SelectedIndex >= 0;
        replaceAllButton.IsEnabled = hasMatches;
        undoButton.IsEnabled = lastUndoBatch != null;
    }

    public void ApplyLanguage()
    {
        Title = $"{T("Find.WindowTitle")} — {book.Title}";
        queryLabel.Content = T("Find.QueryLabel");
        replaceLabel.Content = T("Find.ReplaceLabel");
        MatchCaseCheck.Content = T("Find.MatchCase");
        RegexCheck.Content = T("Find.UseRegex");
        WholeBookCheck.Content = T("Find.WholeBook");
        searchButton.Content = T("Find.SearchButton");
        prevButton.Content = T("Find.PrevButton");
        nextButton.Content = T("Find.NextButton");
        replaceOneButton.Content = T("Find.ReplaceOneButton");
        replaceAllButton.Content = T("Find.ReplaceAllButton");
        undoButton.Content = T("Find.UndoButton");
        closeButton.Content = T("Find.CloseButton");
        if (string.IsNullOrEmpty(StatusText.Text))
            StatusText.Text = T("Find.StatusReady");
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
