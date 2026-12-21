using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Novelsoul.Localization;

namespace Novelsoul;

/// <summary>
/// Single-book Ask-Book (Local RAG) window. Indexes only the active <see cref="Book"/>,
/// performs hybrid BM25 + optional Ollama embedding search, streams grounded answers with
/// clickable source citations, and never modifies manuscript text.
/// </summary>
public sealed class AiAskBookWindow : Window
{
    private readonly Book book;
    private readonly OllamaClient client;
    private readonly Func<AiSettings> getSettings;
    private readonly string? ragCacheDir;

    private readonly TextBlock subtitleText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock modeLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ComboBox modeCombo = new() { MinWidth = 240, Height = 26 };
    private readonly TextBlock statsText = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

    private readonly ScrollViewer chatScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly StackPanel chatStack = new() { Margin = new Thickness(4) };
    private readonly TextBlock sourcesHeading = new() { FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6) };
    private readonly ListBox sourcesList = new() { BorderThickness = new Thickness(1), Padding = new Thickness(4) };
    private readonly TextBlock noSourcesText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };

    private readonly TextBox questionBox = new() { AcceptsReturn = false, Padding = new Thickness(8, 6, 8, 6), FontSize = 13 };
    private readonly Button askOrStopButton = new() { Padding = new Thickness(14, 6, 14, 6), FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button clearButton = new() { Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock statusText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };

    private readonly List<RagHit> currentHits = new();
    private CancellationTokenSource? activeCts;
    private bool isGenerating;
    private int indexedChunkCount;

    public AiAskBookWindow(
        Book book,
        OllamaClient client,
        Func<AiSettings> getSettings,
        string? ragCacheDir = null)
    {
        this.book = book ?? throw new ArgumentNullException(nameof(book));
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.getSettings = getSettings ?? throw new ArgumentNullException(nameof(getSettings));
        this.ragCacheDir = ragCacheDir;

        Width = 960;
        Height = 650;
        MinWidth = 740;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Theme("Paper");
        Foreground = Theme("Ink");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        indexedChunkCount = BookRagChunker.BuildChunks(book).Count;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        subtitleText.Foreground = Theme("Muted");
        Grid.SetRow(subtitleText, 0);
        root.Children.Add(subtitleText);

        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        modeCombo.Items.Add(new ComboBoxItem { Tag = RagRetrievalMode.AutoHybrid, Content = T("Ai22.Rag.ModeAuto") });
        modeCombo.Items.Add(new ComboBoxItem { Tag = RagRetrievalMode.LexicalOnly, Content = T("Ai22.Rag.ModeLexical") });
        modeCombo.SelectedIndex = 0;
        topBar.Children.Add(modeLabel);
        topBar.Children.Add(modeCombo);
        statsText.Foreground = Theme("Muted");
        topBar.Children.Add(statsText);
        Grid.SetRow(topBar, 1);
        root.Children.Add(topBar);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });

        var chatBorder = new Border
        {
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.White,
            Padding = new Thickness(6),
            Child = chatScroll
        };
        chatScroll.Content = chatStack;
        Grid.SetColumn(chatBorder, 0);
        body.Children.Add(chatBorder);

        var sourcesPanel = new Grid();
        sourcesPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sourcesPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(sourcesHeading, 0);
        sourcesPanel.Children.Add(sourcesHeading);

        var sourcesHost = new Grid();
        sourcesList.BorderBrush = Theme("Line");
        sourcesList.Background = Brushes.White;
        sourcesList.MouseDoubleClick += (_, _) => OpenSelectedSource();
        sourcesHost.Children.Add(sourcesList);
        noSourcesText.Foreground = Theme("Muted");
        noSourcesText.HorizontalAlignment = HorizontalAlignment.Center;
        noSourcesText.VerticalAlignment = VerticalAlignment.Center;
        sourcesHost.Children.Add(noSourcesText);
        Grid.SetRow(sourcesHost, 1);
        sourcesPanel.Children.Add(sourcesHost);

        Grid.SetColumn(sourcesPanel, 2);
        body.Children.Add(sourcesPanel);

        Grid.SetRow(body, 2);
        root.Children.Add(body);

        var bottomStack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var inputDock = new DockPanel { LastChildFill = true };
        clearButton.Click += (_, _) => ClearHistory();
        DockPanel.SetDock(clearButton, Dock.Right);
        inputDock.Children.Add(clearButton);

        askOrStopButton.Click += async (_, _) =>
        {
            if (isGenerating) CancelActive();
            else await AskQuestionAsync();
        };
        DockPanel.SetDock(askOrStopButton, Dock.Right);
        inputDock.Children.Add(askOrStopButton);

        questionBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && !isGenerating)
            {
                e.Handled = true;
                await AskQuestionAsync();
            }
        };
        inputDock.Children.Add(questionBox);
        bottomStack.Children.Add(inputDock);

        statusText.Foreground = Theme("Muted");
        bottomStack.Children.Add(statusText);

        Grid.SetRow(bottomStack, 3);
        root.Children.Add(bottomStack);

        ApplyLanguage();
        Localization.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            Localization.Changed -= OnLanguageChanged;
            CancelActive();
        };
    }

    public Guid BookId => book.Id;
    public TextBox QuestionBox => questionBox;
    public Button AskOrStopButton => askOrStopButton;
    public ListBox SourcesList => sourcesList;
    public IReadOnlyList<RagHit> CurrentHits => currentHits;

    /// <summary>Invoked when the user clicks a cited source to jump to chapter/character/codex/map.</summary>
    public Action<RagHit>? JumpToSourceRequested { get; set; }

    /// <summary>Invoked when the user saves an Ask-Book answer into the book's codex.</summary>
    public Func<string, string, bool>? SaveAnswerToCodexRequested { get; set; }

    public void CloseAndCancel()
    {
        CancelActive();
        Close();
    }

    public void ClearHistory()
    {
        if (isGenerating) CancelActive();
        chatStack.Children.Clear();
        currentHits.Clear();
        sourcesList.Items.Clear();
        noSourcesText.Visibility = Visibility.Visible;
        statusText.Text = "";
    }

    public async Task<AiAskBookResult?> AskQuestionAsync(string? overrideQuestion = null)
    {
        if (isGenerating) return null;
        string question = (overrideQuestion ?? questionBox.Text).Trim();
        if (string.IsNullOrWhiteSpace(question)) return null;
        if (overrideQuestion == null) questionBox.Text = "";

        CancelActive();
        activeCts = new CancellationTokenSource();
        CancellationToken ct = activeCts.Token;

        AddTurnBubble(isUser: true, question, out _, out _);
        AddTurnBubble(isUser: false, "", out TextBlock answerBody, out Button saveBtn);
        saveBtn.IsEnabled = false;

        SetGenerating(true);
        RagRetrievalMode mode = (modeCombo.SelectedItem as ComboBoxItem)?.Tag is RagRetrievalMode m
            ? m
            : RagRetrievalMode.AutoHybrid;

        try
        {
            AiAskBookResult res = await AiAskBookService.AskAsync(
                book,
                question,
                mode,
                client,
                getSettings(),
                ragCacheDir,
                delta => Dispatcher.Invoke(() =>
                {
                    answerBody.Text += delta;
                    chatScroll.ScrollToEnd();
                }),
                ct);

            PopulateSources(res.Hits);
            UpdateBackendStats(res.UsedVector, res.FallbackReason);

            if (!res.Success)
            {
                if (string.IsNullOrWhiteSpace(answerBody.Text))
                    answerBody.Text = res.ErrorMessage;
                statusText.Foreground = ErrorBrush();
                statusText.Text = res.ErrorMessage;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(answerBody.Text))
                    answerBody.Text = res.Answer;
                saveBtn.IsEnabled = !string.IsNullOrWhiteSpace(answerBody.Text);
                saveBtn.Click += (_, _) =>
                {
                    string title = question.Length > 28 ? question[..28] + "…" : question;
                    if (SaveAnswerToCodexRequested?.Invoke($"问书：{title}", answerBody.Text) == true)
                    {
                        statusText.Foreground = SuccessBrush();
                        statusText.Text = T("Ai22.Rag.SavedToCodex");
                    }
                };
                statusText.Foreground = Theme("Muted");
                string baseStatus = res.UsedVector
                    ? T("Ai22.Rag.BackendHybrid")
                    : (string.IsNullOrWhiteSpace(res.FallbackReason)
                        ? T("Ai22.Rag.BackendLexical")
                        : T("Ai22.Rag.BackendFallback", res.FallbackReason));
                if (res.CitationCheck is { HasOutOfRange: true } cc)
                {
                    string badNums = string.Join(", ", cc.OutOfRangeCitations.Select(n => $"[{n}]"));
                    statusText.Text = $"{baseStatus} · 引用提示：检测到越界编号 {badNums}，请对照右侧证据核对";
                }
                else
                {
                    statusText.Text = baseStatus;
                }
            }
            chatScroll.ScrollToEnd();
            return res;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            SetGenerating(false);
        }
    }

    private void PopulateSources(IReadOnlyList<RagHit> hits)
    {
        currentHits.Clear();
        currentHits.AddRange(hits);
        sourcesList.Items.Clear();
        noSourcesText.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (int i = 0; i < hits.Count; i++)
        {
            RagHit hit = hits[i];
            string kindLabel = hit.Chunk.SourceKind switch
            {
                RagSourceKind.Chapter => T("Ai22.Rag.SourceKind.Chapter"),
                RagSourceKind.Character => T("Ai22.Rag.SourceKind.Character"),
                RagSourceKind.Codex => T("Ai22.Rag.SourceKind.Codex"),
                RagSourceKind.MapMarker => T("Ai22.Rag.SourceKind.MapMarker"),
                _ => ""
            };

            var card = new Border
            {
                BorderBrush = Theme("Line"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xFA, 0xF5))
            };
            var stack = new StackPanel();

            var top = new DockPanel { LastChildFill = true };
            var jumpBtn = new Button
            {
                Content = T("Ai22.Rag.JumpSource"),
                Padding = new Thickness(7, 2, 7, 2),
                FontSize = 11,
                Cursor = Cursors.Hand
            };
            RagHit captured = hit;
            jumpBtn.Click += (_, _) => JumpToSourceRequested?.Invoke(captured);
            DockPanel.SetDock(jumpBtn, Dock.Right);
            top.Children.Add(jumpBtn);

            var titleBlock = new TextBlock
            {
                Text = $"[{i + 1}] {kindLabel} · {hit.Chunk.Title}",
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            top.Children.Add(titleBlock);
            stack.Children.Add(top);

            var snip = new TextBlock
            {
                Text = hit.Snippet,
                FontSize = 11.5,
                Foreground = Theme("Muted"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            stack.Children.Add(snip);
            card.Child = stack;
            sourcesList.Items.Add(card);
        }
    }

    private void OpenSelectedSource()
    {
        int idx = sourcesList.SelectedIndex;
        if (idx >= 0 && idx < currentHits.Count)
            JumpToSourceRequested?.Invoke(currentHits[idx]);
    }

    private void AddTurnBubble(bool isUser, string text, out TextBlock bodyBlock, out Button saveBtn)
    {
        var border = new Border
        {
            Background = isUser
                ? new SolidColorBrush(Color.FromRgb(0xEE, 0xF3, 0xEC))
                : new SolidColorBrush(Color.FromRgb(0xFF, 0xFD, 0xF8)),
            BorderBrush = Theme("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var stack = new StackPanel();
        bodyBlock = new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        };
        stack.Children.Add(bodyBlock);

        saveBtn = new Button
        {
            Content = T("Ai22.Rag.SaveToCodex"),
            Padding = new Thickness(8, 2, 8, 2),
            FontSize = 11,
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Visibility = isUser ? Visibility.Collapsed : Visibility.Visible
        };
        if (!isUser) stack.Children.Add(saveBtn);

        border.Child = stack;
        chatStack.Children.Add(border);
    }

    private void SetGenerating(bool value)
    {
        isGenerating = value;
        askOrStopButton.Content = value ? T("Ai.Stop") : T("Ai22.Rag.AskBtn");
        questionBox.IsEnabled = !value;
    }

    private void CancelActive()
    {
        activeCts?.Cancel();
        activeCts?.Dispose();
        activeCts = null;
    }

    private void UpdateBackendStats(bool usedVector, string fallback)
    {
        string backend = usedVector
            ? T("Ai22.Rag.BackendHybrid")
            : (string.IsNullOrWhiteSpace(fallback) ? T("Ai22.Rag.BackendLexical") : T("Ai22.Rag.BackendLexical"));
        statsText.Text = T("Ai22.Rag.IndexStats", indexedChunkCount, backend);
    }

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        Title = T("Ai22.Rag.Title");
        subtitleText.Text = T("Ai22.Rag.Subtitle", book.Title);
        modeLabel.Text = T("Ai22.Rag.ModeLabel");
        if (modeCombo.Items.Count >= 2)
        {
            int idx = modeCombo.SelectedIndex;
            ((ComboBoxItem)modeCombo.Items[0]).Content = T("Ai22.Rag.ModeAuto");
            ((ComboBoxItem)modeCombo.Items[1]).Content = T("Ai22.Rag.ModeLexical");
            modeCombo.SelectedIndex = Math.Max(0, idx);
        }
        UpdateBackendStats(usedVector: false, "");
        sourcesHeading.Text = T("Ai22.Rag.SourcesHeading");
        noSourcesText.Text = T("Ai22.Rag.NoSources");
        askOrStopButton.Content = isGenerating ? T("Ai.Stop") : T("Ai22.Rag.AskBtn");
        clearButton.Content = T("Ai22.Rag.ClearBtn");
        questionBox.ToolTip = T("Ai22.Rag.QuestionPlaceholder");
        AutomationProperties.SetName(questionBox, T("Ai22.Rag.QuestionPlaceholder"));
        AutomationProperties.SetName(askOrStopButton, T("Ai22.Rag.AskBtn"));
        AutomationProperties.SetName(sourcesList, T("Ai22.Rag.SourcesHeading"));
    }

    private static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);
    private static Brush ErrorBrush() => new SolidColorBrush(Color.FromRgb(0x9A, 0x35, 0x2B));
    private static Brush SuccessBrush() => new SolidColorBrush(Color.FromRgb(0x2E, 0x85, 0x55));
}
