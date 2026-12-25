using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Novelsoul;

/// <summary>
/// 右栏「本地 AI」面板：对接本机 Ollama（零云端、绝不修改正文），支持按书隔离会话、
/// 按书勾选上下文（当前章节/本书角色/设定集）、流式增量回复、随时停止生成，
/// 以及将 AI 回复一键存入当前书设定集「📁 灵感随记」。
/// </summary>
public sealed class AiPanel : Grid
{
    private sealed class ChatTurn
    {
        public string Role { get; }
        public string Content { get; set; }
        public bool Stopped { get; set; }
        public bool IsError { get; set; }
        public TextBlock? BodyBlock { get; set; }
        public WrapPanel? ActionBar { get; set; }

        public ChatTurn(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }

    private static readonly SolidColorBrush OnlineDotBrush = new(Color.FromRgb(0x2E, 0x85, 0x55));
    private static readonly SolidColorBrush OfflineDotBrush = new(Color.FromRgb(0x9A, 0x7B, 0x3C));
    private static readonly SolidColorBrush ErrorDotBrush = new(Color.FromRgb(0xB8, 0x3B, 0x3B));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(0x58, 0x63, 0x5A));
    private static readonly SolidColorBrush UserBubbleBg = new(Color.FromRgb(0xEE, 0xF3, 0xEC));
    private static readonly SolidColorBrush AssistantBubbleBg = new(Color.FromRgb(0xFF, 0xFD, 0xF8));
    private static readonly SolidColorBrush ErrorBubbleBg = new(Color.FromRgb(0xFD, 0xF0, 0xEE));
    private static readonly SolidColorBrush BubbleBorder = new(Color.FromRgb(0xD8, 0xDC, 0xD2));
    private static readonly SolidColorBrush StopButtonBg = new(Color.FromRgb(0xC9, 0x4A, 0x42));

