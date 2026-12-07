using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Smart TXT import preview dialog: live encoding switching, null-byte cleanup notice,
/// chapter split list, read-only chapter preview, and Create-New-Book / Append-To-Current modes.
/// </summary>
public sealed class TxtImportDialog : Window
{
    public sealed class EncodingChoice
    {
        public TxtEncodingOption Option { get; }
        public string LabelKey { get; }
        public EncodingChoice(TxtEncodingOption option, string labelKey) { Option = option; LabelKey = labelKey; }
        public override string ToString() => T(LabelKey);
    }

    public sealed class ChapterListItem
    {
        public TxtChapterDraft Draft { get; }
        public ChapterListItem(TxtChapterDraft draft) { Draft = draft; }
        public override string ToString() => T("Txt.ChapterRow", Draft.Index, Draft.Title, Draft.CharCount);
    }

    private readonly string filePath;
    private readonly string defaultBookTitle;
    private readonly Book? currentBook;
    private readonly List<EncodingChoice> encodingChoices = new()
    {
        new(TxtEncodingOption.Auto, "Txt.Enc.Auto"),
        new(TxtEncodingOption.Utf8, "Txt.Enc.Utf8"),
        new(TxtEncodingOption.Gb18030, "Txt.Enc.Gb18030"),
        new(TxtEncodingOption.Utf16, "Txt.Enc.Utf16"),
        new(TxtEncodingOption.ShiftJis, "Txt.Enc.ShiftJis")
    };

    private readonly TextBlock titleLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBox bookTitleBox = new() { MinWidth = 180, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock encodingLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
    private readonly ComboBox encodingCombo = new() { MinWidth = 148, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock summaryText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Border noticeBanner = new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF7, 0xE0)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xE6, 0xCC, 0x80)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(8, 5, 8, 5),
        Margin = new Thickness(0, 6, 0, 0),
        Visibility = Visibility.Collapsed
    };
    private readonly TextBlock noticeText = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0x4E, 0x12)), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock chapterListHeader = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 5) };
    private readonly ListBox chapterList = new();
    private readonly TextBlock previewHeader = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock previewChapterTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox previewBodyBox = new()
    {
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        AcceptsReturn = true,
        FontSize = 13.5,
        Padding = new Thickness(8)
    };
    private readonly RadioButton newBookRadio = new() { GroupName = "TxtImportMode", IsChecked = true, Margin = new Thickness(0, 0, 16, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly RadioButton appendBookRadio = new() { GroupName = "TxtImportMode", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock errorText = new() { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B)), FontSize = 12, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button confirmButton = new() { Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
    private readonly Button cancelButton = new() { Padding = new Thickness(12, 6, 12, 6), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };

    private bool suppressingEncodingChange;

    public TxtImportDialog(string filePath, Book? currentBook = null)
    {
        this.filePath = filePath;
        this.currentBook = currentBook;
        defaultBookTitle = Path.GetFileNameWithoutExtension(filePath);
        if (string.IsNullOrWhiteSpace(defaultBookTitle)) defaultBookTitle = "未命名小说";

        // Parse eagerly so binary/unreadable files fail before showing an empty window.
        CurrentPreview = TxtBookImporter.ParseFile(filePath, TxtEncodingOption.Auto);

        Width = 860;
        Height = 600;
        MinWidth = 680;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        // Top bar: book title + encoding + summary + notice
        var topPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var topControls = new DockPanel { LastChildFill = true };
        encodingCombo.ItemsSource = encodingChoices;
        encodingCombo.SelectedIndex = 0;
        encodingCombo.SelectionChanged += (_, _) =>
        {
            if (suppressingEncodingChange) return;
            if (encodingCombo.SelectedItem is EncodingChoice choice)
                ReloadPreview(choice.Option);
        };
        DockPanel.SetDock(encodingCombo, Dock.Right);
        DockPanel.SetDock(encodingLabel, Dock.Right);
        topControls.Children.Add(encodingCombo);
        topControls.Children.Add(encodingLabel);

        DockPanel.SetDock(titleLabel, Dock.Left);
        topControls.Children.Add(titleLabel);
        bookTitleBox.Text = defaultBookTitle;
        topControls.Children.Add(bookTitleBox);
        topPanel.Children.Add(topControls);

        summaryText.Foreground = Theme("Muted");
        topPanel.Children.Add(summaryText);
        noticeBanner.Child = noticeText;
        topPanel.Children.Add(noticeBanner);
        Grid.SetRow(topPanel, 0);
        root.Children.Add(topPanel);

        // Middle split: left chapter list, right read-only preview
        var bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280), MinWidth = 200 });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);

        var leftPane = new DockPanel();
        chapterListHeader.Foreground = Theme("Muted");
        DockPanel.SetDock(chapterListHeader, Dock.Top);
        leftPane.Children.Add(chapterListHeader);
        chapterList.SelectionChanged += (_, _) => ShowSelectedChapter();
        leftPane.Children.Add(chapterList);
        Grid.SetColumn(leftPane, 0);
        bodyGrid.Children.Add(leftPane);

        var rightPane = new DockPanel();
        previewHeader.Foreground = Theme("Muted");
        previewChapterTitle.Foreground = Theme("Accent");
        DockPanel.SetDock(previewHeader, Dock.Top);
        DockPanel.SetDock(previewChapterTitle, Dock.Top);
        rightPane.Children.Add(previewHeader);
        rightPane.Children.Add(previewChapterTitle);
        previewBodyBox.Background = new SolidColorBrush(Color.FromRgb(0xFC, 0xFB, 0xF7));
        previewBodyBox.BorderBrush = Theme("Line");
        rightPane.Children.Add(previewBodyBox);
        Grid.SetColumn(rightPane, 2);
        bodyGrid.Children.Add(rightPane);

        // Footer: mode radios + error + confirm/cancel
        var footerStack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var footerRow = new DockPanel { LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        confirmButton.Click += (_, _) => ConfirmImport();
        cancelButton.Click += (_, _) => CloseWithResult(false);
        buttons.Children.Add(confirmButton);
        buttons.Children.Add(cancelButton);
        DockPanel.SetDock(buttons, Dock.Right);
        footerRow.Children.Add(buttons);

        var modes = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        newBookRadio.Checked += (_, _) => UpdateModeControls();
        appendBookRadio.Checked += (_, _) => UpdateModeControls();
        appendBookRadio.IsEnabled = currentBook != null;
        modes.Children.Add(newBookRadio);
        modes.Children.Add(appendBookRadio);
        footerRow.Children.Add(modes);

        footerStack.Children.Add(footerRow);
        footerStack.Children.Add(errorText);
        Grid.SetRow(footerStack, 2);
        root.Children.Add(footerStack);

        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) => Localization.Changed -= OnLanguageChanged;

        ApplyLanguage();
        BindPreview();
        UpdateModeControls();
    }

    public ComboBox EncodingCombo => encodingCombo;
    public TextBlock SummaryText => summaryText;
    public Border NoticeBanner => noticeBanner;
    public TextBlock NoticeText => noticeText;
    public TextBox BookTitleBox => bookTitleBox;
    public RadioButton NewBookRadio => newBookRadio;
    public RadioButton AppendBookRadio => appendBookRadio;
    public ListBox ChapterList => chapterList;
    public TextBlock PreviewChapterTitle => previewChapterTitle;
    public TextBox PreviewBodyBox => previewBodyBox;
    public Button ConfirmButton => confirmButton;
    public Button CancelButton => cancelButton;

    public TxtImportPreview CurrentPreview { get; private set; }
    public bool Confirmed { get; private set; }
    public TxtImportMode SelectedMode =>
        appendBookRadio.IsChecked == true && currentBook != null
            ? TxtImportMode.AppendToCurrent
            : TxtImportMode.CreateNewBook;
    public string ResultBookTitle =>
        string.IsNullOrWhiteSpace(bookTitleBox.Text) ? defaultBookTitle : bookTitleBox.Text.Trim();

    public void SelectEncoding(TxtEncodingOption option)
    {
        EncodingChoice? match = encodingChoices.FirstOrDefault(c => c.Option == option);
        if (match != null) encodingCombo.SelectedItem = match;
    }

    public bool ConfirmImport()
    {
        if (SelectedMode == TxtImportMode.CreateNewBook && string.IsNullOrWhiteSpace(bookTitleBox.Text))
        {
            errorText.Text = T("Txt.BookTitleRequired");
            errorText.Visibility = Visibility.Visible;
            bookTitleBox.Focus();
            return false;
        }
        errorText.Visibility = Visibility.Collapsed;
        CloseWithResult(true);
        return true;
    }

    private void ReloadPreview(TxtEncodingOption option)
    {
        try
        {
            CurrentPreview = TxtBookImporter.ParseFile(filePath, option);
            errorText.Visibility = Visibility.Collapsed;
            BindPreview();
        }
        catch (Exception ex)
        {
            errorText.Text = T("Txt.ImportReadFailed", ex.Message);
            errorText.Visibility = Visibility.Visible;
        }
    }

    private void BindPreview()
    {
        summaryText.Text = T("Txt.Summary", CurrentPreview.DetectedEncoding, CurrentPreview.Chapters.Count, CurrentPreview.TotalCharCount);

        var notices = new List<string>();
        if (CurrentPreview.CleanedNullCount > 0)
            notices.Add(T("Txt.CleanedNulls", CurrentPreview.CleanedNullCount));
        if (CurrentPreview.HasReplacementChars)
            notices.Add(T("Txt.ReplacementWarning"));
        if (notices.Count > 0)
        {
            noticeText.Text = string.Join("  ", notices);
            noticeBanner.Visibility = Visibility.Visible;
        }
        else
        {
            noticeText.Text = "";
            noticeBanner.Visibility = Visibility.Collapsed;
        }

        var items = CurrentPreview.Chapters.Select(c => new ChapterListItem(c)).ToList();
        chapterList.ItemsSource = items;
        if (items.Count > 0) chapterList.SelectedIndex = 0;
        else ShowSelectedChapter();
    }

    private void ShowSelectedChapter()
    {
        if (chapterList.SelectedItem is ChapterListItem item)
        {
            previewChapterTitle.Text = item.Draft.Title;
            previewBodyBox.Text = item.Draft.Text;
            previewBodyBox.ScrollToHome();
        }
        else
        {
            previewChapterTitle.Text = "";
            previewBodyBox.Text = "";
        }
    }

    private void UpdateModeControls()
    {
        bookTitleBox.IsEnabled = SelectedMode == TxtImportMode.CreateNewBook;
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Txt.DialogTitle");
        titleLabel.Text = T("Txt.BookTitleLabel");
        encodingLabel.Text = T("Txt.EncodingLabel");
        chapterListHeader.Text = T("Txt.ChapterListHeader");
        previewHeader.Text = T("Txt.PreviewHeader");
        newBookRadio.Content = T("Txt.ModeNewBook");
        appendBookRadio.Content = currentBook == null
            ? T("Txt.ModeAppend")
            : T("Txt.ModeAppendNamed", currentBook.Title);
        confirmButton.Content = T("Txt.ConfirmImport");
        cancelButton.Content = T("W.Cancel");

        AutomationProperties.SetName(bookTitleBox, T("Txt.BookTitleLabel"));
        AutomationProperties.SetName(encodingCombo, T("Txt.EncodingLabel"));
        AutomationProperties.SetName(confirmButton, T("Txt.ConfirmImport"));

        suppressingEncodingChange = true;
        try
        {
            int selected = encodingCombo.SelectedIndex;
            encodingCombo.Items.Refresh();
            if (selected >= 0 && selected < encodingCombo.Items.Count)
                encodingCombo.SelectedIndex = selected;
        }
        finally
        {
            suppressingEncodingChange = false;
        }

        if (CurrentPreview != null)
        {
            int selectedChapter = chapterList.SelectedIndex;
            BindPreview();
            if (selectedChapter >= 0 && selectedChapter < chapterList.Items.Count)
                chapterList.SelectedIndex = selectedChapter;
        }
    }

    private void CloseWithResult(bool accepted)
    {
        Confirmed = accepted;
        if (ComponentDispatcher.IsThreadModal)
        {
            try
            {
                DialogResult = accepted;
                return;
            }
            catch (InvalidOperationException)
            {
            }
        }
        Close();
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
}