    private readonly Ellipse statusDot = new()
    {
        Width = 8,
        Height = 8,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 5, 0),
        Fill = OfflineDotBrush
    };
    private readonly TextBlock statusText = new()
    {
        FontSize = 11.5,
        FontWeight = FontWeights.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly ComboBox profileCombo = new()
    {
        FontSize = 10.5,
        Padding = new Thickness(4, 1, 4, 1),
        MinWidth = 88,
        MaxWidth = 140,
        Margin = new Thickness(4, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button probeButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button settingsButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button extractChapterButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button reviewInboxButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button imagePromptButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button comicScriptButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button mapPlanButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button askBookButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 4, 2) };
    private readonly Button consistencyButton = new() { Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Margin = new Thickness(0, 0, 0, 2) };

    private readonly CheckBox ctxChapterCheck = new() { FontSize = 11, IsChecked = true, Margin = new Thickness(0, 0, 6, 2), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly CheckBox ctxCharactersCheck = new() { FontSize = 11, IsChecked = false, Margin = new Thickness(0, 0, 6, 2), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly CheckBox ctxCodexCheck = new() { FontSize = 11, IsChecked = false, Margin = new Thickness(0, 0, 0, 2), VerticalContentAlignment = VerticalAlignment.Center };

    private readonly Button presetPlotButton = new() { Padding = new Thickness(5, 1, 5, 1), FontSize = 10.5, Margin = new Thickness(0, 0, 3, 2) };
    private readonly Button presetPersonaButton = new() { Padding = new Thickness(5, 1, 5, 1), FontSize = 10.5, Margin = new Thickness(0, 0, 3, 2) };
    private readonly Button presetForeshadowButton = new() { Padding = new Thickness(5, 1, 5, 1), FontSize = 10.5, Margin = new Thickness(0, 0, 3, 2) };
    private readonly Button presetNamingButton = new() { Padding = new Thickness(5, 1, 5, 1), FontSize = 10.5, Margin = new Thickness(0, 0, 0, 2) };

    private readonly TextBlock safetyNotice = new() { FontSize = 10.5, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 2) };

    private readonly ScrollViewer chatScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly StackPanel messagesPanel = new() { Margin = new Thickness(0, 0, 2, 0) };
    private readonly TextBlock emptyGuide = new() { FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 4, 6) };

    private readonly TextBlock feedbackText = new()
    {
        FontSize = 11,
        TextWrapping = TextWrapping.Wrap,
        MaxHeight = 36,
        Margin = new Thickness(0, 2, 0, 2),
        Visibility = Visibility.Collapsed
    };
    private readonly TextBox input = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        Height = 40,
        IsEnabled = true,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(4, 3, 4, 3),
        FontSize = 12
    };
    private readonly Button sendOrStopButton = new() { Padding = new Thickness(8, 3, 8, 3), FontSize = 11.5, Margin = new Thickness(0, 0, 4, 0) };
    private readonly Button clearChatButton = new() { Padding = new Thickness(6, 3, 6, 3), FontSize = 11.5 };
    private readonly Brush defaultSendBg;
    private readonly Brush defaultSendFg;

    private readonly Dictionary<Guid, List<ChatTurn>> sessionsByBook = new();
    private readonly AiLoreSessionStore loreSessions = new();
    private OllamaClient client = new();
    private AiSettings settings = new();
    private string? settingsPath;
    private Book? currentBook;
    private CancellationTokenSource? activeCts;
    private bool isConnected;
    private bool isGenerating;
    private bool suppressContextSave;
    private string? lastErrorSummary;

    public AiPanel()
    {
        Background = Brushes.Transparent;
        Margin = new Thickness(0, 2, 0, 0);
        defaultSendBg = sendOrStopButton.Background;
        defaultSendFg = sendOrStopButton.Foreground;

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // status + buttons
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // context checkboxes + presets + safety
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 44 }); // chat scroll
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // input + send/stop

        // Row 0: status line + action buttons
        var headerStack = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
        var statusRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(statusDot, Dock.Left);
        statusRow.Children.Add(statusDot);
        profileCombo.SelectionChanged += (_, _) => OnQuickProfileSelected();
        AutomationProperties.SetAutomationId(profileCombo, "AiPanel.ProfileCombo");
        DockPanel.SetDock(profileCombo, Dock.Right);
        statusRow.Children.Add(profileCombo);
        statusText.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = statusText });
        statusRow.Children.Add(statusText);
        headerStack.Children.Add(statusRow);

        var headerActions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        probeButton.Click += async (_, _) => await ProbeConnectionAsync();
        settingsButton.Click += (_, _) => OpenSettingsDialog();
        extractChapterButton.Click += (_, _) => ExtractCurrentChapterRequested?.Invoke();
        reviewInboxButton.Click += (_, _) => OpenReviewInboxRequested?.Invoke();
        imagePromptButton.Click += (_, _) => OpenImagePromptRequested?.Invoke();
        comicScriptButton.Click += (_, _) => OpenComicScriptRequested?.Invoke();
        mapPlanButton.Click += (_, _) => OpenMapPlanRequested?.Invoke();
        askBookButton.Click += (_, _) => OpenAskBookRequested?.Invoke();
        consistencyButton.Click += (_, _) => OpenConsistencyRequested?.Invoke();
        headerActions.Children.Add(probeButton);
        headerActions.Children.Add(settingsButton);
        headerActions.Children.Add(extractChapterButton);
        headerActions.Children.Add(reviewInboxButton);
        headerActions.Children.Add(imagePromptButton);
        headerActions.Children.Add(comicScriptButton);
        headerActions.Children.Add(mapPlanButton);
        headerActions.Children.Add(askBookButton);
        headerActions.Children.Add(consistencyButton);
        headerStack.Children.Add(headerActions);
        Grid.SetRow(headerStack, 0);
        Children.Add(headerStack);

        // Row 1: context checkboxes + quick discussion presets + safety notice
        var ctxStack = new StackPanel { Margin = new Thickness(0, 1, 0, 2) };
        var ctxWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        ctxChapterCheck.Checked += (_, _) => OnContextOptionChanged();
        ctxChapterCheck.Unchecked += (_, _) => OnContextOptionChanged();
        ctxCharactersCheck.Checked += (_, _) => OnContextOptionChanged();
        ctxCharactersCheck.Unchecked += (_, _) => OnContextOptionChanged();
        ctxCodexCheck.Checked += (_, _) => OnContextOptionChanged();
        ctxCodexCheck.Unchecked += (_, _) => OnContextOptionChanged();
        ctxWrap.Children.Add(ctxChapterCheck);
        ctxWrap.Children.Add(ctxCharactersCheck);
        ctxWrap.Children.Add(ctxCodexCheck);
        ctxStack.Children.Add(ctxWrap);

        var presetWrap = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        presetPlotButton.Click += (_, _) => ApplyDiscussionPreset(AiDiscussionPreset.PlotForecast);
        presetPersonaButton.Click += (_, _) => ApplyDiscussionPreset(AiDiscussionPreset.CharacterCheck);
        presetForeshadowButton.Click += (_, _) => ApplyDiscussionPreset(AiDiscussionPreset.Foreshadowing);
        presetNamingButton.Click += (_, _) => ApplyDiscussionPreset(AiDiscussionPreset.NamingHelper);
        presetWrap.Children.Add(presetPlotButton);
        presetWrap.Children.Add(presetPersonaButton);
        presetWrap.Children.Add(presetForeshadowButton);
        presetWrap.Children.Add(presetNamingButton);
        ctxStack.Children.Add(presetWrap);

        ctxStack.Children.Add(safetyNotice);
        Grid.SetRow(ctxStack, 1);
        Children.Add(ctxStack);

        // Row 2: chat history
        var chatBorder = new Border
        {
            BorderBrush = BubbleBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF4)),
            Padding = new Thickness(5)
        };
        chatScroll.Content = messagesPanel;
        chatBorder.Child = chatScroll;
        Grid.SetRow(chatBorder, 2);
        Children.Add(chatBorder);

        // Row 3: feedback + input + send/stop/clear
        var footerStack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        feedbackText.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = feedbackText });
        footerStack.Children.Add(feedbackText);

        input.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                if (!isGenerating) await SendCurrentInputAsync();
            }
        };
        footerStack.Children.Add(input);

        var footerActions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        sendOrStopButton.Click += async (_, _) =>
        {
            if (isGenerating) CancelActiveGeneration();
            else await SendCurrentInputAsync();
        };
        clearChatButton.Click += (_, _) => ClearCurrentSession();
        footerActions.Children.Add(sendOrStopButton);
        footerActions.Children.Add(clearChatButton);
        footerStack.Children.Add(footerActions);
        Grid.SetRow(footerStack, 3);
        Children.Add(footerStack);

        Localization.Changed += OnLanguageChanged;
        Unloaded += (_, _) => Localization.Changed -= OnLanguageChanged;

        ApplyLanguage();
        RebuildChatVisuals();
    }

    public TextBox InputBox => input;
    public Button ProbeButton => probeButton;
    public Button SettingsButton => settingsButton;
    public Button ExtractChapterButton => extractChapterButton;
    public Button ReviewInboxButton => reviewInboxButton;
    public Button ImagePromptButton => imagePromptButton;
    public Button ComicScriptButton => comicScriptButton;
    public Button MapPlanButton => mapPlanButton;
    public Button AskBookButton => askBookButton;
    public Button ConsistencyButton => consistencyButton;
    public Button PresetPlotButton => presetPlotButton;
    public Button PresetPersonaButton => presetPersonaButton;
    public Button PresetForeshadowButton => presetForeshadowButton;
    public Button PresetNamingButton => presetNamingButton;
    public Button SendOrStopButton => sendOrStopButton;
    public Button ClearChatButton => clearChatButton;
    public CheckBox ChapterContextCheck => ctxChapterCheck;
    public CheckBox CharacterContextCheck => ctxCharactersCheck;
    public CheckBox CodexContextCheck => ctxCodexCheck;
    public TextBlock StatusText => statusText;
    public TextBlock FeedbackText => feedbackText;
    public StackPanel MessagesPanel => messagesPanel;

    public bool IsConnected => isConnected;
    public bool IsGenerating => isGenerating;
    public OllamaClient Client => client;
    public AiSettings CurrentSettings => settings;
    public Book? CurrentBook => currentBook;
    public AiLoreSessionStore LoreSessions => loreSessions;

    /// <summary>Returns the currently selected chapter of <see cref="CurrentBook"/> (read-only).</summary>
    public Func<Entry?>? GetCurrentChapter { get; set; }

    /// <summary>Persists the current book after saving an AI reply into Codex. Returns null on success or error message.</summary>
    public Func<string?>? SaveMemoRequested { get; set; }

    /// <summary>Notifies WriterWindow/MemoPanel/CodexWindow after a memo was saved.</summary>
    public Action<Guid>? MemoSaved { get; set; }

    /// <summary>Opens the per-book AI review window and immediately starts extracting the current chapter.</summary>
    public Action? ExtractCurrentChapterRequested { get; set; }

    /// <summary>Opens the per-book AI review inbox window.</summary>
    public Action? OpenReviewInboxRequested { get; set; }

    /// <summary>Opens the per-book AI image prompt generator window.</summary>
    public Action? OpenImagePromptRequested { get; set; }

    /// <summary>Opens the per-book AI comic storyboard script workbench window.</summary>
    public Action? OpenComicScriptRequested { get; set; }

    /// <summary>Opens the per-book AI map planner window.</summary>
    public Action? OpenMapPlanRequested { get; set; }

    /// <summary>Opens the per-book Ask-Book (RAG) window.</summary>
    public Action? OpenAskBookRequested { get; set; }

    /// <summary>Opens the per-book consistency checker window.</summary>
    public Action? OpenConsistencyRequested { get; set; }

    /// <summary>Opens the per-book training dataset export &amp; custom model guide window.</summary>
    public Action? OpenDatasetExportRequested { get; set; }

    /// <summary>Optional test hook to configure or inspect <see cref="AiSettingsDialog"/> during ShowDialog.</summary>
    public Action<AiSettingsDialog>? ConfigureSettingsDialog { get; set; }

    /// <summary>Optional test hook to configure or inspect <see cref="AiArchiveDialog"/> during ShowDialog.</summary>
    public Action<AiArchiveDialog>? ConfigureArchiveDialog { get; set; }

    /// <summary>Optional test hook to bypass the modal MessageBox when confirming cloud/CLI privacy.</summary>
    public Func<AiProfile, bool>? ConfirmCloudPrivacyOverride { get; set; }

    public ComboBox ProfileCombo => profileCombo;

    public void ConfigureSettingsPath(string? path)
    {
        settingsPath = path;
        settings = AiSettingsStore.Load(path);
        RefreshProfileCombo();
        ApplySettingsToCheckboxes();
        UpdateSafetyAndGuideText();
        UpdateStatusDisplay();
    }

    /// <summary>Replaces the underlying HTTP handler (used by offline automated window checks).</summary>
    public void SetMessageHandler(HttpMessageHandler handler, bool disposeHandler = false)
    {
        client.Dispose();
        client = new OllamaClient(handler, disposeHandler);
    }

    /// <summary>Replaces the underlying HTTP handler and/or CLI runner for offline automated tests.</summary>
    public void ConfigureTestClient(HttpMessageHandler? handler, bool disposeHandler = false, IAiCliRunner? cliRunner = null)
    {
        client.Dispose();
        client = new OllamaClient(handler, disposeHandler, cliRunner);
    }

    public void SetBook(Book? book)
    {
        if (ReferenceEquals(currentBook, book) && currentBook?.Id == book?.Id)
            return;

        if (currentBook != null)
            loreSessions.CancelBookJob(currentBook.Id);
        CancelActiveGeneration();
        currentBook = book;
        ClearFeedback();
        RefreshReviewBadge();
        RebuildChatVisuals();
    }

    public void RemoveBookSession(Guid bookId)
    {
        if (currentBook?.Id == bookId)
            CancelActiveGeneration();
        loreSessions.RemoveBook(bookId);
        sessionsByBook.Remove(bookId);
        if (currentBook?.Id == bookId)
        {
            RefreshReviewBadge();
            RebuildChatVisuals();
        }
    }

    public void RefreshReviewBadge()
    {
        int pending = loreSessions.PendingCount(currentBook?.Id);
        string label = pending > 0 ? T("Ai.Btn.ReviewInboxCount", pending) : T("Ai.Btn.ReviewInbox");
        reviewInboxButton.Content = label;
        AutomationProperties.SetName(reviewInboxButton, label);
        extractChapterButton.IsEnabled = currentBook != null;
        reviewInboxButton.IsEnabled = currentBook != null;
        imagePromptButton.IsEnabled = currentBook != null;
        comicScriptButton.IsEnabled = currentBook != null;
        mapPlanButton.IsEnabled = currentBook != null;
        askBookButton.IsEnabled = currentBook != null;
        consistencyButton.IsEnabled = currentBook != null;
    }

    public void ApplyDiscussionPreset(AiDiscussionPreset preset)
    {
        AiContextOptions rec = AiLoreExtractor.RecommendedContextForPreset(preset);
        suppressContextSave = true;
        try
        {
            if (rec.IncludeCurrentChapter) ctxChapterCheck.IsChecked = true;
            if (rec.IncludeCharacters) ctxCharactersCheck.IsChecked = true;
            if (rec.IncludeCodex) ctxCodexCheck.IsChecked = true;
        }
        finally
        {
            suppressContextSave = false;
        }

        string prompt = AiLoreExtractor.BuildDiscussionPresetPrompt(
            preset, currentBook, GetCurrentChapter?.Invoke(), input.Text);
        input.Text = prompt;
        input.CaretIndex = input.Text.Length;
        input.Focus();
    }

    public Task SendPresetAsync(AiDiscussionPreset preset, string? customTopic = null)
    {
        if (customTopic != null) input.Text = customTopic;
        ApplyDiscussionPreset(preset);
        return SendCurrentInputAsync();
    }

    public void CancelActiveGeneration()
    {
        CancellationTokenSource? cts = activeCts;
        if (cts != null)
        {
            try { cts.Cancel(); } catch { }
        }
    }

    public int CurrentBookMessageCount =>
        currentBook != null && sessionsByBook.TryGetValue(currentBook.Id, out List<ChatTurn>? list) ? list.Count : 0;

    public IReadOnlyList<string> CurrentBookMessagesText =>
        currentBook != null && sessionsByBook.TryGetValue(currentBook.Id, out List<ChatTurn>? list)
            ? list.Select(t => t.Content).ToList()
            : Array.Empty<string>();

    public async Task<AiProbeResult> ProbeConnectionAsync()
    {
        probeButton.IsEnabled = false;
        statusText.Text = T("Ai.StatusChecking");
        statusDot.Fill = OfflineDotBrush;
        ClearFeedback();

        try
        {
            AiProbeResult result = await client.ProbeAsync(settings);
            isConnected = result.IsOnline;
            lastErrorSummary = result.IsOnline ? null : result.Message;
            UpdateStatusDisplay();
            if (!result.IsOnline)
                ShowFeedback(result.Message, isError: true);
            return result;
        }
        finally
        {
            probeButton.IsEnabled = true;
        }
    }

    public void OpenSettingsDialog()
    {
        var dialog = new AiSettingsDialog(settings, client, settingsPath ?? "", OpenDatasetExportRequested)
        {
            Owner = Window.GetWindow(this)
        };
        if (ConfigureSettingsDialog != null)
        {
            dialog.Loaded += (_, _) => ConfigureSettingsDialog(dialog);
        }

        bool accepted = dialog.ShowDialog() == true || dialog.Confirmed;
        if (accepted)
        {
            settings = dialog.ResultSettings.Clone();
            RefreshProfileCombo();
            ApplySettingsToCheckboxes();
            UpdateSafetyAndGuideText();
            UpdateStatusDisplay();
            RebuildChatVisuals();
        }
    }

    public async Task SendCurrentInputAsync()
    {
        if (isGenerating) return;
        if (currentBook is not { } targetBook)
        {
            ShowFeedback(T("Ai.EmptyNoBook"), isError: true);
            return;
        }

        string userText = (input.Text ?? "").Trim();
        if (userText.Length == 0) return;

        input.Clear();
        ClearFeedback();

        Guid targetBookId = targetBook.Id;
        List<ChatTurn> session = EnsureSession(targetBookId);

        // Snapshot prior non-error history before adding the new turn.
        var history = session
            .Where(t => !t.IsError && !string.IsNullOrWhiteSpace(t.Content))
            .Select(t => new AiChatMessage(t.Role, t.Content))
            .ToList();

        var userTurn = new ChatTurn("user", userText);
        var assistantTurn = new ChatTurn("assistant", "");
        session.Add(userTurn);
        session.Add(assistantTurn);

        RebuildChatVisuals();
        ScrollToBottom();

        var ctxOptions = new AiContextOptions(
            IncludeCurrentChapter: ctxChapterCheck.IsChecked == true,
            IncludeCharacters: ctxCharactersCheck.IsChecked == true,
            IncludeCodex: ctxCodexCheck.IsChecked == true);

        Entry? chapter = GetCurrentChapter?.Invoke();
        List<AiChatMessage> messages = AiContextBuilder.BuildMessages(
            targetBook, chapter, ctxOptions, settings, history, userText);

        var request = new AiChatRequest { Messages = messages };
        request.ApplySettings(settings);

        var cts = new CancellationTokenSource();
        activeCts = cts;
        SetGeneratingState(true);

        try
        {
            AiChatResult result = await client.StreamChatAsync(request, delta =>
            {
                void ApplyDelta()
                {
                    assistantTurn.Content += delta;
                    if (currentBook?.Id == targetBookId && assistantTurn.BodyBlock != null)
                    {
                        assistantTurn.BodyBlock.Text = assistantTurn.Content;
                        if (assistantTurn.ActionBar != null)
                            assistantTurn.ActionBar.Visibility = Visibility.Visible;
                        ScrollToBottom();
                    }
                }

                if (Dispatcher.CheckAccess()) ApplyDelta();
                else Dispatcher.Invoke(ApplyDelta);
            }, cts.Token);

            if (result.Success)
            {
                isConnected = true;
                lastErrorSummary = null;
                if (string.IsNullOrEmpty(assistantTurn.Content) && !string.IsNullOrEmpty(result.Content))
                    assistantTurn.Content = result.Content;
            }
            else
            {
                if (result.ErrorKind is AiErrorKind.ConnectionRefused or AiErrorKind.InvalidEndpoint)
                    isConnected = false;
                lastErrorSummary = result.ErrorMessage;
                assistantTurn.IsError = string.IsNullOrEmpty(assistantTurn.Content);
                if (assistantTurn.IsError)
                    assistantTurn.Content = result.ErrorMessage;
                if (currentBook?.Id == targetBookId)
                    ShowFeedback(result.ErrorMessage, isError: true);
            }
        }
        catch (OperationCanceledException)
        {
            assistantTurn.Stopped = true;
            if (!assistantTurn.Content.EndsWith(T("Ai.StoppedSuffix"), StringComparison.Ordinal))
                assistantTurn.Content += T("Ai.StoppedSuffix");
        }
        finally
        {
            if (ReferenceEquals(activeCts, cts))
            {
                activeCts = null;
                SetGeneratingState(false);
            }
            cts.Dispose();
            UpdateStatusDisplay();
            if (currentBook?.Id == targetBookId)
            {
                RebuildChatVisuals();
                ScrollToBottom();
            }
        }
    }

    public void ClearCurrentSession()
    {
        if (currentBook == null) return;
        CancelActiveGeneration();
        sessionsByBook.Remove(currentBook.Id);
        ClearFeedback();
        RebuildChatVisuals();
    }

    public bool SaveReplyToCodex(string replyText)
    {
        return SaveReplyToCodexFolder(replyText, targetFolderId: null, targetSystemKey: CodexRules.IdeasKey, customTitle: null, attachCurrentChapterSource: false);
    }

    public bool SaveReplyToCodexFolder(
        string replyText,
        Guid? targetFolderId,
        string? targetSystemKey = null,
        string? customTitle = null,
        bool attachCurrentChapterSource = false)
    {
        if (currentBook is not { } book || string.IsNullOrWhiteSpace(replyText))
            return false;

        string cleanText = replyText.Trim();
        string title = string.IsNullOrWhiteSpace(customTitle)
            ? MemoModel.BuildDefaultTitle(cleanText, book.Title)
            : customTitle.Trim();
        if (string.IsNullOrWhiteSpace(title)) title = T("Ai.Role.Assistant");

        List<CodexFolder>? prevFolders = book.CodexFolders?.Select(f => f.Clone()).ToList();
        Guid? resolvedFolderId = null;
        string folderDisplayName = T("Codex.Folder.Ideas");

        if (!string.IsNullOrWhiteSpace(targetSystemKey))
        {
            if (!string.Equals(targetSystemKey, CodexRules.IdeasKey, StringComparison.Ordinal))
            {
                List<CodexFolder> folders = CodexRules.EnsureDefaultFolders(book);
                CodexFolder? sysFolder = CodexRules.FindSystemFolder(folders, targetSystemKey);
                if (sysFolder != null && CodexRules.CanAcceptMemos(sysFolder))
                {
                    resolvedFolderId = sysFolder.Id;
                    folderDisplayName = CodexRules.DisplayName(sysFolder);
                }
            }
        }
        else if (targetFolderId is { } fid)
        {
            CodexFolder? folder = CodexRules.FindFolder(book, fid);
            if (folder != null && CodexRules.CanAcceptMemos(folder))
            {
                resolvedFolderId = string.Equals(folder.SystemKey, CodexRules.IdeasKey, StringComparison.Ordinal)
                    ? null
                    : folder.Id;
                folderDisplayName = CodexRules.DisplayName(folder);
            }
        }

        MemoSource? source = null;
        if (attachCurrentChapterSource)
        {
            Entry? ch = GetCurrentChapter?.Invoke();
            if (ch != null && ch.Kind == "章节" && book.Entries.Any(e => e.Id == ch.Id))
            {
                string excerpt = cleanText.Length > 80 ? cleanText[..80] + "…" : cleanText;
                source = new MemoSource
                {
                    EntryId = ch.Id,
                    EntryTitle = ch.Title,
                    Excerpt = excerpt
                };
            }
        }

        Memo memo = MemoModel.New(book, title, cleanText, colorKey: null, source: source);
        memo.FolderId = resolvedFolderId;

        string? error = SaveMemoRequested?.Invoke();
        if (error != null)
        {
            book.Memos?.Remove(memo);
            book.CodexFolders = prevFolders;
            ShowFeedback(T("Ai.SaveToCodexFailed", error), isError: true);
            return false;
        }

        MemoSaved?.Invoke(memo.Id);
        ShowFeedback(resolvedFolderId == null ? T("Ai.SavedToCodex") : T("Ai.Archive.SavedToFolder", folderDisplayName), isError: false);
        return true;
    }

    public bool OpenArchiveReplyDialog(string replyText)
    {
        if (currentBook is not { } book || string.IsNullOrWhiteSpace(replyText))
            return false;

        string cleanText = replyText.Trim();
        string defaultTitle = MemoModel.BuildDefaultTitle(cleanText, book.Title);
        if (string.IsNullOrWhiteSpace(defaultTitle)) defaultTitle = T("Ai.Role.Assistant");

        Entry? chapter = GetCurrentChapter?.Invoke();
        if (chapter != null && (chapter.Kind != "章节" || book.Entries.All(e => e.Id != chapter.Id)))
            chapter = null;

        var dialog = new AiArchiveDialog(book, defaultTitle, cleanText, chapter)
        {
            Owner = Window.GetWindow(this)
        };
        if (ConfigureArchiveDialog != null)
            dialog.Loaded += (_, _) => ConfigureArchiveDialog(dialog);

        bool accepted = dialog.ShowDialog() == true || dialog.Confirmed;
        if (!accepted) return false;

        return SaveReplyToCodexFolder(
            dialog.ResultContent,
            dialog.ResultFolderId,
            dialog.ResultFolderSystemKey,
            dialog.ResultTitle,
            dialog.ResultAttachChapter);
    }

    private List<ChatTurn> EnsureSession(Guid bookId)
    {
        if (!sessionsByBook.TryGetValue(bookId, out List<ChatTurn>? list))
        {
            list = new List<ChatTurn>();
            sessionsByBook[bookId] = list;
        }
        return list;
    }

    private void RebuildChatVisuals()
    {
        messagesPanel.Children.Clear();
        if (currentBook == null)
        {
            emptyGuide.Text = T("Ai.EmptyNoBook");
            messagesPanel.Children.Add(emptyGuide);
            return;
        }

        if (!sessionsByBook.TryGetValue(currentBook.Id, out List<ChatTurn>? session) || session.Count == 0)
        {
            emptyGuide.Text = GetEmptyGuideText();
            messagesPanel.Children.Add(emptyGuide);
            return;
        }

        foreach (ChatTurn turn in session)
        {
            messagesPanel.Children.Add(BuildTurnCard(turn));
        }
    }

    private Border BuildTurnCard(ChatTurn turn)
    {
        bool isUser = turn.Role == "user";
        var card = new Border
        {
            Background = turn.IsError ? ErrorBubbleBg : (isUser ? UserBubbleBg : AssistantBubbleBg),
            BorderBrush = BubbleBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 5, 7, 5),
            Margin = new Thickness(0, 0, 0, 5)
        };

        var stack = new StackPanel();
        var roleHeader = new TextBlock
        {
            Text = isUser ? T("Ai.Role.User") : T("Ai.Role.Assistant"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = turn.IsError ? ErrorDotBrush : MutedBrush,
            Margin = new Thickness(0, 0, 0, 2)
        };
        stack.Children.Add(roleHeader);

        var bodyBlock = new TextBlock
        {
            Text = string.IsNullOrEmpty(turn.Content) && !isUser && isGenerating ? T("Ai.Generating") : turn.Content,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = turn.IsError ? ErrorDotBrush : Brushes.Black
        };
        turn.BodyBlock = bodyBlock;
        stack.Children.Add(bodyBlock);

        if (!isUser && !turn.IsError)
        {
            var actionBar = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = string.IsNullOrWhiteSpace(turn.Content) ? Visibility.Collapsed : Visibility.Visible
            };
            var saveBtn = new Button
            {
                Content = T("Ai.Btn.SaveToCodex"),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 2),
                Tag = "SaveToCodex"
            };
            saveBtn.Click += (_, _) => SaveReplyToCodex(turn.Content);

            var archiveBtn = new Button
            {
                Content = T("Ai.Btn.ArchiveToFolder"),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 2),
                Tag = "ArchiveToCodexFolder"
            };
            archiveBtn.Click += (_, _) => OpenArchiveReplyDialog(turn.Content);

            var copyBtn = new Button
            {
                Content = T("Ai.Btn.Copy"),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 0, 2),
                Tag = "CopyReply"
            };
            copyBtn.Click += (_, _) => CopyTextSafe(turn.Content);

            actionBar.Children.Add(saveBtn);
            actionBar.Children.Add(archiveBtn);
            actionBar.Children.Add(copyBtn);
            turn.ActionBar = actionBar;
            stack.Children.Add(actionBar);
        }

        card.Child = stack;
        return card;
    }

    private void SetGeneratingState(bool generating)
    {
        isGenerating = generating;
        UpdateSendButtonAppearance();
    }

    private void UpdateSendButtonAppearance()
    {
        if (isGenerating)
        {
            sendOrStopButton.Content = T("Ai.Btn.Stop");
            sendOrStopButton.Background = StopButtonBg;
            sendOrStopButton.Foreground = Brushes.White;
            AutomationProperties.SetName(sendOrStopButton, T("Ai.Btn.Stop"));
        }
        else
        {
            sendOrStopButton.Content = T("Ai.Btn.Send");
            sendOrStopButton.Background = defaultSendBg;
            sendOrStopButton.Foreground = defaultSendFg;
            AutomationProperties.SetName(sendOrStopButton, T("Ai.Btn.Send"));
        }
    }

    private void UpdateStatusDisplay()
    {
        AiProfile active = settings.GetActiveProfile();
        string label = active.Provider == AiProviderKind.Ollama
            ? AiSettingsRules.TierLabel(active.Tier)
            : active.Name;
        string modelText = string.IsNullOrWhiteSpace(active.Model)
            ? AiSettingsRules.ProviderDisplayName(active.Provider)
            : active.Model;

        if (isConnected)
        {
            statusDot.Fill = OnlineDotBrush;
            statusText.Text = T("Ai.StatusConnected", label, modelText);
        }
        else if (!string.IsNullOrWhiteSpace(lastErrorSummary))
        {
            statusDot.Fill = ErrorDotBrush;
            statusText.Text = active.Provider == AiProviderKind.Ollama
                ? T("Ai.StatusDisconnected")
                : T("Ai.StatusDisconnectedProvider", active.Name);
        }
        else
        {
            statusDot.Fill = OfflineDotBrush;
            statusText.Text = active.Provider == AiProviderKind.Ollama
                ? T("Ai.StatusDisconnected")
                : T("Ai.StatusDisconnectedProvider", active.Name);
        }
        UpdateSafetyAndGuideText();
    }

    private string GetEmptyGuideText()
    {
        AiProfile active = settings.GetActiveProfile();
        if (active.Provider == AiProviderKind.Ollama)
            return T("Ai.EmptyGuide");
        if (AiSettingsRules.IsCliProvider(active.Provider))
            return T("Ai.EmptyGuideCli", active.Name);
        return T("Ai.EmptyGuideRemote", active.Name);
    }

    private void UpdateSafetyAndGuideText()
    {
        AiProfile active = settings.GetActiveProfile();
        if (active.Provider == AiProviderKind.Ollama)
            safetyNotice.Text = T("Ai.SafetyNotice");
        else if (AiSettingsRules.IsCliProvider(active.Provider))
            safetyNotice.Text = T("Ai.SafetyNoticeCli", active.Name);
        else
            safetyNotice.Text = T("Ai.SafetyNoticeCloud", active.Name);
    }

    public TextBlock SafetyNoticeText => safetyNotice;

    private void RefreshProfileCombo()
    {
        suppressContextSave = true;
        try
        {
            AiProfile active = settings.EnsureDefaultProfiles();
            profileCombo.ItemsSource = null;
            profileCombo.ItemsSource = settings.Profiles;
            profileCombo.SelectedItem = active;
        }
        finally
        {
            suppressContextSave = false;
        }
    }

    private void OnQuickProfileSelected()
    {
        if (suppressContextSave) return;
        if (profileCombo.SelectedItem is not AiProfile selected) return;
        if (string.Equals(selected.Id, settings.ActiveProfileId, StringComparison.Ordinal)) return;

        if (AiSettingsRules.IsRemoteOrCli(selected) && !settings.CloudPrivacyAccepted)
        {
            bool accepted = ConfirmCloudPrivacyOverride != null
                ? ConfirmCloudPrivacyOverride(selected)
                : MessageBox.Show(
                    Window.GetWindow(this),
                    T("Ai.Profile.PrivacyPrompt", selected.Name, AiSettingsRules.ProviderDisplayName(selected.Provider)),
                    T("Ai.Profile.PrivacyTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information) == MessageBoxResult.Yes;

            if (!accepted)
            {
                RefreshProfileCombo();
                return;
            }
            settings.CloudPrivacyAccepted = true;
        }

        CancelActiveGeneration();
        settings.ActiveProfileId = selected.Id;
        settings.SyncActiveProfileToTopLevel();
        isConnected = false;
        lastErrorSummary = null;
        try { AiSettingsStore.Save(settingsPath, settings); } catch { }
        UpdateStatusDisplay();
        RebuildChatVisuals();
        ShowFeedback(T("Ai.Profile.SwitchActive", selected.Name), isError: false);
    }

    private void ApplySettingsToCheckboxes()
    {
        suppressContextSave = true;
        try
        {
            ctxChapterCheck.IsChecked = settings.IncludeCurrentChapter;
            ctxCharactersCheck.IsChecked = settings.IncludeCharacters;
            ctxCodexCheck.IsChecked = settings.IncludeCodex;
        }
        finally
        {
            suppressContextSave = false;
        }
    }

    private void OnContextOptionChanged()
    {
        if (suppressContextSave) return;
        settings.IncludeCurrentChapter = ctxChapterCheck.IsChecked == true;
        settings.IncludeCharacters = ctxCharactersCheck.IsChecked == true;
        settings.IncludeCodex = ctxCodexCheck.IsChecked == true;
        try { AiSettingsStore.Save(settingsPath, settings); } catch { }
    }

    private void ShowFeedback(string message, bool isError)
    {
        feedbackText.Text = message;
        feedbackText.Foreground = isError ? ErrorDotBrush : OnlineDotBrush;
        feedbackText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClearFeedback()
    {
        feedbackText.Text = "";
        feedbackText.Visibility = Visibility.Collapsed;
    }

    private void CopyTextSafe(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            ShowFeedback(T("Ai.Copied"), isError: false);
        }
        catch (Exception ex) when (ex is ExternalException or SecurityException or UnauthorizedAccessException)
        {
        }
    }

    private void ScrollToBottom() => chatScroll.ScrollToEnd();

    private void OnLanguageChanged() => ApplyLanguage();

    public void ApplyLanguage()
    {
        probeButton.Content = T("Ai.Btn.Probe");
        settingsButton.Content = T("Ai.Btn.Settings");
        extractChapterButton.Content = T("Ai.Btn.ExtractChapter");
        imagePromptButton.Content = T("Ai.Btn.ImagePrompt");
        imagePromptButton.ToolTip = T("Ai.Btn.ImagePromptTip");
        comicScriptButton.Content = T("Ai.Btn.ComicScript");
        comicScriptButton.ToolTip = T("Ai.Btn.ComicScriptTip");
        mapPlanButton.Content = T("Ai22.Panel.MapPlan");
        askBookButton.Content = T("Ai22.Panel.AskBook");
        consistencyButton.Content = T("Ai22.Panel.Consistency");
        presetPlotButton.Content = T("Ai.Preset.Plot");
        presetPersonaButton.Content = T("Ai.Preset.Persona");
        presetForeshadowButton.Content = T("Ai.Preset.Foreshadow");
        presetNamingButton.Content = T("Ai.Preset.Naming");
        clearChatButton.Content = T("Ai.Btn.Clear");
        ctxChapterCheck.Content = T("Ai.Ctx.Chapter");
        ctxCharactersCheck.Content = T("Ai.Ctx.Characters");
        ctxCodexCheck.Content = T("Ai.Ctx.Codex");
        UpdateSafetyAndGuideText();
        input.ToolTip = T("Ai.InputHint");

        AutomationProperties.SetName(probeButton, T("Ai.Btn.Probe"));
        AutomationProperties.SetName(settingsButton, T("Ai.Btn.Settings"));
        AutomationProperties.SetName(extractChapterButton, T("Ai.Btn.ExtractChapter"));
        AutomationProperties.SetName(imagePromptButton, T("Ai.Btn.ImagePrompt"));
        AutomationProperties.SetName(comicScriptButton, T("Ai.Btn.ComicScript"));
        AutomationProperties.SetName(mapPlanButton, T("Ai22.Panel.MapPlan"));
        AutomationProperties.SetName(askBookButton, T("Ai22.Panel.AskBook"));
        AutomationProperties.SetName(consistencyButton, T("Ai22.Panel.Consistency"));
        AutomationProperties.SetName(presetPlotButton, T("Ai.Preset.Plot"));
        AutomationProperties.SetName(presetPersonaButton, T("Ai.Preset.Persona"));
        AutomationProperties.SetName(presetForeshadowButton, T("Ai.Preset.Foreshadow"));
        AutomationProperties.SetName(presetNamingButton, T("Ai.Preset.Naming"));
        AutomationProperties.SetName(clearChatButton, T("Ai.Btn.Clear"));
        AutomationProperties.SetName(input, T("Ai.Tab"));
        AutomationProperties.SetName(profileCombo, T("Ai.Profile.Heading"));
        AutomationProperties.SetName(this, T("Ai.Tab"));

        RefreshProfileCombo();
        RefreshReviewBadge();
        UpdateSendButtonAppearance();
        UpdateStatusDisplay();
        RebuildChatVisuals();
    }

    private static string T(string key, params object[] args) => Localization.T(key, args);
}
